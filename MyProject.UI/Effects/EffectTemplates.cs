using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MyProject.UI.Effects
{
    /// <summary>
    /// Shader editörünün başlangıç metinleri: boş şablon ve yerleşik efektin kopyası. Saf metin işi; DB ve form yok.
    /// Şablon docs\EFEKT_YAZMA.md §2 "Tam örnek" yapısındadır ama çalışma anında o dosya OKUNMAZ (kod içinde gömülü).
    /// </summary>
    public static class EffectTemplates
    {
        public const string DefaultCode = "benim_efektim";

        private const string Template = @"/*{
  ""schemaVersion"": 1,
  ""code"": ""benim_efektim"",
  ""name"": ""Benim efektim"",
  ""category"": ""Genel"",
  ""description"": ""Satırları yana kaydırıp görüntüyü dalgalandırır; kendi efektini yazmaya başlangıç şablonu."",
  ""blend"": ""normal"",
  ""envelope"": { ""attackMs"": 40, ""holdMs"": 0, ""decayMs"": 400, ""curve"": ""exp"" }
}*/
// Görsel: tepe anında her satır bir sin dalgasıyla yana kayar; uEnv düştükçe görüntü eski haline döner.
uniform shader image;
uniform float2 uResolution;
uniform float uTime;
uniform float uEnv;
uniform float uIntensity;
uniform float amplitude;   // @label ""Genlik (px)"" @unit px @min 0 @max 80 @default 20 @desc ""Satırların en büyük yana kayma miktarı.""

half4 main(float2 p) {
    float a = amplitude * uEnv * uIntensity;                          // kayma = parametre x zarf x şiddet; uEnv = 0 iken kayma yok
    float dx = a * sin(p.y / uResolution.y * 40.0 + uTime * 20.0);    // her satır kendi yüksekliğine göre sağa ya da sola gider
    return image.eval(p + float2(dx, 0.0));                           // kaymış konumdaki rengi al
}
";

        // Üst bilgi bloğu: dosyanın başındaki /*{ ... }*/ (EffectDescriptor ile aynı kural)
        private static readonly Regex Header = new Regex(@"\A(\s*/\*\s*\{)(.*?)(\}\s*\*/)", RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex CodeField = new Regex(@"(""code""\s*:\s*"")[^""]*("")", RegexOptions.Compiled);
        private static readonly Regex NameField = new Regex(@"(""name""\s*:\s*"")((?:[^""\\]|\\.)*)("")", RegexOptions.Compiled);

        /// <summary>Yeni efekt şablonu; kod "benim_efektim", varsa "benim_efektim_2", "_3"… (existingCodes: kullanıcının kodları, "user/" öneksiz).</summary>
        public static string NewEffectText(IEnumerable<string> existingCodes)
        {
            string code = UniqueCode(DefaultCode, "_", existingCodes);
            return Template.Replace("\r\n", "\n").Replace("\"code\": \"" + DefaultCode + "\"", "\"code\": \"" + code + "\"");
        }

        /// <summary>
        /// Efektin kopyası: yalnız üst bilgide "code" → "&lt;kod&gt;_kopya" (varsa "_kopya2"…) ve "name" → "&lt;ad&gt; (kopya)"; gövde aynı kalır.
        /// </summary>
        public static string CopyText(string sksl, IEnumerable<string> existingCodes)
        {
            if (sksl == null) return null;
            sksl = sksl.Replace("\r\n", "\n");
            Match header = Header.Match(sksl);
            if (!header.Success) return sksl;

            string body = header.Groups[2].Value;
            Match codeMatch = CodeField.Match(body);
            string baseCode = "efekt";
            if (codeMatch.Success)
            {
                Match whole = Regex.Match(body, "\"code\"\\s*:\\s*\"([^\"]*)\"");
                baseCode = whole.Groups[1].Value;
            }
            string newCode = UniqueCode(baseCode + "_kopya", "", existingCodes);

            body = CodeField.Replace(body, m => m.Groups[1].Value + newCode + m.Groups[2].Value, 1);
            body = NameField.Replace(body, m => m.Groups[1].Value + m.Groups[2].Value + " (kopya)" + m.Groups[3].Value, 1);
            return header.Groups[1].Value + body + header.Groups[3].Value + sksl.Substring(header.Length);
        }

        /// <summary>first, yoksa first+separator+2, +3… (existing karşılaştırması büyük/küçük harf duyarsız).</summary>
        public static string UniqueCode(string first, string separator, IEnumerable<string> existing)
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (existing != null) foreach (string c in existing) taken.Add(c);
            if (!taken.Contains(first)) return first;
            for (int n = 2; ; n++)
            {
                string candidate = first + separator + n;
                if (!taken.Contains(candidate)) return candidate;
            }
        }
    }
}
