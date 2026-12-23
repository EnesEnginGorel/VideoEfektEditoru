using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Editor.Beats;
using MyProject.UI.Editor.Sfx;
using MyProject.UI.Effects;
using MyProject.UI.Export;
using MyProject.UI.Library;
using MyProject.UI.Packs;
using MyProject.UI.Presets;
using MyProject.UI.Projects;
using MyProject.UI.Settings;
using Newtonsoft.Json.Linq;

namespace PackUiSandbox
{
    /// <summary>
    /// G85: dil altyapısı ve editör dışındaki ekranların İngilizcesi. Bu sandbox'ta duruyor çünkü kütüphane, projeler, preset ve kombo
    /// pencereleri oturum açmış bir kullanıcı ve SQL ister; PackUiSandbox bunları zaten hazırlayıp temizliyor (ve en küçüklerinden biri).
    /// </summary>
    internal static partial class Program
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private static void TestLocalization()
        {
            string root = RepoRoot();
            JObject tr = JObject.Parse(File.ReadAllText(Path.Combine(root, @"MyProject.UI\Localization\tr.json"), Encoding.UTF8));
            JObject en = JObject.Parse(File.ReadAllText(Path.Combine(root, @"MyProject.UI\Localization\en.json"), Encoding.UTF8));
            var trMap = tr.Properties().ToDictionary(p => p.Name, p => (string)p.Value, StringComparer.Ordinal);
            var enMap = en.Properties().ToDictionary(p => p.Name, p => (string)p.Value, StringComparer.Ordinal);

            // 1. Sözlükler
            var keyDiff = KeyDiff(trMap, enMap);
            Check("G85-1. tr.json ve en.json aynı anahtar kümesi (" + trMap.Count + ")", keyDiff.Count == 0, string.Join(", ", keyDiff));
            var holders = PlaceholderDiff(trMap, enMap);
            Check("G85-2. {0} yer tutucuları iki dilde aynı", holders.Count == 0, string.Join(", ", holders));
            var empty = trMap.Concat(enMap).Where(p => string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key).ToList();
            Check("G85-3. boş metin yok", empty.Count == 0, string.Join(", ", empty));
            var turkishLetters = enMap.Where(p => Regex.IsMatch(p.Value, "[çğıöşüÇĞİÖŞÜ]")).Select(p => p.Key).ToList();
            Check("G85-4. İngilizce metinlerde Türkçe harf yok", turkishLetters.Count == 0, string.Join(", ", turkishLetters));
            var names = tr.Properties().Select(p => p.Name).ToList();
            Check("G85-5. anahtarlar alfabetik (Ordinal) sıralı", names.SequenceEqual(names.OrderBy(n => n, StringComparer.Ordinal))
                && en.Properties().Select(p => p.Name).SequenceEqual(names));

            var used = new HashSet<string>(StringComparer.Ordinal);
            var dynamicCalls = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(root, "MyProject.UI"), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(@"\obj\") || file.Contains(@"\bin\") || file.EndsWith("UiText.cs", StringComparison.Ordinal)
                    || file.EndsWith("KnownText.cs", StringComparison.Ordinal)) continue;   // KnownText anahtarı msg.* ön ekinden gelir (aşağıda denetlenir)
                string text = File.ReadAllText(file, Encoding.UTF8);
                foreach (Match m in Regex.Matches(text, @"UiText\.[TF]\(\s*(""([^""]*)"")?"))
                {
                    if (m.Groups[1].Success) used.Add(m.Groups[2].Value);
                    else dynamicCalls.Add(Path.GetFileName(file));
                }
            }
            // G87: motor metinlerinin anahtarları arayüzde değil motorda yazılır (Msg.T); arayüz onları EngineText ile okur
            foreach (string project in new[] { "MyProject.Engine", "MyProject.Effects" })
                foreach (string file in Directory.GetFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
                {
                    if (file.Contains(@"\obj\") || file.Contains(@"\bin\")) continue;
                    foreach (Match m in Regex.Matches(File.ReadAllText(file, Encoding.UTF8), @"Msg\.T\(\s*""(engine\.[^""]*)"""))
                        used.Add(m.Groups[1].Value);
                }
            // G93: "msg.*" kalıpları KnownText'te ön ekle okunur; Türkçe metni BLL/Helpers/Video kaynağında aynen geçmeli (kayarsa çeviri sessizce düşer)
            string layers = string.Concat(new[] { "MyProject.BLL", "MyProject.Helpers", "MyProject.Video" }
                .SelectMany(project => Directory.GetFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
                .Where(file => !file.Contains(@"\obj\") && !file.Contains(@"\bin\")).Select(file => File.ReadAllText(file, Encoding.UTF8)));
            foreach (var pair in trMap.Where(p => p.Key.StartsWith("msg.", StringComparison.Ordinal)))
                if (layers.Contains(Regex.Split(pair.Value, @"\{\d\}|\n")[0].Replace("\"", "\\\"")) || pair.Key.StartsWith("msg.statusUpdated", StringComparison.Ordinal))
                    used.Add(pair.Key);
            Check("G85-6. UiText.T/F çağrılarının anahtarı hep düz metin", dynamicCalls.Count == 0, string.Join(", ", dynamicCalls));
            var missing = MissingKeys(used, trMap);
            Check("G85-7. kodda kullanılan " + used.Count + " anahtarın hepsi JSON'da", missing.Count == 0, string.Join(", ", missing));
            var unused = trMap.Keys.Where(k => !used.Contains(k)).ToList();
            Check("G85-8. kullanılmayan anahtar yok", unused.Count == 0, string.Join(", ", unused));

            // Bilerek boz: denetimler gerçekten KALDI üretebiliyor mu?
            Check("G85-9. bilerek-boz: eksik anahtar yakalanıyor", MissingKeys(new[] { "yok.boyle" }, trMap).Count == 1);
            Check("G85-10. bilerek-boz: farklı yer tutucu yakalanıyor",
                PlaceholderDiff(new Dictionary<string, string> { { "a", "{0} x {1}" } }, new Dictionary<string, string> { { "a", "{0} x" } }).Count == 1);
            using (var narrow = new Form { ClientSize = new Size(300, 100) })
            {
                narrow.Controls.Add(new RoundButton { Text = "Çok uzun bir düğme yazısı", Width = 60, Height = 32 });
                narrow.Opacity = 0;
                narrow.Show();
                Check("G85-11. bilerek-boz: dar düğme kesik sayılıyor", ClippedTexts(narrow).Count == 1);
            }

            // 2. Ayar
            UiText.LoadSaved();
            string original = File.Exists(UserSettings.PathOverride) ? File.ReadAllText(UserSettings.PathOverride) : null;
            if (File.Exists(UserSettings.PathOverride)) File.Delete(UserSettings.PathOverride);
            UiText.LoadSaved();
            Check("G85-12. kayıt yokken dil Türkçe", UiText.Language == UiLanguage.Turkish && UiText.T("export.start") == "Başlat");
            File.WriteAllText(UserSettings.PathOverride, "{ bozuk");
            UiText.LoadSaved();
            Check("G85-13. bozuk ayar dosyası → Türkçe", UiText.Language == UiLanguage.Turkish);
            UiTheme.SetTheme(ThemeKind.Light);
            UiText.SetLanguage(UiLanguage.English);
            Check("G85-14. kaydet/yükle: İngilizce saklanıyor, tema korunuyor",
                UserSettings.LoadLanguage() == UiLanguage.English && UserSettings.LoadTheme() == ThemeKind.Light && UiText.T("export.start") == "Start");
            Check("G85-15. olmayan anahtar: anahtarın kendisi, istisna yok", UiText.T("yok.boyle") == "yok.boyle" && UiText.F("yok.boyle", 1) == "yok.boyle");
            UiTheme.SetTheme(ThemeKind.Dark);

            // 3. Ana menü düğmesi (gerçek tık)
            UiText.SetLanguage(UiLanguage.Turkish);
            var notices = new List<string>();
            var previousNotice = MainMenuExtras.ShowLanguageNotice;
            MainMenuExtras.ShowLanguageNotice = notices.Add;
            // TopMost + görünür: WinForms Click, ekran noktasındaki pencereye bakar
            using (var menu = new Form { ClientSize = new Size(300, 60), StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), TopMost = true, ShowInTaskbar = false })
            {
                Button toggle = MainMenuExtras.AddLanguageToggle(menu);
                menu.Show();
                string before = toggle.Text;
                var at = (IntPtr)(((toggle.Height / 2) << 16) | (toggle.Width / 2));
                SendMessage(toggle.Handle, 0x200, IntPtr.Zero, at);
                SendMessage(toggle.Handle, 0x201, (IntPtr)1, at);
                SendMessage(toggle.Handle, 0x202, IntPtr.Zero, at);
                Application.DoEvents();
                Check("G85-16. dil düğmesi: \"Dil: Türkçe\" → tık → \"Language: English\", iki dilli bilgi bir kez (" + before + " → " + toggle.Text + ")",
                    before == "Dil: Türkçe" && toggle.Text == "Language: English" && notices.Count == 1
                    && notices[0].Contains("yeniden açılınca") && notices[0].Contains("Language changed"));
            }
            MainMenuExtras.ShowLanguageNotice = previousNotice;

            // 4. Pencereler: İngilizce (kapı) ve %40 uzatılmış Türkçe (bilgi)
            string outDir = Path.Combine(Path.GetTempPath(), "PackUiSandbox");
            Directory.CreateDirectory(outDir);
            UiText.SetLanguage(UiLanguage.English);
            foreach (var w in Windows())
                Inspect(w.Key, w.Value, "İngilizce", true, null);
            foreach (ThemeKind kind in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(kind);
                foreach (var w in Windows().Where(x => x.Key == "export" || x.Key == "library" || x.Key == "projects" || x.Key.StartsWith("sfx") || x.Key == "snapcuts"))
                    Inspect(w.Key, w.Value, "İngilizce", false, Path.Combine(outDir, "g85_" + w.Key + "_" + kind.ToString().ToLowerInvariant() + ".png"));
            }
            UiTheme.SetTheme(ThemeKind.Dark);
            UiText.SetLanguage(UiLanguage.Turkish);
            UiText.TestTransform = s => s + new string('m', (int)Math.Ceiling(s.Length * 0.4));
            try
            {
                foreach (var w in Windows())
                    Inspect(w.Key, w.Value, "Türkçe +%40", false, null);
            }
            finally { UiText.TestTransform = null; }

            if (original != null) File.WriteAllText(UserSettings.PathOverride, original);
        }

        private static string RepoRoot()
        {
            var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "MyProject.sln"))) d = d.Parent;
            if (d == null) throw new InvalidOperationException("MyProject.sln bulunamadı.");
            return d.FullName;
        }

        private static List<string> KeyDiff(Dictionary<string, string> a, Dictionary<string, string> b)
        {
            return a.Keys.Where(k => !b.ContainsKey(k)).Concat(b.Keys.Where(k => !a.ContainsKey(k))).ToList();
        }

        private static List<string> PlaceholderDiff(Dictionary<string, string> a, Dictionary<string, string> b)
        {
            Func<string, string> holders = s => string.Join(",", Regex.Matches(s, @"\{\d+\}").Cast<Match>().Select(m => m.Value).Distinct().OrderBy(v => v));
            return a.Keys.Where(k => b.ContainsKey(k) && holders(a[k]) != holders(b[k])).ToList();
        }

        private static List<string> MissingKeys(IEnumerable<string> used, Dictionary<string, string> map)
        {
            return used.Where(k => !map.ContainsKey(k)).ToList();
        }

        private static IEnumerable<KeyValuePair<string, Func<Form>>> Windows()
        {
            Func<string, Func<Form>, KeyValuePair<string, Func<Form>>> w = (n, f) => new KeyValuePair<string, Func<Form>>(n, f);
            yield return w("export", () => new ExportDialog(SampleDocument(), new BuiltInEffectSource(), "demo.mp4"));
            yield return w("library", () => new KutuphanemForm());
            yield return w("projects", () => new ProjectsForm());
            yield return w("presets", () => new PresetManagerForm());
            yield return w("presetedit", () => new PresetEditForm());
            yield return w("combos", () => new PackManagerForm());
            yield return w("comboedit", () => new PackEditForm());
            yield return w("effects", () => new EffectManagerForm());
            yield return w("shader", () => new ShaderEditorForm());
            yield return w("glsl", () => new GlslImportForm());
            // T2b: ses efekti penceresi ve iki kesme penceresi
            yield return w("sfx", () => new SfxDialog("1,50 s", 7, null, null));
            yield return w("sfxcuts", () => new SfxOnCutsDialog(SampleDocument(), UiText.T("beats.scopeAll"), null, null));
            yield return w("shortcuts", () => new MyProject.UI.Editor.ShortcutsDialog(new MyProject.UI.Editor.ShortcutMap()));   // G86-1
            yield return w("snapcuts", () => new SnapCutsDialog(SampleDocument(), UiText.T("beats.scopeAll"), null));
        }

        private static ProjectDocument SampleDocument()
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new MyProject.Video.FrameRate(30, 1)), new BuiltInEffectSource(), null, 1);
            var r = s.Execute("setMedia", new JObject { ["path"] = "demo.mp4", ["fps"] = "30/1", ["durationMs"] = 4000, ["width"] = 1920, ["height"] = 1080 });
            if (!r.Ok) throw new InvalidOperationException("setMedia: " + string.Join("; ", r.Errors));
            return s.Snapshot();
        }

        private static void Inspect(string name, Func<Form> create, string language, bool gate, string png)
        {
            using (Form form = create())
            {
                form.StartPosition = FormStartPosition.Manual;
                form.ShowInTaskbar = false;
                form.Opacity = 0;
                form.Show();
                for (int i = 0; i < 20; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(25); }
                if (png != null)
                {
                    using (var bmp = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    Check("G85 PNG " + Path.GetFileName(png), File.Exists(png));
                }
                else
                {
                    List<string> clipped = ClippedTexts(form);
                    if (gate) Check("G85 " + language + " " + name + ": açılıyor, kesik yazı yok", clipped.Count == 0, string.Join(" | ", clipped));
                    else Console.WriteLine("BİLGİ  " + language + " " + name + ": " + (clipped.Count == 0 ? "hepsi sığıyor" : string.Join(" | ", clipped)));
                }
                form.Hide();
            }
        }

        /// <summary>Görünen kontrollerde metni kendisine sığmayanlar: "Tür 'metin' gereken/var".</summary>
        private static List<string> ClippedTexts(Control root)
        {
            var list = new List<string>();
            foreach (Control c in root.Controls)
            {
                if (!c.Visible) continue;
                Measure(c, list);
                list.AddRange(ClippedTexts(c));
            }
            return list;
        }

        private static void Measure(Control c, List<string> list)
        {
            var button = c as RoundButton;
            var toggle = c as ToggleSwitch;
            var tabs = c as SegmentedTabs;
            var card = c as CardPanel;
            var label = c as Label;
            var grid = c as DataGridView;
            const TextFormatFlags one = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

            if (button != null && !(button is IconButton) && button.Text.Length > 0)
            {
                int need = TextRenderer.MeasureText(button.Text, button.Font, new Size(int.MaxValue, button.Height), one).Width + 2 * UiTheme.Space2
                    + (button.Image == null ? 0 : button.Image.Width + UiTheme.IconGap);
                if (need > button.Width) list.Add("düğme '" + button.Text + "' " + need + ">" + button.Width);
            }
            else if (toggle != null && toggle.Text.Length > 0)
            {
                int need = UiTheme.FocusRingWidth + UiTheme.FocusRingGap + UiTheme.ToggleWidth + UiTheme.Space2
                    + TextRenderer.MeasureText(toggle.Text, toggle.Font, new Size(int.MaxValue, toggle.Height), one).Width;
                if (need > toggle.Width) list.Add("anahtar '" + toggle.Text + "' " + need + ">" + toggle.Width);
            }
            else if (tabs != null && !tabs.IconOnly)
            {
                if (tabs.PreferredWidth > tabs.Width) list.Add("sekmeler '" + string.Join("/", tabs.Items) + "' " + tabs.PreferredWidth + ">" + tabs.Width);
            }
            else if (card != null && card.HeaderText.Length > 0)
            {
                int need = 2 * UiTheme.Space3 + TextRenderer.MeasureText(card.HeaderText, UiTheme.BoldFont, new Size(int.MaxValue, 100), one).Width;
                if (need > card.Width) list.Add("kart '" + card.HeaderText + "' " + need + ">" + card.Width);
            }
            else if (label != null && label.Text.Length > 0 && !label.AutoEllipsis)
            {
                if (label.AutoSize)
                {
                    if (label.Parent != null && label.Right > label.Parent.ClientSize.Width + 1)
                        list.Add("etiket '" + label.Text + "' sağ " + label.Right + ">" + label.Parent.ClientSize.Width);
                }
                else if (label.Text.IndexOf('\n') < 0 && label.Height < 2 * label.Font.Height)
                {
                    int need = TextRenderer.MeasureText(label.Text, label.Font, new Size(int.MaxValue, label.Height), one).Width;
                    if (need > label.Width) list.Add("etiket '" + label.Text + "' " + need + ">" + label.Width);
                }
                else
                {
                    int need = TextRenderer.MeasureText(label.Text, label.Font, new Size(label.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                    if (need > label.Height + 2) list.Add("etiket '" + label.Text + "' yükseklik " + need + ">" + label.Height);
                }
            }
            else if (grid != null && grid.ColumnHeadersVisible)
            {
                foreach (DataGridViewColumn col in grid.Columns)
                {
                    if (!col.Visible) continue;
                    int need = TextRenderer.MeasureText(col.HeaderText, grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font, new Size(int.MaxValue, 100), one).Width;
                    if (need > col.Width) list.Add("sütun '" + col.HeaderText + "' " + need + ">" + col.Width);
                }
            }
        }
    }
}
