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
            EffectDescriptor descriptor = _effects.Resolve(item.Effect);
            if (descriptor == null)
            {
                errors.Add(new EngineError(ErrorCodes.UnknownEffect, item.Id + ": bilinmeyen efekt '" + item.Effect + "'.",
                    Suggest.Hint(item.Effect, _effects.Codes, "geçerli efektler"), path + ".effect"));
                return null;
            }

            // Belgedeki parametreler + zarf, efektin kendi doğrulayıcısından (aralık, tür) geçirilir
            var preset = new JObject
            {
                ["schemaVersion"] = PresetValues.SupportedSchemaVersion,
                ["params"] = item.Params != null ? item.Params.DeepClone() : new JObject()
            };
            if (item.Envelope != null)
                preset["envelope"] = new JObject
                {
                    ["attackMs"] = item.Envelope.AttackMs,
                    ["holdMs"] = item.Envelope.HoldMs,
                    ["decayMs"] = item.Envelope.DecayMs,
                    ["curve"] = item.Envelope.Curve
                };
            PresetParseResult parsed = PresetValues.TryParse(preset.ToString(Formatting.None), descriptor);
            if (!parsed.Success)
            {
                errors.Add(new EngineError(ErrorCodes.InvalidValue, item.Id + ": parametreler geçersiz: " + string.Join("; ", parsed.Errors),
                    "efektin parametre aralıklarına bakın (vfxcli catalog)", path + ".params"));
                return null;
            }

            CachedEffect cached = _cache.Get(item.Effect, descriptor);
            if (cached.Effect == null)
            {
                errors.Add(new EngineError(ErrorCodes.CompileError, item.Id + ": '" + item.Effect + "' efekti derlenemedi: " + cached.ErrorText,
                    "efekt dosyasındaki ilgili satırı düzeltin (docs\\EFEKT_YAZMA.md)", path + ".effect"));
                return null;
            }

            return new EffectInstance
            {
                Effect = cached.Effect,
                Descriptor = descriptor,
                Values = parsed.Values,
                StartSeconds = item.StartMs / 1000.0,
                Intensity = (float)item.Intensity,
                Mix = (float)item.Mix,
                Seed = item.Seed
            };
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
