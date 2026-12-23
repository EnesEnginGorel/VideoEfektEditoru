using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Render
{
    /// <summary>G59: belgedeki bir üretici klibini (ClipItem.Generator) çizime hazır EffectInstance'a çevirir (Compositor kullanır).</summary>
    internal static class GeneratorInstanceFactory
    {
        /// <summary>
        /// Hatalıysa (bilinmeyen üretici, geçersiz parametre, derlenemeyen shader) hatayı errors'a yazar ve null döner.
        /// Karışım hep "normal"dir: üretici kendi görüntüsünü boş yüzeye YAZAR; altıyla nasıl birleşeceği klibin karışım modudur.
        /// </summary>
        public static EffectInstance Build(IEffectSource effects, EffectCache cache, ClipItem clip, string path, List<EngineError> errors)
        {
            EffectItem item = clip.Generator;
            EffectDescriptor descriptor = GeneratorLibrary.Resolve(effects, item.Effect);
            if (descriptor == null)
            {
                List<string> codes = GeneratorLibrary.AllCodes(effects);
                errors.Add(new EngineError(ErrorCodes.UnknownEffect, Msg.T("engine.render.unknownGeneratorValidGenerators", "{0}: bilinmeyen üretici '{1}'. Geçerli üreticiler: {2}.", clip.Id, item.Effect, string.Join(", ", codes)),
                    Suggest.Hint(item.Effect, codes, Msg.T("engine.label.validGenerators", "geçerli üreticiler")), path + ".effect"));
                return null;
            }

            var preset = new JObject
            {
                ["schemaVersion"] = PresetValues.SupportedSchemaVersion,
                ["params"] = item.Params != null ? item.Params.DeepClone() : new JObject()
            };
            PresetParseResult parsed = PresetValues.TryParse(preset.ToString(Formatting.None), descriptor);
            if (!parsed.Success)
            {
                errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.render.invalidParameters", "{0}: parametreler geçersiz: {1}", item.Id, string.Join("; ", parsed.Errors)),
                    Msg.T("engine.render.checkTheParameterRangesOfThe2", "üreticinin parametre aralıklarına bakın (vfxcli catalog --generators)"), path + ".params"));
                return null;
            }

            CachedEffect cached = cache.Get("generator:" + item.Effect, descriptor);
            if (cached.Effect == null)
            {
                errors.Add(new EngineError(ErrorCodes.CompileError, Msg.T("engine.render.generatorCouldNotBeCompiled", "{0}: '{1}' üreticisi derlenemedi: {2}", item.Id, item.Effect, cached.ErrorText),
                    Msg.T("engine.render.fixTheLineInTheGenerator", "üretici dosyasındaki ilgili satırı düzeltin (docs\\EFEKT_YAZMA.md §17)"), path + ".effect"));
                return null;
            }

            // Zarf yok: klip boyunca tam güç (uEnv = 1). Süre her karede klibe göre yazılır (Compositor.RunGenerator).
            parsed.Values.Envelope = new EnvelopeSpec { AttackMs = 0, HoldMs = (int)Math.Min(int.MaxValue, Math.Max(1L, clip.DurationMs ?? 1)), DecayMs = 0, Curve = "linear" };
            return new EffectInstance
            {
                Effect = cached.Effect,
                Descriptor = descriptor,
                Values = parsed.Values,
                StartSeconds = 0,   // zaman klibin yerel zamanıdır
                Intensity = (float)item.Intensity,
                Mix = (float)item.Mix,
                BlendOverride = BlendModes.Normal,
                Seed = item.Seed
            };
        }

        /// <summary>
        /// G60 sinyal sağlayıcı (SignalProvider) belgede modülatör ararken üretici öğesine bakmaz (kliplerin efektlerini ve effects izlerini gezer).
        /// Modülatörlü üretici varsa, o öğeleri izin efekt listesine EKLENMİŞ gösteren sığ bir belge görünümü verilir (nesneler aynıdır, belge değişmez);
        /// yoksa belge olduğu gibi döner.
        /// </summary>
        public static ProjectDocument SignalView(ProjectDocument doc)
        {
            if (!doc.Tracks.Any(t => t.Clips.Any(c => c.Generator != null && c.Generator.Modulators.Count > 0))) return doc;
            var view = new ProjectDocument { SchemaVersion = doc.SchemaVersion, Fps = doc.Fps, Canvas = doc.Canvas, MediaPool = doc.MediaPool, Camera = doc.Camera, Markers = doc.Markers };
            foreach (Track t in doc.Tracks)
            {
                var items = new List<EffectItem>(t.Items);
                items.AddRange(t.Clips.Where(c => c.Generator != null && c.Generator.Modulators.Count > 0).Select(c => c.Generator));
                view.Tracks.Add(new Track
                {
                    Id = t.Id, Kind = t.Kind, Items = items, Clips = t.Clips, Texts = t.Texts, Transitions = t.Transitions,
                    Volume = t.Volume, Muted = t.Muted, Solo = t.Solo, Locked = t.Locked, Hidden = t.Hidden
                });
            }
            return view;
        }
    }
}
