using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.UI;
using MyProject.UI.Combos;
using MyProject.UI.Editor;
using MyProject.UI.Library;
using Newtonsoft.Json.Linq;

namespace PackUiSandbox
{
    /// <summary>G89: Kütüphanem › Kombolar canlı kart ızgarası: menü (gerçek fare mesajı), ad değiştir, kopyala, sil, dışa/içe aktar, eski kombo, boş durum.</summary>
    internal static partial class Program
    {
        private static string G89Content(params string[] effects)
        {
            var items = new JArray(effects.Select((e, i) => JObject.Parse("{\"type\":\"effect\",\"lane\":0,\"effect\":\"" + e + "\",\"startMs\":" + i * 120
                + ",\"seed\":" + (i + 3) + ",\"params\":{},\"envelope\":{\"attackMs\":60,\"holdMs\":120,\"decayMs\":400,\"curve\":\"exp\"}}")));
            items.Add(JObject.Parse("{\"type\":\"text\",\"lane\":1,\"text\":\"DARBE\",\"startMs\":80,\"durationMs\":800,\"transform\":{\"x\":0.5,\"y\":0.5},\"style\":{\"sizePx\":200}}"));
            items.Add(JObject.Parse("{\"type\":\"sfx\",\"lane\":2,\"startMs\":0,\"inMs\":0,\"outMs\":600,\"synth\":{\"kind\":\"impact\",\"params\":{\"durationMs\":600},\"seed\":4}}"));
            return new JObject { ["schemaVersion"] = 1, ["durationMs"] = 900, ["lanes"] = JArray.Parse("[{\"kind\":\"effects\"},{\"kind\":\"text\"},{\"kind\":\"audio\"}]"), ["items"] = items }.ToString();
        }

