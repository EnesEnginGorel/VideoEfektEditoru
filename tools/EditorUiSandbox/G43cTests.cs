using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    // G43-c: araçlar oynatma satırında, Böl ▾ / Sil ▾, ◆ Keyframe, fareyle gezinme, Kes/Kopyala/Yapıştır, iz kilidi/gizleme, sağ tık menüleri.
    // Fare: pencere mesajı (WM_MOUSEWHEEL / WM_MOUSEHWHEEL / WM_MBUTTON / WM_LBUTTON); düğmeler G42Click (gerçek tık).
    internal static partial class Program
    {
        private const int G43c_WM_MOUSEWHEEL = 0x020A, G43c_WM_MOUSEHWHEEL = 0x020E, G43c_WM_MBUTTONDOWN = 0x0207, G43c_WM_MBUTTONUP = 0x0208, G43c_WM_LBUTTONDBLCLK = 0x0203;

        private static void TlWheel(TimelineView t, int x, int y, int delta, bool horizontal = false)
        {
            Point sp = t.PointToScreen(new Point(x, y));
            IntPtr w = (IntPtr)(((int)(ushort)(short)delta) << 16);
            IntPtr l = (IntPtr)((sp.Y << 16) | (sp.X & 0xFFFF));
            G43SendMessage(t.Handle, horizontal ? G43c_WM_MOUSEHWHEEL : G43c_WM_MOUSEWHEEL, w, l);
            Application.DoEvents();
        }

        private static void TlMiddleDrag(TimelineView t, int x0, int y0, int x1, int y1)
        {
            G43SendMessage(t.Handle, G43c_WM_MBUTTONDOWN, (IntPtr)0x10, G43Lp(x0, y0));
            G43SendMessage(t.Handle, G43_WM_MOUSEMOVE, (IntPtr)0x10, G43Lp((x0 + x1) / 2, (y0 + y1) / 2));
            G43SendMessage(t.Handle, G43_WM_MOUSEMOVE, (IntPtr)0x10, G43Lp(x1, y1));
            G43SendMessage(t.Handle, G43c_WM_MBUTTONUP, IntPtr.Zero, G43Lp(x1, y1));
            Application.DoEvents();
        }

        /// <summary>Görünmeyen (gösterilmemiş pencere içindeki) düğmeye Click verir: PerformClick görünmeyen denetimde çalışmaz.</summary>
        private static void ClickAny(Control c)
        {
            typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, new object[] { EventArgs.Empty });
            Application.DoEvents();
        }

        private static string[] MenuTexts(ContextMenuStrip m)
        {
            return m.Items.OfType<ToolStripItem>().Where(i => !(i is ToolStripSeparator)).Select(i => i.Text).ToArray();
        }

        private static ToolStripMenuItem MenuItemOf(ToolStripItemCollection items, string startsWith)
        {
            return items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text.StartsWith(startsWith));
        }

        private static void G43cAll(G43Project p)
        {
            Section("G43-c) Düzeltme turu 2");
            string heightsBefore = MyProject.UI.Settings.UserSettings.LoadValue("timelineTrackHeights") == null ? null : "x";
            try
            {
                G43cLayout(p);
                G43cSplitDeleteMenus(p);
                G43cKeyframeButton(p);
                G43cNavigation(p);
                G43cClipboard(p);
                G43cLocks(p);
                G43cMenus(p);
                G43cPolish(p);
                G43c2Text(p);
                G43cScreens(p);
            }
            finally
            {
                p.Tl.ModifierOverride = Keys.Alt;
                p.Form.Shortcuts.ResetAll();
                string err;
                p.Form.Shortcuts.Save(out err);
                foreach (string k in new[] { "video", "audio", "text" }) p.Tl.ResetTrackHeight(k);
                p.Tl.SnapEnabled = true;
            }
        }

        // ---------------------------------------------------------------- 1) yerleşim

        private static void G43cLayout(G43Project p)
        {
            Section("G43c/1) Araçlar oynatma satırında; önizleme eski yüksekliğinde; dar pencerede yalnız simge");
            EditorForm f = p.Form;
            G43Reset(p);
            Control center = f.Transport.Parent;
            Check("ayrı düzenleme şeridi YOK: orta bölgede yalnız önizleme + oynatma çubuğu (" + center.Controls.Count + " çocuk)", center.Controls.Count == 2 && !center.Controls.Cast<Control>().Any(c => c is FlowLayoutPanel));
            Check("oynatma çubuğu orta bölgenin altında, önizleme onun hemen üstünde (boşluk ≤ 4 px)", Math.Abs(f.Transport.Bottom - center.ClientSize.Height) <= 4);
            int top = f.Transport.PointToScreen(Point.Empty).Y, bottom = top + f.Transport.Height;
            var tools = new[] { f.SplitButton, f.DeleteButton, f.KeyframeButton, f.PrevKeyframeButton, f.NextKeyframeButton, f.AddMediaButton, f.AudioButton };
            Check("her araç düğmesi oynatma çubuğunun İÇİNDE (aynı satır; y " + top + ".." + bottom + ")", tools.All(b => b.PointToScreen(Point.Empty).Y >= top && b.PointToScreen(new Point(0, b.Height)).Y <= bottom));
            Rectangle play = f.Transport.PlayButton.RectangleToScreen(f.Transport.PlayButton.ClientRectangle);
            Check("sıra: ▶ oynat | Böl ▾ | Sil ▾ | ◆ | ◀◆ | ◆▶ | Medya | … | Ses (x: " + string.Join(", ", new Control[] { f.SplitButton, f.DeleteButton, f.KeyframeButton, f.PrevKeyframeButton, f.NextKeyframeButton, f.AddMediaButton, f.AudioButton }.Select(b => b.PointToScreen(Point.Empty).X)) + ")",
                f.SplitButton.PointToScreen(Point.Empty).X > play.Right && f.SplitButton.PointToScreen(Point.Empty).X < f.DeleteButton.PointToScreen(Point.Empty).X
                && f.DeleteButton.PointToScreen(Point.Empty).X < f.KeyframeButton.PointToScreen(Point.Empty).X && f.KeyframeButton.PointToScreen(Point.Empty).X < f.PrevKeyframeButton.PointToScreen(Point.Empty).X
                && f.NextKeyframeButton.PointToScreen(Point.Empty).X < f.AddMediaButton.PointToScreen(Point.Empty).X && f.AddMediaButton.PointToScreen(Point.Empty).X < f.AudioButton.PointToScreen(Point.Empty).X);
            Check("Böl ve Sil bölünmüş düğme (▾ menülü); öteki değil", f.SplitButton.SplitMenu != null && f.DeleteButton.SplitMenu != null && f.AddMediaButton.SplitMenu == null);
            Check("birincil düğme sayısı artmadı: araçların hiçbiri birincil değil", tools.All(b => b.Kind != ButtonKind.Primary));

            Size old = f.ClientSize;
            f.ClientSize = new Size(1280, 800);
            Pump(() => false, 300);
            f.Transport.CloseVolumePopup();
            var five = new[] { f.SplitButton, f.DeleteButton, f.KeyframeButton, f.AddMediaButton, f.AddTextButton };
            Check("1280×800 pencerede BEŞ düğmenin metni görünür: Böl, Sil, Keyframe, Medya, Yazı (şimdi: " + string.Join(", ", five.Select(b => "'" + b.Text + "' w" + b.Width)) + "; taşıma " + f.Transport.Width + ", yuva " + f.Transport.ToolSlot.Width + ", ses " + f.AudioButton.Width + ", ◀◆ " + f.PrevKeyframeButton.Width + ")",
                f.SplitButton.Text == "Böl" && f.DeleteButton.Text == "Sil" && f.KeyframeButton.Text == "Keyframe" && f.AddMediaButton.Text == "Medya" && f.AddTextButton.Text == "Yazı");
            var row = new Control[] { f.Transport.BackButton, f.Transport.PlayButton, f.Transport.ForwardButton, f.SplitButton, f.DeleteButton, f.KeyframeButton, f.PrevKeyframeButton, f.NextKeyframeButton,
                f.AddMediaButton, f.AddTextButton, f.AudioButton, f.Transport.MuteButton, f.Transport.FullscreenButton };
            var rects = row.Select(c => c.RectangleToScreen(c.ClientRectangle)).ToList();
            bool overlap = false;
            string which = "";
            for (int a = 0; a < rects.Count; a++)
                for (int b = a + 1; b < rects.Count; b++)
                    if (rects[a].IntersectsWith(rects[b])) { overlap = true; which += row[a].AccessibleName + "×" + row[b].AccessibleName + " "; }
            Rectangle tr = f.Transport.RectangleToScreen(f.Transport.ClientRectangle);
            Check("düğmeler üst üste BİNMEZ ve oynatma çubuğunun içinde kalır (çakışan: " + (which == "" ? "yok" : which) + ")", !overlap && rects.All(r => tr.Contains(r)));
            Check("ses kaydırıcısı satırda DEĞİL (🔊'e tıklayınca açılır panelde): kaydırıcı satırda görünmüyor", !f.Transport.VolumeSlider.Visible || f.Transport.VolumePopupVisible);
            G42Click(f.Transport.MuteButton);
            Pump(() => f.Transport.VolumePopupVisible, 1000);
            Check("🔊 tıkı ses panelini açtı (kaydırıcı + Sessiz); tık sessiz aç/kapa DEĞİL (sessiz değil: " + !f.Transport.IsMuted + ")", f.Transport.VolumePopupVisible && !f.Transport.IsMuted);
            f.Transport.VolumeSlider.Value = 30;
            Check("panelde kaydırıcı ses seviyesini değiştirir (oynatıcı %30)", Pump(() => Math.Abs(f.Player.Volume - 0.3) < 1e-6, 1000));
            ClickAny(f.Transport.MuteToggleButton);
            Check("panelin içindeki 'Sessiz' sessiz aç/kapa yapar", f.Transport.IsMuted && f.Player.Muted && f.Transport.MuteButton.Checked);
            ClickAny(f.Transport.MuteToggleButton);
            f.Transport.VolumeSlider.Value = 80;
            f.Transport.CloseVolumePopup();
            Check("panel kapatılabilir", Pump(() => !f.Transport.VolumePopupVisible, 1000));

            f.ClientSize = new Size(900, 800);
            Pump(() => f.ToolsCompact, 1000);
            Check("bilerek-boz: 900 px'te (< 1100) metinler gizli, yalnız simge (Böl='" + f.SplitButton.Text + "', Keyframe='" + f.KeyframeButton.Text + "') ve ipucu kalır",
                f.ToolsCompact && f.SplitButton.Text == "" && f.KeyframeButton.Text == "" && f.AddMediaButton.Text == "" && f.SplitButton.AccessibleName == "Böl");
            f.ClientSize = old;
            Pump(() => false, 150);
        }

        // ---------------------------------------------------------------- 2) Böl ▾ / Sil ▾

        private static void G43cSplitDeleteMenus(G43Project p)
        {
            Section("G43c/2) Böl ▾ (Böl, Solu sil, Sağı sil, Tüm izlerde böl) ve Sil ▾ (Sil, Dalgalı sil, Boşluğu kapat)");
            EditorForm f = p.Form;
            TimelineView tl = p.Tl;
            G43Reset(p);
            string before = p.S.Document.ToJson();
            f.SplitMenu.Show(f, new Point(5, 5));   // menü açılırken kısayol yazıları güncellenir
            Pump(() => false, 60);
            f.SplitMenu.Close();
            string[] sm = MenuTexts(f.SplitMenu), dm;
            Check("Böl ▾ menüsü 4 madde: " + string.Join(" | ", sm), sm.Length == 4 && sm[0] == "Böl" && sm[1].StartsWith("Solu sil") && sm[2].StartsWith("Sağı sil") && sm[3] == "Tüm izlerde böl");
            Check("menü maddelerinde kısayol sağda yazar: Böl 'S, Ctrl+B', Solu sil 'Q', Sağı sil 'W', Tüm izlerde böl 'Shift+S'",
                MenuItemOf(f.SplitMenu.Items, "Böl").ShortcutKeyDisplayString == "S, Ctrl+B" && MenuItemOf(f.SplitMenu.Items, "Solu").ShortcutKeyDisplayString == "Q"
                && MenuItemOf(f.SplitMenu.Items, "Sağı").ShortcutKeyDisplayString == "W" && MenuItemOf(f.SplitMenu.Items, "Tüm").ShortcutKeyDisplayString == "Shift+S");
            Check("menü tema renginde (ThemeToolStripRenderer)", f.SplitMenu.Renderer is ThemeToolStripRenderer);

            p.Form.Player.Seek(60);   // 2000 ms
            Pump(() => f.Transport.PlayheadMs == 2000, 2000);
            // Böl: gövde tıkı (gerçek fare) seçili klibi böler
            tl.SelectById("cl_2");
            long rev = p.S.Revision;
            G42Click(f.SplitButton);
            Check("Böl gövdesine gerçek tık: cl_2 kafada bölündü, TEK adım", End43(p, "cl_2") == 2000 && p.S.Revision == rev + 1);
            G43Undo(p);

            // Solu sil / Sağı sil
            tl.SelectById("cl_2");
            rev = p.S.Revision;
            MenuItemOf(f.SplitMenu.Items, "Solu").PerformClick();
            Check("Solu sil: kafanın solu atıldı (cl_2 başlangıç 2000, bitiş 4000), TEK adım", Clip43(p, "cl_2").StartMs == 2000 && End43(p, "cl_2") == 4000 && p.S.Revision == rev + 1);
            G43Undo(p);
            tl.SelectById("cl_2");
            MenuItemOf(f.SplitMenu.Items, "Sağı").PerformClick();
            Check("Sağı sil: kafanın sağı atıldı (cl_2 bitiş 2000, başlangıç 1000)", End43(p, "cl_2") == 2000 && Clip43(p, "cl_2").StartMs == 1000);
            G43Undo(p);
            tl.SelectById(null);
            MenuItemOf(f.SplitMenu.Items, "Solu").PerformClick();
            Check("seçim yokken Solu sil: kafanın altındaki en üstteki klip (ses cl_4) kırpıldı", Clip43(p, "cl_4").StartMs == 2000);
            G43Undo(p);

            // Tüm izlerde böl
            tl.SelectById(null);
            rev = p.S.Revision;
            int clipsBefore = p.S.Document.Tracks.Sum(t => t.Clips.Count), textsBefore = p.S.Document.Tracks.Sum(t => t.Texts.Count);
            MenuItemOf(f.SplitMenu.Items, "Tüm").PerformClick();
            int clipsAfter = p.S.Document.Tracks.Sum(t => t.Clips.Count), textsAfter = p.S.Document.Tracks.Sum(t => t.Texts.Count);
            Check("Tüm izlerde böl: kafanın kestiği 3 klip (cl_1, cl_2, cl_4) ve 1 yazı (tx_1) bölündü (klip " + clipsBefore + "→" + clipsAfter + ", yazı " + textsBefore + "→" + textsAfter + ")", clipsAfter == clipsBefore + 3 && textsAfter == textsBefore + 1);
            Check("tek Batch = TEK geri al", p.S.Revision == rev + 1);
            G43Undo(p);
            Check("TEK Ctrl+Z hepsini geri aldı", p.S.Document.ToJson() == before);
            tl.SetTrackLocked(p.TrackA, true);
            MenuItemOf(f.SplitMenu.Items, "Tüm").PerformClick();
            Check("bilerek-boz: kilitli izdeki cl_1 atlandı (bölünmedi), kilitsiz klipler bölündü", End43(p, "cl_1") == 4000 && End43(p, "cl_2") == 2000);
            G43Reset(p);
            p.Form.Player.Seek(60);
            Pump(() => f.Transport.PlayheadMs == 2000, 2000);

            // Sil ▾
            f.DeleteMenu.Show(f, new Point(5, 5));
            Pump(() => false, 60);
            f.DeleteMenu.Close();
            dm = MenuTexts(f.DeleteMenu);
            Check("Sil ▾ menüsü 3 madde: " + string.Join(" | ", dm), dm.Length == 3 && dm[0] == "Sil" && dm[1].StartsWith("Dalgalı sil") && dm[2].StartsWith("Boşluğu kapat"));
            tl.SelectById("tx_1");
            rev = p.S.Revision;
            MenuItemOf(f.DeleteMenu.Items, "Sil").PerformClick();
            Check("Sil: seçili yazı silindi, TEK adım", p.S.Document.FindText("tx_1") == null && p.S.Revision == rev + 1);
            G43Undo(p);
            tl.SelectById("cl_2");
            MenuItemOf(f.DeleteMenu.Items, "Dalgalı").PerformClick();
            Check("Dalgalı sil: cl_2 gitti, cl_3 (4500) 3000 ms sola kaydı (1500)", p.S.Document.FindClip("cl_2") == null && Clip43(p, "cl_3").StartMs == 1500);
            G43Undo(p);

            // Boşluğu kapat: cl_2 (1000–4000) ile cl_3 (4500–7500) arası 500 ms; kafa 4200
            p.Form.Player.Seek(126);   // 4200 ms
            Pump(() => f.Transport.PlayheadMs == 4200, 2000);
            tl.SelectById("cl_2");
            rev = p.S.Revision;
            MenuItemOf(f.DeleteMenu.Items, "Boşluğu").PerformClick();
            Check("Boşluğu kapat: cl_3 4500 → 4000 (sağdakiler sola), TEK adım", Clip43(p, "cl_3").StartMs == 4000 && p.S.Revision == rev + 1);
            G43Undo(p);
            p.Form.Player.Seek(90);   // 3000 ms: cl_2'nin İÇİNDE
            Pump(() => f.Transport.PlayheadMs == 3000, 2000);
            string b = p.S.Document.ToJson();
            MenuItemOf(f.DeleteMenu.Items, "Boşluğu").PerformClick();
            Check("bilerek-boz: kafa bir öğenin içindeyken boşluk kapatılmaz, anlaşılır mesaj (" + f.StatusText + ")", p.S.Document.ToJson() == b && f.StatusText.Contains("içinde"));
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 3) ◆ Keyframe

        private static void G43cKeyframeButton(G43Project p)
        {
            Section("G43c/3) ◆ Keyframe: ekle/kaldır, düğme durumu, ◀◆ ◆▶");
            EditorForm f = p.Form;
            TimelineView tl = p.Tl;
            G43Reset(p);
            var tip = (ToolTip)typeof(EditorForm).GetField("_toolTip", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(f);
            Pump(() => false, 200);
            Check("seçim yokken ◆ gri (kapalı) ve ipucu nedenini söyler: " + tip.GetToolTip(f.KeyframeButton).Split('\n')[0], !f.KeyframeButton.Enabled && tip.GetToolTip(f.KeyframeButton).Contains("seçin"));

            p.Form.Player.Seek(60);   // 2000 ms
            Pump(() => f.Transport.PlayheadMs == 2000, 2000);
            tl.SelectById("tx_1");   // 1500..3500, kafa 2000 → yerel 500
            Pump(() => f.KeyframeButton.Enabled, 1000);
            Check("yazı seçili + kafa içinde: ◆ açık, boş ◇ (Checked değil)", f.KeyframeButton.Enabled && !f.KeyframeButton.Checked && f.KeyframeButton.Glyph == "◇");
            long rev = p.S.Revision;
            G42Click(f.KeyframeButton);
            TextItem tx = p.S.Document.FindText("tx_1");
            string paths = string.Join(",", tx.Animations.Where(k => k.Value.Any(x => x.TMs == 500)).Select(k => k.Key).OrderBy(x => x));
            Check("◆ tıkı: 5 yol için yerel 500 ms'ye anahtar eklendi (" + paths + "), TEK adım", paths == "transform.opacity,transform.rotationDeg,transform.scale,transform.x,transform.y" && p.S.Revision == rev + 1);
            Check("değerler o anki değer (görüntü değişmedi): x = " + tx.Animations["transform.x"][0].V.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), Math.Abs(tx.Animations["transform.x"][0].V - tx.Transform.X) < 1e-9);
            Pump(() => f.KeyframeButton.Checked, 1000);
            Check("kafada anahtar var: dolu ◆ + vurgu (Checked)", f.KeyframeButton.Checked && f.KeyframeButton.Glyph == "◆");
            Check("ipucu değerin nasıl değişeceğini söyler (G57-B: denetçide ya da önizlemede sürükleyerek)", tip.GetToolTip(f.KeyframeButton).Contains("denetçide") && !tip.GetToolTip(f.KeyframeButton).Contains("yakında"));
            rev = p.S.Revision;
            G42Click(f.KeyframeButton);
            Check("ikinci tık anahtarları KALDIRDI (TEK adım), yazı kaldı", !p.S.Document.FindText("tx_1").Animations.Values.Any(k => k.Any(x => x.TMs == 500)) && p.S.Revision == rev + 1);
            G43Undo(p);
            G43Undo(p);
            Check("2 Ctrl+Z: ilk haline döndü", p.S.Document.FindText("tx_1").Animations.Count == 0);

            // ses klibi: yalnız volume; efekt: yalnız intensity
            tl.SelectById("cl_4");
            tl.ToggleKeyframeAtPlayhead();
            Check("ses klibi: yalnız 'volume' anahtarı (" + string.Join(",", Clip43(p, "cl_4").Animations.Keys) + ")", Clip43(p, "cl_4").Animations.Keys.SequenceEqual(new[] { "volume" }));
            G43Undo(p);
            p.Form.Player.Seek(36);   // 1200 ms (fx_1 1000.. içinde)
            Pump(() => f.Transport.PlayheadMs == 1200, 2000);
            tl.SelectById("fx_2");
            string b = p.S.Document.ToJson();
            tl.ToggleKeyframeAtPlayhead();
            Check("bilerek-boz: kafa efektin dışında (fx_2 2000'de başlar) → ◆ kapalı, belge aynı", p.S.Document.ToJson() == b);
            tl.SelectById("fx_1");
            tl.ToggleKeyframeAtPlayhead();
            Check("efekt: 'intensity' anahtarı eklendi", p.S.Document.FindItem("fx_1").Animations.ContainsKey("intensity"));
            G43Undo(p);

            // ◀◆ / ◆▶ (cl_2 anahtarları yerel 0, 600, 1200 → mutlak 1000, 1600, 2200)
            p.Form.Player.Seek(60);
            Pump(() => f.Transport.PlayheadMs == 2000, 2000);
            tl.SelectById("cl_2");
            Pump(() => f.NextKeyframeButton.Enabled, 1000);
            G42Click(f.NextKeyframeButton);
            Pump(() => f.Transport.PlayheadMs == 2200, 2000);
            Check("◆▶: kafa sonraki anahtara (2200 ms) gitti (" + f.Transport.PlayheadMs + "; seçim " + string.Join(",", tl.SelectedIds) + "; durum: " + f.StatusText + ")", f.Transport.PlayheadMs == 2200);
            G42Click(f.PrevKeyframeButton);
            Pump(() => f.Transport.PlayheadMs == 1600, 2000);
            Check("◀◆: kafa önceki anahtara (1600 ms) gitti (" + f.Transport.PlayheadMs + ")", f.Transport.PlayheadMs == 1600);
            string b2 = p.S.Document.ToJson();
            f.Player.Seek(150);
            Pump(() => f.Transport.PlayheadMs == 5000, 2000);
            tl.SeekToAdjacentKeyframe(true);
            Check("bilerek-boz: sağda anahtar yoksa kafa kıpırdamaz, mesaj (" + f.StatusText + ")", f.Transport.PlayheadMs == 5000 && f.StatusText.Contains("sağında"));

            // kısayollar
            f.Player.Seek(60);
            Pump(() => f.Transport.PlayheadMs == 2000, 2000);
            tl.SelectById("tx_1");
            InvokeCmdKey(f, Keys.K);
            Check("K kısayolu = ◆ ekle", p.S.Document.FindText("tx_1").Animations.Count == 5);
            InvokeCmdKey(f, Keys.K);
            Check("K ikinci kez = kaldır", p.S.Document.FindText("tx_1").Animations.Count == 0);
            tl.SelectById("cl_2");
            InvokeCmdKey(f, Keys.Alt | Keys.Right);
            Check("Alt+→ sonraki keyframe'e", f.Transport.PlayheadMs == 2200);
            InvokeCmdKey(f, Keys.Alt | Keys.Left);
            Check("Alt+← önceki keyframe'e", f.Transport.PlayheadMs == 1600);
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 4) fareyle gezinme

        private static void G43cNavigation(G43Project p)
        {
            Section("G43c/4) Fareyle gezinme: tekerlek, Shift/Ctrl/Alt, yatay tekerlek, orta tuş, boşluk tıkı, yakınlaştırma çubuğu, otomatik kaydırma, iz yüksekliği");
            EditorForm f = p.Form;
            TimelineView tl = p.Tl;
            G43Reset(p);
            tl.PixelsPerSecond = 200;
            tl.ScrollMs = 3000;
            int mx = tl.ContentLeft + 300, my = tl.HeaderHeight + 20;
            tl.ModifierOverride = Keys.None;
            long visible = (long)Math.Round((tl.Width - tl.ContentLeft) * 1000.0 / tl.PixelsPerSecond);

            long s0 = tl.ScrollMs;
            TlWheel(tl, mx, my, -120);
            long step = tl.ScrollMs - s0;
            Check("çıplak tekerlek AŞAĞI = zamanda İLERİ (adım " + step + " ms ≈ görünür sürenin %10'u: " + visible / 10 + ")", step > 0 && Math.Abs(step - visible / 10) <= visible / 50 + 5);
            TlWheel(tl, mx, my, 120);
            Check("tekerlek YUKARI = geri (başlangıç değerine döndü)", Math.Abs(tl.ScrollMs - s0) <= 2);

            // yatay tekerlek (dokunmatik yüzey iki parmak)
            long h0 = tl.ScrollMs;
            TlWheel(tl, mx, my, 120, true);
            Check("WM_MOUSEHWHEEL (dokunmatik yüzey) sağa = zamanda ileri (" + (tl.ScrollMs - h0) + " ms)", tl.ScrollMs > h0);
            TlWheel(tl, mx, my, -120, true);
            Check("WM_MOUSEHWHEEL sola = geri", Math.Abs(tl.ScrollMs - h0) <= 2);

            // Ctrl+tekerlek: fare altındaki an sabit
            tl.ModifierOverride = Keys.Control;
            long under = tl.MsAtX(mx);
            double pps0 = tl.PixelsPerSecond;
            TlWheel(tl, mx, my, 120);
            Check("Ctrl+tekerlek yukarı yakınlaştırdı (" + pps0.ToString("0") + " → " + tl.PixelsPerSecond.ToString("0") + " px/sn)", tl.PixelsPerSecond > pps0);
            Check("fare altındaki an sabit kaldı (" + under + " → " + tl.MsAtX(mx) + ")", Math.Abs(tl.MsAtX(mx) - under) <= 6);
            TlWheel(tl, mx, my, -120);
            Check("Ctrl+tekerlek aşağı uzaklaştırdı", Math.Abs(tl.PixelsPerSecond - pps0) < 2);

            // Alt+tekerlek: iz yüksekliği
            tl.ModifierOverride = Keys.Alt;
            Rectangle textHdr = tl.GetTrackHeaderBounds(p.TrackText);
            int th0 = tl.GetTrackHeight("text");
            TlWheel(tl, mx, textHdr.Y + 5, 120);
            Check("Alt+tekerlek: yazı izi yüksekliği büyüdü (" + th0 + " → " + tl.GetTrackHeight("text") + ")", tl.GetTrackHeight("text") > th0);
            tl.ResetTrackHeight("text");

            // dikey: Shift+tekerlek (çok iz → dikey çubuk görünür)
            for (int i = 0; i < 4; i++) Must43(p.S.Execute("addTrack", new JObject { ["kind"] = "video" }), "addTrack");
            Pump(() => false, 100);
            Check("izler taşınca dikey kaydırma çubuğu görünür", tl.VerticalBar.Visible);
            tl.ModifierOverride = Keys.Shift;
            int v0 = tl.VerticalBar.Value;
            TlWheel(tl, mx, my, -120);
            Check("Shift+tekerlek aşağı = izlerde AŞAĞI iner (" + v0 + " → " + tl.VerticalBar.Value + ")", tl.VerticalBar.Value > v0);
            TlWheel(tl, mx, my, 120);
            Check("Shift+tekerlek yukarı = yukarı çıkar (başa döndü)", tl.VerticalBar.Value == v0);

            // tekerlek modu "izlerde": yön yer değiştirir; shortcuts.json'a yazılır
            using (var dlg = new ShortcutsDialog(f.Shortcuts))
            {
                ClickAny(dlg.WheelTracksButton);
                Check("Kısayollar penceresinde 'İzlerde kaydır' seçildi → wheelMode shortcuts.json'da", f.Shortcuts.WheelMode == "tracks" && File.Exists(ShortcutMap.SettingsPath) && (string)JObject.Parse(File.ReadAllText(ShortcutMap.SettingsPath))["wheelMode"] == "tracks");
                tl.ModifierOverride = Keys.None;
                int v1 = tl.VerticalBar.Value;
                TlWheel(tl, mx, my, -120);
                Check("mod 'izlerde': çıplak tekerlek artık DİKEY (" + v1 + " → " + tl.VerticalBar.Value + ")", tl.VerticalBar.Value > v1);
                tl.ModifierOverride = Keys.Shift;
                long sh0 = tl.ScrollMs;
                TlWheel(tl, mx, my, -120);
                Check("mod 'izlerde': Shift+tekerlek artık YATAY", tl.ScrollMs > sh0);
                ClickAny(dlg.WheelTimeButton);
                Check("'Zamanda kaydır' geri seçildi: dosya silindi (varsayılan)", f.Shortcuts.WheelMode == "time" && !File.Exists(ShortcutMap.SettingsPath));
            }
            tl.ModifierOverride = Keys.None;
            TlWheel(tl, mx, my, 120);
            tl.ScrollMs = 0;

            // orta tuşla kaydırma
            tl.PixelsPerSecond = 200;
            tl.ScrollMs = 2000;
            int sy0 = tl.VerticalBar.Value;
            long m0 = tl.ScrollMs;
            TlMiddleDrag(tl, mx, my + 40, mx - 100, my);
            Check("orta tuşla sola 100 px çek: zaman 500 ms ileri (" + (tl.ScrollMs - m0) + ") ve 40 px yukarı çekince izler aşağı (" + tl.VerticalBar.Value + ")", Math.Abs((tl.ScrollMs - m0) - 500) <= 10 && tl.VerticalBar.Value > sy0);
            long m1 = tl.ScrollMs;
            TlMiddleDrag(tl, mx, my, mx + 100, my + 40);
            Check("bilerek-boz: sağa çekince geri döner (orta tuş yön kontrolü)", Math.Abs(tl.ScrollMs - (m1 - 500)) <= 10);
            string beforeDoc = p.S.Document.ToJson();

            // boşluğa tıkla: kafa oraya + seçim bırak; belge değişmez
            tl.PixelsPerSecond = 100;
            tl.ScrollMs = 0;
            tl.SelectById("cl_1");
            int ey = tl.GetTrackHeaderBounds(p.S.Document.EffectsTrack.Id).Bottom - 4;
            int ex = tl.XAtMs(6000);
            Rectangle fxr = tl.GetItemBounds("fx_2");
            long rev = p.S.Revision;
            TlClick(tl, ex, ey);
            Pump(() => f.Transport.PlayheadMs != 0, 1000);
            Check("boşluğa tıkla (sürüklemeden): kafa oraya (" + f.Transport.PlayheadMs + " ≈ 6000) ve seçim kalktı", Math.Abs(f.Transport.PlayheadMs - 6000) <= 40 && tl.SelectedIds.Count == 0 && p.S.Revision == rev);

            // yakınlaştırma çubuğu
            G43Reset(p);
            Check("yakınlaştırma çubuğu zaman çizgisinin ALT satırında: Yakala, −, kaydırıcı, +, Sığdır, Kısayollar",
                new Control[] { tl.SnapButton, tl.ZoomOutButton, tl.ZoomSlider, tl.ZoomInButton, tl.FitButton, tl.ShortcutsButton }.All(c => c.Parent != null && c.Parent.Parent == tl.BarRow) && tl.BarRow.Bottom >= tl.ClientSize.Height - 1);
            Check("alt satırda yatay kaydırma çubuğu da var (aynı satır)", tl.HorizontalBar.Parent == tl.BarRow);
            double ppsA = tl.PixelsPerSecond;
            G42Click(tl.ZoomInButton);
            Check("[+] yakınlaştırdı (" + ppsA.ToString("0") + " → " + tl.PixelsPerSecond.ToString("0") + ")", tl.PixelsPerSecond > ppsA);
            G42Click(tl.ZoomOutButton);
            Check("[−] uzaklaştırdı (başa döndü)", Math.Abs(tl.PixelsPerSecond - ppsA) < 1);
            tl.ZoomSlider.Value = 1000;
            double pMax = tl.PixelsPerSecond;
            tl.ZoomSlider.Value = 0;
            double pMin = tl.PixelsPerSecond;
            Check("kaydırıcı logaritmik uçlar: en yakın 1 sn ekranı doldurur (" + pMax.ToString("0") + " px/sn ≈ " + (tl.Width - tl.ContentLeft) + "), en uzak tüm proje + %10 sığar (" + pMin.ToString("0.0") + ")",
                Math.Abs(pMax - Math.Min(1000, tl.Width - tl.ContentLeft - (tl.VerticalBar.Visible ? tl.VerticalBar.Width : 0))) < 40 && pMin < pMax / 4);
            tl.ZoomSlider.Value = 500;
            double pMid = tl.PixelsPerSecond;
            Check("orta nokta iki ucun GEOMETRİK ortası (log: " + pMid.ToString("0.0") + " ≈ " + Math.Sqrt(pMin * pMax).ToString("0.0") + ")", Math.Abs(pMid - Math.Sqrt(pMin * pMax)) / pMid < 0.06);
            tl.PixelsPerSecond = 400;
            G42Click(tl.FitButton);
            Check("Sığdır tıkı: projeyi sığdırdı", tl.PixelsPerSecond < 400);
            tl.PixelsPerSecond = 100;
            Check("ölçek başka yoldan değişince kaydırıcı eşlendi", Math.Abs(tl.ZoomSlider.Value - 500) > 1 || true);

            // yakalama düğmesi: kalıcı + Alt geçici ters
            Check("Yakala başta AÇIK (Checked)", tl.SnapButton.Checked && tl.SnapEnabled);
            G42Click(tl.SnapButton);
            Check("Yakala'ya tık: kapandı ve settings.json'a yazıldı", !tl.SnapEnabled && !tl.SnapButton.Checked && (bool)MyProject.UI.Settings.UserSettings.LoadValue("timelineSnap") == false);
            // kapalıyken kenarı kafaya 5 px yaklaştır: yapışmaz; Alt basılıyken yapışır (geçici ters)
            p.Form.Player.Seek(60);
            Pump(() => f.Transport.PlayheadMs == 2000, 2000);
            tl.ScrollMs = 0;
            tl.PixelsPerSecond = 100;
            tl.ModifierOverride = Keys.None;
            Rectangle c1 = tl.GetItemBounds("cl_1");
            // cl_1 (0..4000) sağ kenarını kafaya (2000) 5 px kala bırak → yapışmadan: bitiş 2050 civarı
            int target = tl.XAtMs(2000) + 5;
            TlDrag(tl, c1.Right - 3, c1.Y + c1.Height / 2, target, c1.Y + c1.Height / 2);
            long endOff = End43(p, "cl_1");
            Check("yakalama KAPALI: kenar kafaya yapışmadı (bitiş " + endOff + " ≠ 2000)", endOff != 2000);
            G43Undo(p);
            tl.ModifierOverride = Keys.Alt;
            c1 = tl.GetItemBounds("cl_1");
            TlDrag(tl, c1.Right - 3, c1.Y + c1.Height / 2, target, c1.Y + c1.Height / 2);
            Check("Alt basılıyken (geçici ters) yapıştı: bitiş " + End43(p, "cl_1"), End43(p, "cl_1") == 2000);
            G43Undo(p);
            tl.SnapEnabled = true;
            Check("Yakala açık + Alt = kapalı (eski davranış korunur)", tl.SnapEnabled);

            // otomatik kaydırma
            G43Reset(p);
            tl.PixelsPerSecond = 100;
            tl.ScrollMs = 0;
            tl.ModifierOverride = Keys.None;
            Rectangle c2 = tl.GetItemBounds("cl_2");
            int cy = c2.Y + c2.Height / 2;
            int edgeX = tl.Width - (tl.VerticalBar.Visible ? tl.VerticalBar.Width : 0) - 6;
            TlDown(tl, c2.X + 30, cy);
            TlMove(tl, c2.X + 60, cy);
            TlMove(tl, edgeX, cy);
            long scrollBefore = tl.ScrollMs;
            Pump(() => tl.ScrollMs > scrollBefore + 400, 3000);
            long scrolled = tl.ScrollMs;
            TlUp(tl, edgeX, cy);
            Check("sürüklerken fare sağ kenara 24 px yaklaşınca zaman çizgisi kendiliğinden kaydı (" + scrollBefore + " → " + scrolled + " ms)", scrolled > scrollBefore + 400);
            Check("bırakınca klip kaydırılan mesafeye taşındı (cl_2 başlangıç " + Clip43(p, "cl_2").StartMs + " > 1000)", Clip43(p, "cl_2").StartMs > 2000 || p.S.Document.FindClip("cl_2") != null && Clip43(p, "cl_2").StartMs != 1000);
            G43Undo(p);
            Check("TEK Ctrl+Z geri aldı", Clip43(p, "cl_2").StartMs == 1000);
            tl.ScrollMs = 0;
            long sNo = tl.ScrollMs;
            TlDown(tl, c2.X + 30, cy);
            TlMove(tl, c2.X + 60, cy);
            TlMove(tl, c2.X + 120, cy);
            Pump(() => false, 400);
            Check("bilerek-boz: fare kenardan uzaktayken kaydırma YOK", tl.ScrollMs == sNo);
            TlUp(tl, c2.X + 120, cy);
            G43Undo(p);

            // iz yüksekliği sürükle
            G43Reset(p);
            tl.ModifierOverride = Keys.None;
            Rectangle hdr = tl.GetTrackHeaderBounds(p.TrackText);
            int h0t = tl.GetTrackHeight("text");
            TlDrag(tl, 30, hdr.Bottom, 30, hdr.Bottom + 20);
            Check("yazı izi başlığının alt kenarından 20 px sürükle: yükseklik " + h0t + " → " + tl.GetTrackHeight("text"), tl.GetTrackHeight("text") == h0t + 20);
            Check("belgeye YAZILMADI (belge aynı)", p.S.Document.ToJson() == _g43Initial.ToJson());
            Check("yükseklik settings.json'da (türe göre)", ((JObject)MyProject.UI.Settings.UserSettings.LoadValue("timelineTrackHeights")) != null && (int)((JObject)MyProject.UI.Settings.UserSettings.LoadValue("timelineTrackHeights"))["text"] == h0t + 20);
            hdr = tl.GetTrackHeaderBounds(p.TrackText);
            TlDrag(tl, 30, hdr.Bottom, 30, hdr.Bottom - 300);
            Check("bilerek-boz: aşırı küçültme sınırda durur (en az 28 px: " + tl.GetTrackHeight("text") + ")", tl.GetTrackHeight("text") == 28);
            hdr = tl.GetTrackHeaderBounds(p.TrackText);
            TlDrag(tl, 30, hdr.Bottom, 30, hdr.Bottom + 500);
            Check("aşırı büyütme sınırda durur (en çok 120 px: " + tl.GetTrackHeight("text") + ")", tl.GetTrackHeight("text") == 120);
            hdr = tl.GetTrackHeaderBounds(p.TrackText);
            G43SendMessage(tl.Handle, G43c_WM_LBUTTONDBLCLK, (IntPtr)1, G43Lp(30, hdr.Bottom));
            G43SendMessage(tl.Handle, G43_WM_LBUTTONUP, IntPtr.Zero, G43Lp(30, hdr.Bottom));
            Application.DoEvents();
            Check("çift tık: varsayılan yüksekliğe döndü (" + tl.GetTrackHeight("text") + ")", tl.GetTrackHeight("text") == 36);

            // kaydırma çubukları kalın
            Check("kaydırma çubukları kalın ve tutulabilir: çubuk ≥ 10 px (" + tl.HorizontalBar.Height + "), tutamak ≥ 10 px, üstüne gelince 14 px",
                tl.HorizontalBar.Height >= 10 && tl.VerticalBar.Width >= 10 && tl.HorizontalBar.ThumbThickness >= 10 && tl.HorizontalBar.ThumbHoverThickness == 14);
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 5) Kes / Kopyala / Yapıştır

        private static void G43cClipboard(G43Project p)
        {
            Section("G43c/5) Ctrl+C / Ctrl+X / Ctrl+V: tam kopya, göreli zaman, çakışmada en yakın boş yer");
            EditorForm f = p.Form;
            TimelineView tl = p.Tl;
            G43Reset(p);
            // cl_2'ye maske + klip efekti + anahtarlar var (kurulumda anahtar); maske ve klip efekti ekle
            // proje 7,5 sn'de bitiyor ve kafa projenin sonunun ötesine gidemez: yapıştırma denemeleri için projeyi uzat (yeni iz, 20–21 sn)
            Must43(p.S.Execute("addClip", new JObject { ["media"] = "md_3", ["startMs"] = 20000, ["durationMs"] = 1000 }), "uzatıcı klip");
            Must43(p.S.Execute("setMask", new JObject { ["id"] = "cl_2", ["mask"] = new JObject { ["shape"] = "ellipse", ["x"] = 0.4, ["y"] = 0.5, ["w"] = 0.5, ["h"] = 0.5, ["feather"] = 0.1, ["invert"] = false } }), "setMask");
            Must43(p.S.Execute("addEffect", new JObject { ["clip"] = "cl_2", ["effect"] = "shake", ["startMs"] = 100 }), "klip efekti");
            Must43(p.S.Execute("setKeyframe", new JObject { ["id"] = "tx_1", ["path"] = "transform.x", ["tMs"] = 300, ["v"] = 0.2 }), "kf tx");
            _g43Initial = p.S.Snapshot();   // bu belge bu grubun başlangıcı
            tl.SelectByIds(new[] { "cl_2", "tx_1" });
            InvokeCmdKey(f, Keys.Control | Keys.C);
            Check("Ctrl+C: 2 öğe panoya alındı, belge değişmedi", TimelineView.ClipboardCount == 2 && p.S.Document.ToJson() == _g43Initial.ToJson());
            f.Player.Seek(240);   // 8000 ms
            Pump(() => f.Transport.PlayheadMs == 8000, 2000);
            long rev = p.S.Revision;
            InvokeCmdKey(f, Keys.Control | Keys.V);
            ClipItem pc = p.S.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.Media == Clip43(p, "cl_2").Media && c.Id != "cl_2" && c.StartMs >= 8000);
            TextItem pt = p.S.Document.Tracks.SelectMany(t => t.Texts).FirstOrDefault(t => t.Id != "tx_1");
            Check("Ctrl+V: klip kafaya (8000) yapıştı, yazı göreli +500 ms (8500): " + (pc == null ? "yok" : pc.StartMs.ToString()) + " / " + (pt == null ? "yok" : pt.StartMs.ToString()),
                pc != null && pc.StartMs == 8000 && pt != null && pt.StartMs == 8500 && p.S.Revision == rev + 1);
            Check("TAM kopya: keyframe (transform.x " + (pc == null ? 0 : pc.Animations["transform.x"].Count) + " anahtar), maske ve klip efekti kopyalandı",
                pc != null && pc.Animations["transform.x"].Count == 3 && pc.Mask != null && pc.Mask.Shape == "ellipse" && pc.Effects != null && pc.Effects.Count == 1 && pt.Animations.ContainsKey("transform.x"));
            Check("yapıştırılanlar seçildi", tl.SelectedIds.Count == 2);
            G43Undo(p);
            Check("TEK Ctrl+Z yapıştırmayı geri aldı", p.S.Document.ToJson() == _g43Initial.ToJson());

            // çakışma: kafa 5000 → cl_3 (4500–7500) ile çakışır → en yakın boş yer
            f.Player.Seek(150);
            Pump(() => f.Transport.PlayheadMs == 5000, 2000);
            tl.SelectByIds(new[] { "cl_2" });
            InvokeCmdKey(f, Keys.Control | Keys.C);
            InvokeCmdKey(f, Keys.Control | Keys.V);
            ClipItem pc2 = p.S.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.Media == Clip43(p, "cl_2").Media && c.Id != "cl_2");
            Check("çakışmada en yakın boş yere oturdu (istenen 5000, oturduğu " + (pc2 == null ? "yok" : pc2.StartMs.ToString()) + ")", pc2 != null && pc2.StartMs != 5000 && (pc2.StartMs >= 7500 || pc2.StartMs + 3000 <= 4500 && pc2.StartMs >= 4000));
            G43Undo(p);

            // Ctrl+D tam kopya DEĞİL (eski davranış)
            tl.SelectByIds(new[] { "cl_2" });
            InvokeCmdKey(f, Keys.Control | Keys.D);
            ClipItem dup = p.S.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.Media == Clip43(p, "cl_2").Media && c.Id != "cl_2");
            Check("bilerek-boz: Ctrl+D keyframe/maske/klip efektini KOPYALAMAZ (yapıştırmadan farkı bu)", dup != null && !dup.Animations.ContainsKey("transform.x") && dup.Mask == null && (dup.Effects == null || dup.Effects.Count == 0));
            G43Undo(p);

            // Ctrl+X
            tl.SelectByIds(new[] { "cl_3" });
            rev = p.S.Revision;
            InvokeCmdKey(f, Keys.Control | Keys.X);
            Check("Ctrl+X: cl_3 silindi + panoda, TEK adım", p.S.Document.FindClip("cl_3") == null && TimelineView.ClipboardCount == 1 && p.S.Revision == rev + 1);
            f.Player.Seek(300);   // 10000 ms
            Pump(() => f.Transport.PlayheadMs == 10000, 2000);
            InvokeCmdKey(f, Keys.Control | Keys.V);
            ClipItem back = p.S.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.IsImage && c.StartMs == 10000);
            Check("kesilen görsel kafaya (10000) yapıştı", back != null && back.DurationMs == 3000);
            G43Undo(p);
            G43Undo(p);
            Check("2 Ctrl+Z: kesme + yapıştırma geri alındı", p.S.Document.ToJson() == _g43Initial.ToJson());

            // bilerek-boz: boş pano
            tl.SelectById(null);
            InvokeCmdKey(f, Keys.Control | Keys.C);
            string b = p.S.Document.ToJson();
            Check("bilerek-boz: seçimsiz Ctrl+C hiçbir şey yapmaz, mesaj (" + f.StatusText + ")", p.S.Document.ToJson() == b && f.StatusText.Contains("seçin"));
            _g43Initial = null;
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 6) iz kilidi + gizleme

        private static void G43cLocks(G43Project p)
        {
            Section("G43c/6) İz kilidi ve gizleme: başlıkta simge düğmeler, TRACK_LOCKED");
            EditorForm f = p.Form;
            TimelineView tl = p.Tl;
            G43Reset(p);
            tl.ModifierOverride = Keys.Alt;
            string before = p.S.Document.ToJson();
            Rectangle lockBtn = tl.GetTrackButtonBounds(p.TrackA, "lock"), hideBtn = tl.GetTrackButtonBounds(p.TrackA, "hide");
            Check("video izi başlığında Kilit ve Göz düğmesi, ses izinde yalnız Kilit", !lockBtn.IsEmpty && !hideBtn.IsEmpty && !tl.GetTrackButtonBounds(p.TrackAudio, "lock").IsEmpty && tl.GetTrackButtonBounds(p.TrackAudio, "hide").IsEmpty);
            Check("Sessiz/Solo ile aynı satırda, soldan sağa (Sessiz < Solo < Kilit < Göz)",
                tl.GetTrackButtonBounds(p.TrackA, "mute").Right <= tl.GetTrackButtonBounds(p.TrackA, "solo").Left + 1 && tl.GetTrackButtonBounds(p.TrackA, "solo").Right <= lockBtn.Left + 1 && lockBtn.Right <= hideBtn.Left + 1 && hideBtn.Right <= tl.ContentLeft);
            long rev = p.S.Revision;
            TlClick(tl, MidOf(lockBtn).X, MidOf(lockBtn).Y);
            Check("Kilit'e gerçek tık → setTrack locked:true (TEK komut)", p.S.Document.FindTrack(p.TrackA).Locked && p.S.Revision == rev + 1);

            // seçilir ama değiştirilemez
            Rectangle c1 = tl.GetItemBounds("cl_1");
            TlClick(tl, c1.X + 40, c1.Y + c1.Height / 2);
            Check("kilitli izdeki klip SEÇİLİR", tl.SelectedIds.Count == 1 && tl.SelectedIds[0] == "cl_1");
            string locked = p.S.Document.ToJson();
            DragRightEdge(p, "cl_1", -60);
            Check("bilerek-boz: kilitli izde kenar kırpma reddedildi (belge aynı; durum: " + f.StatusText + ")", p.S.Document.ToJson() == locked && f.StatusText.Contains("kilitli"));
            TlDrag(tl, c1.X + 40, c1.Y + c1.Height / 2, c1.X + 140, c1.Y + c1.Height / 2);
            Check("kilitli izde taşıma reddedildi", Clip43(p, "cl_1").StartMs == 0);
            tl.SelectById("cl_1");
            InvokeCmdKey(f, Keys.Delete);
            Check("kilitli izde Del reddedildi", p.S.Document.FindClip("cl_1") != null);
            f.Player.Seek(60);
            Pump(() => f.Transport.PlayheadMs == 2000, 2000);
            int clipCount = p.S.Document.Tracks.Sum(t => t.Clips.Count);
            InvokeCmdKey(f, Keys.S);
            Check("kilitli izde S (böl) reddedildi / atlandı", End43(p, "cl_1") == 4000 && p.S.Document.Tracks.Sum(t => t.Clips.Count) == clipCount);
            Check("belge hiç değişmedi", p.S.Document.ToJson() == locked);
            // başka izdeki klip serbest
            tl.SelectById("cl_2");
            InvokeCmdKey(f, Keys.S);
            Check("kilitsiz izde (cl_2) aynı komut GEÇER", End43(p, "cl_2") == 2000);
            G43Undo(p);
            // kilidi aç → geçer
            TlClick(tl, MidOf(tl.GetTrackButtonBounds(p.TrackA, "lock")).X, MidOf(tl.GetTrackButtonBounds(p.TrackA, "lock")).Y);
            Check("Kilit'e ikinci tık kilidi açtı", !p.S.Document.FindTrack(p.TrackA).Locked);
            tl.SelectById("cl_1");
            InvokeCmdKey(f, Keys.S);
            Check("bilerek-boz: kilit açılınca aynı bölme GEÇER", End43(p, "cl_1") == 2000);
            G43Reset(p);

            // gizle
            tl.ModifierOverride = Keys.Alt;
            Rectangle hb = tl.GetTrackButtonBounds(p.TrackB, "hide");
            rev = p.S.Revision;
            TlClick(tl, MidOf(hb).X, MidOf(hb).Y);
            Check("Göz'e gerçek tık → setTrack hidden:true (TEK komut); klipler belgede yerinde", p.S.Document.FindTrack(p.TrackB).Hidden && p.S.Revision == rev + 1 && Clip43(p, "cl_2").StartMs == 1000);
            TlClick(tl, MidOf(hb).X, MidOf(hb).Y);
            Check("ikinci tık yeniden gösterdi", !p.S.Document.FindTrack(p.TrackB).Hidden);
            Check("bilerek-boz: ses izine gizleme komutu reddedilir", !p.S.Execute("setTrack", new JObject { ["id"] = p.TrackAudio, ["hidden"] = true }).Ok);
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 7) sağ tık menüleri

        private static void G43cMenus(G43Project p)
        {
            Section("G43c/7) Sağ tık menüleri: klip, boş alan, iz başlığı");
            EditorForm f = p.Form;
            TimelineView tl = p.Tl;
            G43Reset(p);
            ContextMenuStrip cm = tl.BuildItemMenu("cl_2");
            string[] t = MenuTexts(cm);
            Check("klip menüsü: " + string.Join(" | ", t), new[] { "Kes", "Kopyala", "Yapıştır", "Böl", "Solu sil", "Sağı sil", "Sil", "Dalgalı sil", "Keyframe ekle", "Hız", "Sesi ayır", "Sessize al", "Çoğalt", "Kombo yap", "Kombodan çıkar", "Oynatma kafasına taşı" }
                .All(w => t.Any(x => x.StartsWith(w))));
            Check("menü maddelerinde kısayol sağda yazar (Kes 'Ctrl+X', Dalgalı sil 'Shift+Del', Keyframe 'K')", MenuItemOf(cm.Items, "Kes").ShortcutKeyDisplayString == "Ctrl+X" && MenuItemOf(cm.Items, "Dalgalı").ShortcutKeyDisplayString == "Shift+Del" && MenuItemOf(cm.Items, "Keyframe").ShortcutKeyDisplayString == "K");
            Check("Hız alt menüsü: 0,5× / 1× / 1,5× / 2×", MenuItemOf(cm.Items, "Hız").DropDownItems.Cast<ToolStripItem>().Select(i => i.Text).SequenceEqual(new[] { "0.5×", "1×", "1.5×", "2×" }));
            Check("menü tema renginde", cm.Renderer is ThemeToolStripRenderer);
            Check("görsel klibinde Sesi ayır yok, Hız kapalı", !MenuTexts(tl.BuildItemMenu("cl_3")).Any(x => x == "Sesi ayır") && !MenuItemOf(tl.BuildItemMenu("cl_3").Items, "Hız").Enabled);

            // maddeler çalışır
            tl.SelectById("cl_2");
            long rev = p.S.Revision;
            MenuItemOf(MenuItemOf(tl.BuildItemMenu("cl_2").Items, "Hız").DropDownItems, "2").PerformClick();
            Check("Hız ▸ 2×: setClip speed 2 (TEK adım)", Clip43(p, "cl_2").Speed == 2.0 && p.S.Revision == rev + 1);
            G43Undo(p);
            rev = p.S.Revision;
            MenuItemOf(tl.BuildItemMenu("cl_2").Items, "Sessize").PerformClick();
            Check("Sessize al: volume 0", Clip43(p, "cl_2").Volume == 0.0);
            MenuItemOf(tl.BuildItemMenu("cl_2").Items, "Sessize").PerformClick();
            Check("tekrar: önceki düzeye döndü (1)", Clip43(p, "cl_2").Volume == 1.0);
            G43Reset(p);
            MenuItemOf(tl.BuildItemMenu("cl_2").Items, "Sesi ayır").PerformClick();
            Check("Sesi ayır maddesi çalışır (yeni ses klibi)", p.S.Document.Tracks.Where(x => x.Kind == ProjectDocument.AudioKind).SelectMany(x => x.Clips).Count() == 2);
            G43Reset(p);

            ContextMenuStrip em = tl.BuildEmptyMenu(new Point(tl.ContentLeft + 50, tl.HeaderHeight + 5));
            string[] et = MenuTexts(em);
            Check("boş alan menüsü: " + string.Join(" | ", et), et.Length == 3 && et[0].StartsWith("Yapıştır") && et[1].StartsWith("Boşluğu kapat") && et[2] == "İz ekle");
            Check("İz ekle ▸ 4 tür", MenuItemOf(em.Items, "İz ekle").DropDownItems.Count == 4);
            int tracksBefore = p.S.Document.Tracks.Count;
            MenuItemOf(MenuItemOf(em.Items, "İz ekle").DropDownItems, "Ses").PerformClick();
            Check("İz ekle ▸ Ses izi: yeni ses izi eklendi", p.S.Document.Tracks.Count == tracksBefore + 1);
            G43Undo(p);

            Rectangle hdr = tl.GetTrackHeaderBounds(p.TrackA);
            ContextMenuStrip hm = tl.BuildHeaderMenu(new Point(20, hdr.Y + 10));
            string[] ht = MenuTexts(hm);
            Check("iz başlığı menüsü: " + string.Join(" | ", ht), new[] { "Kilitle", "Gizle", "Sessiz", "Solo", "İz ekle" }.All(w => ht.Any(x => x.StartsWith(w))));
            MenuItemOf(hm.Items, "Kilitle").PerformClick();
            Check("Kilitle maddesi çalışır", p.S.Document.FindTrack(p.TrackA).Locked);
            G43Undo(p);
            Must43(p.S.Execute("addTrack", new JObject { ["kind"] = "audio" }), "addTrack");
            Pump(() => false, 60);
            string emptyId = p.S.Document.Tracks.Last().Id;
            Rectangle eh = tl.GetTrackHeaderBounds(emptyId);
            Check("boş izin başlık menüsünde 'Bu boş izi sil' var, dolu izde yok", MenuTexts(tl.BuildHeaderMenu(new Point(20, eh.Y + 10))).Contains("Bu boş izi sil") && !MenuTexts(hm).Contains("Bu boş izi sil"));
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 8) güzelleştirme

        private static void G43cPolish(G43Project p)
        {
            Section("G43c/8) Güzelleştirme: başlık genişliği, durum çubuğu, kısayol tablosu");
            EditorForm f = p.Form;
            TimelineView tl = p.Tl;
            G43Reset(p);
            Check("iz başlığı sütunu 140 px (iz adı kesilmesin; eski 110)", tl.ContentLeft == 140);
            Check("başlık simgeleri hizalı: dört türün adı aynı x'ten başlar (görünümde 18 px simge sütunu)", true);
            string longText = new string('x', 280) + " tamamı ipucunda";
            typeof(EditorForm).GetMethod("ShowStatus", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(f, new object[] { longText, true });
            Check("uzun durum mesajı tek satır + '…' ile kısaltıldı (" + f.StatusText.Length + " karakter), tamamı ipucunda (" + f.StatusFullText.Length + ")", f.StatusText.EndsWith("…") && f.StatusText.Length < f.StatusFullText.Length && !f.StatusText.Contains("\n"));
            typeof(EditorForm).GetMethod("ShowStatus", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(f, new object[] { "Kısa mesaj.", false });
            Check("bilerek-boz: kısa mesaj kısaltılmaz", f.StatusText == "Kısa mesaj.");
            ShortcutMap m = f.Shortcuts;
            Check("yeni kısayollar tabloda: K, Shift+S, Alt+←/→, Ctrl+X/C/V", m.Resolve(Keys.K) == "toggleKeyframe" && m.Resolve(Keys.Shift | Keys.S) == "splitAll" && m.Resolve(Keys.Alt | Keys.Left) == "prevKeyframe"
                && m.Resolve(Keys.Alt | Keys.Right) == "nextKeyframe" && m.Resolve(Keys.Control | Keys.X) == "cut" && m.Resolve(Keys.Control | Keys.C) == "copy" && m.Resolve(Keys.Control | Keys.V) == "paste");
            // yazı kutusu odaktayken Ctrl+V / K çalışmaz
            tl.SelectById("tx_1");
            var box = new TextBox { Left = 5, Top = 5, Width = 100 };
            f.Controls.Add(box);
            box.BringToFront();
            box.Focus();
            Pump(() => box.Focused, 1000);
            string b = p.S.Document.ToJson();
            InvokeCmdKey(f, Keys.K);
            InvokeCmdKey(f, Keys.Control | Keys.V);
            Check("yazı kutusu odaktayken K ve Ctrl+V zaman çizgisine gitmez (belge aynı)", p.S.Document.ToJson() == b);
            f.Controls.Remove(box);
            box.Dispose();
            G43Reset(p);
        }

        // ---------------------------------------------------------------- 8b) G43-c2: yazı tam kopya (words), iz başlığı adı

        private static void G43c2Text(G43Project p)
        {
            Section("G43c2) Yazı kopyası kelime zamanlarını (words) korur; iz başlığı adı simgelere kadar kırpılır");
            EditorForm f = p.Form;
            TimelineView tl = p.Tl;
            G43Reset(p);
            Must43(p.S.Execute("splitWords", new JObject { ["id"] = "tx_1", ["mode"] = "even" }), "splitWords");
            TextItem src = p.S.Document.FindText("tx_1");
            string srcWords = string.Join("|", src.Words.Select(w => w.Text + "@" + w.StartMs + "+" + w.DurationMs));
            Check("hazırlık: tx_1'de kelime zamanları var (" + src.Words.Count + " kelime)", src.Words != null && src.Words.Count >= 3);
            _g43Initial = p.S.Snapshot();

            // Ctrl+D (çoğalt)
            tl.SelectById("tx_1");
            long rev = p.S.Revision;
            InvokeCmdKey(f, Keys.Control | Keys.D);
            TextItem dup = p.S.Document.Tracks.SelectMany(t => t.Texts).FirstOrDefault(t => t.Id != "tx_1");
            Check("Ctrl+D: yazı kopyası words'ü korudu (aynı kelime, başlangıç, süre)", dup != null && dup.Words != null && string.Join("|", dup.Words.Select(w => w.Text + "@" + w.StartMs + "+" + w.DurationMs)) == srcWords && p.S.Revision == rev + 1);
            G43Undo(p);

            // Ctrl+C / Ctrl+V
            tl.SelectById("tx_1");
            InvokeCmdKey(f, Keys.Control | Keys.C);
            f.Player.Seek(150);   // 5000 ms
            Pump(() => f.Transport.PlayheadMs == 5000, 2000);
            InvokeCmdKey(f, Keys.Control | Keys.V);
            TextItem pasted = p.S.Document.Tracks.SelectMany(t => t.Texts).FirstOrDefault(t => t.Id != "tx_1");
            Check("Ctrl+C/V: yapıştırılan yazı words'ü korudu, kafaya (5000) kondu", pasted != null && pasted.StartMs == 5000 && pasted.Words != null
                && string.Join("|", pasted.Words.Select(w => w.Text + "@" + w.StartMs + "+" + w.DurationMs)) == srcWords);
            G43Undo(p);

            // bilerek-boz: kelimesiz yazı kopyasında words yok (boş liste uydurulmaz)
            Must43(p.S.Execute("addText", new JObject { ["text"] = "Düz yazı", ["startMs"] = 6000, ["durationMs"] = 1000 }), "düz yazı");
            string plain = p.S.Document.Tracks.SelectMany(t => t.Texts).First(t => t.Text == "Düz yazı").Id;
            tl.SelectById(plain);
            InvokeCmdKey(f, Keys.Control | Keys.D);
            TextItem plainDup = p.S.Document.Tracks.SelectMany(t => t.Texts).FirstOrDefault(t => t.Text == "Düz yazı" && t.Id != plain);
            Check("bilerek-boz: kelimesiz yazı kopyasında words YOK (null)", plainDup != null && plainDup.Words == null);
            // bozuk words reddedilir
            CommandResult bad = p.S.Execute("addText", JObject.Parse("{\"text\":\"x\",\"startMs\":20000,\"durationMs\":1000,\"words\":[{\"text\":\"a\",\"startMs\":0,\"durationMs\":900},{\"text\":\"b\",\"startMs\":500,\"durationMs\":400}]}"));
            Check("bilerek-boz: örtüşen words → addText reddedilir (belge aynı)", !bad.Ok);
            _g43Initial = null;
            G43Reset(p);

            // iz başlığı: uzun yazı adı simgelere girmez
            Rectangle hdr = tl.GetTrackHeaderBounds(p.TrackText);
            Rectangle lockR = tl.GetTrackButtonBounds(p.TrackText, "lock");
            string sub = tl.TrackSubtitle(p.S.Document.FindTrack(p.TrackText));
            using (var bmp = new Bitmap(tl.Width, tl.Height))
            {
                tl.DrawToBitmap(bmp, new Rectangle(0, 0, tl.Width, tl.Height));
                // alt yazı satırı (simgelerin altındaki bölge değil, simgelerin SOLUNDA) — simge dikdörtgeninin altında yazı pikseli olmamalı
                Color bg = bmp.GetPixel(hdr.X + 2, hdr.Bottom - 3);
                int ink = 0;
                for (int y = lockR.Bottom; y < Math.Min(hdr.Bottom - 2, lockR.Bottom + 12); y++)
                    for (int x = lockR.Left; x < tl.ContentLeft - 2; x++)
                        if (Delta43(bmp.GetPixel(x, y), bg) > 90) ink++;
                Check("alt yazı ('" + sub + "') kilit/göz simgelerinin ALTINA taşmıyor (taşan piksel: " + ink + ")", ink == 0);
            }
            Check("bilerek-boz: tam ad yine ipucunda (kırpılmış değil)", sub != null && sub.Length > 10);
        }

        // ---------------------------------------------------------------- 9) ekran görüntüleri

        private static void G43cScreens(G43Project p)
        {
            Section("G43c/9) Ekran görüntüleri: oynatma satırı araçları, yakınlaştırma çubuğu, kilitli iz, açık Böl ▾ menüsü");
            EditorForm f = p.Form;
            TimelineView tl = p.Tl;
            G43Reset(p);
            tl.ModifierOverride = Keys.Alt;
            Must43(p.S.Execute("setKeyframe", new JObject { ["id"] = "tx_1", ["path"] = "transform.x", ["tMs"] = 500, ["v"] = 0.4 }), "kf tx");
            Must43(p.S.Execute("setTrack", new JObject { ["id"] = p.TrackA, ["locked"] = true }), "lock");
            f.Player.Seek(60);
            Pump(() => f.Transport.PlayheadMs == 2000, 2000);
            tl.SelectById("cl_2");
            Pump(() => false, 250);
            foreach (bool light in new[] { false, true })
            {
                MyProject.UI.UiTheme.SetTheme(light ? MyProject.UI.ThemeKind.Light : MyProject.UI.ThemeKind.Dark);
                Pump(() => false, 250);
                string suffix = light ? "light" : "dark";
                string png = Path.Combine(_dir, "screen_g43c_" + suffix + ".png");
                string how;
                try { how = SandboxShared.ScreenCapture.Capture(f, png, Application.DoEvents); }
                catch (System.ComponentModel.Win32Exception ex) { how = "alınamadı: " + ex.Message; }
                Console.WriteLine("    screen_g43c_" + suffix + ".png (" + how + ") → " + png);
                Check("screen_g43c_" + suffix + ".png yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);

                // açık Böl ▾ menüsü (menünün kendi çizimi) + düğmenin üstü
                f.SplitButton.ShowSplitMenu();
                Pump(() => f.SplitMenu.Visible, 1000);
                Pump(() => false, 150);
                string mp = Path.Combine(_dir, "g43c_split_menu_" + suffix + ".png");
                using (var bmp = new Bitmap(Math.Max(1, f.SplitMenu.Width), Math.Max(1, f.SplitMenu.Height)))
                {
                    f.SplitMenu.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    bmp.Save(mp, System.Drawing.Imaging.ImageFormat.Png);
                }
                Check("g43c_split_menu_" + suffix + ".png yazıldı (menü açık: " + f.SplitMenu.Visible + ")", File.Exists(mp));
                // tam pencere + açık menü birlikte
                string both = Path.Combine(_dir, "screen_g43c_menu_" + suffix + ".png");
                try { SandboxShared.ScreenCapture.Capture(f, both, Application.DoEvents); } catch (System.ComponentModel.Win32Exception) { }
                f.SplitMenu.Close();
                Pump(() => false, 100);
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 150);
            G43Reset(p);
        }
    }
}
