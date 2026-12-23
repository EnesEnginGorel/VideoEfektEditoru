using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using MyProject.Effects;
using MyProject.Engine.Modulation;
using MyProject.Video;
using SkiaSharp;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// Proje belgesinden (şema 2) bir kare çizer: önizleme, dışa aktarma ve tek kare PNG AYNI kodu kullanır.
    ///
    /// Çizim sırası (bir kare, ms anında):
    ///   1) tuval = arka plan rengi
    ///   2) izler ALTTAN ÜSTE (belgedeki sıra):
    ///        video izi   → o anda etkin klip: kaynak kare → klibin kendi efektleri → kırpma → dönüşüm → opaklıkla SrcOver bindirme (maske varsa × maske)
    ///        effects izi → o ana kadar oluşan TUVALE efekt zinciri (ayar katmanı); öğenin maskesi varsa sonuç = mix(girdi, efektli, maske)
    ///        yazı izi    → o anda etkin yazılar TextRenderer ile çizilir (G44); ses → atlanır (G42)
    ///   3) kamera en son, tüm tuvale tek matris (kaydırma, yakınlaştırma, döndürme, tohumlu sarsıntı)
    /// Keyframe'li her sayı o anki yerel zamana göre Animatable ile okunur.
    ///
    /// Dönüşüm matrisi (klibin kutusu = kaynak bitmap; bir piksel noktası p için, SAĞDAN SOLA uygulanır):
    ///   M = T(x·W, y·H) · R(rotasyon) · S(flipH?−1:1, flipV?−1:1) · S(scale · sığdır) · T(−genişlik/2, −yükseklik/2)
    ///   (G101 odak noktası ortada değilse merkez ayrıca TransformData.CenterOffset kadar kayar)
    ///   yani önce klibin MERKEZİ orijine alınır, ölçeklenir (sığdır: scale 1 = tuvale sığacak boy), aynalanır, döner, sonra merkezi tuvaldeki (x, y)'ye taşınır.
    ///
    /// YALNIZ oluşturulduğu iş parçacığında kullanılır (K-025): Skia nesneleri, derlenmiş efektler ve FrameReader başka iş parçacığına geçmez.
    /// Kare tamponları (kaynak karesi, tuvaller) yeniden kullanılır: kare başına kare boyutlu new byte[] yok.
    /// </summary>
    public sealed partial class Compositor : IDisposable
    {
        private const int PoolSlotsPerSize = 8;

        private readonly IEffectSource _effects;
        private readonly EffectCache _cache = new EffectCache();
        private readonly Dictionary<EffectItem, PreparedEffect> _prepared = new Dictionary<EffectItem, PreparedEffect>();
        private readonly Dictionary<string, EffectChain> _chains = new Dictionary<string, EffectChain>(StringComparer.Ordinal);
        private readonly Dictionary<string, VideoClipSource> _sources = new Dictionary<string, VideoClipSource>(StringComparer.Ordinal);
        private readonly Dictionary<string, SKBitmap> _images = new Dictionary<string, SKBitmap>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _imageStamps = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly HashSet<string> _imageErrors = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<RenderTarget> _imageGpuOf = new HashSet<RenderTarget>();
        private readonly Dictionary<string, RenderTarget> _imageTargets = new Dictionary<string, RenderTarget>(StringComparer.Ordinal);
        private readonly Dictionary<long, List<RenderTarget>> _pool = new Dictionary<long, List<RenderTarget>>();
        private readonly List<PreparedEffect> _activeScratch = new List<PreparedEffect>();
        // G44: yazı izi (çözülmüş stil + yerleşim önbelleği); TextRenderer Compositor ömrü boyunca yerleşimleri saklar
        private readonly TextRenderer _textRenderer = new TextRenderer();
        private readonly Dictionary<TextItem, TextRenderer.Prepared> _texts = new Dictionary<TextItem, TextRenderer.Prepared>();
        private readonly SKSamplingOptions _linear = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);
        private readonly SKSamplingOptions _linearMip = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);

        private MaskShaders _masks;
        private LinearBlend _linearBlend;   // G57-B: klip/yazı add/screen karışımı (ömür boyu; kare başına yalnız Build çıktısı bırakılır)
        private ProjectDocument _doc;
        private FrameRate _fps;
        /// <summary>Video kliplerinin kare okuyucu altyapısı (T1). null = MediaBackends.Default (ffmpeg). Prepare'den önce verilir.</summary>
        public IMediaBackend Media { get; set; }
        private int _w, _h;
        private SKColor _background = SKColors.Black;
        private bool _isPrepared;
        private long _frameCounter;
        // G60 modülatör: proje başına bir kez kurulur (modülatörsüz projede null → Val'e ek maliyet yok); _projectMs o karenin proje zamanı
        private SignalProvider _signals;
        private double _projectMs;
        private FrameGrid _grid;       // G100: öğelerin ve anahtarların oturduğu kareler (belge başına bir kez)
        private RenderTarget _cv;      // o anki tuval (havuzdan)
        private RenderTarget _layer;   // maskeli klip katmanı (havuzdan)
        // G59: üreticinin "girdisi": tuval boyunda hep saydam kalan boş yüzey (havuz dışı; yalnız okunur)
        private RenderTarget _blank;
        // G53 geçiş: hazırlanmış geçişler + geçiş çizici (ömür boyu); çizim sırasında tutulan yüzeyler Free() tarafından verilmez
        private readonly Dictionary<TransitionItem, PreparedTransition> _transitions = new Dictionary<TransitionItem, PreparedTransition>();
        private TransitionRenderer _transitionRenderer;
        private RenderTarget _holdA, _holdB;
        // G68: ters kliplerin kaynak hesabı (Prepare'de bir kez; kopyanın hazır olup olmadığına her karede bakılır)
        private readonly Dictionary<string, ReverseSource> _reverse = new Dictionary<string, ReverseSource>(StringComparer.Ordinal);

        // GPU (varsa): çizim hedefleri GPU yüzeyleridir; hata olursa _useGpu false olur ve kare CPU'da yeniden çizilir
        private readonly GpuDevice _gpu;
        private readonly bool _ownsGpu;
        private bool _useGpu;
        private readonly string _cpuInfo;

        /// <summary>CPU'da çizer (varsayılan: sandbox, vfxcli, MCP, küçük resim; çıktı bayt bayt belirlenimli).</summary>
        public Compositor(IEffectSource effects) : this(effects, RenderBackend.Cpu)
        {
        }

        /// <summary>
        /// İstenen arka uçla çizer. GPU bağlamı BU iş parçacığında kurulur; Compositor'ı kullanan ve Dispose eden iş parçacığı da bu olmalıdır.
        /// GPU kurulamazsa sessizce CPU (BackendInfo nedeni söyler, günlüğe yazılır).
        /// </summary>
        public Compositor(IEffectSource effects, RenderBackend backend)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            _effects = effects;
            string reason;
            _gpu = GpuDevice.TryCreate(backend, out reason);
            _ownsGpu = _gpu != null;
            _useGpu = _gpu != null;
            _cpuInfo = backend == RenderBackend.Cpu ? "CPU" : "CPU (" + reason + ")";
        }

        /// <summary>Hazır bir GPU cihazını paylaşır (sahibi çağırandır; null = CPU). PreviewPlayer Renderer ve Compositor için tek bağlam açar.</summary>
        public Compositor(IEffectSource effects, GpuDevice sharedDevice)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            _effects = effects;
            _gpu = sharedDevice;
            _useGpu = sharedDevice != null;
            _cpuInfo = "CPU";
        }

        /// <summary>"GPU: Intel(R) UHD Graphics" ya da "CPU" / "CPU (nedeni)". Düşüş olursa nedeni de içerir.</summary>
        public string BackendInfo { get { return _gpu != null ? _gpu.Describe() : _cpuInfo; } }

        /// <summary>Şu an GPU'da mı çiziyor (düşüş olunca false).</summary>
        public bool IsGpu { get { return _useGpu; } }

        public int Width { get { return _w; } }
        public int Height { get { return _h; } }

        /// <summary>Tanı: şimdiye kadarki gerçek shader derleme sayısı.</summary>
        public int CompileCount { get { return _cache.CompileCount; } }

        /// <summary>
        /// G64 (önce/sonra perdesi): true iken efekt izleri VE klip efektleri atlanır; klip, yazı, dönüşüm, kamera aynen çizilir.
        /// YALNIZ önizleme kullanır (PreviewPlayer, bir kareyi iki kez çizer); dışa aktarma bunu hiç açmaz → çıktı değişmez.
        /// </summary>
        public bool SkipEffects { get; set; }

        /// <summary>
        /// G89 (kombo küçük resmi): doluysa tuval arka plan rengi yerine bu kareyle başlar (BGRA, tuval boyutunda). Dışa aktarma ve önizleme bunu kullanmaz (null).
        /// </summary>
        public byte[] BaseFrame { get; set; }

        /// <summary>Çizim sırasında görülen kaynak okuma hataları (kesik/bozuk video, açılamayan görsel). Dolu ise çıktı güvenilmez.</summary>
        public List<EngineError> ReadErrors { get; } = new List<EngineError>();

        /// <summary>Okuma bitti ve kareler tam ama ffmpeg kod çözme hatası bildirdi.</summary>
        public List<EngineError> ReadWarnings { get; } = new List<EngineError>();

        /// <summary>Tanı: tüm klip okuyucularının toplam yeniden başlatma sayısı.</summary>
        public int ReaderRestarts
        {
            get
            {
                int n = 0;
                foreach (VideoClipSource s in _sources.Values) n += s.Restarts;
                return n;
            }
        }

        /// <summary>Şu an açık ffmpeg okuyucusu sayısı (tanı).</summary>
        public int OpenReaders
        {
            get
            {
                int n = 0;
                foreach (VideoClipSource s in _sources.Values) if (s.HasReader) n++;
                return n;
            }
        }

        // ---------------------------------------------------------------- Hızlı yol tespiti

        /// <summary>
        /// "Basit" belge: tek video klibi, 0'dan medya süresinin sonuna, hız 1, varsayılan dönüşüm, tuval = medya boyutu, kamera varsayılan,
        /// keyframe/maske/klip efekti yok, tek (videonun ÜSTÜNDEKİ) effects izi. Bu durumda çıktı eski Renderer yoluyla bayt bayt aynıdır
        /// (RenderService o yolu kullanır) ve kaynağın sesi kopyalanır.
        /// </summary>
        public static bool IsSimple(ProjectDocument doc)
        {
            MediaRef media = doc.Media;
            if (media == null) return false;
            // G83: şeffaf ana medya tuval zemini üstünde birleştirilir; basit yol kareyi doğrudan yazardı (zemin kaybolurdu)
            if (media.HasAlpha || MyProject.Video.MediaImporter.IsAlphaWorkingCopy(media.Path)) return false;
            if (doc.Canvas.Width != media.Width || doc.Canvas.Height != media.Height) return false;
            if (!doc.Camera.IsDefault) return false;

            ClipItem main = null;
            int videoTrackIndex = -1, effectsTrackCount = 0, firstEffectsIndex = -1;
            for (int ti = 0; ti < doc.Tracks.Count; ti++)
            {
                Track t = doc.Tracks[ti];
                if (t.Hidden) return false;   // G43-c: gizli iz basit yolda (eski Renderer) atlanamaz
                if (t.Texts.Count > 0) return false;   // G44: yazı varsa basit değil (yazı yalnız Compositor'da çizilir); yazı yoksa hızlı yol ve çıktı eskisi gibi
                foreach (ClipItem c in t.Clips)
                {
                    if (t.Kind != ProjectDocument.VideoKind || main != null) return false;   // ses klibi ya da ikinci klip
                    main = c;
                    videoTrackIndex = ti;
                }
                if (t.Kind == ProjectDocument.EffectsKind)
                {
                    if (t.Items.Count > 0)
                    {
                        effectsTrackCount++;
                        if (firstEffectsIndex < 0) firstEffectsIndex = ti;
                    }
                    foreach (EffectItem e in t.Items)
                        if (e.Mask != null || e.Animations.Count > 0 || e.Modulators.Count > 0) return false;   // G60: modülatör yalnız Compositor'da
                }
            }
            if (main == null || main.Media != media.Id || main.IsImage || main.Reverse) return false;   // G68: donmuş/ters klip Compositor ister
            if (main.StartMs != 0 || main.InMs != 0 || main.OutMs != media.DurationMs || main.Speed != 1.0) return false;
            if (main.Mask != null || main.Animations.Count > 0 || main.Modulators.Count > 0) return false;
            if (BlendModes.ForStorage(main.Blend) != null) return false;   // G57-B: karışım modu yalnız Compositor'da
            if (main.Effects != null && main.Effects.Count > 0) return false;
            TransformData tr = main.Transform;
            if (tr == null) return false;
            if (tr.X != 0.5 || tr.Y != 0.5 || tr.Scale != 1.0 || tr.RotationDeg != 0 || tr.FlipH || tr.FlipV || tr.Opacity != 1.0) return false;
            if (tr.Crop != null && (tr.Crop.L != 0 || tr.Crop.T != 0 || tr.Crop.R != 0 || tr.Crop.B != 0)) return false;
            if (effectsTrackCount > 1) return false;
            if (effectsTrackCount == 1 && firstEffectsIndex < videoTrackIndex) return false;   // video efektleri örter: farklı sonuç
            return true;
        }

        // ---------------------------------------------------------------- Hazırlık

        /// <summary>
        /// Belgeyi çizime hazırlar. Çağıran DEĞİŞMEZ kopya verir (EditorSession.Snapshot()). Hatalı efekt çizime EKLENMEZ ama diğerleri çizilir;
        /// hatalar sonuçta listelenir. Eksik medya dosyası da hata sayılır. Klip okuyucuları ve son kareler korunur: yalnız belge değişince
        /// (ör. duraklatılmış önizlemede parametre oynatınca) kaynak yeniden kod çözülmez.
        /// </summary>
        public RenderPrepareResult Prepare(ProjectDocument snapshot, int canvasWidth, int canvasHeight)
        {
            if (snapshot == null) throw new ArgumentNullException("snapshot");
            var result = new RenderPrepareResult();
            _isPrepared = false;
            _prepared.Clear();
            _transitions.Clear();
            _texts.Clear();
            _reverse.Clear();
            ReadErrors.Clear();
            ReadWarnings.Clear();
            _imageErrors.Clear();

            FrameRate fps;
            if (!FrameRate.TryParse(snapshot.Fps, out fps) || !fps.IsValid)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.clipTime.couldNotReadTheFrameRate", "Belgedeki kare hızı anlaşılamadı: \"{0}\".", snapshot.Fps),
                    Msg.T("engine.render.giveItAsAFraction30", "kesir olarak verin: \"30/1\", \"30000/1001\""), "fps"));
                return result;
            }
            if (canvasWidth < 2 || canvasHeight < 2)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.render.invalidCanvasSizeX", "Tuval boyutu geçersiz: {0}x{1}.", canvasWidth, canvasHeight),
                    Msg.T("engine.render.giveAtLeast2x2WithSetcanvas", "setCanvas ile en az 2x2 verin"), "canvas"));
                return result;
            }
            _doc = snapshot;
            _signals = SignalProvider.Create(GeneratorInstanceFactory.SignalView(snapshot));   // G60: analiz önbellekten okunur (ffmpeg yok); eksikse uyarı + sinyal 0 (G59: üretici modülatörleri dahil)
            if (_signals != null) foreach (EngineError w in _signals.Warnings) ReadWarnings.Add(w);
            _fps = fps;
            _grid = new FrameGrid(snapshot, fps);
            if (_signals != null) _signals.SnapToFrames(_grid);
            _w = canvasWidth;
            _h = canvasHeight;
            result.Fps = fps;

            SKColor bg;
            _background = SKColor.TryParse(snapshot.Canvas.Background ?? "#000000", out bg) ? new SKColor(bg.Red, bg.Green, bg.Blue, 255) : SKColors.Black;

            var liveClips = new HashSet<string>(StringComparer.Ordinal);
            for (int ti = 0; ti < snapshot.Tracks.Count; ti++)
            {
                Track track = snapshot.Tracks[ti];
                for (int i = 0; i < track.Items.Count; i++)
                    Build(track.Items[i], "tracks[" + ti + "].items[" + i + "]", result);
                for (int i = 0; i < track.Texts.Count; i++)
                {
                    TextRenderer.Prepared tp = _textRenderer.Prepare(track.Texts[i], "tracks[" + ti + "].items[" + (track.Items.Count + track.Clips.Count + i) + "]", result.Errors);
                    if (tp != null) _texts[track.Texts[i]] = tp;
                }

                if (track.Kind != ProjectDocument.VideoKind) continue;
                for (int tri = 0; tri < track.Transitions.Count; tri++)
                {
                    // G53: geçiş shader'ı; hatalı geçiş çizime EKLENMEZ (klipler sert kesmeyle çizilir), hata sonuçta listelenir
                    TransitionItem tr = track.Transitions[tri];
                    string curve;
                    TransitionInstance ti2 = TransitionInstanceFactory.Build(_cache, tr, "tracks[" + ti + "].transitions[" + tri + "]", result.Errors, out curve);
                    if (ti2 != null) _transitions[tr] = new PreparedTransition { Inst = ti2, Curve = curve };
                }
                for (int ci = 0; ci < track.Clips.Count; ci++)
                {
                    ClipItem clip = track.Clips[ci];
                    liveClips.Add(clip.Id);
                    string cpath = "tracks[" + ti + "].items[" + ci + "]";
                    if (clip.Generator != null)
                    {
                        // G59: kaynağı formül: medya denetimi yok; üretici shader'ı efekt gibi hazırlanır
                        EffectInstance gi = GeneratorInstanceFactory.Build(_effects, _cache, clip, cpath + ".generator", result.Errors);
                        if (gi != null) _prepared[clip.Generator] = new PreparedEffect(clip.Generator, gi);
                        if (clip.Effects != null)
                            for (int ei = 0; ei < clip.Effects.Count; ei++)
                                Build(clip.Effects[ei], cpath + ".effects[" + ei + "]", result);
                        continue;
                    }
                    MediaRef media = snapshot.FindMedia(clip.Media);
                    if (media == null)
                        result.Errors.Add(new EngineError(ErrorCodes.NotFound, Msg.T("engine.render.mediaIsNotInThePool", "{0}: medya '{1}' havuzda yok.", clip.Id, clip.Media),
                            Msg.T("engine.render.addItWithAddmediaOrSet", "addMedia ile ekleyin ya da klibin media alanını havuzdaki bir kimliğe çevirin"), cpath + ".media"));
                    else if (media.Kind == MediaRef.AudioKind)
                        result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.render.audioMediaCannotBeDrawnOn", "{0}: ses medyası video izinde çizilemez.", clip.Id), Msg.T("engine.render.useAnAudioClipOnAn", "ses klibini ses iziyle kullanın"), cpath + ".media"));
                    else if (!File.Exists(media.Path))
                        result.Errors.Add(new EngineError(ErrorCodes.NotFound, Msg.T("engine.render.mediaFileNotFound", "{0}: medya dosyası bulunamadı: {1}", clip.Id, media.Path),
                            Msg.T("engine.keyColor.theFileMayHaveBeenMoved", "dosya taşınmış ya da silinmiş olabilir; yeniden içe aktarıp yolunu güncelleyin"), cpath + ".media"));
                    if (clip.Effects != null)
                        for (int ei = 0; ei < clip.Effects.Count; ei++)
                            Build(clip.Effects[ei], cpath + ".effects[" + ei + "]", result);
                    ReverseSource reverse = clip.Reverse ? ReverseSources.Describe(snapshot, clip) : null;   // G68
                    if (reverse != null) _reverse[clip.Id] = reverse;
                }
            }
            result.ActiveItemCount = _prepared.Count;

            // Belgeden kalkan klibin okuyucusu bırakılır
            var gone = new List<string>();
            foreach (string id in _sources.Keys) if (!liveClips.Contains(id)) gone.Add(id);
            foreach (string id in gone) { _sources[id].Dispose(); _sources.Remove(id); }

            _isPrepared = true;
            return result;
        }

        private void Build(EffectItem item, string path, RenderPrepareResult result)
        {
            EffectInstance inst = EffectInstanceFactory.Build(_effects, _cache, item, path, result.Errors);
            if (inst == null) return;
            inst.StartSeconds = _grid.Of(item).OriginMs / 1000.0;   // G100: zarf, oturan başlangıçtan sayılır
            _prepared[item] = new PreparedEffect(item, inst);
        }

        /// <summary>Bir efekt öğesinin çizime hazır hâli. Instance yeniden kullanılır; keyframe'li değerler her karede Update ile yazılır.</summary>
        private sealed class PreparedEffect
        {
            public readonly EffectItem Item;
            public readonly EffectInstance Inst;
            // Yazılacak (keyframe'li ya da modülatörlü) her sayı parametresi için: yol, tanım ve TABAN değer. Taban kurulumda bir kez alınır:
            // modülatör "taban + sinyal" verir; tabanı her karede Floats'tan okusaydık bir önceki karenin sonucunun üstüne eklenir ve değer kayardı.
            private struct Slot
            {
                public string Key;
                public EffectParam Param;
                public double Base;
            }
            private readonly List<Slot> _animatedParams = new List<Slot>();

            public PreparedEffect(EffectItem item, EffectInstance inst)
            {
                Item = item;
                Inst = inst;
                foreach (EffectParam p in inst.Descriptor.Params)
                {
                    if (p.Type == "color") continue;
                    string key = "params." + p.Name;
                    List<Keyframe> keys;
                    bool keyed = item.Animations.TryGetValue(key, out keys) && keys.Count > 0;
                    bool modulated = false;
                    foreach (ModulatorSpec m in item.Modulators) if (m.Target == key) modulated = true;
                    if (!keyed && !modulated) continue;
                    float current;
                    double baseValue = inst.Values.Floats.TryGetValue(p.Name, out current) ? current : p.Default;
                    _animatedParams.Add(new Slot { Key = key, Param = p, Base = baseValue });
                }
            }

            /// <summary>Efektin kendi başlangıcına göre localMs anındaki keyframe değerlerini (ve modülatörleri) yazar (zarf uEnv shader'da yine çarpandır).</summary>
            public void Update(Compositor host, double localMs)
            {
                Inst.Intensity = (float)host.Val(Item, "intensity", Item.Intensity, localMs);
                Inst.Mix = (float)host.Val(Item, "mix", Item.Mix, localMs);
                for (int i = 0; i < _animatedParams.Count; i++)
                {
                    Slot slot = _animatedParams[i];
                    double v = host.Val(Item, slot.Key, slot.Base, localMs);
                    // parametre aralığına sıkıştır (anahtar/modülatör değeri aralık dışıysa shader'a taşmasın)
                    Inst.Values.Floats[slot.Param.Name] = (float)Math.Max(slot.Param.Min, Math.Min(slot.Param.Max, v));
                }
            }
        }

        /// <summary>
        /// Bir sayının o andaki değeri: keyframe varsa onlardan, yoksa taban; sonra (varsa) öğenin o yola bağlı modülatörleri eklenir (G60).
        /// localMs öğenin kendi saati (keyframe için); modülatör sinyali PROJE zamanıyla (_projectMs) okunur, çünkü müzik projenin saatini izler.
        /// Modülatörsüz öğede tek ek iş: Modulators.Count == 0 denetimi.
        /// </summary>
        private double Val(IAnimatable owner, string path, double baseValue, double localMs)
        {
            List<Keyframe> keys;
            double v = owner.Animations.TryGetValue(path, out keys) && keys.Count > 0 ? Animatable.Evaluate(baseValue, keys, _grid.KeyTimes(keys), localMs) : baseValue;
            if (_signals == null || owner.Modulators.Count == 0) return v;
            return _signals.Apply(owner, path, v, _projectMs);
        }

        // ---------------------------------------------------------------- Kare çizimi

        /// <summary>
        /// frame numaralı kareyi çizip output'a (tuval boyutu × 4 bayt, BGRA, opak) yazar. Zaman kare dizininden hesaplanır (TimeMap).
        /// Okuma hataları ReadErrors'a yazılır; çizim yine de yapılır (hatalı klip eksik kalır).
        /// </summary>
        public void RenderFrame(byte[] output, long frame)
        {
            if (!_isPrepared)
                throw new InvalidOperationException("Compositor hazır değil: önce Prepare(belge, genişlik, yükseklik) çağırın ve sonucunda hata olmadığından emin olun.");
            if (output == null) throw new ArgumentNullException("output");
            long need = (long)_w * _h * 4;
            if (output.Length < need)
                throw new ArgumentException("output çok kısa: " + _w + "x" + _h + " için en az " + need + " bayt gerekir, verilen " + output.Length + ".", "output");

            _frameCounter++;
            if (_useGpu && !_gpu.IsUsable) FallBackToCpu("GPU kullanılamıyor (bağlam kapatıldı ya da kayboldu)", null);
            if (_useGpu)
            {
                try { RenderFrameCore(output, frame); return; }
                catch (Exception ex) when (!(ex is GpuThreadException))
                {
                    // Hata = düşüş: GL hatası, yüzey/doku oluşmadı, shader GPU'da derlenmedi, okuma başarısız… Kare CPU'da yeniden çizilir; kullanıcı kare kaybetmez.
                    FallBackToCpu(ex.Message, ex);
                }
            }
            RenderFrameCore(output, frame);
        }

        private void RenderFrameCore(byte[] output, long frame)
        {
            double tMs = TimeMap.MsOfFrame(_fps, frame);
            LastMotionSamples = 0;
            _projectMs = tMs;   // G60: modülatörler bu karenin proje zamanını okur
            _layer = null;
            _cv = null;
            _cv = Free(_w, _h);
            _cv.Clear(_background);
            if (BaseFrame != null) _cv.WriteBytes(BaseFrame);   // G89

            for (int ti = 0; ti < _doc.Tracks.Count; ti++)
            {
                Track track = _doc.Tracks[ti];
                if (track.Hidden) continue;   // G43-c: gizli iz önizlemede ve dışa aktarmada çizilmez (sesi etkilenmez)
                if (track.Kind == ProjectDocument.VideoKind)
                {
                    // G53: geçiş penceresindeyse iz, iki klibin geçiş shader'ından geçmiş karışımıyla çizilir; yoksa klipler eskisi gibi
                    TransitionWindow tw = track.Transitions.Count > 0 ? ActiveTransition(track, frame, tMs) : null;
                    if (tw != null && _transitions.ContainsKey(tw.Item)) DrawTransition(tw, frame, tMs);
                    else
                        foreach (ClipItem clip in track.Clips)
                            if (_grid.IsShown(clip, frame)) DrawClip(clip, frame, ShownSourceMs(clip, frame));
                }
                else if (track.Kind == ProjectDocument.TextKind)
                {
                    // G44: yazı, bu izin sırasında altındaki her şeyin üstüne çizilir (üstündeki effects izi yazıyı da etkiler)
                    foreach (TextItem text in track.Texts)
                        if (_grid.IsShown(text, frame)) DrawText(text, frame);
                }
                else if (track.Kind == ProjectDocument.EffectsKind && track.Items.Count > 0)
                {
                    // Ayar katmanı: efektler zamanın MUTLAK saniyesiyle çalışır (eski Renderer ile aynı)
                    _cv = RunEffects(track.Items, frame, tMs, _cv, "track:" + track.Id, _w, _h, true);
                }
            }

            ApplyCamera(tMs);
            _cv.ReadBytes(output);
            CloseIdleReaders();
        }

        private sealed class PreparedTransition
        {
            public TransitionInstance Inst;
            public string Curve;
        }

        /// <summary>
        /// G53: bir geçiş penceresindeki kareyi çizer.
        ///   1) tuvalin o anki hali (altındaki izler) iki kopyalanır: "from" ve "to" yüzeyleri
        ///   2) çıkan klip kendi dönüşüm/efekt/modülatörleriyle "from"a, giren klip "to"ya çizilir (DrawClip'in aynısı)
        ///   3) geçiş shader'ı from + to'yu ilerlemeyle (eğri uygulanmış) karıştırıp tuvale yazar
        /// Kesmenin öte yanındaki kareler: giren klibin başından ÖNCEKİ ve çıkan klibin sonundan SONRAKİ kaynak kareleri, kaynakta payı varsa gerçek kare,
        /// yoksa ilk/son kare (dondurma) olur; görüntü klibinde zaten tek kare. Yüzeyler havuzdandır; kare başına ayırma yok.
        /// </summary>
        private void DrawTransition(TransitionWindow tw, long frame, double tMs)
        {
            tMs = TransitionMs(tw.CutMs, frame, tMs);
            PreparedTransition pt = _transitions[tw.Item];
            double progress = Easing.Progress(pt.Curve, TransitionRules.LinearProgress(tw, tMs));
            RenderTarget baseCv = _cv;
            RenderTarget fromT = Free(_w, _h);
            CopyTarget(baseCv, fromT);
            _holdA = baseCv;
            _cv = fromT;
            DrawClip(tw.From, frame, TransitionSourceMs(tw, tw.From, frame, tMs));
            RenderTarget toT = Free(_w, _h);
            CopyTarget(baseCv, toT);
            _holdB = fromT;
            _cv = toT;
            DrawClip(tw.To, frame, TransitionSourceMs(tw, tw.To, frame, tMs));
            _cv = baseCv;
            _holdA = null;
            _holdB = null;
            if (_transitionRenderer == null) _transitionRenderer = new TransitionRenderer();
            // fromT ve toT'yi tutarken hedef (baseCv) üçüncü yüzeydir: hiçbiri çakışmaz
            _transitionRenderer.Render(pt.Inst, fromT, toT, baseCv, progress, (tMs - tw.StartMs) / 1000.0, tw.DurationMs / 1000.0, _fps.Value);
        }

        private static void CopyTarget(RenderTarget source, RenderTarget destination)
        {
            TransitionRenderer.Copy(source, destination);
        }

        /// <summary>
        /// Geçişin saati: kesme anı kareye oturduğu kadar kaydırılmış proje zamanı. Kesme tam karedeyse (olağan durum) zamanın kendisidir;
        /// değilse pencere de iki kliple birlikte kayar, geçişin ortası kliplerin değiştiği karede kalır.
        /// </summary>
        private double TransitionMs(long cutMs, long frame, double tMs)
        {
            double cut = _grid.SnapMs(cutMs);
            return cut == cutMs ? tMs : cutMs + TimeMap.MsOfFrame(_fps, frame - TimeMap.FrameAtMs(_fps, cutMs));
        }

        private TransitionWindow ActiveTransition(Track track, long frame, double tMs)
        {
            foreach (TransitionItem tr in track.Transitions)
            {
                TransitionWindow w = TransitionRules.Window(track, tr);
                if (w == null) continue;
                double ms = TransitionMs(w.CutMs, frame, tMs);
                if (ms >= w.StartMs && ms < w.EndMs) return w;
            }
            return null;
        }

        /// <summary>Klibin bu karede okunacak kaynak anı: yerel zaman, klibin oturduğu kareden sayılır (tam ms'ye aşağı yuvarlanır, eskisi gibi).</summary>
        private double ShownSourceMs(ClipItem clip, long frame)
        {
            return Timeline.SourceMs(clip, clip.StartMs + (long)Math.Floor(Math.Max(0.0, _grid.LocalMs(clip, frame)) + 1e-6));
        }

        /// <summary>
        /// Geçiş penceresinde bir klibin okunacak kaynak anı. Klip kendi aralığındaysa normal kaynak zamanı; aralığın dışındaysa (giren klibin başından önce,
        /// çıkan klibin sonundan sonra) kaynak zamanı hızla uzatılır ve kaynak sınırlarına (0, medya süresi) kıstırılır: pay yoksa kare donar.
        /// </summary>
        private double TransitionSourceMs(TransitionWindow tw, ClipItem clip, long frame, double tMs)
        {
            FrameSpan span = _grid.Of(clip);
            if (clip.FreezeAtMs.HasValue) return clip.FreezeAtMs.Value;   // G68: donmuş parça geçişte de aynı kare
            if (clip.IsImage) return Math.Max(0.0, Math.Min(_grid.LocalMs(clip, frame), clip.DurationMs.Value));
            if (span.Contains(frame)) return ShownSourceMs(clip, frame);
            bool before = frame < span.StartFrame;
            if (clip.Reverse) return before ? clip.OutMs : clip.InMs;   // G68: ters klipte pay yok, uç kare donar
            MediaRef media = _doc.FindMedia(clip.Media);
            double last = media != null && media.DurationMs > 0 ? Math.Max(clip.OutMs - 1, media.DurationMs - 1) : clip.OutMs;
            if (before) return Math.Max(0.0, clip.InMs + _grid.LocalMs(clip, frame) * clip.Speed);   // giren klibin başından ÖNCE
            return Math.Min(last, clip.OutMs + (tMs - tw.CutMs) * clip.Speed);                       // çıkan klibin sonundan SONRA
        }

        private void DrawText(TextItem item, long frame)
        {
            TextRenderer.Prepared tp;
            if (!_texts.TryGetValue(item, out tp)) return;   // stili hatalı yazı çizime eklenmedi
            TransformData tr = item.Transform;
            double local = Math.Floor(_grid.LocalMs(item, frame) + 1e-6);   // yazı canlandırması tam ms ile çalışır
            if (TryDrawTextMotion(item, tp, frame, local)) return;   // G101
            SKBlender blender = null;
            using (var scope = _cv.Draw())
            {
                SKCanvas canvas = scope.Canvas;
                bool blended = BlendModes.ForStorage(item.Blend) != null;
                using (var layerPaint = new SKPaint())
                {
                    // G57-B: karışım modu varsa yazı önce şeffaf bir katmana çizilir, katman seçilen modla tuvale bindirilir
                    if (blended)
                    {
                        blender = SetBlend(layerPaint, item.Blend);
                        canvas.SaveLayer(layerPaint);
                    }
                    _textRenderer.Draw(canvas, tp, local, _w, _h,
                        Val(item, "transform.x", tr.X, local), Val(item, "transform.y", tr.Y, local),
                        Val(item, "transform.scale", tr.Scale, local), Val(item, "transform.rotationDeg", tr.RotationDeg, local),
                        Val(item, "transform.opacity", tr.Opacity, local));
                    if (blended) canvas.Restore();
                }
            }
            if (blender != null) blender.Dispose();
        }

        private void DrawClip(ClipItem clip, long frame, double sourceMs)
        {
            TransformData tr = clip.Transform;
            if (tr == null) return;
            bool generator = clip.Generator != null;   // G59
            MediaRef media = generator ? null : _doc.FindMedia(clip.Media);
            if (!generator && (media == null || media.Kind == MediaRef.AudioKind)) return;

            double local = Math.Max(0.0, _grid.LocalMs(clip, frame));
            double opacity = Math.Max(0.0, Math.Min(1.0, Val(clip, "transform.opacity", tr.Opacity, local)));
            double scale = Val(clip, "transform.scale", tr.Scale, local);
            if (opacity <= 0.0 || scale <= 0.0) return;

            // Kaynak kare ve "tuvale sığdır" boyutu (scale 1'de klibin tuvaldeki piksel boyutu)
            RenderTarget src;
            double fitW, fitH;
            if (generator)
            {
                // G59: kaynak = tuval boyunda formülle çizilen kare; sonrası (klip efektleri, dönüşüm, maske, karışım) dosya kliplerinin aynısı
                src = RunGenerator(clip, local);
                if (src == null) return;
                fitW = _w;
                fitH = _h;
            }
            else if (media.Kind == MediaRef.ImageKind)
            {
                src = GetImageTarget(media);
                if (src == null) return;
                double fit = Math.Min((double)_w / src.Width, (double)_h / src.Height);
                fitW = src.Width * fit;
                fitH = src.Height * fit;
            }
            else
            {
                if (media.Width < 1 || media.Height < 1 || !File.Exists(media.Path)) return;
                double fit = Math.Min((double)_w / media.Width, (double)_h / media.Height);
                fitW = media.Width * fit;
                fitH = media.Height * fit;
                // Kaynak, sığdır boyutunda okunur; medyanın kendi çözünürlüğünden büyük okumanın anlamı yok (büyütmeyi Skia yapar)
                int rw = (int)Math.Max(2, Math.Min(Math.Round(fitW), media.Width));
                int rh = (int)Math.Max(2, Math.Min(Math.Round(fitH), media.Height));
                VideoClipSource source;
                if (!_sources.TryGetValue(clip.Id, out source)) { source = new VideoClipSource(_fps, Media); _sources[clip.Id] = source; }
                string readPath = media.Path;
                long readDurationMs = media.DurationMs, k;
                bool seeksAnyFrame = clip.FreezeAtMs.HasValue;
                ReverseSource reverse;
                if (clip.FreezeAtMs.HasValue)
                    // G68 donmuş parça: hep aynı kaynak karesi
                    k = Math.Max(0, Math.Min(TimeMap.FrameAtMs(_fps, media.DurationMs) - 1, TimeMap.FrameAtMs(_fps, clip.FreezeAtMs.Value)));
                else if (clip.Reverse && _reverse.TryGetValue(clip.Id, out reverse))
                {
                    // G68 ters klip: hazır ters kopya DÜZ okunur (sıralı, hızlı). Kopya henüz yoksa (arka planda hazırlanıyor) aynı kare
                    // asıl kaynaktan okunur: görüntü doğru ama her karede yeniden konumlanıldığı için yavaş. Dışa aktarma kopyayı önceden hazırlar.
                    long j = reverse.ProxyFrame(clip, sourceMs);
                    if (reverse.IsReady) { readPath = reverse.Path; readDurationMs = reverse.DurationMs; k = j; }
                    else { k = reverse.EndFrame - 1 - j; seeksAnyFrame = true; }
                }
                else k = TimeMap.FrameAtMs(_fps, (long)Math.Round(sourceMs));
                source.Configure(readPath, rw, rh);
                source.LastUsed = _frameCounter;
                bool ok = source.Advance(k, readDurationMs);
                // G68: doğrudan bir kareye atlanıyorsa (donmuş parça, kopyasız ters klip) kaynağın son 1–3 karesi süre yuvarlaması yüzünden
                // olmayabilir: bir önceki kare denenir (düz oynatmada son karenin tutulmasıyla aynı sonuç)
                for (long back = 1; !ok && seeksAnyFrame && back <= 3 && k - back >= 0; back++) ok = source.Advance(k - back, readDurationMs);
                if (clip.FreezeAtMs.HasValue) source.CloseReader();   // tek kare yeter: çözülmüş kare tamponda kalır, ffmpeg süreci beklemede tutulmaz
                if (source.Error != null && !ReadErrors.Contains(source.Error)) ReadErrors.Add(source.Error);
                if (source.Warning != null && !ReadWarnings.Contains(source.Warning)) ReadWarnings.Add(source.Warning);
                if (!ok) return;
                src = SourceTarget(source);
            }

            // Klibin kendi efektleri (yalnız bu klibin pikselleri; zaman klibin başına göre)
            if (clip.Effects != null && clip.Effects.Count > 0)
                src = RunEffects(clip.Effects, Math.Max(frame, _grid.Of(clip).StartFrame), local, src, "clip:" + clip.Id, src.Width, src.Height, false);

            if (TryDrawClipMotion(clip, frame, local, src, fitW, fitH, opacity)) return;   // G101: hareketli klip iz bırakarak çizildi

            float sw = src.Width, sh = src.Height;
            double x = Val(clip, "transform.x", tr.X, local);
            double y = Val(clip, "transform.y", tr.Y, local);
            double rot = Val(clip, "transform.rotationDeg", tr.RotationDeg, local);
            float sx = (float)(scale * fitW / sw), sy = (float)(scale * fitH / sh);
            double ox, oy;
            tr.CenterOffset(fitW, fitH, scale, rot, out ox, out oy);   // G101 odak noktası; ortadaysa 0

            bool masked = clip.Mask != null;
            RenderTarget target = _cv;
            if (masked)
            {
                _layer = Free(_w, _h, src);   // klip efekti çıktısı tuval boyundaysa onunla çakışmasın
                _layer.Clear(SKColors.Transparent);
                target = _layer;
            }

            SKMatrix total;
            SKBlender blender = null;   // G57-B: karışım modu (çizim bitince bırakılır)
            using (var scope = target.Draw())
            using (SKImage image = src.Snapshot())
            using (var paint = new SKPaint())
            {
                SKCanvas canvas = scope.Canvas;
                canvas.Translate((float)(x * _w + ox), (float)(y * _h + oy));
                canvas.RotateDegrees((float)rot);
                canvas.Scale(tr.FlipH ? -1f : 1f, tr.FlipV ? -1f : 1f);
                canvas.Scale(sx, sy);
                canvas.Translate(-sw / 2f, -sh / 2f);
                total = canvas.TotalMatrix;

                if (tr.Crop != null)
                {
                    double cl = Val(clip, "transform.crop.l", tr.Crop.L, local), ct = Val(clip, "transform.crop.t", tr.Crop.T, local);
                    double cr = Val(clip, "transform.crop.r", tr.Crop.R, local), cb = Val(clip, "transform.crop.b", tr.Crop.B, local);
                    if (cl > 0 || ct > 0 || cr > 0 || cb > 0)
                        canvas.ClipRect(new SKRect((float)(cl * sw), (float)(ct * sh), (float)((1 - cr) * sw), (float)((1 - cb) * sh)), SKClipOperation.Intersect, true);
                }
                if (!masked)
                {
                    paint.Color = new SKColor(255, 255, 255, (byte)Math.Round(opacity * 255.0));
                    blender = SetBlend(paint, clip.Blend);
                }
                bool minify = Math.Abs(sx) < 0.6f || Math.Abs(sy) < 0.6f;
                canvas.DrawImage(image, 0, 0, minify ? _linearMip : _linear, paint);
            }
            if (blender != null) blender.Dispose();

            if (!masked) return;

            // Maske: katmanın alfası maske kapsamıyla çarpılır, sonra katman opaklıkla tuvale bindirilir
            SKMatrix inverse;
            if (!total.TryInvert(out inverse)) return;
            if (_masks == null) _masks = new MaskShaders();
            _masks.ApplyCoverage(_layer, MakeMask(clip, clip.Mask, local, inverse, sw, sh));
            SKBlender layerBlender = null;
            using (var scope = _cv.Draw())
            using (SKImage layerImage = _layer.Snapshot())
            using (var paint = new SKPaint { Color = new SKColor(255, 255, 255, (byte)Math.Round(opacity * 255.0)) })
            {
                layerBlender = SetBlend(paint, clip.Blend);
                scope.Canvas.DrawImage(layerImage, 0, 0, paint);
            }
            if (layerBlender != null) layerBlender.Dispose();
            _layer = null;
        }

        /// <summary>
        /// G57-B: boyaya karışım modunu koyar. add/screen LİNEER ışık uzayında (efektlerle aynı kural: gamma kodlu sayıları doğrudan toplamak orta tonları patlatır);
        /// ötekiler Skia modu. Dönen blender (varsa) çizim BİTİNCE bırakılır.
        /// </summary>
        private SKBlender SetBlend(SKPaint paint, string blend)
        {
            if (blend == null || blend == BlendModes.Normal) return null;
            if ((blend == "add" || blend == "screen") && EffectChain.LinearLightBlend)
            {
                if (_linearBlend == null) _linearBlend = new LinearBlend();
                SKBlender b = _linearBlend.Build(blend == "screen", 1f);
                paint.Blender = b;
                return b;
            }
            paint.BlendMode = BlendModeMap.Skia(blend);
            return null;
        }

        private MaskShaders.Params MakeMask(IAnimatable owner, MaskData m, double local, SKMatrix inverse, float boxW, float boxH)
        {
            return new MaskShaders.Params
            {
                Inverse = inverse,
                BoxW = boxW,
                BoxH = boxH,
                X = (float)Val(owner, "mask.x", m.X, local),
                Y = (float)Val(owner, "mask.y", m.Y, local),
                W = (float)Val(owner, "mask.w", m.W, local),
                H = (float)Val(owner, "mask.h", m.H, local),
                Feather = (float)Val(owner, "mask.feather", m.Feather, local),
                Ellipse = m.Shape == "ellipse",
                Invert = m.Invert
            };
        }

        // ---------------------------------------------------------------- G59 üretici
        /// <summary>
        /// Üreticiyi tuval boyunda bir yüzeye çizer (girdi: saydam boş yüzey) ve o yüzeyi döner; hazır değilse ya da Karışım % 0 ise null.
        /// Zaman klibin yerel zamanıdır (klip başı 0). Zarf yok: klip boyunca uEnv = 1; geçiş penceresinde klip sonunun ötesine taşan anlarda
        /// formül akmaya devam eder (videonun "pay" kareleri gibi). Çıktı önbelleklenmez: her kare formülden yeniden hesaplanır.
        /// </summary>
        private RenderTarget RunGenerator(ClipItem clip, double localMs)
        {
            PreparedEffect p;
            if (!_prepared.TryGetValue(clip.Generator, out p)) return null;   // hatalı üretici çizime eklenmedi
            p.Update(this, localMs);
            if (p.Inst.Mix <= 0f) return null;
            long length = Math.Max(1L, clip.DurationMs ?? 1);
            p.Inst.Values.Envelope.HoldMs = (int)Math.Min(int.MaxValue, Math.Max(length, (long)Math.Floor(localMs) + 1));

            if (_blank == null || _blank.Width != _w || _blank.Height != _h)
            {
                if (_blank != null) _blank.Dispose();
                _blank = _useGpu ? _gpu.CreateTarget(_w, _h) : RenderTarget.CreateCpu(_w, _h);
                _blank.Clear(SKColors.Transparent);
            }
            string key = "generator:" + clip.Id;
            EffectChain chain;
            if (!_chains.TryGetValue(key, out chain)) { chain = new EffectChain { Fps = _fps.Value }; _chains[key] = chain; }
            chain.Fps = _fps.Value;
            RenderTarget dst = Free(_w, _h);
            chain.Items.Clear();
            chain.Items.Add(p.Inst);
            chain.Render(_blank, dst, localMs / 1000.0);
            chain.Items.Clear();
            return dst;
        }

        // ---------------------------------------------------------------- Efektler

        /// <summary>
        /// Efekt listesini input'a uygular; sonucu tutan bitmap'i döner (etkin efekt yoksa input'un kendisi).
        /// frame: çizilen kare; hangi efektin etkin olduğunu o belirler (FrameGrid). baseMs: aynı karenin, öğelerin başlangıcının göreli olduğu
        /// saatteki anı (efekt izinde proje zamanı, klip efektinde klip yerel zamanı).
        /// Ardışık maskesiz efektler tek zincir olur; maskeli efekt tek başına çalışır ve sonuç mix(girdi, efektli, maske) olur.
        /// </summary>
        private RenderTarget RunEffects(List<EffectItem> items, long frame, double baseMs, RenderTarget input, string chainKey, int w, int h, bool canvasSpace)
        {
            if (SkipEffects) return input;   // G64: önce/sonra perdesi — efektsiz kare
            _activeScratch.Clear();
            foreach (EffectItem item in items)
            {
                PreparedEffect p;
                if (!_prepared.TryGetValue(item, out p)) continue;   // hatalı efekt çizime eklenmedi
                FrameSpan span = _grid.Of(item);
                if (!span.Contains(frame)) continue;
                p.Update(this, baseMs - span.OriginMs);
                if (p.Inst.Mix <= 0f) continue;
                _activeScratch.Add(p);
            }
            if (_activeScratch.Count == 0) return input;

            EffectChain chain;
            if (!_chains.TryGetValue(chainKey, out chain)) { chain = new EffectChain { Fps = _fps.Value }; _chains[chainKey] = chain; }
            double seconds = baseMs / 1000.0;

            RenderTarget current = input;
            int i = 0;
            while (i < _activeScratch.Count)
            {
                if (_activeScratch[i].Item.Mask == null)
                {
                    chain.Items.Clear();
                    int j = i;
                    while (j < _activeScratch.Count && _activeScratch[j].Item.Mask == null) chain.Items.Add(_activeScratch[j++].Inst);
                    RenderTarget dst = Free(w, h, current);
                    chain.Render(current, dst, seconds);
                    current = dst;
                    i = j;
                }
                else
                {
                    PreparedEffect p = _activeScratch[i];
                    chain.Items.Clear();
                    chain.Items.Add(p.Inst);
                    RenderTarget fx = Free(w, h, current);
                    chain.Render(current, fx, seconds);
                    RenderTarget dst = Free(w, h, current, fx);
                    if (_masks == null) _masks = new MaskShaders();
                    // Efekt maskesi tuvale (ya da klibin kendi kutusuna) göre; ek dönüşüm yok → ters matris birim
                    _masks.Mix(current, fx, dst, MakeMask(p.Item, p.Item.Mask, baseMs - _grid.Of(p.Item).OriginMs, SKMatrix.CreateIdentity(), w, h));
                    current = dst;
                    i++;
                }
            }
            chain.Items.Clear();
            return current;
        }

        // ---------------------------------------------------------------- Kamera

        private void ApplyCamera(double tMs)
        {
            if (TryApplyCameraMotion(tMs)) return;   // G101
            CameraData cam = _doc.Camera;
            double x = Val(cam, "x", cam.X, tMs), y = Val(cam, "y", cam.Y, tMs);
            double zoom = Val(cam, "zoom", cam.Zoom, tMs), rot = Val(cam, "rotationDeg", cam.RotationDeg, tMs);
            double amp = Val(cam, "shake.amp", cam.Shake.Amp, tMs), freq = Val(cam, "shake.freq", cam.Shake.Freq, tMs);
            if (x == 0.5 && y == 0.5 && zoom == 1.0 && rot == 0.0 && amp <= 0.0) return;

            double shakeX, shakeY;
            CameraShake(cam, amp, freq, tMs, ref zoom, out shakeX, out shakeY);

            RenderTarget dst = Free(_w, _h, _cv);
            dst.Clear(_background);
            using (var scope = dst.Draw())
            using (SKImage image = _cv.Snapshot())
            using (var paint = new SKPaint())
            {
                SKCanvas canvas = scope.Canvas;
                // Kamera sahneyi hareket ettirir: bakılan nokta (x·W, y·H) ekranın ortasına gelir; zoom ve döndürme o noktanın etrafında.
                canvas.Translate((float)(_w / 2.0 + shakeX), (float)(_h / 2.0 + shakeY));
                canvas.RotateDegrees((float)rot);
                canvas.Scale((float)zoom, (float)zoom);
                canvas.Translate((float)(-x * _w), (float)(-y * _h));
                canvas.DrawImage(image, 0, 0, Math.Abs(zoom) < 0.6 ? _linearMip : _linear, paint);
            }
            _cv = dst;
        }

        /// <summary>Sarsıntı: tohumlu, zamana bağlı yumuşak gürültü (System.Random yok). amp = kısa kenarın oranı olarak en büyük kayma.</summary>
        private void CameraShake(CameraData cam, double amp, double freq, double tMs, ref double zoom, out double shakeX, out double shakeY)
        {
            shakeX = shakeY = 0;
            if (amp <= 0.0) return;
            double shortSide = Math.Min(_w, _h);
            shakeX = amp * shortSide * ShakeNoise(cam.Shake.Seed, 0, tMs / 1000.0, freq);
            shakeY = amp * shortSide * ShakeNoise(cam.Shake.Seed, 1, tMs / 1000.0, freq);
            zoom *= 1.0 + 2.0 * amp;   // kayma kenarlardan boşluk göstermesin diye hafifçe yakınlaş
        }

        /// <summary>
        /// Tohumlu, yumuşak gürültü −1..1: zaman ekseninde saniyede 'freq' hücre; her hücre köşesine tamsayı karması (tohum, kanal, hücre)
        /// ile bir değer verilir, hücre içinde smoothstep ile iki köşe arası geçilir. Aynı tohum + zaman → aynı sayı.
        /// </summary>
        internal static double ShakeNoise(int seed, int channel, double seconds, double freq)
        {
            double u = seconds * freq;
            long cell = (long)Math.Floor(u);
            double f = u - cell;
            double a = Hash(seed, channel, cell), b = Hash(seed, channel, cell + 1);
            double s = f * f * (3.0 - 2.0 * f);
            return a + (b - a) * s;
        }

        private static double Hash(int seed, int channel, long cell)
        {
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B1u ^ (uint)channel * 0x85EBCA77u ^ (uint)cell * 0xC2B2AE3Du ^ (uint)(cell >> 32) * 0x27D4EB2Fu;
                h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
                return h / (double)uint.MaxValue * 2.0 - 1.0;
            }
        }

        // ---------------------------------------------------------------- Görseller

        /// <summary>
        /// Görselin çizim hedefi. CPU: bitmap'i saran hedef. GPU: görsel dokuya BİR KEZ yüklenir ve dosya değişmedikçe önbellekte kalır
        /// (klip süresince ve sonra); belge değişince ya da bağlam kapanınca bırakılır.
        /// </summary>
        private RenderTarget GetImageTarget(MediaRef media)
        {
            SKBitmap bmp = GetImage(media);
            if (bmp == null) return null;
            RenderTarget t;
            if (_imageTargets.TryGetValue(media.Path, out t))
            {
                bool same = _useGpu ? _imageGpuOf.Contains(t) && t.Width == bmp.Width && t.Height == bmp.Height : ReferenceEquals(t.Bitmap, bmp);
                if (same) return t;
                _imageGpuOf.Remove(t);
                t.Dispose();
                _imageTargets.Remove(media.Path);
            }
            if (_useGpu)
            {
                t = _gpu.CreateTarget(bmp.Width, bmp.Height);
                t.WriteBitmap(bmp);
                _imageGpuOf.Add(t);
            }
            else t = RenderTarget.Wrap(bmp);
            _imageTargets[media.Path] = t;
            return t;
        }

        /// <summary>Video karesinin çizim hedefi: CPU'da bitmap'i saran hedef; GPU'da yalnız kare DEĞİŞTİYSE dokuya yüklenir (duraklatılmış yeniden çizimde yükleme yok).</summary>
        private RenderTarget SourceTarget(VideoClipSource source)
        {
            if (!_useGpu) return source.Target;
            if (source.GpuTarget == null || source.GpuTarget.Width != source.Width || source.GpuTarget.Height != source.Height)
            {
                source.ReleaseGpu();
                source.GpuTarget = _gpu.CreateTarget(source.Width, source.Height);
            }
            if (source.GpuVersion != source.Version)
            {
                source.GpuTarget.WriteBitmap(source.Bitmap);
                source.GpuVersion = source.Version;
            }
            return source.GpuTarget;
        }

        private SKBitmap GetImage(MediaRef media)
        {
            string path = media.Path;
            string stamp = null;
            try
            {
                var fi = new FileInfo(path);
                if (fi.Exists) stamp = fi.Length.ToString(CultureInfo.InvariantCulture) + ":" + fi.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (stamp == null) { ImageError(media, "dosya bulunamadı"); return null; }

            SKBitmap bmp;
            string oldStamp;
            if (_images.TryGetValue(path, out bmp) && _imageStamps.TryGetValue(path, out oldStamp) && oldStamp == stamp) return bmp;
            if (bmp != null)
            {
                RenderTarget old;
                if (_imageTargets.TryGetValue(path, out old)) { _imageGpuOf.Remove(old); old.Dispose(); _imageTargets.Remove(path); }
                bmp.Dispose();
                _images.Remove(path);
            }

            string error;
            bmp = LoadPremul(path, out error);
            if (bmp == null) { ImageError(media, error); return null; }
            _images[path] = bmp;
            _imageStamps[path] = stamp;
            return bmp;
        }

        private void ImageError(MediaRef media, string why)
        {
            if (!_imageErrors.Add(media.Id)) return;
            ReadErrors.Add(new EngineError(ErrorCodes.MediaDecodeFailed, Msg.T("engine.render.couldNotReadTheImage", "Görsel okunamadı ({0}, {1}): {2}", media.Id, media.Path, why),
                Msg.T("engine.keyColor.makeSureTheFileExistsAnd", "dosyanın var ve geçerli bir PNG/JPG olduğundan emin olun"), "media"));
        }

        /// <summary>
        /// Görseli PREMULTIPLIED alfa ile çözer. Premultiplied: renk kanalları alfa ile ÇARPILMIŞ saklanır (yarı saydam kırmızı = (0,5·255, 0, 0, 0,5·255)).
        /// Skia'nın birleştirme formülleri bunu bekler; düz (straight) alfa sanılırsa kenarda koyu/açık hale çıkar. Dönüşümü codec yapar
        /// (hedef bilgisini açıkça Premul veririz), biz bayt işlemeyiz.
        /// </summary>
        internal static SKBitmap LoadPremul(string path, out string error)
        {
            error = null;
            try
            {
                using (SKCodec codec = SKCodec.Create(path))
                {
                    if (codec == null) { error = "dosya tanınan bir görsel biçimi değil"; return null; }
                    SKImageInfo src = codec.Info;
                    var info = new SKImageInfo(src.Width, src.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                    var bmp = new SKBitmap(info);
                    SKCodecResult r = codec.GetPixels(info, bmp.GetPixels());
                    if (r != SKCodecResult.Success && r != SKCodecResult.IncompleteInput)
                    {
                        bmp.Dispose();
                        error = "çözülemedi (" + r + ")";
                        return null;
                    }
                    return bmp;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        // ---------------------------------------------------------------- Bitmap havuzu ve yardımcılar

        /// <summary>
        /// w×h boyutlu havuz bitmap'i verir; busy listesindekiler ile o anki tuval/katman verilmez. Havuz ömür boyu yaşar (kare başına yeni yüzey yok).
        /// </summary>
        private RenderTarget Free(int w, int h, RenderTarget busyA = null, RenderTarget busyB = null)
        {
            long key = ((long)w << 32) | (uint)h;
            List<RenderTarget> list;
            if (!_pool.TryGetValue(key, out list)) { list = new List<RenderTarget>(); _pool[key] = list; }
            foreach (RenderTarget b in list)
                if (!ReferenceEquals(b, busyA) && !ReferenceEquals(b, busyB) && !ReferenceEquals(b, _cv) && !ReferenceEquals(b, _layer)
                    && !ReferenceEquals(b, _holdA) && !ReferenceEquals(b, _holdB)) return b;
            if (list.Count >= PoolSlotsPerSize)
                throw new InvalidOperationException("Yüzey havuzu doldu (" + w + "x" + h + "): iç hata, çok fazla eşzamanlı ara yüzey.");
            RenderTarget created = _useGpu ? _gpu.CreateTarget(w, h) : RenderTarget.CreateCpu(w, h);
            list.Add(created);
            return created;
        }

        /// <summary>
        /// GPU'dan CPU'ya düşer: nedeni günlüğe yazılır, GPU'ya ait her şey (havuz, görsel dokuları, klip dokuları, zincir ara yüzeyleri) bırakılır.
        /// CPU'daki kaynak kareler ve görsel bitmap'leri zaten elde olduğundan sonraki çizim kaldığı yerden CPU'da sürer.
        /// </summary>
        private void FallBackToCpu(string reason, Exception cause)
        {
            if (_gpu != null) _gpu.Fail(reason, cause);
            _useGpu = false;
            _cv = null;
            _layer = null;
            _holdA = null;
            _holdB = null;
            foreach (List<RenderTarget> list in _pool.Values) foreach (RenderTarget b in list) b.Dispose();
            _pool.Clear();
            if (_blank != null) { _blank.Dispose(); _blank = null; }   // G59
            foreach (EffectChain c in _chains.Values) c.ReleaseGpuSurfaces();
            foreach (RenderTarget t in _imageTargets.Values) t.Dispose();   // CPU sarmalayıcıları bitmap'e dokunmaz
            _imageTargets.Clear();
            _imageGpuOf.Clear();
            foreach (VideoClipSource src in _sources.Values) src.ReleaseGpu();
            if (_masks != null) _masks.ReleaseImages();
        }

        private void CloseIdleReaders()
        {
            foreach (VideoClipSource s in _sources.Values)
                if (s.HasReader && s.LastUsed != _frameCounter) s.CloseReader();
        }

        public void Dispose()
        {
            foreach (VideoClipSource s in _sources.Values) s.Dispose();
            _sources.Clear();
            foreach (EffectChain c in _chains.Values) c.Dispose();
            _chains.Clear();
            foreach (RenderTarget t in _imageTargets.Values) t.Dispose();
            _imageTargets.Clear();
            _imageGpuOf.Clear();
            foreach (SKBitmap b in _images.Values) b.Dispose();
            _images.Clear();
            foreach (List<RenderTarget> list in _pool.Values) foreach (RenderTarget b in list) b.Dispose();
            _pool.Clear();
            _cv = null;
            _layer = null;
            if (_blank != null) { _blank.Dispose(); _blank = null; }   // G59
            if (_masks != null) { _masks.Dispose(); _masks = null; }
            _prepared.Clear();
            _transitions.Clear();
            if (_transitionRenderer != null) { _transitionRenderer.Dispose(); _transitionRenderer = null; }
            if (_linearBlend != null) { _linearBlend.Dispose(); _linearBlend = null; }
            if (_motion != null) { _motion.Dispose(); _motion = null; }
            _cache.Dispose();
            _isPrepared = false;
            if (_ownsGpu && _gpu != null) _gpu.Dispose();   // GPU kaynakları yukarıda bırakıldı: bağlam en son kapanır
        }
    }
}
