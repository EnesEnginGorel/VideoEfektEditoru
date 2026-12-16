using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MyProject.Effects.Glsl
{
    /// <summary>
    /// GLSL için küçük bir C önişlemcisi (G78). SkSL'de önişlemci yok; bu yüzden çeviriden ÖNCE metin düzeyinde çalıştırılır:
    /// #define (nesne ve fonksiyon benzeri, çok satırlı, deyim makroları dahil), #undef, #if / #ifdef / #ifndef / #elif / #else / #endif.
    ///
    /// Önişlemci nedir? Derleyici kodu görmeden önce metni <b>kopyala-yapıştır</b> mantığıyla değiştiren ön adımdır:
    /// "#define KARE(x) ((x)*(x))" dersen KARE(a+1) metni ((a+1)*(a+1)) olur — hesap yapılmaz, yalnız METİN yerine konur.
    /// "#ifdef GL_ES ... #else ... #endif" ise koda hangi kolun GİRECEĞİNİ seçer; seçilmeyen kol hiç derlenmez.
    ///
    /// ÖNEMLİ: Çıktının SATIR SAYISI girdiyle aynıdır (silinen satırlar boş kalır, çok satırlı makro çağrısı ilk satıra sığar,
    /// geri kalan satırlar boş bırakılır) → dönüştürücünün uyarılarındaki satır numaraları değişmez.
    /// Basit sayı makroları (#define N 40) <c>const</c> olarak çevrilsin diye satırı OLDUĞU GİBİ bırakılır
    /// (yalnız bir kez tanımlanmış ve #undef edilmemişse); gerisi metin olarak açılır.
    /// </summary>
    internal static class GlslPreprocessor
    {
        private static readonly Regex NumberRegex = new Regex(@"^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?[fF]?$", RegexOptions.Compiled);
        private static readonly Regex NameRegex = new Regex(@"^\s*([A-Za-z_]\w*)(\()?", RegexOptions.Compiled);
        private const int MaxOutputChars = 4000000;

        private sealed class Macro
        {
            public string Name;
            public List<string> Params;     // null = nesne benzeri
            public string Body;             // yorumsuz, tek satır
            public bool KeepConst;          // satırı bırakıldı (const olacak): kodda açılmaz, yalnız #if içinde değer sayılır
        }

        private sealed class Frame
        {
            public bool ParentActive, Taken, Active;
        }

        private sealed class Run
        {
            public Action<int, string, string, string> Warn;
            public Dictionary<string, Macro> Macros = new Dictionary<string, Macro>();
            public HashSet<string> Opaque = new HashSet<string>();      // tanımlı ama açılamayan (## içeren) makrolar
            public Dictionary<string, long> IntConsts = new Dictionary<string, long>();
            public long OutputChars;
            public bool Overflow;
        }

        /// <summary>Önişlemciyi çalıştırır. intConsts: tamsayı sabit makroları (döngü sınırı bulmak için).</summary>
        public static string Process(string source, Action<int, string, string, string> warn, Dictionary<string, long> intConsts)
        {
            // Hızlı yol: '#' ile başlayan satır yoksa dokunma (jeton + makro tablosu gerekmez)
            if (source.IndexOf('#') < 0) return source;

            var run = new Run { Warn = warn ?? ((l, c, m, h) => { }) };
            run.Macros["GL_ES"] = new Macro { Name = "GL_ES", Body = "1" };                          // ShaderToy WebGL'de GL_ES tanımlıdır
            run.Macros["GL_FRAGMENT_PRECISION_HIGH"] = new Macro { Name = "GL_FRAGMENT_PRECISION_HIGH", Body = "1" };

            List<GlslToken> toks = GlslLexer.Tokenize(source);
            HashSet<string> forceExpand = ScanRedefined(toks);

            var sb = new StringBuilder();
            var stack = new List<Frame>();
            bool active = true;

            for (int i = 0; i < toks.Count; i++)
            {
                GlslToken t = toks[i];

                if (t.Kind == GlslTokenKind.Preprocessor)
                {
                    string body = t.Text.Substring(1).Replace("\\\n", " ").Trim();
                    Match dm = Regex.Match(body, @"^([A-Za-z_]\w*)\s*(.*)$", RegexOptions.Singleline);
                    string directive = dm.Success ? dm.Groups[1].Value : "";
                    string rest = dm.Success ? dm.Groups[2].Value : "";
                    string newlines = new string('\n', t.Text.Count(ch => ch == '\n'));

                    switch (directive)
                    {
                        case "if":
                        case "ifdef":
                        case "ifndef":
                        {
                            bool cond = false;
                            if (active)
                            {
                                if (directive == "if") cond = EvalIf(run, rest, t.Line);
                                else
                                {
                                    string nm = rest.Trim().Split(new[] { ' ', '\t' })[0];
                                    bool def = run.Macros.ContainsKey(nm) || run.Opaque.Contains(nm);
                                    cond = directive == "ifdef" ? def : !def;
                                }
                            }
                            stack.Add(new Frame { ParentActive = active, Taken = cond, Active = cond });
                            active = active && cond;
                            sb.Append(newlines);
                            continue;
                        }
                        case "elif":
                        case "else":
                        {
                            if (stack.Count == 0)
                            {
                                run.Warn(t.Line, "PREPROCESSOR", "'#" + directive + "' öncesinde '#if' yok; satır yok sayıldı.", null);
                                sb.Append(newlines);
                                continue;
                            }
                            Frame f = stack[stack.Count - 1];
                            if (directive == "else") f.Active = f.ParentActive && !f.Taken;
                            else if (f.ParentActive && !f.Taken) f.Active = EvalIf(run, rest, t.Line);
                            else f.Active = false;
                            if (f.Active) f.Taken = true;
                            if (directive == "else") f.Taken = true;
                            active = f.ParentActive && f.Active;
                            sb.Append(newlines);
                            continue;
                        }
                        case "endif":
                            if (stack.Count == 0) run.Warn(t.Line, "PREPROCESSOR", "'#endif' öncesinde '#if' yok; satır yok sayıldı.", null);
                            else
                            {
                                active = stack[stack.Count - 1].ParentActive;
                                stack.RemoveAt(stack.Count - 1);
                            }
                            sb.Append(newlines);
                            continue;
                    }

                    if (!active) { sb.Append(newlines); continue; }

                    if (directive == "define")
                    {
                        if (DefineMacro(run, rest, t, forceExpand)) sb.Append(t.Text);   // sayı sabiti: satır const'a çevrilsin diye kalır
                        else sb.Append(newlines);
                        continue;
                    }
                    if (directive == "undef")
                    {
                        string nm = rest.Trim().Split(new[] { ' ', '\t' })[0];
                        run.Macros.Remove(nm);
                        run.Opaque.Remove(nm);
                        sb.Append(newlines);
                        continue;
                    }
                    sb.Append(t.Text);   // #version, #extension, #include, #error ...: dönüştürücü kendi kurallarıyla ele alır
                    continue;
                }

                if (!active)
                {
                    // Seçilmeyen kol: yalnız satır sayısı korunsun
                    foreach (char ch in t.Text) if (ch == '\n') sb.Append('\n');
                    continue;
                }

                if (t.Kind == GlslTokenKind.Identifier && run.Macros.ContainsKey(t.Text) && !run.Macros[t.Text].KeepConst)
                {
                    int next;
                    string expanded = TryExpand(run, toks, i, new HashSet<string>(), false, out next);
                    if (expanded != null)
                    {
                        sb.Append(expanded);
                        for (int j = i; j < next; j++)
                            foreach (char ch in toks[j].Text) if (ch == '\n') sb.Append('\n');    // çağrının kapladığı satırlar boş kalır
                        i = next - 1;
                        if (run.Overflow) { run.Warn(t.Line, "PREPROCESSOR", "Makro açılımı çok büyüdü (özyineleme?); önişlemci durdu.", "Makroların birbirini çağırmadığından emin olun."); return source; }
                        continue;
                    }
                }
                sb.Append(t.Text);
            }

            if (stack.Count > 0)
                run.Warn(0, "PREPROCESSOR", "Açık kalmış '#if' bloğu var (eksik '#endif').", "Her #if / #ifdef için bir #endif yazın.");

            foreach (var kv in run.Macros)
            {
                long v;
                if (kv.Value.KeepConst && kv.Value.Params == null && long.TryParse(kv.Value.Body.TrimEnd('u', 'U'), NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                    intConsts[kv.Key] = v;
            }
            return sb.ToString();
        }

        /// <summary>Birden çok kez tanımlanan ya da #undef edilen adlar: sabit (const) yapılamaz, hep metin olarak açılır.</summary>
        private static HashSet<string> ScanRedefined(List<GlslToken> toks)
        {
            var counts = new Dictionary<string, int>();
            var force = new HashSet<string>();
            foreach (GlslToken t in toks)
            {
                if (t.Kind != GlslTokenKind.Preprocessor) continue;
                Match m = Regex.Match(t.Text.Substring(1).TrimStart(), @"^(define|undef)\s+([A-Za-z_]\w*)");
                if (!m.Success) continue;
                string name = m.Groups[2].Value;
                if (m.Groups[1].Value == "undef") { force.Add(name); continue; }
                int c;
                counts.TryGetValue(name, out c);
                counts[name] = c + 1;
                if (c + 1 > 1) force.Add(name);
            }
            return force;
        }

        /// <summary>#define satırını tabloya ekler. true dönerse satır çıktıda OLDUĞU GİBİ kalır (basit sayı sabiti → const).</summary>
        private static bool DefineMacro(Run run, string rest, GlslToken t, HashSet<string> forceExpand)
        {
            Match m = NameRegex.Match(rest);
            if (!m.Success)
            {
                run.Warn(t.Line, "PREPROCESSOR", "#define satırı okunamadı; yoruma çevrildi.", null);
                return true;   // dönüştürücü yorum satırı yapar
            }
            string name = m.Groups[1].Value;
            bool isFunc = m.Groups[2].Success;
            var macro = new Macro { Name = name };
            string tail;

            if (isFunc)
            {
                int close = rest.IndexOf(')', m.Index + m.Length);
                if (close < 0)
                {
                    run.Warn(t.Line, "PREPROCESSOR", "#define " + name + "( ... ) parantezi kapanmıyor; satır yoruma çevrildi.", null);
                    run.Opaque.Add(name);
                    return true;
                }
                string plist = rest.Substring(m.Index + m.Length, close - (m.Index + m.Length));
                macro.Params = plist.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
                if (plist.Contains("..."))
                {
                    run.Opaque.Add(name);
                    return true;   // değişken argümanlı makro: dönüştürücü MACRO_FUNCTION uyarısı verir
                }
                tail = rest.Substring(close + 1);
            }
            else tail = rest.Substring(m.Index + m.Length);

            macro.Body = CleanBody(tail);
            if (macro.Body.Contains("##"))
            {
                run.Opaque.Add(name);
                run.Macros.Remove(name);
                return true;       // ## birleştirme: açılamaz; dönüştürücü uyarır
            }

            if (!isFunc && NumberRegex.IsMatch(macro.Body) && !forceExpand.Contains(name))
            {
                macro.KeepConst = true;
                run.Macros[name] = macro;
                return true;
            }
            run.Macros[name] = macro;
            run.Opaque.Remove(name);
            return false;
        }

        /// <summary>Makro gövdesi: yorumları at, satırları birleştir, kırp.</summary>
        private static string CleanBody(string text)
        {
            var sb = new StringBuilder();
            foreach (GlslToken tk in GlslLexer.Tokenize(text.Replace("\\\n", " ")))
            {
                if (tk.Kind == GlslTokenKind.LineComment || tk.Kind == GlslTokenKind.BlockComment) sb.Append(' ');
                else if (tk.Kind == GlslTokenKind.Newline) sb.Append(' ');
                else sb.Append(tk.Text);
            }
            return sb.ToString().Trim();
        }

        // ================================================================ Makro açılımı

        /// <summary>
        /// toks[i] bir makro adıysa açılımını verir (null = açılmadı: ad olduğu gibi kalır). next = açılımın tükettiği son jetondan sonraki konum.
        /// ifMode: #if içinde sabit makrolar da açılır.
        /// </summary>
        private static string TryExpand(Run run, List<GlslToken> toks, int i, HashSet<string> hide, bool ifMode, out int next)
        {
            next = i + 1;
            string name = toks[i].Text;
            Macro m;
            if (!run.Macros.TryGetValue(name, out m) || hide.Contains(name)) return null;
            if (m.KeepConst && !ifMode) return null;

            var inner = new HashSet<string>(hide) { name };
            if (m.Params == null)
                return ExpandText(run, m.Body, inner, ifMode);

            // Fonksiyon benzeri: adın ardından '(' gelmeli (arada boşluk/satır sonu/yorum olabilir)
            int j = i + 1;
            while (j < toks.Count && !toks[j].IsCode) j++;
            if (j >= toks.Count || toks[j].Text != "(") return null;

            int depth = 0, k = j;
            var args = new List<List<GlslToken>> { new List<GlslToken>() };
            for (; k < toks.Count; k++)
            {
                string s = toks[k].Text;
                if (toks[k].Kind == GlslTokenKind.Punct && (s == "(" || s == "[" || s == "{")) { depth++; if (depth == 1) continue; }
                else if (toks[k].Kind == GlslTokenKind.Punct && (s == ")" || s == "]" || s == "}")) { depth--; if (depth == 0) break; }
                else if (toks[k].Kind == GlslTokenKind.Punct && s == "," && depth == 1) { args.Add(new List<GlslToken>()); continue; }
                args[args.Count - 1].Add(toks[k]);
            }
            if (k >= toks.Count) { run.Warn(toks[i].Line, "PREPROCESSOR", "Makro çağrısı '" + name + "(' kapanmıyor.", null); return null; }

            int want = m.Params.Count;
            if (want == 0 && args.Count == 1 && args[0].All(a => !a.IsCode)) args.Clear();
            if (args.Count != want)
            {
                run.Warn(toks[i].Line, "PREPROCESSOR", "Makro '" + name + "' " + want + " argüman bekliyor, " + args.Count + " verilmiş; açılmadı.", null);
                return null;
            }

            // Argümanlar önce kendi içinde açılır, sonra gövdeye konur
            var map = new Dictionary<string, string>();
            for (int a = 0; a < want; a++)
                map[m.Params[a]] = ExpandText(run, GlslLexer.Join(args[a]).Trim(), hide, ifMode);

            var sub = new StringBuilder();
            foreach (GlslToken bt in GlslLexer.Tokenize(m.Body))
            {
                string rep;
                if (bt.Kind == GlslTokenKind.Identifier && map.TryGetValue(bt.Text, out rep)) sub.Append(rep);
                else sub.Append(bt.Text);
            }
            next = k + 1;
            return ExpandText(run, sub.ToString(), inner, ifMode);
        }

        /// <summary>Metindeki tüm makroları açar (yeniden tarama: gövde başka makro çağırabilir).</summary>
        private static string ExpandText(Run run, string text, HashSet<string> hide, bool ifMode)
        {
            if (run.Overflow) return text;
            List<GlslToken> toks = GlslLexer.Tokenize(text);
            var sb = new StringBuilder();
            for (int i = 0; i < toks.Count; i++)
            {
                GlslToken t = toks[i];
                if (t.Kind == GlslTokenKind.Identifier)
                {
                    int next;
                    string e = TryExpand(run, toks, i, hide, ifMode, out next);
                    if (e != null)
                    {
                        sb.Append(e);
                        i = next - 1;
                        run.OutputChars += e.Length;
                        if (run.OutputChars > MaxOutputChars) { run.Overflow = true; return text; }
                        continue;
                    }
                }
                sb.Append(t.Text);
            }
            return sb.ToString();
        }

        // ================================================================ #if ifadesi

        private static bool EvalIf(Run run, string expr, int line)
        {
            try
            {
                string e = StripComments(expr);
                e = Regex.Replace(e, @"defined\s*\(\s*([A-Za-z_]\w*)\s*\)", mm => IsDefined(run, mm.Groups[1].Value) ? "1" : "0");
                e = Regex.Replace(e, @"defined\s+([A-Za-z_]\w*)", mm => IsDefined(run, mm.Groups[1].Value) ? "1" : "0");
                e = ExpandText(run, e, new HashSet<string>(), true);
                var p = new ExprParser(GlslLexer.Tokenize(e).Where(t => t.IsCode).Select(t => t.Text).ToList());
                double v = p.ParseTernary();
                if (!p.AtEnd) throw new FormatException("beklenmeyen '" + p.Peek() + "'");
                return v != 0;
            }
            catch (FormatException ex)
            {
                run.Warn(line, "PREPROCESSOR", "'#if' ifadesi anlaşılamadı (" + ex.Message + "); kol seçilmedi (yanlış sayıldı).", "Ifadeyi sade tutun: sayılar, defined(AD), && || ! ve karşılaştırmalar desteklenir.");
                return false;
            }
        }

        private static bool IsDefined(Run run, string name) { return run.Macros.ContainsKey(name) || run.Opaque.Contains(name); }

        private static string StripComments(string s)
        {
            var sb = new StringBuilder();
            foreach (GlslToken t in GlslLexer.Tokenize(s))
                sb.Append(t.Kind == GlslTokenKind.LineComment || t.Kind == GlslTokenKind.BlockComment ? " " : t.Text);
            return sb.ToString();
        }

        /// <summary>Sayısal #if ifadesi çözücü (öncelik: ?: || && == != &lt; &gt; + - * / % ! -). Bilinmeyen ad = 0 (C kuralı).</summary>
        private sealed class ExprParser
        {
            private readonly List<string> _t;
            private int _i;

            public ExprParser(List<string> tokens) { _t = tokens; }
            public bool AtEnd { get { return _i >= _t.Count; } }
            public string Peek() { return _i < _t.Count ? _t[_i] : ""; }

            private bool Eat(string s) { if (Peek() == s) { _i++; return true; } return false; }

            public double ParseTernary()
            {
                double c = ParseOr();
                if (Eat("?"))
                {
                    double a = ParseTernary();
                    if (!Eat(":")) throw new FormatException("':' bekleniyordu");
                    double b = ParseTernary();
                    return c != 0 ? a : b;
                }
                return c;
            }

            private double ParseOr() { double l = ParseAnd(); while (Eat("||")) { double r = ParseAnd(); l = (l != 0 || r != 0) ? 1 : 0; } return l; }
            private double ParseAnd() { double l = ParseEq(); while (Eat("&&")) { double r = ParseEq(); l = (l != 0 && r != 0) ? 1 : 0; } return l; }

            private double ParseEq()
            {
                double l = ParseRel();
                while (true)
                {
                    if (Eat("==")) l = l == ParseRel() ? 1 : 0;
                    else if (Eat("!=")) l = l != ParseRel() ? 1 : 0;
                    else return l;
                }
            }

            private double ParseRel()
            {
                double l = ParseAdd();
                while (true)
                {
                    if (Eat("<=")) l = l <= ParseAdd() ? 1 : 0;
                    else if (Eat(">=")) l = l >= ParseAdd() ? 1 : 0;
                    else if (Eat("<")) l = l < ParseAdd() ? 1 : 0;
                    else if (Eat(">")) l = l > ParseAdd() ? 1 : 0;
                    else return l;
                }
            }

            private double ParseAdd()
            {
                double l = ParseMul();
                while (true)
                {
                    if (Eat("+")) l += ParseMul();
                    else if (Eat("-")) l -= ParseMul();
                    else return l;
                }
            }

            private double ParseMul()
            {
                double l = ParseUnary();
                while (true)
                {
                    if (Eat("*")) l *= ParseUnary();
                    else if (Eat("/")) { double r = ParseUnary(); if (r == 0) throw new FormatException("sıfıra bölme"); l = Math.Truncate(l / r); }
                    else if (Eat("%")) { double r = ParseUnary(); if (r == 0) throw new FormatException("sıfıra bölme"); l = l % r; }
                    else return l;
                }
            }

            private double ParseUnary()
            {
                if (Eat("!")) return ParseUnary() == 0 ? 1 : 0;
                if (Eat("-")) return -ParseUnary();
                if (Eat("+")) return ParseUnary();
                if (Eat("("))
                {
                    double v = ParseTernary();
                    if (!Eat(")")) throw new FormatException("')' bekleniyordu");
                    return v;
                }
                if (AtEnd) throw new FormatException("ifade eksik");
                string s = _t[_i++];
                if (char.IsDigit(s[0]) || s[0] == '.')
                {
                    string n = s.TrimEnd('u', 'U', 'l', 'L', 'f', 'F');
                    double d;
                    if (n.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                    {
                        long h;
                        if (long.TryParse(n.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out h)) return h;
                    }
                    else if (double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
                    throw new FormatException("sayı okunamadı '" + s + "'");
                }
                if (char.IsLetter(s[0]) || s[0] == '_')
                {
                    // Bilinmeyen ad (tanımsız makro) C'de 0'dır; fonksiyon çağrısı gibi görünüyorsa gövdesini atla
                    if (Peek() == "(") { int depth = 0; do { if (Peek() == "(") depth++; else if (Peek() == ")") depth--; _i++; } while (depth > 0 && !AtEnd); }
                    return 0;
                }
                throw new FormatException("beklenmeyen '" + s + "'");
            }
        }
    }
}
