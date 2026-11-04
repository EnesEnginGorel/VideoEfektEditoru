using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// G50: eğri kütüphanesi (Easing + CubicBezier), zarf v2 (yükseliş eğrisi, nabız, kırpma), JSON ve geri uyum.
    /// Geri uyum referansı: eski EnvelopeSpec.Evaluate'in AYNEN kopyası (LegacyEnvelope) — yeni Evaluate ile bit bit karşılaştırılır.
    /// </summary>
    internal static partial class Program
    {
        // ---------------------------------------------------------------- Referans: eski EnvelopeSpec.Evaluate (G50 öncesi, değiştirilmedi)
        private sealed class LegacyEnvelope
        {
            public int AttackMs, HoldMs, DecayMs;
            public string Curve = "exp";
            private static readonly double Ln100 = Math.Log(100.0);
            private static double Exp(double x) { return (Math.Exp(-Ln100 * x) - 0.01) / 0.99; }

            public double Evaluate(double tMs)
            {
                double a = AttackMs, h = HoldMs, d = DecayMs;
                if (tMs < 0 || tMs >= a + h + d) return 0.0;
                if (tMs < a)
                {
                    double x = tMs / a;
                    return 1.0 - (1.0 - x) * (1.0 - x);
                }
                if (tMs < a + h) return 1.0;
                double u = (tMs - a - h) / d;
                switch (Curve)
                {
                    case "linear": return 1.0 - u;
                    case "smooth": return 1.0 - u * u * (3.0 - 2.0 * u);
                    case "bounce": return Exp(u) * Math.Abs(Math.Cos(3.0 * Math.PI * u));
                    default: return Exp(u);
                }
            }

            /// <summary>BİLEREK BOZUK sürüm: sönümü 1 − (1 − E(u)) diye çift çevirir (son bitte fark yapar).</summary>
            public double EvaluateSabotaged(double tMs)
            {
                double a = AttackMs, h = HoldMs, d = DecayMs;
                if (tMs < 0 || tMs >= a + h + d) return 0.0;
                if (tMs < a + h) return Evaluate(tMs);
                double u = (tMs - a - h) / d;
                switch (Curve)
                {
                    case "linear": return 1.0 - (1.0 - (1.0 - u));
                    case "smooth": return 1.0 - (1.0 - (1.0 - u * u * (3.0 - 2.0 * u)));
                    case "bounce": return 1.0 - (1.0 - Exp(u) * Math.Abs(Math.Cos(3.0 * Math.PI * u)));
                    default: return 1.0 - (1.0 - Exp(u));
                }
            }
        }

        private static readonly string[] G50Families = { "sine", "quad", "cubic", "quart", "quint", "expo", "circ", "back", "elastic", "bounce" };

        private static int G50BitMismatches(Func<double, double> a, Func<double, double> b, double from, double to, int samples)
        {
            int bad = 0;
            for (int i = 0; i <= samples; i++)
            {
                double t = from + (to - from) * i / samples;
                if (a(t) != b(t)) bad++;
            }
            return bad;
        }

        private static void StepG50Easing()
        {
            IList<string> names = Easing.Names;
            Check("Easing: 35 hazır ad (5 klasik + 30 Penner)", names.Count == 35, names.Count.ToString());
            Check("Easing: adlar benzersiz", names.Distinct().Count() == names.Count);
            var all = names.Concat(new[] { "cubic-bezier(0.25, 0.1, 0.25, 1)", "cubic-bezier(0.42,0,0.58,1)", "cubic-bezier(0.3, -0.5, 0.7, 1.5)" }).ToList();

            int badEnds = 0;
            foreach (string n in all)
                if (Math.Abs(Easing.Progress(n, 0)) > 1e-12 || Math.Abs(Easing.Progress(n, 1) - 1) > 1e-12) badEnds++;
            Check("Her eğri: P(0) = 0, P(1) = 1 (±1e-12), " + all.Count + " eğri", badEnds == 0, badEnds + " kötü");

            // Uçlara çok yakın noktada da süreklilik (kenar kıstırması yanlışlıkla gizlemesin): step hariç
            int badNear = 0;
            foreach (string n in all.Where(x => x != "step"))
                if (Math.Abs(Easing.Progress(n, 1e-9)) > 2e-3 || Math.Abs(Easing.Progress(n, 1 - 1e-9) - 1) > 2e-3) badNear++;   // expo/elastic: Penner formülü uçta 2^-10 ≈ 0,001 kalır
            Check("Her eğri: P(1e-9) ≈ 0 ve P(1−1e-9) ≈ 1 (formül uçlarda gerçekten oturuyor; ±0,002: expo/elastic uçta 2^-10 kalır)", badNear == 0, badNear + " kötü");

            int badMid = 0;
            foreach (string n in names.Where(x => x.StartsWith("inOut", StringComparison.Ordinal)))
                if (Math.Abs(Easing.Progress(n, 0.5) - 0.5) > 1e-12) badMid++;
            Check("Her inOut: P(0,5) = 0,5 (±1e-12), 10 eğri", badMid == 0, badMid + " kötü");

            int badSym = 0;
            foreach (string f in G50Families)
            {
                string cap = char.ToUpperInvariant(f[0]) + f.Substring(1);
                for (int i = 1; i < 200; i++)
                {
                    double u = i / 200.0;
                    double inV = Easing.Progress("in" + cap, u), outV = 1 - Easing.Progress("out" + cap, 1 - u);
                    if (Math.Abs(inV - outV) > 1e-12) badSym++;
                }
            }
            Check("in(u) = 1 − out(1 − u) (±1e-12, 199 örnek × 10 aile)", badSym == 0, badSym + " kötü");

            Check("outCubic(0,5) = 0,875", Math.Abs(Easing.Progress("outCubic", 0.5) - 0.875) <= 1e-6);
            Check("inOutQuad(0,25) = 0,125", Math.Abs(Easing.Progress("inOutQuad", 0.25) - 0.125) <= 1e-6);
            Check("outBounce(0,5) = 0,765625", Math.Abs(Easing.Progress("outBounce", 0.5) - 0.765625) <= 1e-6);
            Check("outBack(0,5) = 1,0876975 (hedefi aşar)", Math.Abs(Easing.Progress("outBack", 0.5) - 1.0876975) <= 1e-6, F(Easing.Progress("outBack", 0.5), "0.0000000"));
            Check("outElastic hedefi aşar (max > 1)", Enumerable.Range(1, 99).Max(i => Easing.Progress("outElastic", i / 100.0)) > 1.0);

            double ease05 = Easing.Progress("cubic-bezier(0.25, 0.1, 0.25, 1)", 0.5);
            Check("cubic-bezier(0.25, 0.1, 0.25, 1) (CSS ease) x=0,5 → ≈ 0,8024", Math.Abs(ease05 - 0.8024) <= 0.001, F(ease05, "0.00000"));
            int badLin = 0;
            for (int i = 0; i <= 200; i++) { double u = i / 200.0; if (Math.Abs(Easing.Progress("cubic-bezier(0,0,1,1)", u) - u) > 1e-6) badLin++; }
            Check("cubic-bezier(0,0,1,1) = linear (±1e-6, 201 örnek)", badLin == 0, badLin + " kötü");
            Check("cubic-bezier(0.42,0,0.58,1)(0,5) = 0,5 (±1e-6)", Math.Abs(Easing.Progress("cubic-bezier(0.42,0,0.58,1)", 0.5) - 0.5) <= 1e-6);

            // Bezier ayrıştırma: boşluk serbest, InvariantCulture, aralık hataları
            string err;
            Check("cubic-bezier: boşluklar serbest", Easing.IsValid("cubic-bezier( 0.25 ,0.1,  0.25,1 )", out err), err);
            Check("cubic-bezier: x1 = 1,5 reddedilir (x 0..1)", !Easing.IsValid("cubic-bezier(1.5, 0, 0.5, 1)", out err) && err.Contains("0..1"), err);
            Check("cubic-bezier: y1 = 3 reddedilir (y -1..2)", !Easing.IsValid("cubic-bezier(0.5, 3, 0.5, 1)", out err) && err.Contains("-1..2"), err);
            Check("cubic-bezier: eksik sayı reddedilir", !Easing.IsValid("cubic-bezier(0.5, 1, 0.5)", out err));
            Check("Easing: yanlış ad → 'bunu mu demek istediniz' (outQuadd → outQuad)", !Easing.IsValid("outQuadd", out err) && err.Contains("Bunu mu demek istediniz: outQuad?") && err.Contains("'outQuadd'."), err);
            Check("Easing: büyük/küçük harf yanlışı → öneri (outexpo → outExpo)", !Easing.IsValid("outexpo", out err) && err.Contains("Bunu mu demek istediniz: outExpo?"), err);
            Check("bilerek-boz: hiç benzemeyen ad öneri vermez ama geçerli adları sayar", !Easing.IsValid("expo_yanlis", out err) && !err.Contains("Bunu mu demek") && err.Contains("outExpo"), err);
            Check("Easing: büyük/küçük harf duyarlı (outquad geçersiz)", !Easing.IsValid("outquad", out err));
            Check("Easing.Describe: Türkçe cümle (outBack)", Easing.Describe("outBack").Contains("aşıp"), Easing.Describe("outBack"));
            Check("Easing.Describe: eski bounce ≠ Penner outBounce (farkı söyler)", Easing.Describe("bounce").Contains("Penner") && !Easing.Describe("outBounce").Contains("eski"));

            // Belirlenimlilik + eş zamanlı önbellek
            double r1 = Easing.Progress("cubic-bezier(0.1, 0.7, 0.3, 1.2)", 0.37);
            var results = new double[8];
            System.Threading.Tasks.Parallel.For(0, 8, i => results[i] = Easing.Progress("cubic-bezier(0.1, 0.7, 0.3, 1.2)", 0.37));
            Check("cubic-bezier: eş zamanlı çağrılar aynı sayıyı verir", results.All(x => x == r1));

            // bilerek-boz (a): inOut simetrisi bozulmuş eğri simetri kontrolünden DÜŞMELİ
            Func<double, double> good = u => Easing.Progress("inOutCubic", u);
            Func<double, double> broken = u => u < 0.5 ? 4 * u * u * u : 1 - Math.Pow(-2 * u + 2, 3) / 2 + 0.01;   // ikinci yarı 0,01 kaymış
            Check("bilerek-boz: bozuk inOutCubic (yarı nokta 0,5 değil) simetri kontrolünden DÜŞTÜ", Math.Abs(broken(0.5) - 0.5) > 1e-12);
            Check("bilerek-boz: sağlam inOutCubic aynı kontrolden GEÇTİ", Math.Abs(good(0.5) - 0.5) <= 1e-12);
            Check("bilerek-boz: bozuk eğri in/out ayna kontrolünden DÜŞTÜ",
                Math.Abs(broken(0.7) - (1 - broken(0.3))) > 1e-3);
        }

        private static EnvelopeSpec Env(int a, int h, int d, string curve = "exp", string attack = null, PulseSpec pulse = null)
        {
            var e = new EnvelopeSpec { AttackMs = a, HoldMs = h, DecayMs = d, Curve = curve, HoldPulse = pulse };
            if (attack != null) e.AttackCurve = attack;
            return e;
        }

        private static void StepG50Envelope()
        {
            // --- Geri uyum: 4 eski eğri × 3 zarf × 10 000 örnek, double ==
            string[] curves = { "exp", "linear", "smooth", "bounce" };
            int[][] shapes = { new[] { 40, 0, 300 }, new[] { 100, 250, 500 }, new[] { 0, 120, 1000 } };
            int totalBad = 0, totalN = 0, sabotageBad = 0;
            foreach (string c in curves)
                foreach (int[] s in shapes)
                {
                    var old = new LegacyEnvelope { AttackMs = s[0], HoldMs = s[1], DecayMs = s[2], Curve = c };
                    EnvelopeSpec now = Env(s[0], s[1], s[2], c);
                    double total = s[0] + s[1] + s[2];
                    totalBad += G50BitMismatches(old.Evaluate, now.Evaluate, -10, total + 10, 10000);
                    sabotageBad += G50BitMismatches(old.Evaluate, old.EvaluateSabotaged, -10, total + 10, 10000);
                    totalN += 10001;
                }
            Check("Geri uyum: eski EnvelopeSpec.Evaluate kopyası ile yeni Evaluate BİT BİT eşit (4 eğri × 3 zarf × 10 001 örnek = " + totalN + ")", totalBad == 0, totalBad + " farklı");
            Check("bilerek-boz: sönümü 1−(1−E) diye çift çeviren sürüm bit-eşitlik kontrolünden DÜŞTÜ (" + sabotageBad + " örnek farklı)", sabotageBad > 0);

            // --- Yükseliş eğrisi
            var back = Env(100, 0, 100, "exp", "outBack");
            Check("attackCurve outBack: yükseliş ortasında 1,0877 (aşar)", Math.Abs(back.Evaluate(50) - 1.0876975) <= 1e-6, F(back.Evaluate(50), "0.00000"));
            var elastic = Env(200, 0, 100, "exp", "outElastic");
            double maxE = Enumerable.Range(0, 2000).Max(i => elastic.Evaluate(i / 10.0));
            Check("outElastic zarfı [0, 1,25] ile kırpılır (en çok " + F(maxE) + ")", maxE <= 1.25 + 1e-12 && maxE > 1.0);
            var bez = Env(100, 0, 100, "exp", "cubic-bezier(0, 2, 1, 2)");
            double maxB = Enumerable.Range(0, 1000).Max(i => bez.Evaluate(i / 10.0));
            Check("cubic-bezier(0,2,1,2) yükselişi 1,25'te KIRPILDI (en çok " + F(maxB, "0.000000") + ")", maxB == 1.25);
            var inBack = Env(100, 0, 100, "exp", "inBack");
            double minE = Enumerable.Range(0, 1000).Min(i => inBack.Evaluate(i / 10.0));
            Check("inBack: başta eksiye inen değer 0'a kırpılır (min " + F(minE) + ")", minE >= 0.0);
            Check("attackCurve linear: yükseliş yarıda 0,5", Math.Abs(Env(100, 0, 100, "exp", "linear").Evaluate(50) - 0.5) < 1e-12);
            Check("Varsayılan yükseliş = outQuad = 1−(1−x)² (yarıda 0,75)", Math.Abs(Env(100, 0, 100).Evaluate(50) - 0.75) < 1e-15);

            // --- Yeni sönüm eğrileri
            var dec = Env(0, 0, 1000, "outCubic");
            Check("sönüm outCubic: u=0,5 → 1 − 0,875 = 0,125", Math.Abs(dec.Evaluate(500) - 0.125) < 1e-9);
            var decBez = Env(0, 0, 1000, "cubic-bezier(0.42,0,0.58,1)");
            Check("sönüm cubic-bezier ease-in-out: u=0,5 → 0,5", Math.Abs(decBez.Evaluate(500) - 0.5) < 1e-6);

            // --- Nabız
            var pulse = new PulseSpec { Hz = 6, Depth = 0.4, Shape = "sine" };
            var pe = Env(0, 300, 300, "exp", null, pulse);
            double minHold = Enumerable.Range(0, 3000).Min(i => pe.Evaluate(i / 10.0));
            Check("nabız hz 6 depth 0,4 sine: tutmanın en küçüğü 0,6 (±0,001), bulunan " + F(minHold, "0.0000"), Math.Abs(minHold - 0.6) <= 0.001);
            Check("nabız: tepeden başlar (t=0 → 1)", Math.Abs(pe.Evaluate(0) - 1.0) < 1e-12);
            double period = 1000.0 / 6.0;
            Check("nabız: periyot 166,7 ms (bir periyot sonra yine tepe)", Math.Abs(pulse.Value(period / 1000.0) - 1.0) < 1e-9 && Math.Abs(pulse.Value(period / 2000.0) - 0.6) < 1e-9);
            var sq = new PulseSpec { Hz = 5, Depth = 1, Shape = "square" };
            Check("nabız square: yarım periyot tam, yarım periyot söner", sq.Value(0.0) == 1.0 && sq.Value(0.1) == 0.0 && sq.Value(0.2) == 1.0);

            // v_son sıçramasızlık: tutma nabız ortasında bitse bile sönümün ilk değeri = tutmanın son değeri
            int jumps = 0, tested = 0;
            foreach (string dc in new[] { "exp", "linear", "smooth", "bounce", "outCubic", "inOutSine", "outBack", "cubic-bezier(0.25, 0.1, 0.25, 1)" })
                for (int hold = 100; hold <= 400; hold += 13)
                {
                    var e = Env(50, hold, 400, dc, null, pulse);
                    double endHold = e.Evaluate(50 + hold - 1e-9);
                    double startDecay = e.Evaluate(50 + hold);
                    tested++;
                    if (Math.Abs(endHold - startDecay) > 1e-6) jumps++;
                }
            Check("v_son: sönümün ilk değeri tutmanın son değerine eşit (" + tested + " durum; ≤1e-6 çünkü 1e-9 ms ilerleme)", jumps == 0, jumps + " sıçrama");
            var pend = Env(0, 100, 300, "linear", null, pulse);   // 100 ms = 0,6 periyot: nabız ortasında biter
            double vSon = pulse.Value(0.1);
            Check("v_son açık: sönüm ilk değeri tam " + F(vSon, "0.000000") + " (nabız ortasında başlar)", Math.Abs(pend.Evaluate(100) - vSon) <= 1e-9 && vSon < 0.99);

            // Sınırlar ve hata mesajları
            string r;
            r = new PulseSpec { Hz = 16, Depth = 0.4 }.Validate();
            Check("nabız hz 16 → hata '0,5–15'", r != null && r.Contains("0,5–15"), r);
            Check("nabız hz 0,4 → hata", new PulseSpec { Hz = 0.4 }.Validate() != null);
            Check("nabız depth 1,5 → hata", new PulseSpec { Depth = 1.5 }.Validate() != null);
            Check("nabız shape 'tri' → hata", new PulseSpec { Shape = "tri" }.Validate() != null);
            Check("bilerek-boz: hz 15 sınırda GEÇER, 15,01 DÜŞER", new PulseSpec { Hz = 15 }.Validate() == null && new PulseSpec { Hz = 15.01 }.Validate() != null);
        }

        private const string LegacyPresetJson =
            "{\"schemaVersion\":1,\"params\":{},\"envelope\":{\"attackMs\":40,\"holdMs\":0,\"decayMs\":500,\"curve\":\"exp\"}}";

        private static void StepG50Json()
        {
            EffectDescriptor d = Descriptor("shake");

            // --- Preset: eski biçim aç-kaydet bayt aynı
            PresetValues v = PresetValues.Parse(LegacyPresetJson, d);
            string saved = v.ToJson();
            JObject savedObj = JObject.Parse(saved);
            JObject envObj = (JObject)savedObj["envelope"];
            Check("Preset: eski zarf aç-kaydet → yeni alan YAZILMAZ (attackCurve/holdPulse yok)", envObj["attackCurve"] == null && envObj["holdPulse"] == null && envObj.Properties().Count() == 4);
            string again = PresetValues.Parse(saved, d).ToJson();
            Check("Preset: kaydet → aç → kaydet bayt bayt aynı JSON", saved == again);

            // bilerek-boz (d): varsayılan alanları da yazan kaydedici bayt-aynı kontrolünden DÜŞMELİ
            JObject chatty = JObject.Parse(saved);
            ((JObject)chatty["envelope"])["attackCurve"] = "outQuad";
            Check("bilerek-boz: varsayılan attackCurve'ü de yazan kaydedici 'bayt aynı JSON' kontrolünden DÜŞTÜ",
                chatty.ToString(Newtonsoft.Json.Formatting.Indented) != saved);
            Check("bilerek-boz: sağlam kaydedici aynı kontrolden GEÇTİ", JObject.Parse(saved).ToString(Newtonsoft.Json.Formatting.Indented) == saved);

            // --- Preset: yeni alanlar
            string json2 = "{\"params\":{},\"envelope\":{\"attackMs\":40,\"holdMs\":300,\"decayMs\":500,\"curve\":\"outCubic\",\"attackCurve\":\"outBack\",\"holdPulse\":{\"hz\":6,\"depth\":0.4,\"shape\":\"sine\"}}}";
            PresetParseResult p2 = PresetValues.TryParse(json2, d);
            Check("Preset: attackCurve + holdPulse + yeni sönüm eğrisi okunur",
                p2.Success && p2.Values.Envelope.AttackCurve == "outBack" && p2.Values.Envelope.Curve == "outCubic" && p2.Values.Envelope.HoldPulse != null && p2.Values.Envelope.HoldPulse.Hz == 6,
                string.Join("; ", p2.Errors));
            string rt = p2.Values.ToJson();
            Check("Preset: yeni alanlar yazılır ve bayt bayt geri okunur", PresetValues.Parse(rt, d).ToJson() == rt && JObject.Parse(rt)["envelope"]["holdPulse"] != null);

            PresetParseResult bad = PresetValues.TryParse("{\"envelope\":{\"holdPulse\":{\"hz\":16,\"depth\":0.4,\"shape\":\"sine\"}}}", d);
            Check("Preset: hz 16 → hata '0,5–15'", !bad.Success && bad.Errors.Any(e => e.Contains("0,5–15")), string.Join("; ", bad.Errors));
            bad = PresetValues.TryParse("{\"envelope\":{\"attackCurve\":\"outQuadd\"}}", d);
            Check("Preset: yanlış eğri adı → öneri 'outQuad'", !bad.Success && bad.Errors.Any(e => e.Contains("Bunu mu demek istediniz: outQuad?")), string.Join("; ", bad.Errors));
            bad = PresetValues.TryParse("{\"envelope\":{\"curve\":\"zipzip\"}}", d);
            Check("Preset: bilinmeyen sönüm eğrisi artık hata (eskiden sessizce exp)", !bad.Success);
            bad = PresetValues.TryParse("{\"envelope\":{\"holdPulse\":{\"hzz\":6}}}", d);
            Check("Preset: holdPulse bilinmeyen alan → 'bunu mu demek istediniz: hz'", !bad.Success && bad.Errors.Any(e => e.Contains("'hz'")), string.Join("; ", bad.Errors));
            bad = PresetValues.TryParse("{\"envelope\":{\"attackCurve\":\"cubic-bezier(2, 0, 1, 1)\"}}", d);
            Check("Preset: cubic-bezier x1=2 → aralık hatası", !bad.Success && bad.Errors.Any(e => e.Contains("0..1")), string.Join("; ", bad.Errors));

            // --- Efekt üst bilgisi: eski + yeni
            string sksl = Resource("shake");
            DescriptorResult pr = EffectDescriptor.Parse(sksl);
            Check("Üst bilgi: yerleşik efektler hâlâ okunur", pr.Success, string.Join("; ", pr.Errors));
            string head = d.ToJson();
            Check("Üst bilgi: dökümde yeni alan yok (varsayılan)", JObject.Parse(head)["envelope"]["attackCurve"] == null);
            string withNew = sksl.Replace("\"curve\"", "\"attackCurve\": \"outBack\", \"holdPulse\": {\"hz\": 4, \"depth\": 0.3, \"shape\": \"square\"}, \"curve\"");
            if (withNew != sksl)
            {
                DescriptorResult pr2 = EffectDescriptor.Parse(withNew);
                Check("Üst bilgi: attackCurve + holdPulse okunur ve dökülür",
                    pr2.Success && pr2.Descriptor.Meta.Envelope.AttackCurve == "outBack" && JObject.Parse(pr2.Descriptor.ToJson())["envelope"]["holdPulse"]["shape"].ToString() == "square",
                    string.Join("; ", pr2.Errors));
            }
            else Check("Üst bilgi: 'curve' alanı bulunamadı (test düzeneği)", false);
            string badHead = sksl.Replace("\"curve\"", "\"holdPulse\": {\"hz\": 99}, \"curve\"");
            DescriptorResult pr3 = EffectDescriptor.Parse(badHead);
            Check("Üst bilgi: hz 99 → hata '0,5–15'", !pr3.Success && pr3.Errors.Any(e => e.Contains("0,5–15")), string.Join("; ", pr3.Errors));
        }

        /// <summary>uEnv = 1,25 (en uç aşma) iken bütün yerleşik efektler küçük karede sonlu ve tamamen siyah olmayan çıktı verir.</summary>
        private static void StepG50Overshoot()
        {
            var env = Env(100, 100, 100, "exp", "cubic-bezier(0, 2, 1, 2)");
            double tPeak = -1;
            for (double t = 0; t < 100; t += 0.05) if (env.Evaluate(t) >= 1.25) { tPeak = t; break; }
            Check("uEnv 1,25 anı bulundu (" + F(tPeak) + " ms)", tPeak >= 0 && env.Evaluate(tPeak) == 1.25);

            int bad = 0;
            var offenders = new List<string>();
            using (var src = GoldenImage(160, 90))
            {
                foreach (var be in BuiltInEffects.LoadAll())
                {
                    string code = be.Code;
                    using (var fx = CompileOrThrow(code))
                    using (var chain = new EffectChain { Fps = 30 })
                    using (var dst = NewBitmap(160, 90))
                    {
                        var inst = Instance(fx, code, 0.0, GoldenSeed, null);
                        inst.Values.Envelope = env.Clone();
                        chain.Items.Add(inst);
                        chain.Render(src, dst, tPeak / 1000.0);
                        byte[] px = ToBytes(dst);
                        bool nonBlack = false;
                        for (int i = 0; i < px.Length; i += 4) if (px[i] != 0 || px[i + 1] != 0 || px[i + 2] != 0) { nonBlack = true; break; }
                        // sonlu: bayt dizisinde NaN olamaz; yine de alfa 0 olan piksel (NaN → 0 şüphesi) saymayız: tamamen şeffaf kare = bozuk
                        bool visible = false;
                        for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { visible = true; break; }
                        if (!nonBlack || !visible) { bad++; offenders.Add(code); }
                    }
                }
            }
            Check("uEnv = 1,25: bütün yerleşik efektler sonlu + siyah olmayan çıktı verir", bad == 0, string.Join(", ", offenders));
        }
    }
}
