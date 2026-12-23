using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MyProject.UI
{
    /// <summary>
    /// BLL, yardımcı ve video katmanlarının Türkçe iletilerini arayüz diline çevirir (G93). O katmanlar DEĞİŞMEZ: ileti
    /// tr.json'daki "msg.*" kalıbına uyuyorsa aynı anahtarın en.json metniyle yazılır; tanınmayan ileti aynen döner.
    /// Türkçe arayüzde ileti olduğu gibi kalır.
    /// </summary>
    public static class KnownText
    {
        private static List<KeyValuePair<Regex, string>> _patterns;

        public static string Localize(string text)
        {
            if (string.IsNullOrEmpty(text) || UiText.Language == UiLanguage.Turkish) return text;
            if (_patterns == null) _patterns = Build();
            foreach (KeyValuePair<Regex, string> p in _patterns)
            {
                Match m = p.Key.Match(text);
                if (!m.Success) continue;
                // Yakalanan parça da tanınan bir ileti olabilir (parola politikasının maddeleri satır satır)
                object[] args = m.Groups.Cast<Group>().Skip(1).Select(g => (object)Parts(g.Value)).ToArray();
                return args.Length == 0 ? UiText.T(p.Value) : string.Format(UiText.T(p.Value), args);
            }
            return text;
        }

        // "• a\n• b": her madde ayrı tanınır
        private static string Parts(string value)
        {
            if (value.IndexOf("\n• ", StringComparison.Ordinal) < 0) return Localize(value);
            return string.Join("\n• ", value.Split(new[] { "\n• " }, StringSplitOptions.None).Select(Localize));
        }

        // Kalıptaki {0}, {1} yerine gelen her şey yakalanır; sabit metni uzun olan önce denenir (kısa kalıp uzununu yutmasın)
        private static List<KeyValuePair<Regex, string>> Build()
        {
            return UiText.TurkishStartingWith("msg.")
                .OrderByDescending(p => p.Value.Length)
                .Select(p => new KeyValuePair<Regex, string>(
                    new Regex(@"\A" + Regex.Replace(Regex.Escape(p.Value), @"\\\{\d\}", "(.*?)") + @"\z", RegexOptions.Singleline), p.Key))
                .ToList();
        }
    }
}
