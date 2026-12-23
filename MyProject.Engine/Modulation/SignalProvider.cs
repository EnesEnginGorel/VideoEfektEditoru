using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Effects;
using MyProject.Engine.Analysis;
using MyProject.Video.Analysis;

namespace MyProject.Engine.Modulation
{
    /// <summary>
    /// G60: modülatörlerin sinyallerini üretir. Proje başına BİR KEZ kurulur (Compositor.Prepare): analysis.json'ları okur, vuruşları proje zamanına
    /// çevirir, ses düzeyi zarflarını yumuşatır. Sonra Signal/Value kare başına YALNIZ okur (bellek ayırma yok, saat yok, rastgelelik yok):
    /// aynı proje + aynı analysis.json + aynı zaman → aynı sayı. Rastgele erişimlidir (önizlemede atlayıp geri sarmak sorun olmaz): hiçbir sinyal
    /// "önceki kareye" bağlı değil.
    ///
    /// Analiz render sırasında HESAPLANMAZ (ffmpeg yok): yalnızca önbellekteki geçerli analysis.json okunur. Yoksa uyarı verilir ve o sinyal 0 olur.
    /// </summary>
    public sealed class SignalProvider
    {
        private readonly Dictionary<ModulatorSpec, Compiled> _compiled = new Dictionary<ModulatorSpec, Compiled>();

        /// <summary>Kurulum sırasında oluşan uyarılar (analiz yok, medya yok…); MODULATOR_* kodlu.</summary>
        public List<EngineError> Warnings { get; } = new List<EngineError>();

        private SignalProvider() { }

        // ---------------------------------------------------------------- Belgede modülatör ara

        /// <summary>Belgede keyframe/modülatör taşıyabilen her öğe (efektler, klipler, klip efektleri, yazılar, kamera).</summary>
        public static IEnumerable<IAnimatable> Owners(ProjectDocument doc)
        {
            foreach (Track t in doc.Tracks)
            {
                foreach (EffectItem e in t.Items) yield return e;
                foreach (ClipItem c in t.Clips)
                {
                    yield return c;
                    if (c.Effects != null) foreach (EffectItem e in c.Effects) yield return e;
                }
                foreach (TextItem x in t.Texts) yield return x;
            }
            yield return doc.Camera;
        }

        public static bool HasModulators(ProjectDocument doc)
        {
            foreach (IAnimatable o in Owners(doc)) if (o.Modulators.Count > 0) return true;
            return false;
        }

        // ---------------------------------------------------------------- Kurulum

