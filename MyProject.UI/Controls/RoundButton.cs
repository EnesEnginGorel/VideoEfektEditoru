using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>Düğmenin rolü: Primary = ekrandaki tek ana eylem (en çok bir tane), Secondary = sıradan, Ghost = çerçevesiz, Danger = silme gibi,
    /// Strong = bir panelin kendi son adımı ("Koy (12 yer)"): seçili çip gibi yazı renginde dolu, vurgu rengi kullanmaz.</summary>
    public enum ButtonKind { Primary, Secondary, Ghost, Danger, Strong }

    /// <summary>
    /// Yuvarlak köşeli, düz (gölgesiz) modern düğme. Durumlar: normal / üstünde / basılı (%10 koyu) / devre dışı (%40 görünür) /
    /// klavye odağı (Accent halka). Renk ve ölçüler yalnız UiTheme'den; köşelerin dışı ebeveynin zemin rengiyle doldurulur.
    /// </summary>
    public class RoundButton : Button, IThemeAware
    {
        private ButtonKind _kind = ButtonKind.Secondary;
        private bool _hover;
        private bool _pressed;
        private bool _forceRing;

        public RoundButton()
        {
            // StandardClick AÇILMAZ (G35, "Oynat'a basınca hiçbir şey olmuyor"): Button, UserPaint iken Click'i kendi OnMouseUp'ında
            // zaten tetikler; StandardClick de açıksa Control.WmMouseUp bir kez daha tetikler → gerçek fare tıkında Click İKİ kez
            // (Oynat → hemen Durdur, Geri Al → iki adım). PerformClick/klavye tek yoldan geçtiği için testlerde görünmüyordu.
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick, false);
            TabStop = true;
            Font = UiTheme.BodyFont;
            Cursor = Cursors.Hand;
            TextImageRelation = TextImageRelation.ImageBeforeText;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.ButtonWidth, UiTheme.ControlHeight); } }

        /// <summary>Düğmenin rolü (renk takımı).</summary>
        [DefaultValue(ButtonKind.Secondary)]
        public ButtonKind Kind
        {
            get { return _kind; }
            set { if (_kind == value) return; _kind = value; Invalidate(); }
        }

        private bool _quiet;

        /// <summary>G98: yazı soluk çizilir: düğme eylem değil DURUM bildirir ("Kaydedildi"). Yalnız Ghost ile kullanılır.</summary>
        [DefaultValue(false)]
        public bool Quiet
        {
            get { return _quiet; }
            set { if (_quiet == value) return; _quiet = value; Invalidate(); }
        }

        private string _leadingGlyph = string.Empty;

        /// <summary>G88: yazının solundaki simge (simge yazı tipinden glif); yazıyla aynı renkte çizilir. Boş = yalnız yazı.</summary>
        [DefaultValue("")]
        public string LeadingGlyph
        {
            get { return _leadingGlyph; }
            set { _leadingGlyph = value ?? string.Empty; Invalidate(); }
        }

        /// <summary>Klavye odağı halkasını odak olmadan da göster (galeri/test görüntüsü için).</summary>
        [DefaultValue(false)]
        public bool ForceFocusRing
        {
            get { return _forceRing; }
            set { if (_forceRing == value) return; _forceRing = value; Invalidate(); }
        }

        /// <summary>Tema değişti: yeniden çiz.</summary>
        public void ApplyTheme() { Invalidate(); }

        // ---------------------------------------------------------------- Durum

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (!Enabled) return;
            if (mevent.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
            base.OnMouseDown(mevent);
        }
        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false; Invalidate();
            if (!Enabled) return;
            base.OnMouseUp(mevent);
        }
        protected override void OnKeyDown(KeyEventArgs kevent)
        {
            if (kevent.KeyCode == Keys.Space) { _pressed = true; Invalidate(); }
            base.OnKeyDown(kevent);
        }
        protected override void OnKeyUp(KeyEventArgs kevent)
        {
            if (kevent.KeyCode == Keys.Space) { _pressed = false; Invalidate(); }
            base.OnKeyUp(kevent);
        }
        protected override void OnClick(EventArgs e) { if (Enabled) base.OnClick(e); }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) { _hover = false; _pressed = false; } Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnParentBackColorChanged(EventArgs e) { Invalidate(); base.OnParentBackColorChanged(e); }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));          // köşelerin dışı ebeveyn rengi: "kare leke" kalmaz
            RoundRect.Smooth(g);

            bool ring = Enabled && ((Focused && ShowFocusCues) || _forceRing);
            // Gövde, halkaya yer açmak için odakta iki piksel içeri çekilir (halka + boşluk = FocusRingWidth + FocusRingGap)
            int inset = ring ? UiTheme.FocusRingWidth + UiTheme.FocusRingGap : UiTheme.FocusRingWidth;
            var body = new RectangleF(inset, inset, Width - 2 * inset, Height - 2 * inset);

            Color fill, text, border = Color.Empty;
            PickColors(out fill, out text, out border);
            if (!Enabled)
            {
                // Metin alfayla soldurulmaz: TextRenderer (GDI) alfayı yok sayar, yazı tam koyulukta kalırdı.
                // Onun yerine zeminle karışmış OPAK bir renk hesaplanır.
                text = DisabledTextColor(text, EffectiveBack(fill));
                fill = UiTheme.WithOpacity(fill, UiTheme.DisabledOpacity);
                if (!border.IsEmpty) border = UiTheme.WithOpacity(border, UiTheme.DisabledOpacity);
            }

            if (fill.A > 0) RoundRect.Fill(g, body, UiTheme.Radius, fill);
            if (!border.IsEmpty) RoundRect.Stroke(g, body, UiTheme.Radius, border, UiTheme.InputBorderWidth);
            if (ring) RoundRect.FocusRing(g, body, UiTheme.Radius);

            DrawContent(g, Rectangle.Round(body), text);
        }

        /// <summary>Devre dışı düğmenin gerçekte görünen zemini: soluk dolgu ebeveyn zemininin üstünde (dolgu yoksa ebeveynin kendisi).</summary>
        private Color EffectiveBack(Color enabledFill)
        {
            Color parent = RoundRect.ParentBack(this);
            return enabledFill.A == 0 ? parent : UiTheme.Blend(parent, UiTheme.Opaque(enabledFill), UiTheme.DisabledOpacity);
        }

        /// <summary>
        /// Devre dışı yazı rengi: metin ile zeminin opak karışımı. Metnin DisabledTextMix kadarı zemine karışır (soluk ama okunur);
        /// kontrast DisabledTextMinContrast'ın altına düşecekse (ör. Primary: koyu yazı, orta mavi zemin) karışım azaltılır.
        /// </summary>
        internal static Color DisabledTextColor(Color text, Color back)
        {
            text = UiTheme.Opaque(text);
            for (double mix = UiTheme.DisabledTextMix; mix > 0.0; mix -= 0.05)
            {
                Color c = UiTheme.Blend(text, back, mix);
                if (UiTheme.Contrast(c, back) >= UiTheme.DisabledTextMinContrast) return c;
            }
            return text;
        }

        /// <summary>Şu anki tür ve temada, düğme devre dışı olsaydı yazı ve zemin renkleri (test için).</summary>
        internal void DisabledColors(out Color text, out Color back)
        {
            Color fill, t, border;
            PickColors(out fill, out t, out border);
            back = EffectiveBack(fill);
            text = DisabledTextColor(t, back);
        }

        private void PickColors(out Color fill, out Color text, out Color border)
        {
            border = Color.Empty;
            bool active = Enabled;
            switch (_kind)
            {
                case ButtonKind.Primary:
                    fill = active && _pressed ? UiTheme.Darken(UiTheme.Accent, UiTheme.PressedDarken) : active && _hover ? UiTheme.AccentHover : UiTheme.Accent;
                    text = UiTheme.AccentText;
                    break;
                case ButtonKind.Strong:
                    fill = active && _pressed ? UiTheme.Blend(UiTheme.Text, UiTheme.Surface, 0.25) : active && _hover ? UiTheme.Blend(UiTheme.Text, UiTheme.Surface, 0.12) : UiTheme.Text;
                    text = UiTheme.Surface;
                    break;
                case ButtonKind.Danger:
                    fill = active && _pressed ? UiTheme.Darken(UiTheme.Danger, UiTheme.PressedDarken)
                         : active && _hover ? UiTheme.Blend(UiTheme.Danger, UiTheme.Text, 0.2) : UiTheme.Danger;
                    text = UiTheme.DangerText;   // Accent'in yazısı değil: kırmızı zeminde koyu temada koyu yazı, açıkta beyaz (kontrast ≥ 4,5)
                    break;
                case ButtonKind.Ghost:
                    fill = active && _pressed ? UiTheme.Darken(UiTheme.SurfaceHover, UiTheme.PressedDarken) : active && _hover ? UiTheme.SurfaceHover : Color.Transparent;
                    text = _quiet ? UiTheme.MutedText : UiTheme.Text;
                    break;
                default:
                    fill = active && _pressed ? UiTheme.Darken(UiTheme.SurfaceHover, UiTheme.PressedDarken) : active && _hover ? UiTheme.SurfaceHover : UiTheme.SurfaceRaised;
                    text = UiTheme.Text;
                    border = UiTheme.Border;
                    break;
            }
        }

        private void DrawContent(Graphics g, Rectangle body, Color textColor)
        {
            Image icon = Image;
            string label = Text ?? string.Empty;
            if (_leadingGlyph.Length > 0)
            {
                // Simge + yazı birlikte ortalanır: simgenin yeri ayrılır, yazı kalan alana aşağıdaki kuralla çizilir
                int glyphW = UiTheme.Space4;
                int textWidth = TextRenderer.MeasureText(g, label, Font, new Size(int.MaxValue, body.Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                int used = Math.Min(body.Width - 2 * UiTheme.Space2, glyphW + UiTheme.IconGap + textWidth);
                int start = body.Left + (body.Width - used) / 2;
                TextRenderer.DrawText(g, _leadingGlyph, UiTheme.IconFont(UiTheme.IconGlyphSize), new Rectangle(start, body.Top, glyphW, body.Height), textColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, label, Font, new Rectangle(start + glyphW + UiTheme.IconGap, body.Top, used - glyphW - UiTheme.IconGap, body.Height), textColor,
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                return;
            }
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.Left;

            int iconW = icon == null ? 0 : icon.Width;
            int gap = icon != null && label.Length > 0 ? UiTheme.IconGap : 0;
            Size textSize = label.Length == 0 ? Size.Empty : TextRenderer.MeasureText(g, label, Font, new Size(int.MaxValue, body.Height), flags);
            int avail = body.Width - 2 * UiTheme.Space2;
            int textW = Math.Min(textSize.Width, Math.Max(0, avail - iconW - gap));
            int total = iconW + gap + textW;
            int x = body.Left + (body.Width - total) / 2;

            if (icon != null)
            {
                var iconRect = new Rectangle(x, body.Top + (body.Height - icon.Height) / 2, icon.Width, icon.Height);
                if (Enabled) g.DrawImage(icon, iconRect);
                else
                {
                    var attrs = new System.Drawing.Imaging.ImageAttributes();
                    attrs.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = (float)UiTheme.DisabledOpacity });
                    g.DrawImage(icon, iconRect, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, attrs);
                    attrs.Dispose();
                }
                x += iconW + gap;
            }
            if (label.Length > 0)
                TextRenderer.DrawText(g, label, Font, new Rectangle(x, body.Top, textW, body.Height), textColor, flags);
        }
    }
}
