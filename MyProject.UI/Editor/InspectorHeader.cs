using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Sağ paneldeki bütün denetçilerin ortak başlığı (G98): üstte seçilinin adı, altında türü ve zamanı ("Efekt · 4,00 – 6,75 sn"). İç kimlik yazılmaz.
    /// Solda seçilinin küçük resmi (G98 Aşama 2): klibin kendi karesi, efektin kart resmi, yazıda "T". Resim yoksa efektte kategori renginde ince şerit durur.
    /// Efekt gerçekten ağırsa sağda "Ağır efekt" rozeti çıkar.
    /// </summary>
    internal sealed class InspectorHeader : Control, IThemeAware
    {
        private string _name = string.Empty, _caption = string.Empty;
        private Color _color = Color.Empty;
        // G64: efekt maliyet rozeti (ölçülene kadar yok)
        private IEffectSource _costSource;
        private string _costCode;
        private readonly ToolTip _tip = new ToolTip();

        private readonly Timer _thumbRetry = new Timer { Interval = 400 };   // resim arka planda hazırlanır: gelene kadar birkaç kez sorulur
        private Func<Bitmap> _thumb;
        private bool _textTile;
        private int _thumbTries;

        /// <summary>Seçilinin küçük resmini veren işlev (resim çağıranın; burada bırakılmaz). null = resim yok.</summary>
        public void SetThumb(Func<Bitmap> thumb)
        {
            _thumb = thumb;
            _thumbTries = 0;
            _thumbRetry.Enabled = thumb != null && thumb() == null;
            Invalidate();
        }

        /// <summary>Yazıda resim yerine yazı renginde "T" karosu.</summary>
        public bool TextTile { get { return _textTile; } set { _textTile = value; Invalidate(); } }

        /// <summary>Başlıkta resim ya da karo görünüyor mu (test)?</summary>
        public bool HasThumb { get { return _textTile || (_thumb != null && _thumb() != null); } }

        /// <summary>Rozetin gösterildiği dikdörtgen (ölçülmediyse boş). Test/tanı için.</summary>
        public Rectangle BadgeRect { get; private set; }
        public double CostMs { get; private set; } = -1;

        public InspectorHeader()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Dock = DockStyle.Top;
            AccessibleRole = AccessibleRole.StaticText;
            _thumbRetry.Tick += (s, e) =>
            {
                bool ready = _thumb != null && _thumb() != null;
                if (ready || ++_thumbTries > 30) _thumbRetry.Stop();
                if (ready) Invalidate();
            };
            Height = UiTheme.HeaderFont.Height + UiTheme.CaptionFont.Height + UiTheme.Space3;
        }

        public void SetContent(string name, string caption, Color stripColor)
        {
            _name = (name ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
            _caption = caption ?? string.Empty;
            _color = stripColor;
            AccessibleName = _name + " · " + _caption;
            ShowTip();
            Invalidate();
        }

        public void SetCost(IEffectSource source, string code)
        {
            _costSource = source;
            _costCode = code;
            EffectCost.Measured -= OnMeasured;
            EffectCost.Measured += OnMeasured;
            EffectCost.Request(source, code);
            Invalidate();
        }

        private void OnMeasured(string code)
        {
            if (!IsDisposed && code == _costCode) Invalidate();
        }

        /// <summary>"Efekt · 4,00 – 6,75 sn".</summary>
        public static string Range(string kind, long startMs, long endMs)
        {
            Func<long, string> sec = ms => UiText.Number(ms / 1000.0, "0.00");
            return UiText.F("insp.captionRange", kind, sec(startMs), sec(endMs));
        }

        /// <summary>Klibin kullanıcının bildiği adı: seçtiği dosyanın adı (önbellek kopyasının adı değil); üreticide ve dosyasız klipte boş.</summary>
        public static string ClipName(ProjectDocument doc, ClipItem clip)
        {
            MediaRef m = clip == null ? null : doc.FindMedia(clip.Media);
            string path = m == null ? null : m.SourcePath ?? m.Path;
            return string.IsNullOrEmpty(path) ? "" : Path.GetFileName(path);
        }

        public void ApplyTheme() { Invalidate(); }

        private void ShowTip()
        {
            string text = _name + "\n" + _caption + (CostMs >= 0 && CostBadge.IsHeavy(CostMs) ? "\n" + CostBadge.Tooltip(CostMs) : "");
            if (_tip.GetToolTip(this) != text) _tip.SetToolTip(this, text);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            int left = UiTheme.Space1;
            Bitmap image = _thumb == null ? null : _thumb();
            if (image != null || _textTile)
            {
                var box = new Rectangle(0, UiTheme.Space1, (Height - 2 * UiTheme.Space1) * 16 / 10, Height - 2 * UiTheme.Space1);
                using (System.Drawing.Drawing2D.GraphicsPath path = RoundRect.Path(box, UiTheme.RadiusSmall))
                {
                    if (image != null)
                    {
                        // kutuyu doldur, taşanı kırp
                        float scale = Math.Max((float)box.Width / image.Width, (float)box.Height / image.Height);
                        using (var brush = new TextureBrush(image) { WrapMode = System.Drawing.Drawing2D.WrapMode.Clamp })
                        {
                            brush.TranslateTransform(box.X + (box.Width - image.Width * scale) / 2, box.Y + (box.Height - image.Height * scale) / 2);
                            brush.ScaleTransform(scale, scale);
                            g.FillPath(brush, path);
                        }
                    }
                    else
                    {
                        using (var brush = new SolidBrush(UiTheme.TextItemColor)) g.FillPath(brush, path);
                        TextRenderer.DrawText(g, "T", UiTheme.HeaderFont, box, UiTheme.TimelineBarText,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    }
                }
                left = box.Right + UiTheme.Space2;
            }
            else if (!_color.IsEmpty)
            {
                RoundRect.Fill(g, new RectangleF(0, UiTheme.Space1, UiTheme.CardStripWidth, Height - 2 * UiTheme.Space1), UiTheme.CardStripWidth / 2f, _color);
                left = UiTheme.CardStripWidth + UiTheme.Space2;
            }
            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.Left;
            int right = Width - UiTheme.Space1, nameH = UiTheme.HeaderFont.Height + 2, captionH = UiTheme.CaptionFont.Height + 2;
            int top = (Height - nameH - captionH) / 2;
            double ms;
            BadgeRect = Rectangle.Empty;
            CostMs = -1;
            if (_costCode != null && EffectCost.TryGet(_costSource, _costCode, out ms))
            {
                BadgeRect = CostBadge.DrawRight(g, new Rectangle(0, 0, right, Height), ms);
                CostMs = ms;
                if (!BadgeRect.IsEmpty) right = BadgeRect.Left - UiTheme.Space2;
            }
            TextRenderer.DrawText(g, _name, UiTheme.HeaderFont, new Rectangle(left, top, Math.Max(0, right - left), nameH), UiTheme.Text, flags);
            TextRenderer.DrawText(g, _caption, UiTheme.CaptionFont, new Rectangle(left, top + nameH, Math.Max(0, right - left), captionH), UiTheme.MutedText, flags);
            ShowTip();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _thumbRetry.Dispose(); EffectCost.Measured -= OnMeasured; _tip.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