        /// <summary>Modülatörsüz belgede null döner (Compositor'da ek maliyet sıfır). loader null ise analiz önbellekten (AnalysisCache) okunur.</summary>
        public static SignalProvider Create(ProjectDocument doc, Func<MediaRef, MediaAnalysis> loader = null)
        {
            if (!HasModulators(doc)) return null;
            if (loader == null) loader = CachedAnalysis;
            var p = new SignalProvider();
            var analyses = new Dictionary<string, MediaAnalysis>(StringComparer.Ordinal);
            var warned = new HashSet<string>(StringComparer.Ordinal);
            var beatCache = new Dictionary<string, BeatTrack>(StringComparer.Ordinal);
            var levelCache = new Dictionary<string, float[]>(StringComparer.Ordinal);

            foreach (IAnimatable owner in Owners(doc))
                foreach (ModulatorSpec m in owner.Modulators)
                {
                    var c = new Compiled();
                    p._compiled[m] = c;
                    if (!m.NeedsAnalysis) continue;   // lfo/noise: analiz istemez

                    MediaRef media = ResolveMedia(doc, m, p.Warnings, warned);
                    if (media == null) continue;
                    MediaAnalysis a;
                    if (!analyses.TryGetValue(media.Id, out a)) { a = ManualTempo.Apply(media, loader(media)); analyses[media.Id] = a; }   // G99: elle tempo
                    if (a == null)
                    {
                        Warn(p, warned, "MODULATOR_NO_ANALYSIS|" + media.Id, Msg.T("engine.signal.noAnalysisForTheModulatorSignal", "{0} için analiz yok; modülatör sinyali 0 sayılıyor (efekt çalışır ama müziği izlemez).", media.Id),
                            Msg.T("engine.signal.runVfxcliAnalyzeInTheEditor", "vfxcli analyze çalıştırın (editörde: Vuruşlar → analiz) ve yeniden çizin; analiz dosyası: {0}", MediaAnalysis.SidecarPath(media.Path ?? "")));
                        continue;
                    }
                    if (!a.HasAudio)
                    {
                        Warn(p, warned, "MODULATOR_NO_AUDIO|" + media.Id, Msg.T("engine.signal.theMediaHasNoAudioTrack", "{0} medyasında ses izi yok; modülatör sinyali 0 sayılıyor.", media.Id), Msg.T("engine.signal.pickAMediaWithAudioModulator", "ses taşıyan bir medya seçin (modulator.media) ya da müzik ekleyin"));
                        continue;
                    }

                    if (m.Source == ModulatorSpec.Beat)
                    {
                        string key = media.Id + "|" + m.Every + "|" + m.AccentsOnly;
                        BeatTrack bt;
                        if (!beatCache.TryGetValue(key, out bt)) { bt = BuildBeats(doc, media, a, m); beatCache[key] = bt; }
                        c.Beats = bt;
                        if (bt.Times.Length == 0)
                            Warn(p, warned, "MODULATOR_NO_BEATS|" + key, m.AccentsOnly ? Msg.T("engine.signal.noBeatsWithAccentsOnly", "{0} için bu ayarla (every {1}, yalnız vurgular) projede hiç vuruş yok; sinyal 0.", media.Id, m.Every) : Msg.T("engine.signal.noBeatsWithTheseSettings", "{0} için bu ayarla (every {1}) projede hiç vuruş yok; sinyal 0.", media.Id, m.Every),
                                Msg.T("engine.signal.theClipMayBeTrimmedConfidence", "klip kırpılmış olabilir, güven düşük olabilir (vfxcli beats) ya da accentsOnly çok seçici"));
                    }
                    else
                    {
                        string key = media.Id + "|" + m.Band + "|" + m.SmoothMs;
                        float[] series;
                        if (!levelCache.TryGetValue(key, out series)) { series = BuildLevel(a, m.Band, m.SmoothMs); levelCache[key] = series; }
                        c.Level = series;
                        c.StepMs = a.Levels != null ? a.Levels.StepMs : LevelEnvelope.DefaultStepMs;
                        c.Clips = ClipsOf(doc, media.Id);
                        c.Ends = c.Clips.Select(k => (long)Timeline.ClipEndMs(k)).ToArray();   // klip bitişleri bir kez hesaplanır (hız eğrisi varsa pahalı)
                    }
                }
            return p;
        }

        private static void Warn(SignalProvider p, HashSet<string> warned, string key, MessageText message, MessageText hint)
        {
            if (!warned.Add(key)) return;
            p.Warnings.Add(new EngineError(key.Substring(0, key.IndexOf('|')), message, hint, "modulators"));
        }

        /// <summary>
        /// Modülatörün medyası: media verilmişse o (havuzda yoksa uyarı); verilmemişse projedeki İLK ses taşıyan medya — önce müzik (ses medyası),
        /// yoksa sesi olan ilk video. Hiçbiri yoksa uyarı.
        /// </summary>
        public static MediaRef ResolveMedia(ProjectDocument doc, ModulatorSpec m, List<EngineError> warnings, HashSet<string> warned)
        {
            if (m.Media != null)
            {
                MediaRef found = doc.FindMedia(m.Media);
                if (found == null && warned != null && warned.Add("MODULATOR_NO_MEDIA|" + m.Media))
                    warnings.Add(new EngineError("MODULATOR_NO_MEDIA", Msg.T("engine.signal.theModulatorMediaIsNotIn", "Modülatörün medyası '{0}' havuzda yok; sinyal 0 sayılıyor.", m.Media),
                        Suggest.Hint(m.Media, doc.MediaPool.Select(x => x.Id), Msg.T("engine.label.poolMedia", "havuzdaki medyalar")), "modulators"));
                return found;
            }
            MediaRef pick = doc.MediaPool.FirstOrDefault(x => x.Kind == MediaRef.AudioKind)
                ?? doc.MediaPool.FirstOrDefault(x => x.Kind == MediaRef.VideoKind && x.HasAudio != false);
            if (pick == null && warned != null && warned.Add("MODULATOR_NO_AUDIO|*"))
                warnings.Add(new EngineError("MODULATOR_NO_AUDIO", Msg.T("engine.signal.theProjectHasNoMediaWith", "Projede ses taşıyan medya yok; müziğe bağlı modülatörün sinyali 0 sayılıyor."), Msg.T("engine.signal.addAMusicVideoFileAddmedia", "bir müzik/video dosyası ekleyin (addMedia)"), "modulators"));
            return pick;
        }

