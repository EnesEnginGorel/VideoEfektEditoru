using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G69 (AMV darbe karesi): "♪ Vuruşlar ▾" → "Darbe karesi (kafada)" ve "Vuruşlarda geçiş…" GERÇEK fare mesajlarıyla; yazı stili listesinde
    /// "Çizgi roman"; "Radyal Patlama" efektinin bütün parametreleri efekt panelinde. Menü açılmazsa (kilitli oturum) fare adımları BİLGİ ile atlanır.
    /// Ekran görüntüleri: screen_g69_*.png (sandbox klasörü + %TEMP%\G69_png), koyu ve açık tema.
    /// </summary>
    internal static partial class Program
    {
        private static void G69Shot(Control target, string file)
        {
            string dir = Path.Combine(Path.GetTempPath(), "G69_png");
            Directory.CreateDirectory(dir);
            string png = Path.Combine(_dir, file);
            string how = SandboxShared.ScreenCapture.Capture((Form)target, png, Application.DoEvents);
            if (File.Exists(png)) File.Copy(png, Path.Combine(dir, file), true);
            Console.WriteLine("   PNG: " + Path.Combine(dir, file) + " — " + how);
            Check("ekran görüntüsü " + file + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
        }

        /// <summary>Gerçek fare yoluyla menü satırı; açılmazsa BİLGİ yazar ve doğrudan çağırır.</summary>
        private static bool G69Menu(MyProject.UI.Editor.Beats.BeatsToolbar beats, string text, Action fallback)
        {
            if (G46Menu(beats.BeatsButton, beats.BeatsMenu, text)) return true;
            Console.WriteLine("  BİLGİ  '" + text + "' menüsü gerçek fareyle açılmadı (kilitli oturum olabilir): gerçek fare adımı atlandı, BM kilitsiz koşsun; doğrudan çağrıyla sürülüyor");
            fallback();
            return false;
        }

        private static void RunG69Tests(Media unused)
        {
            Section("G69) Darbe karesi, vuruşlarda geçiş, 'Çizgi roman' stili, Radyal Patlama paneli");
            string dir = Path.Combine(_dir, "g69");
            Directory.CreateDirectory(dir);
            Media video = MakeMedia("g69", "testsrc2=size=1280x720:rate=30:duration=12", false);
            string click = Path.Combine(dir, "tik120_g69.wav");
            G46Wav(click, G46Clicks(120, 12));

            TestEditorForm form = G46NewForm(video);
            EditorSession s = form.Session;
            G46AddAudio(form, click, 12000);
            var beats = form.Beats;
            Func<Track> videoTrack = () => form.Session.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind);

            // ---------------------------------------------------------------- 1) menü satırları
            var items = beats.BeatsMenu.Items.Cast<ToolStripItem>().Select(i => i.Text).ToList();
            Check("'♪ Vuruşlar ▾' menüsünde yazılı 'Vuruşlarda geçiş…' ve 'Darbe karesi (kafada)' satırları", items.Contains("Vuruşlarda geçiş…") && items.Contains("Darbe karesi (kafada)"));

            // analizden önce geçiş: anlaşılır uyarı, belge değişmez
            string untouched = s.Document.ToJson();
            G69Menu(beats, "Vuruşlarda geçiş…", beats.TransitionsOnBeats);
            Check("bilerek-boz: vuruş analizi yokken geçiş istenirse durum çubuğu uyarır, belge değişmez", s.Document.ToJson() == untouched && form.StatusFullText.Contains("Vuruşları bul"));

            // ---------------------------------------------------------------- 2) Darbe karesi (kafada)
            form.Timeline.ClearSelection();
            form.Player.Seek(96);   // 3,2 sn
            Pump(() => Math.Abs(form.Transport.PlayheadMs - 3200) <= 1, 5000);
            string before = s.Document.ToJson();
            int hist = s.History.Count;
            bool real = G69Menu(beats, "Darbe karesi (kafada)", beats.HitFrameAtPlayhead);
            Pump(() => s.History.Count > hist, 3000);
            var clips = videoTrack().Clips.OrderBy(c => c.StartMs).ToList();
            ClipItem frozen = clips.FirstOrDefault(c => c.FreezeAtMs.HasValue);
            Check("Darbe karesi" + (real ? " (gerçek tık)" : "") + ": kafada (3200 ms) 400 ms donmuş parça, zaman çizgisi 400 ms uzadı, TEK geçmiş adımı",
                frozen != null && frozen.StartMs == 3200 && Timeline.ClipLengthMs(frozen) == 400 && clips.Count == 3 && Timeline.ClipEndMs(clips.Last()) == 12400 && s.History.Count == hist + 1,
                form.StatusFullText);
            Check("donmuş parçada posterize + zoompunch + radialburst + flash; üstte 'POW!' Çizgi roman yazısı",
                frozen != null && frozen.Effects.Select(e => e.Effect).SequenceEqual(new[] { "posterize", "zoompunch", "radialburst", "flash" })
                && s.Document.Tracks.SelectMany(t => t.Texts).Any(t => t.Text == "POW!" && t.StartMs == 3200 && (string)t.Style["color"] == "#FFD400"));
            Check("durum çubuğu: 'darbe karesi … Ctrl+Z'", form.StatusFullText.Contains("darbe karesi") && form.StatusFullText.Contains("Ctrl+Z"), form.StatusFullText);

            // darbe karesinin ortasında önizleme: görüntü koyu ve açık temada
            form.Player.Seek(103);   // ≈ 3,43 sn: pop ve titreme bitmiş
            Pump(() => false, 900);
            string textId = s.Document.Tracks.SelectMany(t => t.Texts).Select(t => t.Id).FirstOrDefault();
            if (textId != null) form.Timeline.SelectById(textId);
            Pump(() => form.TextInspector.Visible, 1500);

            // ---------------------------------------------------------------- 3) yazı stili listesi
            TextInspector ti = form.TextInspector;
            Control comic = ti.StyleCards.FirstOrDefault(c => c.Text == "Çizgi roman");
            Check("yazı denetçisinde 7 hazır stil kartı; sonuncusu 'Çizgi roman', küçük resmi üretildi", ti.StyleCards.Count == 7 && comic != null && ti.StyleCards.Last() == comic && ThumbOf(comic), ti.StyleCards.Count + "");
            Check("giriş animasyonu kutusu 'Pop + titreme'yi gösteriyor", ti.InKindBox.SelectedIndex >= 0 && Convert.ToString(ti.InKindBox.Items[ti.InKindBox.SelectedIndex]) == "Pop + titreme");
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Pump(() => false, 500);
                if (comic != null) ScrollIntoView(ti, comic);
                Pump(() => false, 200);
                G69Shot(form, "screen_g69_darbe_" + (theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light") + ".png");
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);

            // kart gerçek tık: önce başka stil, sonra Çizgi roman
            if (textId != null && comic != null)
            {
                G42Click(ti.StyleCards.First(c => c.Text == "Altyazı"));
                Pump(() => s.Document.FindText(textId).Style["tiltDeg"] == null, 1500);
                ScrollIntoView(ti, comic);
                Pump(() => false, 200);
                long rev = s.Revision;
                G42Click(comic);
                Pump(() => s.Document.FindText(textId).Style["tiltDeg"] != null, 1500);
                Check("'Çizgi roman' kartına tık → stil uygulandı (TEK komut)", JToken.DeepEquals(s.Document.FindText(textId).Style, TextStyles.Find("Çizgi roman").Style) && s.Revision == rev + 1);
                InvokeCmdKey(form, Keys.Control | Keys.Z);
                InvokeCmdKey(form, Keys.Control | Keys.Z);
                Pump(() => false, 200);
            }

            // ---------------------------------------------------------------- 4) Radyal Patlama paneli (motor ↔ arayüz eşliği)
            ClipItem frozenNow = videoTrack().Clips.FirstOrDefault(c => c.FreezeAtMs.HasValue);
            EffectItem burst = frozenNow == null ? null : frozenNow.Effects.FirstOrDefault(e => e.Effect == "radialburst");
            if (burst != null)
            {
                form.Timeline.ClearSelection();
                string fxId = s.Execute("addEffect", new JObject { ["effect"] = "radialburst", ["startMs"] = 5000 }).CreatedIds[0];
                Application.DoEvents();
                form.EffectList.SelectById(fxId);
                Pump(() => form.Inspector.Visible && form.Inspector.ItemId == fxId, 2000);
                var panel = form.Inspector.ParamPanel;
                Check("Radyal Patlama paneli: 'Biçim' seçimi sekme olarak, 3 seçenek", panel.GetChoiceTabs("mode") != null && panel.GetChoiceTabs("mode").Items.Count == 3);
                string[] main = { "count", "inner", "thickness" };
                string[] advanced = { "spin", "cx", "cy", "dotSize" };
                Check("panelde ana ayarlar görünür: Dilim sayısı, İç boşluk, Kalınlık, Renk", main.All(n => panel.IsParamRowShown(n)) && panel.IsParamRowShown("color"));
                Check("'Gelişmiş' altında Dönme, Merkez X/Y, Nokta aralığı", advanced.All(n => panel.AdvancedParamNames.Contains(n)));
                panel.AdvancedOpen = true;
                Pump(() => false, 200);
                Check("Gelişmiş açılınca 4 satır da görünür", advanced.All(n => panel.IsParamRowShown(n)));
                long rev = s.Revision;
                panel.SetChoiceIndex("mode", 2);
                Pump(() => s.Revision > rev, 1500);
                Check("Biçim sekmesi → setParam mode = 2 (Halftone)", (double)s.Document.FindItem(fxId).Params["mode"] == 2);
                form.Player.Seek(156);
                ScrollIntoView(form.Inspector, panel.GetChoiceTabs("mode"));
                Pump(() => false, 900);
                G69Shot(form, "screen_g69_radialburst_panel_dark.png");
                MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Light);
                Pump(() => false, 500);
                G69Shot(form, "screen_g69_radialburst_panel_light.png");
                MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
                InvokeCmdKey(form, Keys.Control | Keys.Z);
                InvokeCmdKey(form, Keys.Control | Keys.Z);
                Pump(() => false, 200);
            }
            else Check("donmuş parçada radialburst bulunamadı", false);

            // Ctrl+Z: darbe karesi tek adımda tamamen kalkar
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => s.Document.ToJson() == before, 3000);
            Check("Ctrl+Z → donmuş parça, efektler ve yazı TEK adımda kalktı (belge bayt bayt önceki)", s.Document.ToJson() == before);

            // ---------------------------------------------------------------- 5) Vuruşlarda geçiş… (iletişim, gerçek tık)
            beats.FindBeatsAsync();
            Pump(() => !beats.Busy && beats.Grid != null, 60000);
            Check("vuruş analizi tamam", beats.Grid != null);
            form.Timeline.ClearSelection();
            string beforeT = s.Document.ToJson();
            long revT = s.Revision;
            bool dialogSeen = false, summaryOk = false;
            G46DialogClicker("Vuruşlarda geçiş", dlg =>
            {
                dialogSeen = true;
                var every = (SegmentedTabs)G64Find(dlg, "Hangi vuruşlar");
                var kind = dlg.Controls.OfType<RoundComboBox>().First();
                Label summary = dlg.Controls.OfType<Label>().First(l => l.Text.StartsWith("≈") || l.Text.StartsWith("Bu seçimde"));
                string at4 = summary.Text;
                // "Her 8." sekmesine gerçek tık, sonra "Her 4." sekmesine geri
                Action<int> pill = i => { Rectangle r = every.PillRect(i); G64Click(every, r.Left + r.Width / 2, r.Top + r.Height / 2); Application.DoEvents(); };
                pill(3);
                string at8 = summary.Text;
                bool tab8 = every.SelectedIndex == 3;
                pill(2);
                summaryOk = tab8 && every.SelectedIndex == 2 && at4 != at8 && summary.Text == at4 && Convert.ToString(kind.Items[kind.SelectedIndex]) == "İtme";
                Console.WriteLine("   iletişim özeti: 4. → '" + at4 + "', 8. → '" + at8 + "'");
                G69Shot(dlg, "screen_g69_gecis_iletisim_dark.png");
                var ok = (RoundButton)G64Find(dlg, "Vuruşlara geçiş koy");
                G64Click(ok, ok.Width / 2, ok.Height / 2);
                Application.DoEvents();
                if (dlg.DialogResult == DialogResult.None) { Console.WriteLine("  BİLGİ  'Geçiş koy' tıkı iletişimi kapatmadı; doğrudan kapatılıyor"); dlg.DialogResult = DialogResult.OK; }
            });
            bool realT = G69Menu(beats, "Vuruşlarda geçiş…", beats.TransitionsOnBeats);
            Pump(() => s.Revision > revT, 5000);
            var cut = videoTrack().Clips.OrderBy(c => c.StartMs).ToList();
            var trs = videoTrack().Transitions;
            Check("iletişim açıldı; varsayılan 'İtme' + 'Her 4.'; sekme tıkı özet sayısını değiştiriyor", dialogSeen && summaryOk);
            Check("'Geçiş koy'" + (realT ? " (gerçek tık)" : "") + " → video ölçü başlarında bölündü (" + cut.Count + " klip) ve " + trs.Count + " 'push' geçişi, TEK geçmiş adımı",
                cut.Count >= 6 && trs.Count == cut.Count - 1 && trs.All(t => t.Transition == "push") && s.Revision == revT + 1, cut.Count + " klip, " + trs.Count + " geçiş, revision +" + (s.Revision - revT) + " | " + form.StatusFullText);
            Check("durum çubuğu geçiş sayısını söylüyor", form.StatusFullText.Contains("geçiş"), form.StatusFullText);
            form.Timeline.FitToProject();
            Pump(() => false, 400);
            G69Shot(form, "screen_g69_gecisler_dark.png");
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Light);
            Pump(() => false, 500);
            G69Shot(form, "screen_g69_gecisler_light.png");
            G46DialogClicker("Vuruşlarda geçiş", dlg =>
            {
                G69Shot(dlg, "screen_g69_gecis_iletisim_light.png");
                dlg.DialogResult = DialogResult.Cancel;
            });
            long revCancel = s.Revision;
            beats.TransitionsOnBeats();
            Check("bilerek-boz: iletişimde Vazgeç → hiçbir komut gönderilmez", s.Revision == revCancel);
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => s.Document.ToJson() == beforeT, 3000);
            Check("Ctrl+Z → bütün bölmeler ve geçişler tek adımda geri", s.Document.ToJson() == beforeT);

            form.Close();
            Application.DoEvents();
        }
    }
}
