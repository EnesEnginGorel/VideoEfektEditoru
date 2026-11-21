using System.Collections.Generic;
using System.Globalization;
using MyProject.Effects;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Render
{
    /// <summary>G53: belgedeki bir geçişi (TransitionItem) çizime hazır TransitionInstance'a çevirir (Compositor kullanır).</summary>
    internal static class TransitionInstanceFactory
    {
        /// <summary>Hatalıysa (bilinmeyen geçiş, geçersiz parametre, derlenemeyen shader) hatayı errors'a yazar ve null döner.</summary>
        public static TransitionInstance Build(EffectCache cache, TransitionItem item, string path, List<EngineError> errors, out string curve)
        {
            curve = EffectMeta.DefaultTransitionCurve;
            EffectDescriptor descriptor = TransitionLibrary.Resolve(item.Transition);
            if (descriptor == null)
            {
                errors.Add(new EngineError(ErrorCodes.UnknownEffect, item.Id + ": bilinmeyen geçiş '" + item.Transition + "'.",
                    Suggest.Hint(item.Transition, TransitionLibrary.Codes, "geçerli geçişler"), path + ".transition"));
                return null;
            }
            curve = descriptor.Meta.TransitionCurve;

            var preset = new JObject
            {
                ["schemaVersion"] = PresetValues.SupportedSchemaVersion,
                ["params"] = item.Params != null ? item.Params.DeepClone() : new JObject()
            };
            PresetParseResult parsed = PresetValues.TryParse(preset.ToString(Formatting.None), descriptor);
            if (!parsed.Success)
            {
                errors.Add(new EngineError(ErrorCodes.InvalidValue, item.Id + ": parametreler geçersiz: " + string.Join("; ", parsed.Errors),
                    "geçişin parametre aralıklarına bakın (katalog: transitions)", path + ".params"));
                return null;
            }

            CachedEffect cached = cache.Get("transition:" + item.Transition, descriptor);
            if (cached.Effect == null)
            {
                errors.Add(new EngineError(ErrorCodes.CompileError, item.Id + ": '" + item.Transition + "' geçişi derlenemedi: " + cached.ErrorText,
                    "geçiş dosyasındaki ilgili satırı düzeltin (docs\\EFEKT_YAZMA.md §15)", path + ".transition"));
                return null;
            }

            int seed = 0;
            if (item.Id != null && item.Id.Length > 3) int.TryParse(item.Id.Substring(3), NumberStyles.None, CultureInfo.InvariantCulture, out seed);
            return new TransitionInstance { Effect = cached.Effect, Descriptor = descriptor, Values = parsed.Values, Seed = seed };
        }
    }
}
