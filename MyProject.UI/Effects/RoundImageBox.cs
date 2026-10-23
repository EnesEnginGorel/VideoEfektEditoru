using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Effects
{
    /// <summary>
    /// Köşeleri yuvarlak (RadiusLarge) resim kutusu: PictureBox'ın yerine. Resim yuvarlak kalıba KIRPILARAK çizilir, kenarına ince Border çizgisi gelir.
    /// Message doluysa resim yerine (soluk yazıyla) o mesaj görünür ("Efekt çok ağır; önizleme kapalı").
    /// Resmi form tutar ve atar; bu kontrol onu dispose etmez.
    /// </summary>
    internal sealed class RoundImageBox : Control, IThemeAware
    {
        private Image _image;
        private string _message = string.Empty;

        public RoundImageBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.ShaderPreviewWidth, UiTheme.ShaderPreviewHeight); } }

        public Image Image
        {
            get { return _image; }
            set { _image = value; Invalidate(); }
        }

        /// <summary>Resmin yerine gösterilecek mesaj; boş/null = resim görünür.</summary>
        public string Message
        {
            get { return _message; }
            set { _message = value ?? string.Empty; Invalidate(); }
        }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            var box = new RectangleF(0, 0, Width, Height);

            if (_message.Length > 0 || _image == null)
            {
                RoundRect.Fill(g, box, UiTheme.RadiusLarge, UiTheme.InputBackground);
                TextRenderer.DrawText(g, _message, UiTheme.BodyFont, Rectangle.Round(box), UiTheme.MutedText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            else
            {
                using (GraphicsPath clip = RoundRect.Path(box, UiTheme.RadiusLarge))
                {
                    GraphicsState state = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    g.PixelOffsetMode = PixelOffsetMode.Half;              // 1:1 piksel: yarım piksel kayma/bulanıklık olmasın
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.DrawImage(_image, new Rectangle(0, 0, Width, Height), 0, 0, _image.Width, _image.Height, GraphicsUnit.Pixel);
                    g.Restore(state);
                }
            }
            RoundRect.Stroke(g, box, UiTheme.RadiusLarge, UiTheme.Border, UiTheme.InputBorderWidth);
        }
    }

    /// <summary>
    /// Efekt ağırlığı "hapı": "hafif · ~12 ms/kare 1080p". Hafif = Success, orta = Warning, ağır / çok ağır / hatalı = Danger;
    /// zemin o rengin %20'si ebeveyn zeminine karışmış hâli, yazı aynı renk. Sağa yaslı çizilir; ağırlık boşsa hiçbir şey çizilmez.
    /// </summary>
    internal sealed class WeightPill : Control, IThemeAware
    {
        private string _weight = string.Empty;
        private string _label = string.Empty;

        public WeightPill()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth, UiTheme.ControlHeight); } }

        /// <summary>Hapın metni (örn. "hafif · ~12 ms/kare 1080p"); boş = hap yok.</summary>
        public string Label { get { return _label; } }

        /// <summary>"hafif" | "orta" | "ağır" | "çok ağır" | "hatalı" | "ölçülüyor" | "" (hap yok).</summary>
        public string Weight { get { return _weight; } }

        /// <summary>Hap sola mı yaslansın (Efektlerim ayrıntı kartı) yoksa sağa mı (araç şeridi, varsayılan)?</summary>
        public bool AlignLeft { get; set; }

        /// <summary>Hapın şimdiki rengi (hafif = Success, orta = Warning, ölçülüyor = MutedText, diğerleri = Danger).</summary>
        public Color ToneColor
        {
            get
            {
                if (_weight == "hafif") return UiTheme.Success;
                if (_weight == "orta") return UiTheme.Warning;
                if (_weight == "ölçülüyor") return UiTheme.MutedText;
                return UiTheme.Danger;
            }
        }

        public void SetWeight(string weight, string label)
        {
            _weight = weight ?? string.Empty;
            _label = label ?? string.Empty;
            AccessibleName = _label;
            Invalidate();
        }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color parent = RoundRect.ParentBack(this);
            g.Clear(parent);
            if (_label.Length == 0) return;
            RoundRect.Smooth(g);

            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            int textW = TextRenderer.MeasureText(g, _label, UiTheme.BoldFont, new Size(int.MaxValue, Height), flags).Width;
            int pillW = System.Math.Min(Width, textW + 2 * UiTheme.Space3);
            int pillH = System.Math.Min(Height, UiTheme.ControlHeight - 2 * UiTheme.Space1);
            var pill = new Rectangle(AlignLeft ? 0 : Width - pillW, (Height - pillH) / 2, pillW, pillH);

            Color tone = ToneColor;
            RoundRect.Fill(g, pill, pill.Height / 2f, UiTheme.Blend(parent, tone, UiTheme.PillTint));
            TextRenderer.DrawText(g, _label, UiTheme.BoldFont, pill, tone, flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
