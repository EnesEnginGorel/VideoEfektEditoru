using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using SkiaSharp;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("RenderSandbox")]   // G82: yerleşim/yedek tip kontrolleri

namespace MyProject.Engine.Render
{
    /// <summary>
    /// G82-E2: seçilen gömülü yazı tipinde OLMAYAN karakterler için yedek tip. Sıra: seçilen tip → öteki gömülü tipler (önce NotoSans)
    /// → bilgisayardaki sistem yazı tipi (SKFontManager) → hiçbiri (kutu çıkar).
    ///
    /// Gömülü tipte bulunan metin bu sınıftan hiç etkilenmez (eski çizim yolu, bayt bayt aynı). Sistem yedeği yalnız
    /// AYNI makinede belirlenimlidir; bu yüzden kullanıcı uyarılır (<see cref="Report"/>).
    /// Karar yalnız (karakter, seçilen tip, kalınlık; Han harflerinde ayrıca yazının dili) bilgisine bağlıdır: çizim sırası ya da iş parçacığı sonucu değiştirmez.
    /// Bulunan sistem tipleri süreç boyunca saklanır ve dispose EDİLMEZ (paylaşılıyor).
    /// </summary>
    public static class GlyphFallback
    {
        /// <summary>Uyarı kodları (komut uyarısı bunlarla başlar).</summary>
        public const string FallbackWarning = "FONT_FALLBACK";
        public const string MissingWarning = "GLYPH_MISSING";

        private const int MaxListed = 10;

        /// <summary>Bir karakterin çizileceği tip. Face == null: seçilen (ana) tip.</summary>
        internal struct Choice
        {
            public SKTypeface Face;
            public string SystemFamily;   // sistem yedeğiyse ailesinin adı
            public bool Missing;          // hiçbir tipte yok
        }

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Choice> Cache = new Dictionary<string, Choice>(StringComparer.Ordinal);
        private static readonly Dictionary<string, SKFont> Probes = new Dictionary<string, SKFont>(StringComparer.Ordinal);

