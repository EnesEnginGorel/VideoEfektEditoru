using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Presets;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G80: "@showIf" koşullu satırlar editörde. Koşul sağlanmayınca satır gizlenmez: soluk ve kilitli durur, altında neden yazar.
    /// Seçim gerçek fare iletisiyle değiştirilir; satır hemen açılır, hiçbir şey kaymaz, tek geri al yeter.
    /// </summary>
    internal static partial class Program
    {
        private static void RunG80Tests(Media unused)
        {
            Section("G80) Koşullu ayar satırları (@showIf): soluk + kilitli + neden notu");
            Media video = MakeMedia("g80", "testsrc2=size=640x360:rate=30:duration=8", false);
            TestEditorForm form = G79NewForm(video, Effects);
            G80ChoiceTabs(form);
            G80KeyedController(form);
            G80Generators(form);
            form.Close();
            Application.DoEvents();
            form.Dispose();
        }

        /// <summary>Sekmenin index'inci hapına gerçek fare iletisi (down + up). Sekme görünür değilse önce kaydırılır.</summary>
        private static void G80ClickPill(Panel scroll, SegmentedTabs tabs, int index)
        {
            if (!scroll.RectangleToScreen(scroll.ClientRectangle).Contains(Center(tabs))) BringIntoView(scroll, tabs);
            Rectangle r = tabs.PillRect(index);
            var at = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            Check("tıklanacak hapın üstünde başka pencere / denetim yok", WindowFromPoint(tabs.PointToScreen(at)) == tabs.Handle);
            G64Click(tabs, at.X, at.Y);
            Pump(() => false, 250);
        }

        private static void G80OpenAdvanced(ItemInspector ii)
        {
            if (!ii.ParamPanel.AdvancedOpen) G70Click(ii.ScrollHost, ii.ParamPanel.AdvancedToggleRow);
            Pump(() => false, 100);
        }

        private static void G80ChoiceTabs(EditorForm form)
        {
            EditorSession s = form.Session;
            ItemInspector ii = form.Inspector;
            ParamPanel panel = ii.ParamPanel;
            Panel scroll = ii.ScrollHost;

            string fx = G70Add(form, "lightleak");
            G70Select(form, fx);
            G80OpenAdvanced(ii);

            const string note = "Yalnız Kaynak = Nokta iken çalışır";
            Check("lightleak 'Otomatik': Kaynak X/Y gizlenmedi ama kilitli",
                panel.IsParamRowShown("sx") && panel.IsParamRowShown("sy") && panel.IsParamLocked("sx") && panel.IsParamLocked("sy")
                && !panel.GetNumeric("sx").Enabled && !panel.GetNumeric("sy").Enabled);
            Check("satırın altında neden yazıyor: '" + panel.GetConditionNote("sx") + "'", panel.GetConditionNote("sx") == note && panel.GetConditionNote("sy") == note);
            Check("kilitli satırda ◇ de kapalı", !panel.GetKeyButton("sx").Enabled);
            Check("koşulsuz satır etkilenmedi (Işık parlaklığı açık)", !panel.IsParamLocked("strength") && panel.GetNumeric("strength").Enabled);
            G80Shots(form, "lightleak_kilitli");

            // Kaydırma sıçramasın: seçim sekmeleri görünür kalacak kadar aşağı kaydır, sonra tıkla
            scroll.AutoScrollPosition = new Point(0, 0);
            Application.DoEvents();
            SegmentedTabs tabs = panel.GetChoiceTabs("origin");
            int top = tabs.PointToScreen(Point.Empty).Y - scroll.RectangleToScreen(scroll.ClientRectangle).Top;
            scroll.AutoScrollPosition = new Point(0, Math.Max(0, top - 8));
            Pump(() => false, 150);
            Control block = panel.GetConditionBlock("sx");
            int scrolled = -scroll.AutoScrollPosition.Y;
            Point where = block.PointToScreen(Point.Empty);
            int height = block.Height, history = s.HistoryPosition;
            Check("panel aşağı kaydırılmış durumda (" + scrolled + " px)", scrolled > 0);

            G80ClickPill(scroll, tabs, 1);
            Check("gerçek tık 'Nokta' → seçim 1 ve TEK geri al adımı", panel.GetChoiceIndex("origin") == 1 && s.HistoryPosition == history + 1);
            Check("Kaynak X/Y hemen açıldı, not kayboldu, ◇ açık",
                !panel.IsParamLocked("sx") && !panel.IsParamLocked("sy") && panel.GetNumeric("sx").Enabled && panel.GetKeyButton("sx").Enabled
                && panel.GetConditionNote("sx").Length == 0);
            Check("kaydırma sıçramadı (" + (-scroll.AutoScrollPosition.Y) + " px)", -scroll.AutoScrollPosition.Y == scrolled);
            Check("koşullu satır yerinden oynamadı (konum ve yükseklik aynı)",
                panel.GetConditionBlock("sx") == block && block.PointToScreen(Point.Empty) == where && block.Height == height);
            G80Shots(form, "lightleak_acik");

            G70Undo(form);
            Check("tek geri al: seçim 'Otomatik', satırlar yine kilitli",
                s.HistoryPosition == history && panel.GetChoiceIndex("origin") == 0 && panel.IsParamLocked("sx") && panel.GetConditionNote("sx") == note);
            G70Remove(form, fx);
        }

        private static void G80KeyedController(EditorForm form)
        {
            EditorSession s = form.Session;
            ItemInspector ii = form.Inspector;
            ParamPanel panel = ii.ParamPanel;

            string fx = G70Add(form, "sc_uzatma");
            G70Select(form, fx);
            G80OpenAdvanced(ii);
            Check("sc_uzatma açı 0°: Başlangıç Y kilitli, X açık — '" + panel.GetConditionNote("cy") + "'",
                panel.IsParamLocked("cy") && !panel.IsParamLocked("cx") && panel.GetConditionNote("cy").StartsWith("Yalnız Yön", StringComparison.Ordinal));

            int history = s.HistoryPosition;
            G70Type(ii.ScrollHost, panel.GetNumeric("angleDeg"), 90);
            Check("Yön'e 90 yazıldı → Y açıldı, X kilitlendi", !panel.IsParamLocked("cy") && panel.IsParamLocked("cx") && s.HistoryPosition == history + 1);
            G70Undo(form);
            Check("geri al → Y yine kilitli, X açık", panel.IsParamLocked("cy") && !panel.IsParamLocked("cx"));

            // Kontrol eden parametre anahtarlı (◆): koşul o anki değere bakar
            G79Set(form, fx, "params.angleDeg", 0, 0);
            G79Set(form, fx, "params.angleDeg", 4000, 90);
            G79Seek(form, 0);
            Control block = panel.GetConditionBlock("cy");
            int top = block.Top;
            Check("anahtarlı Yön, 0 sn (0°): Y kilitli", panel.IsParamLocked("cy") && !panel.IsParamLocked("cx"));
            G79Seek(form, 60);
            Check("2 sn (45°): ikisi de açık, satır kaymadı", !panel.IsParamLocked("cy") && !panel.IsParamLocked("cx") && block.Top == top);
            G79Seek(form, 120);
            Check("4 sn (90°): Y açık, X kilitli", !panel.IsParamLocked("cy") && panel.IsParamLocked("cx"));
            G79Seek(form, 0);
            G70Remove(form, fx);
        }

        /// <summary>Üretici ayarlarını (LayerInspector → "Ayarlar") denetçide açar, klip kimliğini döner.</summary>
        private static string G80OpenGenerator(EditorForm form, string generator)
        {
            CommandResult r = form.Session.Execute("addGenerator", new JObject { ["generator"] = generator, ["startMs"] = 0, ["durationMs"] = 8000 });
            if (!r.Ok) throw new InvalidOperationException(string.Join("; ", r.Errors));
            string clip = r.CreatedIds[0];
            Application.DoEvents();
            form.Timeline.SelectById(clip);
            LayerInspector li = form.LayerInspector;
            Pump(() => li.Visible && li.ItemId == clip, 3000);
            G70Click(li.ScrollHost, li.GeneratorSettingsButton);
            string genFx = form.Session.Document.FindClip(clip).Generator.Id;
            Pump(() => form.Inspector.Visible && form.Inspector.ItemId == genFx, 3000);
            Pump(() => false, 150);
            return clip;
        }

        private static void G80CloseGenerator(EditorForm form, string clip)
        {
            form.Timeline.ClearSelection();
            form.Session.Execute("removeItem", new JObject { ["id"] = clip });
            Pump(() => false, 150);
        }

        private static void G80Generators(EditorForm form)
        {
            EditorSession s = form.Session;
            ItemInspector ii = form.Inspector;
            ParamPanel panel = ii.ParamPanel;

            // Renk satırları + sekmeli seçimler
            string clip = G80OpenGenerator(form, "gradient");
            Check("gradient '2 renk': Renk 3 ve 4 kilitli (renk kutusu pasif)",
                panel.IsParamLocked("color3") && panel.IsParamLocked("color4") && !panel.GetSwatch("color3").Enabled && !panel.GetSwatch("color4").Enabled);
            G80ClickPill(ii.ScrollHost, panel.GetChoiceTabs("colorCount"), 1);
            Check("'3 renk' → Renk 3 açık, Renk 4 kilitli", !panel.IsParamLocked("color3") && panel.GetSwatch("color3").Enabled && panel.IsParamLocked("color4"));
            G80ClickPill(ii.ScrollHost, panel.GetChoiceTabs("kind"), 1);
            Check("'Işınsal' → Açı ve Dönme hızı kilitli, Genişlik açık", panel.IsParamLocked("angleDeg") && panel.IsParamLocked("spin") && !panel.IsParamLocked("spread"));
            BringIntoView(ii.ScrollHost, panel.GetSwatch("color3"));   // kilitli Renk 4 ve Açı satırları görüntüye girsin
            G80Shots(form, "gradient");
            G80CloseGenerator(form, clip);

            // Açılır listeli seçim (4'ten fazla seçenek)
            clip = G80OpenGenerator(form, "pattern");
            Check("pattern 'Şerit': Kalınlık açık", panel.GetChoiceCombo("kind") != null && !panel.IsParamLocked("thickness"));
            int history = s.HistoryPosition;
            panel.GetChoiceCombo("kind").SelectedIndex = 1;
            Pump(() => false, 250);
            Check("açılır listeden 'Dama' → Kalınlık kilitli, tek geri al adımı — '" + panel.GetConditionNote("thickness") + "'",
                panel.IsParamLocked("thickness") && s.HistoryPosition == history + 1);
            G70Undo(form);
            Check("geri al → Kalınlık yine açık", !panel.IsParamLocked("thickness"));
            G80CloseGenerator(form, clip);
        }

        private static void G80Shots(EditorForm form, string name)
        {
            string dir = Path.Combine(Path.GetTempPath(), "G80_png");
            Directory.CreateDirectory(dir);
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Pump(() => false, 450);
                string file = "g80_" + name + "_" + (theme == MyProject.UI.ThemeKind.Dark ? "koyu" : "acik_tema") + ".png";
                string png = Path.Combine(dir, file);
                try { SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents); }
                catch (System.ComponentModel.Win32Exception)
                {
                    // ekrandan okuma yoksa formun kendi çizimi kaydedilir
                    using (var bmp = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(png, ImageFormat.Png);
                    }
                }
                Console.WriteLine("   PNG: " + png);
                Check("ekran görüntüsü " + file + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 150);
        }
    }
}
