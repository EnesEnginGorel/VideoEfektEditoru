using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MyProject.Engine.Render;

namespace MyProject.Engine.Audio
{
    /// <summary>Karıştırıcının uyarı kodları (dışa aktarma sonucunun <c>Warnings</c> listesine de aynen girer).</summary>
    public static class AudioWarningCodes
    {
        /// <summary>Keyframe'li hızı olan klibin sesi bu sürümde çalınmaz (görüntü etkilenmez).</summary>
        public const string SpeedKeyframed = "AUDIO_SPEED_KEYFRAMED";
        public const string SpeedKeyframedMessage = "Hızı değişen (keyframe'li) klipte ses henüz çalınmıyor; sabit hız verin ya da sesi ayrı ses klibi olarak ekleyin.";
    }

    /// <summary>
    /// Bir ses bloğunun ölçümleri (oynarken ses panelindeki tepe göstergeleri için). Değişmez: karıştırıcı her blokta yenisini yayınlar.
    /// Tepe değerleri 0..1 doğrusal genliktir (dB için 20·log10).
    /// </summary>
    public sealed class AudioLevels
    {
        /// <summary>Sesi olabilen (video + ses) izlerin kimlikleri, belge sırasıyla.</summary>
        public string[] TrackIds;
        /// <summary>İz başına bu bloktaki tepe (iz ses düzeyi, sessiz/solo dahil; sınırlayıcıdan ÖNCE).</summary>
        public float[] TrackPeaks;
        /// <summary>Ana çıkışın bu bloktaki tepesi (sınırlayıcıdan SONRA).</summary>
        public float MasterPeak;
        /// <summary>Sınırlayıcıdan önceki toplam −1 dBFS'yi (0,89) aştı mı.</summary>
        public bool Limiting;
        /// <summary>Bloğun başladığı örnek (48 kHz, proje başından).</summary>
        public long AtSample;
    }

    /// <summary>
    /// SES KARIŞTIRICI (G42). UI ve ffmpeg süreci bilmeyen saf çekirdek: belge + <see cref="IAudioSource"/> → karışmış 48 kHz stereo kayan nokta örnekleri.
    ///
    /// Her klibin her örnekteki kazancı (çarpım):  klip volume (keyframe'li olabilir, klibin yerel zamanında)
    ///   × sönme (fadeIn/fadeOut, eğri "smooth") × iz volume × (iz sessizse 0) × (bir iz solo ise ve bu iz solo değilse 0) × ana ses.
    /// Kazanç her örnekte yeniden hesaplanmaz: 1 ms'lik düğüm noktalarında hesaplanır, aralarında doğrusal geçilir (basamak = cızırtı olmasın).
    /// Toplama SIRASI sabittir (iz sırası, sonra klip sırası): float toplama sıraya duyarlıdır, aynı belge = bayt bayt aynı PCM.
    /// Ses gerektiren işi (ffmpeg) yalnız <see cref="IAudioSource"/> yapar; karıştırıcı kare boyutlu tamponları yeniden kullanır.
    /// İş parçacığı: tek iş parçacığı (besleyici / dışa aktarma) Render çağırır; Levels ve GetWarnings başka iş parçacığından okunabilir.
    /// </summary>
    public sealed class AudioMixer : IDisposable
    {
        public const int SampleRate = 48000;
        public const int SamplesPerMs = SampleRate / 1000;
        /// <summary>
        /// Önden açma: bu kadar örnek (1 sn) içinde başlayacak klibin kaynağı ŞİMDİDEN açılır. ffmpeg süreci başlatmak onlarca ms sürer;
        /// klip sınırında açılsaydı çalma kuyruğu o sürede boşalır ve ses kesilirdi.
        /// </summary>
        public const int LookaheadSamples = SampleRate;

        /// <summary>−1 dBFS (= 0,891): sınırlayıcının dizini. Altındaki sese dokunulmaz.</summary>
        public const double CeilingKnee = 0.89;
        /// <summary>Dizinin üstündeki yumuşak payın genişliği: çıkış 0,89 + 0,109 = 0,999'u aşamaz (tam 1,0'a yaslanmaz, s16'ya çevirirken taşma olmaz).</summary>
        public const double CeilingHeadroom = 0.109;

