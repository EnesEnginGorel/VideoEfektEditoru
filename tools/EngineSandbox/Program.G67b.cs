using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G67-b: (b) "shorts" hazır ayarı, (c) bölmede Blend + UntilEnd kopyası. Her grupta en az bir "bilerek-boz:" kontrolü.
    internal static partial class Program
    {
        private static void T_G67b()
        {
            G67b_ShortsPreset();
            G67b_SplitBlendUntilEnd();
        }

        // ---------------------------------------------------------------- (b) shorts

        private static void G67b_ShortsPreset()
        {
            Section("G67-b (b) 'shorts' hazır ayarı");
            var o = new MyProject.Engine.Render.ExportOptions();
            var errs = new List<EngineError>();
            var notes = new List<string>();
            bool ok = MyProject.Engine.Render.ExportPresets.Apply(o, "shorts", null, null, null, errs, notes);
            Check("shorts: yükseklik ≤ 1920, crf 20, sınırlayıcı açık, ses AAC yeniden kodlama", ok && o.MaxHeight == 1920 && o.Crf == 20 && o.Limiter && o.ForceAudioReencode);
            Check("shorts adı Names listesinde, reels/tiktok ile aynı değerler ama AYRI satır",
                MyProject.Engine.Render.ExportPresets.Names.Contains("shorts")
                && MyProject.Engine.Render.ExportPresets.Find("shorts") != null
                && !ReferenceEquals(MyProject.Engine.Render.ExportPresets.Find("shorts"), MyProject.Engine.Render.ExportPresets.Find("tiktok")));
            // bilerek-boz: yazım hatası ('short') reddedilir ve "bunu mu demek istediniz" 'shorts' der
            var o2 = new MyProject.Engine.Render.ExportOptions();
            var errs2 = new List<EngineError>();
            bool bad = MyProject.Engine.Render.ExportPresets.Apply(o2, "short", null, null, null, errs2, new List<string>());
            Check("bilerek-boz: 'short' (yanlış ad) reddedilir, öneri 'shorts'", !bad && errs2.Count == 1 && errs2[0].Hint.Contains("'shorts'") && errs2[0].Hint.Contains("shorts,"), errs2.Count > 0 ? errs2[0].Hint : "");
        }

        // ---------------------------------------------------------------- (c) bölme: Blend + UntilEnd

        private static EffectItem G67bClipEffect(EditorSession s, string clipId)
        {
            return s.Document.Tracks.SelectMany(t => t.Clips).First(c => c.Id == clipId).Effects.First();
        }

        private static void G67b_SplitBlendUntilEnd()
        {
            Section("G67-b (c) splitAt: klip ve efekt Blend + efekt UntilEnd kopyası");
            EditorSession s = G45Videoless(8000);
            string clip = G45ImageClip(s, 0, 4000);
            CommandResult fxr = s.Execute("addEffect", new JObject { ["effect"] = "shake", ["clip"] = clip, ["startMs"] = 500, ["durationMs"] = 3000 });
            string fx = fxr.CreatedIds[0];
            CommandResult b1 = s.Execute("setItem", new JObject { ["id"] = fx, ["blend"] = "screen" });
            CommandResult b2 = s.Execute("setClip", new JObject { ["id"] = clip, ["blend"] = "multiply" });
            Check("kurulum: efekt blend = screen, klip blend = multiply", fxr.Ok && b1.Ok && b2.Ok, string.Join("; ", fxr.Errors.Concat(b1.Errors).Concat(b2.Errors).Select(e => e.ToString())));

            // UntilEnd'li klip efekti (JSON'dan okunabilen durum): holdMs proje sonuna göre; böl → sol sabitlenir, sağ taşır
            EffectItem live = G67bClipEffect(s, clip);
            live.UntilEnd = true;
            int attack = live.Envelope.AttackMs, decay = live.Envelope.DecayMs;
            string before = s.Document.ToJson();

            CommandResult sp = s.Execute("splitAt", new JObject { ["id"] = clip, ["atMs"] = 2000 });
            Check("splitAt başarılı", sp.Ok, sp.Ok ? "" : sp.Errors[0].ToString());
            List<ClipItem> clips = s.Document.Tracks.SelectMany(t => t.Clips).OrderBy(c => c.StartMs).ToList();
            Check("klip Blend iki parçada da 'multiply'", clips.Count == 2 && clips[0].Blend == "multiply" && clips[1].Blend == "multiply", string.Join(" / ", clips.Select(c => c.Blend)));
            List<EffectItem> effs = clips.SelectMany(c => c.Effects).ToList();
            Check("efekt Blend iki parçada da 'screen'", effs.Count == 2 && effs.All(e => e.Blend == "screen"), string.Join(" / ", effs.Select(e => e.Blend ?? "null")));
            EffectItem leftFx = clips[0].Effects.First(), rightFx = clips[1].Effects.First();
            Check("UntilEnd: SOL parça artık 'sona kadar' değil, SAĞ parça taşır", !leftFx.UntilEnd && rightFx.UntilEnd, leftFx.UntilEnd + " / " + rightFx.UntilEnd);
            long leftEnd = leftFx.StartMs + leftFx.Envelope.TotalMs;
            Check("sol parça bölme noktasında biter (başlangıç 500 + zarf toplamı 1500 = 2000)", leftFx.StartMs == 500 && leftEnd == 2000,
                "toplam " + leftFx.Envelope.TotalMs + " (yükseliş " + attack + ", sönüm " + decay + ")");

            // bilerek-boz: aynı belgeyi Blend'i bilerek unutan bir kopyayla karşılaştırınca kontrol KALMALI
            string saved = rightFx.Blend;
            rightFx.Blend = null;
            Check("bilerek-boz: sağ efektin Blend'i silinirse 'iki parça aynı' kontrolü düşer", !(effs.All(e => e.Blend == "screen")));
            rightFx.Blend = saved;
            rightFx.UntilEnd = false;
            Check("bilerek-boz: sağ parçanın UntilEnd'i silinirse 'sağ taşır' kontrolü düşer", !(!leftFx.UntilEnd && rightFx.UntilEnd));
            rightFx.UntilEnd = true;

            s.Undo();   // splitAt
            string after = s.Document.ToJson();
            Check("geri al: tek klip, tek efekt, belge BAYT BAYT aynı (Blend + UntilEnd dahil)", after == before,
                "belge farklı");
            EffectItem restored = G67bClipEffect(s, clip);
            Check("geri alınca UntilEnd = true, Blend = screen", restored.UntilEnd && restored.Blend == "screen" && s.Document.Tracks.SelectMany(t => t.Clips).Count() == 1);

            // UntilEnd yokken: bölme eskisi gibi (sağ UntilEnd false, sol false)
            EditorSession s2 = G45Videoless(8000);
            string c2 = G45ImageClip(s2, 0, 4000);
            CommandResult f2 = s2.Execute("addEffect", new JObject { ["effect"] = "shake", ["clip"] = c2, ["startMs"] = 500, ["durationMs"] = 3000 });
            CommandResult sp2 = s2.Execute("splitAt", new JObject { ["id"] = c2, ["atMs"] = 2000 });
            List<EffectItem> e2 = s2.Document.Tracks.SelectMany(t => t.Clips).SelectMany(c => c.Effects).ToList();
            Check("UntilEnd'siz efekt bölününce iki parçada da UntilEnd false, Blend null (eski davranış)", f2.Ok && sp2.Ok && e2.Count == 2 && e2.All(e => !e.UntilEnd && e.Blend == null));
        }
    }
}
