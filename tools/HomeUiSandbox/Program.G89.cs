using System;
using System.Data.SqlClient;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.UI;
using MyProject.UI.Combos;
using MyProject.UI.Editor;
using MyProject.UI.Home;
using MyProject.UI.Library;
using Newtonsoft.Json.Linq;

namespace HomeUiSandbox
{
    // G89: yeni ana ekranın Kütüphanem sayfasında Kombolar ızgarası (canlı kartlar), iki boyut ve iki tema.
    internal static partial class Program
    {
        private static string ComboJson(params string[] effects)
        {
            var items = new JArray(effects.Select((e, i) => JObject.Parse("{\"type\":\"effect\",\"lane\":0,\"effect\":\"" + e + "\",\"startMs\":" + i * 120
                + ",\"seed\":" + (i + 3) + ",\"params\":{},\"envelope\":{\"attackMs\":60,\"holdMs\":120,\"decayMs\":400,\"curve\":\"exp\"}}")));
            items.Add(JObject.Parse("{\"type\":\"text\",\"lane\":1,\"text\":\"DARBE\",\"startMs\":80,\"durationMs\":800,\"transform\":{\"x\":0.5,\"y\":0.5},\"style\":{\"sizePx\":200}}"));
            return new JObject { ["schemaVersion"] = 1, ["durationMs"] = 900, ["lanes"] = JArray.Parse("[{\"kind\":\"effects\"},{\"kind\":\"text\"}]"), ["items"] = items }.ToString();
        }

        private static void ClearCombos()
        {
            DbConnectionFactory.ExecuteNonQuery("DELETE FROM Packs WHERE UserId = @U;", new[] { new SqlParameter("@U", _uid) });
        }

        private static void TestCombos()
        {
            Section("6b) G89 Kütüphanem › Kombolar: ana ekranın sayfasında canlı kart ızgarası");
            string dir = Path.Combine(_dir, "png_g89");
            Directory.CreateDirectory(dir);
            Reset();
            ClearCombos();
            try
            {
                using (HomeForm f = Open())
                {
                    ComboLibraryView view = OpenCombos(f);
                    Check("G89 kombo yok: yol gösteren yazı + \"Editörü aç\", \"Editörde kullan\" gizli", view.EmptyVisible && view.OpenEditorButton.Visible && !f.LibraryPage.UseButton.Visible);
                    f.Close();
                }
                var service = new PackService();
                string[] names = { "Sert darbe", "Rüya geçişi", "Tek flaş", "Renk kayması", "Yakınlaş ve patla", "Eski film" };
                string[][] effects = { new[] { "shake", "flash" }, new[] { "glow", "wave", "vignette" }, new[] { "flash" }, new[] { "rgbsplit" }, new[] { "zoompunch", "flash", "rgbsplit" }, new[] { "oldfilm" } };
                bool saved = true;
                for (int i = 0; i < names.Length; i++) saved &= service.SaveCombo(names[i], ComboJson(effects[i])).Success;
                Check("G89 hazırlık: 6 kombo", saved);

                foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
                    foreach (Size size in new[] { new Size(1280, 720), new Size(1920, 1080) })
                    {
                        UiTheme.SetTheme(theme);
                        using (HomeForm f = Open(size.Width, size.Height))
                        {
                            ComboLibraryView view = OpenCombos(f);
                            string tag = (theme == ThemeKind.Dark ? "koyu_" : "acik_") + size.Width;
                            var cards = All(view).OfType<LibraryCard>().ToList();
                            bool stills = Pump(() => cards.All(c => c.HasStill), 8000);
                            Check("G89 " + tag + ": 6 canlı kart, yatay taşma ve kesik yazı yok", cards.Count == 6 && stills
                                && cards.All(c => c.Right <= c.Parent.ClientSize.Width) && Clipped(view).Count == 0, string.Join(" | ", Clipped(view)));
                            if (size.Width == 1280)
                            {
                                cards[0].SimulateHover(true);
                                Check("G89 " + tag + ": üstüne gelince döngü oynar", Pump(() => cards[0].IsAnimating, 5000));
                                cards[0].SimulateHover(false);
                                Click(cards[0], new Point(20, 20));
                                Check("G89 " + tag + ": gerçek tık kartı seçer", view.SelectedPackId != 0);
                            }
                            Save(f, Path.Combine(dir, "g89_ana_ekran_" + tag + ".png"));
                            f.Close();
                        }
                    }
            }
            finally { ClearCombos(); UiTheme.SetTheme(ThemeKind.Dark); }
        }