        private static readonly double KneeAsFloat = (float)CeilingKnee;   // 0,89f: float örnek tam dizindeyse dokunulmaz

        // Sınırlayıcı süreleri: dinleme payını (kazanç azaltma) çabuk kapatır, yavaş açar
        private const double AttackSeconds = 0.0003;    // 0,3 ms: tepe gelince kazanç çabucak iner
        private const double EnvelopeReleaseSeconds = 0.08;
        private const double GainReleaseSeconds = 0.10;

        private readonly IAudioSource _source;
        private readonly Dictionary<string, ClipState> _states = new Dictionary<string, ClipState>(StringComparer.Ordinal);
        private readonly HashSet<string> _warned = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<EngineError> _warnings = new List<EngineError>();
        private readonly object _warnLock = new object();
        private float[] _scratch = new float[0];
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Entry> _toOpen = new List<Entry>();
        private int _block;

        // Sınırlayıcı durumu (bloklar arası sürer; ardışık olmayan bir yere atlanınca sıfırlanır)
        private double _env;
        private double _gain = 1.0;
        private long _nextSample = long.MinValue;
        private readonly double _attackCoef = 1.0 - Math.Exp(-1.0 / (AttackSeconds * SampleRate));
        private readonly double _envDecay = Math.Exp(-1.0 / (EnvelopeReleaseSeconds * SampleRate));
        private readonly double _gainReleaseCoef = 1.0 - Math.Exp(-1.0 / (GainReleaseSeconds * SampleRate));

        private volatile AudioLevels _levels;
        private volatile bool _cancelled;
        private readonly List<IAudioStream> _live = new List<IAudioStream>();   // Cancel için açık akışlar (kilit altında)
        private readonly object _liveLock = new object();

        private sealed class ClipState
        {
            public IAudioStream Stream;
            public long NextSample;      // akışın vereceği sıradaki proje örneği
            public bool Dead;            // kaynak bozuk/açılamadı: bu imzayla bir daha denenmez
            public bool Eof;             // akış (sorunsuz) bitti: kalan sessizlik
            public string Signature;
            public int LastBlock = -1;
        }

        private sealed class Entry
        {
            public Track Track;
            public int TrackIndex;
            public ClipItem Clip;
            public MediaRef Media;
            public double TrackGain;
            public ClipState State;
            public long From, To;        // bu bloğun içinde çalınacak proje örnekleri [From, To)
            public string Signature;
            public bool NeedOpen;
            public bool Prefetch;        // yalnız önden açılacak: bu blokta okunmaz
            public string OpenError;
            public TransitionWindow XIn, XOut;   // G53: bu klip bir geçişin giren / çıkan klibiyse o geçişin penceresi (çapraz sönüm); yoksa null
            public double ReverseOffsetMs;       // G68: ters klipte kopya içindeki başlangıç kayması
        }

        // G68: ters klibin kaynak hesabı blok başına yeniden yapılmasın (dosya bilgisi okunur): klip kimliği + kaynak imzasıyla önbellek
        private readonly Dictionary<string, KeyValuePair<string, ReverseSource>> _reverse = new Dictionary<string, KeyValuePair<string, ReverseSource>>(StringComparer.Ordinal);

        private ReverseSource ReverseFor(ProjectDocument doc, ClipItem c)
        {
            MediaRef m = doc.FindMedia(c.Media);
            string signature = (m != null ? m.Path : null) + "|" + c.InMs + "|" + c.OutMs + "|" + doc.Fps;
            KeyValuePair<string, ReverseSource> known;
            if (_reverse.TryGetValue(c.Id, out known) && known.Key == signature) return known.Value;
            ReverseSource s = ReverseSources.Describe(doc, c);
            _reverse[c.Id] = new KeyValuePair<string, ReverseSource>(signature, s);
            return s;
        }

