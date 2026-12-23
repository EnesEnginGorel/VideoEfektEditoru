using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G53: "Geçişler" sekmesi (14 kart, küçük resimler, yazılı ad), kesmeye bırakma (addTransition), "⇄ ad" rozeti, rozete GERÇEK fare mesajlarıyla tık / sağ tık menüsü,
    /// kenar tutamağıyla süre sürükleme, sağ panel denetçisi, kesmesiz bırakma reddi (durum çubuğu ipucu). Ekran görüntüleri screen_g53_dark/light.png (+ %TEMP%\G53_png).
    /// Karttan DoDragDrop başlatmak modal fare döngüsü ister; bırakma, DragDrop olayı zaman çizgisine doğrudan verilerek sınanır (BİLGİ olarak yazılır).
    /// </summary>
    internal static partial class Program
    {
        private static IntPtr G53Lp(Point p) { return (IntPtr)((p.Y << 16) | (p.X & 0xFFFF)); }

        private static void G53Mouse(Control c, int down, int up, Point p, int wParam = 1)
        {
            SendMessage(c.Handle, 0x0200, IntPtr.Zero, G53Lp(p));            // WM_MOUSEMOVE
            SendMessage(c.Handle, down, (IntPtr)wParam, G53Lp(p));
            SendMessage(c.Handle, up, IntPtr.Zero, G53Lp(p));
        }

        private static void G53Drop(TimelineView tl, TimelineDropData data, Point clientPt)
        {
            var obj = new DataObject();
            obj.SetData(typeof(TimelineDropData), data);
            Point scr = tl.PointToScreen(clientPt);
            var ev = new DragEventArgs(obj, 0, scr.X, scr.Y, DragDropEffects.Copy, DragDropEffects.Copy);
            MethodInfo over = typeof(TimelineView).GetMethod("OnDragOver", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo drop = typeof(TimelineView).GetMethod("OnDragDrop", BindingFlags.Instance | BindingFlags.NonPublic);
            over.Invoke(tl, new object[] { ev });
            drop.Invoke(tl, new object[] { new DragEventArgs(obj, 0, scr.X, scr.Y, DragDropEffects.Copy, DragDropEffects.Copy) });
        }

        private static void G53Shot(EditorForm form, string file)
        {
            string png = Path.Combine(_dir, file);
            string how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents);
            string pngDir = Path.Combine(Path.GetTempPath(), "G53_png");
            Directory.CreateDirectory(pngDir);
            if (File.Exists(png)) File.Copy(png, Path.Combine(pngDir, file), true);
            Console.WriteLine("   PNG: " + png + " — " + how);
            Check("ekran görüntüsü " + file + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
        }

        private static void RunG53Tests(Media video)
        {
            Section("G53) Geçişler sekmesi, bırakma, rozet, denetçi");
            var form = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Pump(() => false, 300);
            Task open = form.OpenVideoAsync(video.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 300);
            EditorSession s = form.Session;
            TimelineView tl = form.Timeline;

            // ---- 1) Sekme
            form.Library.SelectTab(LibraryPanel.TabTransitions);
            Pump(() => form.Library.Transitions.ThumbnailCount >= TransitionLibrary.Codes.Count, 60000);
            Pump(() => false, 300);
            TransitionsView tv = form.Library.Transitions;
            string[] first14 = { "fade", "dipblack", "dipwhite", "push", "slide", "wipe", "circle", "zoomin", "zoomout", "spin", "whip", "glitch", "paint", "shatter" };
            Check("Geçişler sekmesi seçili ve görünür; eski 14 kart eski sırasıyla başta, toplam ≥ 14", form.Library.SelectedTabKey == LibraryPanel.TabTransitions && tv.Visible && tv.VisibleCodes.Count >= 14 && tv.VisibleCodes.Take(14).SequenceEqual(first14), tv.VisibleCodes.Count + " kart");
            Check("tüm kartların küçük resmi geldi (" + tv.ThumbnailCount + "/" + tv.VisibleCodes.Count + ")", tv.ThumbnailCount >= 14 && tv.ThumbnailCount == tv.VisibleCodes.Count);
            Check("kart adı yazılı: 'Çapraz geçiş' kartı var", tv.CardFor("fade") != null && tv.CardFor("fade").Title == "Çapraz geçiş");
            tv.SetSearch("savrul");
            Pump(() => false, 100);
            Check("arama 'savrul' → yalnız whip ve pürüzsüz sürümü", tv.VisibleCodes.OrderBy(c => c, StringComparer.Ordinal).SequenceEqual(new[] { "whip", "whip_smooth" }), string.Join(",", tv.VisibleCodes));
            tv.SetSearch("zzz");
            Pump(() => false, 100);
            Check("bilerek-boz: olmayan ada arama sonuç vermez", tv.VisibleCodes.Count == 0);
            tv.SetSearch("");
            Pump(() => false, 100);
            var dd = tv.CardFor("push").Data;
            Check("push kartının sürükleme verisi Kind=Transition, kod push", dd.Kind == TimelineDropKind.Transition && dd.TransitionCode == "push");

            // ---- 2) Tek klip: kesme yok → bırakma reddedilir + ipucu
            var clip = s.Document.Tracks.SelectMany(t => t.Clips).First();
            tl.FitToProject();
            Pump(() => false, 200);
            Point mid = new Point(tl.XAtMs(1000), tl.GetCutPoint(clip.Id).IsEmpty ? 0 : 0);
            Rectangle cb = tl.GetItemBounds(clip.Id);
            Point onClip = new Point(tl.XAtMs(1000), cb.Y + cb.Height / 2);
            G53Drop(tl, dd, onClip);
            Pump(() => false, 100);
            Check("tek klipte bırakma REDDEDİLİR: geçiş eklenmedi", !s.Document.Tracks.Any(t => t.Transitions.Count > 0));
            Check("durum çubuğunda Türkçe ipucu ('iki klip lazım')", form.StatusFullText.Contains("iki klip"), form.StatusFullText);

            // ---- 3) Kesme oluştur + bırak
            long cut = 1000;
            Execute(form, "splitAt", new JObject { ["id"] = clip.Id, ["atMs"] = cut });
            Pump(() => false, 200);
            string a = clip.Id;
            Point cutPt = tl.GetCutPoint(a);
            Check("kesme noktası bulundu", !cutPt.IsEmpty);
            Point far = new Point(cutPt.X + 120, cutPt.Y);
            G53Drop(tl, dd, far);
            Check("bilerek-boz: kesmeden 120 px uzağa bırakma geçiş EKLEMEZ", !s.Document.Tracks.Any(t => t.Transitions.Count > 0));
            G53Drop(tl, dd, cutPt);
            Pump(() => false, 200);
            TransitionItem tr = s.Document.Tracks.SelectMany(t => t.Transitions).FirstOrDefault();
            Check("kesmeye bırakma: addTransition ile push geçişi eklendi", tr != null && tr.Transition == "push" && tr.FromClip == a, tr == null ? "yok" : tr.Transition);
            Check("geri alınabilir tek adım: geçmişte addTransition", s.History.Last().Command == "addTransition");
            Check("eklenen geçiş seçildi", tl.SelectedTransitionId == tr.Id);

            // ---- 4) Rozet + denetçi
            Rectangle badge = tl.GetTransitionBadgeBounds(tr.Id);
            Check("rozet dikdörtgeni var ve kesmenin üstünde ortalı", !badge.IsEmpty && Math.Abs(badge.X + badge.Width / 2 - cutPt.X) <= 2);
            Check("denetçi görünür ve geçişe bağlı", form.TransitionInspectorBound == tr.Id);
            tl.SelectById(null);
            Pump(() => false, 100);
            Check("seçimi bırakınca denetçi gizlenir", form.TransitionInspectorBound == null);
            Point bc = new Point(badge.X + badge.Width / 2, badge.Y + badge.Height / 2);
            bool locked = WindowFromPoint(tl.PointToScreen(bc)) != tl.Handle;
            G53Mouse(tl, 0x0201, 0x0202, bc);
            Pump(() => false, 150);
            Check("rozete tık (gerçek WM_ mesajı) geçişi seçer, denetçi açılır", tl.SelectedTransitionId == tr.Id && form.TransitionInspectorBound == tr.Id);
            if (locked) Console.WriteLine("  BİLGİ  ekran kilitli/üstte başka pencere: fare mesajları pencereye doğrudan gitti (SendInput kullanılmadı); BM kilitsiz koşsun.");
            ContextMenuStrip menu = tl.BuildTransitionMenu(tr.Id);
            var names = menu.Items.OfType<ToolStripItem>().Select(i => i.Text).ToList();
            Check("sağ tık menüsü: 'Geçişi değiştir…', 'Sil', 'Bu katmandaki tüm kesmelere uygula'", names.Contains("Geçişi değiştir…") && names.Contains("Sil") && names.Contains("Bu katmandaki tüm kesmelere uygula"), string.Join("|", names));
            var change = (ToolStripMenuItem)menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Geçişi değiştir…");
            Check("'Geçişi değiştir…' alt menüsünde eski 14 geçiş eski sırasıyla başta (toplam ≥ 14), push işaretli", change.DropDownItems.Count >= 14 && change.DropDownItems.Cast<ToolStripItem>().Take(14).Select(i => i.Text).SequenceEqual(first14.Select(c => TransitionLibrary.Resolve(c).Meta.Name)) &&change.DropDownItems.OfType<ToolStripMenuItem>().Any(i => i.Checked && i.Text == "İtme"));
            change.DropDownItems.OfType<ToolStripMenuItem>().First(i => i.Text == "Çapraz geçiş").PerformClick();
            Pump(() => false, 150);
            Check("menüden değiştir → fade (tek komut setTransition)", s.Document.Tracks.SelectMany(t => t.Transitions).First().Transition == "fade" && s.History.Last().Command == "setTransition");

            // ---- 5) Süre: denetçiden ve kenar tutamağından
            form.TransitionInspectorForTest.DurationBox.Value = 800;
            Pump(() => false, 150);
            Check("denetçide süre 800 → belgede 800", s.Document.Tracks.SelectMany(t => t.Transitions).First().DurationMs == 800);
            form.TransitionInspectorForTest.AlignTabs.SelectedIndex = 1;
            Pump(() => false, 150);
            Check("denetçide hizalama Başlangıç → belgede start", s.Document.Tracks.SelectMany(t => t.Transitions).First().Align == "start");
            form.TransitionInspectorForTest.AlignTabs.SelectedIndex = 0;
            Pump(() => false, 150);
            tr = s.Document.Tracks.SelectMany(t => t.Transitions).First();
            Rectangle edge = tl.GetTransitionEdgeBounds(tr.Id, true);
            Point ec = new Point(edge.X + edge.Width / 2, edge.Y + edge.Height / 2);
            int dx = (int)Math.Round(200 * tl.PixelsPerSecond / 1000.0);   // +200 ms (sağ kenar: süre = 2·uzaklık → +400)
            SendMessage(tl.Handle, 0x0200, IntPtr.Zero, G53Lp(ec));
            SendMessage(tl.Handle, 0x0201, (IntPtr)1, G53Lp(ec));
            SendMessage(tl.Handle, 0x0200, (IntPtr)1, G53Lp(new Point(ec.X + dx, ec.Y)));
            SendMessage(tl.Handle, 0x0202, IntPtr.Zero, G53Lp(new Point(ec.X + dx, ec.Y)));
            Pump(() => false, 150);
            int newDur = s.Document.Tracks.SelectMany(t => t.Transitions).First().DurationMs;
            Check("kenar tutamağını sağa sürükle (gerçek mesajlar) → süre büyüdü (" + newDur + " ms)", newDur > 800 && newDur <= 1300, newDur.ToString());

            // ---- 6) Hepsine uygula + sil + geri al
            menu = tl.BuildTransitionMenu(tr.Id);
            menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Bu katmandaki tüm kesmelere uygula").PerformClick();
            Pump(() => false, 150);
            Check("'Bu katmandaki tüm kesmelere uygula' → setTransitionAll komutu", s.History.Last().Command == "setTransitionAll");
            menu = tl.BuildTransitionMenu(tr.Id);
            menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Sil").PerformClick();
            Pump(() => false, 150);
            Check("'Sil' → geçiş kalktı", !s.Document.Tracks.Any(t => t.Transitions.Count > 0));
            s.Undo();
            Pump(() => false, 150);
            Check("geri al → geçiş geri geldi", s.Document.Tracks.Any(t => t.Transitions.Count > 0));
            Check("bilerek-boz: geçişsiz kimlik için menü boş", tl.BuildTransitionMenu("tr_99").Items.Count == 0);

            // ---- 7) Ekran görüntüleri
            tl.SelectTransition(s.Document.Tracks.SelectMany(t => t.Transitions).First().Id);
            form.Library.SelectTab(LibraryPanel.TabTransitions);
            tl.FitToProject();
            Pump(() => false, 500);
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Pump(() => false, 400);
                G53Shot(form, "screen_g53_" + (theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light") + ".png");
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            form.Close();
            Application.DoEvents();
        }
    }
}
