using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace MyProject.Effects
{
    /// <summary>
    /// Tutma bölümünde isteğe bağlı nabız (titreşim): tutma düz 1 yerine 1 ile 1−Depth arasında gidip gelir.
    /// sine = yumuşak dalga (tepeden başlar, Depth kadar iner); square = yanıp sönme (yarım periyot tam, yarım periyot Depth kadar düşük).
    /// </summary>
    public sealed class PulseSpec
    {
        public const double MinHz = 0.5, MaxHz = 15.0;
        public const double DefaultHz = 6.0, DefaultDepth = 0.5;
        public const string DefaultShape = "sine";
        public static readonly string[] Shapes = { "sine", "square" };

        public double Hz { get; set; } = DefaultHz;
        public double Depth { get; set; } = DefaultDepth;
        public string Shape { get; set; } = DefaultShape;

        public PulseSpec Clone() { return new PulseSpec { Hz = Hz, Depth = Depth, Shape = Shape }; }

        /// <summary>t (saniye, tutmanın başından) anındaki nabız çarpanı: 1 − Depth..1.</summary>
        public double Value(double tSec)
        {
            if (Shape == "square")
            {
                // yanıp sönme: periyodun ilk yarısı tam, ikinci yarısı Depth kadar düşük
                double ph = tSec * Hz;
                ph -= Math.Floor(ph);
                return 1.0 - Depth * (ph >= 0.5 ? 1.0 : 0.0);
            }
            // sine: cos tepeden başlar; (0,5 − 0,5·cos) 0→1→0 salınır, Depth ile ölçeklenir
            return 1.0 - Depth * (0.5 - 0.5 * Math.Cos(2.0 * Math.PI * Hz * tSec));
        }

        /// <summary>Kurallı mı? Değilse Türkçe açıklama (ön ek yok), kurallıysa null.</summary>
        public string Validate()
        {
            MessageText problem = ValidateText();
            return problem == null ? null : problem.Text;
        }

        /// <summary><see cref="Validate"/> ile aynı, çeviri anahtarlı (G87).</summary>
        public MessageText ValidateText()
        {
            // Nyquist: 30 kare/sn'de saniyede 15'ten hızlı nabız görünmez — örnekleme hızının yarısını aşan dalga kareler arasına düşer.
            if (double.IsNaN(Hz) || Hz < MinHz || Hz > MaxHz)
                return Msg.T("engine.pulse.hzIsInvalid", "hz = {0} geçersiz; 0,5–15 Hz aralığında olmalı (30 kare/sn'de 15 Hz'den hızlı nabız kareler arasına düşer, görünmez).", Hz.ToString(CultureInfo.InvariantCulture));
            if (double.IsNaN(Depth) || Depth < 0 || Depth > 1)
                return Msg.T("engine.pulse.depthIsInvalid", "depth = {0} geçersiz; 0–1 aralığında olmalı (0 = nabız yok, 1 = tamamen sönüp yanar).", Depth.ToString(CultureInfo.InvariantCulture));
            if (Array.IndexOf(Shapes, Shape) < 0)
                return Msg.T("engine.pulse.shapeIsInvalid", "shape = '{0}' geçersiz; geçerli değerler: {1}.", Shape, string.Join(", ", Shapes));
            return null;
        }
    }

    /// <summary>
    /// Zarf (envelope): efektin "ne zaman ve ne kadar güçlü" olduğunu söyleyen eğrisi.
    /// Yükseliş (attack) + tutma (hold, isteğe bağlı nabızla) + sönüm (decay). Shader zamanı bilmez; yalnız sonucu (uEnv) çarpar.
    /// Yükseliş ve sönüm AYRI eğrilerdir (Easing kütüphanesi: ~35 hazır ad + cubic-bezier).
    /// </summary>
    public sealed class EnvelopeSpec
    {
        /// <summary>Yükseliş eğrisinin varsayılanı: outQuad = 1−(1−x)² (bugüne kadarki sabit yükseliş).</summary>
        public const string DefaultAttackCurve = "outQuad";
        /// <summary>uEnv'in en çok çıkabileceği değer: aşmalı eğriler (back/elastic) vuruşta en çok %25 "fazla" yapar.</summary>
        public const double MaxValue = 1.25;
        /// <summary>Tutma sonu seviyesinin varsayılanı: 1 = tutma boyunca düz tepe (bugüne kadarki davranış).</summary>
        public const double DefaultHoldEndLevel = 1.0;
        /// <summary>Tutma eğrisinin varsayılanı (yalnız holdEndLevel ≠ 1 iken etkili).</summary>
        public const string DefaultHoldCurve = "linear";

        public int AttackMs { get; set; }
        public int HoldMs { get; set; }
        public int DecayMs { get; set; }
        /// <summary>SÖNÜM eğrisi (eski ad, anlamı değişmedi): "exp" | "linear" | "smooth" | "bounce" | herhangi bir Easing adı | cubic-bezier(...).</summary>
        public string Curve { get; set; } = "exp";
        /// <summary>YÜKSELİŞ eğrisi: herhangi bir Easing adı ya da cubic-bezier(...). Varsayılan outQuad.</summary>
        public string AttackCurve { get; set; } = DefaultAttackCurve;
        /// <summary>Tutmadaki nabız; null = düz tutma.</summary>
        public PulseSpec HoldPulse { get; set; }
        /// <summary>
        /// Tutmanın SONUNDAKİ güç, 0..1,25 (varsayılan 1). Tutma boyunca güç 1'den bu seviyeye HoldCurve ile iner/çıkar;
        /// sönüm bu seviyeden 0'a gider. 1 iken tutma düz tepedir (eski sonuçla bit aynı).
        /// </summary>
        public double HoldEndLevel { get; set; } = DefaultHoldEndLevel;
        /// <summary>Tutmanın 1'den HoldEndLevel'e gidiş eğrisi (herhangi bir Easing adı ya da cubic-bezier). Varsayılan linear.</summary>
        public string HoldCurve { get; set; } = DefaultHoldCurve;

        /// <summary>
        /// C63: efekt toplam totalMs sürsün istenirse tutma süresi = totalMs − attack − decay. Negatif çıkarsa (süre yükseliş+sönümden kısa)
        /// 0 döner: çağıran "durationMs" için hata verir, "untilEnd" için sessizce 0 kullanır. int taşmasına karşı kıstırılır.
        /// </summary>
        public static int HoldToReach(long totalMs, int attackMs, int decayMs)
        {
            long hold = totalMs - attackMs - decayMs;
            if (hold < 0) return 0;
            return hold > int.MaxValue ? int.MaxValue : (int)hold;
        }

        /// <summary>Zarfın toplam süresi (ms); efekt bu süre bitince pasif olur.</summary>
        public int TotalMs { get { return AttackMs + HoldMs + DecayMs; } }

        /// <summary>
        /// t (ms) anındaki zarf değeri, 0..1,25 (aşmalı eğriler 1'i geçebilir).
        /// Eski dört sönüm eğrisi + varsayılan yükseliş + nabızsız tutma için ifadeler BUGÜNKÜYLE AYNEN (bit aynı).
        /// </summary>
        public double Evaluate(double tMs)
        {
            double a = AttackMs, h = HoldMs, d = DecayMs;
            if (tMs < 0 || tMs >= a + h + d) return 0.0;

            double v;
            if (tMs < a)
            {
                // Yükseliş: x 0→1. Varsayılan outQuad = 1−(1−x)² hızlı başlar, tepeye yaklaştıkça yavaşlar (vuruş hissi)
                double x = tMs / a;
                v = AttackCurve == DefaultAttackCurve ? 1.0 - (1.0 - x) * (1.0 - x) : Easing.Progress(AttackCurve, x);
                return Clamp(v);
            }
            // Tutma: tepe değerde kal (nabız varsa 1 ile 1−depth arasında gidip gel)
            if (tMs < a + h)
            {
                // Taban seviye: HoldEndLevel = 1 ise düz 1 (eski ifade), değilse 1'den HoldEndLevel'e HoldCurve ile gider
                double baseLevel = 1.0;
                if (HoldEndLevel != DefaultHoldEndLevel)
                    baseLevel = 1.0 + (HoldEndLevel - 1.0) * Easing.Progress(HoldCurve, (tMs - a) / h);
                if (HoldPulse == null) return baseLevel == 1.0 ? 1.0 : Clamp(baseLevel);
                // nabız tabanın ÜSTÜNE biner: taban × (1−depth..1)
                double pv = HoldPulse.Value((tMs - a) / 1000.0);
                return Clamp(HoldEndLevel != DefaultHoldEndLevel ? baseLevel * pv : pv);
            }

            // Sönüm: u 0→1; tutmanın SON değerinden başlar (nabız ortasında bitse de sıçramaz)
            double u = (tMs - a - h) / d;
            double vEnd = HoldPulse == null ? 1.0 : HoldPulse.Value(h / 1000.0);
            if (HoldEndLevel != DefaultHoldEndLevel) vEnd *= HoldEndLevel;   // sönüm tutmanın son seviyesinden başlar
            if (Easing.IsClassicDecay(Curve) || !Easing.Exists(Curve))
                v = Easing.ClassicDecay(Curve, u);       // eski dört ad (ve bilinmeyen ad = exp): bugünkü ifade
            else
                v = 1.0 - Easing.Progress(Curve, u);     // yeni eğriler: ilerleme 0→1, sönüm 1→0
            if (HoldPulse != null || HoldEndLevel != DefaultHoldEndLevel) v *= vEnd;
            return Clamp(v);
        }

        private static double Clamp(double v)
        {
            if (v < 0.0) return 0.0;
            if (v > MaxValue) return MaxValue;
            return v;
        }

        public EnvelopeSpec Clone()
        {
            return new EnvelopeSpec
            {
                AttackMs = AttackMs, HoldMs = HoldMs, DecayMs = DecayMs, Curve = Curve,
                AttackCurve = AttackCurve, HoldPulse = HoldPulse == null ? null : HoldPulse.Clone(),
                HoldEndLevel = HoldEndLevel, HoldCurve = HoldCurve
            };
        }

        // ---------------------------------------------------------------- JSON (efekt üst bilgisi, preset, proje öğesi: üçü de aynı biçim)

        /// <summary>
        /// Zarf JSON'una YENİ alanları ekler — yalnız varsayılandan farklıysa (eski belge aç-kaydet = bayt bayt aynı).
        /// </summary>
        public void WriteExtras(JObject envelopeObject)
        {
            if (AttackCurve != DefaultAttackCurve) envelopeObject["attackCurve"] = AttackCurve;
            if (HoldEndLevel != DefaultHoldEndLevel) envelopeObject["holdEndLevel"] = HoldEndLevel;
            if (HoldCurve != DefaultHoldCurve) envelopeObject["holdCurve"] = HoldCurve;
            if (HoldPulse != null)
                envelopeObject["holdPulse"] = new JObject
                {
                    ["hz"] = HoldPulse.Hz,
                    ["depth"] = HoldPulse.Depth,
                    ["shape"] = HoldPulse.Shape
                };
        }

        /// <summary>Eğri adı geçerliyse null, değilse Türkçe hata ("bunu mu demek istediniz" dahil).</summary>
        public static string CheckCurve(string name)
        {
            MessageText problem = Easing.Problem(name);
            return problem == null ? null : problem.Text;
        }

        /// <summary>JSON'daki attackCurve + holdPulse'ı okur. prefix: hata ön eki ("Preset: envelope.", "Üst bilgi: envelope." ...). Hata varsa errors'a ekler.</summary>
        public static void ReadExtras(JObject eo, EnvelopeSpec env, string prefix, List<string> errors)
        {
            JToken ac = eo["attackCurve"];
            if (ac != null && ac.Type != JTokenType.Null)
            {
                if (ac.Type != JTokenType.String) errors.Add(prefix + "attackCurve metin olmalı (ör. \"outQuad\" ya da \"cubic-bezier(0.25, 0.1, 0.25, 1)\").");
                else
                {
                    string err = CheckCurve(ac.Value<string>());
                    if (err != null) errors.Add(prefix + "attackCurve: " + err);
                    else env.AttackCurve = ac.Value<string>();
                }
            }

            JToken hl = eo["holdEndLevel"];
            if (hl != null && hl.Type != JTokenType.Null)
            {
                if (hl.Type != JTokenType.Integer && hl.Type != JTokenType.Float) errors.Add(prefix + "holdEndLevel sayı olmalı (0–1,25; 1 = tutma düz).");
                else
                {
                    double lv = hl.Value<double>();
                    if (double.IsNaN(lv) || lv < 0.0 || lv > MaxValue)
                        errors.Add(prefix + "holdEndLevel = " + lv.ToString(CultureInfo.InvariantCulture) + " geçersiz; 0–1,25 aralığında olmalı (1 = tutma düz, 0 = tutma sonunda sıfıra iner).");
                    else env.HoldEndLevel = lv;
                }
            }
            JToken hc = eo["holdCurve"];
            if (hc != null && hc.Type != JTokenType.Null)
            {
                if (hc.Type != JTokenType.String) errors.Add(prefix + "holdCurve metin olmalı (ör. \"linear\", \"outQuad\" ya da \"cubic-bezier(0.25, 0.1, 0.25, 1)\").");
                else
                {
                    string err = CheckCurve(hc.Value<string>());
                    if (err != null) errors.Add(prefix + "holdCurve: " + err);
                    else env.HoldCurve = hc.Value<string>();
                }
            }

            JToken hp = eo["holdPulse"];
            if (hp != null && hp.Type != JTokenType.Null)
            {
                var po = hp as JObject;
                if (po == null) { errors.Add(prefix + "holdPulse bir nesne olmalı: { \"hz\": 6, \"depth\": 0.4, \"shape\": \"sine\" }"); return; }
                var pulse = new PulseSpec();
                int before = errors.Count;
                foreach (JProperty prop in po.Properties())
                {
                    switch (prop.Name)
                    {
                        case "hz":
                        case "depth":
                            if (prop.Value.Type != JTokenType.Integer && prop.Value.Type != JTokenType.Float)
                                errors.Add(prefix + "holdPulse." + prop.Name + " sayı olmalı, bulunan: " + prop.Value.ToString(Newtonsoft.Json.Formatting.None) + ".");
                            else if (prop.Name == "hz") pulse.Hz = prop.Value.Value<double>();
                            else pulse.Depth = prop.Value.Value<double>();
                            break;
                        case "shape":
                            if (prop.Value.Type != JTokenType.String) errors.Add(prefix + "holdPulse.shape metin olmalı (sine ya da square).");
                            else pulse.Shape = prop.Value.Value<string>();
                            break;
                        default:
                            string guess = TextHelp.Closest(prop.Name, new[] { "hz", "depth", "shape" });
                            errors.Add(prefix + "holdPulse." + prop.Name + " bilinmiyor" + (guess != null ? " — bunu mu demek istediniz: '" + guess + "'?" : "") + " (geçerli: hz, depth, shape).");
                            break;
                    }
                }
                if (errors.Count == before)
                {
                    string err = pulse.Validate();
                    if (err != null) errors.Add(prefix + "holdPulse." + err);
                    else env.HoldPulse = pulse;
                }
            }
        }
    }
}