        public AudioMixer(IAudioSource source)
        {
            if (source == null) throw new ArgumentNullException("source");
            _source = source;
        }

        /// <summary>Ana ses çarpanı (çıkışın en sonunda, sınırlayıcıdan önce). 1 = olduğu gibi.</summary>
        public float MasterGain { get; set; } = 1f;

        /// <summary>Son bloğun ölçümleri (hiç blok yoksa null). Başka iş parçacığından okunabilir.</summary>
        public AudioLevels Levels { get { return _levels; } }

        /// <summary>Şimdiye kadar biriken uyarıların kopyası (aynı klip için aynı uyarı bir kez).</summary>
        public List<EngineError> GetWarnings()
        {
            lock (_warnLock) return new List<EngineError>(_warnings);
        }

        public event Action<EngineError> WarningAdded;

        /// <summary>
        /// startMs'ten (proje zamanı) frameCount örnek çerçevesini buffer'a yazar (araya geçmeli L R; buffer en az frameCount*2 uzunlukta).
        /// Önceki içerik silinir. 1 ms = 48 örnek olduğundan startMs örnek başına tam oturur.
        /// </summary>
        public void Render(ProjectDocument doc, long startMs, int frameCount, float[] buffer)
        {
            RenderSamples(doc, startMs * SamplesPerMs, frameCount, buffer);
        }

