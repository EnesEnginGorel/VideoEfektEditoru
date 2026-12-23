using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>Medya havuzundaki bir dosya (video, ses ya da görüntü). Klipler buna kimliğiyle ("md_1") başvurur.</summary>
    public sealed class MediaRef
    {
        public const string VideoKind = "video";
        public const string AudioKind = "audio";
        public const string ImageKind = "image";
        public static readonly string[] Kinds = { VideoKind, AudioKind, ImageKind };

        public string Id { get; set; }
        /// <summary>"video" | "audio" | "image".</summary>
        public string Kind { get; set; } = VideoKind;
        /// <summary>Çalışma kopyası (önizleme/render bunu okur).</summary>
        public string Path { get; set; }
        /// <summary>Kullanıcının açtığı ORİJİNAL dosya (isteğe bağlı; yoksa null). Çalışma kopyası silinirse buradan yeniden üretilir.</summary>
        public string SourcePath { get; set; }
        /// <summary>Video/ses süresi; görüntüde 0 (yazılmaz).</summary>
        public long DurationMs { get; set; }
        /// <summary>Video/görüntü boyutu (döndürme uygulanmış); seste 0 (yazılmaz).</summary>
        public int Width { get; set; }
        public int Height { get; set; }
        /// <summary>Videoda ses var mı; null = bilinmiyor (alan yazılmaz).</summary>
        public bool? HasAudio { get; set; }
        /// <summary>G83: şeffaf (alfalı) çalışma kopyası. Yalnız true iken yazılır ("hasAlpha"); eski projeler aynen kalır.</summary>
        public bool HasAlpha { get; set; }
        /// <summary>
        /// G83: medya bir PNG dizisinden üretildiyse dizinin kare hızı ("30/1"); SourcePath dizinin ilk karesidir (çalışma kopyası
        /// silinirse buradan bu hızla yeniden üretilir). null = sıradan medya (alan yazılmaz: "sequence").
        /// </summary>
        public string SequenceFps { get; set; }
        /// <summary>G76: dosya KODLA üretildiyse (ses efekti) tarifi; dosya yoksa bundan yeniden üretilir. null = sıradan medya (alan yazılmaz).</summary>
        public SynthSpec Synth { get; set; }
        /// <summary>G99: elle verilen tempo (setTempo). null = otomatik bulunan kullanılır (alan yazılmaz).</summary>
        public TempoSpec Tempo { get; set; }

        public bool HasDuration { get { return Kind == VideoKind || Kind == AudioKind; } }
        public bool HasSize { get { return Kind == VideoKind || Kind == ImageKind; } }
    }

    /// <summary>
    /// G99: medyanın elle verilen temposu. Vuruşlar FirstBeatMs'ten başlar ve 60000/Bpm ms'de bir gelir; ilk vuruş ölçü başıdır.
    /// Izgarayı <see cref="Analysis.ManualTempo"/> kurar.
    /// </summary>
    public sealed class TempoSpec
    {
        public double Bpm { get; set; }
        /// <summary>İlk vuruş, medyanın KENDİ zamanında (zaman çizgisinde değil).</summary>
        public long FirstBeatMs { get; set; }
    }

    public sealed class EnvelopeData
    {
        public int AttackMs { get; set; }
        public int HoldMs { get; set; }
        public int DecayMs { get; set; }
        /// <summary>Sönüm eğrisi (eski ad).</summary>
        public string Curve { get; set; }
        /// <summary>Yükseliş eğrisi (Easing adı ya da cubic-bezier); varsayılan outQuad.</summary>
        public string AttackCurve { get; set; } = EnvelopeSpec.DefaultAttackCurve;
        /// <summary>Tutmadaki nabız; null = düz tutma.</summary>
        public PulseSpec HoldPulse { get; set; }
        /// <summary>Tutma sonu seviyesi (0–1,25); varsayılan 1 = düz tutma.</summary>
        public double HoldEndLevel { get; set; } = EnvelopeSpec.DefaultHoldEndLevel;
        /// <summary>Tutma eğrisi (1'den HoldEndLevel'e); varsayılan linear.</summary>
        public string HoldCurve { get; set; } = EnvelopeSpec.DefaultHoldCurve;

        public long TotalMs { get { return (long)AttackMs + HoldMs + DecayMs; } }

        public EnvelopeData Clone()
        {
            return new EnvelopeData
            {
                AttackMs = AttackMs, HoldMs = HoldMs, DecayMs = DecayMs, Curve = Curve,
                AttackCurve = AttackCurve, HoldPulse = HoldPulse == null ? null : HoldPulse.Clone(),
                HoldEndLevel = HoldEndLevel, HoldCurve = HoldCurve
            };
        }

        /// <summary>Değerlendirme için motorun EnvelopeSpec'i (yükseliş eğrisi + nabız dahil).</summary>
        public EnvelopeSpec ToSpec()
        {
            return new EnvelopeSpec
            {
                AttackMs = AttackMs, HoldMs = HoldMs, DecayMs = DecayMs, Curve = Curve,
                AttackCurve = AttackCurve, HoldPulse = HoldPulse == null ? null : HoldPulse.Clone(),
                HoldEndLevel = HoldEndLevel, HoldCurve = HoldCurve
            };
        }

        /// <summary>Üç yerde (proje öğesi, preset, efekt üst bilgisi) aynı biçim: yeni alanlar yalnız varsayılandan farklıysa yazılır.</summary>
        public JObject ToJson()
        {
            var o = new JObject
            {
                ["attackMs"] = AttackMs,
                ["holdMs"] = HoldMs,
                ["decayMs"] = DecayMs,
                ["curve"] = Curve
            };
            new EnvelopeSpec { AttackCurve = AttackCurve, HoldPulse = HoldPulse, HoldEndLevel = HoldEndLevel, HoldCurve = HoldCurve }.WriteExtras(o);
            return o;
        }
    }

    public sealed class EffectItem : IAnimatable
    {
        public string Id { get; set; }
        /// <summary>Efekt kodu: "shake" ya da kullanıcının "user/&lt;code&gt;".</summary>
        public string Effect { get; set; }
        public string Label { get; set; }
        public long StartMs { get; set; }
        public int Seed { get; set; }
        public double Intensity { get; set; } = 1.0;
        public double Mix { get; set; } = 1.0;
        /// <summary>Parametre adı → sayı ("#RRGGBB" için metin). Eksiksiz tutulur: belge kendi kendine yeter. Keyframe'li parametrenin burada TABAN değeri (ilk anahtar) durur.</summary>
        public JObject Params { get; set; } = new JObject();
        public EnvelopeData Envelope { get; set; }
        public int? SourcePackId { get; set; }
        /// <summary>İsteğe bağlı: efekt yalnız bu bölgeye uygulanır (null = her yere).</summary>
        /// <summary>G57-B: kullanıcının seçtiği karışım modu (BlendModes.Names). null = efektin üst bilgisindeki sabit mod geçerli (eski çıktı bayt bayt aynı); belgede yalnız doluysa yazılır.</summary>
        public string Blend { get; set; }
        /// <summary>
        /// C63: efekt SONA kadar sürer: tutma süresi = son − startMs − attack − decay (en az 0); son = effects izinde proje sonu, klip efektinde (G63-b) klibin sonu. Uzayınca/kısalınca kendiliğinden uyar
        /// (<see cref="ProjectDocument.ResolveUntilEnd"/> HoldMs'i günceller). Yalnız true ise belgeye yazılır; proje sonunu efektin kendisi belirlemez.
        /// </summary>
        public bool UntilEnd { get; set; }
        public MaskData Mask { get; set; }
        public Dictionary<string, List<Keyframe>> Animations { get; } = new Dictionary<string, List<Keyframe>>(StringComparer.Ordinal);
        public List<ModulatorSpec> Modulators { get; } = new List<ModulatorSpec>();

        /// <summary>Derin kopya (kimlik dahil; belgeye koyan yeni kimlik verir).</summary>
        internal EffectItem Clone()
        {
            var copy = new EffectItem
            {
                Id = Id, Effect = Effect, Label = Label, StartMs = StartMs, Seed = Seed, Intensity = Intensity, Mix = Mix, Params = (JObject)Params.DeepClone(),
                Envelope = Envelope.Clone(), SourcePackId = SourcePackId, Blend = Blend, UntilEnd = UntilEnd, Mask = Mask != null ? Mask.Clone() : null
            };
            foreach (KeyValuePair<string, List<Keyframe>> kv in Animations) copy.Animations[kv.Key] = kv.Value.Select(k => k.Clone()).ToList();
            foreach (ModulatorSpec m in Modulators) copy.Modulators.Add(m.Clone());
            return copy;
        }
    }

    /// <summary>
    /// İz. JSON'da her türün öğeleri "items" dizisindedir; C#'ta türüne göre ayrı listede tutulur (mevcut kod Items'ı EffectItem listesi olarak okur):
    /// effects izi → <see cref="Items"/>, video/ses izi → <see cref="Clips"/>, yazı izi → <see cref="Texts"/>. Diğer iki liste boş kalır.
    /// </summary>
    public sealed class Track
    {
        public string Id { get; set; }
        /// <summary>"effects" | "video" | "audio" | "text".</summary>
        public string Kind { get; set; }
        /// <summary>Yalnız effects izinde dolu. Sıra = efekt zincirinin sırası (zamana göre değil).</summary>
        public List<EffectItem> Items { get; set; } = new List<EffectItem>();
        /// <summary>Video ve ses izinde dolu; JSON'a startMs sırasıyla değil, listedeki sırayla yazılır.</summary>
        public List<ClipItem> Clips { get; set; } = new List<ClipItem>();
        /// <summary>Yalnız yazı izinde dolu.</summary>
        public List<TextItem> Texts { get; set; } = new List<TextItem>();

        /// <summary>G53: klipler arası geçişler (yalnız video izinde dolu olabilir). JSON'da izin "transitions" dizisi; boşsa yazılmaz (geçişsiz proje bayt bayt aynı).</summary>
        public List<TransitionItem> Transitions { get; set; } = new List<TransitionItem>();

        /// <summary>
        /// Ses düzeyi çarpanı 0–2 (G42; yalnız video ve ses izlerinde anlamlı). 1 = olduğu gibi, 0,5 = yarı genlik (−6 dB), 2 = iki kat (+6 dB).
        /// JSON'a yalnız varsayılandan farklıysa yazılır (eski belge aç-kaydet bayt bayt aynı kalır).
        /// </summary>
        public double Volume { get; set; } = 1.0;
        /// <summary>İz sessiz mi (G42). Varsayılan false; JSON'a yalnız true ise yazılır.</summary>
        public bool Muted { get; set; }
        /// <summary>Solo (G42): herhangi bir iz solo ise solo OLMAYAN izler susar. Varsayılan false; JSON'a yalnız true ise yazılır.</summary>
        public bool Solo { get; set; }
        /// <summary>G43-c: iz kilitli — öğeleri seçilir ama motor onları değiştiren komutları TRACK_LOCKED ile reddeder. JSON'a yalnız true ise yazılır.</summary>
        public bool Locked { get; set; }
        /// <summary>G43-c: iz gizli (yalnız görüntü izleri) — önizlemede ve dışa aktarmada çizilmez; sesi etkilenmez. JSON'a yalnız true ise yazılır.</summary>
        public bool Hidden { get; set; }

        public bool IsClipTrack { get { return Kind == ProjectDocument.VideoKind || Kind == ProjectDocument.AudioKind; } }
        /// <summary>Ses ayarı (volume/muted/solo) olan iz türü mü: video ve ses.</summary>
        public bool HasAudioSettings { get { return IsClipTrack; } }
        /// <summary>İzin ses ayarları varsayılanda mı (1, sessiz değil, solo değil).</summary>
        public bool AudioSettingsAreDefault { get { return Volume == 1.0 && !Muted && !Solo; } }
    }

    public sealed class Marker
    {
        public string Id { get; set; }
        public long AtMs { get; set; }
        public string Label { get; set; }
    }

    /// <summary>
    /// Proje belgesi (şema 2): tuval, medya havuzu, kamera, ALTTAN ÜSTE sıralı izler (video/effects/audio/text), gruplar, işaretler.
    /// UI, DB, render bilmez. Değişiklik yalnız <see cref="EditorSession"/> komutlarıyla yapılır; dışarıya verilen kopya için <c>Clone()</c>.
    /// JSON biçimi ProjectDocument.Json.cs'te; biçimin tek tanımı docs\PROJE_BICIMI.md.
    /// </summary>
    public sealed partial class ProjectDocument
    {
        public const int CurrentSchemaVersion = 2;
        public const string EffectsKind = "effects";
        public const string VideoKind = "video";
        public const string AudioKind = "audio";
        public const string TextKind = "text";
        public static readonly string[] TrackKinds = { VideoKind, EffectsKind, AudioKind, TextKind };

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        /// <summary>FrameRate metni ("30/1", "30000/1001"); belgede double YOK.</summary>
        public string Fps { get; set; }
        public CanvasData Canvas { get; set; } = new CanvasData();
        /// <summary>Medya havuzu (JSON'da "media" dizisi).</summary>
        public List<MediaRef> MediaPool { get; set; } = new List<MediaRef>();
        public CameraData Camera { get; set; } = new CameraData();
        /// <summary>Sıra = ÇİZİM sırası, alttan üste. Bir effects izi kendinden önceki her şeye uygulanır (ayar katmanı).</summary>
        public List<Track> Tracks { get; set; } = new List<Track>();
        public List<ItemGroup> Groups { get; set; } = new List<ItemGroup>();
        public List<Marker> Markers { get; set; } = new List<Marker>();
        /// <summary>Önek ("fx", "mk", "md", "cl", "tx", "gr", "trk") → verilmiş en son numara. Kimlikler ASLA yeniden kullanılmaz.</summary>
        public Dictionary<string, int> IdCounters { get; set; } = new Dictionary<string, int>();

        internal static readonly string[] CounterPrefixes = { "fx", "mk", "md", "cl", "tx", "gr", "trk" };

        public static ProjectDocument CreateEmpty(FrameRate fps)
        {
            var doc = new ProjectDocument { Fps = fps.ToString() };
            doc.Tracks.Add(new Track { Id = "trk_1", Kind = EffectsKind });
            foreach (string p in CounterPrefixes) doc.IdCounters[p] = 0;
            doc.IdCounters["trk"] = 1;
            return doc;
        }

        /// <summary>
        /// C63: "untilEnd" efektlerin tutma süresini güncel proje sonuna göre yeniden hesaplar: hold = projeSonu − start − attack − decay (en az 0).
        /// Proje sonu, untilEnd OLMAYAN öğelerden hesaplanır (aksi halde efekt kendi sonunu uzatırdı). Hiç untilEnd efekt yoksa hiçbir şeye dokunmaz.
        /// </summary>
        public void ResolveUntilEnd()
        {
            SyncGeneratorEnvelopes();
            ResolveClipUntilEnd();
            List<EffectItem> targets = null;
            foreach (Track t in Tracks)
                foreach (EffectItem e in t.Items)
                    if (e.UntilEnd && e.Envelope != null) { if (targets == null) targets = new List<EffectItem>(); targets.Add(e); }
            if (targets == null) return;

            long end = Timeline.ProjectDurationMs(this);
            foreach (EffectItem e in targets)
                e.Envelope.HoldMs = EnvelopeSpec.HoldToReach(end - e.StartMs, e.Envelope.AttackMs, e.Envelope.DecayMs);
        }

        /// <summary>
        /// G63-b: "untilEnd" KLİP efektleri kendi klibinin sonuna kadar sürer. Klip efektinde startMs kliple görelidir:
        /// hold = klipUzunluğu − start − attack − decay (en az 0). Klip uzunluğu zaman çizgisindeki uzunluktur (görüntü klibinde süre; video klibinde kırpma ve hız hesaba katılır).
        /// Böyle bir efekt yoksa hiçbir şeye dokunmaz.
        /// </summary>
        private void ResolveClipUntilEnd()
        {
            foreach (Track t in Tracks)
                foreach (ClipItem c in t.Clips)
                {
                    if (c.Effects == null) continue;
                    foreach (EffectItem e in c.Effects)
                        if (e.UntilEnd && e.Envelope != null)
                            e.Envelope.HoldMs = EnvelopeSpec.HoldToReach(Timeline.ClipLengthMs(c) - e.StartMs, e.Envelope.AttackMs, e.Envelope.DecayMs);
                }
        }

        /// <summary>
        /// G59: üretici öğesinin zarfı belgeye yazılmaz; bellekte "klip boyunca tam güç" olarak klip süresinden türetilir
        /// (kırpma/bölme sonrası her komutta yeniden; üretici yoksa hiçbir şeye dokunmaz).
        /// </summary>
        private void SyncGeneratorEnvelopes()
        {
            foreach (Track t in Tracks)
                foreach (ClipItem c in t.Clips)
                    if (c.Generator != null)
                    {
                        c.Generator.StartMs = 0;
                        c.Generator.Envelope = new EnvelopeData { AttackMs = 0, HoldMs = (int)Math.Min(int.MaxValue, Math.Max(1L, c.DurationMs ?? 1)), DecayMs = 0, Curve = "linear" };
                    }
        }

        /// <summary>Derin kopya (JSON gidiş-dönüşü).</summary>
        public ProjectDocument Clone()
        {
            var r = Parse(ToJson());
            if (!r.Success)
                throw new InvalidOperationException("Belge kopyalanamadı (belge geçersiz durumda): " + string.Join("; ", r.Errors.Select(e => e.ToString())));
            return r.Document;
        }

        // ---------------------------------------------------------------- Uyumluluk (v1 kodu bunlarla çalışmaya devam eder)

        /// <summary>
        /// v1 uyumluluğu: havuzdaki İLK video medyası (yoksa null). Atamak: o medyayı değiştirir (yoksa ekler, tuvali medya boyutuna ayarlar);
        /// ilk video izinin ana klibi yoksa tüm süreyi kaplayan klip kurar, varsa sınırlarını yeni süreye uydurur (bkz. PROJE_BICIMI.md).
        /// null atamak ilk video medyasını ve ona bağlı klipleri kaldırır.
        /// </summary>
        public MediaRef Media
        {
            get { return MediaPool.FirstOrDefault(m => m.Kind == MediaRef.VideoKind); }
            set { SetMainMedia(value); }
        }

        /// <summary>İlk effects izi (v1'de tek iz; komutların varsayılan hedefi).</summary>
        public Track EffectsTrack
        {
            get { return Tracks.FirstOrDefault(t => t.Kind == EffectsKind); }
        }

        /// <summary>Effects izlerindeki efekt öğeleri (iz sırasıyla). Klip efektleri dahil DEĞİL: onlar için <see cref="AllEffectItems"/>.</summary>
        public IEnumerable<EffectItem> AllItems()
        {
            return Tracks.SelectMany(t => t.Items);
        }

        /// <summary>Effects izleri + üretici öğeleri (G59) + kliplerin kendi efektleri.</summary>
        public IEnumerable<EffectItem> AllEffectItems()
        {
            foreach (Track t in Tracks)
            {
                foreach (EffectItem i in t.Items) yield return i;
                foreach (ClipItem c in t.Clips)
                {
                    if (c.Generator != null) yield return c.Generator;
                    if (c.Effects != null)
                        foreach (EffectItem i in c.Effects) yield return i;
                }
            }
        }

        /// <summary>G59: üretici öğesinin (fx_N) ait olduğu klip; kimlik bir üretici öğesi değilse null.</summary>
        public ClipItem FindGeneratorClip(string generatorItemId)
        {
            foreach (Track t in Tracks)
                foreach (ClipItem c in t.Clips)
                    if (c.Generator != null && c.Generator.Id == generatorItemId) return c;
            return null;
        }

        public EffectItem FindItem(string id)
        {
            return AllEffectItems().FirstOrDefault(i => i.Id == id);
        }

        /// <summary>Efekt öğesinin bulunduğu liste (effects izinin Items'ı ya da klibin Effects'i); yoksa null (G59 üretici öğesi bir listede durmaz: null).</summary>
        internal List<EffectItem> ListOf(string effectId)
        {
            foreach (Track t in Tracks)
            {
                if (t.Items.Any(i => i.Id == effectId)) return t.Items;
                foreach (ClipItem c in t.Clips)
                    if (c.Effects != null && c.Effects.Any(i => i.Id == effectId)) return c.Effects;
            }
            return null;
        }

        public Marker FindMarker(string id)
        {
            return Markers.FirstOrDefault(m => m.Id == id);
        }

        public MediaRef FindMedia(string id)
        {
            return MediaPool.FirstOrDefault(m => m.Id == id);
        }

        public Track FindTrack(string id)
        {
            return Tracks.FirstOrDefault(t => t.Id == id);
        }

        public ClipItem FindClip(string id)
        {
            Track t;
            return FindClip(id, out t);
        }

        public ClipItem FindClip(string id, out Track track)
        {
            foreach (Track t in Tracks)
            {
                ClipItem c = t.Clips.FirstOrDefault(x => x.Id == id);
                if (c != null) { track = t; return c; }
            }
            track = null;
            return null;
        }

        public TextItem FindText(string id)
        {
            Track t;
            return FindText(id, out t);
        }

        public TextItem FindText(string id, out Track track)
        {
            foreach (Track t in Tracks)
            {
                TextItem x = t.Texts.FirstOrDefault(i => i.Id == id);
                if (x != null) { track = t; return x; }
            }
            track = null;
            return null;
        }

        public ItemGroup FindGroup(string id)
        {
            return Groups.FirstOrDefault(g => g.Id == id);
        }

        /// <summary>Öğenin grubu (yoksa null).</summary>
        public ItemGroup GroupOf(string itemId)
        {
            return Groups.FirstOrDefault(g => g.Items.Contains(itemId));
        }

        /// <summary>Keyframe taşıyabilen öğe: efekt (fx_), klip (cl_), yazı (tx_) ya da "camera".</summary>
        public IAnimatable FindAnimatable(string id)
        {
            if (id == CameraData.Id) return Camera;
            return (IAnimatable)FindItem(id) ?? (IAnimatable)FindClip(id) ?? FindText(id);
        }

        /// <summary>Öğenin keyframe saatinin sıfırı (zaman çizgisinde ms): klip/yazı/efekt için startMs; klip efekti için klip + efekt başı; kamera 0.</summary>
        public long OriginOf(IAnimatable owner)
        {
            var e = owner as EffectItem;
            if (e != null)
            {
                foreach (Track t in Tracks)
                    foreach (ClipItem c in t.Clips)
                    {
                        if (ReferenceEquals(c.Generator, e)) return c.StartMs;   // G59: üreticinin saati klibin başında 0
                        if (c.Effects != null && c.Effects.Contains(e)) return c.StartMs + e.StartMs;
                    }
                return e.StartMs;
            }
            var clip = owner as ClipItem;
            if (clip != null) return clip.StartMs;
            var text = owner as TextItem;
            if (text != null) return text.StartMs;
            return 0;
        }

        /// <summary>Sayacı artırıp "fx_N" verir. Sayaç belgenin parçasıdır; geri al onu da geri alır.</summary>
        internal string NextId(string prefix)
        {
            return prefix + "_" + NextNumber(prefix).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>İz kimliği: türün harfi + ortak "trk" sayacı ("trk_v5", "trk_a6", "trk_t7", effects için "trk_8").</summary>
        internal string NextTrackId(string kind)
        {
            string letter = kind == VideoKind ? "v" : kind == AudioKind ? "a" : kind == TextKind ? "t" : "";
            return "trk_" + letter + NextNumber("trk").ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private int NextNumber(string prefix)
        {
            int n;
            IdCounters.TryGetValue(prefix, out n);
            n++;
            IdCounters[prefix] = n;
            return n;
        }

        private void SetMainMedia(MediaRef m)
        {
            MediaRef existing = Media;
            if (m == null)
            {
                if (existing == null) return;
                MediaPool.Remove(existing);
                foreach (Track t in Tracks)
                    foreach (ClipItem c in t.Clips.Where(c => c.Media == existing.Id).ToList())
                    {
                        t.Clips.Remove(c);
                        RemoveFromGroups(c.Id);
                    }
                return;
            }

            m.Kind = MediaRef.VideoKind;
            long oldDuration = existing != null ? existing.DurationMs : 0;
            if (existing != null)
            {
                m.Id = existing.Id;
                MediaPool[MediaPool.IndexOf(existing)] = m;
                // G40-b: tuval eski medyanın boyutundaysa (kullanıcı tuvale dokunmadıysa) yeni medyayı izler; yoksa dikey video yatay tuvalde kalır
                if (Canvas.Width == existing.Width && Canvas.Height == existing.Height)
                {
                    Canvas.Width = m.Width;
                    Canvas.Height = m.Height;
                }
            }
            else
            {
                if (string.IsNullOrEmpty(m.Id) || FindMedia(m.Id) != null) m.Id = NextId("md");
                MediaPool.Insert(0, m);
                Canvas.Width = m.Width;
                Canvas.Height = m.Height;
            }

            Track video = Tracks.FirstOrDefault(t => t.Kind == VideoKind);
            if (video == null)
            {
                video = new Track { Id = NextTrackId(VideoKind), Kind = VideoKind };
                Tracks.Insert(0, video);
            }
            else if (existing == null && video.Clips.Any(c => c.Generator != null) && !video.Clips.Any(c => c.Media == m.Id))
            {
                // G59: videosuz projeye (yalnız üretici katmanları) ilk video eklenince video KENDİ izine konur; yoksa zaman çizgisine hiç girmezdi.
                // Altta ışık katmanı (Ekran/Topla) varsa video onların ALTINA, arka plan (normal karışım) varsa onların ÜSTÜNE gider.
                bool hasBackground = Tracks.Any(t => t.Clips.Any(c => c.Generator != null && (c.Blend == null || c.Blend == BlendModes.Normal)));
                int at = hasBackground ? Tracks.FindLastIndex(t => t.Kind == VideoKind) + 1 : Tracks.IndexOf(video);
                video = new Track { Id = NextTrackId(VideoKind), Kind = VideoKind };
                Tracks.Insert(at, video);
            }
            ClipItem main = video.Clips.FirstOrDefault(c => c.Media == m.Id);
            if (main == null)
            {
                if (video.Clips.Count == 0)
                    video.Clips.Add(new ClipItem { Id = NextId("cl"), Media = m.Id, StartMs = 0, InMs = 0, OutMs = m.DurationMs, Transform = new TransformData(), Effects = new List<EffectItem>() });
                return;
            }
            // Tüm medyayı kaplayan klip yeni medyayı da tümüyle kaplar; kırpılmış klip yeni süreye sığdırılır
            if (main.InMs == 0 && main.OutMs == oldDuration) main.OutMs = m.DurationMs;
            else
            {
                main.OutMs = Math.Min(main.OutMs, m.DurationMs);
                main.InMs = Math.Min(main.InMs, main.OutMs - 1);
            }
        }

        internal void RemoveFromGroups(string itemId)
        {
            foreach (ItemGroup g in Groups) g.Items.Remove(itemId);
            Groups.RemoveAll(g => g.Items.Count == 0);
        }
    }

    public sealed class ProjectLoadResult
    {
        public bool Success { get { return Document != null && Errors.Count == 0; } }
        public ProjectDocument Document { get; internal set; }
        public List<EngineError> Errors { get; } = new List<EngineError>();
        public List<string> Warnings { get; } = new List<string>();
        /// <summary><see cref="Warnings"/> ile aynı sırada, çeviri anahtarlı (G87).</summary>
        public List<MessageText> WarningItems { get; } = new List<MessageText>();
        internal void AddWarning(MessageText warning) { Warnings.Add(warning.Text); WarningItems.Add(warning); }
    }
}
