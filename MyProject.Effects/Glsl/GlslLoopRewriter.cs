using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MyProject.Effects.Glsl
{
    /// <summary>
    /// G78: SkSL efekt döngüleri "kanonik for" ister: <c>for (int i = BAŞ; i &lt; SABİT; i++)</c>. GLSL'deki iki alışkanlığı buna çevirir (metin düzeyinde,
    /// SATIR SAYISINI koruyarak; ardından normal çeviri çalışır):
    ///
    /// 1) <b>while / do-while</b> → sabit sınırlı for + içeride break.
    ///    <c>while (koşul) gövde</c> → <c>for (int _w1 = 0; _w1 &lt; SINIR; _w1++) { if (!(koşul)) break; gövde }</c>
    ///    SINIR: koşulda <c>x &lt; 40</c> (ya da <c>40 &gt; x</c>) gibi tamsayı sabiti varsa o; yoksa 256 (+ uyarı WHILE_BOUNDED).
    ///    Neden? Skia döngüleri AÇAR (unroll): kaç kez döneceğini derleme anında bilmesi gerekir. Koşul çalışma anında belli olur, sınır ise bellidir.
    ///
    /// 2) <b>for'un dışında tanımlı sayaç</b>: <c>int n; for (n = 0; n &lt; 40; ++n) {…}</c> → <c>{ n = 0; for (int _nI = 0; _nI &lt; 40; _nI++) { n = _nI; … n = _nI + 1; } }</c>
    ///    (break'te n = o anki indeks, normal bitişte n = 40 — orijinalle aynı). Skia yalnız döngü İÇİNDE tanımlanan sayacı kabul eder.
    /// </summary>
    internal static class GlslLoopRewriter
    {
        private static readonly HashSet<string> TypeWords = new HashSet<string>
        {
            "int", "float", "bool", "uint", "vec2", "vec3", "vec4", "ivec2", "ivec3", "ivec4", "mat2", "mat3", "mat4", "const", "half",
            "float2", "float3", "float4", "int2", "int3", "int4"
        };

        public const int DefaultWhileLimit = 256;

        public static string Process(string source, Dictionary<string, long> consts, Action<int, string, string, string> warn)
        {
            if (!Regex.IsMatch(source, @"\b(while|do|for)\b")) return source;
            var cs = new Dictionary<string, long>(consts);
            // 'const int N = 40;' bildirimleri de sabittir
            foreach (Match m in Regex.Matches(source, @"\bconst\s+int\s+([A-Za-z_]\w*)\s*=\s*(\d+)\s*;"))
                cs[m.Groups[1].Value] = long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);

            int skipped = 0, counter = 0;
            string text = source;
            for (int guard = 0; guard < 400; guard++)
            {
                var r = new Pass(text, cs, warn);
                string next = r.RewriteOne(skipped, ref counter, ref skipped);
                if (next == null) break;
                text = next;
            }
            return text;
        }

        private sealed class Pass
        {
            private readonly string _src;
            private readonly List<GlslToken> _t;
            private readonly List<int> _ci = new List<int>();     // kod jetonlarının _t içindeki konumu
            private readonly int[] _off;                            // jeton → metindeki başlangıç konumu
            private readonly Dictionary<string, long> _consts;
            private readonly Action<int, string, string, string> _warn;

            public Pass(string src, Dictionary<string, long> consts, Action<int, string, string, string> warn)
            {
                _src = src;
                _consts = consts;
                _warn = warn;
                _t = GlslLexer.Tokenize(src);
                _off = new int[_t.Count + 1];
                int o = 0;
                for (int i = 0; i < _t.Count; i++)
                {
                    _off[i] = o;
                    o += _t[i].Text.Length;
                    if (_t[i].IsCode && _t[i].Kind != GlslTokenKind.Preprocessor) _ci.Add(i);
                }
                _off[_t.Count] = o;
            }

            private string C(int k) { return k >= 0 && k < _ci.Count ? _t[_ci[k]].Text : ""; }
            private int StartOf(int k) { return _off[_ci[k]]; }
            private int EndOf(int k) { return _off[_ci[k] + 1]; }     // dahil değil
            private int LineOf(int k) { return _t[_ci[k]].Line; }

            private int Match(int k)
            {
                string open = C(k), close = open == "(" ? ")" : open == "[" ? "]" : open == "{" ? "}" : null;
                if (close == null) return -1;
                int depth = 0;
                for (int j = k; j < _ci.Count; j++)
                {
                    string s = C(j);
                    if (s == open) depth++;
                    else if (s == close) { depth--; if (depth == 0) return j; }
                }
                return -1;
            }

            /// <summary>Konum s'te başlayan deyimin SON jetonunun konumu (-1 = bulunamadı).</summary>
            private int StmtEnd(int s)
            {
                if (s >= _ci.Count) return -1;
                string w = C(s);
                if (w == "{") return Match(s);
                if (w == "if")
                {
                    if (C(s + 1) != "(") return -1;
                    int c = Match(s + 1);
                    if (c < 0) return -1;
                    int e = StmtEnd(c + 1);
                    if (e >= 0 && C(e + 1) == "else") return StmtEnd(e + 2);
                    return e;
                }
                if (w == "for" || w == "while")
                {
                    if (C(s + 1) != "(") return -1;
                    int c = Match(s + 1);
                    return c < 0 ? -1 : StmtEnd(c + 1);
                }
                if (w == "do")
                {
                    int e = StmtEnd(s + 1);
                    if (e < 0 || C(e + 1) != "while" || C(e + 2) != "(") return -1;
                    int c = Match(e + 2);
                    return c >= 0 && C(c + 1) == ";" ? c + 1 : -1;
                }
                int depth = 0;
                for (int j = s; j < _ci.Count; j++)
                {
                    string x = C(j);
                    if (x == "(" || x == "[" || x == "{") depth++;
                    else if (x == ")" || x == "]" || x == "}") depth--;
                    else if (x == ";" && depth == 0) return j;
                }
                return -1;
            }

            private string FreshName(string wanted, int counter)
            {
                string name = wanted;
                for (int n = 2; _src.Contains(name); n++) name = wanted + n;
                return name;
            }

            /// <summary>Sıradaki dönüştürülebilir yapıyı çevirir; yoksa null. skip: daha önce çevrilemeyip atlanan aday sayısı.</summary>
            public string RewriteOne(int skip, ref int counter, ref int skipped)
            {
                int seen = 0;
                for (int k = 0; k < _ci.Count; k++)
                {
                    string w = C(k);
                    if (_t[_ci[k]].Kind != GlslTokenKind.Identifier) continue;
                    if (k > 0 && C(k - 1) == ".") continue;
                    if (!IsCandidate(k, w)) continue;
                    if (seen < skip) { seen++; continue; }      // önceki turlarda çevrilemediği için atlanan
                    string result = w == "while" ? RewriteWhile(k, ref counter) : w == "do" ? RewriteDoWhile(k, ref counter) : RewriteOuterFor(k, ref counter);
                    if (result != null) return result;
                    skipped++;                                    // bu adayı bir daha deneme
                    seen++;
                }
                return null;
            }

            private bool IsCandidate(int k, string w)
            {
                if (w == "do") return true;
                if (w != "while" && w != "for") return false;
                if (C(k + 1) != "(") return false;
                int close = Match(k + 1);
                if (close < 0) return false;
                if (w == "while") return C(close + 1) != ";";      // "do { } while (c);" kuyruğu ya da boş döngü aday değil
                return _t[_ci[k + 2]].Kind == GlslTokenKind.Identifier && !TypeWords.Contains(C(k + 2)) && C(k + 3) == "=";
            }

            // ---------------------------------------------------------------- while / do-while

            private string RewriteWhile(int k, ref int counter)
            {
                int close = Match(k + 1);
                int end = StmtEnd(close + 1);
                if (end < 0) return null;

                string cond = _src.Substring(EndOf(k + 1), StartOf(close) - EndOf(k + 1));
                int limit = FindLimit(k + 2, close - 1);
                string name = FreshName("_w" + (++counter), counter);
                if (limit < 0)
                {
                    limit = DefaultWhileLimit;
                    _warn(LineOf(k), "WHILE_BOUNDED", "'while' döngüsü en çok " + DefaultWhileLimit + " adıma sınırlandı (koşulda sabit sınır bulunamadı).",
                        "Gerçekte daha çok adım gerekiyorsa sonuç kesilir; yeterince büyük bir sabit sınırlı for yazıp içeride break kullanın.");
                }
                WarnContinue(close + 1, end, false);

                var sb = new StringBuilder();
                sb.Append(_src, 0, StartOf(k));
                sb.Append("for (int " + name + " = 0; " + name + " < " + limit + "; " + name + "++) { if (!(" + cond + ")) break; ");
                sb.Append(_src, EndOf(close), EndOf(end) - EndOf(close));
                sb.Append(" }");
                sb.Append(_src, EndOf(end), _src.Length - EndOf(end));
                return sb.ToString();
            }

            private string RewriteDoWhile(int k, ref int counter)
            {
                int end = StmtEnd(k + 1);                         // gövdenin son jetonu
                if (end < 0 || C(end + 1) != "while" || C(end + 2) != "(") return null;
                int wk = end + 1, open = end + 2, close = Match(open);
                if (close < 0 || C(close + 1) != ";") return null;

                string cond = _src.Substring(EndOf(open), StartOf(close) - EndOf(open));
                int limit = FindLimit(open + 1, close - 1);
                string name = FreshName("_w" + (++counter), counter);
                if (limit < 0)
                {
                    limit = DefaultWhileLimit;
                    _warn(LineOf(k), "WHILE_BOUNDED", "'do-while' döngüsü en çok " + DefaultWhileLimit + " adıma sınırlandı (koşulda sabit sınır bulunamadı).",
                        "Gerçekte daha çok adım gerekiyorsa sonuç kesilir; yeterince büyük bir sabit sınırlı for yazıp içeride break kullanın.");
                }
                WarnContinue(k + 1, end, true);

                int semi = close + 1;
                var sb = new StringBuilder();
                sb.Append(_src, 0, StartOf(k));
                sb.Append("for (int " + name + " = 0; " + name + " < " + limit + "; " + name + "++) {");
                sb.Append(_src, EndOf(k), StartOf(wk) - EndOf(k));      // gövde (aradaki boşluk ve yorumlarla)
                sb.Append("if (!(" + cond + ")) break; }");
                sb.Append(_src, EndOf(semi), _src.Length - EndOf(semi));
                return sb.ToString();
            }

            private void WarnContinue(int from, int to, bool doWhile)
            {
                for (int j = from; j <= to && j < _ci.Count; j++)
                    if (C(j) == "continue")
                    {
                        _warn(LineOf(j), "LOOP_CONTINUE", doWhile
                                ? "'do-while' gövdesinde 'continue' var: çevrilen döngüde koşul denetlenmeden sonraki adıma geçilir."
                                : "Döngü gövdesinde 'continue' var; çevirideki sonucu kontrol edin.",
                            "Gerekirse 'continue' yerine if bloğu kullanın.");
                        return;
                    }
            }

            /// <summary>Koşul jetonlarında (üst düzey, || yok) sabit bir üst sınır bul: x &lt; N, x &lt;= N, N &gt; x, N &gt;= x. Yoksa -1.</summary>
            private int FindLimit(int from, int to)
            {
                int depth = 0;
                for (int j = from; j <= to; j++)
                {
                    string s = C(j);
                    if (s == "(" || s == "[") depth++;
                    else if (s == ")" || s == "]") depth--;
                    else if (depth == 0 && s == "||") return -1;
                }
                depth = 0;
                for (int j = from; j <= to; j++)
                {
                    string s = C(j);
                    if (s == "(" || s == "[") { depth++; continue; }
                    if (s == ")" || s == "]") { depth--; continue; }
                    if (depth != 0) continue;
                    long v;
                    if ((s == "<" || s == "<=") && j + 1 <= to && IntValue(j + 1, out v) && (j + 2 > to || C(j + 2) == "&&"))
                        return (int)Math.Min(100000, v + (s == "<=" ? 1 : 0));
                    if ((s == ">" || s == ">=") && j - 1 >= from && IntValue(j - 1, out v) && (j - 2 < from || C(j - 2) == "&&"))
                        return (int)Math.Min(100000, v + (s == ">=" ? 1 : 0));
                }
                return -1;
            }

            /// <summary>Konum k'deki jeton tamsayı sabit mi (sayı ya da bilinen sabit ad)?</summary>
            private bool IntValue(int k, out long v)
            {
                v = 0;
                string s = C(k);
                if (_t[_ci[k]].Kind == GlslTokenKind.Number)
                    return Regex.IsMatch(s, @"^\d+$") && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
                return _consts.TryGetValue(s, out v);
            }

            // ---------------------------------------------------------------- dışarıda tanımlı sayaç

            private string RewriteOuterFor(int k, ref int counter)
            {
                if (C(k + 1) != "(") return null;
                int open = k + 1, close = Match(open);
                if (close < 0) return null;
                // İlk bölüm: "AD = ..." ve başında tip YOK → dışarıda tanımlı
                if (_t[_ci[open + 1]].Kind != GlslTokenKind.Identifier || TypeWords.Contains(C(open + 1)) || C(open + 2) != "=") return null;
                string n = C(open + 1);

                int s1 = -1, s2 = -1, depth = 0;
                for (int j = open + 1; j < close; j++)
                {
                    string s = C(j);
                    if (s == "(" || s == "[") depth++;
                    else if (s == ")" || s == "]") depth--;
                    else if (s == ";" && depth == 0) { if (s1 < 0) s1 = j; else s2 = j; }
                }
                long a, b;
                bool canonical = s1 > 0 && s2 > 0
                    // başlangıç: tek tamsayı
                    && s1 == open + 4 && IntValue(open + 3, out a)
                    // koşul: n < N ya da n <= N
                    && s2 == s1 + 4 && C(s1 + 1) == n && (C(s1 + 2) == "<" || C(s1 + 2) == "<=") && IntValue(s1 + 3, out b)
                    // artış: n++ / ++n / n += 1
                    && (((C(s2 + 1) == n && C(s2 + 2) == "++" && close == s2 + 3) || (C(s2 + 1) == "++" && C(s2 + 2) == n && close == s2 + 3)
                        || (C(s2 + 1) == n && C(s2 + 2) == "+=" && C(s2 + 3) == "1" && close == s2 + 4)));
                if (!canonical)
                {
                    _warn(LineOf(k), "LOOP_OUTER_VAR", "'for' döngüsünün sayacı ('" + n + "') döngünün dışında tanımlı ve kalıp tanınmadı; SkSL bunu kabul etmez.",
                        "Sayacı döngü içinde tanımlayın: for (int " + n + " = 0; " + n + " < 40; " + n + "++). Döngüden sonra değeri gerekiyorsa ayrı bir değişkene kopyalayın.");
                    return null;
                }

                int end = StmtEnd(close + 1);
                if (end < 0) return null;
                string startText = C(open + 3), boundText = C(s1 + 3), cmp = C(s1 + 2);
                string iv = FreshName("_" + n + "I", counter);

                for (int j = close + 1; j <= end; j++)
                {
                    if (C(j) == "continue")
                        _warn(LineOf(j), "LOOP_CONTINUE", "Gövdede 'continue' var: '" + n + "' son adımda 1 artmadan döngü bitebilir.", "Sonuç farklıysa 'continue' yerine if bloğu kullanın.");
                    if (C(j) == n && _t[_ci[j]].Kind == GlslTokenKind.Identifier && (AssignedAt(j)))
                    {
                        _warn(LineOf(j), "LOOP_VAR_MODIFIED", "'" + n + "' döngü gövdesinde değiştiriliyor; çevrilen döngü onu her adımda indeksten yeniden kurar.",
                            "Gövdede sayacı değiştirmeyin ya da döngüyü elle yeniden yazın.");
                        break;
                    }
                }

                // Başlıkta kaybolan satır sonları (başlık birden çok satırsa) satırların kaymaması için sona eklenir
                string header = _src.Substring(StartOf(k), EndOf(close) - StartOf(k));
                int lost = header.Count(ch => ch == '\n');
                var sb = new StringBuilder();
                sb.Append(_src, 0, StartOf(k));
                sb.Append("{ " + n + " = " + startText + "; for (int " + iv + " = " + startText + "; " + iv + " " + cmp + " " + boundText + "; " + iv + "++) { "
                    + n + " = " + iv + "; " + new string('\n', lost));
                sb.Append(_src, EndOf(close), EndOf(end) - EndOf(close));
                sb.Append(" " + n + " = " + iv + " + 1; } }");
                sb.Append(_src, EndOf(end), _src.Length - EndOf(end));
                return sb.ToString();
            }

            private bool AssignedAt(int j)
            {
                string nx = C(j + 1), pv = C(j - 1);
                if (nx == "++" || nx == "--" || pv == "++" || pv == "--") return true;
                return nx == "=" || nx == "+=" || nx == "-=" || nx == "*=" || nx == "/=";
            }
        }
    }
}