        // ---------------------------------------------------------------- Vuruş izi

        private sealed class BeatTrack
        {
            public long[] Times = new long[0];
            public double[] Strength = new double[0];
        }

        /// <summary>
        /// Medyanın vuruşlarını proje zamanına çevirir (her klip için: klip başlangıcı + kırpma + hız) ve "her N'inci / yalnız vurgular" süzgecini uygular
        /// (BeatPlacement.Select ile aynı kural: ilk downbeat'ten sayılır). Sessize alınmış iz YOK SAYILMAZ: modülatör görsel bir efekttir,
        /// müziği önizlemede kısmış olmak görüntüyü değiştirmemeli.
        /// </summary>
        private static BeatTrack BuildBeats(ProjectDocument doc, MediaRef media, MediaAnalysis a, ModulatorSpec m)
        {
            var all = new List<ProjectBeat>();
            foreach (Track t in doc.Tracks)
                foreach (ClipItem clip in t.Clips)
                {
                    if (clip.Media != media.Id || clip.IsImage) continue;
                    foreach (BeatInfo b in a.Beats)
                    {
                        long? at = ProjectAnalysis.SourceToProjectMs(clip, b.AtMs);
                        if (at.HasValue) all.Add(new ProjectBeat { AtMs = at.Value, Strength = b.Strength, Downbeat = b.Downbeat, Accent = b.Accent, MediaId = media.Id });
                    }
                }
            all = all.OrderBy(b => b.AtMs).ToList();
            List<ProjectBeat> chosen = BeatPlacement.Select(all, new BeatPlacement.Filter { Every = m.Every, AccentsOnly = m.AccentsOnly });
            var track = new BeatTrack { Times = new long[chosen.Count], Strength = new double[chosen.Count] };
            for (int i = 0; i < chosen.Count; i++) { track.Times[i] = chosen[i].AtMs; track.Strength[i] = chosen[i].Strength; }
            return track;
        }

        // ---------------------------------------------------------------- Ses düzeyi zarfı

        /// <summary>
        /// Bandın 0–255 serisini 0–1'e çevirir ve (smoothMs &gt; 0 ise) tek kutuplu alçak geçiren süzgeçten geçirir: y[i] = y[i−1] + α·(x[i] − y[i−1]),
        /// α = 1 − e^(−adım/smoothMs). Gözle: ani sıçramalar yuvarlanır; yükselirken (atak) de düşerken (bırakma) de aynı sürede izler.
        /// Seri kaynak zamanında BİR KEZ süzülür; sonradan okuma rastgele erişimlidir.
        /// </summary>
        private static float[] BuildLevel(MediaAnalysis a, string band, int smoothMs)
        {
            byte[] raw = a.Levels == null ? null : a.Levels.Band(band);
            if (raw == null) return new float[0];
            var y = new float[raw.Length];
            double alpha = smoothMs <= 0 ? 1.0 : 1.0 - Math.Exp(-(double)a.Levels.StepMs / smoothMs);
            double prev = raw.Length > 0 ? raw[0] / 255.0 : 0.0;
            for (int i = 0; i < raw.Length; i++)
            {
                double x = raw[i] / 255.0;
                prev = prev + alpha * (x - prev);
                y[i] = (float)prev;
            }
            return y;
        }

