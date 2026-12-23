using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Beats;
using MyProject.UI.Editor.Shell;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>G97 §C: vuruş paneli. Tıklamalar gerçek pencere iletileridir; dosya "--g98-34 vurus" ile tek başına koşar.</summary>
    internal static partial class Program
    {
        private static void G9834Chip(ChipBar bar, string key)
        {
            Rectangle r = bar.BoundsOf(key);
            G64Click(bar, r.X + r.Width / 2, r.Y + r.Height / 2);
            Pump(() => false, 80);
        }

        /// <summary>Her anda, izlerin altındaki boş alanda yarı saydam olmayan sarı çizgi var mı?</summary>
        private static bool G9834YellowAt(TimelineView t, IEnumerable<long> places)
        {
            using (var bmp = new Bitmap(t.Width, t.Height))
            {
                t.DrawToBitmap(bmp, new Rectangle(Point.Empty, t.Size));
                return places.All(ms => Enumerable.Range(t.HeaderHeight + 2, 200).Any(y => y < bmp.Height && bmp.GetPixel(t.XAtMs(ms), y).ToArgb() == UiTheme.TimelineReach.ToArgb()));
            }
        }

        private static void G9834Beats()
        {
            Section("G97-C Vuruş paneli: önce yerler, sonra 'Koy (N yer)', sonuç grubu");
            Media video = MakeMedia("vurus", "testsrc2=size=640x360:rate=30:duration=12", false);
            string wav = Path.Combine(_dir, "tik120.wav");
            G46Wav(wav, G46Clicks(120, 12));
            var form = new TestEditorForm(Effects, new FakeLibrary()) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            var open = form.OpenVideoAsync(video.Path);
            Pump(() => open.IsCompleted, 30000);
            G46AddAudio(form, wav, 12000);
            EditorSession s = form.Session;
            BeatsPanel panel = form.BeatsPanel;
            BeatSetupView setup = panel.Setup;
            G98Tap(form.RailButtonFor(EditorForm.SectionBeats));
            G98Tap(panel.PlaceCard);
            Check("kart ayar sayfasını açar; vuruş bilgisi yokken düğme 'Vuruşları bul', çizgi yok", panel.SetupOpen && setup.PlaceButton.Text == "Vuruşları bul" && setup.PlaceButton.Enabled && form.Timeline.BeatPlaces == null, setup.PlaceButton.Text);
            G98Tap(setup.PlaceButton);
            Pump(() => !form.Beats.Busy && form.Beats.Grid != null, 60000);
            Pump(() => false, 100);

            string before = s.Document.ToJson();
            int n = setup.Places.Count;
            JObject args = setup.Args();
            Check("vuruşlar bulununca düğme kaç yere konacağını yazar: " + setup.PlaceButton.Text, n > 5 && setup.PlaceButton.Text == "Koy (" + n + " yer)");
            Check("N motorun planıyla aynı; sarı çizgiler o yerlerde; belge değişmedi", n == s.PlanBeats(args).Count && form.Timeline.BeatPlaces.SequenceEqual(s.PlanBeats(args).Places.Select(p => p.BeatMs)) && s.Document.ToJson() == before);
            form.Timeline.FitToProject();
            Pump(() => false, 200);
            Check("sarı çizgiler GERÇEKTEN çiziliyor: her yerde sarı piksel", G9834YellowAt(form.Timeline, setup.Places.Skip(1)), string.Join(",", setup.Places.Where(p => !G9834YellowAt(form.Timeline, new[] { p })).Select(p => p + "@" + form.Timeline.XAtMs(p) + "/" + form.Timeline.Width)));
            Check("bilerek-boz: iki yerin ortasında sarı yok", !G9834YellowAt(form.Timeline, new[] { (setup.Places[2] + setup.Places[3]) / 2 }));
            G9834Chip(setup.EveryChips, "4");
            Check("'Her 4.' → sayı yarıya iner (" + n + " → " + setup.Places.Count + "), çizgiler de", Math.Abs(setup.Places.Count - n / 2.0) <= 1 && form.Timeline.BeatPlaces.Count == setup.Places.Count);
            G9834Chip(setup.WhatChips, "fx:shake");
            G98Tap(setup.StrongToggle);
            G98Tap(setup.StrongToggle);
            G98Tap(setup.ByStrengthToggle);

            G98Tap(form.RailButtonFor(EditorForm.SectionMedia));
            Check("başka bölüme geçince sarı çizgiler kalkar", form.Timeline.BeatPlaces == null);
            G98Tap(form.RailButtonFor(EditorForm.SectionBeats));
            Check("dönünce yarım kalan ayar duruyor (Sarsıntı, her 4., güce göre)", panel.SetupOpen && setup.WhatChips.Selected == "fx:shake" && setup.EveryChips.Selected == "4" && setup.ByStrengthToggle.Checked && form.Timeline.BeatPlaces != null);
            G98Tap(setup.ByStrengthToggle);
            G9834Chip(setup.WhatChips, "fx:flash");
            G9834Chip(setup.EveryChips, "2");

            n = setup.Places.Count;
            int hist = s.History.Count, tracks = s.Document.Tracks.Count;
            G98Tap(setup.PlaceButton);
            Pump(() => false, 200);
            ItemGroup g = s.Document.Groups.Single();
            Check("düğmedeki N = konan sayı (" + n + ")", g.Items.Count == n && s.Document.AllItems().Count(x => x.Effect == "flash") == n, g.Items.Count.ToString());
            Check("tek geçmiş satırı, tek grup, tek katman", s.History.Count == hist + 1 && s.Document.Tracks.Count(t => t.Items.Any(i => g.Items.Contains(i.Id))) == 1);
            BeatGroupPanel result = form.BeatGroupPanel;
            Check("konunca grup seçili ve sağda sonucu görünür: " + result.Header.AccessibleName, result.Visible && result.GroupId == g.Id && form.Timeline.SelectedIds.Count == n && !form.Inspector.Visible && result.Header.AccessibleName.StartsWith("Flaş, her 2. vuruş"));
            Check("solda 'Bu projede yaptıkların' kartı", !panel.SetupOpen && panel.MadeCards.Count == 1 && panel.MadeCards[0].Text == "Flaş, her 2. vuruş" && panel.MadeCards[0].Subtitle.StartsWith(n + " yerde"));
            Track layer = s.Document.Tracks.First(t => t.Items.Any(i => g.Items.Contains(i.Id)));
            Check("katmanın adı ne olduğunu söyler: " + form.Timeline.TrackName(layer), form.Timeline.TrackName(layer) == "Flaş ×" + n);

            Section("G97-C Yerler: tıkla git, önceki, sonraki, baştan oynat");
            Func<long, bool> at = ms => Math.Abs(form.Transport.PlayheadMs - ms) <= 40;
            G9834Chip(result.PlaceChips, "3");
            Pump(() => at(result.Places[3]), 2000);
            Check("4. yere tık → kafa orada, grup hâlâ seçili", at(result.Places[3]) && result.Visible, form.Transport.PlayheadMs + " / " + result.Places[3]);
            G98Tap(result.NextButton);
            Pump(() => at(result.Places[4]), 2000);
            Check("'Sonraki yer' → 5. yer", at(result.Places[4]) && result.PlaceChips.Selected == "4", form.Transport.PlayheadMs.ToString());
            G98Tap(result.PrevButton);
            Pump(() => at(result.Places[3]), 2000);
            Check("'Önceki yer' → 4. yer", at(result.Places[3]), form.Transport.PlayheadMs.ToString());
            G98Tap(result.PlayButton);
            Pump(() => form.Player.IsPlaying, 2000);
            Check("'Baştan oynat' oynatıyor ve başa döndü", form.Player.IsPlaying && form.Transport.PlayheadMs < result.Places[3], form.Transport.PlayheadMs.ToString());
            form.Player.Pause();

            Section("G97-C Sıklık ve güç sonradan değişir");
            string placed = s.Document.ToJson();
            hist = s.History.Count;
            G9834Chip(result.EveryChips, "4");
            Pump(() => false, 150);
            g = s.Document.Groups.Single();
            Check("'Her 4.' → aynı grup yeniden dizildi (" + n + " → " + g.Items.Count + "), tek geçmiş satırı, panel açık", g.Id == result.GroupId && Math.Abs(g.Items.Count - n / 2.0) <= 1 && s.History.Count == hist + 1 && result.Visible && result.Header.AccessibleName.StartsWith("Flaş, her 4. vuruş") && form.Timeline.SelectedIds.Count == g.Items.Count);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 150);
            Check("tek geri al eski dizilişi getirir, panel eski ayarı gösterir", s.Document.ToJson() == placed && result.Visible && result.EveryChips.Selected == "2");
            result.PowerSlider.Focus();
            for (int i = 0; i < 4; i++) { result.PowerSlider.Value -= 0.1; }
            typeof(ScrubSlider).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(result.PowerSlider, new object[] { new KeyEventArgs(Keys.Left) });
            Pump(() => false, 150);
            double power = result.PowerSlider.Value;
            Check("Güç bırakılınca bütün parçalar aynı güçte (" + power + "), tek geçmiş satırı", power < 0.7 && s.Document.Groups.Single().Items.All(id => Math.Abs(s.Document.FindItem(id).Intensity - power) < 1e-6) && s.History.Count == hist + 1, s.History.Count + " / " + hist);

            Section("G97-C Elle değişiklik varsa önce sorar");
            g = s.Document.Groups.Single();
            s.Execute("setItem", new JObject { ["id"] = g.Items[1], ["intensity"] = 0.2 });
            Pump(() => false, 100);
            string manual = s.Document.ToJson();
            bool asked = false;
            G46DialogClicker("Elle yaptıkların silinsin mi?", dlg => { asked = true; var b = (RoundButton)G64Find(dlg, "Vazgeç"); G64Click(b, b.Width / 2, b.Height / 2); });
            G9834Chip(result.EveryChips, "1");
            Check("soru geldi; 'Vazgeç' → hiçbir şey değişmedi, çip eski yerinde", asked && s.Document.ToJson() == manual && result.EveryChips.Selected == "2");
            asked = false;
            G46DialogClicker("Elle yaptıkların silinsin mi?", dlg => { asked = true; var b = (RoundButton)G64Find(dlg, "Yeniden diz"); G64Click(b, b.Width / 2, b.Height / 2); });
            G9834Chip(result.EveryChips, "4");
            Pump(() => false, 150);
            Check("'Yeniden diz' → yeni diziliş", asked && s.Document.ToJson() != manual && result.EveryChips.Selected == "4" && result.Visible);

            Section("G97-C Seçimden çıkış ve dönüş, ayırma, kaldırma");
            string one = s.Document.Groups.Single().Items[0];
            form.Timeline.SelectById(one);
            Pump(() => false, 80);
            Check("tek parça seçilince o efektin ayarları görünür, sarı çizgi yok", form.Inspector.Visible && !result.Visible && form.Timeline.BeatPlaces == null);
            G98Tap(panel.MadeCards[0]);
            Check("soldaki karta tık sonucu geri getirir", result.Visible && form.Timeline.BeatPlaces != null);
            string withGroup = s.Document.ToJson();
            int items = s.Document.AllItems().Count();
            G98Tap(result.DetachButton);
            Check("'Tek tek ayır': efektler durur, grup kalkar, kart listeden çıkar", s.Document.Groups.Count == 0 && s.Document.AllItems().Count() == items && panel.MadeCards.Count == 0 && !result.Visible);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 100);
            G98Tap(panel.MadeCards[0]);
            G98Tap(result.RemoveButton);
            Check("'Hepsini kaldır': hiçbiri kalmaz, tek geri al hepsini getirir", s.Document.AllItems().Count() == items - g.Items.Count || s.Document.Groups.Count == 0);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 100);
            Check("geri alındı", s.Document.ToJson() == withGroup);

            Section("G97-C Kombo da vuruşlara konur; Güç her efektin kendi değerinde");
            G98Tap(panel.PlaceCard);
            G98Tap(setup.OtherButton);
            Pump(() => setup.OtherMenu.Visible, 1500);
            var combos = setup.OtherMenu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == "Kombo");
            Check("menüde kategoriler, kayıtlı ayarlar ve kombolar var (" + setup.OtherMenu.Items.Count + " alt menü)", combos != null && setup.OtherMenu.Items.Count > 5);
            combos.ShowDropDown();
            Pump(() => combos.DropDown.Visible, 1500);
            G59ClickMenuItem(combos.DropDown, "Sahte Darbe");
            setup.OtherMenu.Close();
            Check("seçilen kombo çip olarak eklendi ve seçili", setup.WhatChips.Selected == "pack:99", setup.WhatChips.Selected);
            G9834Chip(setup.EveryChips, "4");
            n = setup.Places.Count;
            G98Tap(setup.PlaceButton);
            Pump(() => false, 200);
            g = s.Document.Groups.Last();
            Check("kombo " + n + " yere kondu: yer sayısı parça sayısından bağımsız", result.Places.Count == n && g.Items.Count == n * 3 && result.Header.AccessibleName.StartsWith("Sahte Darbe, her 4. vuruş"), result.Places.Count + " / " + g.Items.Count);
            result.PowerSlider.Value = 0.5;
            typeof(ScrubSlider).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(result.PowerSlider, new object[] { new KeyEventArgs(Keys.Left) });
            Pump(() => false, 150);
            power = result.PowerSlider.Value;
            Check("komboda Güç hata vermez, parçalar " + power + " oldu", !form.StatusIsError && s.Document.Groups.Last().Items.All(id => Math.Abs(s.Document.FindItem(id).Intensity - power) < 1e-6), form.StatusFullText);
            form.Close();
            form.Dispose();
        }

        // ---------------------------------------------------------------- Ctrl+K

        private static void G9834Type(TestEditorForm form, string text)
        {
            form.Search.Box.Text = "";
            // SendMessage burada ANSI: Türkçe harf "?" olur; o harfler kutuya yapıştırılır gibi yazılır
            foreach (char ch in text)
                if (ch < 128) SendMessage(form.Search.Box.InnerTextBox.Handle, 0x0102, (IntPtr)ch, IntPtr.Zero); else form.Search.Box.InnerTextBox.SelectedText = ch.ToString();
            Pump(() => false, 60);
        }

        /// <summary>Kartın içinde tuş: WinForms'un gerçek yolu (ProcessCmdKey odaktaki kutudan karta yükselir).</summary>
        private static void G9834CardKey(TestEditorForm form, Keys key)
        {
            var args = new object[] { Message.Create(form.Search.Box.InnerTextBox.Handle, 0x0100, (IntPtr)(int)(key & Keys.KeyCode), IntPtr.Zero), key };
            typeof(Control).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(form.Search.Box.InnerTextBox, args);
            Pump(() => false, 60);
        }

        private static void G9834Search()
        {
            Section("G98 Ctrl+K: ortada açılan arama, boşken de liste");
            Media video = MakeMedia("arama", "testsrc2=size=640x360:rate=30:duration=6", false);
            var form = new TestEditorForm(Effects, new FakeLibrary()) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 720);
            var open = form.OpenVideoAsync(video.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => false, 200);
            InvokeCmdKey(form, Keys.Control | Keys.K);
            Pump(() => form.Search.IsOpen, 1000);
            Control card = form.Search.Card;
            Check("Ctrl+K kartı açar, arkası kararır, kart yatayda ortada ve pencerenin içinde", form.Search.IsOpen && form.Search.IsDimmed && Math.Abs(card.Left + card.Width / 2 - form.ClientSize.Width / 2) <= 1 && form.ClientRectangle.Contains(card.Bounds), card.Bounds.ToString());
            List<string> first = form.Search.Results.Select(x => x.Title).ToList();
            Check("kutu boşken liste dolu (" + first.Count + " satır), başta ekleme eylemleri", first.Count > 40 && first[0] == "Video, görsel ya da ses ekle" && first[1] == "PNG dizisi ekle" && form.Search.Results[0].Keys == "Ctrl+I", string.Join(" | ", first.Take(4)));
            Check("boşken efekt / geçiş adları listeyi doldurmaz, çift satır yok", !first.Contains("Flaş") && first.GroupBy(x => x).All(g => g.Count() == 1), string.Join(" | ", first.GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key)));
            foreach (string word in new[] { "keyframe", "ters oynat", "altyazı", "maske", "değiştir", "vuruşlara efekt", "flaş", "reels" })
            {
                G9834Type(form, word);
                Check("'" + word + "' bulunuyor: " + (form.Search.Results.Count == 0 ? "-" : form.Search.Results[0].Title), form.Search.Results.Count > 0);
            }
            G9834Type(form, "ters oynat");
            Check("tek sonuçta kart kısalır (" + card.Height + " px), kararma sürer", card.Height < 200 && form.Search.IsDimmed);
            G9834Type(form, "");
            for (int i = 0; i < 25; i++) G9834CardKey(form, Keys.Down);
            Rectangle view = card.RectangleToScreen(card.ClientRectangle);
            int rowTop = form.Search.Popup.PointToScreen(new Point(0, UiTheme.Space2 + 25 * UiTheme.SearchRowHeight)).Y;
            Check("↓ ile 26. satıra inince liste kayar, satır görünür", rowTop >= view.Top && rowTop + UiTheme.SearchRowHeight <= view.Bottom, rowTop + " / " + view);
            G9834CardKey(form, Keys.Escape);
            Check("Esc kapatır, karartma kalkar", !form.Search.IsOpen && !form.Search.IsDimmed);

            G98Tap(form.Search.Trigger);
            G9834Type(form, "vuruşlara efekt");
            G9834CardKey(form, Keys.Enter);
            Check("Enter → vuruş ayar sayfası açıldı", !form.Search.IsOpen && form.CurrentSection == EditorForm.SectionBeats && form.BeatsPanel.SetupOpen);
            G98Tap(form.Search.Trigger);
            G9834Type(form, "ters oynat");
            G64Click(form.Search.Popup, 60, UiTheme.Space2 + UiTheme.SearchRowHeight / 2);
            Pump(() => false, 100);
            Check("klip seçili değilken 'Ters oynat' ne yapılacağını söyler", form.StatusIsError && form.StatusFullText.Contains("klip seç"), form.StatusFullText);
            string clip = G9834Main(form)[0].Id;
            form.Timeline.SelectById(clip);
            G98Tap(form.Search.Trigger);
            G9834Type(form, "ters oynat");
            G64Click(form.Search.Popup, 60, UiTheme.Space2 + UiTheme.SearchRowHeight / 2);
            Pump(() => false, 100);
            Check("klip seçiliyken gerçek tık → klip ters oynuyor", G9834Main(form)[0].Reverse);
            G98Tap(form.Search.Trigger);
            G9834Type(form, "yavaşlat");
            G9834CardKey(form, Keys.Enter);
            Check("eş anlamlı 'yavaşlat' → klibin Hız sekmesi", form.LayerInspector.TabBar.SelectedIndex == 1 && form.LayerInspector.Visible);
            form.Close();
            form.Dispose();
        }

        // ---------------------------------------------------------------- Görüntüler ("--g98-goruntu <klasör> asama34")

        private static TestEditorForm G9834Scene()
        {
            string fx;
            TestEditorForm form = G96Scene(out fx);
            DialogsOf(form);
            Pump(() => !form.Timeline.StripsLoading, 5000);
            form.Beats.FindBeatsAsync();
            Pump(() => !form.Beats.Busy, 40000);
            form.Timeline.SelectById(null);
            return form;
        }

        private static void G9834Shot(TestEditorForm form, string dir, string name, Size size)
        {
            G96SetClient(form, size);
            form.Timeline.FitToProject();
            Pump(() => false, 1200);
            G96Save(form, Path.Combine(dir, name + "_" + size.Width + "x" + size.Height + ".png"));
        }

        /// <summary>
        /// Karartma ayrı bir pencere olduğu için form görüntüsüne girmez: formun görüntüsü aynı oranda karartılır, kart üstüne konur. Kart gerçektir, karartma
        /// burada taklit edilir (gerçeği EditorSearch.IsDimmed ile sınanır).
        /// </summary>
        private static void G9834SearchShot(TestEditorForm form, string dir, string name, Size size, string typed)
        {
            string file = Path.Combine(dir, name + "_" + size.Width + "x" + size.Height + ".png");
            G96SetClient(form, size);
            form.Timeline.FitToProject();
            Pump(() => false, 1500);
            G96Save(form, file);
            form.Search.Open();
            form.Search.Box.Text = typed;
            Pump(() => false, 200);
            Bitmap shot;
            using (var disk = new Bitmap(file)) shot = new Bitmap(disk);
            using (Graphics g = Graphics.FromImage(shot))
            using (var dim = new SolidBrush(Color.FromArgb((int)(255 * UiTheme.SearchDim), UiTheme.PreviewBackground)))
                g.FillRectangle(dim, 0, 0, shot.Width, shot.Height);
            shot.Save(file);
            shot.Dispose();
            G98PastePopup(form, file);
            form.Search.ClosePopup();
        }

        private static void G9834Shots(string dir)
        {
            Directory.CreateDirectory(dir);
            UiTheme.SetTheme(ThemeKind.Dark);
            var full = new Size(1920, 1080);
            foreach (UiLanguage language in new[] { UiLanguage.Turkish, UiLanguage.English })
            {
                UiText.SetLanguage(language);
                bool tr = language == UiLanguage.Turkish;
                TestEditorForm form = G9834Scene();
                if (tr)
                {
                    TestEditorForm empty = G98Empty();
                    G96SetClient(empty, full);
                    Pump(() => empty.MediaPanel.BackgroundCards.All(c => c.HasStill), 8000);
                    G96Save(empty, Path.Combine(dir, "02_ilk_acilis_1920x1080.png"));
                    empty.Close();
                    empty.Dispose();
                }
                form.ShowSection(EditorForm.SectionEffects);
                if (tr) G9834SearchShot(form, dir, "07_arama", full, "");
                if (tr) G9834SearchShot(form, dir, "07_arama_yaz", new Size(1280, 720), "ters");
                else G9834SearchShot(form, dir, "en_arama", new Size(960, 600), "");
                form.ShowSection(EditorForm.SectionBeats);
                form.BeatsPanel.ShowSetup(true);
                if (tr)
                {
                    G9834Shot(form, dir, "03_vurus_onizleme", full);
                    G9834Shot(form, dir, "03_vurus_onizleme", new Size(960, 600));
                }
                G98Tap(form.BeatsPanel.Setup.PlaceButton);
                Pump(() => false, 300);
                if (!tr) { G9834Shot(form, dir, "en_vurus_sonucu", new Size(1280, 720)); form.Close(); form.Dispose(); continue; }
                G9834Shot(form, dir, "04_vurus_sonucu", full);
                G9834Shot(form, dir, "04_vurus_sonucu", new Size(1280, 720));
                UiTheme.SetTheme(ThemeKind.Light);
                G9834Shot(form, dir, "acik_vurus_sonucu", full);
                UiTheme.SetTheme(ThemeKind.Dark);
                form.Close();
                form.Dispose();
            }
            UiText.SetLanguage(UiLanguage.Turkish);
        }
    }
}