        /// <summary>Kombo ızgaralarında kaydırma izi (ölçüm: Program.Scroll.cs). 40 kombo; ana ekran, Kütüphanem penceresi, editörün Kombo ve Efekt sekmesi.</summary>
        private static void TestComboScroll()
        {
            Section("14) G89 kaydırma: kombo ızgaralarında ve editör panelinde iz kalmıyor");
            Reset();
            ClearCombos();
            string dir = Path.Combine(_dir, "png_g89");
            Directory.CreateDirectory(dir);
            try
            {
                var service = new PackService();
                string[] codes = { "flash", "glow", "wave", "vignette", "rgbsplit", "oldfilm", "pixelate" };
                for (int i = 0; i < 40; i++) service.SaveCombo("Kaydırma " + i.ToString("00"), ComboJson(codes[i % codes.Length], codes[(i + 2) % codes.Length]));

                using (HomeForm f = Open(1280, 720))
                {
                    ComboLibraryView view = OpenCombos(f);
                    ScrollCheck("ana ekran › Kombolar", f, view, 40, Path.Combine(dir, "g89_kaydirma_ana_ekran.png"));
                    f.Close();
                }
                using (var f = new KutuphanemForm { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = Off, Size = new Size(1280, 720) })
                {
                    f.FindEditor = () => null;
                    f.Show();
                    f.SelectTab(KutuphanemForm.KeyCombos);
                    ScrollCheck("Kütüphanem penceresi › Kombolar", f, f.CombosView, 40, null);
                    f.Close();
                }
                using (EditorForm e = NewEditor())
                {
                    e.Size = Screen.PrimaryScreen.Bounds.Size;   // panelde birkaç sıra kart görünsün
                    e.Show();
                    foreach (string tab in new[] { LibraryPanel.TabPacks, LibraryPanel.TabEffects })
                    {
                        e.Library.SelectTab(tab);
                        ScrollCheck("editör › " + tab, e, e.Library, 30, Path.Combine(dir, "g89_kaydirma_editor_" + tab + ".png"));
                    }
                    e.Close();
                }
            }
            finally { ClearCombos(); }
        }

        private static void ScrollCheck(string name, Form f, Control view, int atLeast, string png)
        {
            Func<ScrollableControl> find = () => All(view).OfType<ScrollableControl>().FirstOrDefault(p => p.AutoScroll && p.Visible && p.Controls.OfType<LibraryCard>().Count() >= atLeast);
            Pump(() => find() != null, 5000);
            ScrollableControl host = find();
            if (host == null) { Check("G89 " + name + ": ızgara bulundu", false); return; }
            PlaceBehind(f);
            // Kareler gelmeye devam ederken ölçülmesin: 600 ms boyunca yeni kare yoksa başla
            int last = -1;
            for (int i = 0; i < 20; i++)
            {
                int now = host.Controls.OfType<LibraryCard>().Count(c => c.HasStill);
                if (now > 0 && now == last) break;
                last = now;
                Pump(() => false, 600);
            }
            CheckReadable("G89 " + name + ", " + host.Controls.OfType<LibraryCard>().Count() + " kart", host);
            ScrollResult r = MeasureScroll(host, ScrollSteps(host), png);
            Check("G89 " + name + ": " + r, r.BadSteps == 0);
        }

        private static ComboLibraryView OpenCombos(HomeForm f)
        {
            Click(f.ItemFor(HomePage.Library));
            Rectangle r = f.LibraryPage.Tabs.PillRect(2);
            Click(f.LibraryPage.Tabs, new Point(r.Left + r.Width / 2, r.Top + r.Height / 2));
            Pump(() => false, 200);
            return f.LibraryPage.CombosView;
        }
    }
}
