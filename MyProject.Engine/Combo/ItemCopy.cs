using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Zaman çizgisi öğesinin TAM kopyasını kuran komutlar: parametreler, zarf, keyframe, maske, karışım, modülatör, tohum, kelimeler…
    /// Tek kopyalama kodu budur (G89): pano (Ctrl+C/V), çoğaltma (Ctrl+D) ve kombo bırakma (placeCombo) aynı kurucuları kullanır.
    /// counters = belgenin kimlik sayaçları (cl/tx/fx/trk): yeni kimlikler sayaçtan önceden bilinir, bu yüzden sonraki komutlar onlara başvurabilir.
    /// </summary>
    public static class ItemCopy
    {
        public static JObject Cmd(string name, JObject args)
        {
            return new JObject { ["command"] = name, ["args"] = args };
        }

        /// <summary>Belgenin şu anki kimlik sayaçları (kopyası).</summary>
        public static Dictionary<string, int> CountersOf(ProjectDocument doc)
        {
            var counters = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string p in new[] { "cl", "tx", "fx", "trk" }) { int n; doc.IdCounters.TryGetValue(p, out n); counters[p] = n; }
            return counters;
        }

        /// <summary>
        /// Zarf JSON'u: orijinal zarfın BÜTÜN alanları (yükseliş eğrisi + nabız dahil), yalnız tutma süresi verilen değer.
        /// (Eskiden yalnız 4 alan taşınırdı; çoğaltmada attackCurve/holdPulse kaybolurdu.)
        /// </summary>
        public static JObject EnvelopeJson(EnvelopeData original, int holdMs)
        {
            EnvelopeData e = original.Clone();
            e.HoldMs = holdMs;
            return e.ToJson();
        }

        public static void AppendKeyframes(JArray cmds, string id, IAnimatable owner, string skipPath = null)
        {
            foreach (KeyValuePair<string, List<Keyframe>> kv in owner.Animations.Where(k => k.Key != skipPath).OrderBy(k => k.Key, StringComparer.Ordinal))
                foreach (Keyframe k in kv.Value)
                    cmds.Add(Cmd("setKeyframe", new JObject { ["id"] = id, ["path"] = kv.Key, ["tMs"] = k.TMs, ["v"] = k.V, ["ease"] = k.Ease }));
        }

        public static void AppendClipPaste(JArray cmds, ClipItem c, string trackArg, long start, Dictionary<string, int> counters, List<string> newIds)
        {
            if (c.Generator != null)   // G59-b: üretici klip addGenerator ile kurulur
            {
                counters["cl"]++;
                string generatorClip = "cl_" + counters["cl"].ToString(CultureInfo.InvariantCulture);
                newIds.Add(generatorClip);
                AppendGeneratorCopy(cmds, c, trackArg, start, generatorClip, counters);
                return;
            }
            var add = new JObject { ["track"] = trackArg, ["media"] = c.Media, ["startMs"] = start };
            counters["cl"]++;
            string id = "cl_" + counters["cl"].ToString(CultureInfo.InvariantCulture);   // kimlik sayaçtan önceden bilinir (belirlenimli)
            newIds.Add(id);
            AppendClipSource(cmds, c, add, id);   // G68: donmuş / ters / hız rampalı klip
            var set = new JObject { ["id"] = id };
            if (!c.IsImage && c.Speed != 1.0 && !c.Animations.ContainsKey("speed")) set["speed"] = c.Speed;
            if (c.Volume != 1.0 && !c.Animations.ContainsKey("volume")) set["volume"] = c.Volume;
            if (c.FadeInMs > 0) set["fadeInMs"] = c.FadeInMs;
            if (c.FadeOutMs > 0) set["fadeOutMs"] = c.FadeOutMs;
            if (c.Blend != null && c.Blend != BlendModes.Normal) set["blend"] = c.Blend;
            if (set.Count > 1) cmds.Add(Cmd("setClip", set));
            TransformData t = c.Transform;
            if (t != null)
            {
                var tr = new JObject { ["id"] = id };
                if (t.X != 0.5) tr["x"] = t.X;
                if (t.Y != 0.5) tr["y"] = t.Y;
                if (t.Scale != 1.0) tr["scale"] = t.Scale;
                if (t.RotationDeg != 0) tr["rotationDeg"] = t.RotationDeg;
                if (t.Opacity != 1.0) tr["opacity"] = t.Opacity;
                if (t.AnchorX != 0.5) tr["anchorX"] = t.AnchorX;
                if (t.AnchorY != 0.5) tr["anchorY"] = t.AnchorY;
                if (t.FlipH) tr["flipH"] = true;
                if (t.FlipV) tr["flipV"] = true;
                if (t.Crop != null && (t.Crop.L != 0 || t.Crop.T != 0 || t.Crop.R != 0 || t.Crop.B != 0))
                    tr["crop"] = new JObject { ["l"] = t.Crop.L, ["t"] = t.Crop.T, ["r"] = t.Crop.R, ["b"] = t.Crop.B };
                if (tr.Count > 1) cmds.Add(Cmd("setTransform", tr));
            }
            AppendMotionBlur(cmds, id, c.MotionBlur);
            AppendMask(cmds, id, c.Mask);   // maske anahtarlardan ÖNCE: setMask eski mask.* anahtarlarını siler
            AppendKeyframes(cmds, id, c, c.IsImage ? null : "speed");   // taban değerler yukarıda yazıldı; anahtarlar üstüne (hız anahtarları AppendClipSource'ta)
            AppendModulators(cmds, id, c);
            AppendClipEffects(cmds, id, c, counters);
        }

        private static void AppendMotionBlur(JArray cmds, string id, double? value)
        {
            if (value.HasValue) cmds.Add(Cmd("setMotionBlur", new JObject { ["id"] = id, ["amount"] = value.Value }));
        }

        public static void AppendMask(JArray cmds, string id, MaskData m)
        {
            if (m == null) return;
            cmds.Add(Cmd("setMask", new JObject { ["id"] = id, ["mask"] = new JObject
            {
                ["shape"] = m.Shape, ["x"] = m.X, ["y"] = m.Y, ["w"] = m.W, ["h"] = m.H, ["feather"] = m.Feather, ["invert"] = m.Invert
            } }));
        }

        /// <summary>Klibin kendi efektleri (startMs klibe göreli), her biri bütün ekleriyle. counters["fx"] ilerletilir.</summary>
        public static void AppendClipEffects(JArray cmds, string clipId, ClipItem c, Dictionary<string, int> counters)
        {
            if (c.Effects == null) return;
            foreach (EffectItem fx in c.Effects)
            {
                JObject args = EffectArgs(fx, fx.StartMs);
                args["clip"] = clipId;
                cmds.Add(Cmd("addEffect", args));
                counters["fx"]++;
                AppendEffectExtras(cmds, "fx_" + counters["fx"].ToString(CultureInfo.InvariantCulture), fx);
            }
        }

        /// <summary>addEffect alanlarıyla taşınmayanlar: maske, karışım, keyframe'ler, modülatörler (kesmede özgün silindiği için copyFrom kullanılamaz).</summary>
        public static void AppendEffectExtras(JArray cmds, string id, EffectItem fx)
        {
            AppendMask(cmds, id, fx.Mask);
            if (fx.Blend != null) cmds.Add(Cmd("setItem", new JObject { ["id"] = id, ["blend"] = fx.Blend }));
            AppendKeyframes(cmds, id, fx);
            AppendModulators(cmds, id, fx);
        }

        public static void AppendTextPaste(JArray cmds, TextItem x, string trackArg, long start, Dictionary<string, int> counters, List<string> newIds)
        {
            var add = new JObject { ["track"] = trackArg, ["text"] = x.Text, ["startMs"] = start, ["durationMs"] = x.DurationMs };
            TransformData t = x.Transform;
            if (t != null) add["transform"] = new JObject { ["x"] = t.X, ["y"] = t.Y, ["scale"] = t.Scale, ["rotationDeg"] = t.RotationDeg, ["opacity"] = t.Opacity };
            if (x.Style != null && x.Style.Count > 0) add["style"] = x.Style.DeepClone();
            AddWordsArg(add, x);   // kelime zamanları dahil TAM kopya
            cmds.Add(Cmd("addText", add));
            counters["tx"]++;
            string id = "tx_" + counters["tx"].ToString(CultureInfo.InvariantCulture);
            newIds.Add(id);
            if (x.Blend != null && x.Blend != BlendModes.Normal) cmds.Add(Cmd("setText", new JObject { ["id"] = id, ["blend"] = x.Blend }));
            AppendMotionBlur(cmds, id, x.MotionBlur);
            AppendKeyframes(cmds, id, x);
            AppendModulators(cmds, id, x);
        }

        public static JObject EffectArgs(EffectItem fx, long start)
        {
            var args = new JObject
            {
                ["effect"] = fx.Effect, ["startMs"] = start, ["params"] = (JObject)fx.Params.DeepClone(),
                ["intensity"] = fx.Intensity, ["mix"] = fx.Mix, ["seed"] = fx.Seed
            };
            if (fx.Envelope != null) args["envelope"] = EnvelopeJson(fx.Envelope, fx.Envelope.HoldMs);
            if (!string.IsNullOrEmpty(fx.Label)) args["label"] = fx.Label;
            CarryUntilEnd(args, fx);
            return args;
        }

        /// <summary>
        /// G63-b: "sona kadar" efektin kopyasında tutma süresi (60 sn'den uzun olabilir) gönderilmez, bayrak gönderilir: motor süreyi yeni yerine göre hesaplar.
        /// Bayraksız efektte argümanlar hiç değişmez.
        /// </summary>
        public static void CarryUntilEnd(JObject args, EffectItem fx)
        {
            if (!fx.UntilEnd) return;
            JObject envelope = args["envelope"] as JObject;
            if (envelope != null) envelope.Remove("holdMs");
            args["untilEnd"] = true;
        }

        public static void AppendEffectPaste(JArray cmds, EffectItem fx, string trackId, long start, Dictionary<string, int> counters, List<string> newIds)
        {
            JObject args = EffectArgs(fx, start);
            args["track"] = trackId;
            cmds.Add(Cmd("addEffect", args));
            counters["fx"]++;
            string id = "fx_" + counters["fx"].ToString(CultureInfo.InvariantCulture);
            newIds.Add(id);
            AppendEffectExtras(cmds, id, fx);
        }

        /// <summary>
        /// G68: klip kopyasının kaynağını kuran komutlar (çoğaltma ve yapıştırma ortak). Donmuş parçada freezeAtMs, ters klipte reverse gider.
        /// Hız anahtarlı klipte önce 1 ms'lik kaynak aralığıyla eklenir, hız anahtarları yazılır, SONRA gerçek aralık verilir: böylece arada
        /// 1× hızla (rampadan uzun ya da kısa) görünüp komşuya binmez.
        /// </summary>
        public static void AppendClipSource(JArray cmds, ClipItem c, JObject add, string newId)
        {
            if (c.IsImage)
            {
                add["durationMs"] = c.DurationMs.Value;
                if (c.FreezeAtMs.HasValue) add["freezeAtMs"] = c.FreezeAtMs.Value;
                cmds.Add(Cmd("addClip", add));
                return;
            }
            List<Keyframe> speed;
            bool keyed = c.Animations.TryGetValue("speed", out speed) && speed.Count > 0;
            add["inMs"] = c.InMs;
            add["outMs"] = keyed ? c.InMs + 1 : c.OutMs;
            if (c.Reverse) add["reverse"] = true;
            cmds.Add(Cmd("addClip", add));
            if (!keyed) return;
            foreach (Keyframe k in speed)
                cmds.Add(Cmd("setKeyframe", new JObject { ["id"] = newId, ["path"] = "speed", ["tMs"] = k.TMs, ["v"] = k.V, ["ease"] = k.Ease }));
            cmds.Add(Cmd("trimClip", new JObject { ["id"] = newId, ["outMs"] = c.OutMs }));
        }

        /// <summary>Kelime kelime altyazı (G44 Words) varsa kopyaya da yazılır: Ctrl+D ve Ctrl+C/V yazıyı TAM kopyalar.</summary>
        public static void AddWordsArg(JObject addTextArgs, TextItem x)
        {
            if (x.Words == null || x.Words.Count == 0) return;
            var arr = new JArray();
            foreach (TextWord w in x.Words) arr.Add(new JObject { ["text"] = w.Text, ["startMs"] = w.StartMs, ["durationMs"] = w.DurationMs });
            addTextArgs["words"] = arr;
        }

        /// <summary>
        /// Üretici klibin komutlarla yeniden kurulumu: addGenerator (tür, ayarlar, tohum, karışım) + öğenin güç/karışım/etiketi + klip ses alanları,
        /// dönüşüm, maske, keyframe'ler, modülatörler ve klip efektleri. counters["fx"] ilerletilir.
        /// </summary>
        public static void AppendGeneratorCopy(JArray cmds, ClipItem c, string trackArg, long start, string clipId, Dictionary<string, int> counters)
        {
            EffectItem g = c.Generator;
            var add = new JObject
            {
                ["generator"] = g.Effect, ["track"] = trackArg, ["startMs"] = start, ["durationMs"] = c.DurationMs.Value,
                ["params"] = (JObject)g.Params.DeepClone(), ["blend"] = c.Blend ?? BlendModes.Normal
            };
            if (g.Seed > 0) add["seed"] = g.Seed;
            cmds.Add(Cmd("addGenerator", add));
            counters["fx"]++;
            string generatorId = "fx_" + counters["fx"].ToString(CultureInfo.InvariantCulture);

            var item = new JObject { ["id"] = generatorId };
            if (g.Intensity != 1.0) item["intensity"] = g.Intensity;
            if (g.Mix != 1.0) item["mix"] = g.Mix;
            if (!string.IsNullOrEmpty(g.Label)) item["label"] = g.Label;
            if (item.Count > 1) cmds.Add(Cmd("setItem", item));

            var set = new JObject { ["id"] = clipId };
            if (c.Volume != 1.0 && !c.Animations.ContainsKey("volume")) set["volume"] = c.Volume;
            if (c.FadeInMs > 0) set["fadeInMs"] = c.FadeInMs;
            if (c.FadeOutMs > 0) set["fadeOutMs"] = c.FadeOutMs;
            if (set.Count > 1) cmds.Add(Cmd("setClip", set));

            TransformData t = c.Transform;
            if (t != null)
            {
                var tr = new JObject { ["id"] = clipId };
                if (t.X != 0.5) tr["x"] = t.X;
                if (t.Y != 0.5) tr["y"] = t.Y;
                if (t.Scale != 1.0) tr["scale"] = t.Scale;
                if (t.RotationDeg != 0) tr["rotationDeg"] = t.RotationDeg;
                if (t.Opacity != 1.0) tr["opacity"] = t.Opacity;
                if (t.AnchorX != 0.5) tr["anchorX"] = t.AnchorX;
                if (t.AnchorY != 0.5) tr["anchorY"] = t.AnchorY;
                if (t.FlipH) tr["flipH"] = true;
                if (t.FlipV) tr["flipV"] = true;
                if (t.Crop != null && (t.Crop.L != 0 || t.Crop.T != 0 || t.Crop.R != 0 || t.Crop.B != 0))
                    tr["crop"] = new JObject { ["l"] = t.Crop.L, ["t"] = t.Crop.T, ["r"] = t.Crop.R, ["b"] = t.Crop.B };
                if (tr.Count > 1) cmds.Add(Cmd("setTransform", tr));
            }
            AppendMotionBlur(cmds, clipId, c.MotionBlur);
            AppendMask(cmds, clipId, c.Mask);
            AppendKeyframes(cmds, clipId, c);
            AppendModulators(cmds, clipId, c);
            AppendMask(cmds, generatorId, g.Mask);
            AppendKeyframes(cmds, generatorId, g);
            AppendModulators(cmds, generatorId, g);
            AppendClipEffects(cmds, clipId, c, counters);
        }

        public static void AppendModulators(JArray cmds, string id, IAnimatable owner)
        {
            foreach (ModulatorSpec m in owner.Modulators)
            {
                JObject args = m.ToJson();
                args.AddFirst(new JProperty("id", id));
                cmds.Add(Cmd("setModulator", args));
            }
        }
    }
}