        private static ClipItem[] ClipsOf(ProjectDocument doc, string mediaId)
        {
            var list = new List<ClipItem>();
            foreach (Track t in doc.Tracks)
                foreach (ClipItem c in t.Clips)
                    if (c.Media == mediaId && !c.IsImage) list.Add(c);
            return list.ToArray();
        }

        // ---------------------------------------------------------------- Değerlendirme (kare başına, ayırmasız)

        private sealed class Compiled
        {
            public BeatTrack Beats;
            /// <summary>Vuruşların kareye oturmuş anları (yalnız çizimde; null = Beats.Times).</summary>
            public double[] BeatFrameMs;
            public float[] Level;
            public int StepMs;
            public ClipItem[] Clips;
            public long[] Ends;
        }

        private FrameGrid _grid;

        /// <summary>
        /// G100: çizim için vuruş anlarını ve klip başlarını en yakın kareye oturtur (efektlerle aynı kural). Yoksa 67 ms'deki vuruşun tepesi
        /// 30 fps'te 66,67 ms'deki kareyi kaçırır, sinyal bir kare geç ve tepesiz başlardı.
        /// </summary>
        internal void SnapToFrames(FrameGrid grid)
        {
            _grid = grid;
            var done = new Dictionary<BeatTrack, double[]>();
            foreach (Compiled c in _compiled.Values)
            {
                if (c.Beats == null) continue;
                double[] snapped;
                if (!done.TryGetValue(c.Beats, out snapped)) done[c.Beats] = snapped = c.Beats.Times.Select(t => grid.SnapMs(t)).ToArray();
                c.BeatFrameMs = snapped;
            }
        }

        /// <summary>Sinyal: beat ve level için 0–1, lfo ve noise için −1–1. Analiz yoksa 0.</summary>
        public double Signal(ModulatorSpec m, double projectMs)
        {
            switch (m.Source)
            {
                case ModulatorSpec.Beat: return BeatSignal(m, projectMs);
                case ModulatorSpec.Level: return LevelSignal(m, projectMs);
                case ModulatorSpec.Lfo: return LfoSignal(m, projectMs);
                case ModulatorSpec.Noise: return NoiseSignal(m, projectMs);
            }
            return 0.0;
        }

        /// <summary>amount · sinyal(t): hedefe eklenecek miktar.</summary>
        public double Value(ModulatorSpec m, double projectMs)
        {
            return m.Amount * Signal(m, projectMs);
        }

        /// <summary>
        /// Hedefin değerine (taban/keyframe sonucu v) bu öğenin o yola bağlı modülatörlerini ekler ve hedefin aralığına kıstırır.
        /// Aralık dışı TABAN değer (ör. dosyada elle yazılmış büyük bir intensity) daralmaz: sınırlar tabanı da kapsar.
        /// Parametre yolları ("params.*") için aralığı çağıran (efektin tanımı) uygular; burada yalnız yol tablosundaki aralıklar vardır.
        /// </summary>
        public double Apply(IAnimatable owner, string path, double v, double projectMs)
        {
            List<ModulatorSpec> list = owner.Modulators;
            double add = 0;
            bool any = false;
            for (int i = 0; i < list.Count; i++)
            {
                ModulatorSpec m = list[i];
                if (m.Target != path) continue;
                add += Value(m, projectMs);
                any = true;
            }
            if (!any) return v;
            double r = v + add;
            double min, max;
            if (AnimPaths.TryRange(path, out min, out max))
                r = Math.Max(Math.Min(min, v), Math.Min(Math.Max(max, v), r));
            return r;
        }

        private double BeatSignal(ModulatorSpec m, double t)
        {
            Compiled c;
            if (!_compiled.TryGetValue(m, out c) || c.Beats == null) return 0.0;
            long[] raw = c.Beats.Times;
            double[] snapped = c.BeatFrameMs;
            int n = raw.Length;
            if (n == 0 || t < (snapped != null ? snapped[0] : raw[0])) return 0.0;
            // İkili arama: vuruş[i] ≤ t < vuruş[i+1]
            int lo = 0, hi = n - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if ((snapped != null ? snapped[mid] : raw[mid]) <= t) lo = mid; else hi = mid - 1;
            }
            double dt = t - (snapped != null ? snapped[lo] : raw[lo]);
            if (dt >= m.DecayMs) return 0.0;
            // Vuruş anında 1, decayMs sonunda 0: 1 − ilerleme(eğri). outQuad gibi "out" eğrilerde hızlı düşüp yavaş biter (vuruş hissi).
            double env = 1.0 - Easing.Progress(m.Curve, dt / m.DecayMs);
            return m.UseStrength ? env * c.Beats.Strength[lo] : env;
        }

