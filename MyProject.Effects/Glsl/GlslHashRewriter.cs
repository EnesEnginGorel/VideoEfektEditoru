using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MyProject.Effects.Glsl
{
    /// <summary>
    /// G78-b: SkSL'de işaretsiz tamsayı ve bit işleci olmadığından uint / PCG / Murmur türü hash fonksiyonlarını float hash ile değiştirir.
    /// Metin düzeyinde ve SATIR SAYISINI koruyarak çalışır (önişlemciden sonra, döngü yeniden yazıcısından önce):
    ///  - float/vec2/vec3/vec4 döndüren hash: imza aynı kalır, gövde hash12/hash31 çağrısı olur (sonuç [0,1); vektörde her bileşen farklı kaydırmalı).
    ///  - yalnız bu hash'lerin kullandığı uint yardımcıları (ve uint sabitleri) kaldırılır.
    ///  - uint parametreli hash'i çağıran yerdeki uint(...) / uvecN(...) kurucuları float(...) / vecN(...) olur.
    /// Hash dışı uint aritmetiği (görüntü mantığı) olduğu gibi bırakılır: dönüştürücünün UINT uyarısı görünür.
    /// </summary>
    internal static class GlslHashRewriter
    {
        /// <summary>Eklenen çağrıların geçici adı: girdinin kendi 'hash12'si yeniden adlandırılsa da bunlar hazır yardımcıya gider (dönüştürücü geri çevirir).</summary>
        public const string Hash2 = "skHash2_", Hash3 = "skHash3_";

        private static readonly Regex HashName = new Regex("hash|rand|pcg|murmur|scramble|xxhash|wang", RegexOptions.IgnoreCase);
        private static readonly Regex HashInBody = new Regex("^(.*(hash|pcg|murmur|scramble|xxhash|wang).*)$", RegexOptions.IgnoreCase);

        private static readonly HashSet<string> UintTypes = new HashSet<string> { "uint", "uvec2", "uvec3", "uvec4" };
        private static readonly HashSet<string> BitOps = new HashSet<string> { "<<", ">>", "^", "&", "|", "<<=", ">>=", "^=", "&=", "|=" };

        // parametre tipi → bileşen sayısı
        private static readonly Dictionary<string, int> Arity = new Dictionary<string, int>
        {
            { "float", 1 }, { "int", 1 }, { "uint", 1 },
            { "vec2", 2 }, { "ivec2", 2 }, { "uvec2", 2 },
            { "vec3", 3 }, { "ivec3", 3 }, { "uvec3", 3 },
            { "vec4", 4 }, { "ivec4", 4 }, { "uvec4", 4 }
        };

        private static readonly Dictionary<string, string> FloatType = new Dictionary<string, string>
        {
            { "uint", "float" }, { "uvec2", "vec2" }, { "uvec3", "vec3" }, { "uvec4", "vec4" }
        };

        private sealed class Param
        {
            public string Type, Name;
            public int TypeAt;                 // jeton konumu (_ci)
        }

        private sealed class Function
        {
            public string ReturnType, Name;
            public int Start, NameAt, Open, Close;   // _ci konumları: dönüş tipi, ad, '{', '}'
            public List<Param> Params = new List<Param>();
            public bool HasOut;
        }

        public static string Process(string source, Action<int, string, string, string> warn)
        {
            if (!Regex.IsMatch(source, @"\b(uint|uvec[234]|floatBitsToUint)\b|<<|>>|\^|&(?!&)|\|(?!\|)")) return source;

            List<GlslToken> t = GlslLexer.Tokenize(source);
            var ci = new List<int>();
            for (int i = 0; i < t.Count; i++)
                if (t[i].IsCode && t[i].Kind != GlslTokenKind.Preprocessor) ci.Add(i);
            Func<int, string> c = k => k >= 0 && k < ci.Count ? t[ci[k]].Text : "";
            Func<int, int> match = k =>
            {
                string open = c(k), close = open == "(" ? ")" : open == "{" ? "}" : "]";
                int depth = 0;
                for (int j = k; j < ci.Count; j++)
                {
                    if (c(j) == open) depth++;
                    else if (c(j) == close && --depth == 0) return j;
                }
                return -1;
            };

            List<Function> functions = ParseFunctions(t, ci, c, match);
            if (functions.Count == 0) return source;

            Func<Function, IEnumerable<int>> body = f => Enumerable.Range(f.Open + 1, f.Close - f.Open - 1);
            Func<Function, bool> bits = f => body(f).Concat(f.Params.Select(p => p.TypeAt)).Any(k =>
                UintTypes.Contains(c(k)) || c(k) == "floatBitsToUint" || BitOps.Contains(c(k))
                || (t[ci[k]].Kind == GlslTokenKind.Number && (c(k).EndsWith("u") || c(k).EndsWith("U"))));

            // 1) uint döndüren bit işlemli yardımcılar
            var uintFns = new HashSet<Function>(functions.Where(f => UintTypes.Contains(f.ReturnType) && bits(f)));
            var uintNames = new HashSet<string>(uintFns.Select(f => f.Name));

            // 2) gövdesi float hash'e çevrilecek fonksiyonlar
            var floatHash = new HashSet<Function>();
            foreach (Function f in functions)
            {
                if (f.Name == "main" || f.Name == "mainImage" || f.HasOut || f.Params.Count == 0) continue;
                if (f.ReturnType != "float" && f.ReturnType != "vec2" && f.ReturnType != "vec3" && f.ReturnType != "vec4") continue;
                if (f.Params.Any(p => !Arity.ContainsKey(p.Type))) continue;
                if (!bits(f) && !body(f).Any(k => uintNames.Contains(c(k)) && c(k + 1) == "(")) continue;
                // mix / smoothstep = değerleri yumuşatan gürültü fonksiyonu; hash ile değiştirilirse görüntü karıncaya döner
                if (body(f).Any(k => c(k) == "mix" || c(k) == "smoothstep")) continue;
                bool named = HashName.IsMatch(f.Name);
                if (!named && (body(f).Any(k => c(k) == "for") || !body(f).Any(k => HashInBody.IsMatch(c(k))))) continue;
                floatHash.Add(f);
            }

            // 3) yalnız hash'lerin kullandığı uint yardımcıları birlikte kalkar
            var removable = new HashSet<Function>(uintFns);
            Func<int, Function> owner = k => functions.FirstOrDefault(f => k >= f.Start && k <= f.Close);
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (Function f in removable.ToList())
                {
                    for (int k = 0; k + 1 < ci.Count; k++)
                    {
                        if (c(k) != f.Name || c(k + 1) != "(" || k == f.NameAt) continue;
                        Function o = owner(k);
                        if (o != null && (floatHash.Contains(o) || removable.Contains(o))) continue;
                        removable.Remove(f);
                        changed = true;
                        break;
                    }
                }
            }
            if (floatHash.Count == 0 && removable.Count == 0) return source;

            var text = t.Select(x => x.Text).ToArray();
            Action<int, int> blank = (from, to) =>
            {
                for (int i = ci[from]; i <= ci[to]; i++) text[i] = new string('\n', t[i].Text.Count(ch => ch == '\n'));
            };

            foreach (Function f in removable) blank(f.Start, f.Close);

            foreach (Function f in floatHash)
            {
                string replacement = BuildBody(f, body(f).Select(c).ToList());
                int lines = 0;
                for (int i = ci[f.Open] + 1; i < ci[f.Close]; i++) { lines += t[i].Text.Count(ch => ch == '\n'); text[i] = ""; }
                text[ci[f.Open]] = "{ " + replacement + " " + new string('\n', lines);
                foreach (Param p in f.Params)
                    if (FloatType.ContainsKey(p.Type)) text[ci[p.TypeAt]] = FloatType[p.Type];

                warn(t[ci[f.NameAt]].Line, "HASH_SUBSTITUTE",
                    "'" + f.Name + "' rastgele sayı fonksiyonu kodla değiştirildi: sayılar aynı olmaz, rastgelelik aynı kalır.",
                    "Sonuç 0 ile 1 arasındadır; orijinal -1..1 üretiyorsa çağırdığınız yerde '* 2.0 - 1.0' ekleyin.");
            }

            // 4) uint parametreli hash'i çağıran yerdeki uint kurucuları → float
            var uintParamNames = new HashSet<string>(floatHash.Where(f => f.Params.Any(p => FloatType.ContainsKey(p.Type))).Select(f => f.Name));
            for (int k = 0; k + 1 < ci.Count; k++)
            {
                if (!uintParamNames.Contains(c(k)) || c(k + 1) != "(" || functions.Any(f => f.NameAt == k)) continue;
                int close = match(k + 1);
                for (int j = k + 2; j < close; j++)
                {
                    if (FloatType.ContainsKey(c(j)) && c(j + 1) == "(") text[ci[j]] = FloatType[c(j)];
                    else if (t[ci[j]].Kind == GlslTokenKind.Number && (c(j).EndsWith("u") || c(j).EndsWith("U")))
                    {
                        long n;
                        string digits = c(j).TrimEnd('u', 'U');
                        if (long.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                            text[ci[j]] = n.ToString(CultureInfo.InvariantCulture) + ".0";
                    }
                }
            }

            // 5) yalnız kaldırılan / değiştirilen fonksiyonlarda kullanılan üst düzey uint sabitleri
            for (int k = 0; k + 3 < ci.Count; k++)
            {
                if (c(k) != "const" || !UintTypes.Contains(c(k + 1)) || owner(k) != null) continue;
                string name = c(k + 2);
                int semi = k + 3;
                while (semi < ci.Count && c(semi) != ";") semi++;
                if (semi >= ci.Count) break;
                bool usedOutside = false;
                for (int j = 0; j < ci.Count && !usedOutside; j++)
                {
                    if (j == k + 2 || c(j) != name) continue;
                    Function o = owner(j);
                    usedOutside = o == null || !(floatHash.Contains(o) || removable.Contains(o));
                }
                if (!usedOutside) blank(k, semi);
            }

            return string.Concat(text);
        }

        private static List<Function> ParseFunctions(List<GlslToken> t, List<int> ci, Func<int, string> c, Func<int, int> match)
        {
            var list = new List<Function>();
            int depth = 0;
            for (int k = 0; k < ci.Count; k++)
            {
                if (c(k) == "}") { depth--; continue; }
                if (c(k) != "{") continue;
                if (depth++ != 0 || c(k - 1) != ")") continue;
                int open = k - 1, paren = 0;
                for (; open >= 0; open--)
                {
                    if (c(open) == ")") paren++;
                    else if (c(open) == "(" && --paren == 0) break;
                }
                int nameAt = open - 1, close = match(k);
                if (nameAt < 1 || close < 0 || t[ci[nameAt]].Kind != GlslTokenKind.Identifier) continue;
                var f = new Function { Name = c(nameAt), ReturnType = c(nameAt - 1), Start = nameAt - 1, NameAt = nameAt, Open = k, Close = close };
                while (f.Start > 0 && (c(f.Start - 1) == "const" || c(f.Start - 1) == "highp" || c(f.Start - 1) == "mediump" || c(f.Start - 1) == "lowp")) f.Start--;

                // parametreler: [in|const|highp...] TİP AD, ...
                var part = new List<int>();
                for (int j = open + 1; j <= k - 1; j++)
                {
                    if (c(j) != "," && j < k - 1) { part.Add(j); continue; }
                    if (part.Count >= 2)
                    {
                        if (part.Any(x => c(x) == "out" || c(x) == "inout")) f.HasOut = true;
                        f.Params.Add(new Param { Type = c(part[part.Count - 2]), Name = c(part[part.Count - 1]), TypeAt = part[part.Count - 2] });
                    }
                    part.Clear();
                }
                list.Add(f);
            }
            return list;
        }

        /// <summary>"{ return ...; }" içindeki ifade: parametreler tek bir 2B/3B noktaya toplanır, hash12/hash31 ile [0,1) sayı üretilir.</summary>
        private static string BuildBody(Function f, List<string> bodyWords)
        {
            // gövde parametreyi uint/int'e çeviriyorsa aynı hücredeki herkese aynı sayıyı veriyordu: floor ile bunu koru
            bool truncates = bodyWords.Any(w => w == "uint" || w == "uvec2" || w == "uvec3" || w == "uvec4" || w == "int" || w == "ivec2" || w == "ivec3" || w == "ivec4");

            var parts = new List<string>();
            foreach (Param p in f.Params)
            {
                int n = Arity[p.Type];
                bool integral = p.Type == "int" || p.Type.StartsWith("ivec") || UintTypes.Contains(p.Type);
                for (int i = 0; i < n; i++)
                {
                    string x = n == 1 ? p.Name : p.Name + "." + "xyzw"[i];
                    if (integral) x = "mod(float(" + x + "), 4093.0)";     // büyük tohumlar float'ta ince ayrıntıyı kaybeder: başa sar
                    else if (truncates) x = "floor(" + x + ")";
                    parts.Add(x);
                }
            }

            int dim = parts.Count <= 2 ? 2 : 3;
            var slot = new string[dim];
            for (int i = 0; i < parts.Count; i++)
            {
                string term = i < dim ? parts[i] : parts[i] + " * " + (57 * (i / dim) + 1).ToString(CultureInfo.InvariantCulture) + ".0";
                slot[i % dim] = slot[i % dim] == null ? term : slot[i % dim] + " + " + term;
            }
            if (parts.Count == 1) slot[1] = "7.31";
            string point = "vec" + dim + "(" + string.Join(", ", slot) + ")";
            string hash = dim == 2 ? Hash2 : Hash3;

            if (f.ReturnType == "float") return "return " + hash + "(" + point + ");";

            int count = f.ReturnType[3] - '0';
            var sb = new StringBuilder("return " + f.ReturnType + "(" + hash + "(" + point + ")");
            for (int k = 1; k < count; k++)
            {
                string offset = dim == 2
                    ? "vec2(" + (17 * k) + ".17, " + (59 * k) + ".41)"
                    : "vec3(" + (17 * k) + ".17, " + (59 * k) + ".41, " + (31 * k) + ".73)";
                sb.Append(", " + hash + "(" + point + " + " + offset + ")");
            }
            return sb.Append(");").ToString();
        }
    }
}
