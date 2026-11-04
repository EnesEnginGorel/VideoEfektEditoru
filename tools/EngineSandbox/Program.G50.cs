using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G50: Animatable ortak eğri kütüphanesinde, cubic-bezier keyframe, hız kırpması, komut şemaları, listCurves, aç-kaydet bayt aynı.
    internal static partial class Program
    {
        // Referans: G50 öncesi Animatable.Progress'in kullandığı eski zarf sönümü (EnvelopeSpec.Evaluate sönüm kolu, 1 000 000 ms'lik zarf), AYNEN.
        private static class LegacyProgress
        {
            private static readonly double Ln100 = Math.Log(100.0);
            private static double Exp(double x) { return (Math.Exp(-Ln100 * x) - 0.01) / 0.99; }

            public static double Progress(string ease, double u, bool sabotage = false)
            {
                if (u <= 0) return 0.0;
                if (u >= 1) return 1.0;
                if (ease == "step") return 0.0;
                double tMs = u * 1000000;
                double x = tMs / 1000000;   // eski Evaluate: u = (tMs − 0 − 0) / d
                double decay;
                switch (ease)
                {
                    case "smooth": decay = 1.0 - x * x * (3.0 - 2.0 * x); break;
                    case "bounce": decay = Exp(x) * Math.Abs(Math.Cos(3.0 * Math.PI * x)); break;
                    case "exp": decay = Exp(x); break;
                    default: decay = 1.0 - x; break;   // linear (ve bilinmeyen ad)
                }
                return sabotage ? 1.0 - decay + 1e-15 : 1.0 - decay;
            }
        }

        private static void T29_G50Curves()
        {
            Section("29) G50: ortak eğri kütüphanesi (keyframe)");

            // --- Eski 5 eğri: bit bit aynı (10 000 örnek)
            int bad = 0, n = 0, sabotageBad = 0;
            foreach (string ease in Animatable.Eases)
                for (int i = 0; i <= 10000; i++)
                {
                    double u = i / 10000.0;
                    n++;
                    if (Animatable.Progress(ease, u) != LegacyProgress.Progress(ease, u)) bad++;
                    if (Animatable.Progress(ease, u) != LegacyProgress.Progress(ease, u, true)) sabotageBad++;
                }
            Check("Geri uyum: eski Animatable 5 eğrisi yeni kütüphanede BİT BİT aynı (" + n + " örnek)", bad == 0, bad + " farklı");
            Check("bilerek-boz: 1e-15 kaydırılmış eğri bit-eşitlik kontrolünden DÜŞTÜ (" + sabotageBad + " örnek)", sabotageBad > 0);

            Check("Animatable.Eases eski 5 adı tutar", Animatable.Eases.SequenceEqual(new[] { "linear", "smooth", "exp", "step", "bounce" }));

            // --- Doğrulama yeni adları kabul eder
            var keys = new List<Keyframe> { new Keyframe { TMs = 0, V = 0, Ease = "outBack" }, new Keyframe { TMs = 1000, V = 10, Ease = "cubic-bezier(0.25, 0.1, 0.25, 1)" } };
            Check("Validate: 30 Penner + cubic-bezier geçerli", Animatable.Validate(keys) == null, Animatable.Validate(keys));
            keys[0].Ease = "outBakc";
            string v = Animatable.Validate(keys);
            Check("Validate: yanlış ad → 'bunu mu demek istediniz'", v != null && v.Contains("Bunu mu demek istediniz: outBack?"), v);

            // --- Yeni eğrilerle değerlendirme
            var back = new List<Keyframe> { new Keyframe { TMs = 0, V = 0, Ease = "outBack" }, new Keyframe { TMs = 1000, V = 100 } };
            Check("keyframe outBack: 500 ms → 108,76975 (hedefi aşar, KIRPMA YOK)", Near(Animatable.Evaluate(0, back, 500L), 108.76975, 1e-4), Animatable.Evaluate(0, back, 500L).ToString());
            var bez = new List<Keyframe> { new Keyframe { TMs = 0, V = 0, Ease = "cubic-bezier(0.25, 0.1, 0.25, 1)" }, new Keyframe { TMs = 1000, V = 100 } };
            Check("keyframe cubic-bezier (CSS ease): 500 ms → ≈ 80,24", Near(Animatable.Evaluate(0, bez, 500L), 80.24, 0.1), Animatable.Evaluate(0, bez, 500L).ToString());
            var lin = new List<Keyframe> { new Keyframe { TMs = 0, V = 0, Ease = "cubic-bezier(0,0,1,1)" }, new Keyframe { TMs = 1000, V = 100 } };
            Check("keyframe cubic-bezier(0,0,1,1) = linear", Near(Animatable.Evaluate(0, lin, 250L), 25, 1e-4));

            // --- Hız integrali yeni eğrilerle: ∫(1 + 2·u²)dt, u = t/1000 → 1000·(1 + 2/3) = 1666,67
            var inq = new List<Keyframe> { new Keyframe { TMs = 0, V = 1, Ease = "inQuad" }, new Keyframe { TMs = 1000, V = 3 } };
            double area = Animatable.Integrate(1, inq, 1000);
            Check("Integrate inQuad: ∫₀¹⁰⁰⁰ (1 + 2u²) = 1666,67", Near(area, 1666.6667, 0.05), area.ToString());
            Check("SolveTime(Integrate(t)) = t (inQuad, t=700)", Near(Animatable.SolveTime(1, inq, Animatable.Integrate(1, inq, 700)), 700, 0.01));

            // --- speed + aşmalı eğri: hız ≥ 0,1'e kırpılır
            var over = new List<Keyframe> { new Keyframe { TMs = 0, V = 2, Ease = "outElastic" }, new Keyframe { TMs = 1000, V = 0.2 } };
            double minRaw = Enumerable.Range(1, 999).Min(t => Animatable.Evaluate(0, over, (double)t));
            Check("speed öncesi: outElastic ham hızı 0,1'in altına iniyor (min " + minRaw.ToString("0.000") + ") — kırpma gerçekten gerekli", minRaw < Animatable.MinSpeed);
            double a1000 = Animatable.Integrate(2, over, 1000);
            Check("speed: integral ≥ 0,1 × süre (hız kırpıldı): " + a1000.ToString("0.0"), a1000 >= Animatable.MinSpeed * 1000);
            double solved = Animatable.SolveTime(2, over, Animatable.Integrate(2, over, 640));
            Check("speed + outElastic: SolveTime(Integrate(640)) = 640 (tutarlı)", Near(solved, 640, 0.01), solved.ToString());
            // bilerek-boz: kırpmasız hesap (ham şerit toplamı) tutarsız → kontrol yakalar
            double raw = 0;
            for (int t = 0; t < 1000; t++) raw += Animatable.Evaluate(0, over, t + 0.5);
            Check("bilerek-boz: kırpmasız ham şerit toplamı kırpmalı integralden FARKLI (kontrol bunu yakalar: " + raw.ToString("0.0") + " ≠ " + a1000.ToString("0.0") + ")", Math.Abs(raw - a1000) > 1.0);
        }

        private static void T30_G50Commands()
        {
            Section("30) G50: komutlar, listCurves, proje JSON'u");

            // --- listCurves
            JArray lc = CommandRegistry.ListCurves();
            Check("listCurves: 35 hazır + 1 örnek Bezier = 36 satır", lc.Count == 36, lc.Count.ToString());
            Check("listCurves: her satırda name/family/kind/description", lc.All(o => o["name"] != null && o["family"] != null && o["kind"] != null && !string.IsNullOrEmpty((string)o["description"])));
            var kinds = new HashSet<string>(lc.Select(o => (string)o["kind"]));
            Check("listCurves: kind ∈ in|out|inOut|classic|custom", kinds.SetEquals(new[] { "in", "out", "inOut", "classic", "custom" }), string.Join(",", kinds));
            Check("listCurves: outElastic ve cubic-bezier örneği var", lc.Any(o => (string)o["name"] == "outElastic") && lc.Any(o => ((string)o["name"]).StartsWith("cubic-bezier", StringComparison.Ordinal)));

            // --- setKeyframe: şema metin + açıklamada liste; yanlış ad → öneri; yeni ad kabul
            CommandInfo sk = CommandRegistry.All.First(c => c.Name == "setKeyframe");
            JToken easeSchema = sk.ArgsSchema["properties"]["ease"];
            Check("setKeyframe ease şeması: metin + açıklamada 'cubic-bezier' ve 'listCurves'", (string)easeSchema["type"] == "string" && ((string)easeSchema["description"]).Contains("cubic-bezier") && ((string)easeSchema["description"]).Contains("listCurves"));

            EditorSession s = NewSession();
            Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":0}");
            ExpectError(s, "setKeyframe yanlış eğri adı → INVALID_VALUE + 'bunu mu demek istediniz'", "setKeyframe",
                "{\"id\":\"fx_1\",\"path\":\"intensity\",\"tMs\":0,\"v\":1,\"ease\":\"outQuadd\"}", "INVALID_VALUE", "outQuad");
            CommandResult ok = Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"intensity\",\"tMs\":0,\"v\":0.5,\"ease\":\"outBack\"}");
            Check("setKeyframe outBack kabul edildi", ok.Ok, string.Join("; ", ok.Errors.Select(er => er.Message)));
            ok = Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"intensity\",\"tMs\":400,\"v\":1.5,\"ease\":\"cubic-bezier(0.3, -0.5, 0.7, 1.5)\"}");
            Check("setKeyframe cubic-bezier kabul edildi", ok.Ok, string.Join("; ", ok.Errors.Select(er => er.Message)));
            ExpectError(s, "setKeyframe cubic-bezier x1=2 → INVALID_VALUE", "setKeyframe",
                "{\"id\":\"fx_1\",\"path\":\"intensity\",\"tMs\":800,\"v\":1,\"ease\":\"cubic-bezier(2, 0, 1, 1)\"}", "INVALID_VALUE", null);
            string withKeys = s.Document.ToJson();
            Check("keyframe'li belge aç-kaydet bayt aynı (yeni eğri adlarıyla)", ProjectDocument.Parse(withKeys).Document.ToJson() == withKeys);

            // --- Zarf: setItem / addEffect
            EditorSession e = NewSession();
            CommandResult add = Run(e, "addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"envelope\":{\"attackMs\":60,\"holdMs\":300,\"decayMs\":400,\"curve\":\"outCubic\",\"attackCurve\":\"outElastic\",\"holdPulse\":{\"hz\":6,\"depth\":0.4,\"shape\":\"sine\"}}}");
            Check("addEffect: attackCurve + holdPulse + yeni sönüm eğrisi kabul", add.Ok, string.Join("; ", add.Errors.Select(x => x.Message)));
            EnvelopeData env = e.Document.FindItem("fx_1").Envelope;
            Check("belgeye işlendi", env != null && env.AttackCurve == "outElastic" && env.Curve == "outCubic" && env.HoldPulse != null && env.HoldPulse.Depth == 0.4);
            string saved = e.Document.ToJson();
            Check("yeni zarf alanlı belge aç-kaydet bayt aynı", ProjectDocument.Parse(saved).Document.ToJson() == saved);
            Check("JSON'da holdPulse + attackCurve yazıldı", saved.Contains("\"attackCurve\": \"outElastic\"") && saved.Contains("\"holdPulse\""));

            CommandResult bad = Run(e, "setItem", "{\"id\":\"fx_1\",\"envelope\":{\"holdPulse\":{\"hz\":16}}}");
            Check("hz 16: ileti '0,5–15' içerir", bad.Errors.Count > 0 && bad.Errors.Any(x => x.Message.Contains("0,5–15")), string.Join("; ", bad.Errors.Select(x => x.Message)));
            CommandResult typo = Run(e, "setItem", "{\"id\":\"fx_1\",\"envelope\":{\"attackCurve\":\"outElastik\"}}");
            Check("setItem attackCurve yanlış ad → INVALID_VALUE + öneri 'outElastic'", !typo.Ok && typo.Errors[0].Code == "INVALID_VALUE" && typo.Errors[0].Message.Contains("Bunu mu demek istediniz: outElastic?"), string.Join("; ", typo.Errors.Select(x => x.Message)));
            CommandResult clear = Run(e, "setItem", "{\"id\":\"fx_1\",\"envelope\":{\"holdPulse\":{\"depth\":0}}}");
            Check("holdPulse depth 0 → nabız kaldırılır", clear.Ok && e.Document.FindItem("fx_1").Envelope.HoldPulse == null);
            CommandResult reset = Run(e, "setItem", "{\"id\":\"fx_1\",\"envelope\":{\"attackCurve\":\"outQuad\",\"curve\":\"exp\"}}");
            string plain = e.Document.ToJson();
            Check("attackCurve outQuad'a dönünce JSON'dan KALKAR (yalnız varsayılandan farklıysa yazılır)", reset.Ok && !plain.Contains("attackCurve") && !plain.Contains("holdPulse"));

            // --- Eski belge: aç-kaydet bayt aynı + yeni alan eklenmedi
            ProjectLoadResult old = ProjectDocument.Parse(V1Sample);
            string once = old.Document.ToJson();
            Check("eski v1 belge açılır, yeni zarf alanı EKLENMEZ", old.Success && !once.Contains("attackCurve") && !once.Contains("holdPulse"), string.Join("; ", old.Errors.Select(x => x.Message)));
            Check("eski belge: kaydet → aç → kaydet bayt aynı", ProjectDocument.Parse(once).Document.ToJson() == once);

            // --- Proje okuyucusu hataları
            JObject doc = JObject.Parse(saved);
            JObject envJ = (JObject)((JObject)((JArray)((JObject)((JArray)doc["tracks"])[0])["items"])[0])["envelope"];
            envJ["holdPulse"] = new JObject { ["hz"] = 16, ["depth"] = 0.4, ["shape"] = "sine" };
            ProjectLoadResult badDoc = ProjectDocument.Parse(doc.ToString());
            Check("proje okuyucu: hz 16 → hata '0,5–15'", !badDoc.Success && badDoc.Errors.Any(x => x.Message.Contains("0,5–15")), string.Join("; ", badDoc.Errors.Select(x => x.Message)));
            envJ["holdPulse"] = null;
            envJ["attackCurve"] = "outQuadd";
            badDoc = ProjectDocument.Parse(doc.ToString());
            Check("proje okuyucu: yanlış attackCurve → öneri 'outQuad'", !badDoc.Success && badDoc.Errors.Any(x => x.Message.Contains("Bunu mu demek istediniz: outQuad?")), string.Join("; ", badDoc.Errors.Select(x => x.Message)));

            // --- Render yolu: proje zarfı preset JSON'una yeni alanlarla taşınır (EffectInstanceFactory)
            JObject ej = new EnvelopeData { AttackMs = 10, HoldMs = 10, DecayMs = 10, Curve = "exp", AttackCurve = "inBack", HoldPulse = new PulseSpec { Hz = 3, Depth = 0.2, Shape = "square" } }.ToJson();
            Check("EnvelopeData.ToJson: yeni alanlar var, eski 4 alan başta", ej["attackCurve"] != null && ej["holdPulse"]["shape"].ToString() == "square" && ej.Properties().First().Name == "attackMs");
        }
    }
}