        /// <summary>
        /// G101: [fromMs, toMs] aralığını atMs çevresindeki SIÇRAMALARIN öte yanına taşırmaz. Vuruşta sinyal 0'dan 1'e bir anda çıkar, kare ve testere dalga
        /// bir anda atlar: bunlar hareket değildir, hareket bulanıklığı iki yeri birbirine sürüklememeli. Zamanlar proje ms'si.
        /// </summary>
        internal void LimitToJumps(IAnimatable owner, string[] paths, double atMs, ref double fromMs, ref double toMs)
        {
            const double eps = 0.001;
            foreach (ModulatorSpec m in owner.Modulators)
            {
                if (Array.IndexOf(paths, m.Target) < 0) continue;
                Compiled c;
                if (m.Source == ModulatorSpec.Beat && _compiled.TryGetValue(m, out c) && c.Beats != null)
                {
                    for (int i = 0; i < c.Beats.Times.Length; i++)
                    {
                        double t = c.BeatFrameMs != null ? c.BeatFrameMs[i] : c.Beats.Times[i];
                        if (t > toMs) break;
                        Limit(t, atMs, eps, ref fromMs, ref toMs);
                    }
                }
                else if (m.Source == ModulatorSpec.Lfo && m.LfoHz > 0 && (m.LfoShape == "square" || m.LfoShape == "saw"))
                {
                    // yarım turlar: testere yalnız tek olanlarda (evre 0,5), kare dalga hepsinde atlar
                    double half = 500.0 / m.LfoHz, start = -m.LfoPhase * 1000.0 / m.LfoHz;
                    for (double k = Math.Ceiling((fromMs - start) / half); start + k * half <= toMs; k++)
                        if (m.LfoShape == "square" || k % 2 != 0) Limit(start + k * half, atMs, eps, ref fromMs, ref toMs);
                }
            }
        }

        private static void Limit(double jump, double atMs, double eps, ref double fromMs, ref double toMs)
        {
            if (jump <= atMs + eps) fromMs = Math.Max(fromMs, Math.Min(atMs, jump + eps));
            else toMs = Math.Min(toMs, jump - eps);
        }

        private double Origin(ClipItem clip) { return _grid != null ? _grid.Of(clip).OriginMs : clip.StartMs; }

        private double LevelSignal(ModulatorSpec m, double t)
        {
            Compiled c;
            if (!_compiled.TryGetValue(m, out c) || c.Level == null || c.Level.Length == 0 || c.Clips == null) return 0.0;
            // Proje anını kaynak (medya) anına çevir: bu medyayı o anda gösteren/çalan ilk klip
            ClipItem clip = null;
            for (int i = 0; i < c.Clips.Length; i++)
            {
                ClipItem k = c.Clips[i];
                double from = Origin(k), to = _grid != null ? _grid.SnapMs(c.Ends[i]) : c.Ends[i];
                if (t >= from && t < to) { clip = k; break; }
            }
            if (clip == null) return 0.0;
            double local = t - Origin(clip);
            double src;
            List<Keyframe> keys;
            if (clip.Animations.TryGetValue("speed", out keys) && keys.Count > 0) src = clip.InMs + Animatable.Integrate(clip.Speed, keys, local);
            else src = clip.InMs + clip.Speed * local;
            src = Math.Min(Math.Max(src, clip.InMs), clip.OutMs);
            // Seriyi iki komşu örnek arasında doğrusal oku
            double pos = src / c.StepMs;
            int i0 = (int)pos;
            if (i0 >= c.Level.Length - 1) return c.Level[c.Level.Length - 1];
            double f = pos - i0;
            return c.Level[i0] + (c.Level[i0 + 1] - c.Level[i0]) * f;
        }

