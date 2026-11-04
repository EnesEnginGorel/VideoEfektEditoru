using System.Collections.Generic;
using System.Text;

namespace MyProject.Effects.Glsl
{
    public enum GlslTokenKind
    {
        Whitespace,     // boşluk ve sekme (satır sonu hariç)
        Newline,        // "\n"
        LineComment,    // "// ..." satır sonuna kadar
        BlockComment,   // "/* ... */" (birden çok satır olabilir)
        String,         // "..." (GLSL'de yok ama metin korunmalı)
        Preprocessor,   // satırın ilk anlamlı karakteri '#' ise satır sonuna kadar ("\" ile devam eden satırlar dahil)
        Number,
        Identifier,
        Punct           // işleç ve noktalama: "(", "+=", "&&" ...
    }

    /// <summary>Tek sözcük (jeton): türü, metni ve girdideki 1 tabanlı satırı.</summary>
    public sealed class GlslToken
    {
        public GlslTokenKind Kind { get; internal set; }
        public string Text { get; internal set; }
        /// <summary>Jetonun başladığı satır (girdide, 1 tabanlı).</summary>
        public int Line { get; internal set; }

        /// <summary>Kod açısından anlamlı mı (boşluk, satır sonu ve yorum değil).</summary>
        public bool IsCode
        {
            get
            {
                return Kind != GlslTokenKind.Whitespace && Kind != GlslTokenKind.Newline
                    && Kind != GlslTokenKind.LineComment && Kind != GlslTokenKind.BlockComment;
            }
        }

        public bool Is(string text) { return Text == text; }

        public override string ToString() { return Kind + " '" + Text + "' (satır " + Line + ")"; }
    }

    /// <summary>
    /// GLSL metnini jetonlara ayırır. Jetonların metinleri art arda yazılınca girdinin AYNISI çıkar (hiçbir karakter kaybolmaz):
    /// dönüştürücü yalnız değiştirmek istediği jetonun metnini değiştirir, yorumlar ve boşluklar olduğu gibi kalır.
    /// Neden regex ile "vec2" → "float2" değil? Çünkü düz metin değiştirme yorumun içindeki "vec2"yi, "myvec2" adlı değişkeni
    /// ya da bir dizgeyi de bozar. Jetonlayıcı her sözcüğün NE olduğunu bilir: yalnız Identifier jetonu tam olarak "vec2" ise değişir.
    /// </summary>
    public static class GlslLexer
    {
        // Uzundan kısaya: önce "<<=" denenir, sonra "<<", sonra "<"
        private static readonly string[] Operators =
        {
            "<<=", ">>=",
            "++", "--", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "==", "!=", "<=", ">=", "&&", "||", "^^", "<<", ">>"
        };

        /// <summary>Metni jetonlara ayırır. Satır sonları önce "\n"e çevrilir.</summary>
        public static List<GlslToken> Tokenize(string source)
        {
            string s = (source ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            var list = new List<GlslToken>();
            int i = 0, line = 1;
            bool lineStart = true;   // bu satırda henüz anlamlı karakter görülmedi ('#' önişlemci için)

            while (i < s.Length)
            {
                char c = s[i];
                int start = i;
                GlslTokenKind kind;

                if (c == '\n')
                {
                    i++;
                    kind = GlslTokenKind.Newline;
                }
                else if (c == ' ' || c == '\t' || c == '\f' || c == '\v')
                {
                    while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\f' || s[i] == '\v')) i++;
                    kind = GlslTokenKind.Whitespace;
                }
                else if (c == '/' && Peek(s, i + 1) == '/')
                {
                    while (i < s.Length && s[i] != '\n') i++;
                    kind = GlslTokenKind.LineComment;
                }
                else if (c == '/' && Peek(s, i + 1) == '*')
                {
                    int end = s.IndexOf("*/", i + 2, System.StringComparison.Ordinal);
                    i = end < 0 ? s.Length : end + 2;   // kapanmamış yorum metnin sonuna kadar sürer
                    kind = GlslTokenKind.BlockComment;
                }
                else if (c == '"')
                {
                    i++;
                    while (i < s.Length && s[i] != '"' && s[i] != '\n')
                    {
                        if (s[i] == '\\' && i + 1 < s.Length) i++;
                        i++;
                    }
                    if (i < s.Length && s[i] == '"') i++;
                    kind = GlslTokenKind.String;
                }
                else if (c == '#' && lineStart)
                {
                    // Önişlemci satırı: "\" ile biten satır bir sonrakine devam eder
                    while (i < s.Length && s[i] != '\n')
                    {
                        if (s[i] == '\\' && Peek(s, i + 1) == '\n') i++;
                        i++;
                    }
                    kind = GlslTokenKind.Preprocessor;
                }
                else if (char.IsDigit(c) || (c == '.' && char.IsDigit(Peek(s, i + 1))))
                {
                    i = ReadNumber(s, i);
                    kind = GlslTokenKind.Number;
                }
                else if (IsIdentStart(c))
                {
                    while (i < s.Length && IsIdentPart(s[i])) i++;
                    kind = GlslTokenKind.Identifier;
                }
                else
                {
                    string op = null;
                    foreach (string o in Operators)
                        if (string.CompareOrdinal(s, i, o, 0, o.Length) == 0) { op = o; break; }
                    i += op != null ? op.Length : 1;
                    kind = GlslTokenKind.Punct;
                }

                string text = s.Substring(start, i - start);
                list.Add(new GlslToken { Kind = kind, Text = text, Line = line });
                foreach (char ch in text) if (ch == '\n') line++;

                if (kind == GlslTokenKind.Newline) lineStart = true;
                else if (kind != GlslTokenKind.Whitespace && kind != GlslTokenKind.BlockComment) lineStart = false;
                if (kind == GlslTokenKind.BlockComment && text.IndexOf('\n') >= 0) lineStart = false;
            }
            return list;
        }

        /// <summary>Jetonları yeniden metne çevirir (Tokenize'ın tersi).</summary>
        public static string Join(IEnumerable<GlslToken> tokens)
        {
            var sb = new StringBuilder();
            foreach (var t in tokens) sb.Append(t.Text);
            return sb.ToString();
        }

        private static char Peek(string s, int i) { return i < s.Length ? s[i] : '\0'; }

        private static bool IsIdentStart(char c) { return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_'; }

        private static bool IsIdentPart(char c) { return IsIdentStart(c) || (c >= '0' && c <= '9'); }

        /// <summary>"12", "0.5", ".5", "1e-3", "2.0f", "0x1F", "3u"</summary>
        private static int ReadNumber(string s, int i)
        {
            if (s[i] == '0' && (Peek(s, i + 1) == 'x' || Peek(s, i + 1) == 'X'))
            {
                i += 2;
                while (i < s.Length && System.Uri.IsHexDigit(s[i])) i++;
            }
            else
            {
                while (i < s.Length && char.IsDigit(s[i])) i++;
                if (i < s.Length && s[i] == '.') { i++; while (i < s.Length && char.IsDigit(s[i])) i++; }
                if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
                {
                    int j = i + 1;
                    if (j < s.Length && (s[j] == '+' || s[j] == '-')) j++;
                    if (j < s.Length && char.IsDigit(s[j]))
                    {
                        i = j;
                        while (i < s.Length && char.IsDigit(s[i])) i++;
                    }
                }
            }
            while (i < s.Length && (s[i] == 'f' || s[i] == 'F' || s[i] == 'u' || s[i] == 'U' || s[i] == 'l' || s[i] == 'L')) i++;
            return i;
        }
    }
}
