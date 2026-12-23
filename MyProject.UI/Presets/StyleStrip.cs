using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Presets
{
    /// <summary>Bir hızlı stil kartına tıklandı.</summary>
    public sealed class StyleRequestedEventArgs : EventArgs
    {
        public StyleRequestedEventArgs(string styleName) { StyleName = styleName; }
        /// <summary>Efektin üst bilgisindeki stil adı (applyStyle komutundaki "style").</summary>
        public string StyleName { get; private set; }
    }

    /// <summary>🎲 Zar düğmesine basıldı: bu tohumla zar atılmalı (randomizeParams komutundaki "seed").</summary>
    public sealed class DiceRequestedEventArgs : EventArgs
    {
        public DiceRequestedEventArgs(int seed) { Seed = seed; }
        public int Seed { get; private set; }
    }

    /// <summary>
    /// Hızlı stil şeridi: üstte "Hızlı stiller" başlığı ve sağda 🎲 Zar düğmesi, altında stil başına bir kart
    /// (96×54 küçük resim + ad). Kartlar yan yana dizilir, sığmayana alt satıra geçer. Küçük resimler arka planda üretilir (StyleThumbs).
    /// Şerit yalnız OLAY verir; stili/zarı kim uygulayacaksa (komut göndererek ya da yerel) olayı dinler.
    /// </summary>
    internal sealed class StyleStrip : Control, IThemeContainer
    {
        private readonly List<StyleCard> _cards = new List<StyleCard>();
        private readonly IconButton _dice = new IconButton { Glyph = IconGlyphs.Dice, ToolTipText = UiText.T("styles.diceTip") };
        private EffectDescriptor _descriptor;
        private int _diceSeed;

        public event EventHandler<StyleRequestedEventArgs> StyleRequested;
        public event EventHandler<DiceRequestedEventArgs> DiceRequested;

        public StyleStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Dock = DockStyle.Top;
            AccessibleName = UiText.T("styles.title");
            Controls.Add(_dice);
            _dice.Click += (s, e) =>
            {
                _diceSeed++;
                var h = DiceRequested;
                if (h != null) h(this, new DiceRequestedEventArgs(_diceSeed));
            };
        }

        /// <summary>Editörün sağ paneli (G98 Aşama 2): stiller küçük resimsiz, yalnız adı yazan alçak düğmelerdir; ayarlar yukarıda kalır.</summary>
        public bool Compact { get; set; }

        /// <summary>Compact: dolu gösterilen (efektin şu anki değerleriyle aynı olan) stilin adı; yoksa null.</summary>
        public string Current
        {
            get { StyleCard c = _cards.Find(x => x.Current); return c == null ? null : c.StyleName; }
            set { foreach (StyleCard c in _cards) c.Current = c.StyleName == value; }
        }

        public IconButton DiceButton { get { return _dice; } }
        public IList<StyleCard> Cards { get { return _cards; } }

        /// <summary>Zar tohum sayacını başlatır (her Bind'da değil: aynı efekt üstünde art arda basışlar farklı tohum alsın).</summary>
        public int DiceSeed { get { return _diceSeed; } set { _diceSeed = value; } }

        public void ApplyTheme() { Invalidate(); }

        /// <summary>Şeridi efektin stilleriyle kurar. Stili olmayan ve zarı olmayan efektte şerit gizlenir (yüksekliği 0).</summary>
        public void Bind(EffectDescriptor d, Func<EffectStyle, string> valuesOf)
        {
            _descriptor = d;
            foreach (var c in _cards) { Controls.Remove(c); c.Dispose(); }
            _cards.Clear();
            bool hasDice = false;
            foreach (EffectParam p in d.Params) if (p.HasDice) hasDice = true;
            _dice.Visible = hasDice;
            foreach (EffectStyle s in d.Styles)
            {
                var card = new StyleCard(s.Name, EffectText.Style(d, s)) { Compact = Compact };
                string name = s.Name;
                card.Click += (o, e) =>
                {
                    var h = StyleRequested;
                    if (h != null) h(this, new StyleRequestedEventArgs(name));
                };
                _cards.Add(card);
                Controls.Add(card);
                if (Compact) continue;
                string key = StyleThumbs.KeyOf(d, name);
                Bitmap ready = StyleThumbs.TryGet(key);
                if (ready != null) card.Thumb = ready;
                else
                {
                    StyleCard target = card;
                    StyleThumbs.Request(d, name, valuesOf(s), this, () =>
                    {
                        if (IsDisposed || target.IsDisposed) return;
                        target.Thumb = StyleThumbs.TryGet(key);
                    });
                }
            }
            Visible = d.Styles.Count > 0 || hasDice;
            RelayoutHeight();
        }

        public bool HasContent { get { return _descriptor != null && (_cards.Count > 0 || _dice.Visible); } }

        private int HeaderHeight { get { return UiTheme.ControlHeight; } }

        /// <summary>Verilen genişlikte şeridin gereken yüksekliği.</summary>
        public int HeightForWidth(int width)
        {
            if (!HasContent) return 0;
            int h = HeaderHeight;
            if (Compact) return h + FlowPills(width, false) + UiTheme.Space2;
            if (_cards.Count > 0)
            {
                int perRow = Math.Max(1, (width + UiTheme.Space2) / (UiTheme.StyleCardWidth + UiTheme.Space2));
                int rows = (_cards.Count + perRow - 1) / perRow;
                h += rows * StyleCard.CardHeight + (rows - 1) * UiTheme.Space2 + UiTheme.Space1;
            }
            return h + UiTheme.Space2;
        }

        /// <summary>Düğmeleri soldan sağa dizer, sığmayan alt satıra geçer; toplam yüksekliği döndürür.</summary>
        private int FlowPills(int width, bool place)
        {
            int x = 0, y = 0, h = UiTheme.ControlHeight;
            foreach (StyleCard c in _cards)
            {
                int w = Math.Min(Math.Max(1, width), FitText.Width(c.Text, UiTheme.BodyFont) + 2 * UiTheme.Space3);
                if (x > 0 && x + w > width) { x = 0; y += h + UiTheme.Space1; }
                if (place) c.SetBounds(x, HeaderHeight + y, w, h);
                x += w + UiTheme.Space1;
            }
            return _cards.Count == 0 ? 0 : y + h;
        }

        private void RelayoutHeight()
        {
            int h = HeightForWidth(Width);
            if (Height != h) Height = h;
            PerformLayout();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int h = HeightForWidth(Width);
            if (h != Height && Dock == DockStyle.Top) { Height = h; }
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            _dice.Location = new Point(Width - _dice.Width, (HeaderHeight - _dice.Height) / 2);
            if (Compact) { FlowPills(Width, true); return; }
            int perRow = Math.Max(1, (Width + UiTheme.Space2) / (UiTheme.StyleCardWidth + UiTheme.Space2));
            for (int i = 0; i < _cards.Count; i++)
            {
                int row = i / perRow, col = i % perRow;
                _cards[i].SetBounds(col * (UiTheme.StyleCardWidth + UiTheme.Space2), HeaderHeight + UiTheme.Space1 + row * (StyleCard.CardHeight + UiTheme.Space2),
                    UiTheme.StyleCardWidth, StyleCard.CardHeight);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(RoundRect.ParentBack(this));
            if (!HasContent) return;
            TextRenderer.DrawText(e.Graphics, UiText.T("styles.title"), UiTheme.BoldFont, new Rectangle(0, 0, Math.Max(0, Width - _dice.Width - UiTheme.Space2), HeaderHeight), UiTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Tek hızlı stil kartı: yuvarlak köşeli küçük resim + altında ad. Üstüne gelince çerçeve vurgu rengine döner.</summary>
    internal sealed class StyleCard : Control, IThemeAware
    {
        private Bitmap _thumb;
        private bool _hover;
        private bool _pressed;

        /// <summary>Kartın toplam yüksekliği: küçük resim + ad satırı.</summary>
        public static int CardHeight { get { return UiTheme.StyleCardImageHeight + UiTheme.ControlHeight * 2 / 3; } }

        /// <param name="name">Komuta giden asıl ad.</param>
        /// <param name="shown">Kartta görünen ad (etkin dilde).</param>
        public StyleCard(string name, string shown)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick, false);   // Click'i kendi OnMouseUp'ımız tetikler (RoundButton ile aynı: iki kez tetiklenmesin, gerçek fare yolunda da çalışsın)
            StyleName = name;
            Text = shown;
            AccessibleName = UiText.F("styles.name", shown);
            AccessibleRole = AccessibleRole.PushButton;
            Cursor = Cursors.Hand;
            TabStop = true;
            new ToolTip().SetToolTip(this, UiText.F("styles.applyTip", shown));
        }

        public string StyleName { get; private set; }

        /// <summary>Küçük resimsiz alçak düğme.</summary>
        public bool Compact { get; set; }
        private bool _current;
        public bool Current { get { return _current; } set { if (_current == value) return; _current = value; AccessibleDescription = value ? UiText.T("styles.current") : null; Invalidate(); } }

        /// <summary>Küçük resim (önbelleğe ait; dispose edilmez). Henüz yoksa kart boş zeminle görünür.</summary>
        public Bitmap Thumb { get { return _thumb; } set { _thumb = value; Invalidate(); } }

        public bool HasThumb { get { return _thumb != null; } }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool fire = _pressed && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location);
            _pressed = false;
            base.OnMouseUp(e);
            Invalidate();
            if (fire) OnClick(EventArgs.Empty);
        }
        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Enter || keyData == Keys.Space || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            if (Compact)
            {
                var pill = new RectangleF(0, 0, Width, Height);
                RoundRect.Fill(g, pill, UiTheme.Radius, _current ? UiTheme.Text : _hover || _pressed ? UiTheme.SurfaceHover : UiTheme.SurfaceRaised);
                if (Focused && ShowFocusCues) RoundRect.Stroke(g, pill, UiTheme.Radius, UiTheme.Accent, UiTheme.FocusRingWidth);
                TextRenderer.DrawText(g, Text, UiTheme.BodyFont, ClientRectangle, _current ? UiTheme.Surface : UiTheme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                return;
            }
            var imageRect = new RectangleF(0, 0, Width - 1, UiTheme.StyleCardImageHeight - 1);
            RoundRect.Fill(g, imageRect, UiTheme.Radius, UiTheme.SurfaceRaised);
            if (_thumb != null)
            {
                using (GraphicsPath clip = RoundRect.Path(imageRect, UiTheme.Radius))
                {
                    GraphicsState state = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(_thumb, Rectangle.Round(imageRect));
                    g.Restore(state);
                }
            }
            Color border = _pressed ? UiTheme.AccentHover : (_hover || Focused ? UiTheme.Accent : UiTheme.Border);
            RoundRect.Stroke(g, imageRect, UiTheme.Radius, border, _hover || Focused ? 2f : 1f);
            TextRenderer.DrawText(g, Text, UiTheme.CaptionFont, new Rectangle(0, UiTheme.StyleCardImageHeight, Width, Height - UiTheme.StyleCardImageHeight),
                _hover ? UiTheme.Text : UiTheme.MutedText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }
}