        private static bool G89Pump(Func<bool> done, int ms)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms) { Application.DoEvents(); if (done()) return true; System.Threading.Thread.Sleep(5); }
            return done();
        }

        private static void G89Mouse(Control c, int x, int y, bool right = false)
        {
            IntPtr at = (IntPtr)((y << 16) | (x & 0xFFFF));
            SendMessage(c.Handle, 0x0200, IntPtr.Zero, at);
            SendMessage(c.Handle, right ? 0x0204 : 0x0201, (IntPtr)(right ? 2 : 1), at);
            SendMessage(c.Handle, right ? 0x0205 : 0x0202, IntPtr.Zero, at);
            Application.DoEvents();
        }

        private static void G89Shot(Form form, string name)
        {
            G89Pump(() => false, 400);
            string png = Path.Combine(Path.GetTempPath(), "PackUiSandbox", name + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(png));
            using (var bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            }
            Console.WriteLine("   PNG: " + png);
        }

        /// <summary>Kartın "…" düğmesine gerçek tık → açılan menüde maddeye gerçek tık.</summary>
        private static bool G89Menu(ComboLibraryView view, int packId, string item)
        {
            LibraryCard card = view.CardOf(packId);
            G89Mouse(card, card.MenuRect.X + card.MenuRect.Width / 2, card.MenuRect.Y + card.MenuRect.Height / 2);
            G89Pump(() => view.OpenMenu != null && view.OpenMenu.Visible, 1500);
            ContextMenuStrip menu = view.OpenMenu;
            ToolStripItem found = menu == null ? null : menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Name == item);
            if (found == null) { if (menu != null) menu.Close(); return false; }
            Rectangle r = found.Bounds;
            G89Mouse(menu, r.X + r.Width / 2, r.Y + r.Height / 2);
            if (menu.Visible) menu.Close();
            Application.DoEvents();
            return true;
        }

        private static void TestComboLibrary(int a)
        {
            Console.WriteLine("-- G89. Kütüphanem › Kombolar");
            var service = new PackService();
            foreach (Pack p in service.GetPacks()) service.DeletePack(p.PackId);   // yalnız bu test kullanıcısının kombolari

            using (var kut = new KutuphanemForm { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), TopMost = true })   // düğme tıkı, üstünde başka pencere varken sayılmaz
            {
                kut.FindEditor = () => null;
                bool editorAsked = false;
                kut.EditorFactory = () => { editorAsked = true; return null; };
                kut.Show();
                kut.SelectTab("kombolar");
                ComboLibraryView view = kut.CombosView;
                G89Pump(() => view.EmptyVisible, 2000);
                Check("G89 boş durum: ne yapılacağı + \"Editörü aç\" düğmesi", view.EmptyVisible && view.OpenEditorButton.Visible && !kut.UseButton.Visible);
                G89Shot(kut, "g89_kutuphanem_bos_koyu");
                G89Mouse(view.OpenEditorButton, 20, 10);
                Check("G89 boş durumdaki düğme editörü açar", editorAsked);

                DataResult<Pack> hard = service.SaveCombo("Sert darbe", G89Content("shake", "flash"));
                DataResult<Pack> soft = service.SaveCombo("Rüya geçişi", G89Content("glow", "wave", "vignette"));
                service.SaveCombo("Tek flaş", G89Content("flash"));
                DataResult<Pack> old = service.SavePack(new Pack { Name = "Eski kombo" }, new List<PackItem>
                {
                    new PackItem { EffectPresetId = MakePreset("G89 Shake", "shake", ShakeJson).EffectPresetId, OffsetMs = 0, Seed = 5 },
                    new PackItem { EffectPresetId = MakePreset("G89 Flaş", "flash", FlashJson).EffectPresetId, OffsetMs = 120, Seed = 6 }
                });
                Check("G89 hazırlık: 3 yeni tür + 1 eski tür kombo", hard.Success && soft.Success && old.Success, hard.Message + " " + soft.Message + " " + old.Message);
                view.ReloadList();
                Check("G89 kombo gelince 'Editörde kullan' görünür", kut.UseButton.Visible);
                Check("G89 ızgara: 4 kart, tablo yok, hepsinin canlı karesi gelir (eski tür dahil)", view.RowCount == 4 && G89All(view).OfType<DataGridView>().Count() == 0
                    && G89Pump(() => new[] { hard, soft, old }.All(r => view.CardOf(r.Data.PackId).HasStill), 8000));
                LibraryCard card = view.CardOf(hard.Data.PackId);
                card.SimulateHover(true);
                Check("G89 üstüne gelince döngü oynar", G89Pump(() => card.IsAnimating && card.ShownFrameIndex > 5, 5000));
                card.SimulateHover(false);
                foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
                {
                    UiTheme.SetTheme(theme);
                    string t = theme == ThemeKind.Dark ? "koyu" : "acik";
                    Size size = kut.ClientSize;
                    kut.ClientSize = new Size(1264, 681);
                    G89Shot(kut, "g89_kutuphanem_" + t + "_720");
                    kut.ClientSize = new Size(1904, 1041);
                    G89Shot(kut, "g89_kutuphanem_" + t + "_1080");
                    kut.ClientSize = size;
                }
                UiTheme.SetTheme(ThemeKind.Dark);

                Check("G89 \"…\" → Adını değiştir: yazı kutusu kartta, odakta", G89Menu(view, hard.Data.PackId, "combo.menuRename") && view.RenameBox.Visible);
                view.RenameBox.Text = "Rüya geçişi";
                SendMessage(view.RenameBox.InnerTextBox.Handle, 0x0100, (IntPtr)(int)Keys.Enter, IntPtr.Zero);
                Check("bilerek-boz: G89 dolu ada değiştirme reddedilir, nedeni alt satırda", service.GetPack(hard.Data.PackId).Data.Name == "Sert darbe" && kut.StatusText.Contains("zaten var") && !kut.StatusText.ToLowerInvariant().Contains("paket"), kut.StatusText);
                view.BeginRename(hard.Data.PackId);
                view.RenameBox.Text = "Çok sert darbe";
                SendMessage(view.RenameBox.InnerTextBox.Handle, 0x0100, (IntPtr)(int)Keys.Enter, IntPtr.Zero);
                Check("G89 ad değişti, kart yeni adla ve seçili", service.GetPack(hard.Data.PackId).Data.Name == "Çok sert darbe" && view.CardOf(hard.Data.PackId).Title == "Çok sert darbe" && view.SelectedPackId == hard.Data.PackId);

                Check("G89 Kopyala: \"Çok sert darbe (kopya)\"", G89Menu(view, hard.Data.PackId, "combo.menuCopy") && view.RowCount == 5 && view.SelectedPackName == "Çok sert darbe (kopya)", view.StatusText);
                int copyId = view.SelectedPackId;
                string file = Path.Combine(Path.GetTempPath(), "PackUiSandbox", "g89.pkt.json");
                view.ChooseExportPath = n => file;
                Check("G89 Dışa aktar: dosya yazılır (content)", G89Menu(view, hard.Data.PackId, "combo.menuExport") && File.Exists(file) && JObject.Parse(File.ReadAllText(file))["content"] != null, view.StatusText);
                view.ShowImportReport = r => { };
                view.ShowImportError = r => { };
                view.ChooseImportPath = () => file;
                G89Mouse(view.ImportButton, 20, 10);
                Check("G89 İçe aktar: yeni kart seçili", view.RowCount == 6 && view.SelectedPackName == "Çok sert darbe (içe aktarıldı)", view.StatusText);
                bool asked = false;
                view.Confirm = q => { asked = q.Contains("Çok sert darbe (kopya)"); return false; };
                G89Menu(view, copyId, "combo.menuDelete");
                Check("G89 Sil: adıyla sorar, \"hayır\"da silmez", asked && view.RowCount == 6);
                view.Confirm = q => true;
                Check("G89 Sil: onayda siler", G89Menu(view, copyId, "combo.menuDelete") && view.RowCount == 5 && !service.GetPack(copyId).Success);
                bool advanced = false;
                view.EditAdvanced = p => { advanced = p.PackId == old.Data.PackId; return false; };
                Check("G89 \"Gelişmiş düzenle…\" yalnız eski tür komboda", G89Menu(view, old.Data.PackId, "combo.menuAdvanced") && advanced && !G89Menu(view, soft.Data.PackId, "combo.menuAdvanced"));

                kut.SetSearch("yok-boyle-kombo");
                Check("bilerek-boz: G89 eşleşmeyen arama: boş durum aramayı söyler, düğme yok", view.EmptyVisible && !view.OpenEditorButton.Visible && view.RowCount == 0);
                kut.SetSearch("");
                UiText.SetLanguage(UiLanguage.English);
                kut.Close();
            }
            using (var kut = new KutuphanemForm { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(20, 20) })
            {
                kut.FindEditor = () => null;
                kut.Show();
                kut.SelectTab("kombolar");
                G89Pump(() => kut.CombosView.RowCount > 0, 2000);
                Check("G89 sığan ızgarada kaydırma çubuğu yok", !G89All(kut.CombosView).OfType<Panel>().Any(p => p.AutoScroll && p.VerticalScroll.Visible));
                G89Shot(kut, "g89_kutuphanem_en");
                kut.Close();
            }
            UiText.SetLanguage(UiLanguage.Turkish);
        }

        private static IEnumerable<Control> G89All(Control root)
        {
            foreach (Control c in root.Controls) { yield return c; foreach (Control d in G89All(c)) yield return d; }
        }
    }
}
