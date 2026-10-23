using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Controls;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Katmanlı zaman çizgisi: cetvel, işaret satırı, efekt satırları (belgedeki sıra = satır sırası = efekt zincirinin sırası),
    /// video izi ve oynatma kafası. İŞ MANTIĞI YOK: belgeyi yalnız okur ve çizer; her fare eylemi TEK EditorSession komutuna
    /// (ya da tek Batch'e) dönüşür. Sürükleme sırasında komut gönderilmez, yalnız hayalet çubuk çizilir; fare bırakılınca gönderilir.
    ///
    /// Zaman ↔ piksel: x = (ms − ScrollMs) · PixelsPerSecond / 1000. Tersi: ms = ScrollMs + x · 1000 / PixelsPerSecond.
    /// </summary>
    public class TimelineView : UserControl
    {
        public const double MinPixelsPerSecond = 10;
        public const double MaxPixelsPerSecond = 1000;
        public const double MinFitPixelsPerSecond = 40;
        private const double ZoomStep = 1.25;
        private const int HandleWidth = 6;      // çubuğun sağ kenarındaki uzatma tutamağı
        private const int SnapPixels = 8;       // yapışma mesafesi
        private const int DragThreshold = 3;    // bundan az oynarsa tıklama sayılır
        private const int MinBarWidth = 3;
        private const int MaxEnvelopeTotalMs = 60000;
        private const int PlayheadTimerMs = 150;        // kafa duruyorken
        private const int PlayheadActiveTimerMs = 33;   // kafa hareket ederken (oynatma/sürükleme): ~30 fps akıcı
        private const int PlayheadStillTicks = 4;       // bu kadar tık kıpırdamazsa yavaş zamanlayıcıya dön
        private const int MarkerHitPixels = 6;
        private static readonly long[] TickStepsMs = { 100, 500, 1000, 2000, 5000, 10000, 30000, 60000, 300000 };
        private const int MinTickPixels = 60;

        private enum DragMode { None, Seek, Move, Resize }

        private readonly HScrollBar _hbar = new HScrollBar();
        private readonly VScrollBar _vbar = new VScrollBar();
        private readonly Timer _timer = new Timer();
        private readonly ToolTip _tip = new ToolTip();

        private EditorSession _session;
        private IEffectSource _effects;
        private Func<long> _playheadMs;
        private Action<long> _seekMs;

        private double _pps = 100;
        private long _scrollMs;
        private int _scrollY;
        private bool _syncing;
        private string _selectedId;
        private long _lastPlayhead = -1;
        private int _stillTicks;
        private string _lastTip = "";

        // sürükleme durumu
        private DragMode _mode;
        private string _dragId;
        private Point _downPt;
        private bool _dragStarted;
        private long _origStart;
        private long _origTotal;
        private int _origAttack, _origDecay, _origLane;
        private string _origCurve;
        private long _ghostStart;
        private long _ghostTotal;
        private int _ghostLane;
        private long _guideMs = -1;

        // dışarıdan sürükleme
        private bool _dropActive;
        private long _dropMs;
        private int _dropLane;

        public TimelineView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            DoubleBuffered = true;
            TabStop = true;
            AllowDrop = true;
            MinimumSize = new Size(UiTheme.LabelWidth, UiTheme.RowHeight * 4);

            _hbar.Dock = DockStyle.Bottom;
            _hbar.TabStop = false;
            _hbar.ValueChanged += (s, e) => { if (!_syncing) { _scrollMs = _hbar.Value; Invalidate(); } };
            _vbar.Dock = DockStyle.Right;
            _vbar.TabStop = false;
            _vbar.Visible = false;
            _vbar.ValueChanged += (s, e) => { if (!_syncing) { _scrollY = _vbar.Value; Invalidate(); } };
            Controls.Add(_hbar);
            Controls.Add(_vbar);

            _timer.Interval = PlayheadTimerMs;
            _timer.Tick += (s, e) => OnPlayheadTick();
        }

        // ---------------------------------------------------------------- Genel API

        /// <summary>Metin, true = hata (EffectListView.StatusChanged ile aynı imza).</summary>
        public event Action<string, bool> StatusChanged;
        public event EventHandler SelectedItemChanged;
        /// <summary>Dışarıdan sürüklenen kütüphane öğesi bırakıldı (G10b dinler). Bileşen kendisi eklemez.</summary>
        public event EventHandler<TimelineDropEventArgs> DropRequested;

        public string SelectedItemId { get { return _selectedId; } }

        /// <summary>Video izinde gösterilecek ad (kullanıcının seçtiği dosya). Boşsa çalışma kopyasının dosya adı.</summary>
        public string MediaDisplayName
        {
            get { return _mediaDisplayName; }
            set
            {
                if (_mediaDisplayName == value) return;
                _mediaDisplayName = value;
                Invalidate();
            }
        }
        private string _mediaDisplayName;

        /// <summary>Tüm videoyu görünür alana sığdıracak ölçek: genişlik / süre, ama en az 40 px/sn (300 ms'lik efekt ≥ 12 px) ve 10..1000 aralığında.</summary>
        public static double FitPixelsPerSecond(int widthPx, long durationMs)
        {
            double fit = durationMs > 0 ? widthPx / (durationMs / 1000.0) : 100;
            return Math.Max(MinFitPixelsPerSecond, Math.Max(MinPixelsPerSecond, Math.Min(MaxPixelsPerSecond, fit)));
        }

        /// <summary>Ölçeği videonun tamamı görünsün diye ayarlar ve başa kaydırır (video açılınca çağrılır).</summary>
        public void FitToMedia()
        {
            if (_session == null || _session.Document.Media == null) return;
            PixelsPerSecond = FitPixelsPerSecond(CanvasWidth, _session.Document.Media.DurationMs);
            ScrollMs = 0;
        }

        public double PixelsPerSecond
        {
            get { return _pps; }
            set
            {
                double v = Math.Max(MinPixelsPerSecond, Math.Min(MaxPixelsPerSecond, value));
                if (v == _pps) return;
                _pps = v;
                SyncScrollBars();
                Invalidate();
            }
        }

        public long ScrollMs
        {
            get { return _scrollMs; }
            set
            {
                _scrollMs = Math.Max(0, value);
                SyncScrollBars();
                Invalidate();
            }
        }

        /// <summary>Cetvel + işaret satırının toplam yüksekliği (efekt satırları bunun altında başlar).</summary>
        public int HeaderHeight { get { return UiTheme.RowHeight * 2; } }
        public int LaneHeight { get { return UiTheme.RowHeight + UiTheme.Gap; } }
        public int LaneCount
        {
            get
            {
                Track t = _session != null ? _session.Document.EffectsTrack : null;
                return t != null ? t.Items.Count : 0;
            }
        }

        public void Attach(EditorSession session, IEffectSource effects, Func<long> playheadMs, Action<long> seekMs)
        {
            _session = session;
            _effects = effects;
            _playheadMs = playheadMs;
            _seekMs = seekMs;
            _lastPlayhead = PlayheadNow;
            if (!DesignMode) _timer.Start();
            RefreshFromDocument();
        }

        /// <summary>Session.Changed'de çağrılır. Seçim kimlikle korunur; sürüklenen öğe yok olduysa sürükleme iptal edilir.</summary>
        public void RefreshFromDocument()
        {
            if (_session == null) return;
            if (_selectedId != null && _session.Document.FindItem(_selectedId) == null) SetSelected(null);
            if (_mode != DragMode.None && _dragId != null && _session.Document.FindItem(_dragId) == null) CancelDrag();
            SyncScrollBars();
            Invalidate();
        }

        public void SelectById(string id)
        {
            if (id != null && (_session == null || _session.Document.FindItem(id) == null)) id = null;
            SetSelected(id);
            Invalidate();
        }

        /// <summary>Test için: çubuğun denetim koordinatlarındaki dikdörtgeni (satır görünür değilse bile hesaplanır). Yoksa Rectangle.Empty.</summary>
        public Rectangle GetItemBounds(string id)
        {
            int lane = LaneOf(id);
            if (lane < 0) return Rectangle.Empty;
            EffectItem item = _session.Document.FindItem(id);
            return BarRect(lane, item.StartMs, TotalOf(item));
        }

        public long MsAtX(int x) { return _scrollMs + (long)Math.Round(x * 1000.0 / _pps); }
        public int XAtMs(long ms) { return (int)Math.Round((ms - _scrollMs) * _pps / 1000.0); }

        public int LaneOf(string id)
        {
            Track t = _session != null ? _session.Document.EffectsTrack : null;
            if (t == null || id == null) return -1;
            for (int i = 0; i < t.Items.Count; i++) if (t.Items[i].Id == id) return i;
            return -1;
        }

        // ---------------------------------------------------------------- Menü eylemleri (herkese açık: test ve form kullanabilir)

        public bool DeleteItem(string id)
        {
            return Send("removeItem", new JObject { ["id"] = id }, id + " silindi.");
        }

        public bool MoveItemToPlayhead(string id)
        {
            return Send("setItem", new JObject { ["id"] = id, ["startMs"] = PlayheadNow }, id + " oynatma kafasına taşındı.");
        }

        /// <summary>Aynı alanlarla (AYNI tohum dahil) bitişinden başlayan kopya; zincirde özgünün hemen altına girer.</summary>
        public bool DuplicateItem(string id)
        {
            EffectItem item = _session.Document.FindItem(id);
            if (item == null) return false;
            var args = new JObject
            {
                ["effect"] = item.Effect,
                ["startMs"] = item.StartMs + TotalOf(item),
                ["params"] = (JObject)item.Params.DeepClone(),
                ["intensity"] = item.Intensity,
                ["mix"] = item.Mix,
                ["seed"] = item.Seed,
                ["index"] = LaneOf(id) + 1
            };
            if (item.Envelope != null) args["envelope"] = EnvelopeJson(item.Envelope.AttackMs, item.Envelope.HoldMs, item.Envelope.DecayMs, item.Envelope.Curve);
            if (!string.IsNullOrEmpty(item.Label)) args["label"] = item.Label;
            return Send("addEffect", args, id + " çoğaltıldı.");
        }

        public bool AddMarkerAtPlayhead()
        {
            return Send("addMarker", new JObject { ["atMs"] = PlayheadNow }, "İşaret eklendi.");
        }

        // ---------------------------------------------------------------- Geometri

        private int CanvasWidth { get { return ClientSize.Width - (_vbar.Visible ? _vbar.Width : 0); } }
        private int CanvasHeight { get { return ClientSize.Height - _hbar.Height; } }
        private int FooterTop { get { return CanvasHeight - UiTheme.RowHeight; } }
        private int LanesViewHeight { get { return Math.Max(0, FooterTop - HeaderHeight); } }
        private long PlayheadNow { get { return _playheadMs != null ? _playheadMs() : 0; } }
        private long VisibleMs { get { return (long)Math.Round(CanvasWidth * 1000.0 / _pps); } }

        /// <summary>Alt tuşu gibi değiştiriciler; test alt sınıfı gerçek klavye yerine değer verebilir.</summary>
        protected virtual Keys CurrentModifiers { get { return ModifierKeys; } }

        private static long TotalOf(EffectItem item)
        {
            return item.Envelope != null ? item.Envelope.TotalMs : 0;
        }

        private Rectangle BarRect(int lane, long startMs, long totalMs)
        {
            int x = XAtMs(startMs);
            int w = Math.Max(MinBarWidth, (int)Math.Round(totalMs * _pps / 1000.0));
            int y = HeaderHeight + lane * LaneHeight - _scrollY + UiTheme.SmallGap / 2;
            return new Rectangle(x, y, w, LaneHeight - UiTheme.SmallGap);
        }

        private int LaneAtY(int y)
        {
            return (int)Math.Floor((y - HeaderHeight + _scrollY) / (double)LaneHeight);
        }

        private string ItemAt(Point p)
        {
            if (p.Y < HeaderHeight || p.Y >= FooterTop || p.X >= CanvasWidth) return null;
            Track t = _session != null ? _session.Document.EffectsTrack : null;
            if (t == null) return null;
            int lane = LaneAtY(p.Y);
            if (lane < 0 || lane >= t.Items.Count) return null;
            EffectItem item = t.Items[lane];
            Rectangle r = BarRect(lane, item.StartMs, TotalOf(item));
            return r.Contains(p) ? item.Id : null;
        }

        private Marker MarkerAt(Point p)
        {
            if (_session == null || p.Y < UiTheme.RowHeight || p.Y >= HeaderHeight) return null;
            foreach (Marker m in _session.Document.Markers)
                if (Math.Abs(XAtMs(m.AtMs) - p.X) <= MarkerHitPixels) return m;
            return null;
        }

        private void SyncScrollBars()
        {
            if (_session == null) return;
            _syncing = true;
            try
            {
                // yatay: içerik = video süresi / öğe sonları / işaretler + biraz boşluk
                long total = 0;
                if (_session.Document.Media != null) total = _session.Document.Media.DurationMs;
                foreach (EffectItem it in _session.Document.AllItems()) total = Math.Max(total, it.StartMs + TotalOf(it));
                foreach (Marker m in _session.Document.Markers) total = Math.Max(total, m.AtMs);
                total += 2000;
                int large = (int)Math.Max(1, Math.Min(int.MaxValue / 4, VisibleMs));
                int max = (int)Math.Min(int.MaxValue / 2, Math.Max(total, large));
                _hbar.Minimum = 0;
                _hbar.LargeChange = large;
                _hbar.SmallChange = Math.Max(1, large / 10);
                _hbar.Maximum = max + large - 1;
                _hbar.Value = (int)Math.Max(0, Math.Min(_scrollMs, _hbar.Maximum - large + 1));

                // dikey: satırlar yüksekliği aşarsa
                int content = LaneCount * LaneHeight;
                int view = LanesViewHeight;
                bool need = content > view && view > 0;
                _vbar.Visible = need;
                if (need)
                {
                    _vbar.Minimum = 0;
                    _vbar.LargeChange = view;
                    _vbar.SmallChange = LaneHeight;
                    _vbar.Maximum = content + view - 1;
                    _scrollY = Math.Max(0, Math.Min(_scrollY, content - view));
                    _vbar.Value = _scrollY;
                }
                else _scrollY = 0;
            }
            finally { _syncing = false; }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SyncScrollBars();
        }

        // ---------------------------------------------------------------- Seçim, durum

        private void SetSelected(string id)
        {
            if (id == _selectedId) return;
            _selectedId = id;
            var handler = SelectedItemChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void Report(string text, bool isError)
        {
            var handler = StatusChanged;
            if (handler != null) handler(text, isError);
        }

        private void CancelDrag()
        {
            _mode = DragMode.None;
            _dragStarted = false;
            _dragId = null;
            _guideMs = -1;
            _tip.Hide(this);
            Invalidate();
        }

        // ---------------------------------------------------------------- Komut gönderme

        private bool Send(string command, JObject args, string okText)
        {
            CommandResult r = _session.Execute(command, args);
            return Finish(r, okText);
        }

        private bool SendBatch(JArray commands, string okText)
        {
            CommandResult r = _session.ExecuteBatch(commands);
            return Finish(r, okText);
        }

        private bool Finish(CommandResult r, string okText)
        {
            _guideMs = -1;
            _dropActive = false;
            Invalidate();
            if (r.Ok) { Report(okText, false); return true; }
            Report(EffectListView.ErrorText(r), true);
            return false;
        }

        private static JObject EnvelopeJson(int attack, int hold, int decay, string curve)
        {
            var e = new JObject { ["attackMs"] = attack, ["holdMs"] = hold, ["decayMs"] = decay };
            if (!string.IsNullOrEmpty(curve)) e["curve"] = curve;
            return e;
        }

        private static JObject Cmd(string name, JObject args)
        {
            return new JObject { ["command"] = name, ["args"] = args };
        }

        // ---------------------------------------------------------------- Yapışma

        /// <summary>
        /// Sürüklenen başlangıç/bitiş kenarını oynatma kafasına, işaretlere ve diğer çubukların kenarlarına 8 px içinde yapıştırır.
        /// Alt basılıysa kapalı. Dönen değer yeni başlangıç; guide = yapışılan an (yoksa −1).
        /// </summary>
        private long Snap(long start, long len, bool startEdge, bool endEdge, string excludeId, out long guide)
        {
            guide = -1;
            if ((CurrentModifiers & Keys.Alt) == Keys.Alt) return start;
            var targets = new List<long>();
            if (_playheadMs != null) targets.Add(PlayheadNow);
            foreach (Marker m in _session.Document.Markers) targets.Add(m.AtMs);
            foreach (EffectItem it in _session.Document.AllItems())
            {
                if (it.Id == excludeId) continue;
                targets.Add(it.StartMs);
                targets.Add(it.StartMs + TotalOf(it));
            }
            double best = SnapPixels + 1;
            long result = start;
            foreach (long t in targets)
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

        // ---------------------------------------------------------------- Fare

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_session == null) return;
            Focus();
            Point p = e.Location;

            if (e.Button == MouseButtons.Right)
            {
                string rid = ItemAt(p);
                if (rid != null) SetSelected(rid);
                Invalidate();
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            // işaret bayrağına çift tık → sil (onaysız; Geri Al var)
            Marker marker = MarkerAt(p);
            if (marker != null)
            {
                if (e.Clicks >= 2) Send("removeMarker", new JObject { ["id"] = marker.Id }, "İşaret silindi.");
                else SeekTo(MsAtX(p.X));
                return;
            }

            if (p.Y < UiTheme.RowHeight)
            {
                _mode = DragMode.Seek;
                SeekTo(MsAtX(p.X));
                return;
            }

            string id = ItemAt(p);
            if (id == null)
            {
                SetSelected(null);
                _mode = DragMode.Seek;
                SeekTo(MsAtX(p.X));
                Invalidate();
                return;
            }

            SetSelected(id);
            EffectItem item = _session.Document.FindItem(id);
            Rectangle r = GetItemBounds(id);
            _dragId = id;
            _downPt = p;
            _dragStarted = false;
            _origStart = item.StartMs;
            _origTotal = TotalOf(item);
            _origAttack = item.Envelope != null ? item.Envelope.AttackMs : 0;
            _origDecay = item.Envelope != null ? item.Envelope.DecayMs : 0;
            _origCurve = item.Envelope != null ? item.Envelope.Curve : null;
            _origLane = LaneOf(id);
            _ghostStart = _origStart;
            _ghostTotal = _origTotal;
            _ghostLane = _origLane;
            _mode = p.X >= r.Right - HandleWidth ? DragMode.Resize : DragMode.Move;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_session == null) return;
            Point p = e.Location;

            if (_mode == DragMode.Seek) { SeekTo(MsAtX(p.X)); return; }
            if (_mode == DragMode.Move || _mode == DragMode.Resize)
            {
                if (!_dragStarted && Math.Abs(p.X - _downPt.X) < DragThreshold && Math.Abs(p.Y - _downPt.Y) < DragThreshold) return;
                _dragStarted = true;
                UpdateGhost(p);
                Invalidate();
                return;
            }

            // gezinti: imleç ve ipucu
            string id = ItemAt(p);
            Cursor = id != null && p.X >= GetItemBounds(id).Right - HandleWidth ? Cursors.SizeWE : Cursors.Default;
            SetHoverTip(id != null ? DescribeItem(id) : "");
        }

        private void UpdateGhost(Point p)
        {
            long dxMs = (long)Math.Round((p.X - _downPt.X) * 1000.0 / _pps);
            long guide;
            if (_mode == DragMode.Move)
            {
                long start = Math.Max(0, _origStart + dxMs);
                start = Snap(start, _origTotal, true, true, _dragId, out guide);
                start = ClampStart(start);
                _guideMs = guide;
                _ghostStart = start;
                _ghostTotal = _origTotal;
                int count = Math.Max(1, LaneCount);
                _ghostLane = Math.Max(0, Math.Min(count - 1, LaneAtY(p.Y)));
            }
            else
            {
                long end = _origStart + _origTotal + dxMs;
                long snappedStart = Snap(end - _origTotal, _origTotal, false, true, _dragId, out guide);
                // bitiş kenarı yapıştıysa Snap başlangıç gibi döndürür: end = start + len
                if (guide >= 0) end = snappedStart + _origTotal;
                _guideMs = guide;
                long min = Math.Max(1, _origAttack + _origDecay);
                long total = Math.Max(min, Math.Min(MaxEnvelopeTotalMs, end - _origStart));
                _ghostTotal = total;
                _ghostStart = _origStart;
                _ghostLane = _origLane;
                _tip.Show("Süre: " + (total / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " sn", this, p.X + UiTheme.Gap, p.Y + UiTheme.Gap * 2, 1500);
            }
        }

        private long ClampStart(long start)
        {
            start = Math.Max(0, start);
            if (_session.Document.Media != null) start = Math.Min(start, Math.Max(0, _session.Document.Media.DurationMs - 1));
            return start;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_session == null) return;

            if (e.Button == MouseButtons.Right)
            {
                string rid = ItemAt(e.Location);
                if (rid != null) ShowItemMenu(rid, e.Location);
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            DragMode mode = _mode;
            bool started = _dragStarted;
            string id = _dragId;
            long start = _ghostStart, total = _ghostTotal;
            int lane = _ghostLane;
            // sürükleme durumu önce temizlenir: komut Changed tetikler, bileşen yeniden çizerken eski hayalet kalmasın
            _mode = DragMode.None;
            _dragStarted = false;
            _dragId = null;
            _guideMs = -1;
            _tip.Hide(this);

            if (!started || id == null || (mode != DragMode.Move && mode != DragMode.Resize)) { Invalidate(); return; }

            if (mode == DragMode.Resize)
            {
                if (total == _origTotal) { Invalidate(); return; }
                int hold = (int)(total - _origAttack - _origDecay);
                Send("setItem", new JObject { ["id"] = id, ["envelope"] = EnvelopeJson(_origAttack, hold, _origDecay, _origCurve) },
                    id + " süresi " + (total / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " sn oldu.");
                return;
            }

            bool laneChanged = lane != _origLane;
            bool startChanged = start != _origStart;
            if (!laneChanged && !startChanged) { Invalidate(); return; }
            if (laneChanged && startChanged)
            {
                var batch = new JArray
                {
                    Cmd("moveItem", new JObject { ["id"] = id, ["toIndex"] = lane }),
                    Cmd("setItem", new JObject { ["id"] = id, ["startMs"] = start })
                };
                SendBatch(batch, id + " taşındı.");
            }
            else if (laneChanged) Send("moveItem", new JObject { ["id"] = id, ["toIndex"] = lane }, id + " satır " + (lane + 1) + "'e taşındı.");
            else Send("setItem", new JObject { ["id"] = id, ["startMs"] = start }, id + " " + (start / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " sn'ye taşındı.");
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_mode == DragMode.None) SetHoverTip("");
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Keys mods = CurrentModifiers;
            if ((mods & Keys.Control) == Keys.Control)
            {
                // fare altındaki an sabit: önce o anı bul, yakınlaştır, sonra o an yine fare x'inde kalacak kaydır
                long underMouse = MsAtX(e.X);
                double factor = e.Delta > 0 ? ZoomStep : 1.0 / ZoomStep;
                PixelsPerSecond = _pps * factor;
                ScrollMs = underMouse - (long)Math.Round(e.X * 1000.0 / _pps);
            }
            else if ((mods & Keys.Shift) == Keys.Shift)
            {
                ScrollMs = _scrollMs - (long)Math.Round(e.Delta * 1000.0 / _pps);
            }
            else if (_vbar.Visible)
            {
                int max = Math.Max(0, LaneCount * LaneHeight - LanesViewHeight);
                _scrollY = Math.Max(0, Math.Min(max, _scrollY - Math.Sign(e.Delta) * LaneHeight));
                SyncScrollBars();
                Invalidate();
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

        private string DescribeItem(string id)
        {
            EffectItem item = _session.Document.FindItem(id);
            if (item == null) return "";
            EffectDescriptor d = _effects != null ? _effects.Resolve(item.Effect) : null;
            string name = d != null ? d.Meta.Name : item.Effect;
            return item.Id + " · " + name + " · " + (item.StartMs / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + "–"
                + ((item.StartMs + TotalOf(item)) / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " sn"
                + "\nSatır sırası = efekt zinciri: üstteki önce uygulanır.";
        }

        private void ShowItemMenu(string id, Point at)
        {
            var menu = new ContextMenuStrip();
            MyProject.UI.Theme.ThemeToolStripRenderer.Style(menu);
            menu.Items.Add("Sil", null, (s, e) => DeleteItem(id));
            menu.Items.Add("Oynatma kafasına taşı", null, (s, e) => MoveItemToPlayhead(id));
            menu.Items.Add("Çoğalt", null, (s, e) => DuplicateItem(id));
            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose));
            menu.Show(this, at);
        }

        // ---------------------------------------------------------------- Klavye

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_session == null) return;
            if (e.KeyCode == Keys.Escape && _mode != DragMode.None) { CancelDrag(); e.Handled = true; }
            else if (e.KeyCode == Keys.Delete && _selectedId != null) { DeleteItem(_selectedId); e.Handled = true; }
            else if (e.KeyCode == Keys.M && !e.Control && !e.Alt) { AddMarkerAtPlayhead(); e.Handled = true; }
        }

        // ---------------------------------------------------------------- Dışarıdan sürükle-bırak

        private static TimelineDropData DropDataOf(DragEventArgs e)
        {
            if (e.Data == null || !e.Data.GetDataPresent(typeof(TimelineDropData))) return null;
            return e.Data.GetData(typeof(TimelineDropData)) as TimelineDropData;
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            e.Effect = DropDataOf(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            if (DropDataOf(e) == null) { e.Effect = DragDropEffects.None; return; }
            e.Effect = DragDropEffects.Copy;
            Point p = PointToClient(new Point(e.X, e.Y));
            _dropActive = true;
            _dropMs = Math.Max(0, MsAtX(p.X));
            _dropLane = DropLaneAt(p.Y);
            Invalidate();
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            _dropActive = false;
            Invalidate();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            TimelineDropData data = DropDataOf(e);
            _dropActive = false;
            Invalidate();
            if (data == null) return;
            Point p = PointToClient(new Point(e.X, e.Y));
            var handler = DropRequested;
            if (handler != null)
                handler(this, new TimelineDropEventArgs { Data = data, AtMs = Math.Max(0, MsAtX(p.X)), Lane = DropLaneAt(p.Y) });
        }

        private int DropLaneAt(int y)
        {
            return Math.Max(0, Math.Min(LaneCount, LaneAtY(y)));
        }

        // ---------------------------------------------------------------- Oynatma kafası zamanlayıcısı

        private void OnPlayheadTick()
        {
            if (_session == null || _playheadMs == null) return;
            long p = PlayheadNow;
            if (p == _lastPlayhead)
            {
                // Kafa kıpırdamıyor: bir süre sonra yavaş zamanlayıcıya dön
                if (++_stillTicks >= PlayheadStillTicks) SetTimerInterval(PlayheadTimerMs);
                return;
            }
            _stillTicks = 0;
            SetTimerInterval(PlayheadActiveTimerMs);

            long old = _lastPlayhead;
            _lastPlayhead = p;
            if (_mode == DragMode.None)
            {
                // kafa görünür alandan çıktıysa görünür alanın başından %10 içeriye kaydır (ScrollMs tüm kontrolü yeniler)
                int x = XAtMs(p);
                if (x < 0 || x >= CanvasWidth) { ScrollMs = p - VisibleMs / 10; return; }
            }
            // Yalnız eski ve yeni kafa şeridi yenilenir (cetvel + satırlar dahil dikey şerit), tüm kontrol değil
            InvalidatePlayheadStrip(old);
            InvalidatePlayheadStrip(p);
        }

        private void SetTimerInterval(int ms)
        {
            if (_timer.Interval != ms) _timer.Interval = ms;
        }

        /// <summary>Kafanın çizildiği dikey şeridi (çizgi + üstteki üçgen genişliği kadar) geçersiz kılar.</summary>
        private void InvalidatePlayheadStrip(long ms)
        {
            if (ms < 0) { Invalidate(); return; }
            int half = UiTheme.PlayheadHandleSize / 2 + 2;
            int x = XAtMs(ms);
            Invalidate(new Rectangle(x - half, 0, half * 2 + 1, Height));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _tip.Dispose();
            }
            base.Dispose(disposing);
        }

        // ---------------------------------------------------------------- Çizim

        private static Color CategoryColor(string category)
        {
            switch (category)
            {
                case "Darbe": return UiTheme.TimelineCategoryPulse;
                case "Renk": return UiTheme.TimelineCategoryColor;
                case "Bozulma": return UiTheme.TimelineCategoryDistortion;
                case "Doku": return UiTheme.TimelineCategoryTexture;
                case "Çerçeve": return UiTheme.TimelineCategoryFrame;
                default: return UiTheme.TimelineCategoryOther;
            }
        }

        /// <summary>"0:03.0" biçimi (dakika:saniye.onda).</summary>
        public static string FormatTime(long ms)
        {
            if (ms < 0) ms = 0;
            return (ms / 60000).ToString(CultureInfo.InvariantCulture) + ":" + ((ms % 60000) / 1000).ToString("00", CultureInfo.InvariantCulture)
                + "." + ((ms % 1000) / 100).ToString(CultureInfo.InvariantCulture);
        }

        private long TickStepMs()
        {
            foreach (long s in TickStepsMs)
                if (s * _pps / 1000.0 >= MinTickPixels) return s;
            return TickStepsMs[TickStepsMs.Length - 1];
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(UiTheme.TimelineBackground);
            if (_session == null) return;

            int cw = CanvasWidth;
            int lanesTop = HeaderHeight;
            int footerTop = FooterTop;
            Rectangle lanesView = new Rectangle(0, lanesTop, cw, LanesViewHeight);
            Track track = _session.Document.EffectsTrack;
            int count = LaneCount;
            long step = TickStepMs();
            long firstTick = (_scrollMs / step) * step;

            // satır zeminleri ve ızgara
            g.SetClip(lanesView);
            for (int i = 0; i <= Math.Max(count, LanesViewHeight / LaneHeight + 1); i++)
            {
                int y = lanesTop + i * LaneHeight - _scrollY;
                if (y > footerTop) break;
                using (var b = new SolidBrush(i % 2 == 0 ? UiTheme.TimelineLane : UiTheme.TimelineLaneAlt))
                    g.FillRectangle(b, 0, y, cw, LaneHeight);
            }
            using (var gridPen = new Pen(UiTheme.TimelineGrid))
                for (long t = firstTick; XAtMs(t) < cw; t += step)
                {
                    int x = XAtMs(t);
                    g.DrawLine(gridPen, x, lanesTop, x, footerTop);
                }
            using (var markerPen = new Pen(UiTheme.TimelineMarker))
                foreach (Marker m in _session.Document.Markers)
                {
                    int x = XAtMs(m.AtMs);
                    g.DrawLine(markerPen, x, lanesTop, x, footerTop);
                }

            // çubuklar
            if (track != null)
                for (int i = 0; i < track.Items.Count; i++)
                {
                    int top = lanesTop + i * LaneHeight - _scrollY;
                    if (top + LaneHeight < lanesTop || top > footerTop) continue;
                    DrawBar(g, track.Items[i], i, cw);
                }

            if (count == 0)
                TextRenderer.DrawText(g, "Soldaki kütüphaneden bir efekti buraya sürükleyin ya da çift tıklayın.", UiTheme.BodyFont,
                    new Rectangle(UiTheme.Gap, lanesTop, cw - UiTheme.Gap * 2, LaneHeight), UiTheme.TimelineRulerText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            DrawGhosts(g, cw, lanesTop, footerTop);
            g.ResetClip();

            DrawFooter(g, cw, footerTop);
            DrawHeader(g, cw, firstTick, step);
            DrawPlayhead(g, cw, footerTop + UiTheme.RowHeight);
        }

        private void DrawBar(Graphics g, EffectItem item, int lane, int canvasWidth)
        {
            Rectangle r = BarRect(lane, item.StartMs, TotalOf(item));
            if (r.Right < 0 || r.Left > canvasWidth) return;
            EffectDescriptor d = _effects != null ? _effects.Resolve(item.Effect) : null;
            Color fill = CategoryColor(d != null ? d.Meta.Category : null);
            string name = d != null ? d.Meta.Name : item.Effect;
            if (!string.IsNullOrEmpty(item.Label)) name += " · " + item.Label;

            // Yuvarlak köşeli çubuk (RadiusSmall); köşe yarıçapı çubuk alçaksa yüksekliğin yarısıyla sınırlanır
            SmoothingMode oldMode = g.SmoothingMode;
            RoundRect.Smooth(g);
            RoundRect.Fill(g, r, UiTheme.RadiusSmall, fill);
            g.SmoothingMode = oldMode;
            float cornerInset = Math.Min(UiTheme.RadiusSmall, r.Height / 2f);

            // zarf eğrisi: öğrenci uEnv'in şeklini görsün (0..1 → çubuk yüksekliğinin %70'i)
            if (item.Envelope != null && item.Envelope.TotalMs > 0)
            {
                var spec = new EnvelopeSpec
                {
                    AttackMs = item.Envelope.AttackMs, HoldMs = item.Envelope.HoldMs,
                    DecayMs = item.Envelope.DecayMs, Curve = item.Envelope.Curve
                };
                double curveH = r.Height * 0.7;
                int x0 = Math.Max(r.Left, 0);
                int x1 = Math.Min(r.Right, canvasWidth);
                var pts = new List<PointF>();
                for (int x = x0; x <= x1; x += 2)
                {
                    double tMs = (x - r.Left) * 1000.0 / _pps;
                    float y = (float)(r.Bottom - 2 - spec.Evaluate(Math.Min(tMs, spec.TotalMs - 0.001)) * curveH);
                    pts.Add(new PointF(x, y));
                }
                if (pts.Count >= 2)
                {
                    SmoothingMode old = g.SmoothingMode;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var pen = new Pen(UiTheme.TimelineBarText)) g.DrawLines(pen, pts.ToArray());
                    g.SmoothingMode = old;
                }
            }

            if (item.SourcePackId.HasValue)
                using (var pen = new Pen(UiTheme.TimelinePackLine, 2f))
                    g.DrawLine(pen, r.Left + cornerInset, r.Bottom - 2, r.Right - cornerInset, r.Bottom - 2);

            Rectangle textRect = new Rectangle(Math.Max(r.Left, 0) + UiTheme.SmallGap, r.Top, Math.Max(0, Math.Min(r.Right, canvasWidth) - Math.Max(r.Left, 0) - UiTheme.SmallGap), UiTheme.RowHeight / 2);
            TextRenderer.DrawText(g, name, UiTheme.BodyFont, textRect, UiTheme.TimelineBarText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            if (item.Id == _selectedId)
            {
                oldMode = g.SmoothingMode;
                RoundRect.Smooth(g);
                RoundRect.Stroke(g, r, UiTheme.RadiusSmall, UiTheme.Accent, UiTheme.SelectedCardBorderWidth + 1f);
                g.SmoothingMode = oldMode;
            }
        }

        private void DrawGhosts(Graphics g, int cw, int lanesTop, int footerTop)
        {
            if (_mode != DragMode.None && _dragStarted)
            {
                Rectangle r = BarRect(_ghostLane, _ghostStart, _ghostTotal);
                using (var pen = new Pen(UiTheme.TimelineGhost, 2f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, r);
            }
            if (_guideMs >= 0)
                using (var pen = new Pen(UiTheme.TimelineSnapGuide))
                {
                    int x = XAtMs(_guideMs);
                    g.DrawLine(pen, x, lanesTop, x, footerTop);
                }
            if (_dropActive)
                using (var pen = new Pen(UiTheme.TimelineGhost, 2f) { DashStyle = DashStyle.Dash })
                {
                    int x = XAtMs(_dropMs);
                    int y = lanesTop + _dropLane * LaneHeight - _scrollY;
                    g.DrawLine(pen, x, lanesTop, x, footerTop);
                    g.DrawRectangle(pen, x, y + UiTheme.SmallGap / 2, UiTheme.ButtonWidth, LaneHeight - UiTheme.SmallGap);
                }
        }

        private void DrawFooter(Graphics g, int cw, int footerTop)
        {
            using (var b = new SolidBrush(UiTheme.TimelineRuler)) g.FillRectangle(b, 0, footerTop, cw, UiTheme.RowHeight);
            MediaRef media = _session.Document.Media;
            if (media == null)
            {
                TextRenderer.DrawText(g, "Video yok", UiTheme.BodyFont, new Rectangle(UiTheme.Gap, footerTop, cw, UiTheme.RowHeight),
                    UiTheme.TimelineRulerText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                return;
            }
            int x0 = XAtMs(0);
            int x1 = XAtMs(media.DurationMs);
            Rectangle bar = new Rectangle(x0, footerTop + UiTheme.SmallGap / 2, Math.Max(MinBarWidth, x1 - x0), UiTheme.RowHeight - UiTheme.SmallGap);
            SmoothingMode oldMode = g.SmoothingMode;
            RoundRect.Smooth(g);
            RoundRect.Fill(g, bar, UiTheme.RadiusSmall, UiTheme.TimelineVideoBar);
            g.SmoothingMode = oldMode;
            string file = !string.IsNullOrEmpty(MediaDisplayName) ? MediaDisplayName : string.IsNullOrEmpty(media.Path) ? "video" : System.IO.Path.GetFileName(media.Path);
            Rectangle tr = new Rectangle(Math.Max(bar.Left, 0) + UiTheme.SmallGap, bar.Top, Math.Max(0, Math.Min(bar.Right, cw) - Math.Max(bar.Left, 0) - UiTheme.SmallGap), bar.Height);
            TextRenderer.DrawText(g, file, UiTheme.BodyFont, tr, UiTheme.TimelineBarText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        private void DrawHeader(Graphics g, int cw, long firstTick, long step)
        {
            using (var b = new SolidBrush(UiTheme.TimelineRuler)) g.FillRectangle(b, 0, 0, cw, HeaderHeight);
            using (var pen = new Pen(UiTheme.TimelineGrid))
            {
                for (long t = firstTick; XAtMs(t) < cw; t += step)
                {
                    int x = XAtMs(t);
                    g.DrawLine(pen, x, UiTheme.RowHeight - UiTheme.Gap, x, UiTheme.RowHeight);
                    TextRenderer.DrawText(g, FormatTime(t), UiTheme.BodyFont, new Rectangle(x + 2, 0, (int)(step * _pps / 1000.0), UiTheme.RowHeight - UiTheme.SmallGap),
                        UiTheme.TimelineRulerText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                }
                g.DrawLine(pen, 0, HeaderHeight - 1, cw, HeaderHeight - 1);
            }
            // işaret bayrakları
            foreach (Marker m in _session.Document.Markers)
            {
                int x = XAtMs(m.AtMs);
                if (x < -UiTheme.ButtonWidth || x > cw) continue;
                using (var b = new SolidBrush(UiTheme.TimelineMarker))
                using (var pen = new Pen(UiTheme.TimelineMarker))
                {
                    g.DrawLine(pen, x, UiTheme.RowHeight, x, HeaderHeight);
                    g.FillPolygon(b, new[]
                    {
                        new Point(x, UiTheme.RowHeight + 1),
                        new Point(x + UiTheme.Gap, UiTheme.RowHeight + UiTheme.Gap / 2 + 1),
                        new Point(x, UiTheme.RowHeight + UiTheme.Gap + 1)
                    });
                }
                string label = string.IsNullOrEmpty(m.Label) ? m.Id : m.Label;
                TextRenderer.DrawText(g, label, UiTheme.BodyFont, new Rectangle(x + UiTheme.Gap + 2, UiTheme.RowHeight, UiTheme.ButtonWidth, UiTheme.RowHeight),
                    UiTheme.TimelineMarker, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
        }

        private void DrawPlayhead(Graphics g, int cw, int bottom)
        {
            int x = XAtMs(PlayheadNow);
            if (x < 0 || x >= cw) return;
            // Oynatma kafası: Danger renkli 2 px çizgi + cetvelin üstünde yuvarlak tutamak (iki temada da aynı rol)
            SmoothingMode oldMode = g.SmoothingMode;
            RoundRect.Smooth(g);
            using (var pen = new Pen(UiTheme.Danger, 2f)) g.DrawLine(pen, x, 0, x, bottom);
            float d = UiTheme.PlayheadHandleSize;
            using (var b = new SolidBrush(UiTheme.Danger))
                g.FillEllipse(b, x - d / 2f, 1f, d, d);
            g.SmoothingMode = oldMode;
        }
    }
}
