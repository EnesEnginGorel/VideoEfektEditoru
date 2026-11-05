using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using Newtonsoft.Json.Linq;

namespace PresetUiSandbox
{
    // G57-A: ParamPanel — seçim sekmeleri/açılır liste, tamsayı kaydırıcı, "Gelişmiş ▸", hızlı stil şeridi + 🎲 Zar, küçük resimler. Gerçek fare yolu (WM_ mesajı).
    internal static partial class Program
    {
        private const int WM_LBUTTONUP_G57 = 0x0202, WM_LBUTTONDOWN_G57 = 0x0201;

        private static EffectDescriptor G57Descriptor(string code)
        {
            return BuiltInEffects.LoadAll().First(e => e.Code == code).Descriptor;
        }

        /// <summary>Kontrolün ortasına gerçek fare tıklaması (basma + bırakma) gönderir.</summary>
        private static void G57Click(Control c)
        {
            int x = c.Width / 2, y = c.Height / 2;
            SendMouse(c, 0x0200, 0, x, y);   // WM_MOUSEMOVE: önce imleç kontrolün üstüne gelir (Button, "fare üstünde" durumunu buradan öğrenir)
            SendMouse(c, WM_LBUTTONDOWN_G57, 1, x, y);
            SendMouse(c, WM_LBUTTONUP_G57, 0, x, y);
        }

