// Kaynak: https://github.com/gre/bezier-easing, MIT (docs\LISANSLAR.md)
using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MyProject.Effects
{
    /// <summary>
    /// CSS tarzı özel eğri: cubic-bezier(x1, y1, x2, y2). Eğri (0,0) noktasından (1,1) noktasına gider;
    /// (x1,y1) ve (x2,y2) iki "tutamak"tır — eğri tutamaklara doğru çekilir, onlardan geçmez.
    /// x zaman, y ilerlemedir. y 0..1 dışına çıkabilir (y1 &lt; 0 → geri kaçıp ileri atar; y &gt; 1 → hedefi aşar).
    /// Belirlenimli: sabit yineleme sayısı, rastgelelik yok.
    /// </summary>
    public sealed class CubicBezier
    {
        private const int NewtonIterations = 4;        // Newton–Raphson adımı (eğim yeterliyse)
        private const double NewtonMinSlope = 0.001;
        private const double SubdivisionPrecision = 0.0000001;
        private const int SubdivisionMaxIterations = 10;
        private const int SplineTableSize = 11;        // x ekseninde 0,1 aralıklı örnek tablosu
        private const double SampleStepSize = 1.0 / (SplineTableSize - 1);

        public double X1 { get; private set; }
        public double Y1 { get; private set; }
        public double X2 { get; private set; }
        public double Y2 { get; private set; }

        private readonly double[] _samples = new double[SplineTableSize];

        private static readonly Regex Pattern = new Regex(
            @"^\s*cubic-bezier\(\s*([^,()\s]+)\s*,\s*([^,()\s]+)\s*,\s*([^,()\s]+)\s*,\s*([^,()\s]+)\s*\)\s*$",
            RegexOptions.CultureInvariant);

        // Aynı metin her karede yeniden ayrıştırılmasın; render iş parçacığı ile UI aynı anda çağırabilir → eş zamanlı sözlük.
        private static readonly ConcurrentDictionary<string, CubicBezier> Cache = new ConcurrentDictionary<string, CubicBezier>(StringComparer.Ordinal);

        public CubicBezier(double x1, double y1, double x2, double y2)
        {
            X1 = x1; Y1 = y1; X2 = x2; Y2 = y2;
            if (x1 != y1 || x2 != y2)
                for (int i = 0; i < SplineTableSize; i++) _samples[i] = Calc(i * SampleStepSize, x1, x2);
        }

        /// <summary>Metin "cubic-bezier(...)" ise önbellekli eğriyi döndürür; geçersizse null ve error dolu.</summary>
        public static CubicBezier TryGet(string text, out string error)
        {
            MessageText why;
            CubicBezier result = TryParse(text, out why);
            error = why == null ? null : why.Text;
            return result;
        }

        /// <summary>TryGet'in çeviri anahtarlı hatası olanı.</summary>
        public static CubicBezier TryParse(string text, out MessageText error)
        {
            error = null;
            if (text == null || !text.TrimStart().StartsWith("cubic-bezier", StringComparison.Ordinal))
            {
                error = Msg.T("engine.curve.notBezier", "cubic-bezier(x1, y1, x2, y2) biçiminde değil");
                return null;
            }
            CubicBezier cached;
            if (Cache.TryGetValue(text, out cached)) return cached;

            Match m = Pattern.Match(text);
            if (!m.Success)
            {
                error = Msg.T("engine.curve.couldNotParse", "'{0}' çözümlenemedi; yazım: cubic-bezier(0.25, 0.1, 0.25, 1)", text);
                return null;
            }
            var v = new double[4];
            for (int i = 0; i < 4; i++)
            {
                if (!double.TryParse(m.Groups[i + 1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) ||
                    double.IsNaN(v[i]) || double.IsInfinity(v[i]))
                {
                    error = Msg.T("engine.curve.notANumber", "'{0}': '{1}' bir sayı değil (ondalık için nokta kullanın: 0.25)", text, m.Groups[i + 1].Value);
                    return null;
                }
            }
            if (v[0] < 0 || v[0] > 1 || v[2] < 0 || v[2] > 1)
            {
                error = Msg.T("engine.curve.xOutOfRange", "'{0}': x1 ve x2 (1. ve 3. sayı) 0..1 aralığında olmalı (zaman geri gidemez); verilen x1={1}, x2={2}",
                        text, v[0].ToString(CultureInfo.InvariantCulture), v[2].ToString(CultureInfo.InvariantCulture));
                return null;
            }
            if (v[1] < -1 || v[1] > 2 || v[3] < -1 || v[3] > 2)
            {
                error = Msg.T("engine.curve.yOutOfRange", "'{0}': y1 ve y2 (2. ve 4. sayı) -1..2 aralığında olmalı; verilen y1={1}, y2={2}",
                        text, v[1].ToString(CultureInfo.InvariantCulture), v[3].ToString(CultureInfo.InvariantCulture));
                return null;
            }
            var bez = new CubicBezier(v[0], v[1], v[2], v[3]);
            if (Cache.Count > 4096) Cache.Clear();   // sürükleme sırasında sınırsız büyümesin
            Cache[text] = bez;
            return bez;
        }

        /// <summary>CSS yazımı (InvariantCulture): cubic-bezier(0.25, 0.1, 0.25, 1).</summary>
        public static string Format(double x1, double y1, double x2, double y2)
        {
            Func<double, string> f = d => Math.Round(d, 3).ToString("0.###", CultureInfo.InvariantCulture);
            return "cubic-bezier(" + f(x1) + ", " + f(y1) + ", " + f(x2) + ", " + f(y2) + ")";
        }

        /// <summary>Zaman u (0..1) → ilerleme. Önce x(t)=u olan t bulunur, sonra y(t) okunur.</summary>
        public double Solve(double u)
        {
            if (X1 == Y1 && X2 == Y2) return u;   // (0,0,1,1)-benzeri: doğrusal
            if (u <= 0) return 0.0;
            if (u >= 1) return 1.0;
            return Calc(TForX(u), Y1, Y2);
        }

        // Bezier polinomu: B(t) = 3(1-t)²t·p1 + 3(1-t)t²·p2 + t³  (uçlar 0 ve 1 sabit)
        private static double A(double a1, double a2) { return 1.0 - 3.0 * a2 + 3.0 * a1; }
        private static double B(double a1, double a2) { return 3.0 * a2 - 6.0 * a1; }
        private static double C(double a1) { return 3.0 * a1; }
        private static double Calc(double t, double a1, double a2) { return ((A(a1, a2) * t + B(a1, a2)) * t + C(a1)) * t; }
        private static double Slope(double t, double a1, double a2) { return 3.0 * A(a1, a2) * t * t + 2.0 * B(a1, a2) * t + C(a1); }

        private double TForX(double x)
        {
            // 1) Örnek tablosunda x'in düştüğü aralığı bul, aralıkta doğrusal tahmin yap
            double intervalStart = 0.0;
            int current = 1, last = SplineTableSize - 1;
            for (; current != last && _samples[current] <= x; current++) intervalStart += SampleStepSize;
            current--;
            double dist = (x - _samples[current]) / (_samples[current + 1] - _samples[current]);
            double guess = intervalStart + dist * SampleStepSize;

            // 2) Eğim yeterliyse Newton (hızlı), çok düzse ikiye bölme (güvenli), tamamen düzse tahmin
            double slope = Slope(guess, X1, X2);
            if (slope >= NewtonMinSlope)
            {
                for (int i = 0; i < NewtonIterations; i++)
                {
                    double s = Slope(guess, X1, X2);
                    if (s == 0.0) return guess;
                    guess -= (Calc(guess, X1, X2) - x) / s;
                }
                return guess;
            }
            if (slope == 0.0) return guess;
            return BinarySubdivide(x, intervalStart, intervalStart + SampleStepSize);
        }

        private double BinarySubdivide(double x, double a, double b)
        {
            double cx, ct;
            int i = 0;
            do
            {
                ct = a + (b - a) / 2.0;
                cx = Calc(ct, X1, X2) - x;
                if (cx > 0.0) b = ct; else a = ct;
            } while (Math.Abs(cx) > SubdivisionPrecision && ++i < SubdivisionMaxIterations);
            return ct;
        }
    }
}
