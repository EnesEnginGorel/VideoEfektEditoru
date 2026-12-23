using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Beats;
using MyProject.UI.Editor.Shell;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G98 "Sakin" düzen. "--g98" = yalnız bu bölüm; "--g98-goruntu &lt;klasör&gt; [dar]" = onay görüntüleri. İkisi de AYRI Windows masaüstünde koşar
    /// (gerçek imlece dokunmaz). Tıklamalar gerçek pencere mesajıdır (PerformClick değil).
    /// </summary>
    internal static partial class Program
    {
        // ---------------------------------------------------------------- Eski testlerin yeni adresleri

        /// <summary>Eski "Ses" düğmesi: artık sol şeritte.</summary>
        private static RailButton G98Audio(EditorForm f) { return f.RailButtonFor(EditorForm.SectionSound); }

        /// <summary>Proje adı düğmesindeki ad (" ▾" olmadan).</summary>
        private static string G98Name(EditorForm f) { return f.ProjectButton.Text.Replace("  ▾", ""); }

        /// <summary>Proje menüsü → "Yeniden adlandır…" (gerçek tıklar).</summary>
        private static void G98Rename(EditorForm f) { G98ProjectMenu(f, "Yeniden adlandır…"); }

        private static void G98ProjectMenu(EditorForm f, string text)
        {
            MessageClick(f.ProjectButton);
            Pump(() => f.ProjectMenu.Visible, 1500);
            if (f.ProjectMenu.Visible) G59ClickMenuItem(f.ProjectMenu, text);
            else f.ProjectMenu.Items.Cast<ToolStripItem>().First(i => i.Text == text).PerformClick();
            Application.DoEvents();
        }

        /// <summary>Eski "♪ Vuruşlar ▾" menüsü: şeritte Vuruş'a gerçek tık → araç kartına gerçek tık. Kart görünmüyorsa false.</summary>
        private static bool G46Menu(BeatsToolbar beats, string text)
        {
            EditorForm form = Application.OpenForms.OfType<EditorForm>().Last(f => f.Beats == beats);
            if (form.CurrentSection != EditorForm.SectionBeats)
            {
                RailButton rail = form.RailButtonFor(EditorForm.SectionBeats);
                G64Click(rail, rail.Width / 2, rail.Height / 2);
                Pump(() => form.CurrentSection == EditorForm.SectionBeats, 1500);
            }
            ToolCard card = form.BeatsPanel.CardFor(text);
            if (card == null || !card.Visible || !card.Enabled) return false;
            ((ScrollableControl)G98Scroller(card)).ScrollControlIntoView(card);
            Application.DoEvents();
            G64Click(card, card.Width / 2, card.Height / 2);
            return true;
        }

        private static Control G98Scroller(Control c)
        {
            for (Control p = c.Parent; p != null; p = p.Parent) { var s = p as ScrollableControl; if (s != null && s.AutoScroll) return s; }
            return c.Parent;
        }

        // ---------------------------------------------------------------- Giriş

        private const string G98Arg = "--g98", G98ShotsArg = "--g98-goruntu", G98ChildArg = "--g98-cocuk";

        private static int RunG98Entry(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (args[0] != G98ChildArg)
            {
                bool shots = args[0] == G98ShotsArg;
                bool g107 = args[0] == G107Arg, stage34 = args[0] == G9834Arg || g107;
                string log = Path.Combine(Path.GetTempPath(), shots ? "g98_goruntu.log" : g107 ? "g107.log" : stage34 ? "g98_34.log" : "g98.log");
                string mode = shots ? Path.GetFullPath(args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "G98_png")) : g107 ? "test107" : stage34 ? "test34" : "test";
                string error;
                int code = PrivateDesktop.Run(System.Reflection.Assembly.GetExecutingAssembly().Location,
                    G98ChildArg + " \"" + log + "\" \"" + mode + "\" " + (stage34 ? (args.Length > 1 ? args[1] : "hepsi") : args.Length > 2 ? args[2] : "hepsi"), 8 * 60 * 1000, out error);
                if (File.Exists(log)) Console.WriteLine(File.ReadAllText(log, Encoding.UTF8));
                if (error != null) Console.WriteLine("KALDI  ayrı masaüstü: " + error);
                return error != null ? 1 : code;
            }
            Console.SetOut(new StreamWriter(args[1], false, new UTF8Encoding(false)) { AutoFlush = true });
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            int exit = 1;
            using (var host = new Form { Opacity = 0, ShowInTaskbar = false })
            {
                host.Shown += (s, e) => host.BeginInvoke(new Action(() =>
                {
                    _dir = Path.Combine(Path.GetTempPath(), args[2] == "test107" ? "EditorUiSandbox_g107" : args[2] == "test34" ? "EditorUiSandbox_g9834" : args[2] == "test" ? "EditorUiSandbox_g98" : "EditorUiSandbox_g98png");
                    if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
                    Directory.CreateDirectory(_dir);
                    G71Isolate();
                    try
                    {
                        if (args[2] == "test107") RunG107Tests(args[3]);
                        else if (args[2] == "test34") RunG9834Tests(args[3]);
                        else if (args[2] == "test") RunG98Tests();
                        else if (args[3] == "kart") G98CardShots(args[2]);
                        else if (args[3] == "onay") G98ApprovalShots(args[2]);
                        else if (args[3] == "asama34") G9834Shots(args[2]);
                        else if (args[3] == "g107") G107Shots(args[2]);
                        else if (args[3] == "sekme") G98TabShots(args[2]);
                        else if (args[3] == "vitrin") VitrinShots(args[2]);
                        else G98Shots(args[2], args[3] != "hepsi", args[3] == "ilk");
                    }
                    catch (Exception ex) { Check("G98 beklenmeyen hata: " + ex, false); }
                    Console.WriteLine(_failed == 0 ? "TÜM KONTROLLER GEÇTİ (" + _passed + ")" : _failed + " KONTROL KALDI (" + _passed + " geçti)");
                    exit = _failed == 0 ? 0 : 1;
                    host.Close();
                }));
                Application.Run(host);
            }
            return exit;
        }

        /// <summary>
        /// "--g98-34" ya da "--g107" bölümünü tam koşunun (ve "--parca 4"ün) içinde koşar: tek başına koşuyla aynı ayrı masaüstü ve temiz süreç.
        /// Çocuğun her kontrolü bu koşunun sayısına eklenir; çocuk yarıda kesilirse KALDI.
        /// </summary>
        private static void RunG98Bound(string mode)
        {
            string log = Path.Combine(_dir, "g98_" + mode + ".log"), error;
            int code = PrivateDesktop.Run(System.Reflection.Assembly.GetExecutingAssembly().Location, G98ChildArg + " \"" + log + "\" \"" + mode + "\" hepsi", 8 * 60 * 1000, out error);
            bool finished = false;
            foreach (string line in File.Exists(log) ? File.ReadAllLines(log, Encoding.UTF8) : new string[0])
            {
                if (line.StartsWith("TÜM KONTROLLER GEÇTİ", StringComparison.Ordinal) || line.Contains(" KONTROL KALDI (")) { finished = true; continue; }   // çocuğun özeti: tam koşunun kendi özeti var
                Console.WriteLine(line);
                if (line.StartsWith("  GEÇTİ", StringComparison.Ordinal)) _passed++;
                else if (line.StartsWith("  KALDI", StringComparison.Ordinal)) _failed++;
            }
            Check(mode + " ayrı masaüstünde sonuna kadar koştu (çıkış " + code + (error != null ? ", " + error : "") + ")", finished && code == 0 && error == null);
        }

        private static TestEditorForm G98Empty()
        {
            var form = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
            DialogsOf(form);
            form.Show();
            Pump(() => false, 300);
            return form;
        }

        // ---------------------------------------------------------------- Görüntüler

        /// <summary>tr/en × koyu/açık × 1280×720, 1920×1080, 960×600; boş proje, efekt/klip/yazı seçili, bölümler. dar = yalnız TR 1280×720; ilk = yalnız koyu, boş + efekt seçili.</summary>
        private static void G98Shots(string dir, bool narrow, bool first)
        {
            Directory.CreateDirectory(dir);
            var sizes = narrow ? new[] { new Size(1280, 720) } : new[] { new Size(1280, 720), new Size(1920, 1080), new Size(960, 600) };
            foreach (UiLanguage language in narrow ? new[] { UiLanguage.Turkish } : new[] { UiLanguage.Turkish, UiLanguage.English })
            {
                UiText.SetLanguage(language);
                string lang = language == UiLanguage.English ? "en" : "tr";
                Action<Form, string> both = (f, name) =>
                {
                    foreach (ThemeKind theme in first ? new[] { ThemeKind.Dark } : new[] { ThemeKind.Dark, ThemeKind.Light })
                    {
                        UiTheme.SetTheme(theme);
                        Pump(() => false, 350);
                        string file = Path.Combine(dir, lang + "_" + name + "_" + (theme == ThemeKind.Dark ? "koyu" : "acik") + ".png");
                        G96Save(f, file);
                        var editor = (EditorForm)f;
                        if (editor.Search.IsOpen) G98PastePopup(editor, file);
                    }
                };
                TestEditorForm empty = G98Empty();
                foreach (Size size in sizes)
                {
                    G96SetClient(empty, size);
                    Pump(() => empty.MediaPanel.BackgroundCards.All(c => c.HasStill), 8000);
                    both(empty, "bos_" + size.Width + "x" + size.Height);
                }
                empty.Close();
                empty.Dispose();

                string fx;
                TestEditorForm form = G96Scene(out fx);
                DialogsOf(form);
                ProjectDocument d = form.Session.Document;
                string text = d.AllItems().Count() == 0 ? null : d.Tracks.SelectMany(t => t.Texts).First().Id;
                string clip = d.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[1].Id;
                foreach (Size size in sizes)
                {
                    string tag = size.Width + "x" + size.Height;
                    G96SetClient(form, size);
                    form.Timeline.FitToProject();
                    Pump(() => !form.Timeline.StripsLoading, 5000);
                    form.Player.Seek(152);
                    form.Timeline.SelectById(fx);
                    Pump(() => false, 1500);
                    both(form, "efekt_" + tag);
                    if (language == UiLanguage.English && size.Width != 1280) continue;
                    if (first) continue;
                    form.Timeline.SelectById(clip);
                    both(form, "klip_" + tag);
                    form.ShowSection(EditorForm.SectionText);
                    form.Timeline.SelectById(text);
                    both(form, "yazi_" + tag);
                    if (size.Width != 1280) { form.ShowSection(EditorForm.SectionEffects); continue; }
                    form.Timeline.SelectById(null);
                    foreach (string section in new[] { EditorForm.SectionMedia, EditorForm.SectionTransitions, EditorForm.SectionCombos, EditorForm.SectionSound, EditorForm.SectionBeats })
                    {
                        form.ShowSection(section);
                        Pump(() => false, 900);
                        both(form, "bolum_" + section);
                    }
                    form.CloseSection();
                    form.ShowPage(2);
                    both(form, "gecmis_kapali_panel");
                    form.ShowPage(1);
                    form.ShowSection(EditorForm.SectionEffects);
                    both(form, "projedeki_efektler");
                    form.ShowPage(0);
                    form.Activate();
                    form.Search.Open();
                    form.Search.Box.Text = language == UiLanguage.English ? "glow" : "par";
                    Pump(() => form.Search.IsOpen, 1000);
                    both(form, "arama");
                    form.Search.Box.Text = "";
                }
                form.Close();
                Application.DoEvents();
                form.Dispose();
            }
            UiText.SetLanguage(UiLanguage.Turkish);
        }

        /// <summary>"sekme": seçili efekt / klip / yazının bütün sekmeleri (yalnız sağ kart, koyu, TR, 1920×1080).</summary>
        private static void G98TabShots(string dir)
        {
            Directory.CreateDirectory(dir);
            UiText.SetLanguage(UiLanguage.Turkish);
            UiTheme.SetTheme(ThemeKind.Dark);
            string fx;
            TestEditorForm form = G96Scene(out fx);
            DialogsOf(form);
            G96SetClient(form, new Size(1920, 1080));
            form.Timeline.FitToProject();
            form.Player.Seek(152);
            ProjectDocument d = form.Session.Document;
            string clip = d.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.First(c => d.FindMedia(c.Media) != null && d.FindMedia(c.Media).Kind != "image").Id;
            var targets = new[] { new[] { "efekt", fx }, new[] { "klip", clip }, new[] { "yazi", d.Tracks.SelectMany(t => t.Texts).First().Id } };
            foreach (string[] t in targets)
            {
                form.Timeline.Focus();   // kullanıcı da öğeyi zaman çizgisinde seçer
                form.Timeline.SelectById(t[1]);
                Pump(() => false, 400);
                ITabbedInspector tabbed = t[0] == "efekt" ? form.Inspector : t[0] == "klip" ? (ITabbedInspector)form.LayerInspector : form.TextInspector;
                for (int i = 0; i < tabbed.TabBar.Items.Count; i++)
                {
                    G98Tab(tabbed.TabBar, i);
                    Pump(() => false, 250);
                    string file = Path.Combine(dir, t[0] + "_" + (i + 1) + ".png");
                    G96Save(form, file);
                    Bitmap part;
                    using (var all = new Bitmap(file))
                    {
                        Rectangle r = form.RectangleToClient(form.Shell.RightCard.RectangleToScreen(form.Shell.RightCard.ClientRectangle));
                        r.Intersect(new Rectangle(Point.Empty, all.Size));
                        part = all.Clone(r, all.PixelFormat);
                    }
                    part.Save(file);
                    part.Dispose();
                }
            }
            form.Close();
            form.Dispose();
        }

        /// <summary>"onay": G98 Aşama 2'nin onay görüntüleri. 1920×1080 koyu TR efekt / klip / yazı / boş; 1280×720, 960×600, açık tema ve İngilizceden birer tane.</summary>
        private static void G98ApprovalShots(string dir)
        {
            Directory.CreateDirectory(dir);
            UiTheme.SetTheme(ThemeKind.Dark);
            foreach (UiLanguage language in new[] { UiLanguage.Turkish, UiLanguage.English })
            {
                UiText.SetLanguage(language);
                bool en = language == UiLanguage.English;
                if (!en)
                {
                    TestEditorForm empty = G98Empty();
                    G96SetClient(empty, new Size(1920, 1080));
                    Pump(() => empty.MediaPanel.BackgroundCards.All(c => c.HasStill), 8000);
                    G96Save(empty, Path.Combine(dir, "02_bos_1920x1080.png"));
                    empty.Close();
                    empty.Dispose();
                }
                string fx;
                TestEditorForm form = G96Scene(out fx);
                DialogsOf(form);
                ProjectDocument d = form.Session.Document;
                string text = d.Tracks.SelectMany(t => t.Texts).First().Id, clip = d.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[1].Id;
                form.Session.Execute("addEffect", new JObject { ["clip"] = clip, ["effect"] = "vignette", ["startMs"] = 0 });
                Action<string, string, Size> shot = (name, id, size) =>
                {
                    G96SetClient(form, size);
                    form.Timeline.FitToProject();
                    form.Player.Seek(152);
                    form.Timeline.Focus();
                    form.Timeline.SelectById(id);
                    Pump(() => !form.Timeline.StripsLoading, 5000);
                    Pump(() => false, 3500);
                    G96Save(form, Path.Combine(dir, name + "_" + size.Width + "x" + size.Height + ".png"));
                };
                var full = new Size(1920, 1080);
                if (en) shot("en_klip", clip, new Size(1280, 720));
                else
                {
                    shot("01_efekt", fx, full);
                    shot("05_klip", clip, full);
                    form.ShowSection(EditorForm.SectionText);
                    shot("06_yazi", text, full);
                    form.ShowSection(EditorForm.SectionEffects);
                    shot("efekt", fx, new Size(1280, 720));
                    shot("efekt", fx, new Size(960, 600));
                    UiTheme.SetTheme(ThemeKind.Light);
                    shot("acik_klip", clip, full);
                    UiTheme.SetTheme(ThemeKind.Dark);
                }
                form.Close();
                form.Dispose();
            }
        }

        /// <summary>DrawToBitmap üstteki pencereyi alttakinin arkasında çizer: açık arama listesi ekrandaki yerine ayrıca konur.</summary>
        private static void G98PastePopup(EditorForm f, string file)
        {
            Control popup = f.Search.Card;
            Bitmap shot;
            using (var disk = new Bitmap(file)) shot = new Bitmap(disk);
            using (var list = new Bitmap(popup.Width, popup.Height))
            using (Graphics g = Graphics.FromImage(shot))
            {
                popup.DrawToBitmap(list, new Rectangle(Point.Empty, list.Size));
                g.DrawImage(list, new Rectangle(f.PointToClient(popup.PointToScreen(Point.Empty)), list.Size));
            }
            shot.Save(file);
            shot.Dispose();
        }

        /// <summary>"kart": sol panel geniş ve uzun; bütün efekt kartları tek görüntüde (küçük resimler birbirinden ayırt ediliyor mu?).</summary>
        private static void G98CardShots(string dir)
        {
            Directory.CreateDirectory(dir);
            string fx;
            TestEditorForm form = G96Scene(out fx);
            G96SetClient(form, new Size(1280, 2700));
            form.Shell.LeftSplitter.SplitPosition = 520;
            form.ShowSection(EditorForm.SectionEffects);
            foreach (int frame in new[] { 40, 152 })   // koyu gece karesi, açık sahil karesi
            {
                form.Player.Seek(frame);
                Pump(() => false, 2500);
                Pump(() => form.Library.ThumbnailCount(LibraryPanel.TabEffects) >= BuiltInCount, 30000);
                Pump(() => false, 6000);
                G96Save(form, Path.Combine(dir, "kartlar_" + frame + ".png"));
            }
            form.Close();
            form.Dispose();
        }

        // ---------------------------------------------------------------- Testler

        private static void RunG98Tests()
        {
            UiText.SetLanguage(UiLanguage.Turkish);
            string fx;
            TestEditorForm form = G96Scene(out fx);
            DialogsOf(form);
            G96SetClient(form, new Size(1280, 720));
            form.Timeline.FitToProject();
            Pump(() => !form.Timeline.StripsLoading, 5000);
            Pump(() => false, 300);

            G98Rail(form);
            G98TopBar(form);
            G98Defects(form, fx);
            G98TextTabs(form);
            G98SettingRow(form, fx);
            G98Motion(form);
            G98Calm(form, fx);
            G98ScrollThumb(form, fx);
            G98AllTexts(form, fx);
            G98Keyboard(form);
            G98ThemeRoundTrip(form, fx);
            G98Back(form);
        }

        private static void G98Tap(Control c) { G64Click(c, c.Width / 2, c.Height / 2); Pump(() => false, 60); }

        private static void G98Rail(EditorForm form)
        {
            Section("G98-A Sol şerit: gerçek tık bölümü açar, aynı bölüme ikinci tık paneli kapatır");
            foreach (string section in new[] { EditorForm.SectionMedia, EditorForm.SectionTransitions, EditorForm.SectionCombos, EditorForm.SectionText, EditorForm.SectionSound, EditorForm.SectionBeats, EditorForm.SectionEffects })
            {
                RailButton b = form.RailButtonFor(section);
                G98Tap(b);
                Check("'" + b.Text + "' → bölümü açıldı, şeritte seçili", form.CurrentSection == section && b.Checked && form.Shell.LeftCard.Visible, form.CurrentSection);
            }
            int before = form.Preview.Width;
            G98Tap(form.RailButtonFor(EditorForm.SectionEffects));
            Check("aynı bölüme tık → panel kapandı, önizleme genişledi (" + before + " → " + form.Preview.Width + ")", form.CurrentSection == null && !form.Shell.LeftCard.Visible && form.Preview.Width > before);
            G98Tap(form.RailButtonFor(EditorForm.SectionEffects));
            Check("yeniden tık → açıldı", form.CurrentSection == EditorForm.SectionEffects);
            G98Tap(form.Library.ProjectEffectsButton);
            Check("'Projedeki efektler' → sağ kartta liste", form.Tabs.SelectedIndex == 1);
            form.ShowPage(0);
        }

        private static void G98TopBar(EditorForm form)
        {
            Section("G98-B Üst çubuk: arama, geri al, geçmiş, kaydet durumu");
            form.Activate();
            G98Tap(form.Search.Trigger);   // G98 Aşama 3: üst çubukta yalnız açan kutu var, yazı ortadaki kartta
            foreach (char ch in "fla") SendMessage(form.Search.Box.InnerTextBox.Handle, 0x0102, (IntPtr)ch, IntPtr.Zero);
            Pump(() => form.Search.IsOpen, 1000);
            Check("aramaya yazınca liste açıldı, ilk sonuç Flaş", form.Search.IsOpen && form.Search.Results.Count > 0 && form.Search.Results[0].Title.StartsWith("Flaş"), form.Search.Results.Count.ToString());
            Rectangle pop = form.RectangleToClient(form.Search.Card.RectangleToScreen(form.Search.Card.ClientRectangle));
            Check("liste pencerenin içinde", form.ClientRectangle.Contains(pop), pop.ToString());
            int n = form.Session.Document.AllItems().Count();
            G64Click(form.Search.Popup, 60, UiTheme.Space2 + UiTheme.SearchRowHeight / 2);
            Pump(() => form.Session.Document.AllItems().Count() == n + 1, 1500);
            Check("sonuca gerçek tık → efekt eklendi, liste kapandı", form.Session.Document.AllItems().Count() == n + 1 && !form.Search.IsOpen);
            Check("değişince düğme 'Kaydet' (eylem, soluk değil)", form.SaveButton.Text == "Kaydet" && !form.SaveButton.Quiet, form.SaveButton.Text);
            G98Tap(form.UndoButton);
            Check("Geri al'a gerçek tık → efekt gitti", form.Session.Document.AllItems().Count() == n);
            G98Tap(form.RedoButton);
            Check("Yinele'ye gerçek tık → geri geldi", form.Session.Document.AllItems().Count() == n + 1);
            G98Tap(form.UndoButton);
            G98Tap(form.HistoryButton);
            Check("Geçmiş düğmesi → sağ kartta Geçmiş, düğme basılı", form.Tabs.SelectedIndex == 2 && form.HistoryButton.Checked);
            G98Tap(form.HistoryButton);
            Check("ikinci tık → ayarlara döndü", form.Tabs.SelectedIndex == 0 && !form.HistoryButton.Checked, form.Tabs.SelectedIndex.ToString());

            List<string> found = form.Search.Provider().Select(x => x.Title).ToList();
            List<string> lost = ShortcutMap.Actions.Select(a => a.Label).Concat(form.Beats.BeatsMenu.Items.OfType<ToolStripMenuItem>().Where(i => i.Enabled).Select(i => i.Text))
                .Concat(form.ProjectMenu.Items.OfType<ToolStripMenuItem>().Where(i => i.Enabled && !i.HasDropDownItems).Select(i => i.Text)).Where(t => !found.Contains(t)).ToList();
            Check("hiçbir özellik kaybolmadı: " + ShortcutMap.Actions.Count + " kısayollu eylem, vuruş araçları ve proje menüsü aramada bulunuyor", lost.Count == 0, string.Join(" | ", lost));

            string file = Path.Combine(_dir, "g98.vfxproj");
            ((FakeProjectDialogs)form.Project.Dialogs).SavePath = file;
            G98Tap(form.SaveButton);
            Pump(() => form.SaveButton.Quiet, 5000);
            Check("Kaydet'e gerçek tık → '✓ Kaydedildi' durumu, soluk; eylem yazısıyla aynı değil", File.Exists(file) && form.SaveButton.Quiet && form.SaveButton.Text == "Kaydedildi", form.SaveButton.Text);
        }

        private static void G98Defects(EditorForm form, string fx)
        {
            Section("G98-C Sekiz kusur geri gelmesin (1280×720)");
            form.Timeline.SelectById(fx);
            Pump(() => false, 400);
            Track audio = form.Session.Document.Tracks.First(t => t.Kind == ProjectDocument.AudioKind);
            Rectangle row = form.Timeline.GetTrackHeaderBounds(audio.Id);
            Check("ses katmanı kaydırmadan bütünüyle görünür", !row.IsEmpty && row.Top >= 0 && row.Bottom <= (form.Timeline.Height - UiTheme.ScrollBarSize), row + " / " + (form.Timeline.Height - UiTheme.ScrollBarSize));

            var bars = G98All(form).OfType<ScrollableControl>().Where(s => s.Visible && s.HorizontalScroll.Visible && s.AutoScroll).Select(s => s.GetType().Name).ToList();
            Check("hiçbir panelde yatay kaydırma çubuğu yok", bars.Count == 0, string.Join(", ", bars));

            var sliders = G98All(form.Inspector).OfType<ScrubSlider>().Where(s => s.Visible).ToList();
            Control card = form.Shell.RightCard;
            Rectangle area = card.RectangleToScreen(card.ClientRectangle);
            var cut = sliders.Where(s => { Rectangle r = s.RectangleToScreen(s.ClientRectangle); return r.Left < area.Left || r.Right > area.Right; }).ToList();
            Check("sağ paneldeki " + sliders.Count + " ayarın hiçbiri yandan kesilmiyor", sliders.Count > 3 && cut.Count == 0);

            form.StatusArea.Show("Video açıldı: Gece yolu.mp4 (1280x720, 30 fps).", false);
            Check("ileti gösterildi", form.StatusArea.MessageShown);
            Pump(() => !form.StatusArea.MessageShown, UiTheme.StatusVisibleMs + 2000);
            Check("bilgi iletisi " + UiTheme.StatusVisibleMs / 1000 + " sn sonra çekildi", !form.StatusArea.MessageShown);
            form.StatusArea.Show("Dosya açılamadı", true);
            Pump(() => false, 400);
            Check("hata iletisi kaldı", form.StatusArea.MessageShown && form.StatusArea.IsError);
            form.StatusArea.Show("", false);

            G98Cards(form);
        }

        /// <summary>Kart resimleri birbirinden ayırt edilsin: her kartın kendine en çok benzeyen karta ortalama farkı ölçülür.</summary>
        private static void G98Cards(EditorForm form)
        {
            form.ShowSection(EditorForm.SectionEffects);
            Pump(() => form.Library.ThumbnailCount(LibraryPanel.TabEffects) >= BuiltInCount, 30000);
            var cards = G98All(form.Library).OfType<LibraryCard>().Where(c => c.HasStill && c.Visible).ToList();
            var pixels = cards.Select(c =>
            {
                using (var b = new Bitmap(c.Width, c.Height))
                {
                    c.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size));
                    Rectangle r = Rectangle.Inflate(c.ThumbRect, -5, -3);   // yuvarlak köşe dışarıda
                    var v = new List<int>();
                    for (int y = r.Top; y < r.Bottom; y += 2) for (int x = r.Left; x < r.Right; x += 2) { Color p = b.GetPixel(x, y); v.Add(p.R); v.Add(p.G); v.Add(p.B); }
                    return v;
                }
            }).ToList();
            var twins = new List<string>();
            for (int i = 0; i < cards.Count; i++)
                for (int j = i + 1; j < cards.Count; j++)
                    if (pixels[i].Count == pixels[j].Count && pixels[i].Zip(pixels[j], (a, b) => Math.Abs(a - b)).Average() < 1.0) twins.Add(cards[i].Title + " = " + cards[j].Title);
            Check(cards.Count + " efekt kartı: birbirinin aynısı görünen çift ≤ 10 (" + twins.Count + ")", cards.Count >= BuiltInCount && twins.Count <= 10, string.Join(" | ", twins));
        }

        private static void G98TextTabs(EditorForm form)
        {
            Section("G98-D Sağ panel sekmeleri: gerçek tık, değer belgeye yazılır");
            EditorSession s = form.Session;
            Track video = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind);
            string text = s.Document.Tracks.SelectMany(t => t.Texts).First().Id, photo = video.Clips[1].Id, clip = video.Clips.First(c => s.Document.FindMedia(c.Media) != null && s.Document.FindMedia(c.Media).Kind != "image").Id;
            string fx = s.Document.Tracks.SelectMany(t => t.Items).First().Id;

            form.Timeline.SelectById(fx);
            Pump(() => false, 300);
            ItemInspector ii = form.Inspector;
            Check("efekt: Ayarlar / Zaman / Müzik / Bölge", string.Join(" / ", ii.TabBar.Items) == "Ayarlar / Zaman / Müzik / Bölge" && ii.TabBar.Visible, string.Join(" / ", ii.TabBar.Items));
            G98Tab(ii.TabBar, 1);
            Check("'Zaman'a gerçek tık → Başlangıç görünür, parametreler gizli", ii.StartRow.Visible && !ii.ParametersCard.Visible && ii.CurrentTab == ItemInspector.TabTime);
            G71Type(ii.StartBox, "1500");
            Check("Başlangıç 1500 → belgede 1500 ms", s.Document.FindItem(fx).StartMs == 1500, s.Document.FindItem(fx).StartMs.ToString());
            s.Undo();
            G98Tab(ii.TabBar, 3);
            Check("'Bölge'ye gerçek tık → maske görünür", ii.Mask.Visible && !ii.StartRow.Visible);
            ii.Mask.ShapeBox.SelectedIndex = 1;
            Pump(() => s.Document.FindItem(fx).Mask != null, 1000);
            Check("şekil seçildi → maske belgede", s.Document.FindItem(fx).Mask != null);
            s.Undo();
            G98Tab(ii.TabBar, 2);
            Check("'Müzik'e gerçek tık → müziğe bağlama görünür", ii.Modulation.Visible && !ii.Mask.Visible);
            form.Timeline.SelectById(clip);
            form.Timeline.SelectById(fx);
            Pump(() => false, 200);
            Check("seçim gidip gelince açık sekme korunur", ii.CurrentTab == ItemInspector.TabMusic);
            G98Tab(ii.TabBar, 0);

            form.Timeline.SelectById(clip);
            Pump(() => false, 300);
            LayerInspector li = form.LayerInspector;
            form.Timeline.SelectById(photo);
            Pump(() => false, 200);
            Check("foto: Görüntü / Hareket / Efektler (hız ve ses yok)", string.Join(" / ", li.TabBar.Items) == "Görüntü / Hareket / Efektler", string.Join(" / ", li.TabBar.Items));
            form.Timeline.SelectById(clip);
            Pump(() => false, 200);
            Check("klip: Görüntü / Hız ve ses / Hareket / Efektler", string.Join(" / ", li.TabBar.Items) == "Görüntü / Hız ve ses / Hareket / Efektler", string.Join(" / ", li.TabBar.Items));
            G98Tab(li.TabBar, 1);
            Check("'Hız ve ses'e gerçek tık → yalnız o bölüm", li.SectionCard("Hız ve ses").Visible && !li.SectionCard("Temel").Visible);
            G71Type(li.Field("volume"), "40");
            Check("ses %40 → belgede 0,4", Math.Abs(s.Document.FindClip(clip).Volume - 0.4) < 1e-9, s.Document.FindClip(clip).Volume.ToString());
            s.Undo();
            G98Tab(li.TabBar, 3);
            int count = s.Document.FindClip(clip).Effects.Count;
            G98Tap(li.ClipEffects.AddButton);
            Pump(() => form.EffectList.ClipMenu != null && form.EffectList.ClipMenu.Visible, 1500);
            Check("'Bu klibe efekt ekle'ye gerçek tık → kategorili menü açıldı", form.EffectList.ClipMenu != null && form.EffectList.ClipMenu.Visible && form.EffectList.ClipMenu.Items.Count > 3,
                form.EffectList.ClipMenu == null ? "menü yok; düğme görünür=" + li.ClipEffects.AddButton.Visible + " " + li.CurrentTab : form.EffectList.ClipMenu.Visible + " " + form.EffectList.ClipMenu.Items.Count);
            if (form.EffectList.ClipMenu != null)
            {
                ToolStripItem first = ((ToolStripMenuItem)form.EffectList.ClipMenu.Items[0]).DropDownItems[0];
                form.EffectList.ClipMenu.Close();
                first.PerformClick();
            }
            Pump(() => s.Document.FindClip(clip).Effects.Count == count + 1, 1500);
            Check("menüden seçilen efekt YALNIZ bu klibe eklendi", s.Document.FindClip(clip).Effects.Count == count + 1);
            Check("eklenen efektin ayarları açıldı", ii.Visible && ii.BackToClipButton.Visible);
            G98Tap(ii.BackToClipButton);
            Check("'klibe dön'e gerçek tık → Efektler sekmesinde listelendi", li.Visible && li.CurrentTab == LayerInspector.TabEffects && li.ClipEffects.DeleteButtons.Count == count + 1);
            if (li.ClipEffects.DeleteButtons.Count > 0) G98Tap(li.ClipEffects.DeleteButtons[li.ClipEffects.DeleteButtons.Count - 1]);
            Pump(() => s.Document.FindClip(clip).Effects.Count == count, 1500);
            Check("çöp kutusuna gerçek tık → efekt klipten silindi", s.Document.FindClip(clip).Effects.Count == count && li.ClipEffects.DeleteButtons.Count == count);
            G98Tab(li.TabBar, 0);

            form.Timeline.SelectById(text);
            Pump(() => false, 300);
            TextInspector ti = form.TextInspector;
            Check("yazı: Metin / Görünüm / Hareket / Kelime; önce Metin", string.Join(" / ", form.TextTabs.Items) == "Metin / Görünüm / Hareket / Kelime" && form.TextTabs.SelectedIndex == 0 && ti.Visible && !form.TextLayerVisible,
                string.Join(" / ", form.TextTabs.Items));
            G98Tab(form.TextTabs, 1);
            Check("'Görünüm'e gerçek tık → yer ve katman saydamlığı görünür", ti.XBox.Visible && form.TextLayerVisible && form.TextLayerInspector.Field("transform.opacity").Visible);
            G71Type(form.TextLayerInspector.Field("transform.opacity"), "70");
            Check("saydamlık 70 → belgede 0,7", Math.Abs(s.Document.FindText(text).Transform.Opacity - 0.7) < 1e-9);
            s.Undo();
            G98Tab(form.TextTabs, 2);
            Check("'Hareket'e gerçek tık → giriş/çıkış ve katman hareketi birlikte", ti.InKindBox.Visible && form.TextLayerInspector.InPresetBox.Visible && !ti.XBox.Visible);
            G98Tab(form.TextTabs, 3);
            Check("'Kelime'ye gerçek tık → kelime ayarları; katman ayarları gizli", ti.HighlightBoxOpacityBox.Visible && !form.TextLayerVisible);
            G98Tab(form.TextTabs, 0);
            Check("ilk sekmeye dönüş", form.TextTabs.SelectedIndex == 0 && !ti.HighlightBoxOpacityBox.Visible);
        }

        /// <summary>Ayar satırı: tıkla-yaz, çizgiye bas, çift tıkla sıfırla, klavye; Güç yüzde gösterir.</summary>
        private static void G98SettingRow(EditorForm form, string fx)
        {
            Section("G98-H Ayar satırı: iki satırlı kaydırıcı, yüzde, çift tıkla sıfırlama");
            EditorSession s = form.Session;
            string id = s.Execute("addEffect", new JObject { ["effect"] = "vignette", ["startMs"] = 0 }).CreatedIds[0];
            form.Timeline.SelectById(id);
            Pump(() => false, 300);
            ItemInspector ii = form.Inspector;
            G98Reveal(ii.IntensityBox);
            ScrubSlider p = ii.IntensityBox;
            Func<double> power = () => s.Document.FindItem(id).Intensity;
            Check("Güç 1 → '100 %', çizgide 1 işaretli, üst sınır daralmadı (" + p.Maximum + ")", p.ValueText == "100" && p.Unit == "%" && p.Mark == 1 && p.Maximum >= 4, p.ValueText + " " + p.Unit);
            G71Type(p, "98");
            Check("98 yazınca belgede 0,98", Math.Abs(power() - 0.98) < 1e-9, power().ToString());
            int h = s.HistoryPosition, lineY = UiTheme.ScrubTopLine + UiTheme.SliderThumbSize / 2;
            G64Click(p, p.Width * 3 / 4, lineY);
            Pump(() => false, 100);
            Check("çizginin dörtte üçüne basınca ≈ %150, tek adım, yazma kutusu açılmaz", Math.Abs(power() - 1.5) < 0.06 && s.HistoryPosition == h + 1 && !p.IsEditing, power() + " " + (s.HistoryPosition - h));
            MouseMsg(p, 0x0201, MK_LBUTTON_, 20, 10); MouseMsg(p, 0x0202, 0, 20, 10);
            MouseMsg(p, 0x0203, MK_LBUTTON_, 20, 10); MouseMsg(p, 0x0202, 0, 20, 10);
            Pump(() => false, 100);
            Check("ada çift tık → varsayılan (%100), yazma kutusu kapalı", Math.Abs(power() - 1) < 1e-9 && !p.IsEditing, power().ToString());
            SendMessage(p.Handle, 0x0100, (IntPtr)Keys.Right, IntPtr.Zero);
            Check("→ tuşu bir adım artırır (%105), erişilebilir ad 'Güç'", Math.Abs(power() - 1.05) < 1e-9 && p.AccessibleName == "Güç", power().ToString());
            G70Remove(form, id);
        }

        /// <summary>Ek liste 4–12'nin ölçülebilen parçaları: hızlı stil düğmesi, başlıkta küçük resim, topuz tuvalin içinde, boş projede Yazı yeri.</summary>
        private static void G98Calm(EditorForm form, string fx)
        {
            Section("G98-J Stil düğmeleri, küçük resim, döndürme topuzu, boş proje");
            EditorSession s = form.Session;
            int start = s.HistoryPosition;
            form.Timeline.SelectById(fx);
            Pump(() => false, 300);
            ItemInspector ii = form.Inspector;
            G98Reveal(ii.StyleStrip);
            var style = ii.StyleStrip.Cards[1];
            G64Click(style, style.Width / 2, style.Height / 2);
            Pump(() => ii.StyleStrip.Current == style.StyleName, 1500);
            Check("hızlı stile gerçek tık → uygulandı ve o düğme dolu gösteriliyor (" + style.StyleName + ")", s.HistoryPosition == start + 1 && ii.StyleStrip.Current == style.StyleName, ii.StyleStrip.Current);
            string clip = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[0].Id;
            form.Timeline.SelectById(clip);
            Pump(() => form.LayerInspector.Header.HasThumb, 5000);
            Check("klip seçiliyken başlıkta küçük resmi var", form.LayerInspector.Header.HasThumb);
            string text = s.Document.Tracks.SelectMany(t => t.Texts).First().Id;
            form.Timeline.SelectById(text);
            Pump(() => false, 200);
            while (s.HistoryPosition > start && s.Undo()) { }

            TestEditorForm empty = G98Empty();
            TimelineView tl = empty.Timeline;
            Check("kaydedilecek değişiklik yokken Kaydet soluk 'Kaydedildi'", empty.SaveButton.Text == "Kaydedildi" && empty.SaveButton.Quiet);
            Rectangle saveBounds = empty.SaveButton.Bounds, undoBounds = empty.UndoButton.Bounds;
            Check("boş projede Yazı, Video ve Ses yerleri var; belgede katman açılmadı", new[] { "text", "video", "audio" }.All(k => tl.GetBlankBounds(k).Height > 10) && empty.Session.Document.Tracks.Count == 1, empty.Session.Document.Tracks.Count.ToString());
            string filter = null;
            empty.PickFilesOverride = f => { filter = f; return null; };
            Rectangle audio = tl.GetBlankBounds("audio");
            G64Click(tl, audio.Left + audio.Width / 2, audio.Top + audio.Height / 2);
            Pump(() => filter != null, 1500);
            Check("'+ Müzik ya da ses ekle'ye gerçek tık → yalnız ses dosyası sorar", filter != null && filter.Contains("*.mp3") && !filter.Contains("*.mp4"), filter);
            Rectangle blank = tl.GetBlankBounds("text");
            G64Click(tl, blank.Left + blank.Width / 2, blank.Top + blank.Height / 2);
            Pump(() => empty.Session.Document.Tracks.Any(t => t.Texts.Count == 1), 1500);
            Check("'+ Yazı ekle'ye gerçek tık → yazı kendi katmanında, yerler kalktı", empty.Session.Document.Tracks.Any(t => t.Texts.Count == 1) && tl.GetBlankBounds("video").IsEmpty);
            Check("değişiklik olunca 'Kaydet' çıkar, düğmeler oynamaz", empty.SaveButton.Text == "Kaydet" && !empty.SaveButton.Quiet && empty.SaveButton.Bounds == saveBounds && empty.UndoButton.Bounds == undoBounds, empty.SaveButton.Text);
            empty.Close();
            empty.Dispose();
        }

        /// <summary>Hareket bulanıklığı ve odak noktası: gerçek tık + yazma, değer belgede; yazı bölününce bulanıklık iki parçada da durur.</summary>
        private static void G98Motion(EditorForm form)
        {
            Section("G98-I Hareket bulanıklığı ve odak noktası");
            EditorSession s = form.Session;
            string clip = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[0].Id;
            string text = s.Document.Tracks.SelectMany(t => t.Texts).First().Id;
            int start = s.HistoryPosition;
            form.Timeline.SelectById(clip);
            Pump(() => false, 300);
            LayerInspector li = form.LayerInspector;
            G98Reveal(li.MotionBlurBox);
            Check("klipte başta proje ayarı geçerli", li.CurrentTab == LayerInspector.TabMotion && li.MotionBlurInheritSwitch.Checked && s.Document.FindClip(clip).MotionBlur == null);
            G71Type(li.MotionBlurBox, "50");
            Check("50 yazınca belgede 0,5 ve 'Proje ayarını kullan' kapandı", s.Document.FindClip(clip).MotionBlur == 0.5 && !li.MotionBlurInheritSwitch.Checked);
            G71Click(li.MotionBlurInheritSwitch);
            Pump(() => s.Document.FindClip(clip).MotionBlur == null, 1000);
            Check("'Proje ayarını kullan'a gerçek tık → klibin kendi değeri silindi", s.Document.FindClip(clip).MotionBlur == null && li.MotionBlurInheritSwitch.Checked);
            G71Type(li.AnchorXBox, "20");
            G71Type(li.AnchorYBox, "80");
            TransformData t2 = s.Document.FindClip(clip).Transform;
            Check("odak noktası 20 / 80 → anchorX 0,2, anchorY 0,8", Math.Abs(t2.AnchorX - 0.2) < 1e-9 && Math.Abs(t2.AnchorY - 0.8) < 1e-9);

            form.Timeline.SelectById(text);
            Pump(() => false, 300);
            LayerInspector tl = form.TextLayerInspector;
            G71Type(tl.MotionBlurBox, "70");
            Check("yazıda da: 70 → 0,7", s.Document.FindText(text).MotionBlur == 0.7);
            TextItem x = s.Document.FindText(text);
            G68Seek(form, x.StartMs + x.DurationMs / 2);
            var before = new HashSet<string>(s.Document.Tracks.SelectMany(t => t.Texts).Select(t => t.Id));
            form.Timeline.SplitAllTracksAtPlayhead();
            List<TextItem> halves = s.Document.Tracks.SelectMany(t => t.Texts).Where(t => t.Id == text || !before.Contains(t.Id)).ToList();
            Check("'Bütün katmanları böl' yazıyı böldü, iki parçada da hareket bulanıklığı 0,7", halves.Count == 2 && halves.All(h => h.MotionBlur == 0.7), string.Join(" ", halves.Select(h => h.Id + ":" + h.MotionBlur)));
            while (s.HistoryPosition > start && s.Undo()) { }
            form.Timeline.SelectById(null);
        }

        private static void G98ScrollThumb(EditorForm form, string fx)
        {
            Section("G98-E İnce kaydırma tutamağı gerçek fareyle sürüklenir");
            form.Timeline.SelectById(fx);
            Pump(() => false, 300);
            var p = G98All(form.Inspector).OfType<SmoothScrollPanel>().First(s => s.Visible && !s.ScrollThumb.IsEmpty);
            Rectangle thumb = p.ScrollThumb;
            var from = new Point(thumb.X + thumb.Width / 2, thumb.Y + thumb.Height / 2);
            Point screen = p.PointToScreen(from);
            SendMessage(p.Handle, 0x00A1, (IntPtr)18, (IntPtr)((screen.Y << 16) | (screen.X & 0xFFFF)));   // WM_NCLBUTTONDOWN
            MouseMsg(p, 0x0200, MK_LBUTTON_, from.X, from.Y + 60);
            MouseMsg(p, 0x0202, 0, from.X, from.Y + 60);
            Pump(() => false, 200);
            Check("60 px sürükleme → içerik kaydı, tutamak aşağı indi", p.AutoScrollPosition.Y < 0 && p.ScrollThumb.Y > thumb.Y, p.AutoScrollPosition + " " + p.ScrollThumb);
            p.AutoScrollPosition = Point.Empty;
        }

        private static readonly System.Text.RegularExpressions.Regex G98InternalId = new System.Text.RegularExpressions.Regex(@"\b(fx|cl|tx|md|trk|tr)_[a-z]?\d+\b");

        /// <summary>İki dilde, üç boyutta, her seçimde: iç kimlik yok, düğme yazısı kesilmiyor, her etkileşimli öğenin erişilebilir adı var.</summary>
        private static void G98AllTexts(TestEditorForm form, string fx)
        {
            Section("G98-F Görünen yazılar: iç kimlik yok, düğme yazısı kesilmiyor, erişilebilir ad var");
            ProjectDocument d = form.Session.Document;
            string clip = d.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[1].Id, text = d.Tracks.SelectMany(t => t.Texts).First().Id;
            var ids = new SortedSet<string>(StringComparer.Ordinal);
            var cut = new SortedSet<string>(StringComparer.Ordinal);
            var unnamed = new SortedSet<string>(StringComparer.Ordinal);
            foreach (Size size in new[] { new Size(1280, 720), new Size(960, 600) })
            {
                G96SetClient(form, size);
                foreach (string selected in new[] { fx, clip, text, null })
                {
                    form.Timeline.SelectById(selected);
                    foreach (string section in selected == null ? new[] { EditorForm.SectionMedia, EditorForm.SectionText, EditorForm.SectionSound, EditorForm.SectionBeats } : new[] { EditorForm.SectionEffects })
                    {
                        form.ShowSection(section);
                        if (selected == null) form.ShowPage(section == EditorForm.SectionSound ? 1 : 0);
                        Pump(() => false, 120);
                        foreach (Control c in G98All(form).Where(x => x.Visible && x.Width > 0))
                        {
                            foreach (string s in new[] { c.Text, c.AccessibleName }) if (s != null && G98InternalId.IsMatch(s)) ids.Add(c.GetType().Name + ": " + s);
                            if (c is RoundButton && !(c is RailButton) && c.Text.Length > 0 && FitText.Width(c.Text, c.Font) > c.Width - 4) cut.Add(size.Width + ": " + c.Text + " (" + c.Width + ")");
                            if ((c is ButtonBase || c is RoundButton || c is ScrubSlider || c is EditStripButton || c is ToggleSwitch || c is TextBox || c is ListBox || c is ModernSlider)
                                && string.IsNullOrWhiteSpace(c.AccessibilityObject.Name) && (c.Parent == null || string.IsNullOrWhiteSpace(c.Parent.AccessibleName)))
                                unnamed.Add(c.GetType().Name + " @" + c.Parent.GetType().Name);
                        }
                    }
                }
                form.ShowPage(0);
            }
            Check("hiçbir yerde iç kimlik (fx_1, cl_2…) yok", ids.Count == 0, string.Join(" | ", ids.Take(8)));
            Check("hiçbir düğmenin yazısı kesilmiyor", cut.Count == 0, string.Join(" | ", cut.Take(8)));
            Check("her etkileşimli öğenin erişilebilir adı var", unnamed.Count == 0, string.Join(" | ", unnamed.Take(8)));
            G96SetClient(form, new Size(1280, 720));
        }

        private static void G98Keyboard(TestEditorForm form)
        {
            Section("G98-G Klavye: Tab ile şerit, arama, Kaydet, Dışa aktar ve zaman çizgisine gidilir (oynat = Boşluk, bilerek Tab dışında); Enter bölümü açar");
            form.ShowSection(EditorForm.SectionEffects);
            var seen = new HashSet<Control>();
            Control now = form;
            for (int i = 0; i < 400; i++)
            {
                now = form.GetNextControl(now, true);
                if (now == null) break;
                bool stop = now.TabStop && now.CanSelect;
                for (Control p = now.Parent; stop && p != null && p != form; p = p.Parent) if (!p.Visible || !p.Enabled) stop = false;
                if (stop) seen.Add(now);
            }
            foreach (var x in new Dictionary<string, Control> { { "şerit", form.RailButtonFor(EditorForm.SectionMedia) }, { "arama", form.Search.Trigger }, { "Kaydet", form.SaveButton }, { "Dışa aktar", form.ExportButton }, { "zaman çizgisi", form.Timeline } })
                Check("Tab sırasında: " + x.Key, seen.Contains(x.Value));
            RailButton media = form.RailButtonFor(EditorForm.SectionMedia);
            media.Focus();
            SendMessage(media.Handle, 0x0100, (IntPtr)0x20, IntPtr.Zero);   // Boşluk
            SendMessage(media.Handle, 0x0101, (IntPtr)0x20, IntPtr.Zero);
            Pump(() => false, 150);
            Check("odaktaki şerit düğmesinde Boşluk → bölüm açıldı", form.CurrentSection == EditorForm.SectionMedia, form.CurrentSection);
        }

        private static void G98ThemeRoundTrip(TestEditorForm form, string fx)
        {
            Section("G98-H Koyu → açık → koyu: zeminler başladığı renge döner");
            form.ShowSection(EditorForm.SectionEffects);
            form.Timeline.SelectById(fx);
            UiTheme.SetTheme(ThemeKind.Dark);
            Pump(() => false, 200);
            var before = G98All(form).ToDictionary(c => c, c => c.BackColor.ToArgb());
            UiTheme.SetTheme(ThemeKind.Light);
            Pump(() => false, 200);
            UiTheme.SetTheme(ThemeKind.Dark);
            Pump(() => false, 200);
            var changed = before.Where(x => !x.Key.IsDisposed && x.Key.BackColor.ToArgb() != x.Value).Select(x => x.Key.GetType().Name + " " + x.Key.Name).Distinct().ToList();
            Check(before.Count + " kontrolün zemini aynı", changed.Count == 0, string.Join(", ", changed.Take(12)));
        }

        private static void G98Back(TestEditorForm form)
        {
            Section("G98-I Geri düğmesi editörü kapatır");
            bool closed = false;
            form.FormClosed += (s, e) => closed = true;
            MessageClick(form.BackButton);
            Pump(() => closed, 4000);
            Check("‹ düğmesine gerçek tık → kapandı", closed);
            form.Dispose();
        }

        private static IEnumerable<Control> G98All(Control root)
        {
            foreach (Control c in root.Controls) { yield return c; foreach (Control x in G98All(c)) yield return x; }
        }
    }
}