        /// <summary>text[index]'te başlayan kod noktasının UTF-16 uzunluğu: emoji gibi çiftler (surrogate) bölünmez.</summary>
        internal static int CharLength(string text, int index)
        {
            return char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]) ? 2 : 1;
        }

        private static int CodePoint(string text, int index, int length)
        {
            return length == 2 ? char.ConvertToUtf32(text[index], text[index + 1]) : text[index];
        }

        // Görünmeyen birleştiriciler (ZWJ, emoji biçim seçici vb.): kendi başlarına kutu da uyarı da üretmesin
        private static bool Invisible(int cp)
        {
            if (cp < 32 || (cp >= 0xFE00 && cp <= 0xFE0F) || (cp >= 0xE0000 && cp <= 0xE01EF)) return true;
            return cp == 0x200B || cp == 0x200C || cp == 0x200D || cp == 0x2060 || cp == 0xFEFF;
        }

        // Özel kullanım alanı: anlamı tipten tipe değişir, "benzer harf" diye sistemden almak rastgele bir simge gösterirdi
        private static bool PrivateUse(int cp)
        {
            return (cp >= 0xE000 && cp <= 0xF8FF) || cp >= 0xF0000;
        }

        private static bool Has(string fileName, int cp)
        {
            SKFont probe;
            if (!Probes.TryGetValue(fileName, out probe)) Probes[fileName] = probe = new SKFont(FontLibrary.Load(fileName), 16f);
            return probe.ContainsGlyph(cp);
        }

        // Han harfleri (Çince/Japonca ortak): aynı kod noktası dile göre farklı biçimde yazılır
        private static bool Han(int cp)
        {
            return (cp >= 0x3400 && cp <= 0x9FFF) || (cp >= 0xF900 && cp <= 0xFAFF) || (cp >= 0x20000 && cp <= 0x3FFFF);
        }

        /// <summary>
        /// Yazının BÜTÜNÜNDEN dil ipucu: kana varsa Japonca, hangul varsa Korece, yoksa Basitleştirilmiş Çince. İpucu olmadan sistem
        /// Han harflerine Japonca tip seçip onda olmayanları (这, 们…) başka tipten alıyordu: aynı cümlede iki ayrı kalınlık/biçim.
        /// </summary>
        internal static string Language(TextItem item)
        {
            string all = item.Words != null && item.Words.Count > 0 ? string.Concat(item.Words.Select(w => w.Text)) : item.Text ?? "";
            if (all.Any(ch => ch >= 0x3040 && ch <= 0x30FF)) return "ja";
            if (all.Any(ch => (ch >= 0xAC00 && ch <= 0xD7AF) || (ch >= 0x1100 && ch <= 0x11FF))) return "ko";
            return "zh-Hans";
        }

        internal static Choice Choose(string font, bool bold, int cp, string language = "zh-Hans")
        {
            if (!Han(cp)) language = null;
            lock (Gate)
            {
                string key = font + (bold ? "|b|" : "|r|") + language + "|" + cp.ToString(CultureInfo.InvariantCulture);
                Choice c;
                if (Cache.TryGetValue(key, out c)) return c;
                c = Find(font, bold, cp, language);
                Cache[key] = c;
                return c;
            }
        }

        private static Choice Find(string font, bool bold, int cp, string language)
        {
            string primary = FontLibrary.FileFor(font, bold);
            if (Has(primary, cp)) return new Choice();
            foreach (string other in new[] { "NotoSans", "Inter", "Anton", "BebasNeue" })
            {
                string file = FontLibrary.FileFor(other, bold);
                if (file != primary && Has(file, cp)) return new Choice { Face = FontLibrary.Load(file) };
            }
            if (!PrivateUse(cp))
            {
                SKTypeface system = SKFontManager.Default.MatchCharacter(null,
                    bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright,
                    language == null ? null : new[] { language }, cp);
                if (system != null)
                {
                    using (var probe = new SKFont(system, 16f))
                        if (probe.ContainsGlyph(cp)) return new Choice { Face = system, SystemFamily = system.FamilyName };
                }
            }
            return new Choice { Missing = true };
        }

        /// <summary>Metnin bir parçası: aynı tiple çizilen ardışık karakterler. Face == null: ana tip.</summary>
        internal sealed class Run
        {
            public int Start, Length;
            public SKTypeface Face;
            public float Width;   // yerleşimde ölçülür; çizim sonraki parçayı buradan başlatır
        }

        /// <summary>Metni yazı tipine göre parçalara ayırır. Her karakter ana tipte varsa NULL döner (eski yol aynen kullanılır).</summary>
        internal static List<Run> Split(string font, bool bold, string text, string language = "zh-Hans")
        {
            List<Run> runs = null;
            for (int i = 0; i < text.Length;)
            {
                int len = CharLength(text, i);
                int cp = CodePoint(text, i, len);
                SKTypeface face = null;
                bool follow = Invisible(cp) && runs != null;   // görünmez karakter önceki parçada kalır
                if (!follow && !Invisible(cp)) face = Choose(font, bold, cp, language).Face;
                if (runs == null && face != null)
                {
                    runs = new List<Run>();
                    if (i > 0) runs.Add(new Run { Start = 0, Length = i });
                }
                if (runs != null)
                {
                    Run last = runs.Count > 0 ? runs[runs.Count - 1] : null;
                    if (last != null && (follow || last.Face == face)) last.Length += len;
                    else runs.Add(new Run { Start = i, Length = len, Face = face });
                }
                i += len;
            }
            return runs;
        }

        /// <summary>
        /// Verilen metinler için kullanıcıya söylenecek uyarılar (yoksa boş liste): sistem yedeği kullanılan harfler ve hiçbir tipte olmayanlar.
        /// Metinlere büyük/küçük harf ayarı UYGULANMIŞ hâli verilmelidir (çizilen harfler).
        /// </summary>
        internal static List<KeyValuePair<string, MessageText>> Report(string font, bool bold, IEnumerable<string> texts, string language)
        {
            var system = new List<string>();
            var families = new List<string>();
            var missing = new List<string>();
            foreach (string text in texts)
            {
                for (int i = 0; i < (text ?? "").Length;)
                {
                    int len = CharLength(text, i);
                    int cp = CodePoint(text, i, len);
                    string s = text.Substring(i, len);
                    i += len;
                    if (Invisible(cp) || char.IsWhiteSpace(s, 0)) continue;
                    Choice c = Choose(font, bold, cp, language);
                    if (c.Missing) { if (!missing.Contains(s)) missing.Add(s); }
                    else if (c.SystemFamily != null)
                    {
                        if (!system.Contains(s)) system.Add(s);
                        if (!families.Contains(c.SystemFamily)) families.Add(c.SystemFamily);
                    }
                }
            }
            var result = new List<KeyValuePair<string, MessageText>>();
            if (system.Count > 0)
                result.Add(new KeyValuePair<string, MessageText>(FallbackWarning,
                    Msg.T("engine.glyph.systemFontWasUsed", "Yazıdaki şu harfler gömülü yazı tiplerinde yok: {0}. Bu bilgisayardaki {1} kullanıldı; başka bilgisayarda görünüm değişebilir.",
                        Listed(system), string.Join(", ", families.Select(f => "'" + f + "'")))));
            if (missing.Count > 0)
                result.Add(new KeyValuePair<string, MessageText>(MissingWarning,
                    Msg.T("engine.glyph.lettersAreInNoFont", "Yazıdaki şu harfler hiçbir yazı tipinde yok: {0}; kutu olarak çıkar; başka karakter kullanın.", Listed(missing))));
            return result;
        }

        // "你, 好"; özel alan karakteri gözle görünmez, kod numarasıyla yazılır
        private static MessageText Listed(List<string> chars)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < chars.Count && i < MaxListed; i++)
            {
                if (i > 0) sb.Append(", ");
                int cp = CodePoint(chars[i], 0, chars[i].Length);
                if (PrivateUse(cp)) sb.Append("U+").Append(cp.ToString("X4", CultureInfo.InvariantCulture));
                else sb.Append(chars[i]);
            }
            if (chars.Count > MaxListed) return Msg.Concat(sb.ToString(), Msg.T("engine.glyph.andMoreLetters", " (ve {0} harf daha)", chars.Count - MaxListed));
            return sb.ToString();
        }

        /// <summary>Bir yazı öğesinin çizilecek metinleri + stiline göre uyarıları (kod, mesaj).</summary>
        internal static List<KeyValuePair<string, MessageText>> Report(TextItem item)
        {
            TextStyleSpec spec = TextStyleSpec.Parse(item.Style, "style", new List<EngineError>());
            if (spec == null) return new List<KeyValuePair<string, MessageText>>();
            IEnumerable<string> raw = item.Words != null && item.Words.Count > 0 ? item.Words.Select(w => w.Text) : new[] { item.Text };
            return Report(spec.Font, spec.Bold, raw.Select(t => TextStyleSpec.ApplyCase(t, spec.Case)), Language(item));
        }
    }
}