        /// <summary>Örnek-doğru sürüm: startSample = proje başından örnek sayısı (48 kHz).</summary>
        public void RenderSamples(ProjectDocument doc, long startSample, int frameCount, float[] buffer)
        {
            if (doc == null) throw new ArgumentNullException("doc");
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (frameCount < 0 || buffer.Length < frameCount * 2)
                throw new ArgumentException("Tampon küçük: " + buffer.Length + " örnek var, en az " + (frameCount * 2) + " gerekir (" + frameCount + " çerçeve × 2 kanal).", "buffer");
            if (startSample < 0) throw new ArgumentOutOfRangeException("startSample", "Başlangıç 0 ya da büyük olmalı (verilen " + startSample + ").");

            _block++;
            Array.Clear(buffer, 0, frameCount * 2);
            if (_scratch.Length < frameCount * 2) _scratch = new float[frameCount * 2];   // yalnız ilk (ya da daha büyük) blokta ayrılır

            // Limiter ancak kesintisiz akışta anlamlı: atlama olduysa dinlenmiş duruma dön
            if (startSample != _nextSample) { _env = 0.0; _gain = 1.0; }

            long endSample = startSample + frameCount;
            bool anySolo = false;
            foreach (Track t in doc.Tracks) if (t.HasAudioSettings && t.Solo) { anySolo = true; break; }

            var trackIds = new List<string>();
            var trackPeaks = new List<float>();
            _entries.Clear();
            _toOpen.Clear();

            for (int ti = 0; ti < doc.Tracks.Count; ti++)
            {
                Track t = doc.Tracks[ti];
                if (!t.HasAudioSettings) continue;
                int slot = trackIds.Count;
                trackIds.Add(t.Id);
                trackPeaks.Add(0f);
                double trackGain = t.Muted ? 0.0 : (anySolo && !t.Solo ? 0.0 : t.Volume);
                foreach (ClipItem c in t.Clips)
                {
                    long cs = c.StartMs * SamplesPerMs;
                    long ce = Timeline.ClipEndMs(c) * SamplesPerMs;
                    // G53: geçişli klibin sesi kesmenin ÖTE yanına uzatılır (giren klip kesmeden önce, çıkan klip kesmeden sonra çalar) ki iki ses gerçekten
                    // üst üste binip çapraz sönsün. Kaynakta pay yoksa (klip medyanın başında/sonunda) uzatma o kadar kısalır.
                    TransitionWindow xin = null, xout = null;
                    if (t.Transitions.Count > 0)
                        foreach (TransitionItem tr in t.Transitions)
                        {
                            if (tr.ToClip != c.Id && tr.FromClip != c.Id) continue;
                            TransitionWindow w = TransitionRules.Window(t, tr);
                            if (w == null) continue;
                            if (w.To == c) xin = w; else xout = w;
                        }
                    if ((xin != null || xout != null) && !c.Reverse)   // G68: ters klibin kopyasında kesmenin ötesi için pay yok
                    {
                        MediaRef xm = doc.FindMedia(c.Media);
                        if (xin != null)
                        {
                            long pre = Math.Min(xin.CutMs - xin.StartMs, (long)Math.Floor(c.InMs / c.Speed));   // kaynakta başın önünde kalan pay
                            cs = (c.StartMs - Math.Max(0, pre)) * SamplesPerMs;
                        }
                        if (xout != null && xm != null && xm.DurationMs > 0)
                        {
                            long tail = Math.Min(xout.EndMs - xout.CutMs, (long)Math.Floor((xm.DurationMs - c.OutMs) / c.Speed));   // kaynakta sonun ötesinde kalan pay
                            ce = (Timeline.ClipEndMs(c) + Math.Max(0, tail)) * SamplesPerMs;
                        }
                    }
                    if (ce <= startSample || cs >= endSample + LookaheadSamples) continue;
                    bool prefetch = cs >= endSample;                          // henüz başlamadı, yakında başlayacak
                    if (c.IsImage) continue;                                  // görüntü klibi sessizdir
                    MediaRef media = doc.FindMedia(c.Media);
                    if (media == null || !HasAudio(media)) continue;
                    if (HasKeyframedSpeed(c))
                    {
                        AddWarningOnce("speed|" + c.Id, new EngineError(AudioWarningCodes.SpeedKeyframed,
                            Msg.T("engine.audio.text", "'{0}': {1}", c.Id, AudioWarningCodes.SpeedKeyframedMessage), Msg.T("engine.audio.removeTheSpeedCurveYouGave", "setKeyframe ile verdiğiniz hız eğrisini kaldırın (clearKeyframes, path \"speed\") ve setClip ile sabit hız verin"), c.Id + ".speed"));
                        continue;
                    }
                    if (trackGain <= 0.0) continue;                          // susmuş iz: kaynağı hiç okuma (ffmpeg başlatma)
                    double reverseOffsetMs = 0.0;
                    if (c.Reverse)
                    {
                        // G68 ters klip: ses de ters çalışma kopyasından (areverse'lü) okunur; kopya hazır değilse bu blokta sessiz
                        ReverseSource rs = ReverseFor(doc, c);
                        if (rs == null) continue;
                        if (!rs.IsReady)
                        {
                            AddWarningOnce("reverse|" + c.Id, new EngineError(ErrorCodes.MediaDecodeWarning,
                                Msg.T("engine.audio.theReversedWorkingCopyIsNot", "'{0}': ters çalışma kopyası henüz hazır değil, ters klibin sesi şimdilik sessiz.", c.Id), Msg.T("engine.audio.theSoundComesBackWhenPreparation", "hazırlık bitince ses kendiliğinden gelir; dışa aktarma kopyayı önceden hazırlar"), c.Id + ".reverse"));
                            continue;
                        }
                        reverseOffsetMs = TimeMap.MsOfFrame(rs.Request.Fps, rs.EndFrame) - c.OutMs;   // kopyanın 0. anı = kaynakta bu kare sonu
                        media = rs.AsMedia();
                    }
                    var e = new Entry
                    {
                        Track = t, TrackIndex = slot, Clip = c, Media = media, TrackGain = trackGain, XIn = xin, XOut = xout,
                        From = Math.Max(startSample, cs), To = Math.Min(endSample, ce), Prefetch = prefetch, ReverseOffsetMs = reverseOffsetMs,
                        Signature = (media.Path ?? media.Id) + "|" + c.StartMs + "|" + c.InMs + "|" + c.OutMs + "|" + c.Speed.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + (c.Reverse ? "|ters" : "")
                    };
                    _entries.Add(e);
                }
            }

            // Hangi akışlar yeniden açılmalı: yeni klip, imzası değişen klip (taşındı/kırpıldı/hız) ya da ardışık olmayan konum (atlama)
            foreach (Entry e in _entries)
            {
                ClipState st;
                if (!_states.TryGetValue(e.Clip.Id, out st)) { st = new ClipState(); _states[e.Clip.Id] = st; }
                if (st.Signature != e.Signature)
                {
                    DisposeStream(st);
                    st.Signature = e.Signature;
                    st.Dead = false;
                    st.Eof = false;
                }
                e.State = st;
                st.LastBlock = _block;
                if (st.Dead || st.Eof && st.NextSample == e.From) continue;
                if (st.Stream == null || st.NextSample != e.From)
                {
                    DisposeStream(st);
                    st.Eof = false;
                    e.NeedOpen = true;
                    _toOpen.Add(e);
                }
            }

            OpenStreams(_toOpen);

            // Bu blokta kullanılmayan akışları kapat (klip bitti, iz susturuldu, klip silindi): ffmpeg süreçleri sızmasın
            List<string> stale = null;
            foreach (KeyValuePair<string, ClipState> kv in _states)
                if (kv.Value.LastBlock != _block) (stale ?? (stale = new List<string>())).Add(kv.Key);
            if (stale != null)
                foreach (string id in stale) { DisposeStream(_states[id]); _states.Remove(id); }

            float master = MasterGain;
            foreach (Entry e in _entries)
            {
                ClipState st = e.State;
                if (e.Prefetch || st.Dead || st.Stream == null) continue;
                int n = (int)(e.To - e.From);
                int got = 0;
                if (!st.Eof)
                {
                    got = st.Stream.Read(_scratch, 0, n);
                    st.NextSample = e.From + got;
                    if (got < n)
                    {
                        // Akış bitti. Kesik/bozuk dosya mı, yoksa ses gerçekten bu kadar mı? Bozuksa klip susar + uyarı, karıştırma sürer.
                        string problem = _cancelled ? null : st.Stream.Problem();   // iptalde ffmpeg bizim öldürdüğümüzdür: sorun sayılmaz
                        if (_cancelled) { st.Eof = true; st.NextSample = e.To; }
                        else if (problem != null)
                        {
                            st.Dead = true;
                            AddWarningOnce("src|" + e.Clip.Id, new EngineError(ErrorCodes.MediaDecodeWarning,
                                Msg.T("engine.audio.theAudioOfClipCouldNot", "'{0}' klibinin sesi okunamadı, klip sessiz: {1}", e.Clip.Id, problem),
                                Msg.T("engine.audio.theAudioSourceFileMayBe", "ses kaynağı dosyası kesik ya da bozuk olabilir; dosyayı yeniden içe aktarın ya da değiştirin"), e.Clip.Id));
                        }
                        else { st.Eof = true; st.NextSample = e.To; }   // kalan sessizlik: konum akıyormuş gibi sürer, her blokta yeniden açılmaz
                    }
                }
                if (got <= 0) continue;
                float peak = AddClip(e, got, buffer, startSample, master);
                if (peak > trackPeaks[e.TrackIndex]) trackPeaks[e.TrackIndex] = peak;
            }

            float preLimiter, post;
            Limit(buffer, frameCount, out preLimiter, out post);
            _nextSample = endSample;

            _levels = new AudioLevels
            {
                TrackIds = trackIds.ToArray(),
                TrackPeaks = trackPeaks.ToArray(),
                MasterPeak = post,
                Limiting = preLimiter > CeilingKnee,
                AtSample = startSample
            };
        }