        private static void RunG57Checks()
        {
            Console.WriteLine();
            Console.WriteLine("== G57-A. ParamPanel: çeşit, adet, Gelişmiş, hızlı stil, zar");
            EffectDescriptor sparks = G57Descriptor("sparks"), shock = G57Descriptor("shockring"), shake = G57Descriptor("shake"), invert = G57Descriptor("invert");

            UiTheme.SetTheme(ThemeKind.Dark);
            using (var f = new Form { Text = "G57-A", Width = 440, Height = 900 })
            using (var panel = new ParamPanel { Dock = DockStyle.Fill, ShowStyles = true })
            {
                f.Controls.Add(panel);
                UiTheme.Apply(f);
                var styleEvents = new List<string>();
                var diceEvents = new List<int>();
                panel.StyleRequested += (s, e) => { styleEvents.Add(e.StyleName); panel.ApplyStyle(e.StyleName); };
                panel.DiceRequested += (s, e) => { diceEvents.Add(e.Seed); panel.RollDice(e.Seed); };
                var changes = 0;
                panel.ValuesChanged += (s, e) => changes++;
                panel.Bind(sparks, null);
                f.Show();
                Pump(() => false, 150);

                // ---- çeşit / seçim
                Check("G57-1. sparks: 'Çeşit' 5 seçenekli → açılır liste (RoundComboBox), sekme değil", panel.GetChoiceCombo("kind") != null && panel.GetChoiceTabs("kind") == null && panel.GetChoiceCombo("kind").Items.Count == 5);
                panel.SetChoiceIndex("kind", 1);
                Check("G57-2. çeşit değişince ValuesChanged + GetValues kind = 1 (Konfeti)", changes > 0 && (double)panel.GetValues()["params"]["kind"] == 1, panel.GetValues().ToString());
                Check("G57-3. seçim satırı en üstte (şeritten sonra ilk parametre): ChoiceParamNames[0] = kind", panel.ChoiceParamNames.Count == 1 && panel.ChoiceParamNames[0] == "kind");
                Check("G57-4. FloatParamNames seçim parametresini İÇERMEZ (kaydırıcı değil)", !panel.FloatParamNames.Contains("kind") && panel.FloatParamNames.Contains("count"));

                // ---- tamsayı
                ScrubSlider count = panel.GetSlider("count");
                Check("G57-5. 'Adet' tamsayı kaydırıcı: 8–64, adım 1, ondalık yok", count != null && count.Minimum == 8 && count.Maximum == 64 && count.Step == 1 && count.Decimals == 0);
                count.Value = 47.6;
                Check("G57-6. Adet 47,6 → GetValues tam sayı (48)", (double)panel.GetValues()["params"]["count"] == 48, panel.GetValues()["params"]["count"].ToString());

                // ---- Gelişmiş ▸
                Check("G57-7. Gelişmiş: yayılma/yön/ömür/yerçekimi/merkez gelişmiş listesinde; başlangıçta KAPALI (satırlar gizli)",
                    panel.AdvancedToggleRow != null && !panel.AdvancedOpen && new[] { "cx", "cy", "gravity", "spread", "dir", "life" }.All(n => panel.AdvancedParamNames.Contains(n) && !panel.IsParamRowShown(n)) && panel.IsParamRowShown("speed"));
                int closedHeight = panel.ParamsHeight;
                G57Click(panel.AdvancedToggleRow);   // GERÇEK fare yolu
                Pump(() => false, 60);
                Check("G57-8. 'Gelişmiş ▸'a tıklayınca bölüm AÇILIR; satırlar görünür, içerik yüksekliği artar", panel.AdvancedOpen && panel.IsParamRowShown("spread") && panel.ParamsHeight > closedHeight, closedHeight + " → " + panel.ParamsHeight);
                G57Click(panel.AdvancedToggleRow);
                Check("G57-9. bir kez daha tıklayınca KAPANIR (satırlar yine gizli)", !panel.AdvancedOpen && !panel.IsParamRowShown("spread") && panel.ParamsHeight == closedHeight);
                panel.AdvancedOpen = true;

                // ---- hızlı stiller
                Check("G57-10. Hızlı stil şeridi görünür: 5 kart (stil adları) + 🎲 düğmesi", panel.StyleStripVisible && panel.StyleCardCount == 5 && panel.DiceButton != null &&
                    new[] { "Kaynak ateşi", "Konfeti patlaması", "Kar yağışı", "Kor yükselişi", "Altın yağmur" }.SequenceEqual(Enumerable.Range(0, 5).Select(i => panel.GetStyleCard(i).StyleName)));
                bool thumbsReady = Pump(() => Enumerable.Range(0, 5).All(i => panel.GetStyleCard(i).HasThumb), 20000);
                Check("G57-11. Küçük resimler ARKA PLANDA üretildi (kartların hepsi hazır) ve UI iş parçacığı kilitlenmedi", thumbsReady);

                // bir karta GERÇEK fareyle tıkla
                StyleCard snow = Enumerable.Range(0, 5).Select(i => panel.GetStyleCard(i)).First(c => c.StyleName == "Kar yağışı");
                G57Click(snow);
                Pump(() => false, 100);
                JObject v = panel.GetValues();
                Check("G57-12. 'Kar yağışı' kartına tıklayınca StyleRequested tetiklendi ve değerler stilin değerleri (çeşit 3, adet 40, yön 90, zarf 1400 ms)",
                    styleEvents.SequenceEqual(new[] { "Kar yağışı" }) && (double)v["params"]["kind"] == 3 && (double)v["params"]["count"] == 40 && (double)v["params"]["dir"] == 90 && (int)v["envelope"]["decayMs"] == 1400, v.ToString());
                Check("G57-13. stilde olmayan ayar (ömür) korunur", (double)v["params"]["life"] == 1.0);

                // ---- zar
                panel.Bind(sparks, null);
                panel.DiceButton.PerformClick();   // RoundButton (Button) tıklamayı imlecin gerçek konumuna bağlar; gerçek fare yolu RoundButton testlerinde (G35) sınanır
                JObject d1 = panel.GetValues();
                panel.Bind(sparks, null);
                panel.RollDice(1);
                JObject d1b = panel.GetValues();
                panel.DiceButton.PerformClick();
                JObject d2 = panel.GetValues();
                Check("G57-14. 🎲 tıklama: DiceRequested tohum 1 sonra 2; aynı tohum (1) panele yerel uygulanınca AYNI değerler", diceEvents.Take(2).SequenceEqual(new[] { 1, 2 }) &&
                    JToken.DeepEquals(d1["params"], d1b["params"]) && !JToken.DeepEquals(d1["params"], d2["params"]), diceEvents.Count + " olay");
                bool inRange = true;
                foreach (EffectParam p in sparks.Params.Where(p => p.HasDice))
                {
                    double x = (double)d2["params"][p.Name];
                    if (x < p.DiceMin - 1e-6 || x > p.DiceMax + 1e-6) inRange = false;
                }
                Check("G57-15. zarlı değerler @dice aralığında; renk (zarsız) değişmedi", inRange && (string)d2["params"]["color"] == "#FFC04A");
                panel.AdvancedOpen = false;   // tercih oturum boyunca kalıcıdır: sonraki kontroller kapalı başlasın
                f.Close();
            }

            // ---- seçim sekmeleri (≤ 4 seçenek) ve gerçek fare ile seçme
            using (var f = new Form { Text = "G57-A sekmeler", Width = 440, Height = 700 })
            using (var panel = new ParamPanel { Dock = DockStyle.Fill, ShowStyles = true })
            {
                f.Controls.Add(panel);
                UiTheme.Apply(f);
                panel.Bind(shock, null);
                f.Show();
                Pump(() => false, 100);
                SegmentedTabs tabs = panel.GetChoiceTabs("kind");
                Check("G57-16. shockring: 'Çeşit' 3 seçenekli → SegmentedTabs (Tek · Çift · Dalgalı), varsayılan Tek", tabs != null && tabs.Items.Count == 3 && tabs.SelectedIndex == 0 && panel.GetChoiceCombo("kind") == null);
                Rectangle pill = tabs.PillRect(2);
                int cx = pill.Left + pill.Width / 2, cy = pill.Top + pill.Height / 2;
                SendMouse(tabs, WM_LBUTTONDOWN_G57, 1, cx, cy);
                SendMouse(tabs, WM_LBUTTONUP_G57, 0, cx, cy);
                Check("G57-17. gerçek fare ile 'Dalgalı' sekmesi seçilir → GetValues kind = 2", tabs.SelectedIndex == 2 && (double)panel.GetValues()["params"]["kind"] == 2);
                f.Close();
            }

            // ---- Gelişmiş tercihi efekt koduna göre hatırlanır
            using (var f = new Form { Text = "G57-A hatırla", Width = 440, Height = 700 })
            using (var panel = new ParamPanel { Dock = DockStyle.Fill })
            {
                f.Controls.Add(panel);
                UiTheme.Apply(f);
                panel.Bind(shake, null);
                panel.AdvancedOpen = true;
                panel.Bind(sparks, null);
                Check("G57-18. başka efekte geçince 'Gelişmiş' o efektin kendi tercihini kullanır (sparks kapalı)", panel.AdvancedToggleRow != null && !panel.AdvancedOpen);
                panel.Bind(shake, null);
                Check("G57-19. shake'e dönünce 'Gelişmiş' AÇIK hatırlanır (efekt koduna göre, oturum boyunca)", panel.AdvancedOpen && panel.IsParamRowShown("frequency"));
                panel.AdvancedOpen = false;
                f.Close();
            }

            // ---- bilerek-boz
            using (var f = new Form { Text = "G57-A bilerek-boz", Width = 440, Height = 700 })
            using (var panel = new ParamPanel { Dock = DockStyle.Fill })
            {
                f.Controls.Add(panel);
                UiTheme.Apply(f);
                panel.Bind(sparks, null);
                Check("bilerek-boz: ShowStyles kapalıyken (varsayılan) stil şeridi ve 🎲 YOK; ItemInspector gibi dinleyicisiz kullanımda ölü düğme çıkmaz", !panel.StyleStripVisible && panel.StyleCardCount == 0 && panel.DiceButton == null);
                Check("bilerek-boz: olmayan stil adı uygulanamaz (false), değerler değişmez", !panel.ApplyStyle("Yok böyle stil") && (double)panel.GetValues()["params"]["kind"] == 0);
                panel.ShowStyles = true;
                panel.Bind(invert, null);
                Check("bilerek-boz: stili ve zarı olmayan efektte (invert) şerit GÖRÜNMEZ, Gelişmiş başlığı da yok", !panel.StyleStripVisible && panel.DiceButton == null && panel.AdvancedToggleRow == null);
                panel.Bind(sparks, null);
                Check("bilerek-boz: aynı panel sparks'a dönünce şerit geri gelir (kalıcı şerit doğru kurulur)", panel.StyleStripVisible && panel.StyleCardCount == 5);
                panel.SetChoiceIndex("kind", 4);
                panel.Bind(sparks, panel.GetValues());
                Check("Seçim değeri Bind ile gidip gelir (kind = 4 Kor)", panel.GetChoiceIndex("kind") == 4);
                f.Close();
            }

            RunG57Screens(sparks);
        }

