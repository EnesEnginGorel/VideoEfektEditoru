using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G87: motor metinlerine çeviri anahtarı eklendi. Burada iki şey denetlenir: (1) Türkçe çıktı DEĞİŞMEDİ (döküm karşılaştırması),
    // (2) arayüz sözlüğü (tr.json/en.json) kaynaktaki her anahtarı taşıyor ve Türkçesi motorun kalıbıyla aynı.
    // Arayüzün çeviri yardımcısının İngilizce çıktısı PackUiSandbox'ta denetlenir.
    internal static partial class Program
    {
        private static void T_G87()
        {
            CultureInfo previous = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");   // döküm Türkçe Windows'ta alındı
            try
            {
                Dictionary<string, string> tr = G87Dictionary("g87.tr.json"), en = G87Dictionary("g87.en.json");

                // ---- 1) Türkçe çıktı bayt bayt aynı
                var messages = new List<MessageText>();
                var errorTexts = new HashSet<string>(StringComparer.Ordinal);
                var unaligned = new List<string>();
                Action<EngineError> take = e =>
                {
                    errorTexts.Add(e.Message);
                    messages.Add(e.MessageText);
                    if (e.HintText != null) messages.Add(e.HintText);
                };
                string now = G87Dump((name, r, s) =>
                {
                    foreach (EngineError e in r.Errors) take(e);
                    messages.AddRange(r.WarningItems);
                    if (!r.WarningItems.Select(w => w.Text).SequenceEqual(r.Warnings)) unaligned.Add(name);
                    foreach (CommandStep step in r.Steps)
                        if (!step.WarningItems.Select(w => w.Text).SequenceEqual(step.Warnings)) unaligned.Add(name + " (adım)");
                }, (name, r) => { foreach (EngineError e in r.Errors) take(e); });
                string[] oldLines = G87Resource("g87.baseline").Replace("\r", "").Split('\n'), newLines = now.Replace("\r", "").Split('\n');
                int diff = 0;
                while (diff < oldLines.Length && diff < newLines.Length && oldLines[diff] == newLines[diff]) diff++;
                bool same = diff == oldLines.Length && diff == newLines.Length;
                // Farklıysa yeni döküm yanına yazılır: farkı gözle inceleyip bilerek değiştiyse G87_baseline.txt güncellenir
                if (!same) File.WriteAllText(Path.Combine(Path.GetTempPath(), "G87_now.txt"), now, new UTF8Encoding(false));
                Check("G87-1. Türkçe çıktı değişiklikten önce alınan dökümle aynı (" + newLines.Length + " satır)", same,
                    same ? null : "ilk fark satır " + (diff + 1) + ": '" + (diff < oldLines.Length ? oldLines[diff] : "<yok>") + "' → '" + (diff < newLines.Length ? newLines[diff] : "<yok>") + "'");
                Check("G87-2. WarningItems, Warnings ile aynı sıra ve metinde", unaligned.Count == 0, string.Join(" | ", unaligned.Take(3)));
                Check("G87-3. örneklemde en az 40 ayrı hata iletisi (" + errorTexts.Count + ")", errorTexts.Count >= 40);

                // ---- 2) Kaynaktaki anahtarlar ↔ sözlükler
                var templates = new Dictionary<string, string>(StringComparer.Ordinal);
                var dynamic = new List<string>();
                var clashes = new List<string>();
                G87ScanSources(templates, dynamic, clashes);
                Check("G87-4. her Msg.T anahtarı düz metin", dynamic.Count == 0, string.Join(", ", dynamic));
                Check("G87-5. aynı anahtar iki farklı Türkçe kalıpla kullanılmıyor", clashes.Count == 0, string.Join(", ", clashes));
                List<string> noTr = templates.Keys.Where(k => !tr.ContainsKey(k)).ToList(), noEn = templates.Keys.Where(k => !en.ContainsKey(k)).ToList();
                Check("G87-6. " + templates.Count + " anahtarın hepsi tr.json ve en.json'da", templates.Count > 500 && noTr.Count == 0 && noEn.Count == 0,
                    "tr eksik: " + string.Join(", ", noTr.Take(5)) + " · en eksik: " + string.Join(", ", noEn.Take(5)));
                List<string> drift = templates.Where(p => tr.ContainsKey(p.Key) && tr[p.Key] != p.Value).Select(p => p.Key).ToList();
                Check("G87-7. tr.json'daki metin motordaki Türkçe kalıpla aynı", drift.Count == 0, string.Join(", ", drift.Take(5)));
                List<string> holders = templates.Keys.Where(k => tr.ContainsKey(k) && en.ContainsKey(k) && !G87Holders(tr[k]).SequenceEqual(G87Holders(en[k]))).ToList();
                Check("G87-8. yer tutucular iki dilde aynı", holders.Count == 0, string.Join(", ", holders.Take(5)));

                // ---- 3) Örneklerde üretilen metinler sözlükten aynen kurulabiliyor
                var broken = new List<string>();
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (MessageText m in messages)
                    if (G87Rebuild(m, tr, keys) != m.Text) broken.Add(m.Text);
                Check("G87-9. örnek metinler tr.json kalıplarından aynen kuruluyor (" + keys.Count + " ayrı anahtar)", broken.Count == 0, string.Join(" | ", broken.Take(3)));

                // ---- 4) bilerek-boz
                var bad = new Dictionary<string, string>(tr, StringComparer.Ordinal);
                bad["engine.common.validList"] = "{0} = {1}";
                Check("G87-10. bilerek-boz: değişen kalıp yakalanıyor", messages.Any(m => G87Rebuild(m, bad, keys) != m.Text));
                Check("G87-11. bilerek-boz: eksik yer tutucu yakalanıyor", !G87Holders("{0} ve {1}").SequenceEqual(G87Holders("{0}")));
            }
            finally { Thread.CurrentThread.CurrentCulture = previous; }
        }

        private static string G87Resource(string name)
        {
            using (Stream stream = typeof(Program).Assembly.GetManifestResourceStream(name))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                return reader.ReadToEnd();
        }

        private static Dictionary<string, string> G87Dictionary(string name)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in JObject.Parse(G87Resource(name))) map[pair.Key] = (string)pair.Value;
            return map;
        }

        private static List<string> G87Holders(string text)
        {
            return Regex.Matches(text, @"(?<!\{)\{(\d+)\}").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().OrderBy(v => v, StringComparer.Ordinal).ToList();
        }

        /// <summary>Metni arayüzün yaptığı gibi sözlükten yeniden kurar (Türkçe sözlükle sonuç motorun metnine eşit olmalı).</summary>
        private static string G87Rebuild(MessageText text, Dictionary<string, string> map, HashSet<string> keys)
        {
            if (text.Parts != null) return string.Join(G87Rebuild(text.Separator, map, keys), text.Parts.Select(p => G87Rebuild(p, map, keys)));
            string template;
            if (text.Key == null || !map.TryGetValue(text.Key, out template)) return text.Key == null ? text.Text : "<" + text.Key + " yok>";
            keys.Add(text.Key);
            if (text.Args.Count == 0) return template;
            return string.Format(CultureInfo.CurrentCulture, template, text.Args.Select(a => a is MessageText ? (object)G87Rebuild((MessageText)a, map, keys) : a).ToArray());
        }

        /// <summary>Engine ve Effects kaynaklarındaki Msg.T("anahtar", "kalıp", …) çağrıları.</summary>
        private static void G87ScanSources(Dictionary<string, string> templates, List<string> dynamic, List<string> clashes)
        {
            var root = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "MyProject.sln"))) root = root.Parent;
            if (root == null) throw new InvalidOperationException("MyProject.sln bulunamadı.");
            const string literal = "\"(?:[^\"\\\\]|\\\\.)*\"";
            var call = new Regex("Msg\\.T\\(\\s*(?<key>" + literal + ")\\s*,\\s*(?<tpl>" + literal + "(?:\\s*\\+\\s*" + literal + ")*|[A-Za-z_][\\w.]*)\\s*[,)]");
            foreach (string project in new[] { "MyProject.Engine", "MyProject.Effects" })
                foreach (string file in Directory.GetFiles(Path.Combine(root.FullName, project), "*.cs", SearchOption.AllDirectories))
                {
                    if (file.Contains("\\obj\\") || file.Contains("\\bin\\")) continue;
                    string source = File.ReadAllText(file, Encoding.UTF8);
                    int calls = Regex.Matches(source, "\\bMsg\\.T\\(").Count, found = 0;
                    foreach (Match m in call.Matches(source))
                    {
                        found++;
                        string key = Regex.Unescape(m.Groups["key"].Value.Trim('"'));
                        string raw = m.Groups["tpl"].Value;
                        string template = raw.StartsWith("\"", StringComparison.Ordinal)
                            ? string.Concat(Regex.Matches(raw, literal).Cast<Match>().Select(l => Regex.Unescape(l.Value.Substring(1, l.Value.Length - 2))))
                            : raw == "MissingMessage" ? AnalysisAccess.MissingMessage : raw == "AnalyzeHint" ? AnalysisAccess.AnalyzeHint
                            : raw == "FrameReadOutcome.Hint" ? MyProject.Video.FrameReadOutcome.Hint : null;
                        if (template == null) { dynamic.Add(key + " (kalıp " + raw + ")"); continue; }
                        string old;
                        if (templates.TryGetValue(key, out old) && old != template) clashes.Add(key);
                        templates[key] = template;
                    }
                    if (found != calls) dynamic.Add(Path.GetFileName(file) + ": " + (calls - found) + " çağrı okunamadı");
                }
        }
    }
}
