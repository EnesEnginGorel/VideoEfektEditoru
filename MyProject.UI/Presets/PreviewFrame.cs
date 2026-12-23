using System;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// Canlı önizleme çerçevesi (PictureBox'ın yuvarlak karşılığı): PreviewBackground zeminli yuvarlak köşeli kutu, içinde 1:1 resim,
    /// üstünde ince Border kenarı. Resim köşelerden taşmaz (ThumbBitmap.DrawRounded). Resmin sahibi çağırandır (bırakmaz).
    /// </summary>
    internal sealed class PreviewFrame : Control, IThemeAware
    {
        private Image _image;

        public PreviewFrame()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            Size = new Size(UiTheme.PreviewThumbWidth, UiTheme.PreviewThumbHeight);
            AccessibleName = UiText.T("presets.livePreview");
            AccessibleRole = AccessibleRole.Graphic;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.PreviewThumbWidth, UiTheme.PreviewThumbHeight); } }

        /// <summary>Gösterilen resim (null: boş çerçeve).</summary>
        public Image Image
        {
            get { return _image; }
            set { _image = value; Invalidate(); }
        }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            var rect = new Rectangle(0, 0, Width, Height);
            RoundRect.Fill(g, rect, UiTheme.Radius, UiTheme.PreviewBackground);
            if (_image != null) ThumbBitmap.DrawRounded(g, _image, rect, UiTheme.Radius);
            RoundRect.Stroke(g, rect, UiTheme.Radius, UiTheme.Border, UiTheme.InputBorderWidth);
        }
    }
}
