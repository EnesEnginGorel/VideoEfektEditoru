using System;
using System.Linq;
using MyProject.Effects;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G50-b: tutma eğrisi (holdEndLevel + holdCurve) proje belgesinde, komutlarda ve render yolunda; hata mesajı biçimi; listCurves.
    internal static partial class Program
    {
        private static void T31_G50bHold()
        {
            Section("T31 G50-b: tutma eğrisi proje belgesi + komutlar, eski belge bayt aynı");

            EditorSession e = NewSession();
            CommandResult add = Run(e, "addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"envelope\":{\"attackMs\":60,\"holdMs\":300,\"decayMs\":400,\"curve\":\"exp\"}}");
            Check("addEffect: zarf (holdEndLevel verilmedi) kabul", add.Ok, string.Join("; ", add.Errors.Select(x => x.Message)));
            string plain = e.Document.ToJson();
            Check("varsayılan zarflı belgede holdEndLevel / holdCurve YOK (eski biçim)", !plain.Contains("holdEndLevel") && !plain.Contains("holdCurve"));
            Check("eski biçim: aç → kaydet bayt bayt aynı", ProjectDocument.Parse(plain).Document.ToJson() == plain);

            CommandResult set = Run(e, "setItem", "{\"id\":\"fx_1\",\"envelope\":{\"holdEndLevel\":0.4,\"holdCurve\":\"outQuad\"}}");
            Check("setItem holdEndLevel + holdCurve kabul", set.Ok, string.Join("; ", set.Errors.Select(x => x.Message)));
            EnvelopeData env = e.Document.FindItem("fx_1").Envelope;
            Check("belgeye işlendi (0,4 / outQuad)", env.HoldEndLevel == 0.4 && env.HoldCurve == "outQuad");
            string saved = e.Document.ToJson();
            Check("JSON'da holdEndLevel + holdCurve yazıldı", saved.Contains("\"holdEndLevel\": 0.4") && saved.Contains("\"holdCurve\": \"outQuad\""));
            Check("yeni alanlı belge aç → kaydet bayt bayt aynı", ProjectDocument.Parse(saved).Document.ToJson() == saved);

            // render yolu: EffectInstanceFactory zarfı EnvelopeData.ToJson ile kurar → PresetValues; sonuç ToSpec ile aynı
            JObject ej = env.ToJson();
            PresetParseResult pr = PresetValues.TryParse(new JObject { ["envelope"] = ej }.ToString(), BuiltInEffects.LoadAll().First().Descriptor);
            double viaJson = pr.Success ? pr.Values.Envelope.Evaluate(200) : -1;
            Check("render yolu: zarf JSON'u holdEndLevel + holdCurve'ü taşır, Evaluate belgedeki zarfla AYNI (t = 200 ms: " + viaJson.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) + ")",
                pr.Success && viaJson == env.ToSpec().Evaluate(200) && viaJson < 1.0, string.Join("; ", pr.Errors));

            CommandResult lvl = Run(e, "setItem", "{\"id\":\"fx_1\",\"envelope\":{\"holdEndLevel\":1,\"holdCurve\":\"linear\"}}");
            string back = e.Document.ToJson();
            Check("holdEndLevel 1 + holdCurve linear'e dönünce JSON'dan KALKAR (yalnız varsayılandan farklıysa yazılır)", lvl.Ok && !back.Contains("holdEndLevel") && !back.Contains("holdCurve"));

            // hatalar
            CommandResult big = Run(e, "setItem", "{\"id\":\"fx_1\",\"envelope\":{\"holdEndLevel\":2}}");
            Check("holdEndLevel 2 → OUT_OF_RANGE + aralık '1.25'", !big.Ok && big.Errors[0].Code == "OUT_OF_RANGE" && big.Errors[0].Message.Contains("1.25"), string.Join("; ", big.Errors.Select(x => x.Code + ": " + x.Message)));
            CommandResult typo = Run(e, "setItem", "{\"id\":\"fx_1\",\"envelope\":{\"holdCurve\":\"outQuadd\"}}");
            Check("holdCurve yanlış ad → INVALID_VALUE + 'Bunu mu demek istediniz: outQuad?'",
                !typo.Ok && typo.Errors[0].Code == "INVALID_VALUE" && typo.Errors[0].Message.Contains("Bunu mu demek istediniz: outQuad?") && typo.Errors[0].Message.Contains("'outQuadd'."),
                string.Join("; ", typo.Errors.Select(x => x.Message)));
            CommandResult lower = Run(e, "setItem", "{\"id\":\"fx_1\",\"envelope\":{\"attackCurve\":\"outexpo\"}}");
            Check("büyük/küçük harf yanlışı → öneri 'outExpo'", !lower.Ok && lower.Errors[0].Message.Contains("Bunu mu demek istediniz: outExpo?"), string.Join("; ", lower.Errors.Select(x => x.Message)));
            Check("bilerek-boz: eski biçim ('— bunu mu demek istediniz: ...' tırnaklı, noktasız) yeni biçim kontrolünden DÜŞER",
                !"bilinmeyen eğri 'outexpo' — bunu mu demek istediniz: 'outExpo'?".Contains("Bunu mu demek istediniz: outExpo?"));

            // proje okuyucu hataları
            JObject doc = JObject.Parse(saved);
            JObject envJ = (JObject)((JObject)((JArray)((JObject)((JArray)doc["tracks"])[0])["items"])[0])["envelope"];
            envJ["holdEndLevel"] = 3;
            ProjectLoadResult badDoc = ProjectDocument.Parse(doc.ToString());
            Check("proje okuyucu: holdEndLevel 3 → hata '0–1,25'", !badDoc.Success && badDoc.Errors.Any(x => x.Message.Contains("0–1,25")), string.Join("; ", badDoc.Errors.Select(x => x.Message)));
            envJ["holdEndLevel"] = 0.4;
            envJ["holdCurve"] = "zipzip";
            badDoc = ProjectDocument.Parse(doc.ToString());
            Check("proje okuyucu: bilinmeyen holdCurve → hata + geçerli adlar", !badDoc.Success && badDoc.Errors.Any(x => x.Message.Contains("holdCurve") && x.Message.Contains("Geçerli adlar")), string.Join("; ", badDoc.Errors.Select(x => x.Message)));

            // bölme: efekt tutma ortasında bölününce sağ kopya tutma alanlarını taşır
            EditorSession sp = NewSession();
            Run(sp, "addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"envelope\":{\"attackMs\":50,\"holdMs\":400,\"decayMs\":200,\"holdEndLevel\":0.5,\"holdCurve\":\"outQuad\"}}");
            EnvelopeData origEnv = sp.Document.FindItem("fx_1").Envelope.Clone();
            Check("Clone holdEndLevel + holdCurve'ü taşır", origEnv.HoldEndLevel == 0.5 && origEnv.HoldCurve == "outQuad");

            Section("T31b G50-b: listCurves hâlâ 35 ad + 1 özel (hata mesajı değişikliği kataloğu bozmadı)");
            JArray lc = CommandRegistry.ListCurves();
            Check("listCurves: 36 satır", lc.Count == 36, lc.Count.ToString());
        }
    }
}
