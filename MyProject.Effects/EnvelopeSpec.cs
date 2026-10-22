using System;

namespace MyProject.Effects
{
    /// <summary>
    /// Zarf (envelope): efektin "ne zaman ve ne kadar güçlü" olduğunu söyleyen 0..1 eğrisi.
    /// Yükseliş (attack) + tutma (hold) + sönüm (decay). Shader zamanı bilmez; yalnız sonucu (uEnv) çarpar.
    /// </summary>
    public sealed class EnvelopeSpec
    {
        public int AttackMs { get; set; }
        public int HoldMs { get; set; }
        public int DecayMs { get; set; }
        /// <summary>"exp" | "linear" | "smooth" | "bounce". Bilinmeyen değer "exp" gibi davranır.</summary>
        public string Curve { get; set; } = "exp";

        /// <summary>Zarfın toplam süresi (ms); efekt bu süre bitince pasif olur.</summary>
        public int TotalMs { get { return AttackMs + HoldMs + DecayMs; } }

        // exp sönümü x=1'de tam 0 olsun diye: E(x) = (e^(-ln100·x) - 0.01) / 0.99
        // x=0 → 1, x=1 → 0; arada hızlı düşüp uzun bir kuyruk bırakır (darbe hissi).
        private static readonly double Ln100 = Math.Log(100.0);

        private static double Exp(double x)
        {
            return (Math.Exp(-Ln100 * x) - 0.01) / 0.99;
        }

        /// <summary>t (ms) anındaki zarf değeri, 0..1.</summary>
        public double Evaluate(double tMs)
        {
            double a = AttackMs, h = HoldMs, d = DecayMs;
            if (tMs < 0 || tMs >= a + h + d) return 0.0;

            // Yükseliş: 1-(1-x)^2 — hızlı başlar, tepeye yaklaştıkça yavaşlar ("ease-out", vuruş hissi)
            if (tMs < a)
            {
                double x = tMs / a;
                return 1.0 - (1.0 - x) * (1.0 - x);
            }
            // Tutma: tepe değerde kal
            if (tMs < a + h) return 1.0;

            // Sönüm: x 0→1
            double u = (tMs - a - h) / d;
            switch (Curve)
            {
                case "linear": return 1.0 - u;                              // düz iniş
                case "smooth": return 1.0 - u * u * (3.0 - 2.0 * u);         // yumuşak başla, yumuşak bit (smoothstep)
                case "bounce": return Exp(u) * Math.Abs(Math.Cos(3.0 * Math.PI * u)); // sönerken iki kez seker
                default: return Exp(u);
            }
        }

        public EnvelopeSpec Clone()
        {
            return new EnvelopeSpec { AttackMs = AttackMs, HoldMs = HoldMs, DecayMs = DecayMs, Curve = Curve };
        }
    }
}
