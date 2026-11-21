using System;
using System.Collections.Generic;
using System.Text;

namespace MyProject.Effects
{
    /// <summary>
    /// Efekt kategorilerinin TEK kaynağı: kütüphane grup sırası, kategori renkleri ve zaman çizgisi çubukları hep bu listeden beslenir.
    /// Bilinmeyen kategori HATA değildir (kullanıcının kendi efekti bozulmasın): Normalize onu "Genel" sayar.
    /// </summary>
    public static class EffectCategories
    {
        /// <summary>Hiçbir kategoriye uymayan (ya da kategorisi boş) efektlerin kategorisi.</summary>
        public const string General = "Genel";

        /// <summary>Gösterim sırası: kütüphane panelinde gruplar bu sırayla dizilir. "Genel" her zaman sonda.</summary>
        public static readonly IReadOnlyList<string> All = new[] { "Darbe", "Renk", "Bozulma", "Doku", "Çerçeve", "Işık", "Stil", "Doğa", General };

        /// <summary>Ad listede var mı? (büyük/küçük harf ve Türkçe karakter ayrımı yapmaz: "isik" = "Işık").</summary>
        public static bool IsKnown(string category)
        {
            return Find(category) != null;
        }

        /// <summary>
        /// Kategoriyi listedeki yazımına çevirir: "darbe" → "Darbe", "IŞIK" → "Işık".
        /// Bilinmeyen ya da boş ad → "Genel".
        /// </summary>
        public static string Normalize(string category)
        {
            return Find(category) ?? General;
        }

        /// <summary>Listedeki kanonik adı; yoksa null.</summary>
        private static string Find(string category)
        {
            if (string.IsNullOrWhiteSpace(category)) return null;
            string key = Fold(category);
            foreach (string known in All)
                if (Fold(known) == key) return known;
            return null;
        }

        /// <summary>
        /// Karşılaştırma anahtarı: küçük harfe çevir ve Türkçe harfleri ASCII karşılığına indir (ı→i, ş→s, ğ→g, ü→u, ö→o, ç→c).
        /// ToLowerInvariant kullanılır: tr-TR kültüründe "I".ToLower() = "ı" olurdu, sonuç bilgisayarın diline bağlı kalırdı.
        /// </summary>
        private static string Fold(string text)
        {
            var sb = new StringBuilder(text.Trim().Length);
            foreach (char c in text.Trim().Replace('İ', 'i').ToLowerInvariant())
            {
                switch (c)
                {
                    case 'ı': sb.Append('i'); break;
                    case 'ş': sb.Append('s'); break;
                    case 'ğ': sb.Append('g'); break;
                    case 'ü': sb.Append('u'); break;
                    case 'ö': sb.Append('o'); break;
                    case 'ç': sb.Append('c'); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }
    }
}
