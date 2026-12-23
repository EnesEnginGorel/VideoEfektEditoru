using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    // G96-G: katmanlı düzende eski özellikler yerinde mi? Hareketler pencere iletileriyle; her sağ tık satırı gerçekten tıklanır.
    internal static partial class Program
    {
        private static long G96End(EffectItem e) { return e.StartMs + e.Envelope.TotalMs; }

        private static void G96KeepMouse(G96World w)
        {
            Section("G96-G eski fare işleri katmanlı düzende");
            TimelineView t = w.Tl;
            string before = w.Json;

            // kırpma: her türde iki kenar
            foreach (string id in new[] { w.Clip2, w.Fx, w.Text, w.Audio2 })
                foreach (bool left in new[] { true, false })
                {
                    if (id == w.Clip2 && left) continue;   // 0'dan başlar: sola yer yok, sağa çekmek başka denemede
                    Rectangle r = t.GetItemBounds(id);
                    var from = new Point(left ? r.Left + 2 : r.Right - 3, r.Y + r.Height / 2);
                    string track = w.TrackOf(id);
                    G96Drag(t, from, new Point(from.X + (left ? 30 : -30), from.Y));
                    Rectangle now = t.GetItemBounds(id);
                    Check("kırpma tutamağı " + id + (left ? " sol" : " sağ") + ": kenar kaydı, katman aynı (" + r.Left + "–" + r.Right + " → " + now.Left + "–" + now.Right + ")",
                        w.TrackOf(id) == track && (left ? now.Left > r.Left + 10 && Math.Abs(now.Right - r.Right) <= 2 : now.Right < r.Right - 10 && Math.Abs(now.Left - r.Left) <= 2));
                    G96UndoIs(w, before, "kırpma " + id);
                }

            // elmas: aynı izde binen iki efekt (alt satırlar) varken, alt satırdakinin anahtarı
            G79Run(w.Form, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 1200, ["durationMs"] = 1500, ["seed"] = 3, ["track"] = w.E });
            string low = w.Doc.FindTrack(w.E).Items.First(e => e.Effect == "shake").Id;
            G79Run(w.Form, "setKeyframe", new JObject { ["id"] = low, ["path"] = "intensity", ["tMs"] = 0, ["v"] = 1.0 });
            G79Run(w.Form, "setKeyframe", new JObject { ["id"] = low, ["path"] = "intensity", ["tMs"] = 600, ["v"] = 0.5 });
            t.SelectById(low);
            Pump(() => false, 50);
            string keyed = w.Json;
            Rectangle bar = t.GetItemBounds(low), other = t.GetItemBounds(w.Fx);
            Check("binen iki efekt ayrı alt satırda", !bar.IntersectsWith(other) && w.TrackOf(low) == w.TrackOf(w.Fx));
            var diamond = new Point(t.XAtMs(1800), bar.Bottom - 4);
            t.ModifierOverride = Keys.Alt;   // yakalamasız
            G96Drag(t, diamond, new Point(diamond.X + 45, diamond.Y));
            t.ModifierOverride = Keys.None;
            var keys = w.Doc.FindItem(low).Animations["intensity"].Select(k => k.TMs).ToList();
            Check("elmas sürüklendi: 600 → " + keys.Last() + " ms", keys.Count == 2 && keys[0] == 0 && Math.Abs(keys[1] - 900) <= 40);
            G96UndoIs(w, keyed, "elmas sürükleme");
            w.S.Undo(); w.S.Undo(); w.S.Undo();

            // çoklu seçim kutusu katmanlar boyunca
            Rectangle text = t.GetItemBounds(w.Text), fx = t.GetItemBounds(w.Fx);
            t.ClearSelection();
            G96Drag(t, new Point(t.XAtMs(3400), text.Y + 4), new Point(t.XAtMs(1300), fx.Bottom - 4));
            Check("seçim kutusu yazı + üst video + efekti seçti, alttakini seçmedi (" + string.Join(",", t.SelectedIds) + ")", new HashSet<string>(t.SelectedIds).SetEquals(new[] { w.Text, w.Clip2, w.Fx }));

            // kombo: Ctrl+tıkla iki öğe, menüden Kombo yap → bir üyeyi sürüklemek ikisini de taşır → Kombodan çıkar
            t.ClearSelection();
            G96ClickAt(t, G96Mid(t.GetItemBounds(w.Text)));
            t.ModifierOverride = Keys.Control;
            G96ClickAt(t, G96Mid(t.GetItemBounds(w.Fx)));
            t.ModifierOverride = Keys.None;
            Check("Ctrl+tık ikinci öğeyi seçime ekledi", new HashSet<string>(t.SelectedIds).SetEquals(new[] { w.Fx, w.Text }));
            G96MenuClick(w, G96Mid(t.GetItemBounds(w.Fx)), UiText.T("menu.group"), null);
            Check("menüden 'Kombo yap'", w.Doc.Groups.Count == 1 && w.Doc.Groups[0].Items.Count == 2);
            t.ClearSelection();
            string grouped = w.Json;
            Point grab = G96Mid(t.GetItemBounds(w.Text));
            t.ModifierOverride = Keys.Alt;
            G96Drag(t, grab, new Point(grab.X + 45, grab.Y));
            t.ModifierOverride = Keys.None;
            Check("kombonun bir üyesi sürüklenince öteki de geldi", w.Doc.FindTrack(w.T).Texts[0].StartMs == 800 && w.Doc.FindTrack(w.E).Items[0].StartMs == 1300);
            G96UndoIs(w, grouped, "kombo sürükleme");
            t.SelectById(w.Fx);
            G96MenuClick(w, G96Mid(t.GetItemBounds(w.Fx)), UiText.T("menu.ungroup"), null);
            Check("menüden 'Kombodan çıkar'", w.Doc.Groups.Count == 0);
            while (w.Json != before && w.S.HistoryPosition > 0) w.S.Undo();

            // kesmeye geçiş: böl + rozet
            G79Run(w.Form, "splitAt", new JObject { ["id"] = w.Clip1, ["atMs"] = 2000 });
            string cut = w.Json;
            CommandResult tr = w.S.Execute("addTransition", new JObject { ["track"] = w.V1, ["atMs"] = 2000, ["transition"] = "fade", ["durationMs"] = 400 });
            Pump(() => false, 50);
            string trId = tr.Ok ? w.Doc.FindTrack(w.V1).Transitions[0].Id : null;
            double zoom = t.PixelsPerSecond;
            t.PixelsPerSecond = 400;   // 400 ms'lik geçişte rozet kenarları örtmesin (eskiden beri böyle)
            Rectangle edge = trId == null ? Rectangle.Empty : t.GetTransitionEdgeBounds(trId, true);
            Check("geçiş rozeti kesmenin üstünde, kendi katmanında", !edge.IsEmpty && w.Row(w.V1).Top <= edge.Top && edge.Bottom <= w.Row(w.V1).Bottom, tr.Ok ? "" : string.Join("; ", tr.Errors));
            if (!edge.IsEmpty)
            {
                G96ClickAt(t, G96Center(t.GetTransitionBadgeBounds(trId)));   // kenar yalnız seçili geçişte tutulur
                Check("rozete tık geçişi seçti", t.SelectedTransitionId == trId);
                Point e = G96Center(edge);
                long old = w.Doc.FindTrack(w.V1).Transitions[0].DurationMs;
                G96Drag(t, e, new Point(e.X + 80, e.Y));
                Check("geçiş kenarı sürüklendi: " + old + " → " + w.Doc.FindTrack(w.V1).Transitions[0].DurationMs + " ms", w.Doc.FindTrack(w.V1).Transitions[0].DurationMs > old);
            }
            t.PixelsPerSecond = zoom;
            t.ScrollMs = 0;
            for (int i = 0; i < 3 && w.Json != cut; i++) w.S.Undo();
            Check("geçiş denemesi geri alındı", w.Json == cut);
            w.S.Undo();

            // yakınlaştırma ve sessiz dikey kaydırma
            double pps = t.PixelsPerSecond;
            t.ModifierOverride = Keys.Control;
            SendMessage(t.Handle, 0x020A, new IntPtr((120 << 16) | 0x0008), Lp(t.PointToScreen(new Point(500, 200)).X, t.PointToScreen(new Point(500, 200)).Y));
            Pump(() => false, 50);
            Check("Ctrl+tekerlek yakınlaştırdı (" + pps + " → " + t.PixelsPerSecond + ")", t.PixelsPerSecond > pps);
            t.ModifierOverride = Keys.None;
            t.PixelsPerSecond = pps;
            t.ScrollMs = 0;
            Check("kurulum belgesi yerinde", w.Json == before);
        }

        /// <summary>Menüyü gerçek sağ tıkla açar ve yazısı verilen satıra pencere iletileriyle tıklar (alt menüde satır doğrudan çalıştırılır).</summary>
        private static bool G96MenuClick(G96World w, Point at, string text, string child)
        {
            MouseMsg(w.Tl, WM_RBUTTONDOWN_, 0x0002, at.X, at.Y);
            MouseMsg(w.Tl, WM_RBUTTONUP_, 0, at.X, at.Y);
            Pump(() => w.Tl.OpenMenu != null, 500);
            ContextMenuStrip menu = w.Tl.OpenMenu;
            if (menu == null) return false;
            bool ok;
            if (child == null) ok = G59ClickMenuItem(menu, text);
            else
            {
                ToolStripItem item = ((ToolStripMenuItem)menu.Items.Cast<ToolStripItem>().First(i => i.Text == text)).DropDownItems.Cast<ToolStripItem>().FirstOrDefault(i => i.Text == child);
                ok = item != null;
                if (ok) item.PerformClick();
            }
            if (!menu.IsDisposed && menu.Visible) menu.Close();
            Pump(() => false, 40);
            return ok;
        }

        private static void G96KeepMenus(G96World w)
        {
            Section("G96-G sağ tık menülerinin her satırı");
            TimelineView t = w.Tl;
            string before = w.Json;
            var errors = new List<string>();
            System.Threading.ThreadExceptionEventHandler onError = (o, e) => errors.Add(e.Exception.Message);
            Application.ThreadException += onError;
            string combo = UiText.T("combo.menuSave");
            try
            {
                var targets = new List<Tuple<string, Func<Point>, long>>
                {
                    Tuple.Create("video", (Func<Point>)(() => G96Mid(t.GetItemBounds(w.Clip1))), 2000L),
                    Tuple.Create("görsel", (Func<Point>)(() => new Point(t.XAtMs(2500), t.GetItemBounds(w.Clip2).Y + 20)), 1500L),
                    Tuple.Create("efekt", (Func<Point>)(() => G96Mid(t.GetItemBounds(w.Fx))), 1500L),
                    Tuple.Create("yazı", (Func<Point>)(() => G96Mid(t.GetItemBounds(w.Text))), 1000L),
                    Tuple.Create("ses", (Func<Point>)(() => G96Mid(t.GetItemBounds(w.Audio2))), 2000L),
                    Tuple.Create("boş alan", (Func<Point>)(() => new Point(t.XAtMs(3500), w.Row(w.T).Y + 10)), 1200L),
                    Tuple.Create("video başlığı", (Func<Point>)(() => new Point(20, w.Row(w.V2).Y + 6)), 0L),
                    Tuple.Create("efekt başlığı", (Func<Point>)(() => new Point(20, w.Row(w.E).Y + 6)), 0L),
                    Tuple.Create("ses başlığı", (Func<Point>)(() => new Point(20, w.Row(w.A).Y + 6)), 0L)
                };
                foreach (var target in targets)
                {
                    w.Form.Player.Seek(target.Item3 * 30 / 1000);
                    Pump(() => w.Form.Transport.PlayheadMs == target.Item3, 2000);
                    t.SelectById(w.Text);
                    t.CopySelection();   // Yapıştır satırı açık olsun
                    t.ClearSelection();
                    Point at = target.Item2();
                    MouseMsg(t, WM_RBUTTONDOWN_, 0x0002, at.X, at.Y);
                    MouseMsg(t, WM_RBUTTONUP_, 0, at.X, at.Y);
                    Pump(() => t.OpenMenu != null, 500);
                    if (t.OpenMenu == null) { Check(target.Item1 + ": sağ tık menüsü açıldı (" + at + ", alan " + t.Size + ")", false); continue; }
                    var rows = new List<string[]>();
                    var off = new List<string>();
                    foreach (ToolStripMenuItem i in t.OpenMenu.Items.OfType<ToolStripMenuItem>())
                        if (!i.Enabled) off.Add(i.Text);
                        else if (i.DropDownItems.Count == 0) rows.Add(new[] { i.Text, null });
                        else foreach (ToolStripItem c in i.DropDownItems) rows.Add(new[] { i.Text, c.Text });
                    t.OpenMenu.Close();
                    Pump(() => false, 40);
                    var did = new List<string>();
                    var silent = new List<string>();
                    foreach (string[] row in rows)
                    {
                        if (row[0] == combo || row[0] == TimelineView.ReplaceText) continue;   // pencere açar: G89 ve G98 ("--g98-34 degistir") testlerinde deneniyor
                        t.ClearSelection();
                        string clip = TimelineView.ClipboardCount + "";
                        int infos = w.S.HistoryPosition;
                        typeof(EditorForm).GetMethod("ShowStatus", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(w.Form, new object[] { "-", false });
                        string name = row[0] + (row[1] == null ? "" : " ▸ " + row[1]);
                        if (!G96MenuClick(w, target.Item2(), row[0], row[1])) { silent.Add(name + " (tıklanamadı)"); continue; }
                        bool changed = w.Json != before;
                        if (changed || w.Form.StatusFullText != "-") did.Add(name + (changed ? "" : " [yalnız ileti: " + w.Form.StatusFullText + "]")); else silent.Add(name);
                        if (w.Form.StatusFullText.Contains("trk_")) errors.Add("iletide iç kimlik: " + w.Form.StatusFullText);
                        while (w.S.HistoryPosition > infos) w.S.Undo();
                        if (w.Json != before) { errors.Add(name + ": geri alınamadı"); break; }
                    }
                    Check(target.Item1 + " menüsü: " + did.Count + " satır iş yaptı: " + string.Join(" · ", did) + (off.Count == 0 ? "" : " | kapalı: " + string.Join(", ", off)), did.Count > 0 && silent.Count == 0, "etkisiz: " + string.Join(", ", silent));
                }
            }
            finally { Application.ThreadException -= onError; }
            Check("menülerde hata ya da iç kimlik yok", errors.Count == 0, string.Join(" | ", errors));
            Check("kurulum belgesi yerinde", w.Json == before);
        }
    }
}