        // ---------------------------------------------------------------- Kazanç ve toplama

        /// <summary>
        /// Klibin okunan örneklerini kazançla çarpıp buffer'a EKLER. Kazanç 1 ms'lik düğümlerde hesaplanır, düğümler arasında doğrusal geçilir.
        /// Dönüş: eklenen sesin tepe değeri (iz göstergesi için).
        /// </summary>
        private float AddClip(Entry e, int got, float[] buffer, long blockStart, float master)
        {
            ClipItem c = e.Clip;
            List<Keyframe> volKeys;
            c.Animations.TryGetValue("volume", out volKeys);
            long len = Timeline.ClipLengthMs(c);
            double trackMaster = e.TrackGain * master;

            long k = e.From / SamplesPerMs;
            double g0 = KnotGain(c, volKeys, len, k) * trackMaster * CrossGain(e, k);
            double g1 = KnotGain(c, volKeys, len, k + 1) * trackMaster * CrossGain(e, k + 1);
            int dst = (int)(e.From - blockStart) * 2;
            float peak = 0f;
            for (int i = 0; i < got; i++)
            {
                long s = e.From + i;
                long kk = s / SamplesPerMs;
                if (kk != k)
                {
                    // Sonraki düğüme geçildi (bir ms ilerledi): eski sağ düğüm yeni sol düğüm olur, yeni sağ düğüm hesaplanır
                    if (kk == k + 1) g0 = g1; else g0 = KnotGain(c, volKeys, len, kk) * trackMaster * CrossGain(e, kk);
                    g1 = KnotGain(c, volKeys, len, kk + 1) * trackMaster * CrossGain(e, kk + 1);
                    k = kk;
                }
                float f = (s - kk * SamplesPerMs) / (float)SamplesPerMs;       // düğümler arasında nerede (0..1)
                float g = (float)(g0 + (g1 - g0) * f);
                float l = _scratch[i * 2] * g;
                float r = _scratch[i * 2 + 1] * g;
                buffer[dst + i * 2] += l;
                buffer[dst + i * 2 + 1] += r;
                float al = l < 0 ? -l : l, ar = r < 0 ? -r : r;
                if (al > peak) peak = al;
                if (ar > peak) peak = ar;
            }
            return peak;
        }

