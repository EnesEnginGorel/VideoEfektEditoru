using System;
using System.Globalization;

namespace MyProject.Engine.Keying
{
    /// <summary>
    /// Bir karenin "zemin rengi" tahmini. Color #RRGGBB; Coverage = kenar şeridinin bu renkte (ve çok yakınında) olan oranı, 0–1;
    /// Confidence = 0–1 güven (kapsama yükseldikçe artar); Warning dolu ise tahmin güvenilmez.
    /// </summary>
    public sealed class KeyColorEstimate
    {
        public string Color { get; set; }
        public int R { get; set; }
        public int G { get; set; }
        public int B { get; set; }
        public double Coverage { get; set; }
        public double Confidence { get; set; }
        /// <summary>Kapsama eşiğin altındaysa Türkçe uyarı, değilse null.</summary>
        public string Warning { get; set; }
        public bool LowConfidence { get { return Warning != null; } }
    }

    /// <summary>
    /// "Otomatik" anahtar rengi: kare kenarlarındaki ince şeritte EN SIK görülen rengi bulur. Zemin (yeşil perde, siyah fon, beyaz kâğıt…)
    /// neredeyse hep karenin kenarına dayanır; nesne ise ortadadır. Belirlenimli: aynı kare = aynı sonuç, rastgelelik yok.
    ///
    /// Yöntem:
    ///   1) Şerit = her kenardan, karenin KISA kenarının %6'sı kalınlığında.
    ///   2) Renkler 5 bit/kanal kovalara (32×32×32) sayılır: birbirine çok yakın renkler (gürültü, sıkıştırma) aynı kovaya düşer.
    ///   3) En kalabalık kova bulunur (eşitlikte küçük kova dizini kazanır).
    ///   4) Renk = o kova + komşu 26 kovanın GERÇEK piksel renklerinin ortalaması (sayıyla ağırlıklı): kova sınırına denk gelen
    ///      gürültülü zeminde de doğru renk çıkar.
    /// </summary>
    public static class KeyColorEstimator
    {
        public const double EdgeFraction = 0.06;
        public const double LowCoverage = 0.35;
        private const int Buckets = 32 * 32 * 32;

        public static KeyColorEstimate Estimate(byte[] bgra, int w, int h, int stride)
        {
            if (bgra == null) throw new ArgumentNullException("bgra");
            if (w < 1 || h < 1) throw new ArgumentException("Kare boyutu pozitif olmalı: " + w + "x" + h + ".");
            if (stride < w * 4) throw new ArgumentException("stride (" + stride + ") en az genişlik × 4 (" + (w * 4) + ") olmalı.");
            if (bgra.Length < (long)stride * (h - 1) + (long)w * 4) throw new ArgumentException("bgra çok kısa: " + w + "x" + h + " için en az " + ((long)stride * (h - 1) + (long)w * 4) + " bayt gerekir, verilen " + bgra.Length + ".");

            int strip = Math.Max(1, (int)Math.Round(Math.Min(w, h) * EdgeFraction));
            var count = new int[Buckets];
            var sumR = new long[Buckets];
            var sumG = new long[Buckets];
            var sumB = new long[Buckets];
            long total = 0;

            for (int y = 0; y < h; y++)
            {
                bool rowIsEdge = y < strip || y >= h - strip;
                int rowStart = y * stride;
                for (int x = 0; x < w; x++)
                {
                    // Satır kenar şeridindeyse tüm satır, değilse yalnız sol/sağ şerit
                    if (!rowIsEdge && x >= strip && x < w - strip) { x = w - strip - 1; continue; }
                    int i = rowStart + x * 4;
                    int a = bgra[i + 3];
                    if (a < 128) continue;   // saydam piksel zemin sayılmaz
                    int b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
                    if (a < 255) { r = Math.Min(255, r * 255 / a); g = Math.Min(255, g * 255 / a); b = Math.Min(255, b * 255 / a); }   // premultiplied'ı aç
                    int k = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);
                    count[k]++; sumR[k] += r; sumG[k] += g; sumB[k] += b;
                    total++;
                }
            }

            var est = new KeyColorEstimate();
            if (total == 0)
            {
                est.Color = "#000000";
                est.Warning = "Kenarda baskın bir zemin rengi yok: kare kenarı tamamen saydam ya da boş. Anahtar rengini damlalıkla ya da renk kutusuyla elle seçin.";
                return est;
            }

            int best = 0;
            for (int k = 1; k < Buckets; k++) if (count[k] > count[best]) best = k;   // strict '>' : eşitlikte küçük dizin kalır

            long n = 0, r2 = 0, g2 = 0, b2 = 0;
            int br = best >> 10, bg = (best >> 5) & 31, bb = best & 31;
            for (int dr = -1; dr <= 1; dr++)
                for (int dg = -1; dg <= 1; dg++)
                    for (int db = -1; db <= 1; db++)
                    {
                        int rr = br + dr, gg = bg + dg, bk = bb + db;
                        if (rr < 0 || rr > 31 || gg < 0 || gg > 31 || bk < 0 || bk > 31) continue;
                        int k = (rr << 10) | (gg << 5) | bk;
                        n += count[k]; r2 += sumR[k]; g2 += sumG[k]; b2 += sumB[k];
                    }
            est.R = (int)((r2 + n / 2) / n);
            est.G = (int)((g2 + n / 2) / n);
            est.B = (int)((b2 + n / 2) / n);
            est.Color = "#" + est.R.ToString("X2", CultureInfo.InvariantCulture) + est.G.ToString("X2", CultureInfo.InvariantCulture) + est.B.ToString("X2", CultureInfo.InvariantCulture);
            est.Coverage = n / (double)total;
            est.Confidence = Math.Min(1.0, est.Coverage / 0.7);
            if (est.Coverage < LowCoverage)
                est.Warning = "Kenarda baskın bir zemin rengi yok (en sık renk kenarın yalnız %" + ((int)Math.Round(est.Coverage * 100)).ToString(CultureInfo.InvariantCulture)
                    + "'inde): zemin tek renk değil ya da nesne kenara dayanıyor. Anahtar rengini damlalıkla zemine tıklayarak seçin.";
            return est;
        }
    }
}
