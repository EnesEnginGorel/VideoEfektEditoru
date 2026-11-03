using System.Collections.Generic;
using MyProject.Effects;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Render
{
    /// <summary>Belgedeki bir efekt öğesini çizime hazır EffectInstance'a çevirir (Renderer ve Compositor ortak kullanır).</summary>
    internal static class EffectInstanceFactory
    {
        /// <summary>
        /// Hatalıysa (bilinmeyen efekt, geçersiz parametre, derlenemeyen shader) hatayı errors'a yazar ve null döner.
        /// Parametreler + zarf efektin kendi doğrulayıcısından (aralık, tür) geçirilir.
        /// </summary>
        public static EffectInstance Build(IEffectSource effects, EffectCache cache, EffectItem item, string path, List<EngineError> errors)
        {
            EffectDescriptor descriptor = effects.Resolve(item.Effect);
            if (descriptor == null)
            {
                errors.Add(new EngineError(ErrorCodes.UnknownEffect, item.Id + ": bilinmeyen efekt '" + item.Effect + "'.",
                    Suggest.Hint(item.Effect, effects.Codes, "geçerli efektler"), path + ".effect"));
                return null;
            }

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

            CachedEffect cached = cache.Get(item.Effect, descriptor);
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
    }
}