        /// <summary>G53: geçiş çapraz sönümü kazancı (eşit güç: çıkan cos, giren sin). Geçişsiz klipte 1 (ek maliyet yok).</summary>
        private static double CrossGain(Entry e, long projectMs)
        {
            double g = 1.0;
            if (e.XIn != null) g *= TransitionRules.AudioGain(e.XIn, false, projectMs);
            if (e.XOut != null) g *= TransitionRules.AudioGain(e.XOut, true, projectMs);
            return g;
        }

        /// <summary>
        /// Klibin zaman çizgisindeki k. milisaniyesindeki (proje zamanı) kazancı: klip volume (keyframe'li) × giriş sönmesi × çıkış sönmesi.
        /// Sönme eğrisi "smooth" (yavaş kalkar, ortada hızlanır, yavaş oturur): kulak ses düzeyini doğrusal değil logaritmik duyar, doğrusal
        /// sönme sesi ilk anda çok çabuk gelmiş/son anda çok geç bitmiş gösterir; smooth hem uçlarda sakin hem ortada dengeli bir his verir.
        /// </summary>
        internal static double KnotGain(ClipItem c, List<Keyframe> volumeKeys, long clipLengthMs, long projectMs)
        {
            long local = projectMs - c.StartMs;
            if (local < 0) local = 0;
            double g = Animatable.Evaluate(c.Volume, volumeKeys, (double)local);
            if (c.FadeInMs > 0 && local < c.FadeInMs)
                g *= Animatable.Progress("smooth", (double)local / c.FadeInMs);
            if (c.FadeOutMs > 0)
            {
                long remaining = clipLengthMs - local;               // klibin bitimine kalan süre
                if (remaining < 0) remaining = 0;
                if (remaining < c.FadeOutMs)
                    g *= Animatable.Progress("smooth", (double)remaining / c.FadeOutMs);
            }
            return g;
        }

        // ---------------------------------------------------------------- Sınırlayıcı

