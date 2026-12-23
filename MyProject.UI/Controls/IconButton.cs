using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Simge yazı tipindeki (Segoe Fluent Icons / MDL2 Assets) glif kodları — tek yerde, adlı.
    /// Glif kodu = yazı tipinin "özel kullanım" bölgesindeki bir karakter; yazı gibi çizildiği için her boyda keskin ve temaya göre boyanır.
    /// </summary>
    public static class IconGlyphs
    {
        public const string Play = "";
        public const string Pause = "";
        public const string Volume = "";
        public const string Mute = "";
        public const string FullScreen = "";
        public const string BackToWindow = "";
        public const string PreviousFrame = "";
        public const string NextFrame = "";
        public const string Undo = "";
        public const string Redo = "";
        public const string Sweep = "";     // Göster (küçük oynat üçgeni)
        public const string Stop = "";      // Göster sürerken
        public const string Dice = "";      // Rastgele (yeni tohum)
        public const string Save = "\uE74E";      // Kaydet (disket) — projeyi kaydeder, video oluşturmaz
        public const string Reset = "";     // Varsayılana dön

        // G88: ana ekran
        public const string Folder = "\uE8B7";      // Projelerim
        public const string Library = "\uE8F1";     // Kütüphanem
        public const string Settings = "\uE713";    // Ayarlar
        public const string Contact = "\uE77B";     // Hesabım
        public const string People = "\uE716";      // Kullanıcılar
        public const string History = "\uE81C";     // İşlem kayıtları
        public const string Add = "\uE710";         // Yeni proje
        public const string Film = "\uE8B2";        // boş proje, video
        public const string Warning = "\uE7BA";     // dosya bulunamadı

        // G98: editör kabuğu
        public const string Back = "\uE72B";
        public const string ChevronDown = "\uE70D";
        public const string GoStart = "\uE892";
        public const string GoEnd = "\uE893";
        public const string Close = "\uE711";
        public const string Copy = "\uE8C8";
        public const string Flag = "\uE7C1";
        public const string Compare = "\uE8A0";     // iki yarım: önce / sonra
        public const string Crop = "\uE7A8";
        public const string SafeArea = "\uE9A6";
        public const string Phone = "\uE8EA";       // oran / platform
        public const string Check = "\uE73E";       // Kaydedildi
        public const string Search = "\uE721";
        public const string Delete = "\uE74D";      // çöp kutusu

        /// <summary>Tüm glifler (ad, kod) — "yazı tipinde var mı" testi için.</summary>
        public static readonly string[][] All =
        {
            new[] { "Play", Play }, new[] { "Pause", Pause }, new[] { "Volume", Volume }, new[] { "Mute", Mute },
            new[] { "FullScreen", FullScreen }, new[] { "BackToWindow", BackToWindow }, new[] { "PreviousFrame", PreviousFrame },
            new[] { "NextFrame", NextFrame }, new[] { "Undo", Undo }, new[] { "Redo", Redo }, new[] { "Stop", Stop },
            new[] { "Dice", Dice }, new[] { "Reset", Reset }, new[] { "Save", Save },
            new[] { "Folder", Folder }, new[] { "Library", Library }, new[] { "Settings", Settings }, new[] { "Contact", Contact }, new[] { "People", People },
            new[] { "History", History }, new[] { "Add", Add }, new[] { "Film", Film }, new[] { "Warning", Warning },
            new[] { "Back", Back }, new[] { "ChevronDown", ChevronDown }, new[] { "GoStart", GoStart }, new[] { "GoEnd", GoEnd }, new[] { "Close", Close },
            new[] { "Copy", Copy }, new[] { "Flag", Flag }, new[] { "Compare", Compare }, new[] { "Crop", Crop }, new[] { "SafeArea", SafeArea }, new[] { "Phone", Phone }, new[] { "Check", Check }, new[] { "Search", Search }, new[] { "Delete", Delete }
        };

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetGlyphIndices(IntPtr hdc, string text, int count, [Out] ushort[] indices, int flags);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        private const int GGI_MARK_NONEXISTING_GLYPHS = 1;

        /// <summary>Glif simge yazı tipinde gerçekten var mı? (Yoksa ekranda boş kare kutu görünür.)</summary>
        public static bool IsAvailable(string glyph)
        {
            using (var bmp = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                IntPtr hfont = UiTheme.IconFont(UiTheme.IconGlyphSize).ToHfont();
                IntPtr old = SelectObject(hdc, hfont);
                try
                {
                    var idx = new ushort[glyph.Length];
                    if (GetGlyphIndices(hdc, glyph, glyph.Length, idx, GGI_MARK_NONEXISTING_GLYPHS) == -1) return false;
                    foreach (ushort i in idx) if (i == 0xFFFF) return false;
                    return true;
                }
                finally
                {
                    SelectObject(hdc, old);
                    DeleteObject(hfont);
                    g.ReleaseHdc(hdc);
                }
            }
        }
    }

    /// <summary>
    /// Yazı yerine simge gösteren kare düğme (32×32, küçük 24×24), yuvarlak 8 px. Ghost: zemin yok, üstüne gelince SurfaceHover;
    /// Primary: Accent zemin (ekrandaki tek ana eylem, ör. Oynat). Checked = etkin/basılı durum (Accent zemin, ör. Sessiz).
    /// İpucu (ToolTipText) ZORUNLU ve kısayolu yazar: "Oynat (Boşluk)". Erişilebilirlik adı ipucundan gelir.
    ///
    /// TEK CLICK YOLU: RoundButton'dan türer, onun G35 düzeltmesini (StandardClick kapalı) aynen devralır — gerçek fare tıkı
    /// (WM_LBUTTONDOWN/UP) Click'i tam 1 kez tetikler.
    /// </summary>
    public class IconButton : RoundButton
    {
        private readonly ToolTip _tip = new ToolTip();
        private string _glyph = string.Empty;
        private string _tipText = string.Empty;
        private bool _checked;
        private bool _small;
        private bool _hover;
        private bool _pressed;

        public IconButton()
        {
            Kind = ButtonKind.Ghost;
            Text = string.Empty;
            Size = new Size(UiTheme.IconButtonSize, UiTheme.IconButtonSize);
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.IconButtonSize, UiTheme.IconButtonSize); } }

        /// <summary>Çizilecek glif (IconGlyphs sabitlerinden).</summary>
        [DefaultValue("")]
        public string Glyph
        {
            get { return _glyph; }
            set { _glyph = value ?? string.Empty; Invalidate(); }
        }

        /// <summary>Üstüne gelince görünen ipucu, kısayolla birlikte ("Tam ekran (F)"). Erişilebilirlik adı da bu olur.</summary>
        [DefaultValue("")]
        public string ToolTipText
        {
            get { return _tipText; }
            set
            {
                _tipText = value ?? string.Empty;
                _tip.SetToolTip(this, _tipText);
                AccessibleName = _tipText;
            }
        }

        /// <summary>Glifi ve ipucunu birlikte değiştirir (durum değişince: Oynat ↔ Durdur).</summary>
        public void SetIcon(string glyph, string toolTip)
        {
            if (_glyph == glyph && _tipText == toolTip) return;
            Glyph = glyph;
            ToolTipText = toolTip;
        }

        /// <summary>Etkin durum (Accent zemin): ör. Sessiz açıkken.</summary>
        [DefaultValue(false)]
        public bool Checked
        {
            get { return _checked; }
            set { if (_checked == value) return; _checked = value; Invalidate(); }
        }

        /// <summary>G98: yuvarlak oynat düğmesi. Zemini yazı renginde (koyuda beyaz, açıkta siyah): ekranda tek mavi düğme "Dışa aktar" kalır.</summary>
        [DefaultValue(false)]
        public bool Round { get; set; }

        /// <summary>true: 24×24 küçük düğme (satır içi).</summary>
        [DefaultValue(false)]
        public bool Small
        {
            get { return _small; }
            set
            {
                _small = value;
                int s = value ? UiTheme.IconButtonSmallSize : UiTheme.IconButtonSize;
                Size = new Size(s, s);
                Invalidate();
            }
        }

        // ---------------------------------------------------------------- Durum (RoundButton'ınkiler özel: kendi kopyamız)

        protected override void OnMouseEnter(EventArgs e) { _hover = true; base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (Enabled && mevent.Button == MouseButtons.Left) _pressed = true;
            base.OnMouseDown(mevent);
        }
        protected override void OnMouseUp(MouseEventArgs mevent) { _pressed = false; base.OnMouseUp(mevent); }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) { _hover = false; _pressed = false; } base.OnEnabledChanged(e); }

        // ---------------------------------------------------------------- Çizim

        private bool _faint;

        /// <summary>Üstüne gelinmeden silik durur (her satırda yinelenen "Göster" ▷ paneli kalabalıklaştırmasın).</summary>
        [DefaultValue(false)]
        public bool Faint { get { return _faint; } set { _faint = value; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            bool ring = Enabled && ((Focused && ShowFocusCues) || ForceFocusRing);
            int inset = ring ? UiTheme.FocusRingWidth + UiTheme.FocusRingGap : 0;
            var body = new RectangleF(inset, inset, Width - 2 * inset, Height - 2 * inset);

            Color fill, glyph;
            if (Round)
            {
                fill = UiTheme.Blend(UiTheme.Text, UiTheme.Background, _pressed ? 0.25 : _hover ? 0.12 : 0);
                glyph = UiTheme.Background;
            }
            else if (_checked || Kind == ButtonKind.Primary)
            {
                fill = _pressed ? UiTheme.Darken(UiTheme.Accent, UiTheme.PressedDarken) : _hover ? UiTheme.AccentHover : UiTheme.Accent;
                glyph = UiTheme.AccentText;
            }
            else
            {
                // Ghost: zemin yok; üstündeyken SurfaceHover (SurfaceRaised açık temada kart zeminiyle aynı beyaz olduğundan görünmezdi)
                fill = _pressed ? UiTheme.Darken(UiTheme.SurfaceHover, UiTheme.PressedDarken) : _hover ? UiTheme.SurfaceHover : Color.Transparent;
                glyph = _faint && !_hover && !Focused ? UiTheme.Blend(UiTheme.MutedText, RoundRect.ParentBack(this), 0.55) : UiTheme.Text;
            }
            if (!Enabled)
            {
                glyph = DisabledTextColor(glyph, fill.A == 0 ? RoundRect.ParentBack(this) : UiTheme.Blend(RoundRect.ParentBack(this), UiTheme.Opaque(fill), UiTheme.DisabledOpacity));
                fill = UiTheme.WithOpacity(fill, UiTheme.DisabledOpacity);
            }

            float radius = Round ? body.Height / 2f : UiTheme.Radius;
            if (fill.A > 0) RoundRect.Fill(g, body, radius, fill);
            if (ring) RoundRect.FocusRing(g, body, radius);

            if (_glyph.Length > 0)
            {
                Font font = UiTheme.IconFont(_small ? UiTheme.IconGlyphSmallSize : UiTheme.IconGlyphSize);
                TextRenderer.DrawText(g, _glyph, font, Rectangle.Round(body), glyph,
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                    | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
