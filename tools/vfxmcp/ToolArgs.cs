using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace VfxMcp
{
    /// <summary>Araç çağrısını durduran hata: makinece okunur {code, message, hint, path} olarak LLM'e döner.</summary>
    internal sealed class ToolException : Exception
    {
        public EngineError Error { get; private set; }
        public ToolException(string code, string message, string hint, string path) : base(message)
        {
            Error = new EngineError(code, message, hint, path);
        }
    }

    /// <summary>
    /// Bir araç çağrısının argümanları. Bilinmeyen alan, eksik zorunlu alan ve yanlış tür burada yakalanır
    /// ("bunu mu demek istediniz" ipucuyla): LLM şemayı yanlış okursa ne düzelteceğini hatadan öğrenir.
    /// </summary>
    internal sealed class ToolArgs
    {
        private readonly JObject _args;

        public ToolArgs(JObject args, JObject inputSchema)
        {
            _args = args ?? new JObject();
            var props = inputSchema["properties"] as JObject ?? new JObject();
            var names = props.Properties().Select(p => p.Name).ToList();
            foreach (JProperty p in _args.Properties())
            {
                if (names.Contains(p.Name)) continue;
                string near = Closest(p.Name, names);
                throw new ToolException(ErrorCodes.UnknownArg, "Bilinmeyen argüman: '" + p.Name + "'.",
                    near != null ? "bunu mu demek istediniz: '" + near + "'?" : "geçerli argümanlar: " + (names.Count == 0 ? "(yok)" : string.Join(", ", names)),
                    p.Name);
            }
            var required = inputSchema["required"] as JArray;
            if (required != null)
                foreach (JToken r in required)
                    if (_args[(string)r] == null || _args[(string)r].Type == JTokenType.Null)
                        throw new ToolException(ErrorCodes.MissingArg, "Zorunlu argüman eksik: '" + (string)r + "'.",
                            "aracın şemasına bakın (tools/list)", (string)r);
        }

        public JToken Raw(string name)
        {
            JToken t = _args[name];
            return t == null || t.Type == JTokenType.Null ? null : t;
        }

        public string String(string name)
        {
            JToken t = Raw(name);
            if (t == null) return null;
            if (t.Type != JTokenType.String) throw new ToolException(ErrorCodes.BadType, "'" + name + "' metin olmalı.", null, name);
            return (string)t;
        }

        public bool Bool(string name, bool fallback)
        {
            JToken t = Raw(name);
            if (t == null) return fallback;
            if (t.Type != JTokenType.Boolean) throw new ToolException(ErrorCodes.BadType, "'" + name + "' true ya da false olmalı.", null, name);
            return (bool)t;
        }

        /// <summary>Tamsayı (JSON'da 500 ya da 500.0); min..max dışı OUT_OF_RANGE.</summary>
        public long? Long(string name, long min, long max)
        {
            JToken t = Raw(name);
            if (t == null) return null;
            long v;
            if (t.Type == JTokenType.Integer) v = (long)t;
            else if (t.Type == JTokenType.Float && Math.Abs((double)t - Math.Round((double)t)) < 1e-9) v = (long)Math.Round((double)t);
            else throw new ToolException(ErrorCodes.BadType, "'" + name + "' tamsayı olmalı, verilen: " + t.ToString(Newtonsoft.Json.Formatting.None) + ".", "örn. 500", name);
            if (v < min || v > max)
                throw new ToolException(ErrorCodes.OutOfRange, "'" + name + "' = " + v + " aralık dışında.", "geçerli aralık " + min + ".." + max, name);
            return v;
        }

        /// <summary>Ondalıklı sayı (JSON'da 0.3 ya da 1); min..max dışı OUT_OF_RANGE.</summary>
        public double? Double(string name, double min, double max)
        {
            JToken t = Raw(name);
            if (t == null) return null;
            if (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)
                throw new ToolException(ErrorCodes.BadType, "'" + name + "' sayı olmalı, verilen: " + t.ToString(Newtonsoft.Json.Formatting.None) + ".", "örn. 0.3", name);
            double v = (double)t;
            if (double.IsNaN(v) || v < min || v > max)
                throw new ToolException(ErrorCodes.OutOfRange, "'" + name + "' = " + v.ToString(System.Globalization.CultureInfo.InvariantCulture) + " aralık dışında.",
                    "geçerli aralık " + min.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".." + max.ToString(System.Globalization.CultureInfo.InvariantCulture), name);
            return v;
        }

        /// <summary>Tamsayı dizisi (örn. [3000, 18300]); yoksa null. Her öğe min..max içinde olmalı.</summary>
        public List<long> LongList(string name, long min, long max)
        {
            JToken t = Raw(name);
            if (t == null) return null;
            var arr = t as JArray;
            if (arr == null) throw new ToolException(ErrorCodes.BadType, "'" + name + "' tamsayı dizisi olmalı.", "örn. [3000, 18300, 23000]", name);
            var list = new List<long>();
            for (int i = 0; i < arr.Count; i++)
            {
                JToken e = arr[i];
                long v;
                if (e.Type == JTokenType.Integer) v = (long)e;
                else if (e.Type == JTokenType.Float && Math.Abs((double)e - Math.Round((double)e)) < 1e-9) v = (long)Math.Round((double)e);
                else throw new ToolException(ErrorCodes.BadType, "'" + name + "[" + i + "]' tamsayı olmalı, verilen: " + e.ToString(Newtonsoft.Json.Formatting.None) + ".", "örn. 3000", name + "[" + i + "]");
                if (v < min || v > max)
                    throw new ToolException(ErrorCodes.OutOfRange, "'" + name + "[" + i + "]' = " + v + " aralık dışında.", "geçerli aralık " + min + ".." + max, name + "[" + i + "]");
                list.Add(v);
            }
            return list;
        }

        // ---------------------------------------------------------------- Yol denetimleri

        /// <summary>
        /// Tam yol ister: sunucunun çalışma klasörü LLM'inkinden farklıdır, göreli yol yanlış yere yazabilir.
        /// extension verilirse dosya o uzantıda olmalı (sunucu yalnız kendi türündeki dosyalara yazar).
        /// </summary>
        public string Path(string name, string extension, string example)
        {
            string p = String(name);
            if (p == null) return null;
            if (p.Trim().Length == 0) throw new ToolException(ErrorCodes.InvalidValue, "'" + name + "' boş olamaz.", "örn. " + example, name);
            // Tam yol = "C:\..." ya da ağ yolu "\\sunucu\..."; "C:dosya" ve "\dosya" çalışma klasörüne göre çözülür, kabul edilmez
            bool drive = p.Length >= 3 && char.IsLetter(p[0]) && p[1] == ':' && (p[2] == '\\' || p[2] == '/');
            bool unc = p.StartsWith("\\\\", StringComparison.Ordinal);
            if (!drive && !unc)
                throw new ToolException(ErrorCodes.InvalidValue, "'" + name + "' tam yol olmalı (sürücü harfiyle), verilen: '" + p + "'.",
                    "örn. " + example + " (sunucunun çalışma klasörü sizinkinden farklıdır)", name);
            string full;
            try { full = System.IO.Path.GetFullPath(p); }
            catch (Exception ex) { throw new ToolException(ErrorCodes.InvalidValue, "'" + name + "' geçerli bir yol değil: " + ex.Message, "örn. " + example, name); }
            if (extension != null && !string.Equals(System.IO.Path.GetExtension(full), extension, StringComparison.OrdinalIgnoreCase))
                throw new ToolException(ErrorCodes.InvalidValue, "'" + name + "' " + extension + " uzantılı olmalı, verilen: '" + System.IO.Path.GetFileName(full) + "'.",
                    "örn. " + example, name);
            return full;
        }

        public string ExistingFile(string name, string extension, string example)
        {
            string full = Path(name, extension, example);
            if (full != null && !File.Exists(full))
                throw new ToolException(ErrorCodes.NotFound, "Dosya bulunamadı: " + full, "yolu kontrol edin", name);
            return full;
        }

        public string ExistingDirectory(string name, string example)
        {
            string full = Path(name, null, example);
            if (full != null && !Directory.Exists(full))
                throw new ToolException(ErrorCodes.NotFound, "Klasör bulunamadı: " + full, "yolu kontrol edin", name);
            return full;
        }

        // ---------------------------------------------------------------- Öneri

        /// <summary>Levenshtein uzaklığı ≤ 2 olan en yakın aday (Engine'deki Suggest.Closest'in kopyası; o internal).</summary>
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
            return bestDistance <= 2 && bestDistance < Math.Max(2, input.Length) ? best : null;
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
    }
}
