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
        private FrameRate _fps;
        private bool _prepared;

        public Renderer(IEffectSource effects)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            _effects = effects;
        }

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
            _chain.Items.Clear();
            _prepared = false;

            FrameRate fps;
            if (!FrameRate.TryParse(snapshot.Fps, out fps) || !fps.IsValid)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, "Belgedeki kare hızı anlaşılamadı: \"" + snapshot.Fps + "\".",
                    "kesir olarak verin: \"30/1\", \"30000/1001\"", "fps"));
                return result;
            }
            _fps = fps;
            _chain.Fps = fps.Value;
            result.Fps = fps;

            Track track = snapshot.EffectsTrack;
            if (track != null)
            {
                int trackIndex = snapshot.Tracks.IndexOf(track);
                for (int i = 0; i < track.Items.Count; i++)
                {
                    EffectInstance inst = BuildInstance(track.Items[i], "tracks[" + trackIndex + "].items[" + i + "]", result.Errors);
                    if (inst == null) continue;
                    _chain.Items.Add(inst);
                }
            }
            result.ActiveItemCount = _chain.Items.Count;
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
            _chain.Render(bgraIn, bgraOut, width, height, seconds);
        }

        /// <summary>Zinciri ve önbelleği (derlenmiş efektler dahil) bırakır.</summary>
        public void Dispose()
        {
            _chain.Dispose();
            _cache.Dispose();
        }
    }
}
