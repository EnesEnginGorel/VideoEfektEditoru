using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G60 modülatör komutları: setModulator, removeModulator, clearModulators. Modülatör = bir sayının üstüne vuruş / ses düzeyi / LFO / gürültü sinyali
    /// ekleyen kural (docs\PROJE_BICIMI.md, "modulators"). Komutlar yalnız belgeyi değiştirir; sinyali render sırasında SignalProvider üretir.
    /// </summary>
    internal static class ModulatorCommands
    {
        internal static JObject SetProps()
        {
            return new JObject
            {
                ["id"] = S.Str("Öğe kimliği: efekt (fx_N), klip (cl_N), yazı (tx_N) ya da \"camera\"."),
                ["target"] = S.Str("Modüle edilecek sayı: efektte \"intensity\", \"mix\", \"params.<ad>\" (ör. params.amplitude); klip/yazıda \"transform.scale\", \"transform.x\", \"transform.y\", \"transform.rotationDeg\", \"transform.opacity\" " +
                    "(kısa adlar da olur: scale, rotation, opacity, x, y); kamerada \"zoom\", \"x\", \"y\", \"rotationDeg\", \"shake.amp\". Ses (volume) ve hız (speed) modüle edilemez."),
                ["source"] = S.Enum("Sinyal kaynağı: beat = müzikteki her vuruşta tepe yapıp sönen zarf (0–1) · level = ses düzeyi zarfı (0–1) · lfo = düzenli salınım (−1..1) · noise = tohumlu yumuşak gürültü (−1..1).", "beat", "level", "lfo", "noise"),
                ["amount"] = S.Num("Sinyalin hedefe en çok ekleyeceği miktar, hedefin kendi biriminde (negatif olabilir). Değer = taban + amount · sinyal; sonuç hedefin aralığına kıstırılır."),
                ["beat"] = S.Obj(new JObject
                {
                    ["decayMs"] = S.Int("Vuruştan sonra sinyalin 0'a inme süresi, ms (varsayılan 180).", ModulatorSpec.MinDecayMs, ModulatorSpec.MaxDecayMs),
                    ["curve"] = S.Str("Sönüm eğrisi (varsayılan outQuad: hızlı düşer, yavaş biter). " + EffectCommands.CurveHelp),
                    ["every"] = S.Int("1 = her vuruş, 2 = her ikinci, 4 = her dördüncü (ilk downbeat'ten sayılır).", 1, 4),
                    ["accentsOnly"] = new JObject { ["type"] = "boolean", ["description"] = "true: yalnız vurgulu (güçlü) vuruşlar." },
                    ["useStrength"] = new JObject { ["type"] = "boolean", ["description"] = "true: tepe vuruşun şiddetiyle (0–1) çarpılır." },
                    ["media"] = S.Str("Hangi medyanın vuruşları (md_N). Verilmezse projedeki ilk ses taşıyan medya (müzik önce).")
                }, null, "source = beat için ayarlar."),
                ["level"] = S.Obj(new JObject
                {
                    ["band"] = S.Enum("Frekans bandı: full (hepsi) | bass (≤ 150 Hz) | mid (150 Hz–2 kHz) | high (2 kHz üstü).", ModulatorSpec.Bands),
                    ["smoothMs"] = S.Int("Yumuşatma süresi, ms (0 = yok; varsayılan 60). Büyük değer = yavaş izler.", 0, ModulatorSpec.MaxSmoothMs),
                    ["media"] = S.Str("Hangi medyanın sesi (md_N). Verilmezse ilk ses taşıyan medya.")
                }, null, "source = level için ayarlar."),
                ["lfo"] = S.Obj(new JObject
                {
                    ["hz"] = S.Num("Saniyedeki salınım sayısı (varsayılan 1).", ModulatorSpec.MinLfoHz, ModulatorSpec.MaxLfoHz),
                    ["shape"] = S.Enum("Dalga: sine (yumuşak) | triangle (zikzak) | square (ani) | saw (testere).", ModulatorSpec.Shapes),
                    ["phase"] = S.Num("Başlangıç evresi 0–1 (1 = tam tur).", 0, 1)
                }, null, "source = lfo için ayarlar."),
                ["noise"] = S.Obj(new JObject
                {
                    ["hz"] = S.Num("Saniyedeki yeni değer sayısı (varsayılan 4).", ModulatorSpec.MinNoiseHz, ModulatorSpec.MaxNoiseHz),
                    ["seed"] = S.Int("Tohum: aynı tohum aynı gürültüyü verir (varsayılan 1).")
                }, null, "source = noise için ayarlar.")
            };
        }

        internal static JObject RemoveProps()
        {
            return new JObject
            {
                ["id"] = S.Str("Öğe kimliği (fx_N, cl_N, tx_N ya da \"camera\")."),
                ["target"] = S.Str("Bağlantısı kaldırılacak sayı (setModulator'daki hedef).")
            };
        }

        internal static JObject ClearProps()
        {
            return new JObject { ["id"] = S.Str("Öğe kimliği (fx_N, cl_N, tx_N ya da \"camera\").") };
        }

        // ---------------------------------------------------------------- Ortak

        private static IAnimatable Find(CommandContext c, string id, string p)
        {
            IAnimatable owner = c.Doc.FindAnimatable(id);
            if (owner != null) return owner;
            var ids = c.Doc.AllEffectItems().Select(i => i.Id).Concat(c.Doc.Tracks.SelectMany(t => t.Clips).Where(x => x.Transform != null).Select(x => x.Id))
                .Concat(c.Doc.Tracks.SelectMany(t => t.Texts).Select(x => x.Id)).Concat(new[] { CameraData.Id });
            c.Err(ErrorCodes.NotFound, Msg.T("engine.beat.noItemWithId", "'{0}' kimlikli öğe bulunamadı.", id), Suggest.Hint(id, ids, Msg.T("engine.label.modulatableItems", "modülatör alabilen öğeler")), p + ".id");
            return null;
        }

        // ---------------------------------------------------------------- setModulator

        public static void SetModulator(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            IAnimatable owner = Find(c, id, p);
            if (owner == null) return;

            string source = (string)a["source"];
            // Kaynağa ait olmayan alt nesne verildiyse sessizce yok sayma: kullanıcı yanlış kaynağı seçmiş olabilir
            foreach (string other in ModulatorSpec.Sources)
                if (other != source && a[other] != null)
                {
                    c.Err(ErrorCodes.InvalidValue, Msg.T("engine.modulator.settingsWereGivenButSourceIs", "'{0}' ayarları verildi ama source '{1}'.", other, source),
                        Msg.T("engine.modulator.setSourceToOrRemoveThe", "source'u '{0}' yapın ya da '{1}' nesnesini kaldırıp '{2}' ayarlarını verin", other, other, source), p + "." + other);
                    return;
                }

            var json = new JObject { ["target"] = a["target"], ["source"] = a["source"], ["amount"] = a["amount"] };
            if (a[source] != null) json[source] = a[source];
            ModulatorSpec spec = ModulatorSpec.FromJson(json, owner, p, c.Errors);
            if (spec == null) return;

            if (spec.Media != null && c.Doc.FindMedia(spec.Media) == null)
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.clipTime.mediaIsNotInThePool", "'{0}' kimlikli medya havuzda yok.", spec.Media), Suggest.Hint(spec.Media, c.Doc.MediaPool.Select(x => x.Id), Msg.T("engine.label.poolMedia", "havuzdaki medyalar")), p + "." + source + ".media");
                return;
            }

            int i = owner.Modulators.FindIndex(m => m.Target == spec.Target);
            if (i >= 0) owner.Modulators[i] = spec;   // aynı hedefe varsa DEĞİŞTİRİR (yer ve sıra korunur)
            else owner.Modulators.Add(spec);
        }

        // ---------------------------------------------------------------- removeModulator / clearModulators

        public static void RemoveModulator(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            IAnimatable owner = Find(c, id, p);
            if (owner == null) return;
            string target = ModulatorSpec.ExpandAlias(owner, (string)a["target"]);
            int i = owner.Modulators.FindIndex(m => m.Target == target);
            if (i < 0)
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.modulator.noModulatorOnThatTarget", "'{0}' öğesinde '{1}' hedefine bağlı modülatör yok.", id, (string)a["target"]),
                    owner.Modulators.Count == 0 ? Msg.T("engine.modulator.itemHasNoModulatorYet", "öğede hiç modülatör yok (önce setModulator)") : Suggest.Hint(target ?? "", owner.Modulators.Select(m => m.Target), Msg.T("engine.label.modulatedTargets", "modülatörlü hedefler")), p + ".target");
                return;
            }
            owner.Modulators.RemoveAt(i);
        }

        public static void ClearModulators(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            IAnimatable owner = Find(c, id, p);
            if (owner == null) return;
            if (owner.Modulators.Count == 0)
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.modulator.itemHasNoModulators", "'{0}' öğesinde modülatör yok.", id), Msg.T("engine.modulator.useSetmodulatorToAddAModulator", "modülatör eklemek için setModulator"), p + ".id");
                return;
            }
            owner.Modulators.Clear();
        }
    }
}
