using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace EffectsSandbox
{
    /// <summary>
    /// G50-b: tutma eğrisi (holdEndLevel + holdCurve). Tutma boyunca güç 1'den holdEndLevel'e HoldCurve ile gider; sönüm oradan 0'a iner.
    /// holdEndLevel = 1 iken sonuç eski EnvelopeSpec.Evaluate ile BİT EŞİT olmalı (LegacyEnvelope referansı, Program.G50.cs).
    /// </summary>
    internal static partial class Program
    {
        private static EnvelopeSpec HoldEnv(int a, int h, int d, double endLevel, string holdCurve = "linear", string curve = "exp", PulseSpec pulse = null)
        {
            return new EnvelopeSpec { AttackMs = a, HoldMs = h, DecayMs = d, Curve = curve, HoldEndLevel = endLevel, HoldCurve = holdCurve, HoldPulse = pulse };
        }

        /// <summary>BİLEREK BOZUK: sönümü tutma sonu seviyesinden DEĞİL 1'den başlatır (tutma sonunda sıçrama yapar).</summary>
        private static double EvaluateHoldNoCarry(EnvelopeSpec s, double tMs)
        {
            double a = s.AttackMs, h = s.HoldMs;
            if (tMs < a + h) return s.Evaluate(tMs);
            var plain = new EnvelopeSpec { AttackMs = s.AttackMs, HoldMs = s.HoldMs, DecayMs = s.DecayMs, Curve = s.Curve, AttackCurve = s.AttackCurve };
            return plain.Evaluate(tMs);   // holdEndLevel yok sayılır → sönüm 1'den başlar
        }

        private static void StepG50bHold()
        {
            // --- Geri uyum: holdEndLevel = 1 (varsayılan) → eski sonuçla BİT BİT eşit; holdCurve görünse bile etkisiz
            int total = 0, mismatch = 0;
            foreach (string curve in new[] { "exp", "linear", "smooth", "bounce" })
                foreach (int[] z in new[] { new[] { 40, 0, 300 }, new[] { 100, 200, 500 }, new[] { 10, 1000, 2000 } })
                {
                    var old = new LegacyEnvelope { AttackMs = z[0], HoldMs = z[1], DecayMs = z[2], Curve = curve };
                    EnvelopeSpec nw = HoldEnv(z[0], z[1], z[2], 1.0, "inOutCubic", curve);   // holdCurve ayarlı ama seviye 1: etkisiz olmalı
                    double span = z[0] + z[1] + z[2];
                    for (int i = 0; i <= 10000; i++)
                    {
                        double t = span * i / 10000.0;
                        total++;
                        if (old.Evaluate(t) != nw.Evaluate(t)) mismatch++;
                    }
                }
            Check("Geri uyum: holdEndLevel = 1 → eski Evaluate ile BİT BİT eşit (4 eğri × 3 zarf × 10 001 örnek = " + total + "; holdCurve etkisiz)", mismatch == 0, mismatch + " farklı");

            // bilerek-boz: seviyesi 1'e çok yakın ama 1 olmayan zarf aynı bit-eşitlik kontrolünden DÜŞMELİ (kontrol gerçekten bit yakalıyor)
            var oldRef = new LegacyEnvelope { AttackMs = 100, HoldMs = 200, DecayMs = 500, Curve = "exp" };
            EnvelopeSpec nearOne = HoldEnv(100, 200, 500, 0.999999999999);
            int nearBad = 0;
            for (int i = 0; i <= 10000; i++) { double t = 800.0 * i / 10000.0; if (oldRef.Evaluate(t) != nearOne.Evaluate(t)) nearBad++; }
            Check("bilerek-boz: holdEndLevel = 0,999999999999 olan zarf bit-eşitlik kontrolünden DÜŞTÜ (" + nearBad + " örnek farklı)", nearBad > 0);

            // --- Değerler
            EnvelopeSpec lin = HoldEnv(100, 400, 300, 0.5);
            Check("holdEndLevel 0,5 linear: tutma başında 1 (t = 100 ms)", Math.Abs(lin.Evaluate(100) - 1.0) < 1e-12, F(lin.Evaluate(100)));
            Check("holdEndLevel 0,5 linear: tutma ortasında 0,75 (t = 300 ms)", Math.Abs(lin.Evaluate(300) - 0.75) < 1e-12, F(lin.Evaluate(300)));
            Check("holdEndLevel 0,5 linear: tutmanın son anında ≈ 0,5 (t = 499,9 ms)", Math.Abs(lin.Evaluate(499.9) - 0.5) < 1e-3, F(lin.Evaluate(499.9)));
            Check("sönüm tutma sonu seviyesinden başlar: t = 500 ms → 0,5 (sıçramasız)", Math.Abs(lin.Evaluate(500) - 0.5) < 1e-9, F(lin.Evaluate(500)));
            Check("sönüm 0'a iner (son ms ≈ 0)", lin.Evaluate(799.99) < 0.01 && lin.Evaluate(800) == 0.0, F(lin.Evaluate(799.99)));
            EnvelopeSpec oq = HoldEnv(100, 400, 300, 0.5, "outQuad");
            Check("holdCurve outQuad: tutma ortası 1 − 0,5·0,75 = 0,625", Math.Abs(oq.Evaluate(300) - 0.625) < 1e-12, F(oq.Evaluate(300)));
            EnvelopeSpec zero = HoldEnv(100, 400, 300, 0.0);
            Check("holdEndLevel 0: tutma sonunda 0'a iner, sönüm 0'da kalır", zero.Evaluate(499.9) < 1e-3 && zero.Evaluate(600) == 0.0);
            EnvelopeSpec up = HoldEnv(100, 400, 300, 1.25);
            Check("holdEndLevel 1,25: tutma ortası 1,125; en çok 1,25 (kırpma sınırı)", Math.Abs(up.Evaluate(300) - 1.125) < 1e-12 && Enumerable.Range(0, 801).All(i => up.Evaluate(i) <= 1.25));
            var pulseSpec = new PulseSpec { Hz = 6, Depth = 0.4, Shape = "sine" };
            EnvelopeSpec withPulse = HoldEnv(100, 400, 300, 0.5, "linear", "exp", pulseSpec);
            double basePart = 1.0 + (0.5 - 1.0) * 0.25;   // t = 200 → x = 0,25
            double pulsePart = pulseSpec.Value(0.1);
            Check("nabız tutma tabanının ÜSTÜNE biner: değer = taban × nabız (t = 200 ms: " + F(basePart * pulsePart, "0.000000") + ")",
                Math.Abs(withPulse.Evaluate(200) - basePart * pulsePart) < 1e-12, F(withPulse.Evaluate(200), "0.000000"));

            // --- v_son sıçramasızlığı (seviye ≠ 1): sönümün ilk değeri tutmanın son değeri
            int jumps = 0, tested = 0;
            foreach (double lv in new[] { 0.0, 0.3, 0.5, 0.9, 1.1, 1.25 })
                foreach (string hc in new[] { "linear", "outQuad", "inOutCubic", "cubic-bezier(0.25, 0.1, 0.25, 1)" })
                    foreach (bool pulsed in new[] { false, true })
                    {
                        EnvelopeSpec s = HoldEnv(50, 333, 400, lv, hc, "exp", pulsed ? new PulseSpec { Hz = 7, Depth = 0.5, Shape = "sine" } : null);
                        double before = s.Evaluate(50 + 333 - 1e-7), after = s.Evaluate(50 + 333);
                        tested++;
                        if (Math.Abs(before - after) > 1e-5) jumps++;
                    }
            Check("v_son: sönümün ilk değeri tutmanın son değerine eşit (" + tested + " durum, ≤ 1e-5)", jumps == 0, jumps + " sıçrama");

            // bilerek-boz: sönümü 1'den başlatan sürüm sıçramasızlık kontrolünden DÜŞMELİ
            EnvelopeSpec sab = HoldEnv(50, 333, 400, 0.5);
            double sabBefore = EvaluateHoldNoCarry(sab, 50 + 333 - 1e-7), sabAfter = EvaluateHoldNoCarry(sab, 50 + 333);
            Check("bilerek-boz: sönümü 1'den başlatan sürüm sıçramasızlık kontrolünden DÜŞTÜ (" + F(sabBefore) + " → " + F(sabAfter) + ")", Math.Abs(sabBefore - sabAfter) > 1e-5);

            // --- JSON: preset
            EffectDescriptor d = Descriptor("shake");
            PresetValues v = PresetValues.Parse(LegacyPresetJson, d);
            string saved = v.ToJson();
            JObject eo = (JObject)JObject.Parse(saved)["envelope"];
            Check("Preset: eski zarf aç-kaydet → holdEndLevel / holdCurve YAZILMAZ", eo["holdEndLevel"] == null && eo["holdCurve"] == null && eo.Properties().Count() == 4);
            Check("Preset: kaydet → aç → kaydet bayt bayt aynı JSON (eski biçim)", PresetValues.Parse(saved, d).ToJson() == saved);
            JObject chatty = JObject.Parse(saved);
            ((JObject)chatty["envelope"])["holdEndLevel"] = 1;
            Check("bilerek-boz: varsayılan holdEndLevel'i de yazan kaydedici 'bayt aynı JSON' kontrolünden DÜŞTÜ", chatty.ToString(Newtonsoft.Json.Formatting.Indented) != saved);

            string json2 = "{\"params\":{},\"envelope\":{\"attackMs\":40,\"holdMs\":300,\"decayMs\":500,\"curve\":\"exp\",\"holdEndLevel\":0.4,\"holdCurve\":\"outQuad\"}}";
            PresetParseResult p2 = PresetValues.TryParse(json2, d);
            Check("Preset: holdEndLevel + holdCurve okunur", p2.Success && p2.Values.Envelope.HoldEndLevel == 0.4 && p2.Values.Envelope.HoldCurve == "outQuad", string.Join("; ", p2.Errors));
            string rt = p2.Values.ToJson();
            JObject rtEnv = (JObject)JObject.Parse(rt)["envelope"];
            Check("Preset: yeni alanlar yazılır ve bayt bayt geri okunur", PresetValues.Parse(rt, d).ToJson() == rt && (double)rtEnv["holdEndLevel"] == 0.4 && (string)rtEnv["holdCurve"] == "outQuad");
            JObject onlyLevel = (JObject)JObject.Parse(PresetValues.Parse("{\"envelope\":{\"holdEndLevel\":0.5}}", d).ToJson())["envelope"];
            Check("Preset: yalnız seviye verildi → holdCurve (varsayılan linear) yazılmaz", onlyLevel["holdEndLevel"] != null && onlyLevel["holdCurve"] == null);

            PresetParseResult bad = PresetValues.TryParse("{\"envelope\":{\"holdEndLevel\":2}}", d);
            Check("Preset: holdEndLevel 2 → hata '0–1,25' + ne olduğu", !bad.Success && bad.Errors.Any(e => e.Contains("0–1,25")), string.Join("; ", bad.Errors));
            bad = PresetValues.TryParse("{\"envelope\":{\"holdEndLevel\":-0.1}}", d);
            Check("Preset: holdEndLevel −0,1 → hata", !bad.Success);
            bad = PresetValues.TryParse("{\"envelope\":{\"holdEndLevel\":\"yarim\"}}", d);
            Check("Preset: holdEndLevel metin → 'sayı olmalı'", !bad.Success && bad.Errors.Any(e => e.Contains("sayı olmalı")), string.Join("; ", bad.Errors));
            bad = PresetValues.TryParse("{\"envelope\":{\"holdCurve\":\"outQuadd\"}}", d);
            Check("Preset: holdCurve yanlış ad → 'Bunu mu demek istediniz: outQuad?'", !bad.Success && bad.Errors.Any(e => e.Contains("holdCurve") && e.Contains("Bunu mu demek istediniz: outQuad?")), string.Join("; ", bad.Errors));
            PresetParseResult warn = PresetValues.TryParse("{\"envelope\":{\"holdEndLevell\":0.5}}", d);
            Check("Preset: 'holdEndLevell' → uyarıda 'bunu mu demek istediniz: holdEndLevel'", warn.Success && warn.Values.Warnings.Any(w => w.Contains("holdEndLevel")), string.Join("; ", warn.Values.Warnings));

            // --- Efekt üst bilgisi
            string sksl = Resource("shake");
            string withNew = sksl.Replace("\"curve\"", "\"holdEndLevel\": 0.6, \"holdCurve\": \"inOutQuad\", \"curve\"");
            if (withNew != sksl)
            {
                DescriptorResult pr = EffectDescriptor.Parse(withNew);
                Check("Üst bilgi: holdEndLevel + holdCurve okunur ve dökülür",
                    pr.Success && pr.Descriptor.Meta.Envelope.HoldEndLevel == 0.6 && (string)JObject.Parse(pr.Descriptor.ToJson())["envelope"]["holdCurve"] == "inOutQuad", string.Join("; ", pr.Errors));
            }
            else Check("Üst bilgi: 'curve' alanı bulunamadı (test düzeneği)", false);
            DescriptorResult prBad = EffectDescriptor.Parse(sksl.Replace("\"curve\"", "\"holdEndLevel\": 5, \"curve\""));
            Check("Üst bilgi: holdEndLevel 5 → hata '0–1,25'", !prBad.Success && prBad.Errors.Any(e => e.Contains("0–1,25")), string.Join("; ", prBad.Errors));
            Check("Üst bilgi: dökümde yeni alan yok (varsayılan)", JObject.Parse(Descriptor("shake").ToJson())["envelope"]["holdEndLevel"] == null);
        }
    }
}
