using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Yuvarlak köşeli kart: SurfaceRaised zemin, iç boşluk Space3, isteğe bağlı başlık (HeaderText) ve sağda başlık eylemleri.
    /// Collapsible ise başlığa tıklayınca içerik gizlenir/açılır (ok işareti döner). İçine konulan kontroller de temaya girer (IThemeContainer).
    /// </summary>
    [DefaultEvent("CollapsedChanged")]
    public class CardPanel : Panel, IThemeContainer
    {
        private string _headerText = string.Empty;
        private bool _collapsible;
        private bool _collapsed;
        private int _expandedHeight;
        private bool _headerHover;
        private readonly List<Control> _actions = new List<Control>();
        private readonly List<Control> _hiddenByCollapse = new List<Control>();

        /// <summary>Daraltma durumu değişti.</summary>
        public event EventHandler CollapsedChanged;

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            ApplyTheme();
            UpdatePadding();
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth, UiTheme.ControlHeight * 4); } }

        /// <summary>Kart başlığı; boşsa başlık şeridi yoktur.</summary>
        [DefaultValue("")]
        public string HeaderText
        {
            get { return _headerText; }
            set { _headerText = value ?? string.Empty; UpdatePadding(); PositionActions(); Invalidate(); }
        }

        /// <summary>Başlığa tıklayınca içerik gizlensin mi?</summary>
        [DefaultValue(false)]
        public bool Collapsible
        {
            get { return _collapsible; }
            set
            {
                if (_collapsible == value) return;
                _collapsible = value;
                SetStyle(ControlStyles.Selectable, value);
                TabStop = value;
                if (!value && _collapsed) Collapsed = false;
                PositionActions();
                Invalidate();
            }
        }

        /// <summary>İçerik gizli mi (yalnız Collapsible iken anlamlı).</summary>
        [DefaultValue(false)]
        public bool Collapsed
        {
            get { return _collapsed; }
            set
            {
                if (_collapsed == value) return;
                if (value && !_collapsible) return;
                _collapsed = value;
                ApplyCollapse();
                Invalidate();
                var h = CollapsedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        /// <summary>Başlık şeridinin yüksekliği (başlık yoksa 0).</summary>
        public int HeaderHeight { get { return _headerText.Length == 0 ? 0 : UiTheme.ControlHeight; } }

        /// <summary>Başlığın sağına bir eylem kontrolü (ör. küçük Ghost düğme) ekler; sağdan sola dizilir.</summary>
        public void AddHeaderAction(Control action)
        {
            if (action == null) throw new ArgumentNullException("action");
            _actions.Add(action);
            Controls.Add(action);
            PositionActions();
        }

        public void ApplyTheme()
        {
            BackColor = UiTheme.SurfaceRaised;
            ForeColor = UiTheme.Text;
            Invalidate();
        }

        // ---------------------------------------------------------------- Yerleşim

        private void UpdatePadding()
        {
            int top = HeaderHeight == 0 ? UiTheme.Space3 : HeaderHeight + UiTheme.Space1;
            Padding = new Padding(UiTheme.Space3, top, UiTheme.Space3, UiTheme.Space3);
        }

        private void PositionActions()
        {
            // Eylem, kartın yuvarlak üst köşesine binmesin: yukarıdan en az Radius/2 içeride durur (yükseklik ona göre kısılır).
            // Sağ kenar boşluğu (Space3) zaten köşe yarıçapından büyük.
            int maxHeight = Math.Max(1, HeaderHeight - UiTheme.Radius);
            int x = Width - UiTheme.Space3;
            foreach (Control a in _actions)
            {
                if (a.Height > maxHeight) a.Height = maxHeight;
                x -= a.Width;
                a.Location = new Point(x, (HeaderHeight - a.Height) / 2);
                x -= UiTheme.Space1;
                a.BringToFront();
            }
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            PositionActions();
        }

        private void ApplyCollapse()
        {
            if (_collapsed)
            {
                _expandedHeight = Height;
                _hiddenByCollapse.Clear();
                foreach (Control c in Controls)
                {
                    if (_actions.Contains(c) || !c.Visible) continue;
                    _hiddenByCollapse.Add(c);
                    c.Visible = false;
                }
                if (!AutoSize) Height = HeaderHeight + UiTheme.Space1;
            }
            else
            {
                foreach (Control c in _hiddenByCollapse) c.Visible = true;
                _hiddenByCollapse.Clear();
                if (!AutoSize && _expandedHeight > 0) Height = _expandedHeight;
            }
        }

        // ---------------------------------------------------------------- Etkileşim

        private Rectangle HeaderRect { get { return new Rectangle(0, 0, Width, HeaderHeight); } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_collapsible && e.Button == MouseButtons.Left && HeaderRect.Contains(e.Location))
            {
                Focus();
                Collapsed = !_collapsed;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool over = _collapsible && HeaderRect.Contains(e.Location);
            if (over != _headerHover) { _headerHover = over; Cursor = over ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_headerHover) { _headerHover = false; Cursor = Cursors.Default; Invalidate(); }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return (_collapsible && (keyData == Keys.Space || keyData == Keys.Enter)) || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_collapsible && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)) { Collapsed = !_collapsed; e.Handled = true; }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Köşelerin dışı ebeveyn rengi, içi kart rengi (düz Panel olsaydı kare köşeli dolardı)
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            var body = new RectangleF(0, 0, Width, Height);
            RoundRect.Fill(g, body, UiTheme.Radius, UiTheme.SurfaceRaised);
            // Açık temada kart zemini (SurfaceRaised) ile sayfa yüzeyi (Surface) ikisi de beyaz: ince Border kartı ayırır.
            // Koyu temada yüzey tonları zaten farklı, kenar çizilmez.
            if (UiTheme.Current == ThemeKind.Light)
                RoundRect.Stroke(g, body, UiTheme.Radius, UiTheme.Border, UiTheme.InputBorderWidth);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_headerText.Length == 0) return;
            Graphics g = e.Graphics;
            RoundRect.Smooth(g);

            int x = UiTheme.Space3;
            if (_collapsible)
            {
                DrawArrow(g, new Rectangle(x, (HeaderHeight - UiTheme.CollapseArrowSize) / 2, UiTheme.CollapseArrowSize, UiTheme.CollapseArrowSize), _collapsed);
                x += UiTheme.CollapseArrowSize + UiTheme.Space2;
            }
            int right = Width - UiTheme.Space3;
            foreach (Control a in _actions) right = Math.Min(right, a.Left - UiTheme.Space1);
            var textRect = new Rectangle(x, 0, Math.Max(0, right - x), HeaderHeight);
            TextRenderer.DrawText(g, _headerText, UiTheme.BoldFont, textRect, _headerHover ? UiTheme.Accent : UiTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            if (_collapsible && Focused && ShowFocusCues)
                RoundRect.Stroke(g, new RectangleF(UiTheme.FocusRingWidth, UiTheme.FocusRingWidth, Width - 2 * UiTheme.FocusRingWidth, HeaderHeight - UiTheme.FocusRingWidth),
                    UiTheme.Radius, UiTheme.Accent, UiTheme.FocusRingWidth);
        }

        /// <summary>Açıkken aşağı (▾), kapalıyken sağa (▸) bakan üçgen.</summary>
        private static void DrawArrow(Graphics g, Rectangle box, bool collapsed)
        {
            PointF[] pts;
            float cx = box.Left + box.Width / 2f, cy = box.Top + box.Height / 2f, h = box.Width / 2f;
            if (collapsed) pts = new[] { new PointF(cx - h / 2f, cy - h), new PointF(cx + h / 2f, cy), new PointF(cx - h / 2f, cy + h) };
            else pts = new[] { new PointF(cx - h, cy - h / 2f), new PointF(cx + h, cy - h / 2f), new PointF(cx, cy + h / 2f) };
            using (var brush = new SolidBrush(UiTheme.MutedText)) g.FillPolygon(brush, pts);
        }
    }
}