        /// <summary>
        /// LFO (düşük frekanslı salınım), −1..1. Evre f = hz·saniye + phase'in kesir kısmı (0..1 = bir tur). Hepsi f=0'da 0'dan başlar ve yükselir (sine gibi):
        /// sine yumuşak dalga; triangle düz çizgilerle zikzak; square +1/−1 arasında ani atlar; saw 0'dan 1'e düzgün çıkıp −1'e atlar ve 0'a çıkar.
        /// </summary>
        private static double LfoSignal(ModulatorSpec m, double ms)
        {
            double p = m.LfoHz * (ms / 1000.0) + m.LfoPhase;
            double f = p - Math.Floor(p);
            switch (m.LfoShape)
            {
                case "triangle": return f < 0.25 ? 4.0 * f : (f < 0.75 ? 2.0 - 4.0 * f : 4.0 * f - 4.0);
                case "square": return f < 0.5 ? 1.0 : -1.0;
                case "saw": return f < 0.5 ? 2.0 * f : 2.0 * f - 2.0;
                default: return Math.Sin(2.0 * Math.PI * f);
            }
        }

        /// <summary>
        /// Tohumlu yumuşak gürültü, −1..1: zamanda saniyede 'hz' hücre; her hücre köşesine tamsayı karmasından (tohum, hücre) bir değer verilir,
        /// hücre içinde smoothstep ile iki köşe arası geçilir. Aynı tohum + zaman → aynı sayı (System.Random yok).
        /// </summary>
        private static double NoiseSignal(ModulatorSpec m, double ms)
        {
            double u = ms / 1000.0 * m.NoiseHz;
            long cell = (long)Math.Floor(u);
            double f = u - cell;
            double a = CellValue(m.NoiseSeed, cell), b = CellValue(m.NoiseSeed, cell + 1);
            double s = f * f * (3.0 - 2.0 * f);
            return a + (b - a) * s;
        }

        private static double CellValue(int seed, long cell)
        {
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B1u ^ (uint)cell * 0x85EBCA6Bu ^ (uint)(cell >> 32) * 0xC2B2AE35u;
                h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
                return h / (double)uint.MaxValue * 2.0 - 1.0;
            }
        }

        // ---------------------------------------------------------------- Analiz önbelleği (süreç boyu)

        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, KeyValuePair<string, MediaAnalysis>> Loaded = new Dictionary<string, KeyValuePair<string, MediaAnalysis>>(StringComparer.Ordinal);

        /// <summary>
        /// Önbellekteki geçerli analysis.json'u okur (ffmpeg çalıştırmaz). Her Prepare'de 100–600 KB'lık JSON'u yeniden ayrıştırmamak için
        /// sonuç (dosya boyutu + değişiklik zamanı damgasıyla) bellekte tutulur; dosya değişince ya da silinince damga değişir ve yeniden okunur.
        /// </summary>
        public static MediaAnalysis CachedAnalysis(MediaRef media)
        {
            if (string.IsNullOrEmpty(media.Path)) return null;
            string stamp = Stamp(media.Path);
            lock (CacheLock)
            {
                KeyValuePair<string, MediaAnalysis> hit;
                if (Loaded.TryGetValue(media.Path, out hit) && hit.Key == stamp) return hit.Value;
                MediaAnalysis a = AnalysisCache.TryLoad(media.Path);
                Loaded[media.Path] = new KeyValuePair<string, MediaAnalysis>(stamp, a);
                return a;
            }
        }

        private static string Stamp(string mediaPath)
        {
            try
            {
                var m = new FileInfo(mediaPath);
                var s = new FileInfo(MediaAnalysis.SidecarPath(mediaPath));
                return (m.Exists ? m.Length + ":" + m.LastWriteTimeUtc.Ticks : "-") + "|" + (s.Exists ? s.Length + ":" + s.LastWriteTimeUtc.Ticks : "-");
            }
            catch (IOException) { return "?"; }
            catch (UnauthorizedAccessException) { return "?"; }
        }
    }
}