        /// <summary>
        /// Yumuşak tavan (tek örnek): |x| ≤ 0,89 → aynen; üstü 0,89 + 0,109·tanh((|x|−0,89)/0,109), işaret korunur.
        /// Neden yumuşak: sert kırpma (x'i ±1'e kesmek) dalgayı kare dalgaya yaklaştırır; kare dalganın tek harmonikleri
        /// "cızırtı/çatırtı" diye duyulur. tanh eğrisi dizinde teğet başlar ve 0,999'a yavaşça yaklaşır, harmonikleri çok daha az üretir.
        /// (Işık efektlerindeki yumuşak tavanla aynı fikir.)
        /// </summary>
        public static float SoftCeiling(float x)
        {
            double a = x < 0 ? -(double)x : x;
            if (a <= KneeAsFloat) return x;          // dizin (float olarak) ve altı BİT BİT aynen
            double y = CeilingKnee + CeilingHeadroom * Math.Tanh((a - CeilingKnee) / CeilingHeadroom);
            return (float)(x < 0 ? -y : y);
        }

        /// <summary>
        /// Ana çıkış sınırlayıcısı. İKİ aşama:
        /// 1) Kazanç azaltma: tepeyi izleyen bir zarf (anında yükselir, 80 ms'de söner) 0,89'u aşarsa ses TÜMÜYLE o oranda kısılır
        ///    (kazanç = 0,89 / zarf), kısılma 0,3 ms'de iner, 100 ms'de açılır. Ses dalgasının ŞEKLİ korunur, yalnız boyu küçülür:
        ///    sabit bir ton yarım boyla aynı tondur. Kare dalga ancak kazanç tepelerde çok hızlı oynarsa oluşur; burada yavaş olduğundan olmaz.
        /// 2) <see cref="SoftCeiling"/>: kısılma gecikmesinde (ilk 0,3 ms) kaçan tepeleri yumuşakça tutar; hiçbir örnek 0,999'u aşmaz.
        /// Dizinin altındaki ses hiç kısılmamışsa BİT BİT aynen geçer.
        /// </summary>
        private void Limit(float[] buffer, int frameCount, out float preLimiterPeak, out float outPeak)
        {
            float pre = 0f, post = 0f;
            double env = _env, gain = _gain;
            for (int i = 0; i < frameCount; i++)
            {
                float l = buffer[i * 2], r = buffer[i * 2 + 1];
                float al = l < 0 ? -l : l, ar = r < 0 ? -r : r;
                float p = al > ar ? al : ar;
                if (p > pre) pre = p;

                env = p > env ? p : env * _envDecay;
                double target = env > CeilingKnee ? CeilingKnee / env : 1.0;
                if (target < gain) gain += (target - gain) * _attackCoef;
                else if (gain < 1.0)
                {
                    gain += (target - gain) * _gainReleaseCoef;
                    if (gain > 1.0 - 1e-9) gain = 1.0;               // toplamda 1'e tam otursun
                }

                if (gain != 1.0) { l = (float)(l * gain); r = (float)(r * gain); }
                l = SoftCeiling(l);
                r = SoftCeiling(r);
                buffer[i * 2] = l;
                buffer[i * 2 + 1] = r;
                float ol = l < 0 ? -l : l, orr = r < 0 ? -r : r;
                if (ol > post) post = ol;
                if (orr > post) post = orr;
            }
            _env = env;
            _gain = gain;
            preLimiterPeak = pre;
            outPeak = post;
        }

        // ---------------------------------------------------------------- Akışlar

        private bool HasAudio(MediaRef media)
        {
            if (media.Kind == MediaRef.AudioKind) return true;
            if (media.Kind != MediaRef.VideoKind) return false;
            if (media.HasAudio.HasValue) return media.HasAudio.Value;
            return _source.HasAudio(media);     // bilinmiyor: kaynak bir kez ffprobe ile öğrenir, belgeye YAZILMAZ
        }

        private static bool HasKeyframedSpeed(ClipItem c)
        {
            List<Keyframe> keys;
            return c.Animations.TryGetValue("speed", out keys) && keys != null && keys.Count > 0;
        }

