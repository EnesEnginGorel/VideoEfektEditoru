using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Kitin TEK yuvarlak metin kutusu (arama, ad, açıklama, dosya yolu): çerçeve bu kontrolün, içinde kenarlıksız TextBox durur.
    /// Odakta çerçeve Accent olur. Boşken soluk ipucu yazısı (PlaceholderText) gösterilir; Multiline ile çok satırlı, ReadOnly ile salt-okunur olur.
    /// İpucu, TextBox'ın üstünde duran bir Label'dır (yazınca gizlenir, tıklanınca kutuya odaklanır): EM_SETCUEBANNER çok satırlı
    /// kutuda çalışmaz ve DrawToBitmap'te görünmez, Label ikisinde de görünür.
    /// Olaylar: TextChanged (yazarak ya da koddan), KeyDown (iç kutunun tuşları). Önceki üç ayrı kutunun (RoundTextBox,
    /// LibrarySearchBox, bu) yerine geçer.
    /// </summary>
    [DefaultEvent("TextChanged")]
    public class RoundInputBox : UserControl, IThemeAware
    {
        private readonly TextBox _text = new TextBox();
        private string _glyph = string.Empty;
        private readonly Label _placeholder = new Label { AutoSize = false, Cursor = Cursors.IBeam, TextAlign = ContentAlignment.MiddleLeft };

        public RoundInputBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            _text.BorderStyle = BorderStyle.None;
            _text.GotFocus += (s, e) => Invalidate();
            _text.LostFocus += (s, e) => Invalidate();
            _text.TextChanged += (s, e) => { UpdatePlaceholder(); OnTextChanged(EventArgs.Empty); };
            _text.KeyDown += (s, e) => OnKeyDown(e);
            _placeholder.Click += (s, e) => _text.Focus();
            Controls.Add(_text);
            Controls.Add(_placeholder);
            _placeholder.BringToFront();   // WinForms'ta koleksiyonun BAŞINDAKİ kontrol en üsttedir: ipucu TextBox'ın üstüne çıksın
            AccessibleRole = AccessibleRole.Text;
            UpdatePlaceholder();
            ApplyTheme();
            Height = UiTheme.ControlHeight;
            LayoutParts();
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth, UiTheme.ControlHeight); } }

        [Browsable(true), EditorBrowsable(EditorBrowsableState.Always), DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public override string Text
        {
            get { return _text.Text; }
            set { _text.Text = value ?? string.Empty; }
        }

        /// <summary>Boşken gösterilen soluk ipucu ("Ara…").</summary>
        [DefaultValue("")]
        public string PlaceholderText
        {
            get { return _placeholder.Text; }
            set { _placeholder.Text = value ?? string.Empty; UpdatePlaceholder(); }
        }

        /// <summary>Kutunun başındaki soluk simge (ör. arama büyüteci, IconGlyphs.Search); boş = simge yok.</summary>
        [DefaultValue("")]
        public string Glyph
        {
            get { return _glyph; }
            set { _glyph = value ?? string.Empty; LayoutParts(); Invalidate(); }
        }

        /// <summary>İpucu şu an görünüyor mu (test için).</summary>
        internal bool PlaceholderVisible { get { return _placeholder.Visible; } }

        [DefaultValue(32767)]
        public int MaxLength { get { return _text.MaxLength; } set { _text.MaxLength = value; } }

        /// <summary>Çok satırlı mı (yüksekliği ayarla; yazı satır sonunda kaydırılır).</summary>
        [DefaultValue(false)]
        public bool Multiline
        {
            get { return _text.Multiline; }
            set
            {
                _text.Multiline = value;
                _text.WordWrap = value;
                _placeholder.TextAlign = value ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft;
                LayoutParts();
            }
        }

        [DefaultValue(false)]
        public bool ReadOnly { get { return _text.ReadOnly; } set { _text.ReadOnly = value; } }

        /// <summary>İç metin kutusu (olay bağlama, odak ve test için).</summary>
        [Browsable(false)]
        public TextBox InnerTextBox { get { return _text; } }

        public void SelectAll() { _text.SelectAll(); }

        public void ApplyTheme()
        {
            _text.BackColor = UiTheme.InputBackground;
            _text.ForeColor = UiTheme.Text;
            _text.Font = UiTheme.BodyFont;
            _placeholder.BackColor = UiTheme.InputBackground;
            _placeholder.ForeColor = UiTheme.MutedText;
            _placeholder.Font = UiTheme.BodyFont;
            Invalidate();
        }

        public new bool Focus() { return _text.Focus(); }

        private void UpdatePlaceholder()
        {
            _placeholder.Visible = _text.TextLength == 0 && _placeholder.Text.Length > 0;
        }

        // ---------------------------------------------------------------- Yerleşim ve çizim

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutParts();
        }

        private void LayoutParts()
        {
            int side = UiTheme.Space2;
            if (_text.Multiline)
            {
                int top = UiTheme.Space1 + 2;
                _text.SetBounds(side, top, Math.Max(10, Width - 2 * side), Math.Max(10, Height - 2 * top));
                _placeholder.SetBounds(side, top, _text.Width, _text.Font.Height);
            }
            else
            {
                int left = _glyph.Length > 0 ? side + UiTheme.InputGlyphWidth : side;
                _text.Width = Math.Max(10, Width - left - side);
                _text.Location = new Point(left, (Height - _text.Height) / 2);
                _placeholder.SetBounds(left, _text.Top, _text.Width, _text.Height);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _text.Focus();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            _text.Enabled = Enabled;
            Invalidate();
        }

        protected override void OnParentBackColorChanged(EventArgs e) { Invalidate(); base.OnParentBackColorChanged(e); }

        private const int WM_PRINT = 0x0317;

        /// <summary>
        /// DrawToBitmap (WM_PRINT) çocuk pencereleri ters z-sırasıyla çizer: öndeki ipucu Label'ı TextBox'ın ALTINDA kalır ve PNG'de
        /// görünmez (gerçek ekranda doğru). WM_PRINT'te ipucunu çocuklardan sonra kendimiz çizeriz; ekran çiziminde bu yola girilmez.
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_PRINT && m.WParam != IntPtr.Zero && _placeholder.Visible)
            {
                using (Graphics g = Graphics.FromHdc(m.WParam))
                {
                    var flags = TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis
                                | (_text.Multiline ? TextFormatFlags.Top : TextFormatFlags.VerticalCenter);
                    TextRenderer.DrawText(g, _placeholder.Text, _placeholder.Font, _placeholder.Bounds, UiTheme.MutedText, UiTheme.InputBackground, flags);
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            var box = new RectangleF(0, 0, Width, Height);
            Color back = Enabled ? UiTheme.InputBackground : UiTheme.Blend(UiTheme.InputBackground, RoundRect.ParentBack(this), 0.5);
            RoundRect.Fill(g, box, UiTheme.RadiusSmall, back);
            if (_glyph.Length > 0)
                TextRenderer.DrawText(g, _glyph, UiTheme.IconFont(UiTheme.IconGlyphSmallSize), new Rectangle(UiTheme.Space2, 0, UiTheme.InputGlyphWidth, Height), UiTheme.MutedText, back,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            bool focused = _text.Focused;
            RoundRect.Stroke(g, box, UiTheme.RadiusSmall, focused ? UiTheme.Accent : UiTheme.Border,
                focused ? UiTheme.InputFocusBorderWidth : UiTheme.InputBorderWidth);
        }
    }
}
