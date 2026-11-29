using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // Fare: seçim, taşıma, kenar tutamaklarıyla kırpma, dikdörtgen seçim, keyframe elması, iz başlığı.
    // İLKE: sürüklerken belgeye DOKUNULMAZ (yalnız hayalet çizilir); fare bırakılınca TEK komut / TEK Batch gider (= tek geri al adımı).
    public partial class TimelineView
    {
        private enum DragMode { None, Seek, Move, ResizeLeft, ResizeRight, Marquee, Diamond, TrackReorder, HeaderPress, RowResize }

        /// <summary>Sürüklenen (ya da kırpılan) öğenin hayaleti: nereye oturacağını önceden gösterir.</summary>
        private sealed class GhostItem
        {
            public ItemInfo Info;
            public RowInfo Row;
            public ItemKind Kind;
            public int Lane;
            public long Start;
            public long Length;
            /// <summary>false = hayalet kırmızı (başka öğeyle üst üste biniyor).</summary>
            public bool Ok = true;
        }

        private DragMode _mode;
        private string _dragId;
        private ItemInfo _dragInfo;            // fare basıldığındaki anlık görüntü
        private Point _downPt;
        private bool _dragStarted;
        private bool _reduceOnClick;           // çoklu seçimdeki öğeye sürüklemeden tıklandı: bırakınca yalnız o kalır
        private List<ItemInfo> _moveSet;       // birlikte taşınan öğeler (seçim + kombo üyeleri)
        private readonly List<GhostItem> _ghosts = new List<GhostItem>();
        private EnvelopeData _origEnvelope;    // sürükleme başındaki zarf (tutma dışındaki her alan korunur)
        private long _guideMs = -1;
        private bool _forbiddenDrop;           // başka TÜRDE bir ize bırakılıyor (ses klibi → video izi...): bırakınca hiçbir şey olmaz
        private string _forbiddenText;
        private string _hoverId;
        private int _hoverEdge;

        // dikdörtgen seçim
        private Point _marqueeFrom, _marqueeTo;
        private List<string> _marqueeBase = new List<string>();

        // keyframe elması sürükleme
        private long _diamondDeltaMs;

        // iz başlığı
        private Track _headerTrack;
        private HeaderPart _headerPart;
        private int _reorderLineY = -1;
        private int _reorderDocIndex = -1;

        // ---- Sürüklemede yalnız değişen bölge yeniden çizilir (eski + yeni hayalet/rehber/dikdörtgen birleşimi)

        private Rectangle _lastDirty = Rectangle.Empty;

        private Rectangle DragDirtyRect()
        {
            Rectangle u = Rectangle.Empty;
            Action<Rectangle> add = r => { u = u.IsEmpty ? r : Rectangle.Union(u, r); };
            foreach (GhostItem gh in _ghosts)
                if (gh.Row != null) add(Rectangle.Inflate(RectAt(gh.Row, gh.Kind, gh.Lane, gh.Start, gh.Length), 4, 4));
            if (_guideMs >= 0) add(new Rectangle(XAtMs(_guideMs) - 2, HeaderHeight, 5, ViewHeight));
            if (_mode == DragMode.Marquee) add(Rectangle.Inflate(MarqueeRect(), 3, 3));
            if (_mode == DragMode.TrackReorder && _reorderLineY >= 0) add(new Rectangle(0, _reorderLineY - 3, CanvasWidth, 7));
            if (_mode == DragMode.Diamond)
                foreach (DiamondRef d in _selectedDiamonds)
                {
                    long to = Math.Max(0, d.TMs + _diamondDeltaMs);
                    ItemInfo it = d.OwnerId == CameraData.Id ? null : FindInfo(d.OwnerId);
                    RowInfo cam = d.OwnerId == CameraData.Id ? _rows.FirstOrDefault(r => r.IsCamera) : null;
                    Point c = it != null ? DiamondCenter(it, to) : cam != null ? CameraDiamondCenter(cam, to) : Point.Empty;
                    if (!c.IsEmpty) add(new Rectangle(c.X - DiamondHalf - 3, c.Y - DiamondHalf - 3, DiamondHalf * 2 + 7, DiamondHalf * 2 + 7));
                }
            return u;
        }

        /// <summary>Sürükleme sırasında: eski ve yeni hayalet bölgesini (birleşim) geçersiz kılar; tüm kontrol değil.</summary>
        private void InvalidateDrag()
        {
            Rectangle now = DragDirtyRect();
            Rectangle both = _lastDirty.IsEmpty ? now : now.IsEmpty ? _lastDirty : Rectangle.Union(_lastDirty, now);
            _lastDirty = now;
            if (both.IsEmpty) Invalidate(); else Invalidate(both);
        }

        private Rectangle MarqueeRect()
        {
            return Rectangle.FromLTRB(Math.Min(_marqueeFrom.X, _marqueeTo.X), Math.Min(_marqueeFrom.Y, _marqueeTo.Y),
                Math.Max(_marqueeFrom.X, _marqueeTo.X), Math.Max(_marqueeFrom.Y, _marqueeTo.Y));
        }

        private Marker MarkerAt(Point p)
        {
            if (_session == null || p.Y < UiTheme.RowHeight || p.Y >= HeaderHeight || p.X < ContentLeft) return null;
            foreach (Marker m in _session.Document.Markers)
                if (Math.Abs(XAtMs(m.AtMs) - p.X) <= MarkerHitPixels) return m;
            return null;
        }

        /// <summary>G72: noktanın altında yazılı duran işaret adı (çift tık için); yoksa null.</summary>
        private Marker MarkerLabelAt(Point p)
        {
            if (_session == null || p.X < ContentLeft) return null;
            foreach (MarkerLabelInfo label in MarkerLabels())
                if (label.Bounds.Contains(p)) return _session.Document.FindMarker(label.Id);
            return null;
        }

        private void CancelDrag()
        {
            _mode = DragMode.None;
            _dragStarted = false;
            _dragId = null;
            _dragInfo = null;
            _moveSet = null;
            _ghosts.Clear();
            _guideMs = -1;
            _diamondDeltaMs = 0;
            _reorderLineY = -1;
            _headerTrack = null;
            _forbiddenDrop = false;
            _forbiddenText = null;
            _lastDirty = Rectangle.Empty;
            Cursor = Cursors.Default;
            _tip.Hide(this);
            Invalidate();
        }

        // ---------------------------------------------------------------- Yapışma

        /// <summary>Yapışma hedefleri: oynatma kafası, işaretler, öteki öğelerin kenarları ve 0.</summary>
        private List<long> SnapTargets(ICollection<string> exclude)
        {
            var targets = new List<long> { 0 };
            if (_playheadMs != null) targets.Add(PlayheadNow);
            foreach (Marker m in _session.Document.Markers) targets.Add(m.AtMs);
            AddBeatSnapTargets(targets);   // G46: analiz varsa vuruşlar da yakalama hedefi
            foreach (ItemInfo it in AllInfos())
            {
                if (exclude != null && exclude.Contains(it.Id)) continue;
                targets.Add(it.Start);
                targets.Add(it.End);
            }
            return targets;
        }

        /// <summary>
        /// Sürüklenen başlangıç/bitiş kenarını yapışma hedeflerine 8 px içinde yapıştırır. Alt basılıysa kapalı.
        /// Dönen değer yeni başlangıç; guide = yapışılan an (yoksa −1).
        /// </summary>
        private long Snap(long start, long len, bool startEdge, bool endEdge, ICollection<string> exclude, out long guide)
        {
            guide = -1;
            if (!SnapActive) return start;
            double best = SnapPixels + 1;
            long result = start;
            foreach (long t in SnapTargets(exclude))
            {
                if (startEdge)
                {
                    double d = Math.Abs((start - t) * _pps / 1000.0);
                    if (d <= SnapPixels && d < best) { best = d; result = t; guide = t; }
                }
                if (endEdge)
                {
                    double d = Math.Abs((start + len - t) * _pps / 1000.0);
                    if (d <= SnapPixels && d < best) { best = d; result = t - len; guide = t; }
                }
            }
            return result;
        }

        /// <summary>Tek bir kenar anını (kırpma) yapışma hedeflerine yapıştırır; guide = yapışılan an.</summary>
        private long SnapEdge(long ms, ICollection<string> exclude, out long guide)
        {
            guide = -1;
            if (!SnapActive) return ms;
            double best = SnapPixels + 1;
            long result = ms;
            foreach (long t in SnapTargets(exclude))
            {
                double d = Math.Abs((ms - t) * _pps / 1000.0);
                if (d <= SnapPixels && d < best) { best = d; result = t; guide = t; }
            }
            return result;
        }

        // ---------------------------------------------------------------- Fare basıldı

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_session == null) return;
            Focus();
            Point p = e.Location;
            EnsureLayout();
            _lastMouse = p;

            if (e.Button == MouseButtons.Middle) { BeginPan(p); return; }   // orta tuş: her yöne kaydır
            if (e.Button == MouseButtons.Right && DiamondAt(p) != null) return;   // G71: elmasa sağ tık seçimi değiştirmez; menü fare bırakılınca açılır
            if (p.X >= ContentLeft && p.Y >= HeaderHeight && (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right) && TransitionMouseDown(e)) return;   // G53: geçiş rozeti / kenar tutamağı
            if (e.Button == MouseButtons.Right)
            {
                ItemInfo hit = ItemAt(p);
                if (hit != null && !IsSelected(hit.Id)) SetSelection(new[] { hit.Id });
                Invalidate();
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            // G72: işaret bayrağına ya da adına çift tık → ad kutusu (silme düğmesi de kutuda)
            Marker marker = MarkerAt(p) ?? (e.Clicks >= 2 ? MarkerLabelAt(p) : null);
            if (marker != null)
            {
                if (e.Clicks >= 2) { Capture = false; EditMarker(marker.Id); }   // modal kutudan önce fare yakalaması bırakılır
                else SeekTo(MsAtX(p.X));
                return;
            }

            if (p.Y < UiTheme.RowHeight)
            {
                _mode = DragMode.Seek;
                SeekTo(MsAtX(p.X));
                return;
            }
            if (p.Y < HeaderHeight)
            {
                // işaret satırında boş yer: seçimi bırak, kafayı oraya götür (eski davranış)
                SetSelection(new string[0]);
                _selectedDiamonds.Clear();
                _mode = DragMode.Seek;
                SeekTo(MsAtX(p.X));
                Invalidate();
                return;
            }
            if (p.X < ContentLeft)
            {
                if (e.Clicks >= 2 && RowEdgeKindAt(p) != null) { ResetTrackHeight(RowEdgeKindAt(p)); return; }   // çift tık = varsayılan yükseklik
                if (TryBeginRowResize(p)) return;
                HeaderMouseDown(p);
                return;
            }

            // keyframe elması (yalnız seçili öğenin ve kameranın)
            DiamondRef dm = DiamondAt(p);
            if (dm != null) { BeginDiamond(dm, p); return; }

            ItemInfo it = ItemAt(p);
            if (it == null)
            {
                // boş yer: tıklayınca seçimi bırak + kafa oraya (fare bırakılınca); sürüklenince dikdörtgen seçim
                _marqueeBase = Ctrl ? _selected.ToList() : new List<string>();
                if (!Ctrl) { SetSelection(new string[0]); _selectedDiamonds.Clear(); }
                _mode = DragMode.Marquee;
                _marqueeFrom = p;
                _marqueeTo = p;
                _downPt = p;
                _dragStarted = false;
                Invalidate();
                return;
            }

            if (Ctrl)
            {
                // Ctrl+tık: seçime ekle / çıkar; sürükleme başlatmaz
                var next = _selected.ToList();
                if (!next.Remove(it.Id)) next.Add(it.Id);
                SetSelection(next);
                Invalidate();
                return;
            }

            int edge = EdgeAt(it, p);
            bool wasSelected = IsSelected(it.Id);
            if (!wasSelected) SetSelection(new[] { it.Id });
            _reduceOnClick = wasSelected && _selected.Count > 1;

            if (edge < 0 && it.Clip != null && !it.Clip.IsImage && it.Clip.Animations.ContainsKey("speed"))
            {
                Report("Hızı anahtarlı (keyframe'li) klipte baş kırpma yok: hız eğrisi klibin başına bağlıdır. Hız anahtarlarını silin (clearKeyframes) ya da sağ kenardan kırpın.", true);
                Invalidate();
                return;   // sürükleme başlamaz (yoksa kenar tutamağı klibi taşırdı)
            }

            _dragId = it.Id;
            _dragInfo = it;
            _downPt = p;
            _dragStarted = false;
            _moveSet = null;
            _ghosts.Clear();
            _origEnvelope = it.Effect != null && it.Effect.Envelope != null ? it.Effect.Envelope.Clone() : new EnvelopeData { Curve = "exp" };
            _mode = edge < 0 ? DragMode.ResizeLeft : edge > 0 ? DragMode.ResizeRight : DragMode.Move;
            Invalidate();
        }

        private void BeginDiamond(DiamondRef dm, Point p)
        {
            bool inSel = _selectedDiamonds.Contains(dm);
            if (Ctrl)
            {
                if (inSel) _selectedDiamonds.Remove(dm); else _selectedDiamonds.Add(dm);
                Invalidate();
                return;
            }
            if (!inSel) { _selectedDiamonds.Clear(); _selectedDiamonds.Add(dm); }
            _mode = DragMode.Diamond;
            _dragId = dm.OwnerId;
            _downPt = p;
            _dragStarted = false;
            _diamondDeltaMs = 0;
            _pressedDiamond = dm;
            Invalidate();
        }

        private DiamondRef _pressedDiamond;

        // ---------------------------------------------------------------- Fare hareketi

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_session == null) return;
            Point p = e.Location;
            _lastMouse = p;
            if (_panning) { PanMove(p); return; }
            if (_mode == DragMode.RowResize) { RowResizeMove(p); return; }
            if (_trDrag != null) { TransitionMouseMove(p); return; }   // G53: geçiş süresi sürükleniyor
            if (_dragStarted || _mode == DragMode.Seek) { if (_mode != DragMode.None) EnsureAutoScrollTimer(); }

            switch (_mode)
            {
                case DragMode.Seek:
                    SeekTo(MsAtX(p.X));
                    return;

                case DragMode.Move:
                case DragMode.ResizeLeft:
                case DragMode.ResizeRight:
                    if (!_dragStarted && Math.Abs(p.X - _downPt.X) < DragThreshold && Math.Abs(p.Y - _downPt.Y) < DragThreshold) return;
                    _dragStarted = true;
                    UpdateDragGhost(p);
                    InvalidateDrag();
                    return;

                case DragMode.Marquee:
                    if (!_dragStarted && Math.Abs(p.X - _downPt.X) < DragThreshold && Math.Abs(p.Y - _downPt.Y) < DragThreshold) return;
                    _dragStarted = true;
                    _marqueeTo = p;
                    InvalidateDrag();
                    return;

                case DragMode.Diamond:
                    if (!_dragStarted && Math.Abs(p.X - _downPt.X) < DragThreshold) return;
                    _dragStarted = true;
                    UpdateDiamondDrag(p);
                    InvalidateDrag();
                    return;

                case DragMode.HeaderPress:
                    if (!_dragStarted && Math.Abs(p.Y - _downPt.Y) < DragThreshold * 2) return;
                    if (_headerPart == HeaderPart.Body)
                    {
                        _dragStarted = true;
                        _mode = DragMode.TrackReorder;
                        UpdateReorder(p);
                        Invalidate();
                    }
                    return;

                case DragMode.TrackReorder:
                    UpdateReorder(p);
                    InvalidateDrag();
                    return;
            }

            if (_mode == DragMode.None && TransitionHover(p)) return;   // G53
            UpdateHover(p);
        }

        private void UpdateHover(Point p)
        {
            Cursor cursor = Cursors.Default;
            string tip = "";
            string hover = null;
            int edge = 0;
            DiamondRef dm = DiamondAt(p);
            if (RowEdgeKindAt(p) != null)
            {
                cursor = Cursors.SizeNS;
                tip = "İz yüksekliği: sürükleyin; çift tık = varsayılan (28–120 px)";
            }
            else if (dm != null)
            {
                cursor = Cursors.Hand;
                tip = DescribeDiamond(dm);
            }
            else if (p.X >= ContentLeft && p.Y >= HeaderHeight)
            {
                ItemInfo it = ItemAt(p);
                if (it != null)
                {
                    hover = it.Id;
                    edge = EdgeAt(it, p);
                    if (edge != 0) cursor = Cursors.SizeWE;
                    tip = DescribeItem(it);
                }
            }
            else if (p.X < ContentLeft && p.Y >= HeaderHeight)
            {
                RowInfo row = RowAtY(p.Y);
                if (row != null && !row.IsCamera)
                {
                    HeaderPart part = HeaderPartAt(row, p);
                    if (part != HeaderPart.Body) { cursor = Cursors.Hand; tip = part == HeaderPart.Mute ? "Bu izin sesini kapat/aç" : part == HeaderPart.Solo ? "Yalnız bu izi dinle"
                        : part == HeaderPart.Lock ? (row.Track.Locked ? "Kilidi aç" : "Kilitle: öğeler seçilir ama taşınamaz, kırpılamaz, silinemez, bölünemez")
                        : part == HeaderPart.Hide ? (row.Track.Hidden ? "İzi göster" : "Gizle: iz önizlemede ve dışa aktarmada çizilmez") : "Boş izi sil"; }
                    else tip = TrackTip(row.Track);
                }
            }
            Cursor = cursor;
            if (hover != _hoverId || edge != _hoverEdge)
            {
                _hoverId = hover;
                _hoverEdge = edge;
                Invalidate();
            }
            SetHoverTip(tip);
        }

        // ---------------------------------------------------------------- Hayalet hesapları

        private void UpdateDragGhost(Point p)
        {
            long dxMs = (long)Math.Round((p.X - _downPt.X) * 1000.0 / _pps);
            if (_mode == DragMode.Move) UpdateMoveGhost(p, dxMs);
            else UpdateResizeGhost(dxMs);
        }

        /// <summary>Taşınan kümeyi kurar: sürüklenen öğe seçimdeyse bütün seçim, değilse yalnız o; her öğenin kombo arkadaşları da gelir.</summary>
        private List<ItemInfo> BuildMoveSet(ItemInfo primary)
        {
            var ids = new List<string>();
            if (IsSelected(primary.Id)) ids.AddRange(_selected); else ids.Add(primary.Id);
            ProjectDocument doc = _session.Document;
            foreach (string id in ids.ToList())
            {
                ItemGroup g = doc.GroupOf(id);
                if (g != null) foreach (string m in g.Items) if (!ids.Contains(m)) ids.Add(m);
            }
            var set = new List<ItemInfo>();
            foreach (string id in ids)
            {
                ItemInfo it = FindInfo(id);
                if (it != null) set.Add(it);
            }
            return set;
        }

        private void UpdateMoveGhost(Point p, long dxMs)
        {
            if (_moveSet == null) _moveSet = BuildMoveSet(_dragInfo);
            ItemInfo primary = _dragInfo;
            var ids = new HashSet<string>(_moveSet.Select(m => m.Id));
            bool single = _moveSet.Count == 1;

            long guide;
            long start = Math.Max(0, primary.Start + dxMs);
            start = Snap(start, primary.Length, true, true, ids, out guide);
            if (single && primary.Kind == ItemKind.Effect) start = ClampStart(start);
            long delta = start - primary.Start;
            delta = Math.Max(delta, -_moveSet.Min(m => m.Start));   // hiçbiri 0'ın soluna çıkmasın
            _guideMs = guide;

            // tek klip/yazı: aynı türdeki başka ize geçebilir; başka türe bırakmak yasak
            RowInfo targetRow = RowOf(primary.Track);
            int lane = primary.Lane;
            Cursor = Cursors.Default;
            _forbiddenDrop = false;
            _forbiddenText = null;
            if (single)
            {
                RowInfo hovered = RowAtY(p.Y);
                if (primary.Kind == ItemKind.Effect)
                {
                    int count = Math.Max(1, primary.Track.Items.Count);
                    lane = Math.Max(0, Math.Min(count - 1, (int)Math.Floor((p.Y - AbsY(targetRow.Top)) / (double)LaneHeight)));
                }
                else if (hovered != null && !hovered.IsCamera && !ReferenceEquals(hovered.Track, primary.Track))
                {
                    if (hovered.Track.Kind == primary.TrackKind) targetRow = hovered;
                    else
                    {
                        // örn. ses klibini video izine bırakmak: dönüşüm/efekt bilgisi kaybolur → yasak (imleç "yasak", hayalet kırmızı, bırakınca değişmez)
                        Cursor = Cursors.No;
                        _forbiddenDrop = true;
                        _forbiddenText = primary.Id + " bir " + KindWord(primary) + ": '" + hovered.Track.Id + "' (" + hovered.Track.Kind + ") izine konamaz. Aynı türde bir izin üstüne bırakın: " + primary.TrackKind + " izleri.";
                    }
                }
            }

            _ghosts.Clear();
            foreach (ItemInfo m in _moveSet)
            {
                RowInfo row = single ? targetRow : RowOf(m.Track);
                var gh = new GhostItem { Info = m, Row = row, Kind = m.Kind, Lane = single && m.Kind == ItemKind.Effect ? lane : m.Lane, Start = m.Start + delta, Length = m.Length };
                if (m.Kind != ItemKind.Effect && row != null && row.Track != null)
                    gh.Ok = FreeOf(row.Track, gh.Start, gh.Length, ids) && !_forbiddenDrop;
                _ghosts.Add(gh);
            }

            // binme: ipucunda "en yakın boş yer" önerisi (tek öğede bırakınca oraya oturur; Shift basılıysa oturmaz, motor reddeder)
            Point at = PointToClient(Cursor.Position);
            if (_forbiddenDrop) _tip.Show(_forbiddenText, this, at.X + UiTheme.Gap, at.Y + UiTheme.Gap * 2, 2500);
            else if (single && !_ghosts[0].Ok && _ghosts[0].Row != null && _ghosts[0].Row.Track != null)
            {
                long free = Timeline.NearestFreeStart(_ghosts[0].Row.Track, _ghosts[0].Start, primary.Length, primary.Id);
                _tip.Show("Üst üste biniyor. Bırakırsanız en yakın boş yere oturur: " + (free / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " sn (Shift basılıysa reddedilir).",
                    this, at.X + UiTheme.Gap, at.Y + UiTheme.Gap * 2, 2500);
            }
            else if (!single && _ghosts.Any(x => !x.Ok))
                _tip.Show("Seçili öğeler burada birlikte sığmıyor (üst üste biniyor): boş bir yere bırakın.", this, at.X + UiTheme.Gap, at.Y + UiTheme.Gap * 2, 2500);
            else _tip.Hide(this);
        }

        private static string KindWord(ItemInfo it)
        {
            return it.Kind == ItemKind.AudioClip ? "ses klibi" : it.Kind == ItemKind.Text ? "yazı" : it.Kind == ItemKind.ImageClip ? "görüntü klibi" : "video klibi";
        }

        /// <summary>[start, start+len) aralığı izde (taşınanlar hariç) boş mu?</summary>
        private static bool FreeOf(Track t, long start, long len, ICollection<string> ignore)
        {
            foreach (ClipItem c in t.Clips)
                if (!ignore.Contains(c.Id) && start < Timeline.ClipEndMs(c) && c.StartMs < start + len) return false;
            foreach (TextItem x in t.Texts)
                if (!ignore.Contains(x.Id) && start < x.StartMs + x.DurationMs && x.StartMs < start + len) return false;
            return true;
        }

        private long ClampStart(long start)
        {
            start = Math.Max(0, start);
            if (_session.Document.Media != null) start = Math.Min(start, Math.Max(0, _session.Document.Media.DurationMs - 1));
            return start;
        }

        // ---- kırpma (kenar tutamakları)

        /// <summary>Kırpma kenarının sürüklemesini kare ızgarasına oturtur: 1 kare sürüklemek kaynakta tam 1 kare (33/34 ms @30 fps).</summary>
        private long QuantizeToFrames(long deltaMs)
        {
            FrameRate fps;
            if (!FrameRate.TryParse(_session.Document.Fps, out fps) || !fps.IsValid) return deltaMs;
            double frameMs = 1000.0 * fps.Den / fps.Num;
            double frames = Math.Round(deltaMs / frameMs);
            return (long)Math.Round(frames * frameMs);
        }

        private long MinLengthOf(ItemInfo it)
        {
            if (it.Kind == ItemKind.Effect) return Math.Max(1, _origEnvelope.AttackMs + _origEnvelope.DecayMs);
            return FrameMs;   // en kısa öğe 1 kare
        }

        /// <summary>Aynı izdeki öteki öğeler (kendisi hariç) arasında sol komşunun bitişi (yoksa 0).</summary>
        private long PreviousEnd(ItemInfo it)
        {
            long end = 0;
            foreach (ClipItem c in it.Track.Clips) if (c.Id != it.Id && Timeline.ClipEndMs(c) <= it.Start) end = Math.Max(end, Timeline.ClipEndMs(c));
            foreach (TextItem x in it.Track.Texts) if (x.Id != it.Id && x.StartMs + x.DurationMs <= it.Start) end = Math.Max(end, x.StartMs + x.DurationMs);
            return end;
        }

        /// <summary>Sağ komşunun başlangıcı (yoksa long.MaxValue).</summary>
        private long NextStart(ItemInfo it)
        {
            long next = long.MaxValue;
            foreach (ClipItem c in it.Track.Clips) if (c.Id != it.Id && c.StartMs >= it.End) next = Math.Min(next, c.StartMs);
            foreach (TextItem x in it.Track.Texts) if (x.Id != it.Id && x.StartMs >= it.End) next = Math.Min(next, x.StartMs);
            return next;
        }

        /// <summary>Kırpılan kenarın gidebileceği en sol (başlangıç) an: önceki komşu, 0 ve kaynağın başı.</summary>
        private long LeftLimit(ItemInfo it)
        {
            long limit = PreviousEnd(it);
            if (it.Kind == ItemKind.VideoClip || it.Kind == ItemKind.AudioClip)
            {
                double room = it.Clip.InMs;   // kaynağın başından öteye uzatılamaz
                MediaRef source = it.Clip.Reverse ? _session.Document.FindMedia(it.Clip.Media) : null;
                if (source != null) room = Math.Max(0, source.DurationMs - it.Clip.OutMs);   // G68: ters klibin başı kaynağın SONUdur
                limit = Math.Max(limit, it.Start - (long)Math.Floor(room / it.Clip.Speed));
            }
            if (it.Kind == ItemKind.Effect) limit = 0;
            return Math.Max(0, limit);
        }

        /// <summary>Kırpılan kenarın gidebileceği en sağ (bitiş) an: sonraki komşu ve kaynağın sonu.</summary>
        private long RightLimit(ItemInfo it)
        {
            if (it.Kind == ItemKind.Effect) return it.Start + MaxEnvelopeTotalMs;
            long limit = NextStart(it);
            if (it.Kind == ItemKind.VideoClip || it.Kind == ItemKind.AudioClip)
            {
                MediaRef media = _session.Document.FindMedia(it.Clip.Media);
                if (media != null)
                {
                    List<Keyframe> keys;
                    it.Clip.Animations.TryGetValue("speed", out keys);
                    // G68: ters klibin sonu kaynağın başına doğru uzar
                    double t = Animatable.SolveTime(it.Clip.Speed, keys, it.Clip.Reverse ? Math.Max(1, it.Clip.OutMs) : Math.Max(1, media.DurationMs - it.Clip.InMs));
                    limit = Math.Min(limit, it.Start + (long)Math.Floor(t + 1e-6));
                }
            }
            return limit;
        }

        private void UpdateResizeGhost(long dxMs)
        {
            ItemInfo it = _dragInfo;
            bool left = _mode == DragMode.ResizeLeft;
            if (it.Kind != ItemKind.Effect) dxMs = QuantizeToFrames(dxMs);
            var ids = new HashSet<string> { it.Id };
            long guide;
            long minLen = MinLengthOf(it);
            long newStart = it.Start, newLen = it.Length;
            string note = null;

            if (left)
            {
                long edge = SnapEdge(it.Start + dxMs, ids, out guide);
                long lo = LeftLimit(it), hi = it.End - minLen;
                if (edge < lo) { edge = lo; guide = -1; note = it.Kind == ItemKind.VideoClip || it.Kind == ItemKind.AudioClip ? "Kaynağın başı (ya da önceki öğe)" : "Önceki öğe / başlangıç"; }
                if (edge > hi) { edge = hi; guide = -1; note = "En kısa: 1 kare"; }
                newStart = edge;
                newLen = it.End - edge;
            }
            else
            {
                long edge = SnapEdge(it.End + dxMs, ids, out guide);
                long lo = it.Start + minLen, hi = RightLimit(it);
                if (edge > hi) { edge = hi; guide = -1; note = it.Kind == ItemKind.VideoClip || it.Kind == ItemKind.AudioClip ? "Kaynağın sonu (ya da sonraki öğe)" : "Sonraki öğe"; }
                if (edge < lo) { edge = lo; guide = -1; note = it.Kind == ItemKind.Effect ? "En kısa: yükseliş + sönüm" : "En kısa: 1 kare"; }
                newLen = edge - it.Start;
            }
            _guideMs = guide;
            _ghosts.Clear();
            _ghosts.Add(new GhostItem { Info = it, Row = RowOf(it.Track), Kind = it.Kind, Lane = it.Lane, Start = newStart, Length = newLen });
            Point at = PointToClient(Cursor.Position);
            string tip = "Süre: " + (newLen / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " sn" + (note != null ? "\n" + note : "");
            _tip.Show(tip, this, at.X + UiTheme.Gap, at.Y + UiTheme.Gap * 2, 1500);
        }

        // ---- keyframe elması sürükleme

        private void UpdateDiamondDrag(Point p)
        {
            long delta = (long)Math.Round((p.X - _downPt.X) * 1000.0 / _pps);
            long minT = _selectedDiamonds.Count == 0 ? 0 : _selectedDiamonds.Min(d => d.TMs);
            _diamondDeltaMs = Math.Max(delta, -minT);   // anahtar öğenin başından önceye gidemez (tMs ≥ 0)
            Point at = PointToClient(Cursor.Position);
            _tip.Show("Anahtar " + (_diamondDeltaMs >= 0 ? "+" : "") + (_diamondDeltaMs / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " sn", this, at.X + UiTheme.Gap, at.Y + UiTheme.Gap * 2, 1500);
        }

        // ---- iz sıralama

        private void HeaderMouseDown(Point p)
        {
            RowInfo row = RowAtY(p.Y);
            if (row == null || row.IsCamera) return;
            _headerTrack = row.Track;
            _headerPart = HeaderPartAt(row, p);
            _downPt = p;
            _dragStarted = false;
            _mode = DragMode.HeaderPress;
        }

        /// <summary>
        /// İz başlığı sürüklenirken bırakma yerini hesaplar. Ses izleri yalnız ses bölümünde, öteki izler yalnız kendi bölümünde taşınır
        /// (ekran sırası ile belge sırası farklı: görüntü izlerinde listenin sonu üstte, ses izlerinde listenin sonu en altta).
        /// _reorderDocIndex = izin YENİ belge sırası (moveTrack index).
        /// </summary>
        private void UpdateReorder(Point p)
        {
            if (_rows.Count == 0 || _headerTrack == null) return;
            bool audio = _headerTrack.Kind == ProjectDocument.AudioKind;
            var section = _rows.Where(r => !r.IsCamera && (r.Track.Kind == ProjectDocument.AudioKind) == audio).ToList();   // ekran sırası
            if (section.Count == 0) return;
            int movedDisplay = section.FindIndex(r => ReferenceEquals(r.Track, _headerTrack));
            // imleç hangi satırın üst/alt yarısında: bırakma boşluğu (slot) 0..N
            int slot = section.Count;
            for (int i = 0; i < section.Count; i++)
            {
                int top = AbsY(section[i].Top);
                if (p.Y < top + section[i].Height / 2) { slot = i; break; }
            }
            int newDisplay = slot > movedDisplay ? slot - 1 : slot;

            ProjectDocument doc = _session.Document;
            var others = section.Select(r => r.Track).Where(t => !ReferenceEquals(t, _headerTrack)).ToList();   // ekran sırası, izsiz
            var rest = doc.Tracks.Where(t => !ReferenceEquals(t, _headerTrack)).ToList();                       // belge sırası, izsiz
            int idx;
            if (others.Count == 0 || newDisplay == movedDisplay) idx = doc.Tracks.IndexOf(_headerTrack);   // bölümdeki sıra değişmiyor: belgede de oynamasın
            else if (audio) idx = newDisplay < others.Count ? rest.IndexOf(others[newDisplay]) : rest.IndexOf(others[others.Count - 1]) + 1;
            else idx = newDisplay < others.Count ? rest.IndexOf(others[newDisplay]) + 1 : rest.IndexOf(others[others.Count - 1]);
            _reorderDocIndex = idx;
            _reorderLineY = slot >= section.Count ? AbsY(section[section.Count - 1].Bottom) : AbsY(section[slot].Top);
        }

        // ---------------------------------------------------------------- Fare bırakıldı

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_session == null) return;
            if (e.Button == MouseButtons.Middle && _panning) { EndPan(); return; }
            if (_mode == DragMode.RowResize && e.Button == MouseButtons.Left) { EndRowResize(); return; }
            if (_trDrag != null && e.Button == MouseButtons.Left) { TransitionMouseUp(); return; }   // G53
            if (e.Button == MouseButtons.Right && _trPressId != null && TransitionRightUp(e.Location)) return;   // G53

            if (e.Button == MouseButtons.Right)
            {
                DiamondRef onDiamond = DiamondAt(e.Location);   // G71: elmasın kendi menüsü (eğri)
                if (onDiamond != null) { ShowDiamondMenu(onDiamond, e.Location); return; }
                if (e.Location.X < ContentLeft && e.Location.Y >= HeaderHeight) { ShowHeaderMenu(e.Location); return; }
                ItemInfo rid = ItemAt(e.Location);
                if (rid != null) ShowItemMenu(rid.Id, e.Location);
                else if (e.Location.X >= ContentLeft && e.Location.Y >= HeaderHeight) ShowEmptyMenu(e.Location);
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            DragMode mode = _mode;
            bool started = _dragStarted;
            ItemInfo info = _dragInfo;
            List<GhostItem> ghosts = _ghosts.ToList();
            List<ItemInfo> moveSet = _moveSet;
            long diamondDelta = _diamondDeltaMs;
            DiamondRef pressed = _pressedDiamond;
            Track headerTrack = _headerTrack;
            HeaderPart headerPart = _headerPart;
            int reorderIndex = _reorderDocIndex;
            bool reduce = _reduceOnClick;
            bool forbidden = _forbiddenDrop;
            string forbiddenText = _forbiddenText;
            Rectangle marquee = MarqueeRect();
            List<string> marqueeBase = _marqueeBase;
            // sürükleme durumu önce temizlenir: komut Changed tetikler, bileşen yeniden çizerken eski hayalet kalmasın
            _mode = DragMode.None;
            _dragStarted = false;
            _dragId = null;
            _dragInfo = null;
            _moveSet = null;
            _ghosts.Clear();
            _guideMs = -1;
            _diamondDeltaMs = 0;
            _reorderLineY = -1;
            _reorderDocIndex = -1;
            _headerTrack = null;
            _reduceOnClick = false;
            _forbiddenDrop = false;
            _forbiddenText = null;
            _pressedDiamond = null;
            _lastDirty = Rectangle.Empty;
            Cursor = Cursors.Default;
            _tip.Hide(this);

            switch (mode)
            {
                case DragMode.Marquee:
                    if (!started)
                    {
                        // sürüklenmedi = tıklama: kafa oraya
                        if (!Ctrl) SeekTo(MsAtX(e.X));
                        Invalidate();
                        return;
                    }
                    FinishMarquee(marquee, marqueeBase);
                    return;

                case DragMode.Diamond:
                    if (!started) { ClickDiamond(pressed); return; }
                    if (Shift) CommitDiamondPathMove(diamondDelta, e.Location);   // G71: Shift = yalnız tek alan (Alt = yakalama kapalı, anlamı değişmez)
                    else CommitDiamondMove(diamondDelta);
                    return;

                case DragMode.HeaderPress:
                    if (headerTrack != null) HeaderClick(headerTrack, headerPart, e.Location);
                    Invalidate();
                    return;

                case DragMode.TrackReorder:
                    if (headerTrack != null && reorderIndex >= 0) CommitTrackMove(headerTrack, reorderIndex);
                    Invalidate();
                    return;

                case DragMode.Move:
                case DragMode.ResizeLeft:
                case DragMode.ResizeRight:
                    if (!started || info == null || ghosts.Count == 0)
                    {
                        // sürüklenmedi = tıklama. Çoklu seçimdeki öğeye tıklandıysa yalnız o kalır; klip/yazıda kafa oraya gider
                        if (info != null)
                        {
                            if (reduce) SetSelection(new[] { info.Id });
                            if (info.Kind != ItemKind.Effect && !Ctrl) SeekTo(MsAtX(e.X));
                        }
                        Invalidate();
                        return;
                    }
                    if (mode == DragMode.Move && forbidden)
                    {
                        Report(forbiddenText, true);   // yasak bırakma: belge DEĞİŞMEZ
                        Invalidate();
                        return;
                    }
                    if (mode == DragMode.Move) CommitMove(info, moveSet, ghosts);
                    else CommitResize(info, ghosts[0], mode == DragMode.ResizeLeft);
                    return;
            }
            Invalidate();
        }

        private void FinishMarquee(Rectangle marquee, List<string> baseIds)
        {
            EnsureLayout();
            var hits = new List<string>(baseIds);
            foreach (ItemInfo it in AllInfos())
            {
                RowInfo row = RowOf(it.Track);
                if (row == null) continue;
                if (HitRect(it, row).IntersectsWith(marquee) && !hits.Contains(it.Id)) hits.Add(it.Id);
            }
            SetSelection(hits);
            Invalidate();
        }

        // ---------------------------------------------------------------- G71: elmas eğrisi ve tek alan taşıma

        public const string CurveMenuText = "Eğri";
        public const string CurveGalleryText = "Galeriden seç…";

        /// <summary>Açık eğri galerisi (elmas menüsünden; yoksa null).</summary>
        public MyProject.UI.Controls.EasingPopup OpenCurvePopup { get; private set; }

        /// <summary>Elmasa sağ tık menüsü (test de madde listesini okur; gösterilmez). Elmas = o andaki bütün alanların anahtarı.</summary>
        public ContextMenuStrip BuildDiamondMenu(string ownerId, long tMs)
        {
            ContextMenuStrip menu = NewMenu();
            IAnimatable owner = _session != null ? _session.Document.FindAnimatable(ownerId) : null;
            var keys = owner == null ? new List<KeyValuePair<string, Keyframe>>() : KeysAt(owner, tMs);
            if (keys.Count == 0) return menu;
            // Başlık satırı: hangi an, hangi alanlar (tıklanmaz)
            menu.Items.Add(new ToolStripMenuItem("Anahtar " + (tMs / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " sn · " + string.Join(", ", keys.Select(k => PathLabel(k.Key)))) { Enabled = false });
            // Bütün alanlar aynı eğrideyse o eğri ✓ ile işaretlenir
            string current = keys.All(k => k.Value.Ease == keys[0].Value.Ease) ? keys[0].Value.Ease : null;
            var curve = new ToolStripMenuItem(CurveMenuText + (current != null ? " (" + current + ")" : ""));
            curve.ToolTipText = "Bu anahtardan SONRAKİ anahtara kadar değerin nasıl ilerleyeceği. Değerler değişmez.";
            // listCurves kataloğu: klasikler doğrudan, her aile (sine, quad, cubic…) kendi alt menüsünde
            var families = new Dictionary<string, ToolStripMenuItem>(StringComparer.Ordinal);
            foreach (EasingInfo info in Easing.Catalog)
            {
                ToolStripItemCollection target = curve.DropDownItems;
                if (info.Family != "classic")
                {
                    ToolStripMenuItem family;
                    if (!families.TryGetValue(info.Family, out family))
                    {
                        if (families.Count == 0) curve.DropDownItems.Add(new ToolStripSeparator());
                        family = new ToolStripMenuItem(info.Family);
                        families[info.Family] = family;
                        curve.DropDownItems.Add(family);
                    }
                    target = family.DropDownItems;
                }
                string name = info.Name;
                ToolStripMenuItem item = Item(target, name == current ? name + " ✓" : name, null, () => SetDiamondEase(ownerId, tMs, name));
                item.Tag = name;
                item.ToolTipText = info.Description;
            }
            curve.DropDownItems.Add(new ToolStripSeparator());
            Item(curve.DropDownItems, CurveGalleryText, null, () => ShowDiamondGallery(ownerId, tMs, current ?? keys[0].Value.Ease));
            menu.Items.Add(curve);
            return menu;
        }

        private void ShowDiamondMenu(DiamondRef d, Point at)
        {
            if (!_selectedDiamonds.Contains(d)) { _selectedDiamonds.Clear(); _selectedDiamonds.Add(d); Invalidate(); }
            ShowMenu(BuildDiamondMenu(d.OwnerId, d.TMs), at);
        }

        private void ShowDiamondGallery(string ownerId, long tMs, string current)
        {
            MyProject.UI.Controls.EasingPopup popup = MyProject.UI.Controls.EasingPopup.Open(this, current, (s, e) => { if (e.Final) SetDiamondEase(ownerId, tMs, e.Name); });
            OpenCurvePopup = popup;
            popup.FormClosed += (s, e) => { if (OpenCurvePopup == popup) OpenCurvePopup = null; };
        }

        private static List<KeyValuePair<string, Keyframe>> KeysAt(IAnimatable owner, long tMs)
        {
            var list = new List<KeyValuePair<string, Keyframe>>();
            foreach (KeyValuePair<string, List<Keyframe>> kv in owner.Animations.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                Keyframe k = kv.Value.FirstOrDefault(x => x.TMs == tMs);
                if (k != null) list.Add(new KeyValuePair<string, Keyframe>(kv.Key, k));
            }
            return list;
        }

        /// <summary>Elmasın eğrisini değiştirir: o andaki her alan için setKeyframe (AYNI değer, yeni eğri). Tek geri al adımı.</summary>
        public bool SetDiamondEase(string ownerId, long tMs, string ease)
        {
            IAnimatable owner = _session != null ? _session.Document.FindAnimatable(ownerId) : null;
            if (owner == null) return false;
            var cmds = new JArray();
            foreach (KeyValuePair<string, Keyframe> kv in KeysAt(owner, tMs))
                cmds.Add(Cmd("setKeyframe", new JObject { ["id"] = ownerId, ["path"] = kv.Key, ["tMs"] = tMs, ["v"] = kv.Value.V, ["ease"] = ease }));
            if (cmds.Count == 0) return false;
            return SendBatch(cmds, "Anahtarın eğrisi: " + ease + " (sonraki anahtara kadar).");
        }

        /// <summary>
        /// G71: Shift + sürükle. Zaman çizgisinde bir elmas o andaki BÜTÜN alanlardır; Shift ile yalnız biri taşınır. Elmasta tek alan varsa doğrudan,
        /// birden çok alan varsa bırakılan yerde "yalnız hangisi?" menüsü açılır (menü kapatılırsa hiçbir şey olmaz).
        /// </summary>
        private void CommitDiamondPathMove(long deltaMs, Point at)
        {
            if (deltaMs == 0) { Invalidate(); return; }
            var diamonds = _selectedDiamonds.ToList();
            var paths = new List<string>();
            foreach (DiamondRef d in diamonds)
            {
                IAnimatable o = _session.Document.FindAnimatable(d.OwnerId);
                if (o != null) paths.AddRange(KeysAt(o, d.TMs).Select(k => k.Key));
            }
            paths = paths.Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            Invalidate();
            if (paths.Count == 0) return;
            if (paths.Count == 1) { MoveDiamondPath(diamonds, paths[0], deltaMs); return; }
            ShowAfterAlt(() => ShowPathMenu(diamonds, paths, deltaMs, at));
        }

        private void ShowPathMenu(List<DiamondRef> diamonds, List<string> paths, long deltaMs, Point at)
        {
            ContextMenuStrip menu = NewMenu();
            menu.Items.Add(new ToolStripMenuItem("Yalnız hangi alan taşınsın?") { Enabled = false });
            foreach (string path in paths)
            {
                string p = path;
                Item(menu.Items, PathLabel(p) + "  (" + p + ")", null, () => MoveDiamondPath(diamonds, p, deltaMs)).Tag = p;
            }
            ShowMenu(menu, at);
        }

        private System.Windows.Forms.Timer _altWait;

        /// <summary>
        /// Menü hemen açılır. Tek istisna Alt+Shift (yakalama kapalı + tek alan): açık menü Alt bırakılınca kapanır (Windows menü davranışı),
        /// bu yüzden Alt hâlâ basılıysa menü, tuş bırakıldıktan SONRA açılır.
        /// </summary>
        private void ShowAfterAlt(Action show)
        {
            if (_altWait != null) { _altWait.Dispose(); _altWait = null; }
            if (!Alt) { show(); return; }
            Report("Hangi alanın taşınacağını seçmek için Alt tuşunu bırakın.", false);
            var timer = new System.Windows.Forms.Timer { Interval = 30 };
            _altWait = timer;
            timer.Tick += (s, e) =>
            {
                if (Alt) return;
                timer.Dispose();
                if (_altWait == timer) _altWait = null;
                if (!IsDisposed) BeginInvoke(show);
            };
            timer.Start();
        }

        /// <summary>Alt bırakılınca pencerenin sistem menüsü devreye girmesin (Alt+Shift sonrası açılacak alan menüsünü kapatırdı).</summary>
        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Menu) e.Handled = true;
            base.OnKeyUp(e);
        }

        private void MoveDiamondPath(List<DiamondRef> diamonds, string path, long deltaMs)
        {
            var ordered = deltaMs > 0 ? diamonds.OrderByDescending(d => d.TMs).ToList() : diamonds.OrderBy(d => d.TMs).ToList();
            var cmds = new JArray();
            var moved = new List<DiamondRef>();
            foreach (DiamondRef d in ordered)
            {
                IAnimatable o = _session.Document.FindAnimatable(d.OwnerId);
                if (o == null || KeysAt(o, d.TMs).All(k => k.Key != path)) continue;
                cmds.Add(Cmd("moveKeyframe", new JObject { ["id"] = d.OwnerId, ["path"] = path, ["fromMs"] = d.TMs, ["toMs"] = d.TMs + deltaMs }));
                moved.Add(new DiamondRef { OwnerId = d.OwnerId, TMs = d.TMs + deltaMs });
            }
            if (cmds.Count == 0) return;
            if (!SendBatch(cmds, "Yalnız " + PathLabel(path) + " anahtarı " + (deltaMs > 0 ? "+" : "") + (deltaMs / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " sn kaydırıldı.")) return;
            _selectedDiamonds.Clear();
            _selectedDiamonds.AddRange(moved);
            Invalidate();
        }

        /// <summary>Alan yolunun okunur adı (menülerde); bilinmeyen yol olduğu gibi.</summary>
        private static string PathLabel(string path)
        {
            switch (path)
            {
                case "transform.x": return "Konum X";
                case "transform.y": return "Konum Y";
                case "transform.scale": return "Ölçek";
                case "transform.rotationDeg": return "Dönme";
                case "transform.opacity": return "Opaklık";
                case "transform.crop.l": return "Kırp sol";
                case "transform.crop.t": return "Kırp üst";
                case "transform.crop.r": return "Kırp sağ";
                case "transform.crop.b": return "Kırp alt";
                case "mask.x": return "Maske X";
                case "mask.y": return "Maske Y";
                case "mask.w": return "Maske genişlik";
                case "mask.h": return "Maske yükseklik";
                case "mask.feather": return "Maske yumuşaklığı";
                case "volume": return "Ses";
                case "speed": return "Hız";
                case "intensity": return "Güç";
                case "mix": return "Görünürlük";
                case "x": return "Kamera X";
                case "y": return "Kamera Y";
                case "zoom": return "Yakınlaştırma";
                case "rotationDeg": return "Kamera dönmesi";
                case "shake.amp": return "Sarsıntı genliği";
                case "shake.freq": return "Sarsıntı sıklığı";
                default: return path.StartsWith("params.", StringComparison.Ordinal) ? path.Substring(7) : path;
            }
        }

        private void ClickDiamond(DiamondRef d)
        {
            if (d == null) return;
            if (!Ctrl)
            {
                _selectedDiamonds.Clear();
                _selectedDiamonds.Add(d);
            }
            SeekTo(OriginOfAnim(_session.Document, d.OwnerId) + d.TMs);   // tıkla = oynatma kafası o anahtara
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_mode == DragMode.None)
            {
                SetHoverTip("");
                if (_hoverId != null) { _hoverId = null; _hoverEdge = 0; Invalidate(); }
            }
        }

        private void SeekTo(long ms)
        {
            if (_seekMs == null) return;
            _seekMs(Math.Max(0, ms));
            // Kafa zamanlayıcıyı beklemeden hemen fareye gelsin (istenen konum anında bilinir)
            OnPlayheadTick();
        }

        private void SetHoverTip(string text)
        {
            if (text == _lastTip) return;
            _lastTip = text;
            _tip.SetToolTip(this, text);
        }

        private string DescribeItem(ItemInfo it)
        {
            string s = (it.Start / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + "–" + (it.End / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " sn";
            if (it.Effect != null)
            {
                EffectDescriptor d = _effects != null ? _effects.Resolve(it.Effect.Effect) : null;
                string name = d != null ? d.Meta.Name : it.Effect.Effect;
                return it.Id + " · " + name + " · " + s + "\nSatır sırası = efekt zinciri: üstteki önce uygulanır.";
            }
            if (it.Text != null) return it.Id + " · yazı · " + s;
            if (it.Clip.Generator != null) return GeneratorTipText(it.Clip, s);   // G59
            MediaRef m = _session.Document.FindMedia(it.Clip.Media);
            string src = it.Clip.IsImage ? "" : "\nKaynak: " + (it.Clip.InMs / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + "–" + (it.Clip.OutMs / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " sn";
            if (it.Clip.Reverse) src += " (ters oynar)";
            if (it.Clip.FreezeAtMs.HasValue) src = "\nDonmuş kare: kaynağın " + (it.Clip.FreezeAtMs.Value / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " sn anı";   // G68
            return it.Id + " · " + (m != null ? System.IO.Path.GetFileName(m.Path ?? "") : "?") + " · " + s + src
                + "\nKenarlardan sürükleyerek kırpın, S ile kafadan bölün.";
        }
    }
}
