using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.Video;
using Timer = System.Windows.Forms.Timer;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Katmanlı zaman çizgisi: cetvel, işaret satırı, efekt satırları (belgedeki sıra = satır sırası = efekt zincirinin sırası),
    /// video izi (küçük resim şeridi), ses izi (dalga formu) ve oynatma kafası. İŞ MANTIĞI YOK: belgeyi yalnız okur ve çizer; her fare eylemi TEK EditorSession komutuna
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
        // Şeritler (G34): 500 ms'de bir 48 px küçük resim, saniyede 100 kovalık dalga formu (MediaStrips önbellek adları bunlara göre)
        private const int ThumbSourceHeightPx = 48;
        private const int ThumbIntervalMs = 500;
        private const int WaveBucketsPerSecond = 100;

        private enum DragMode { None, Seek, Move, Resize }

        private readonly ThinScrollBar _hbar = new ThinScrollBar { Orientation = Orientation.Horizontal, AccessibleName = "Yatay kaydırma" };
        private readonly ThinScrollBar _vbar = new ThinScrollBar { Orientation = Orientation.Vertical, AccessibleName = "Dikey kaydırma" };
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
        private int _origLane;
        private EnvelopeData _origEnvelope;   // sürükleme başındaki zarf (tutma dışındaki her alan korunur)
        private long _ghostStart;
        private long _ghostTotal;
        private int _ghostLane;
        private long _guideMs = -1;

        // dışarıdan sürükleme
        private bool _dropActive;
        private long _dropMs;
        private int _dropLane;

        // küçük resim şeridi + dalga formu: arka planda yüklenir, bitince UI iş parçacığına verilir (son istek kazanır)
        private string _stripPath;                  // şeritlerin ait olduğu medya yolu (değişince yeniden yüklenir)
        private CancellationTokenSource _stripCts;
        private int _stripRequest;
        private bool _stripsLoading;
        private string _stripsError;
        private List<Bitmap> _thumbs;               // bir kez oluşturulur; OnPaint yalnız çizer (byte[] → Bitmap çevrimi yok)
        private int _thumbIntervalMs;
        private Waveform _wave;

        public TimelineView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            DoubleBuffered = true;
            TabStop = true;
            AllowDrop = true;
            // cetvel + işaret satırı + bir efekt satırı + video izi (1.5 satır) + ses izi
            MinimumSize = new Size(UiTheme.LabelWidth, UiTheme.RowHeight * 3 + LaneHeight * 5 / 2);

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

        /// <summary>Video izi (küçük resim şeridi) yüksekliği: efekt satırının 1.5 katı.</summary>
        public int VideoTrackHeight { get { return LaneHeight * 3 / 2; } }
        /// <summary>Ses izi (dalga formu) yüksekliği.</summary>
        public int AudioTrackHeight { get { return UiTheme.RowHeight; } }
        /// <summary>Test için: video ve ses izlerinin denetim koordinatlarındaki dikdörtgenleri.</summary>
        public Rectangle VideoTrackBounds { get { return new Rectangle(0, FooterTop, CanvasWidth, VideoTrackHeight); } }
        public Rectangle AudioTrackBounds { get { return new Rectangle(0, FooterTop + VideoTrackHeight, CanvasWidth, AudioTrackHeight); } }

        /// <summary>Şerit/dalga formu arka planda yükleniyor mu.</summary>
        public bool StripsLoading { get { return _stripsLoading; } }
        /// <summary>Yüklenen küçük resim sayısı (yoksa 0).</summary>
        public int ThumbnailCount { get { return _thumbs != null ? _thumbs.Count : 0; } }
        /// <summary>Yüklenen dalga formunun kova sayısı (yüklenmediyse −1, ses yoksa 0).</summary>
        public int WaveformBucketCount { get { return _wave != null ? _wave.Peaks.Length : -1; } }
        /// <summary>Son yükleme hatası (yoksa null).</summary>
        public string StripsError { get { return _stripsError; } }
        /// <summary>Şerit/dalga formu yüklemesi bitti (başarılı ya da hatalı); UI iş parçacığında.</summary>
        public event EventHandler StripsLoaded;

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

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            EnsureStrips(); // tutamak yokken gelen medya yolu şimdi yüklensin (BeginInvoke tutamak ister)
        }

        /// <summary>Session.Changed'de çağrılır. Seçim kimlikle korunur; sürüklenen öğe yok olduysa sürükleme iptal edilir.</summary>
        public void RefreshFromDocument()
        {
            if (_session == null) return;
            if (_selectedId != null && _session.Document.FindItem(_selectedId) == null) SetSelected(null);
            if (_mode != DragMode.None && _dragId != null && _session.Document.FindItem(_dragId) == null) CancelDrag();
            EnsureStrips();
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
            if (item.Envelope != null) args["envelope"] = EnvelopeJson(item.Envelope, item.Envelope.HoldMs);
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
        /// <summary>Video izi + ses izi (efekt satırlarının altında).</summary>
        private int FooterHeight { get { return VideoTrackHeight + AudioTrackHeight; } }
        private int FooterTop { get { return CanvasHeight - FooterHeight; } }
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

        /// <summary>
        /// Zarf JSON'u: orijinal zarfın BÜTÜN alanları (yükseliş eğrisi + nabız dahil), yalnız tutma süresi verilen değer.
        /// (Eskiden yalnız 4 alan taşınırdı; çoğaltmada attackCurve/holdPulse kaybolurdu.)
        /// </summary>
        internal static JObject EnvelopeJson(EnvelopeData original, int holdMs)
        {
            EnvelopeData e = original.Clone();
            e.HoldMs = holdMs;
            return e.ToJson();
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
            _origEnvelope = item.Envelope != null ? item.Envelope.Clone() : new EnvelopeData { Curve = "exp" };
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
                long min = Math.Max(1, _origEnvelope.AttackMs + _origEnvelope.DecayMs);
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
                int hold = (int)(total - _origEnvelope.AttackMs - _origEnvelope.DecayMs);
                Send("setItem", new JObject { ["id"] = id, ["envelope"] = EnvelopeJson(_origEnvelope, hold) },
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

        // ---------------------------------------------------------------- Küçük resim şeridi + dalga formu (arka plan)

        /// <summary>Belgenin medya yolu değiştiyse eski yüklemeyi iptal eder, yenisini arka planda başlatır.</summary>
        private void EnsureStrips()
        {
            string path = _session != null && _session.Document.Media != null ? _session.Document.Media.Path : null;
            if (string.Equals(path, _stripPath, StringComparison.OrdinalIgnoreCase)) return;
            if (!IsHandleCreated || IsDisposed) return; // OnHandleCreated yeniden çağırır
            _stripPath = path;
            CancelStrips();
            ClearStrips();
            _stripsError = null;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) { Invalidate(); return; }

            _stripsLoading = true;
            var cts = new CancellationTokenSource();
            _stripCts = cts;
            int request = _stripRequest;
            int thumbHeight = VideoTrackHeight - UiTheme.SmallGap;
            Task.Run(() => LoadStrips(path, thumbHeight, request, cts.Token));
            Invalidate();
        }

        /// <summary>ARKA PLAN iş parçacığı: ffmpeg (ya da önbellek) → Bitmap'ler. Sonucu UI'ya BeginInvoke ile verir; denetimin alanlarına dokunmaz.</summary>
        private void LoadStrips(string path, int thumbHeight, int request, CancellationToken ct)
        {
            List<Bitmap> thumbs = null;
            int interval = 0;
            Waveform wave = null;
            string error = null;
            try
            {
                ThumbnailStrip strip = MediaStrips.ExtractThumbnails(path, ThumbSourceHeightPx, ThumbIntervalMs, ct);
                interval = strip.IntervalMs;
                thumbs = new List<Bitmap>(strip.Frames.Count);
                foreach (byte[] frame in strip.Frames) thumbs.Add(ToBitmap(frame, strip.Width, strip.Height, thumbHeight));
                wave = MediaStrips.ExtractWaveform(path, WaveBucketsPerSecond, ct);
            }
            catch (OperationCanceledException) { DisposeAll(thumbs); return; }
            catch (Exception ex) { error = ex.Message; }
            if (ct.IsCancellationRequested) { DisposeAll(thumbs); return; }

            try
            {
                BeginInvoke(new Action(() => OnStripsLoaded(request, thumbs, interval, wave, error)));
            }
            catch (InvalidOperationException) { DisposeAll(thumbs); } // denetim kapandı (tutamak yok)
        }

        private void OnStripsLoaded(int request, List<Bitmap> thumbs, int interval, Waveform wave, string error)
        {
            if (request != _stripRequest || IsDisposed) { DisposeAll(thumbs); return; } // eski istek: yenisi kazanır
            ClearStrips();
            _thumbs = thumbs;
            _thumbIntervalMs = interval;
            _wave = wave;
            _stripsError = error;
            _stripsLoading = false;
            Invalidate();
            var handler = StripsLoaded;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        /// <summary>Süren yüklemeyi iptal eder (ffmpeg ölür); istek numarası artar ki geç gelen sonuç yok sayılsın.</summary>
        private void CancelStrips()
        {
            if (_stripCts != null) { _stripCts.Cancel(); _stripCts = null; }
            _stripRequest++;
            _stripsLoading = false;
        }

        private void ClearStrips()
        {
            DisposeAll(_thumbs);
            _thumbs = null;
            _wave = null;
        }

        private static void DisposeAll(List<Bitmap> bitmaps)
        {
            if (bitmaps == null) return;
            foreach (Bitmap b in bitmaps) b.Dispose();
        }

        /// <summary>Ham BGRA kareyi BİR KEZ Bitmap'e çevirir ve iz yüksekliğine ölçekler (çizimde ölçekleme yok, hızlı DrawImage).</summary>
        private static Bitmap ToBitmap(byte[] bgra, int width, int height, int targetHeight)
        {
            using (var raw = new Bitmap(width, height, PixelFormat.Format32bppPArgb))
            {
                // BGRA bellek düzeni GDI+'nın 32 bpp düzeniyle aynı; alfa 255 olduğundan önçarpımlı = düz
                BitmapData data = raw.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    for (int y = 0; y < height; y++)
                        Marshal.Copy(bgra, y * width * 4, data.Scan0 + y * data.Stride, width * 4);
                }
                finally { raw.UnlockBits(data); }

                int h = Math.Max(1, targetHeight);
                int w = Math.Max(1, (int)Math.Round((double)width * h / height));
                var scaled = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(scaled))
                using (var attrs = new ImageAttributes())
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    attrs.SetWrapMode(WrapMode.TileFlipXY); // kenarda yarı saydam çizgi kalmasın
                    g.DrawImage(raw, new Rectangle(0, 0, w, h), 0, 0, width, height, GraphicsUnit.Pixel, attrs);
                }
                return scaled;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _tip.Dispose();
                CancelStrips();
                ClearStrips();
            }
            base.Dispose(disposing);
        }

        // ---------------------------------------------------------------- Çizim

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
            DrawPlayhead(g, cw, CanvasHeight);
        }

        private void DrawBar(Graphics g, EffectItem item, int lane, int canvasWidth)
        {
            Rectangle r = BarRect(lane, item.StartMs, TotalOf(item));
            if (r.Right < 0 || r.Left > canvasWidth) return;
            EffectDescriptor d = _effects != null ? _effects.Resolve(item.Effect) : null;
            Color fill = UiTheme.CategoryColor(d != null ? d.Meta.Category : null);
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
                EnvelopeSpec spec = item.Envelope.ToSpec();
                double curveH = r.Height * 0.7;
                int x0 = Math.Max(r.Left, 0);
                int x1 = Math.Min(r.Right, canvasWidth);
                var pts = new List<PointF>();
                for (int x = x0; x <= x1; x += 2)
                {
                    double tMs = (x - r.Left) * 1000.0 / _pps;
                    float y = (float)(r.Bottom - 2 - Math.Max(0.0, Math.Min(EnvelopeSpec.MaxValue, spec.Evaluate(Math.Min(tMs, spec.TotalMs - 0.001)))) * curveH);   // [0, 1,25] dışına çıkmaz
                    pts.Add(new PointF(x, y));
                }
                if (pts.Count >= 2)
                {
                    // Çizgi çubuğun YUVARLAK gövdesine kırpılır (köşeden dışarı taşmasın); kırpma yolu 1 px içeride:
                    // kırpmanın kenarı yumuşatılmaz, dolgunun yumuşak kenar pikselleri çizgiyle boyanmasın.
                    GraphicsState saved = g.Save();
                    using (GraphicsPath body = RoundRect.Path(RoundRect.Inset(r, 1f), Math.Max(0f, UiTheme.RadiusSmall - 1f)))
                    {
                        g.SetClip(body, CombineMode.Intersect);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var pen = new Pen(UiTheme.TimelineBarText)) g.DrawLines(pen, pts.ToArray());
                    }
                    g.Restore(saved);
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
            using (var b = new SolidBrush(UiTheme.TimelineRuler)) g.FillRectangle(b, 0, footerTop, cw, FooterHeight);
            MediaRef media = _session.Document.Media;
            if (media == null)
            {
                TextRenderer.DrawText(g, "Video yok", UiTheme.BodyFont, new Rectangle(UiTheme.Gap, footerTop, cw, VideoTrackHeight),
                    UiTheme.TimelineRulerText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                return;
            }
            int x0 = XAtMs(0);
            int x1 = XAtMs(media.DurationMs);
            DrawVideoTrack(g, cw, footerTop, x0, x1, media);
            DrawAudioTrack(g, cw, footerTop + VideoTrackHeight, x0, x1);
        }

        /// <summary>
        /// Video izi: küçük resimler 0 anından başlayarak kesintisiz döşenir. Her döşemeye, ORTASININ zamanına en yakın kare konur:
        /// yakınlaşınca (döşeme 500 ms'den kısa sürer) aynı kare tekrarlanır, uzaklaşınca (uzun sürer) aradaki kareler atlanır.
        /// </summary>
        private void DrawVideoTrack(Graphics g, int cw, int top, int x0, int x1, MediaRef media)
        {
            Rectangle bar = new Rectangle(x0, top + UiTheme.SmallGap / 2, Math.Max(MinBarWidth, x1 - x0), VideoTrackHeight - UiTheme.SmallGap);
            SmoothingMode oldMode = g.SmoothingMode;
            RoundRect.Smooth(g);
            RoundRect.Fill(g, bar, UiTheme.RadiusSmall, UiTheme.TimelineVideoBar);
            g.SmoothingMode = oldMode;

            string file = !string.IsNullOrEmpty(MediaDisplayName) ? MediaDisplayName : string.IsNullOrEmpty(media.Path) ? "video" : Path.GetFileName(media.Path);
            int visLeft = Math.Max(bar.Left, 0), visRight = Math.Min(bar.Right, cw);
            const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

            if (_thumbs != null && _thumbs.Count > 0 && _thumbIntervalMs > 0)
            {
                Region oldClip = g.Clip;
                g.SetClip(Rectangle.Intersect(bar, new Rectangle(0, bar.Top, cw, bar.Height)));
                int tw = _thumbs[0].Width, th = _thumbs[0].Height;
                int ty = bar.Top + (bar.Height - th) / 2;
                int first = x0 < 0 ? -x0 / tw : 0;                          // görünür alanın solundaki döşemeler atlanır
                for (int k = first; ; k++)
                {
                    int x = x0 + k * tw;
                    if (x >= visRight) break;
                    double centerMs = (k * tw + tw / 2.0) * 1000.0 / _pps;    // döşemenin ortası hangi ana denk geliyor
                    int idx = (int)Math.Round(centerMs / _thumbIntervalMs);     // n. kare n·aralık anını gösterir
                    idx = Math.Max(0, Math.Min(_thumbs.Count - 1, idx));
                    g.DrawImage(_thumbs[idx], x, ty, tw, th);                  // önceden ölçeklenmiş: çizimde ölçekleme yok
                }
                g.Clip = oldClip;
                oldClip.Dispose();

                // Dosya adı küçük resimlerin üstünde de okunsun: video izi renginde küçük hap
                Size ts = TextRenderer.MeasureText(file, UiTheme.CaptionFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                int pillW = Math.Min(ts.Width + UiTheme.Gap, Math.Max(0, visRight - visLeft - UiTheme.SmallGap * 2));
                if (pillW > UiTheme.Gap)
                {
                    Rectangle pill = new Rectangle(visLeft + UiTheme.SmallGap, bar.Top + UiTheme.SmallGap, pillW, ts.Height);
                    RoundRect.Smooth(g);
                    RoundRect.Fill(g, pill, UiTheme.RadiusSmall, UiTheme.TimelineVideoBar);
                    g.SmoothingMode = oldMode;
                    TextRenderer.DrawText(g, file, UiTheme.CaptionFont, pill, UiTheme.TimelineBarText, flags | TextFormatFlags.HorizontalCenter);
                }
                return;
            }

            Rectangle tr = new Rectangle(visLeft + UiTheme.SmallGap, bar.Top, Math.Max(0, visRight - visLeft - UiTheme.SmallGap), bar.Height);
            string state = _stripsLoading ? "küçük resimler hazırlanıyor…" : _stripsError != null ? "küçük resimler yüklenemedi" : null;
            if (state == null)
            {
                TextRenderer.DrawText(g, file, UiTheme.BodyFont, tr, UiTheme.TimelineBarText, flags);
                return;
            }
            // ad üstte, durum altında ince yazı
            Rectangle upper = new Rectangle(tr.X, tr.Y, tr.Width, tr.Height / 2);
            Rectangle lower = new Rectangle(tr.X, tr.Y + tr.Height / 2, tr.Width, tr.Height - tr.Height / 2);
            TextRenderer.DrawText(g, file, UiTheme.BodyFont, upper, UiTheme.TimelineBarText, flags);
            TextRenderer.DrawText(g, state, UiTheme.CaptionFont, lower, UiTheme.TimelineBarText, flags);
        }

        /// <summary>
        /// Ses izi: her piksel sütunu için o sütunun zaman aralığındaki EN BÜYÜK tepe, ortadan yukarı ve aşağı simetrik çizgi.
        /// Tepe kullanılır çünkü vuruş (davul, alkış) kısa ve sivridir: ortalama alınırsa çevresindeki sessizlikle karışıp kaybolur.
        /// </summary>
        private void DrawAudioTrack(Graphics g, int cw, int top, int x0, int x1)
        {
            int h = AudioTrackHeight;
            using (var pen = new Pen(UiTheme.TimelineGrid)) g.DrawLine(pen, 0, top, cw, top);
            int visLeft = Math.Max(x0, 0), visRight = Math.Min(x1, cw);
            const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            Rectangle textRect = new Rectangle(visLeft + UiTheme.SmallGap, top, Math.Max(0, cw - visLeft - UiTheme.SmallGap), h);

            if (_wave == null)
            {
                string state = _stripsLoading ? "ses dalga formu hazırlanıyor…" : _stripsError != null ? "ses okunamadı" : null;
                if (state != null) TextRenderer.DrawText(g, state, UiTheme.CaptionFont, textRect, UiTheme.TimelineRulerText, flags);
                return;
            }
            float[] peaks = _wave.Peaks;
            if (peaks.Length == 0)
            {
                TextRenderer.DrawText(g, "ses yok", UiTheme.CaptionFont, textRect, UiTheme.TimelineRulerText, flags);
                return;
            }

            int mid = top + h / 2;
            double half = (h - UiTheme.SmallGap) / 2.0;
            double bucketsPerPixel = _wave.BucketsPerSecond / _pps;    // 1 piksel sütunu kaç kovaya denk geliyor
            using (var midPen = new Pen(UiTheme.TimelineGrid)) g.DrawLine(midPen, visLeft, mid, visRight, mid);
            using (var pen = new Pen(UiTheme.Blend(UiTheme.Accent, UiTheme.TimelineRuler, 0.2)))
                for (int x = visLeft; x < visRight; x++)
                {
                    int b0 = (int)Math.Floor((x - x0) * bucketsPerPixel);
                    int b1 = Math.Max(b0 + 1, (int)Math.Ceiling((x + 1 - x0) * bucketsPerPixel));
                    if (b0 >= peaks.Length) break;
                    if (b1 > peaks.Length) b1 = peaks.Length;
                    float peak = 0;
                    for (int b = Math.Max(0, b0); b < b1; b++) if (peaks[b] > peak) peak = peaks[b];
                    int len = (int)Math.Round(peak * half);                 // tepe 1 = izin yarı yüksekliği
                    if (len > 0) g.DrawLine(pen, x, mid - len, x, mid + len);
                }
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