        /// <summary>Gereken akışları açar; birden fazlaysa PARALEL (her ffmpeg başlatması onlarca ms sürer: atlamada gecikme klip sayısıyla artmasın).</summary>
        private void OpenStreams(List<Entry> list)
        {
            if (list.Count == 0) return;
            if (list.Count == 1) OpenOne(list[0]);
            else
            {
                var tasks = new Task[list.Count];
                for (int i = 0; i < list.Count; i++)
                {
                    Entry e = list[i];
                    tasks[i] = Task.Factory.StartNew(() => OpenOne(e), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                }
                Task.WaitAll(tasks);
            }
            foreach (Entry e in list)
            {
                if (e.State.Stream != null) continue;
                e.State.Dead = true;
                AddWarningOnce("open|" + e.Clip.Id, new EngineError(ErrorCodes.MediaDecodeWarning,
                    Msg.T("engine.audio.couldNotOpenTheClipAudio", "'{0}' klibinin sesi açılamadı, klip sessiz: {1}", e.Clip.Id, e.OpenError != null ? (MessageText)e.OpenError : Msg.T("engine.audio.unknownReason", "bilinmeyen neden")),
                    Msg.T("engine.audio.checkThatTheMediaFileIs", "medya dosyasının yerinde olduğunu ve sesi olduğunu kontrol edin"), e.Clip.Id));
            }
        }

        private void OpenOne(Entry e)
        {
            ClipItem c = e.Clip;
            // Atlama noktasının klip içindeki yeri (ms) → kaynaktaki yer = in + yerel × hız. Hız sabit olduğundan (keyframe'li hız elenmişti) bu kesin.
            double localMs = e.From / (double)SamplesPerMs - c.StartMs;   // G53: giren klibin geçiş payında eksi olabilir (başın önünden okunur)
            double sourceMs = Math.Max(0.0, c.InMs + localMs * c.Speed);
            if (sourceMs > c.OutMs && e.XOut == null) sourceMs = c.OutMs;   // çıkan klibin geçiş payı OutMs'in ötesinden okunur
            if (c.Reverse) sourceMs = Math.Max(0.0, e.ReverseOffsetMs + Math.Min(localMs * c.Speed, c.OutMs - c.InMs));   // G68: kopya düz akar
            string error;
            IAudioStream s = _source.Open(e.Media, sourceMs, c.Speed, out error);
            e.OpenError = error;
            if (s != null) lock (_liveLock) _live.Add(s);
            e.State.Stream = s;
            e.State.NextSample = e.From;
        }

        private void DisposeStream(ClipState st)
        {
            if (st.Stream != null) { Forget(st.Stream); try { st.Stream.Dispose(); } catch (Exception) { } st.Stream = null; }
        }

        private void Forget(IAudioStream s)
        {
            lock (_liveLock) _live.Remove(s);
        }

        /// <summary>
        /// BAŞKA iş parçacığından: Render'ın içinde bekleyen okumaları çözer (kaynak süreçleri öldürülür). Sonra karıştırıcı yalnız Dispose edilir.
        /// Önizlemede atlama/durdurma sırasında besleyici iş parçacığı ffmpeg beklerken takılmasın diye.
        /// </summary>
        public void Cancel()
        {
            _cancelled = true;
            IAudioStream[] snapshot;
            lock (_liveLock) snapshot = _live.ToArray();
            foreach (IAudioStream s in snapshot) { try { s.Cancel(); } catch (Exception) { } }
        }

        private void AddWarningOnce(string key, EngineError w)
        {
            lock (_warnLock)
            {
                if (!_warned.Add(key)) return;
                _warnings.Add(w);
            }
            var h = WarningAdded;
            if (h != null) h(w);
        }

        /// <summary>Açık akışları kapatır (ffmpeg süreçleri ölür). Kaldığı yerden sürdürmek için sonraki Render yeniden açar.</summary>
        public void ReleaseStreams()
        {
            foreach (ClipState st in _states.Values) DisposeStream(st);
            _states.Clear();
            _nextSample = long.MinValue;
        }

        public void Dispose()
        {
            ReleaseStreams();
        }
    }
}
