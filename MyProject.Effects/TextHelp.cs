using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MyProject.Effects
{
    /// <summary>Hata mesajları için küçük yardımcılar ("bunu mu demek istediniz" önerisi, güvenli sayı yazımı).</summary>
    internal static class TextHelp
    {
        /// <summary>Sayıyı ondalık NOKTA ile yazar (Türkçe Windows'ta virgül olmasın diye).</summary>
        public static string Num(double v)
        {
            return v.ToString("0.###############", CultureInfo.InvariantCulture);
        }


        /// <summary>Düzenleme uzaklığı: bir kelimeyi diğerine çevirmek için en az kaç harf ekleme/silme/değiştirme gerekir.</summary>
        public static int Levenshtein(string a, string b)
        {
            int[,] d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                }
            }
            return d[a.Length, b.Length];
        }

        /// <summary>Adaylar arasında verilen ada en yakın olanı (uzaklık ≤ 2) döndürür; yoksa null.</summary>
        public static string Closest(string name, IEnumerable<string> candidates)
        {
            string best = null;
            int bestDist = 3;
            string lower = name.ToLowerInvariant();
            foreach (string c in candidates)
            {
                int dist = Levenshtein(lower, c.ToLowerInvariant());
                if (dist < bestDist) { bestDist = dist; best = c; }
            }
            return best;
        }

        public static readonly Regex HexColor = new Regex("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

        /// <summary>"#RRGGBB" → 0..1 aralığında [r,g,b].</summary>
        public static float[] HexToRgb01(string hex)
        {
            int r = int.Parse(hex.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int g = int.Parse(hex.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int b = int.Parse(hex.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return new float[] { r / 255f, g / 255f, b / 255f };
        }
    }
}
