using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    public sealed class CurveChoiceEventArgs : EventArgs
    {
        public CurveChoiceEventArgs(string name, bool final) { Name = name; Final = final; }
        /// <summary>Seçilen eğri (Easing adı ya da cubic-bezier(...)).</summary>
        public string Name { get; private set; }
        /// <summary>true: seçim bitti (galeri kapanabilir). false: Bezier tutamağı hâlâ sürükleniyor (canlı).</summary>
        public bool Final { get; private set; }
    }

    /// <summary>
    /// Eğri galerisi: satır = aile (Klasik, sine, quad, cubic, quart, quint, expo, circ, back, elastic, bounce), sütun = in / out / inOut.
    /// Her hücrede o eğrinin resmi; üstüne gelince (ya da klavye odağındayken) hücrede küçük bir nokta eğri boyunca 1 sn'de kayar —
    /// eğrinin HAREKETİNİ gözle görmek için — ve ipucu eğrinin ne yaptığını söyler. "Özel…" hücresi Bezier düzenleyiciyi açar.
    /// Klavye: oklar gezinir, Enter seçer, Esc vazgeçer.
    /// </summary>
    public class EasingGallery : UserControl, IThemeAware
    {
        private const int Columns = 3;

        private sealed class Cell
        {
            public string Name;     // null = UiText.T("curve.customMore")
            public Rectangle Rect;
            public int Row, Col;    // ızgara konumu (Özel… son satırda tek hücre, 3 sütunu kaplar)
        }

        private static readonly string[] FamilyNames = { "sine", "quad", "cubic", "quart", "quint", "expo", "circ", "back", "elastic", "bounce" };
        private static readonly string[] ClassicRow1 = { "linear", "smooth", "exp" };
        private static readonly string[] ClassicRow2 = { "bounce", "step" };   // 2 hücre: üçüncü yer boş

        private readonly List<Cell> _cells = new List<Cell>();
        private readonly Timer _anim = new Timer();
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly ToolTip _tip = new ToolTip();
        private string _current = "linear";
        private int _hover = -1;
        private int _focus;
        private string _tipText = string.Empty;
        private int _headerTop;   // in / out / inOut başlık şeridinin üstü: Klasik satırlarının ALTINDA, Penner ailelerinin hemen üstünde
        private BezierEditor _bezier;
        private RoundButton _back;
        private Panel _bezierHost;

        public event EventHandler<CurveChoiceEventArgs> CurveChosen;
        public event EventHandler Cancelled;

        public EasingGallery()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleName = UiText.T("curve.galleryName");
            Build();
            Size = DefaultSize;
            _anim.Interval = UiTheme.GalleryFrameMs;
            _anim.Tick += (s, e) => Invalidate();
        }

        protected override Size DefaultSize
        {
            get
            {
                int rows = Rows;
                int w = Pad + UiTheme.GalleryLabelWidth + Columns * (UiTheme.GalleryCellWidth + UiTheme.Space1) + Pad - UiTheme.Space1 + UiTheme.Space1;
                int h = Pad + UiTheme.GalleryHeaderHeight + rows * (UiTheme.GalleryCellHeight + UiTheme.Space1) + Pad;
                return new Size(w, h);
            }
        }

        private static int Pad { get { return UiTheme.Space2; } }

        /// <summary>Izgara satırı: 2 klasik + 10 aile + son satır "Özel…".</summary>
        private const int Rows = 2 + 10 + 1;

        /// <summary>Seçili eğri (galeride vurgulanır). cubic-bezier(...) ise "Özel…" hücresi vurgulanır.</summary>
        public string Current
        {
            get { return _current; }
            set
            {
                _current = value ?? "linear";
                int i = IndexOf(_current);
                if (i >= 0) _focus = i;
                Invalidate();
            }
        }

        /// <summary>Hücre sayısı (5 klasik + 30 Penner + son hücre "Özel…" = 36).</summary>
        public int CellCount { get { return _cells.Count; } }

        /// <summary>i. hücrenin eğri adı (null = "Özel…").</summary>
        public string CellName(int index) { return _cells[index].Name; }

        /// <summary>i. hücrenin dikdörtgeni (denetim pikseli) — test ve tıklama için.</summary>
        public Rectangle CellRect(int index) { return _cells[index].Rect; }

        /// <summary>"in / out / inOut" başlık şeridinin dikdörtgeni (Klasik satırlarının altında) — test için.</summary>
        public Rectangle HeaderRect { get { return new Rectangle(ColumnLeft(0), _headerTop, ColumnLeft(Columns - 1) + UiTheme.GalleryCellWidth - ColumnLeft(0), UiTheme.GalleryHeaderHeight); } }

        public int FocusIndex { get { return _focus; } }
        public int HoverIndex { get { return _hover; } }
        public bool InBezierMode { get { return _bezierHost != null && _bezierHost.Visible; } }
        public BezierEditor Bezier { get { return _bezier; } }
        public string TipText { get { return _tipText; } }

        /// <summary>Üstüne gelinen hücreyi koddan ayarla (test; fareyi oraya götürmekle aynı).</summary>
        public void SetHover(int index)
        {
            if (index == _hover) return;
            _hover = index;
            RestartDot(index);
        }

        public int IndexOf(string name)
        {
            if (name == null) return -1;
            for (int i = 0; i < _cells.Count; i++) if (_cells[i].Name == name) return i;
            if (name.StartsWith("cubic-bezier", StringComparison.Ordinal)) return _cells.FindIndex(c => c.Name == null);
            return -1;
        }

        private void Build()
        {
            _cells.Clear();
            // Düzen: önce Klasik (başlıksız: linear/smooth/exp, bounce/step), sonra in/out/inOut başlığı, sonra Penner aileleri.
            // (Başlık Klasik'in üstündeyken 5 klasik hücre "in/out/inOut" gibi okunuyordu.)
            int y = Pad;
            int row = 0;
            Action<string[]> addRow = names =>
            {
                for (int c = 0; c < names.Length; c++)
                {
                    int x = ColumnLeft(c);
                    _cells.Add(new Cell { Name = names[c], Row = row, Col = c, Rect = new Rectangle(x, y, UiTheme.GalleryCellWidth, UiTheme.GalleryCellHeight) });
                }
                y += UiTheme.GalleryCellHeight + UiTheme.Space1;
                row++;
            };
            addRow(ClassicRow1);
            addRow(ClassicRow2);
            _headerTop = y;
            y += UiTheme.GalleryHeaderHeight;
            foreach (string f in FamilyNames)
            {
                string cap = char.ToUpperInvariant(f[0]) + f.Substring(1);
                addRow(new[] { "in" + cap, "out" + cap, "inOut" + cap });
            }
            // Son hücre: "Özel…" (3 sütun genişliğinde) — Bezier düzenleyiciyi açar
            int left = ColumnLeft(0), right = ColumnLeft(Columns - 1) + UiTheme.GalleryCellWidth;
            _cells.Add(new Cell { Name = null, Row = row, Col = 0, Rect = new Rectangle(left, y, right - left, UiTheme.GalleryCellHeight) });
        }

        private static int ColumnLeft(int col)
        {
            return Pad + UiTheme.GalleryLabelWidth + col * (UiTheme.GalleryCellWidth + UiTheme.Space1);
        }

        /// <summary>Satırdaki, sütuna en yakın hücrenin dizini (satır boşsa -1). Özel… 3 sütunu kapsar.</summary>
        private int NearestInRow(int row, int col)
        {
            int best = -1, bestD = int.MaxValue;
            for (int i = 0; i < _cells.Count; i++)
            {
                if (_cells[i].Row != row) continue;
                int d = row == Rows - 1 ? 0 : Math.Abs(_cells[i].Col - col);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public void ApplyTheme() { Invalidate(); }

        // ---------------------------------------------------------------- Seçim

        private void Choose(int index)
        {
            if (index < 0 || index >= _cells.Count) return;
            Cell cell = _cells[index];
            if (cell.Name == null) { ShowBezier(_current); return; }
            _current = cell.Name;
            Invalidate();
            var h = CurveChosen;
            if (h != null) h(this, new CurveChoiceEventArgs(cell.Name, true));
        }

        /// <summary>Hücreyi seçer (fare tıklamasıyla aynı yol).</summary>
        public void ChooseIndex(int index) { Choose(index); }

        /// <summary>Galeriyi Bezier düzenleyiciye çevirir (initial cubic-bezier değilse CSS "ease" ile başlar).</summary>
        public void ShowBezier(string initial)
        {
            if (_bezierHost == null)
            {
                _bezierHost = new Panel { Dock = DockStyle.Fill, Visible = false };
                _bezier = new BezierEditor { Dock = DockStyle.Top };
                _back = new RoundButton { Text = UiText.T("curve.back"), Kind = ButtonKind.Ghost, Dock = DockStyle.Top, Height = UiTheme.ButtonHeight, AccessibleName = UiText.T("curve.backName") };
                _back.Click += (s, e) => HideBezier();
                _bezier.ValueChanged += (s, e) => RaiseBezier(false);
                _bezier.ValueCommitted += (s, e) => RaiseBezier(true);
                _bezierHost.Controls.Add(_bezier);
                _bezierHost.Controls.Add(_back);
                Controls.Add(_bezierHost);
                UiTheme.Apply(_bezierHost);
            }
            _bezier.SetValue(initial);
            _bezierHost.Visible = true;
            _anim.Stop();
            Height = _back.Height + _bezier.Height;
            Invalidate();
        }

        private void HideBezier()
        {
            if (_bezierHost != null) _bezierHost.Visible = false;
            Height = DefaultSize.Height;
            Focus();
            Invalidate();
        }

        private void RaiseBezier(bool final)
        {
            _current = _bezier.Value;
            var h = CurveChosen;
            if (h != null) h(this, new CurveChoiceEventArgs(_current, false));
            // Bırakılınca da galeri AÇIK kalır (daha çok ayar yapılabilir); kapanışı Esc/dışarı tık verir
        }

        // ---------------------------------------------------------------- Fare ve klavye

        private int HitCell(Point p)
        {
            for (int i = 0; i < _cells.Count; i++) if (_cells[i].Rect.Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (InBezierMode) return;
            int i = HitCell(e.Location);
            if (i != _hover) { SetHover(i); Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHover(-1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || InBezierMode) return;
            Focus();
            int i = HitCell(e.Location);
            if (i >= 0) { _focus = i; Choose(i); }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: case Keys.Enter: case Keys.Escape: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                if (InBezierMode) { HideBezier(); return; }
                var c = Cancelled;
                if (c != null) c(this, EventArgs.Empty);
                return;
            }
            if (InBezierMode) return;
            Cell cur = _cells[_focus];
            int next = _focus;
            switch (e.KeyCode)
            {
                case Keys.Left:
                    if (cur.Row < Rows - 1) { int l = _cells.FindIndex(c => c.Row == cur.Row && c.Col == cur.Col - 1); if (l >= 0) next = l; }
                    break;
                case Keys.Right:
                    if (cur.Row < Rows - 1) { int r = _cells.FindIndex(c => c.Row == cur.Row && c.Col == cur.Col + 1); if (r >= 0) next = r; }
                    break;
                case Keys.Up:
                    if (cur.Row > 0) { int u = NearestInRow(cur.Row - 1, cur.Row == Rows - 1 ? 1 : cur.Col); if (u >= 0) next = u; }
                    break;
                case Keys.Down:
                    if (cur.Row < Rows - 1) { int d = NearestInRow(cur.Row + 1, cur.Col); if (d >= 0) next = d; }
                    break;
                case Keys.Enter: e.Handled = true; Choose(_focus); return;
                default: return;
            }
            e.Handled = true;
            if (next != _focus) { _focus = next; RestartDot(next); }
        }

        protected override void OnGotFocus(EventArgs e) { RestartDot(_focus); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { if (_hover < 0) _anim.Stop(); Invalidate(); base.OnLostFocus(e); }

        /// <summary>Nokta animasyonunu (yeniden) başlatır ve ipucunu günceller.</summary>
        private void RestartDot(int index)
        {
            int shown = _hover >= 0 ? _hover : (Focused ? _focus : -1);
            string name = shown >= 0 ? _cells[shown].Name : null;
            _tipText = shown < 0 ? string.Empty : name == null ? UiText.T("curve.customTip") : name + ": " + EngineText.Of(Easing.DescribeText(name));
            _tip.SetToolTip(this, _tipText);
            if (shown >= 0 && name != null && !InBezierMode) { _clock.Restart(); _anim.Start(); }
            else _anim.Stop();
            Invalidate();
        }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(UiTheme.Surface);
            if (InBezierMode) return;
            RoundRect.Smooth(g);

            // sütun başlıkları
            string[] heads = { "in", "out", "inOut" };
            for (int c = 0; c < Columns; c++)
            {
                var r = new Rectangle(ColumnLeft(c), _headerTop, UiTheme.GalleryCellWidth, UiTheme.GalleryHeaderHeight);
                TextRenderer.DrawText(g, heads[c], UiTheme.CaptionFont, r, UiTheme.MutedText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            for (int row = 0; row < Rows; row++)
            {
                Rectangle first = _cells[NearestInRow(row, 0)].Rect;
                string label = row == 0 ? UiText.T("curve.classic") : row == 1 ? string.Empty : row == Rows - 1 ? UiText.T("curve.custom") : FamilyNames[row - 2];
                var lr = new Rectangle(Pad, first.Top, UiTheme.GalleryLabelWidth - UiTheme.Space1, first.Height);
                TextRenderer.DrawText(g, label, UiTheme.CaptionFont, lr, UiTheme.MutedText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }

            double elapsed = _clock.IsRunning ? _clock.ElapsedMilliseconds % (UiTheme.GalleryDotTravelMs + UiTheme.GalleryDotHoldMs) : 0;
            double dotU = Math.Min(1.0, elapsed / UiTheme.GalleryDotTravelMs);

            for (int i = 0; i < _cells.Count; i++) DrawCell(g, i, dotU);
        }

        private void DrawCell(Graphics g, int index, double dotU)
        {
            Cell cell = _cells[index];
            bool selected = cell.Name != null ? cell.Name == _current : (_current != null && _current.StartsWith("cubic-bezier", StringComparison.Ordinal));
            bool hot = index == _hover || (Focused && index == _focus);
            RectangleF body = cell.Rect;
            Color fill = selected ? UiTheme.WithOpacity(UiTheme.Accent, UiTheme.ScrubFillOpacity) : hot ? UiTheme.SurfaceHover : UiTheme.InputBackground;
            RoundRect.Fill(g, body, UiTheme.RadiusSmall, fill);
            RoundRect.Stroke(g, body, UiTheme.RadiusSmall, selected || (Focused && index == _focus) ? UiTheme.Accent : UiTheme.Border,
                selected ? UiTheme.InputFocusBorderWidth : UiTheme.InputBorderWidth);

            if (cell.Name == null)
            {
                TextRenderer.DrawText(g, UiText.T("curve.customMore"), UiTheme.CaptionFont, cell.Rect, selected ? UiTheme.Text : UiTheme.MutedText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                return;
            }

            var plot = new RectangleF(body.Left + UiTheme.Space2, body.Top + UiTheme.Space1 + 2, body.Width - 2 * UiTheme.Space2, body.Height - 2 * (UiTheme.Space1 + 2));
            CurveDrawing.Draw(g, cell.Name, plot, selected ? UiTheme.Accent : UiTheme.Text, UiTheme.InputFocusBorderWidth, true);

            if (hot)
            {
                double lo, hi;
                CurveDrawing.Range(cell.Name, out lo, out hi);
                PointF p = CurveDrawing.PointAt(cell.Name, plot, dotU, lo, hi);
                float d = UiTheme.GalleryDotSize;
                using (var brush = new SolidBrush(UiTheme.Accent)) g.FillEllipse(brush, p.X - d / 2f, p.Y - d / 2f, d, d);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _anim.Dispose(); _tip.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Galeriyi tutan açılır pencere (kenarlıksız, 1 px Border çerçeveli): başka yere tıklayınca/Esc ile kapanır.
    /// Seçim handler'a bildirilir; galeri son seçimde (Bezier dışında) kendiliğinden kapanır.
    /// </summary>
    public sealed class EasingPopup : Form
    {
        private readonly EasingGallery _gallery = new EasingGallery();
        private bool _closing;

        public EasingGallery Gallery { get { return _gallery; } }

        public event EventHandler<CurveChoiceEventArgs> CurveChosen;

        private EasingPopup(string current)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = false;
            Padding = new Padding(1);
            AccessibleName = UiText.T("curve.galleryWindow");
            _gallery.Location = new Point(1, 1);   // Dock değil: galeri Bezier kipinde boyunu değiştirir, pencere ona uyar
            _gallery.Current = current;
            Controls.Add(_gallery);
            ClientSize = new Size(_gallery.Width + 2, _gallery.Height + 2);
            _gallery.CurveChosen += (s, e) =>
            {
                var h = CurveChosen;
                if (h != null) h(this, e);
                if (e.Final) CloseSoon();
            };
            _gallery.Cancelled += (s, e) => CloseSoon();
            _gallery.SizeChanged += (s, e) => ClientSize = new Size(_gallery.Width + 2, _gallery.Height + 2);
            UiTheme.Apply(this);
            BackColor = UiTheme.Border;   // 1 px çerçeve (Padding'in gösterdiği zemin)
        }

        /// <summary>Galeriyi anchor'ın altında (sığmazsa üstünde) açar. current: şimdiki eğri.</summary>
        public static EasingPopup Open(Control anchor, string current, EventHandler<CurveChoiceEventArgs> handler)
        {
            var popup = new EasingPopup(current);
            if (handler != null) popup.CurveChosen += handler;
            Point below = anchor.PointToScreen(new Point(0, anchor.Height + UiTheme.Space1));
            Rectangle area = Screen.FromControl(anchor).WorkingArea;
            int x = Math.Max(area.Left, Math.Min(area.Right - popup.Width, below.X + anchor.Width - popup.Width));
            int y = below.Y;
            if (y + popup.Height > area.Bottom) y = Math.Max(area.Top, anchor.PointToScreen(Point.Empty).Y - popup.Height - UiTheme.Space1);
            popup.Location = new Point(x, y);
            Form owner = anchor.FindForm();
            if (owner != null) popup.Show(owner); else popup.Show();
            popup._gallery.Focus();
            return popup;
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            CloseSoon();
        }

        private void CloseSoon()
        {
            if (_closing || IsDisposed) return;
            _closing = true;
            // olay işleyicinin içinden kapatmak yerine mesaj döngüsüne bırak
            BeginInvoke(new Action(() => { if (!IsDisposed) Close(); }));
        }
    }
}
