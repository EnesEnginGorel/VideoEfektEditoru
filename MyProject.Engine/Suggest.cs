using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>Hata ipuçları ve ortak sayı/metin biçimleri.</summary>
    internal static class Suggest
    {
        /// <summary>Levenshtein uzaklığı ≤ 2 olan en yakın aday; yoksa null.</summary>
        public static string Closest(string input, IEnumerable<string> candidates)
        {
            if (string.IsNullOrEmpty(input)) return null;
            string lowered = input.ToLowerInvariant();
            string best = null;
            int bestDistance = int.MaxValue;
            foreach (string c in candidates)
            {
                int d = Distance(lowered, c.ToLowerInvariant());
                if (d < bestDistance) { best = c; bestDistance = d; }
            }
            // Çok kısa girdilerde (2 harf) her şey "yakın" çıkmasın
            return bestDistance <= 2 && bestDistance < Math.Max(2, input.Length) ? best : null;
        }

        /// <summary>"bunu mu demek istediniz: 'x'?" ya da (aday yoksa) geçerli değerlerin listesi.</summary>
        public static MessageText Hint(string input, IEnumerable<string> valid, MessageText validLabel)
        {
            var list = valid.ToList();
            string near = Closest(input, list);
            if (near != null) return Msg.T("engine.common.didYouMean", "bunu mu demek istediniz: '{0}'?", near);
            if (list.Count == 0) return Msg.T("engine.common.noValidValues", "{0}: (hiç yok)", validLabel);
            return Msg.T("engine.common.validList", "{0}: {1}", validLabel, string.Join(", ", list.Take(15)) + (list.Count > 15 ? ", …" : ""));
        }

        private static int Distance(string a, string b)
        {
            var prev = new int[b.Length + 1];
            var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                }
                var t = prev; prev = cur; cur = t;
            }
            return prev[b.Length];
        }

        // ---- Sayı/metin biçimleri: hep InvariantCulture (Türkçe Windows'ta ondalık virgül tuzağı) ----

        public static string Num(double d)
        {
            return d.ToString("R", CultureInfo.InvariantCulture);
        }

        /// <summary>3200 → "3.200" (tamsayı aritmetiği, kayma yok).</summary>
        public static string Seconds(long ms)
        {
            long abs = Math.Abs(ms);
            return (ms < 0 ? "-" : "") + (abs / 1000).ToString(CultureInfo.InvariantCulture) + "." + (abs % 1000).ToString("000", CultureInfo.InvariantCulture);
        }

        /// <summary>Tam sayıysa tamsayı (20), değilse ondalık (0.85) JSON değeri: "20.0" yerine "20" yazılsın.</summary>
        public static JValue NumToken(double d)
        {
            if (d == Math.Floor(d) && Math.Abs(d) < 1e15) return new JValue((long)d);
            return new JValue(d);
        }

        public static double ToDouble(JToken t)
        {
            return Convert.ToDouble(((JValue)t).Value, CultureInfo.InvariantCulture);
        }

        public static string TokenText(JToken t)
        {
            var v = t as JValue;
            if (v == null) return t.ToString(Newtonsoft.Json.Formatting.None);
            switch (v.Type)
            {
                case JTokenType.Integer: return Convert.ToInt64(v.Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                case JTokenType.Float: return Num(Convert.ToDouble(v.Value, CultureInfo.InvariantCulture));
                default: return Convert.ToString(v.Value, CultureInfo.InvariantCulture);
            }
        }
    }
}
