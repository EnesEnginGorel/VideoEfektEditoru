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
                errors.Add(new EngineError(ErrorCodes.UnknownEffect, Msg.T("engine.render.unknownTransition", "{0}: bilinmeyen geçiş '{1}'.", item.Id, item.Transition),
                    Suggest.Hint(item.Transition, TransitionLibrary.Codes, Msg.T("engine.label.validTransitions", "geçerli geçişler")), path + ".transition"));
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
                errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.render.invalidParameters", "{0}: parametreler geçersiz: {1}", item.Id, string.Join("; ", parsed.Errors)),
                    Msg.T("engine.render.checkTheParameterRangesOfThe3", "geçişin parametre aralıklarına bakın (katalog: transitions)"), path + ".params"));
                return null;
            }

            CachedEffect cached = cache.Get("transition:" + item.Transition, descriptor);
            if (cached.Effect == null)
            {
                errors.Add(new EngineError(ErrorCodes.CompileError, Msg.T("engine.render.transitionCouldNotBeCompiled", "{0}: '{1}' geçişi derlenemedi: {2}", item.Id, item.Transition, cached.ErrorText),
                    Msg.T("engine.render.fixTheLineInTheTransition", "geçiş dosyasındaki ilgili satırı düzeltin (docs\\EFEKT_YAZMA.md §15)"), path + ".transition"));
                return null;
            }

            int seed = 0;
            if (item.Id != null && item.Id.Length > 3) int.TryParse(item.Id.Substring(3), NumberStyles.None, CultureInfo.InvariantCulture, out seed);
            return new TransitionInstance { Effect = cached.Effect, Descriptor = descriptor, Values = parsed.Values, Seed = seed };
        }
    }
}
