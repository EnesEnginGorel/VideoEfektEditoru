using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using MyProject.UI.Settings;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G43-c: fareyle gezinme. Tekerlek (yatay/dikey/yakınlaştır/iz yüksekliği), dokunmatik yüzey yatay kaydırma (WM_MOUSEHWHEEL),
    // orta tuşla kaydırma, sürüklerken kenarda otomatik kaydırma, iz yüksekliği sürükleme, alt satırdaki yakınlaştırma çubuğu.
    // Bunların HİÇBİRİ belgeye yazılmaz (görünüm ayarı; yakalama/iz yüksekliği settings.json'da, tekerlek modu shortcuts.json'da).
    public partial class TimelineView
    {
        private const int WM_MOUSEHWHEEL = 0x020E;
        private const int ZoomSliderSteps = 1000;
        private const int DefaultBarHeight = 32;      // metin / ses çubuğu (= LaneHeight)
        private const int DefaultVideoBarHeight = 44; // video çubuğu (G98: 48 → 44, 1280×720'de ses katmanı da sığsın)

        // ---------------------------------------------------------------- Yakalama (snap) ayarı

        private bool _snapEnabled = true;
        private bool _snapLoaded;

        /// <summary>
        /// Yakalama açık mı (🧲 Yakala). Durum settings.json'da kalıcıdır. Alt basılıyken GEÇİCİ TERS çalışır
        /// (açıkken Alt kapatır, kapalıyken Alt açar): bkz. <see cref="SnapActive"/>.
        /// </summary>
        public bool SnapEnabled
        {
            get
            {
                if (!_snapLoaded)
                {
                    _snapLoaded = true;
                    JToken t = UserSettings.LoadValue("timelineSnap");
                    if (t != null && t.Type == JTokenType.Boolean) _snapEnabled = (bool)t;
                }
                return _snapEnabled;
            }
            set
            {
                _snapLoaded = true;
                if (_snapEnabled == value && _snapButton != null && _snapButton.Checked == value) return;
                _snapEnabled = value;
                UserSettings.SaveValue("timelineSnap", value);
                if (_snapButton != null) _snapButton.Checked = value;
            }
        }

        /// <summary>O an yakalama çalışıyor mu: ayar XOR Alt.</summary>
        private bool SnapActive { get { return SnapEnabled != Alt; } }

        // ---------------------------------------------------------------- İz yüksekliği (türe göre; belgeye yazılmaz)

        private readonly Dictionary<string, int> _barHeights = new Dictionary<string, int>(StringComparer.Ordinal);
        private bool _heightsLoaded;

        private void LoadHeights()
        {
            if (_heightsLoaded) return;
            _heightsLoaded = true;
            var o = UserSettings.LoadValue("timelineTrackHeights") as JObject;
            if (o == null) return;
            foreach (string k in new[] { "video", "audio", "text" })
            {
                JToken t = o[k];
                if (t != null && t.Type == JTokenType.Integer) _barHeights[k] = ClampHeight((int)t);
            }
        }

        private static int ClampHeight(int px) { return Math.Max(UiTheme.TimelineMinTrackHeight, Math.Min(UiTheme.TimelineMaxTrackHeight, px)); }

        /// <summary>Türün çubuk yüksekliği (px): video/ses/yazı. Varsayılan video 54, ses ve yazı 36.</summary>
        public int GetTrackHeight(string kind)
        {
            LoadHeights();
            int v;
            if (_barHeights.TryGetValue(kind, out v)) return v;
            return kind == "video" ? DefaultVideoBarHeight : DefaultBarHeight;
        }

        /// <summary>İz yüksekliğini ayarlar (28..120 px'e sıkıştırılır) ve settings.json'a yazar. Çift tık = <see cref="ResetTrackHeight"/>.</summary>
        public void SetTrackHeight(string kind, int px)
        {
            if (kind != "video" && kind != "audio" && kind != "text") return;
            LoadHeights();
            _barHeights[kind] = ClampHeight(px);
            _layoutRevision = -1;
            SyncScrollBars();
            Invalidate();
        }

        public void ResetTrackHeight(string kind)
        {
            LoadHeights();
            _barHeights.Remove(kind);
            SaveHeights();
            _layoutRevision = -1;
            SyncScrollBars();
            Invalidate();
        }

        private void SaveHeights()
        {
            var o = new JObject();
            foreach (KeyValuePair<string, int> kv in _barHeights) o[kv.Key] = kv.Value;
            UserSettings.SaveValue("timelineTrackHeights", o);
        }

        // ---------------------------------------------------------------- Tekerlek

        /// <summary>
        /// Tekerlek = zamanda yatay kaydır (adım = görünür sürenin %10'u); Shift+tekerlek = izlerde dikey; Ctrl+tekerlek = yakınlaştır
        /// (fare altındaki an sabit); Alt+tekerlek = iz yüksekliği. Fare tekerleği modu "izlerde" ise yatay ile dikey yer değiştirir.
        /// </summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_session == null) return;
            if (Ctrl)
            {
                // fare altındaki an sabit: önce o anı bul, yakınlaştır, sonra o an yine fare x'inde kalacak kaydır
                long underMouse = MsAtX(e.X);
                double factor = e.Delta > 0 ? ZoomStep : 1.0 / ZoomStep;
                PixelsPerSecond = _pps * factor;
                ScrollMs = underMouse - (long)Math.Round((e.X - ContentLeft) * 1000.0 / _pps);
                return;
            }
            if (Alt)
            {
                RowInfo row = RowAtY(e.Y);
                if (row != null && row.Track != null && row.Track.Kind != "effects")
                {
                    SetTrackHeight(row.Track.Kind, GetTrackHeight(row.Track.Kind) + Math.Sign(e.Delta) * 6);
                    SaveHeights();
                }
                return;
            }
            bool tracksMode = _shortcuts.WheelMode == "tracks";
            bool horizontal = tracksMode == Shift;   // varsayılan "time": Shift yok = yatay
            if (horizontal) ScrollTimeBy(-Math.Sign(e.Delta));
            else ScrollTracksBy(-Math.Sign(e.Delta) * LaneHeight);
        }

        /// <summary>Zamanda ileri (+1) / geri (−1) bir tekerlek adımı: görünür sürenin %10'u.</summary>
        public void ScrollTimeBy(int direction)
        {
            ScrollMs = _scrollMs + direction * Math.Max(1, VisibleMs / 10);
        }

        /// <summary>İzlerde dikey kaydırma (px; + = aşağı).</summary>
        public void ScrollTracksBy(int px)
        {
            int max = Math.Max(0, _contentHeight - ViewHeight);
            _scrollY = Math.Max(0, Math.Min(max, _scrollY + px));
            SyncScrollBars();
            Invalidate();
        }

        /// <summary>Dokunmatik yüzey iki parmak yatay kaydırma (WM_MOUSEHWHEEL): + = sağa (zamanda ileri).</summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEHWHEEL && _session != null)
            {
                int delta = (short)((long)m.WParam >> 16 & 0xFFFF);
                if (delta != 0) ScrollTimeBy(Math.Sign(delta));
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        // ---------------------------------------------------------------- Orta tuşla kaydırma

        private bool _panning;
        private Point _panFrom;
        private long _panScrollMs;
        private int _panScrollY;

        private void BeginPan(Point p)
        {
            _panning = true;
            _panFrom = p;
            _panScrollMs = _scrollMs;
            _panScrollY = _scrollY;
            Cursor = Cursors.SizeAll;
        }

        private void PanMove(Point p)
        {
            // içerik fareyle birlikte gider (tutup çekmek gibi): sağa çek = zaman geriye
            ScrollMs = _panScrollMs - (long)Math.Round((p.X - _panFrom.X) * 1000.0 / _pps);
            int max = Math.Max(0, _contentHeight - ViewHeight);
            _scrollY = Math.Max(0, Math.Min(max, _panScrollY - (p.Y - _panFrom.Y)));
            SyncScrollBars();
            Invalidate();
        }

        private void EndPan()
        {
            _panning = false;
            Cursor = Cursors.Default;
        }

        // ---------------------------------------------------------------- Sürüklerken otomatik kaydırma

        private readonly Timer _autoScrollTimer = new Timer { Interval = 40 };
        private Point _lastMouse;

        private void EnsureAutoScrollTimer()
        {
            if (_autoScrollTimer.Enabled) return;
            _autoScrollTimer.Tick -= OnAutoScrollTick;
            _autoScrollTimer.Tick += OnAutoScrollTick;
            _autoScrollTimer.Start();
        }

        /// <summary>Kenara ne kadar yaklaşıldı: 0 = bölgenin dışında, 1 = kenarda ya da ötesinde (kademeli hız).</summary>
        private static double EdgeProximity(int pos, int lo, int hi)
        {
            int zone = UiTheme.TimelineEdgeScrollZone;
            if (pos < lo + zone) return -Math.Min(1.5, (lo + zone - pos) / (double)zone);
            if (pos > hi - zone) return Math.Min(1.5, (pos - (hi - zone)) / (double)zone);
            return 0;
        }

        private void OnAutoScrollTick(object sender, EventArgs e)
        {
            bool dragging = (_mode == DragMode.Move || _mode == DragMode.ResizeLeft || _mode == DragMode.ResizeRight || _mode == DragMode.Marquee
                || _mode == DragMode.Diamond || _mode == DragMode.Seek || _mode == DragMode.TrackReorder) && (_dragStarted || _mode == DragMode.Seek);
            if (!dragging || _session == null) { _autoScrollTimer.Stop(); return; }
            double hx = _mode == DragMode.TrackReorder ? 0 : EdgeProximity(_lastMouse.X, ContentLeft, CanvasWidth);
            double hy = _mode == DragMode.Seek ? 0 : EdgeProximity(_lastMouse.Y, HeaderHeight, CanvasHeight);
            if (hx == 0 && hy == 0) return;
            if (hx < 0 && _scrollMs == 0) hx = 0;
            if (hx == 0 && hy == 0) return;

            if (hx != 0)
            {
                // tick başına görünür sürenin en çok %4'ü (kenarda %2,7)
                long dMs = (long)Math.Round(hx * Math.Max(1, VisibleMs) * 0.03);
                long old = _scrollMs;
                ScrollMs = _scrollMs + dMs;
                int dx = (int)Math.Round((_scrollMs - old) * _pps / 1000.0);
                // içerik kaydıkça sürüklemenin başlangıç noktası da kayar: hayalet fareyi izlemeye devam eder
                _downPt.X -= dx;
                _marqueeFrom.X -= dx;
            }
            if (hy != 0)
            {
                int old = _scrollY;
                ScrollTracksBy((int)Math.Round(hy * LaneHeight * 0.5));
                int dy = _scrollY - old;
                _downPt.Y -= dy;
                _marqueeFrom.Y -= dy;
            }
            // aynı fare noktasıyla hareket mantığını yeniden çalıştır (hayalet, kafa, dikdörtgen güncellenir)
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, _lastMouse.X, _lastMouse.Y, 0));
        }

        // ---------------------------------------------------------------- İz yüksekliği sürükleme (başlığın alt kenarı)

        private string _resizeKind;
        private int _resizeStartY, _resizeStartH;

        /// <summary>Başlığın alt kenarından (±3 px) tutulduysa iz yüksekliği sürüklemesi başlar.</summary>
        private bool TryBeginRowResize(Point p)
        {
            string kind = RowEdgeKindAt(p);
            if (kind == null) return false;
            _resizeKind = kind;
            _resizeStartY = p.Y;
            _resizeStartH = GetTrackHeight(kind);
            _mode = DragMode.RowResize;
            Cursor = Cursors.SizeNS;
            return true;
        }

        /// <summary>İmleç bir ses/video/yazı izinin başlık alt kenarında mı: türü, değilse null.</summary>
        private string RowEdgeKindAt(Point p)
        {
            if (_session == null || p.X >= ContentLeft || p.Y < HeaderHeight) return null;
            EnsureLayout();
            foreach (RowInfo row in _rows)
            {
                if (row.Track == null || row.Track.Kind == "effects") continue;
                int bottom = AbsY(row.Bottom);
                if (Math.Abs(p.Y - bottom) <= 3) return row.Track.Kind;
            }
            return null;
        }

        private void RowResizeMove(Point p)
        {
            // video satırında ses bölümü sabit; sürüklenen fark çubuk yüksekliğine eklenir
            SetTrackHeight(_resizeKind, _resizeStartH + (p.Y - _resizeStartY));
        }

        private void EndRowResize()
        {
            SaveHeights();
            _resizeKind = null;
            _mode = DragMode.None;
            Cursor = Cursors.Default;
        }

        // ---------------------------------------------------------------- Yakınlaştırma çubuğu (alt sağ)

        private Panel _barRow;
        private Panel _zoomPanel;
        private EditStripButton _snapButton, _zoomOutButton, _zoomInButton, _fitButton, _shortcutsButton;
        private ModernSlider _zoomSlider;
        private bool _zoomSyncing;

        /// <summary>Kısayollar penceresi istendi (yakınlaştırma çubuğundaki ⌨ düğmesi); form açar.</summary>
        public event EventHandler ShortcutsRequested;

        public EditStripButton SnapButton { get { return _snapButton; } }
        public EditStripButton ZoomOutButton { get { return _zoomOutButton; } }
        public EditStripButton ZoomInButton { get { return _zoomInButton; } }
        public EditStripButton FitButton { get { return _fitButton; } }
        public EditStripButton ShortcutsButton { get { return _shortcutsButton; } }
        public ModernSlider ZoomSlider { get { return _zoomSlider; } }
        /// <summary>Alt satır (kaydırma + yakınlaştırma çubuğu) — test/tanı için.</summary>
        public Control BarRow { get { return _barRow; } }
        /// <summary>Yatay / dikey kaydırma çubuğu (test/tanı için).</summary>
        public ThinScrollBar HorizontalBar { get { return _hbar; } }
        public ThinScrollBar VerticalBar { get { return _vbar; } }

        /// <summary>Alt satırın zemini cetvel rengidir. ThemeApplier bu rengi tanımaz: tema değişince panel kendisi alır (G81).</summary>
        private sealed class RulerPanel : Panel, IThemeContainer
        {
            public RulerPanel() { BackColor = UiTheme.TimelineRuler; }
            public void ApplyTheme() { BackColor = UiTheme.TimelineRuler; }
        }

        /// <summary>Alt satırı kurar: [yatay kaydırma ━━━━━━] [🧲 Yakala] [−] ━━●━━ [+] [⤢ Sığdır] [⌨ Kısayollar]. Kurucudan çağrılır.</summary>
        private void BuildBarRow()
        {
            _barRow = new RulerPanel { Dock = DockStyle.Bottom, Height = UiTheme.TimelineBarHeight };
            _zoomPanel = new RulerPanel { Dock = DockStyle.Right };
            int h = UiTheme.TimelineBarHeight - 4;
            _snapButton = NewBarButton("", false, UiText.T("timeline.snap"), UiText.T("timeline.snapTip"));
            _snapButton.Checked = SnapEnabled;
            _zoomOutButton = NewBarButton("", false, "−", UiText.T("timeline.zoomOut"));
            _zoomInButton = NewBarButton("", false, "+", UiText.T("timeline.zoomIn"));
            _fitButton = NewBarButton("", false, UiText.T("timeline.fit"), UiText.T("timeline.fitTip"));
            _shortcutsButton = NewBarButton("", false, UiText.T("timeline.shortcuts"), UiText.T("timeline.shortcutsTip"));
            _zoomOutButton.ShowText = false;   // yalnız simge (− +); ipucu ve erişilebilirlik adı kalır
            _zoomInButton.ShowText = false;
            _zoomSlider = new ModernSlider { Minimum = 0, Maximum = ZoomSliderSteps, Value = ZoomSliderSteps / 2, SmallStep = 10, LargeStep = 100, TabStop = false, AccessibleName = UiText.T("timeline.zoom") };
            _zoomSlider.DefaultValue = ZoomSliderSteps / 2;

            int x = UiTheme.Space1;
            foreach (Control c in new Control[] { _snapButton, _zoomOutButton, _zoomSlider, _zoomInButton, _fitButton, _shortcutsButton })
            {
                c.Height = h;
                c.Top = 2;
                c.Left = x;
                if (c is EditStripButton) { var b = (EditStripButton)c; c.Width = b.NaturalWidth(b.Text.Length > 0 && b.Text.Length > 1); }
                if (c == _zoomSlider) c.Width = UiTheme.ButtonWidth + UiTheme.Space4;
                if (c == _zoomOutButton || c == _zoomInButton) c.Width = h;
                x += c.Width + UiTheme.Space1;
                _zoomPanel.Controls.Add(c);
            }
            _zoomPanel.Width = x + UiTheme.Space1;
            _snapButton.Click += (s, e) => SnapEnabled = !SnapEnabled;
            _zoomOutButton.Click += (s, e) => ZoomAroundCenter(1.0 / ZoomStep);
            _zoomInButton.Click += (s, e) => ZoomAroundCenter(ZoomStep);
            _fitButton.Click += (s, e) => FitToProject();
            _shortcutsButton.Click += (s, e) => { var hnd = ShortcutsRequested; if (hnd != null) hnd(this, EventArgs.Empty); };
            _zoomSlider.ValueChanged += (s, e) => { if (!_zoomSyncing) ApplyZoomSlider(); };

            _hbar.Dock = DockStyle.Fill;
            _hbar.ThumbThickness = UiTheme.TimelineScrollThumb;
            _hbar.ThumbHoverThickness = UiTheme.TimelineScrollThumbHover;
            _hbar.Height = UiTheme.TimelineScrollBarSize;
            _vbar.ThumbThickness = UiTheme.TimelineScrollThumb;
            _vbar.ThumbHoverThickness = UiTheme.TimelineScrollThumbHover;
            _vbar.Width = UiTheme.TimelineScrollBarSize;
            _barRow.Controls.Add(_hbar);
            _barRow.Controls.Add(_zoomPanel);
        }

        /// <summary>
        /// G98: yakınlaştırma düğmelerini alt satırdan alıp verir (editör onları zaman çizgisinin üstündeki araç satırına koyar); alt satır ince bir
        /// kaydırma çubuğuna iner. Çağrılmazsa bileşen eskisi gibi kendi çubuğuyla çalışır.
        /// </summary>
        public Control DetachZoomPanel()
        {
            _barRow.Controls.Remove(_zoomPanel);
            _barRow.Height = UiTheme.ScrollBarSize;
            _hbar.ThumbThickness = UiTheme.ScrollBarThickness;
            _hbar.ThumbHoverThickness = UiTheme.TimelineScrollThumb;
            _zoomPanel.Dock = DockStyle.None;
            int h = UiTheme.ControlHeight, x = 0;
            foreach (EditStripButton b in new[] { _snapButton, _zoomOutButton, _zoomInButton, _fitButton, _shortcutsButton }) b.Kind = ButtonKind.Ghost;
            _fitButton.ShowText = _shortcutsButton.ShowText = false;
            foreach (Control c in new Control[] { _snapButton, _zoomOutButton, _zoomSlider, _zoomInButton, _fitButton, _shortcutsButton })
            {
                var b = c as EditStripButton;
                int w = b == null ? UiTheme.ButtonWidth : b == _snapButton ? b.NaturalWidth(true) + UiTheme.Space1 : UiTheme.IconButtonSmallSize + UiTheme.Space1;
                c.SetBounds(x, b == null ? (h - c.Height) / 2 : 0, w, b == null ? c.Height : h);
                x += w + 2;
            }
            _zoomPanel.Size = new Size(x, h);
            SyncScrollBars();
            return _zoomPanel;
        }

        /// <summary>Medyanın hazır küçük resmi (şerit önbelleğinden, KOPYALANMADAN: çağıran kopyasını alır); henüz hazır değilse null.</summary>
        public Bitmap MediaThumb(MediaRef media)
        {
            MediaStripEntry entry = EntryOf(media);
            return entry == null || entry.Thumbs == null || entry.Thumbs.Count == 0 ? null : entry.Thumbs[Math.Min(entry.Thumbs.Count - 1, entry.Thumbs.Count / 3)];
        }

        private EditStripButton NewBarButton(string glyph, bool glyphIsText, string label, string tip)
        {
            var b = new EditStripButton { Glyph = glyph, GlyphIsText = glyphIsText, Label = label, AccessibleName = label };
            _tip.SetToolTip(b, tip);
            return b;
        }

        private void ZoomAroundCenter(double factor)
        {
            int cx = ContentLeft + TimeAreaWidth / 2;
            long underX = MsAtX(cx);
            PixelsPerSecond = _pps * factor;
            ScrollMs = underX - (long)Math.Round((cx - ContentLeft) * 1000.0 / _pps);
        }

        /// <summary>Kaydırıcının uçları: en uzak = tüm proje + %10 sığar; en yakın = 1 saniye ekranı doldurur.</summary>
        private void ZoomRange(out double minPps, out double maxPps)
        {
            long total = _session == null ? 0 : Timeline.ProjectDurationMs(_session.Document);
            double fit = total > 0 ? TimeAreaWidth / (total * 1.1 / 1000.0) : 100;
            minPps = Math.Max(MinPixelsPerSecond, Math.Min(MaxPixelsPerSecond, fit));
            maxPps = Math.Max(minPps * 2, Math.Min(MaxPixelsPerSecond, (double)TimeAreaWidth));
        }

        private void ApplyZoomSlider()
        {
            double lo, hi;
            ZoomRange(out lo, out hi);
            double t = _zoomSlider.Value / ZoomSliderSteps;
            double pps = Math.Exp(Math.Log(lo) + (Math.Log(hi) - Math.Log(lo)) * t);   // logaritmik: her adım aynı ÇARPAN
            int cx = ContentLeft + TimeAreaWidth / 2;
            long underX = MsAtX(cx);
            _zoomSyncing = true;
            try
            {
                PixelsPerSecond = pps;
                ScrollMs = underX - (long)Math.Round((cx - ContentLeft) * 1000.0 / _pps);
            }
            finally { _zoomSyncing = false; }
        }

        /// <summary>Ölçek başka yoldan değişince (tekerlek, +/−, Sığdır) kaydırıcıyı eşler.</summary>
        private void UpdateZoomSlider()
        {
            if (_zoomSlider == null || _zoomSyncing) return;
            double lo, hi;
            ZoomRange(out lo, out hi);
            double t = (Math.Log(Math.Max(lo, Math.Min(hi, _pps))) - Math.Log(lo)) / Math.Max(1e-9, Math.Log(hi) - Math.Log(lo));
            _zoomSyncing = true;
            try { _zoomSlider.Value = Math.Round(t * ZoomSliderSteps); }
            finally { _zoomSyncing = false; }
        }
    }
}