        private static void RunG57Screens(EffectDescriptor sparks)
        {
            string dir = Path.Combine(Path.GetTempPath(), "PresetUiSandbox");
            Directory.CreateDirectory(dir);
            foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(theme);
                string suffix = ThemeSuffix(theme);
                using (var f = new Form { Text = "Kıvılcımlar — G57-A", Width = 440, Height = 1330 })
                using (var panel = new ParamPanel { Dock = DockStyle.Fill, ShowStyles = true })
                {
                    f.Controls.Add(panel);
                    UiTheme.Apply(f);
                    panel.StyleRequested += (s, e) => panel.ApplyStyle(e.StyleName);
                    panel.Bind(sparks, JObject.Parse("{\"params\":{\"kind\":1,\"count\":56}}"));
                    panel.AdvancedOpen = true;
                    f.Show();
                    Pump(() => Enumerable.Range(0, panel.StyleCardCount).All(i => panel.GetStyleCard(i).HasThumb), 20000);
                    Pump(() => false, 250);
                    panel.AutoScrollPosition = new Point(0, 0);   // üstten başla: stil şeridi + çeşit görünsün
                    Pump(() => false, 100);
                    string png = Path.Combine(dir, "screen_g57a" + suffix + ".png");
                    string how = SandboxShared.ScreenCapture.Capture(f, png, Application.DoEvents);
                    Check("G57-S1. screen_g57a" + suffix + ".png (stil şeridi + çeşit + adet + Gelişmiş açık): " + how, File.Exists(png) && new FileInfo(png).Length > 2000, png);
                    f.Close();
                }
            }
            UiTheme.SetTheme(ThemeKind.Dark);
        }
    }
}
