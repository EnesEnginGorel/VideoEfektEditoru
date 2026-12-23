using System;
using System.Collections.Generic;
using MyProject.Effects;
using MyProject.Video;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Render
{
    public sealed class RenderPrepareResult
    {
        public bool Ok { get { return Errors.Count == 0; } }
        public List<EngineError> Errors { get; } = new List<EngineError>();
        /// <summary>Zincire eklenen (hatasız) öğe sayısı.</summary>
        public int ActiveItemCount { get; internal set; }
        public FrameRate Fps { get; internal set; }
    }

    /// <summary>
    /// Proje belgesinden görüntü üretir. Önizleme (editör) ve dışa aktarma AYNI kodu kullanır, bu yüzden aynı görünürler.
    ///
    /// YALNIZ oluşturulduğu iş parçacığında kullanılır (K-025: tek render iş parçacığı): Skia nesneleri ve derlenmiş
    /// efektler iş parçacıkları arasında paylaşılmaz. UI'ya bitmiş kare (bayt dizisi) verilir.
    /// </summary>
    public sealed class Renderer : IDisposable
    {
        private readonly IEffectSource _effects;
        private readonly EffectCache _cache = new EffectCache();
        private readonly EffectChain _chain = new EffectChain();
        // Hazır efektler ve oturdukları kareler (G100); her karede yalnız o karede etkin olanlar zincire konur
        private readonly List<KeyValuePair<FrameSpan, EffectInstance>> _items = new List<KeyValuePair<FrameSpan, EffectInstance>>();
        private FrameRate _fps;
        private bool _prepared;
        private readonly GpuDevice _gpu;
        private readonly bool _ownsGpu;
        private bool _useGpu;
        private readonly string _cpuInfo;

        /// <summary>CPU'da çizer (varsayılan: sandbox, vfxcli, MCP; çıktı bayt bayt belirlenimli).</summary>
        public Renderer(IEffectSource effects) : this(effects, RenderBackend.Cpu)
        {
        }

        /// <summary>
        /// İstenen arka uçla çizer. GPU bağlamı BU iş parçacığında kurulur ve Renderer yalnız burada kullanılır/Dispose edilir.
        /// GPU kurulamazsa ya da bir karede başarısız olursa CPU'ya düşer (kare CPU'da yeniden çizilir).
        /// </summary>
        public Renderer(IEffectSource effects, RenderBackend backend)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            _effects = effects;
            string reason;
            _gpu = GpuDevice.TryCreate(backend, out reason);
            _ownsGpu = _gpu != null;
            _cpuInfo = backend == RenderBackend.Cpu ? "CPU" : "CPU (" + reason + ")";
            StartGpu();
        }

        /// <summary>Hazır bir GPU cihazını paylaşır (sahibi çağırandır; null = CPU).</summary>
        public Renderer(IEffectSource effects, GpuDevice sharedDevice)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            _effects = effects;
            _gpu = sharedDevice;
            _cpuInfo = "CPU";
            StartGpu();
        }

        private void StartGpu()
        {
            _useGpu = _gpu != null;
            if (_useGpu) _chain.UseGpu(_gpu);
        }

        /// <summary>"GPU: Intel(R) UHD Graphics" ya da "CPU" / "CPU (nedeni)". Düşüş olursa nedeni de içerir.</summary>
        public string BackendInfo { get { return _gpu != null ? _gpu.Describe() : _cpuInfo; } }

        /// <summary>Şu an GPU'da mı çiziyor (düşüş olunca false).</summary>
        public bool IsGpu { get { return _useGpu; } }

        /// <summary>Tanı: şimdiye kadarki gerçek shader derleme sayısı.</summary>
        public int CompileCount { get { return _cache.CompileCount; } }

        /// <summary>
        /// Belgeden efekt zincirini kurar. Çağıran DEĞİŞMEZ kopya verir (EditorSession.Snapshot()); belge saklanmaz.
        /// Hatalı öğe zincire EKLENMEZ ama diğerleri eklenir (bozuk bir kullanıcı efekti yüzünden önizleme kararmasın);
        /// hatalar sonuçta listelenir.
        /// </summary>
        public RenderPrepareResult Prepare(ProjectDocument snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException("snapshot");
            var result = new RenderPrepareResult();
            _items.Clear();
            _prepared = false;

            FrameRate fps;
            if (!FrameRate.TryParse(snapshot.Fps, out fps) || !fps.IsValid)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.clipTime.couldNotReadTheFrameRate", "Belgedeki kare hızı anlaşılamadı: \"{0}\".", snapshot.Fps),
                    Msg.T("engine.render.giveItAsAFraction30", "kesir olarak verin: \"30/1\", \"30000/1001\""), "fps"));
                return result;
            }
            _fps = fps;
            _chain.Fps = fps.Value;
            result.Fps = fps;
            var grid = new FrameGrid(snapshot, fps);

            // G94: BÜTÜN effects izleri, alttan üste. Eskiden yalnız İLK iz okunuyordu: ilk iz boş, efekt ikinci izdeyse efekt sessizce kayboluyordu.
            for (int trackIndex = 0; trackIndex < snapshot.Tracks.Count; trackIndex++)
            {
                Track track = snapshot.Tracks[trackIndex];
                for (int i = 0; i < track.Items.Count; i++)
                {
                    EffectInstance inst = BuildInstance(track.Items[i], "tracks[" + trackIndex + "].items[" + i + "]", result.Errors);
                    if (inst == null) continue;
                    FrameSpan span = grid.Of(track.Items[i]);
                    inst.StartSeconds = span.OriginMs / 1000.0;
                    _items.Add(new KeyValuePair<FrameSpan, EffectInstance>(span, inst));
                }
            }
            result.ActiveItemCount = _items.Count;
            _prepared = true;
            return result;
        }

        private EffectInstance BuildInstance(EffectItem item, string path, List<EngineError> errors)
        {
            return EffectInstanceFactory.Build(_effects, _cache, item, path, errors);
        }

        /// <summary>
        /// Bir kareyi işler. Zaman KARE DİZİNİNDEN hesaplanır (kesirli fps'te ms→double→kare yolu kayar, K-024).
        /// Tamponları çağıran verir ve yeniden kullanır (kare başına new byte[] yok).
        /// </summary>
        public void RenderFrame(byte[] bgraIn, byte[] bgraOut, int width, int height, long frameIndex)
        {
            if (!_prepared)
                throw new InvalidOperationException("Renderer hazır değil: önce Prepare(belge) çağırın (sonucunda kare hızı hatası olmadığından emin olun).");
            double seconds = TimeMap.MsOfFrame(_fps, frameIndex) / 1000.0;
            _chain.Items.Clear();
            foreach (KeyValuePair<FrameSpan, EffectInstance> it in _items)
                if (it.Key.Contains(frameIndex)) _chain.Items.Add(it.Value);
            if (_useGpu)
            {
                try
                {
                    if (!_gpu.IsUsable) throw new GpuException("GPU kullanılamıyor (bağlam kapatıldı ya da kayboldu)");
                    _chain.Render(bgraIn, bgraOut, width, height, seconds);
                    return;
                }
                catch (Exception ex) when (!(ex is GpuThreadException))
                {
                    // Hata = düşüş: kare CPU'da yeniden çizilir, oturumun geri kalanı CPU'da sürer
                    _gpu.Fail(ex.Message, ex);
                    _useGpu = false;
                    _chain.UseGpu(null);
                }
            }
            _chain.Render(bgraIn, bgraOut, width, height, seconds);
        }

        /// <summary>Zinciri ve önbelleği (derlenmiş efektler dahil) bırakır.</summary>
        public void Dispose()
        {
            _chain.Dispose();
            _cache.Dispose();
            if (_ownsGpu && _gpu != null) _gpu.Dispose();
        }
    }
}
