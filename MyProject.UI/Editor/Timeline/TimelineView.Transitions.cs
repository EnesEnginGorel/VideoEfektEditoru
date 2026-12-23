using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G53: klip arası geçişler zaman çizgisinde. Bir video izinde iki komşu klibin birleştiği yerde "⇄ ad" yazılı ROZET + geçişin zaman penceresi (yarı saydam bant).
    //   • Karttan sürükle-bırak (Kütüphane → Geçişler): kesmeye bırakınca addTransition (kesmede zaten geçiş varsa setTransition); kesme yoksa durum çubuğunda ipucu.
    //   • Rozete tık = geçişi seç (sağ panelde denetçi açılır); çift tık / sağ tık = menü: "Geçişi değiştir…", "Sil", "Bu izdeki tüm kesmelere uygula".
    //   • Seçili geçişin bandının kenar tutamağını sürükle = süre (bırakınca TEK setTransition komutu; sürüklerken yalnız hayalet çizilir).
    // İş mantığı yok: belgeyi okur, eylemleri komuta çevirir (TransitionCommands).
    public partial class TimelineView
    {
        private const int CutSnapPixels = 28;       // bırakırken kesmeye en çok bu kadar piksel uzakta olunabilir
        private const int EdgeGrabPixels = 6;       // seçili geçişin bant kenarı tutma payı
        private const int MinBadgeWidth = 28;
        private const long DurationStepMs = 10;

        /// <summary>Bırakma hedefi olan kesme: izdeki iki komşu klip.</summary>
        private sealed class CutInfo
        {
            public Track Track;
            public ClipItem From, To;
            public long CutMs;
        }

        private enum TransitionPart { None, Badge, EdgeLeft, EdgeRight }

        private sealed class TransitionHit
        {
            public TransitionWindow Window;
            public RowInfo Row;
            public TransitionPart Part;
        }

        private sealed class TransitionDrag
        {
            public string Id;
            public TransitionPart Part;
            public int NewDurationMs;
            public int OldDurationMs;
        }

        private TransitionDrag _trDrag;
        private string _trPressId;
        private CutInfo _trDropCut;         // bırakma hedefi olan kesme (hayali pencere değil: kesme anı + klipler)
        private RowInfo _trDropRow;
        private bool _trDropHintShown;

        /// <summary>Tek geçiş seçiliyse kimliği ("tr_1"), yoksa null. Form, sağ panelde geçiş denetçisini bununla gösterir.</summary>
        public string SelectedTransitionId
        {
            get
            {
                if (_selected.Count != 1 || _session == null) return null;
                Track t;
                return TransitionRules.Find(_session.Document, _selected[0], out t) != null ? _selected[0] : null;
            }
        }

        private bool TransitionExists(string id)
        {
            Track t;
            return _session != null && id != null && TransitionRules.Find(_session.Document, id, out t) != null;
        }

        /// <summary>Geçişi seçer (olmayan kimlik seçimi bırakır).</summary>
        public void SelectTransition(string id)
        {
            SetSelection(TransitionExists(id) ? new[] { id } : new string[0]);
            Invalidate();
        }

        // ---------------------------------------------------------------- Geometri

        private int BadgeHeight { get { return UiTheme.RowHeight - UiTheme.SmallGap; } }

        private static string TransitionTitle(string code)
        {
            EffectDescriptor d = TransitionLibrary.Resolve(code);
            return d != null ? EffectText.Name(d) : code;
        }

        private IEnumerable<TransitionHit> AllTransitionHits()
        {
            if (_session == null) yield break;
            EnsureLayout();
            foreach (RowInfo row in _rows)
            {
                if (row.Track == null || row.Track.Kind != ProjectDocument.VideoKind || row.Track.Transitions.Count == 0) continue;
                foreach (TransitionWindow w in TransitionRules.Windows(row.Track))
                    yield return new TransitionHit { Window = w, Row = row };
            }
        }

        private Rectangle BarBand(RowInfo row)
        {
            int y = AbsY(row.Top) + UiTheme.SmallGap / 2;
            return new Rectangle(0, y, 0, VideoTrackHeight - UiTheme.SmallGap);
        }

        private Rectangle WindowRect(RowInfo row, long startMs, long endMs)
        {
            Rectangle band = BarBand(row);
            int x0 = XAtMs(startMs), x1 = XAtMs(endMs);
            return new Rectangle(x0, band.Y, Math.Max(2, x1 - x0), band.Height);
        }

        private Rectangle BadgeRect(RowInfo row, TransitionWindow w)
        {
            Rectangle band = BarBand(row);
            string text = "⇄ " + TransitionTitle(w.Item.Transition);
            int tw = TextRenderer.MeasureText(text, UiTheme.CaptionFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            int width = Math.Max(MinBadgeWidth, tw + 2 * UiTheme.Space1);
            int cutX = XAtMs(w.CutMs);
            return new Rectangle(cutX - width / 2, band.Y + UiTheme.SmallGap, width, BadgeHeight);
        }

        /// <summary>Seçili geçişin bant kenarı tutamağı: kenar çizgisi çevresinde, rozet yüksekliğinde.</summary>
        private Rectangle EdgeRect(RowInfo row, TransitionWindow w, bool right)
        {
            Rectangle win = WindowRect(row, w.StartMs, w.EndMs);
            int x = right ? win.Right : win.Left;
            Rectangle band = BarBand(row);
            return new Rectangle(x - EdgeGrabPixels, band.Y, EdgeGrabPixels * 2, band.Height);
        }

        private TransitionHit TransitionHitAt(Point p)
        {
            if (_session == null || p.X < ContentLeft) return null;
            foreach (TransitionHit h in AllTransitionHits())
            {
                if (BadgeRect(h.Row, h.Window).Contains(p)) { h.Part = TransitionPart.Badge; return h; }
                if (IsSelected(h.Window.Item.Id))
                {
                    // start hizada sol kenar, end hizada sağ kenar kesmeye sabittir (tutulmaz); center'da ikisi de tutulur
                    string align = h.Window.Item.Align;
                    if (align != TransitionRules.AlignEnd && EdgeRect(h.Row, h.Window, true).Contains(p)) { h.Part = TransitionPart.EdgeRight; return h; }
                    if (align != TransitionRules.AlignStart && EdgeRect(h.Row, h.Window, false).Contains(p)) { h.Part = TransitionPart.EdgeLeft; return h; }
                }
            }
            return null;
        }

        /// <summary>Test: geçişin rozet dikdörtgeni (denetim koordinatları); geçiş yoksa Empty.</summary>
        public Rectangle GetTransitionBadgeBounds(string id)
        {
            foreach (TransitionHit h in AllTransitionHits())
                if (h.Window.Item.Id == id) return BadgeRect(h.Row, h.Window);
            return Rectangle.Empty;
        }

        /// <summary>Test: geçiş bandının kenar tutamağı (yalnız seçiliyken tutulur); geçiş yoksa Empty.</summary>
        public Rectangle GetTransitionEdgeBounds(string id, bool right)
        {
            foreach (TransitionHit h in AllTransitionHits())
                if (h.Window.Item.Id == id) return EdgeRect(h.Row, h.Window, right);
            return Rectangle.Empty;
        }

        /// <summary>Test: iki klibin birleştiği kesmenin denetim koordinatlarındaki yeri (video klibinin orta yüksekliği); kesme yoksa Empty.</summary>
        public Point GetCutPoint(string fromClip)
        {
            if (_session == null) return Point.Empty;
            EnsureLayout();
            foreach (RowInfo row in _rows)
            {
                if (row.Track == null || row.Track.Kind != ProjectDocument.VideoKind) continue;
                foreach (var cut in TransitionRules.Cuts(row.Track))
                    if (cut.Key.Id == fromClip) return new Point(XAtMs(cut.Value.StartMs), AbsY(row.Top) + VideoTrackHeight * 2 / 3);
            }
            return Point.Empty;
        }

        /// <summary>Test/tanı: şu an bırakma hedefi olarak vurgulanan kesmenin çıkan klibi (yoksa null).</summary>
        public string TransitionDropTargetFrom { get { return _trDropCut == null ? null : _trDropCut.From.Id; } }

        // ---------------------------------------------------------------- Çizim

        private void DrawTransitions(Graphics g, int cw)
        {
            if (_session == null) return;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (TransitionHit h in AllTransitionHits())
            {
                bool selected = IsSelected(h.Window.Item.Id);
                TransitionWindow w = h.Window;
                long startMs = w.StartMs, endMs = w.EndMs;
                if (_trDrag != null && _trDrag.Id == w.Item.Id)
                {
                    TransitionItem ghost = w.Item.Clone();
                    ghost.DurationMs = _trDrag.NewDurationMs;
                    TransitionWindow gw = TransitionRules.Window(w.Track, ghost);
                    if (gw != null) { startMs = gw.StartMs; endMs = gw.EndMs; }
                }
                Rectangle win = WindowRect(h.Row, startMs, endMs);
                using (var b = new SolidBrush(UiTheme.WithOpacity(UiTheme.Accent, selected ? 0.38 : 0.24))) g.FillRectangle(b, win);
                using (var pen = new Pen(UiTheme.Accent, selected ? 2f : 1f))
                {
                    g.DrawLine(pen, win.Left, win.Top, win.Left, win.Bottom);
                    g.DrawLine(pen, win.Right, win.Top, win.Right, win.Bottom);
                }
                int cutX = XAtMs(w.CutMs);
                using (var pen = new Pen(UiTheme.Accent, 1f) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, cutX, win.Top, cutX, win.Bottom);

                if (selected)
                {
                    // kenar tutamakları (yalnız kesmeye sabit olmayan kenarlar)
                    bool left = w.Item.Align != TransitionRules.AlignStart, right = w.Item.Align != TransitionRules.AlignEnd;
                    foreach (bool isRight in new[] { false, true })
                    {
                        if (isRight && !right) continue;
                        if (!isRight && !left) continue;
                        int x = isRight ? win.Right : win.Left;
                        var grip = new Rectangle(x - 3, win.Y + win.Height / 2 - 9, 7, 18);
                        using (var path = RoundRect.Path(grip, 3f))
                        {
                            using (var b = new SolidBrush(UiTheme.Accent)) g.FillPath(b, path);
                            using (var pen = new Pen(UiTheme.AccentText, 1f)) g.DrawPath(pen, path);
                        }
                    }
                }

                Rectangle badge = BadgeRect(h.Row, w);
                string text = "⇄ " + TransitionTitle(w.Item.Transition);
                using (var path = RoundRect.Path(badge, UiTheme.SmallGap + 2f))
                {
                    using (var b = new SolidBrush(selected ? UiTheme.Accent : UiTheme.SurfaceRaised)) g.FillPath(b, path);
                    using (var pen = new Pen(UiTheme.Accent, selected ? 2f : 1f)) g.DrawPath(pen, path);
                }
                TextRenderer.DrawText(g, text, UiTheme.CaptionFont, badge, selected ? UiTheme.AccentText : UiTheme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }

            // bırakma hedefi: kesme çizgisi vurgulu + "buraya bırak" rozeti
            if (_trDropCut != null && _trDropRow != null)
            {
                Rectangle band = BarBand(_trDropRow);
                int x = XAtMs(_trDropCut.CutMs);
                using (var pen = new Pen(UiTheme.Accent, 3f)) g.DrawLine(pen, x, band.Top, x, band.Bottom);
                var tip = new Rectangle(x - 36, band.Y + UiTheme.SmallGap, 72, BadgeHeight);
                using (var path = RoundRect.Path(tip, UiTheme.SmallGap + 2f))
                {
                    using (var b = new SolidBrush(UiTheme.Accent)) g.FillPath(b, path);
                }
                TextRenderer.DrawText(g, UiText.T("timeline.dropTransition"), UiTheme.CaptionFont, tip, UiTheme.AccentText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            }
            g.SmoothingMode = old;
        }

        // ---------------------------------------------------------------- Fare

        /// <summary>Sol/sağ tuş basıldı: rozete ya da seçili geçişin kenar tutamağına basıldıysa işler (true). Sağ tuşta menü fare bırakılınca açılır.</summary>
        private bool TransitionMouseDown(MouseEventArgs e)
        {
            TransitionHit h = TransitionHitAt(e.Location);
            if (h == null) return false;
            string id = h.Window.Item.Id;
            if (e.Button == MouseButtons.Right)
            {
                if (!IsSelected(id)) SetSelection(new[] { id });
                _trPressId = id;
                Invalidate();
                return true;
            }
            if (e.Button != MouseButtons.Left) return false;
            if (h.Part == TransitionPart.Badge)
            {
                SetSelection(new[] { id });
                _selectedDiamonds.Clear();
                Invalidate();
                if (e.Clicks >= 2) ShowTransitionMenu(id, e.Location);   // çift tık: menü ("Geçişi değiştir…" ilk madde)
                return true;
            }
            // kenar tutamağı: süre sürükleme
            _trDrag = new TransitionDrag { Id = id, Part = h.Part, OldDurationMs = h.Window.Item.DurationMs, NewDurationMs = h.Window.Item.DurationMs };
            _lastMouse = e.Location;
            Invalidate();
            return true;
        }

        private void TransitionMouseMove(Point p)
        {
            TransitionHit hit = null;
            foreach (TransitionHit h in AllTransitionHits()) if (h.Window.Item.Id == _trDrag.Id) hit = h;
            if (hit == null) { _trDrag = null; return; }
            long cut = hit.Window.CutMs, ms = MsAtX(p.X);
            long d;
            switch (hit.Window.Item.Align)
            {
                case TransitionRules.AlignStart: d = ms - cut; break;
                case TransitionRules.AlignEnd: d = cut - ms; break;
                default: d = 2 * Math.Abs(ms - cut); break;   // center: pencere kesmenin iki yanında simetrik
            }
            d = (long)Math.Round(d / (double)DurationStepMs) * DurationStepMs;
            d = Math.Max(TransitionRules.MinDurationMs, Math.Min(TransitionRules.MaxDurationMs, d));
            _trDrag.NewDurationMs = (int)d;
            Invalidate();
        }

        private void TransitionMouseUp()
        {
            TransitionDrag drag = _trDrag;
            _trDrag = null;
            Invalidate();
            if (drag == null || drag.NewDurationMs == drag.OldDurationMs) return;
            Send("setTransition", new JObject { ["id"] = drag.Id, ["durationMs"] = drag.NewDurationMs }, UiText.F("timeline.transitionDuration", drag.NewDurationMs.ToString(CultureInfo.InvariantCulture)));
        }

        /// <summary>Sağ tuş bırakıldı: rozetteyse menü açılır (true).</summary>
        private bool TransitionRightUp(Point p)
        {
            TransitionHit h = TransitionHitAt(p);
            string id = _trPressId;
            _trPressId = null;
            if (h == null || h.Part != TransitionPart.Badge) return false;
            ShowTransitionMenu(h.Window.Item.Id, p);
            return true;
        }

        /// <summary>Fare geçişin üstünde: imleç + ipucu (true = ele alındı).</summary>
        private bool TransitionHover(Point p)
        {
            TransitionHit h = TransitionHitAt(p);
            if (h == null) return false;
            Cursor = h.Part == TransitionPart.Badge ? Cursors.Hand : Cursors.SizeWE;
            TransitionWindow w = h.Window;
            string tip = h.Part == TransitionPart.Badge
                ? UiText.F("timeline.transitionTip", TransitionTitle(w.Item.Transition), w.DurationMs.ToString(CultureInfo.InvariantCulture), (w.Shortened ? UiText.F("timeline.transitionShortened", w.Item.DurationMs) : ""))
                : UiText.T("timeline.dragDuration");
            SetHoverTip(tip);
            return true;
        }

        // ---------------------------------------------------------------- Menü

        private void ShowTransitionMenu(string id, Point at) { ShowMenu(BuildTransitionMenu(id), at); }

        /// <summary>Geçişe sağ tık / çift tık menüsü (test de madde listesini okur; gösterilmez): Geçişi değiştir… ▸ · Sil · Bu izdeki tüm kesmelere uygula.</summary>
        public ContextMenuStrip BuildTransitionMenu(string id)
        {
            ContextMenuStrip menu = NewMenu();
            Track t = null;
            TransitionItem tr = _session != null ? TransitionRules.Find(_session.Document, id, out t) : null;
            if (tr == null) return menu;
            if (!IsSelected(id)) SetSelection(new[] { id });
            string trackId = t.Id;
            bool locked = t.Locked;
            var change = new ToolStripMenuItem(UiText.T("timeline.changeTransition")) { Enabled = !locked };
            foreach (string code in TransitionLibrary.Codes)
            {
                string c = code;
                ToolStripMenuItem mi = Item(change.DropDownItems, TransitionTitle(c), null, () => Send("setTransition", new JObject { ["id"] = id, ["transition"] = c }, UiText.F("timeline.transitionApplied", TransitionTitle(c))));
                mi.Checked = c == tr.Transition;
            }
            menu.Items.Add(change);
            menu.Items.Add(new ToolStripSeparator());
            Item(menu.Items, UiText.T("common.delete"), ShortcutMap.Delete, () => Send("removeTransition", new JObject { ["id"] = id }, UiText.T("timeline.transitionDeleted")), !locked);
            Item(menu.Items, UiText.T("timeline.applyAllCuts"), null, () => ApplyTransitionToAllCuts(id), !locked);
            return menu;
        }

        /// <summary>Geçişi ayarlarıyla birlikte aynı katmandaki bütün kesimlere koyar (sağ tık menüsü ve arama).</summary>
        public void ApplyTransitionToAllCuts(string id)
        {
            Track now;
            TransitionItem cur = TransitionRules.Find(_session.Document, id, out now);
            if (cur == null) return;
            var args = new JObject { ["track"] = now.Id, ["transition"] = cur.Transition, ["durationMs"] = cur.DurationMs, ["align"] = cur.Align, ["params"] = cur.Params.DeepClone() };
            int cuts = TransitionRules.Cuts(now).Count;
            Send("setTransitionAll", args, UiText.F("timeline.transitionAppliedAll", TransitionTitle(cur.Transition), cuts));
        }

        // ---------------------------------------------------------------- Bırakma (Kütüphane → Geçişler kartı)

        /// <summary>Sürüklenen geçişin altındaki kesme: aynı video satırında, imlece en çok CutSnapPixels uzaklıktaki kesme (yoksa null).</summary>
        private CutInfo CutAt(Point p, out RowInfo rowOut)
        {
            rowOut = null;
            RowInfo row = RowAtY(p.Y);
            if (row == null || row.Track == null || row.Track.Kind != ProjectDocument.VideoKind || row.Track.Hidden) return null;
            CutInfo best = null;
            int bestDist = int.MaxValue;
            foreach (var cut in TransitionRules.Cuts(row.Track))
            {
                int dist = Math.Abs(XAtMs(cut.Value.StartMs) - p.X);
                if (dist > CutSnapPixels || dist >= bestDist) continue;
                bestDist = dist;
                best = new CutInfo { Track = row.Track, From = cut.Key, To = cut.Value, CutMs = cut.Value.StartMs };
            }
            if (best != null) rowOut = row;
            return best;
        }

        private void TransitionDragOver(DragEventArgs e, TimelineDropData data)
        {
            Point p = PointToClient(new Point(e.X, e.Y));
            RowInfo row;
            CutInfo cut = CutAt(p, out row);
            _dropActive = false;
            string before = _trDropCut == null ? null : _trDropCut.From.Id;
            _trDropCut = cut;
            _trDropRow = row;
            e.Effect = cut != null ? DragDropEffects.Copy : DragDropEffects.None;
            if (cut == null && !_trDropHintShown)
            {
                _trDropHintShown = true;
                Report(NoCutHint(), true);
            }
            if (cut != null) _trDropHintShown = false;
            if ((cut == null ? null : cut.From.Id) != before) Invalidate();
        }

        private string NoCutHint()
        {
            bool anyCut = _session != null && _session.Document.Tracks.Any(t => t.Kind == ProjectDocument.VideoKind && TransitionRules.Cuts(t).Count > 0);
            return anyCut
                ? UiText.T("timeline.transitionDropOnCut")
                : UiText.T("timeline.transitionNeedsTwo");
        }

        private void TransitionDragLeave()
        {
            if (_trDropCut == null && !_trDropHintShown) return;
            _trDropCut = null;
            _trDropRow = null;
            _trDropHintShown = false;
            Invalidate();
        }

        private void TransitionDrop(Point p, TimelineDropData data)
        {
            RowInfo row;
            CutInfo cut = CutAt(p, out row);
            _trDropCut = null;
            _trDropRow = null;
            _trDropHintShown = false;
            Invalidate();
            if (cut == null) { Report(NoCutHint(), true); return; }
            if (cut.Track.Locked) { Report(UiText.T("timeline.trackLockedUnlockFirst"), true); return; }
            TransitionItem existing = cut.Track.Transitions.FirstOrDefault(x => x.FromClip == cut.From.Id && x.ToClip == cut.To.Id);
            CommandResult r;
            string name = TransitionTitle(data.TransitionCode);
            if (existing != null)
                r = _session.Execute("setTransition", new JObject { ["id"] = existing.Id, ["transition"] = data.TransitionCode });
            else
                r = _session.Execute("addTransition", new JObject { ["fromClip"] = cut.From.Id, ["toClip"] = cut.To.Id, ["transition"] = data.TransitionCode });
            bool ok = Finish(r, UiText.F("timeline.transitionResult", name, (existing != null ? UiText.T("timeline.changed") : UiText.T("timeline.added"))));
            if (ok)
            {
                string id = existing != null ? existing.Id : r.CreatedIds.FirstOrDefault();
                if (id != null) SelectTransition(id);
                foreach (string w in EngineText.Warnings(r)) Report(w, false);
            }
        }
    }
}
