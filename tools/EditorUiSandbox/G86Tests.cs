using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G86-1: editör İngilizce açıldığında araç çubuğu, menüler, ipuçları, zaman çizgisi ve pencereler. Denetçiler, kütüphane paneli ve efekt
    /// listesinin seçiliyken denetimi G862Tests'te. PNG'ler %TEMP%\G86_png altında (koyu + açık, 1280 ve 1920).
    /// </summary>
    internal static partial class Program
    {
        private static readonly Regex G86Turkish = new Regex("[çğışöüÇĞİŞÖÜ]");

        private static void RunG86Tests(Media video)
        {
            Section("G86) Editörün İngilizcesi");
            UiText.SetLanguage(UiLanguage.English);
            try
            {
                TestEditorForm form = G79NewForm(video, Effects);
                string fx = G70Add(form, "flash");
                form.Session.Execute("addText", new JObject { ["text"] = "Hello", ["startMs"] = 500, ["durationMs"] = 2000 });
                form.Session.Execute("addMarker", new JObject { ["atMs"] = 1500 });
                Pump(() => false, 300);
                G86Texts(form);
                foreach (int width in new[] { 1280, 1920 })
                {
                    // ekrandan büyük pencereyi Windows kırpar: görüntü formun kendi çiziminden alınır (CPU önizleme)
                    form.ClientSize = new Size(width, width == 1280 ? 800 : 1010);
                    Pump(() => false, 500);
                    foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
                    {
                        UiTheme.SetTheme(theme);
                        Pump(() => false, 450);
                        G86Shot(form, "g86_editor_" + width + "_" + theme.ToString().ToLowerInvariant() + ".png");
                    }
                    UiTheme.SetTheme(ThemeKind.Dark);
                }
                using (var dlg = new ShortcutsDialog(new ShortcutMap())) G86Dialog(dlg, "g86_shortcuts");
                form.Close();
                Application.DoEvents();
                form.Dispose();
            }
            finally
            {
                UiTheme.SetTheme(ThemeKind.Dark);
                UiText.SetLanguage(UiLanguage.Turkish);
            }
        }

        private static void G86Texts(EditorForm form)
        {
            var texts = new List<string>();
            var menus = new List<ContextMenuStrip> { form.SplitMenu, form.DeleteMenu, form.Beats.BeatsMenu, form.Beats.PlatformMenu };
            foreach (ContextMenuStrip menu in menus) G86Items(menu.Items, texts);
            foreach (Control c in G83All(form))
            {
                if (!string.IsNullOrEmpty(c.Text) && !(c is TextBox)) texts.Add(c.Text);
                if (!string.IsNullOrEmpty(c.AccessibleName)) texts.Add(c.AccessibleName);
            }
            List<string> bad = texts.Where(t => G86Turkish.IsMatch(t) && !MyProject.Engine.PlatformTable.All.Any(p => t.StartsWith(p.Title, StringComparison.Ordinal))).Distinct().ToList();
            Check("G86 araç çubuğu, menüler, geçmiş ve zaman çizgisinde Türkçe harfli yazı yok (" + texts.Count + " metin)", texts.Count > 40 && bad.Count == 0, string.Join(" | ", bad.Take(12)));
            Check("G86 birkaç İngilizce metin yerinde", texts.Contains("Export") && texts.Contains("Split on all tracks") && texts.Contains("Beats"));
        }

        private static void G86Items(ToolStripItemCollection items, List<string> into)
        {
            foreach (ToolStripItem item in items)
            {
                if (!string.IsNullOrEmpty(item.Text)) into.Add(item.Text);
                if (!string.IsNullOrEmpty(item.ToolTipText)) into.Add(item.ToolTipText);
                var drop = item as ToolStripDropDownItem;
                if (drop != null) G86Items(drop.DropDownItems, into);
            }
        }

        private static void G86Dialog(Form dlg, string name)
        {
            dlg.StartPosition = FormStartPosition.Manual;
            dlg.Location = new Point(10, 10);
            dlg.ShowInTaskbar = false;
            dlg.Show();
            Pump(() => false, 300);
            foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(theme);
                Pump(() => false, 300);
                G86Shot(dlg, name + "_" + theme.ToString().ToLowerInvariant() + ".png");
            }
            UiTheme.SetTheme(ThemeKind.Dark);
            dlg.Hide();
        }

        private static void G86Shot(Form form, string file)
        {
            string dir = Path.Combine(Path.GetTempPath(), "G86_png");
            Directory.CreateDirectory(dir);
            string png = Path.Combine(dir, file);
            using (var bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(png, ImageFormat.Png);
            }
            Check("ekran görüntüsü " + file + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
        }
    }
}
