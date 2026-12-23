using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Tools;
using MyProject.UI;
using MyProject.UI.Settings;

namespace PackUiSandbox
{
    // G87: motorun hata metinleri arayüzün çeviri yardımcısıyla (EngineText) iki dilde de doğru çıkıyor mu. Örnek komutlar
    // EngineSandbox'takilerle aynı dosyadan gelir; Türkçenin eski hâliyle aynı olduğu orada denetlenir. Pencere açmaz.
    internal static partial class Program
    {
        private static void TestEngineLocalization()
        {
            var errors = new List<EngineError>();
            string baseJson = G87Samples.BaseDocument();
            foreach (KeyValuePair<string, string> sample in G87Samples.Commands())
            {
                var session = new EditorSession(ProjectDocument.Parse(baseJson).Document, new BuiltInEffectSource(), null, 42);
                errors.AddRange(session.Execute(sample.Value).Errors);
            }
            foreach (string document in G87Samples.Documents(baseJson)) errors.AddRange(ProjectDocument.Parse(document).Errors);

            var turkish = new List<KeyValuePair<MessageText, string>>();   // metin, Türkçesi
            foreach (EngineError e in errors)
            {
                turkish.Add(new KeyValuePair<MessageText, string>(e.MessageText, e.Message));
                if (e.HintText != null) turkish.Add(new KeyValuePair<MessageText, string>(e.HintText, e.Hint));
            }
            turkish = turkish.GroupBy(p => p.Value).Select(g => g.First()).ToList();

            string previousPath = UserSettings.PathOverride;
            string temp = Path.Combine(Path.GetTempPath(), "PackUiSandbox", "g87-settings.json");
            Directory.CreateDirectory(Path.GetDirectoryName(temp));
            try
            {
                UserSettings.PathOverride = temp;
                UiText.SetLanguage(UiLanguage.Turkish);
                List<string> changed = turkish.Where(p => EngineText.Of(p.Key) != p.Value).Select(p => p.Value).ToList();
                Check("G87-U1. Türkçe arayüzde motor metni aynen (" + turkish.Count + " ayrı metin)", turkish.Count >= 40 && changed.Count == 0, string.Join(" | ", changed.Take(3)));

                UiText.SetLanguage(UiLanguage.English);
                var report = new StringBuilder();
                var letters = new List<string>();
                var same = new List<string>();
                foreach (KeyValuePair<MessageText, string> p in turkish)
                {
                    string english = EngineText.Of(p.Key);
                    report.Append(p.Value).Append("\n    ").Append(english).Append('\n');
                    // örneklerdeki kullanıcı verisi (yazı içeriği, işaret adı, yazılan yanlış değerler) ve komut şemasının
                    // Türkçe argüman açıklamaları ("Description: …", raporda listeli) sayılmaz
                    string own = english.Replace("Merhaba dünya", "").Replace("vuruş", "").Replace("kırmızı", "").Replace("\"çok\"", "");
                    int description = own.IndexOf(". Description: ", StringComparison.Ordinal);
                    if (description >= 0) own = own.Substring(0, description);
                    if (Regex.IsMatch(own, "[çğıöşüÇĞİÖŞÜ]")) letters.Add(english);
                    if (english == p.Value && !LanguageNeutral(p.Value)) same.Add(p.Value);
                }
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "PackUiSandbox", "g87-english.txt"), report.ToString(), Encoding.UTF8);
                Check("G87-U2. İngilizce arayüzde Türkçe harfli hata metni yok", letters.Count == 0, letters.Count + " adet: " + string.Join(" | ", letters.Take(5)));
                Check("G87-U3. İngilizce arayüzde çevrilmemiş (Türkçesiyle aynı) hata metni yok", same.Count == 0, same.Count + " adet: " + string.Join(" | ", same.Take(5)));

                MessageText unknown = Msg.T("engine.yok.boyleAnahtar", "Sözlükte olmayan {0}.", "metin");
                Check("G87-U4. sözlükte olmayan anahtar Türkçesiyle görünür", EngineText.Of(unknown) == "Sözlükte olmayan metin.");
                Check("G87-U5. bilerek-boz: anahtarsız Türkçe metin İngilizcede yakalanır", Regex.IsMatch(EngineText.Of("Ölçü yok."), "[çğıöşüÇĞİÖŞÜ]"));
            }
            finally
            {
                UiText.SetLanguage(UiLanguage.Turkish);
                UserSettings.PathOverride = previousPath;
            }
        }

        /// <summary>İki dilde aynı olması doğal olan metin (yalnız komut yazımı / örnek).</summary>
        private static bool LanguageNeutral(string text)
        {
            return text.StartsWith("{", StringComparison.Ordinal);
        }
    }
}
