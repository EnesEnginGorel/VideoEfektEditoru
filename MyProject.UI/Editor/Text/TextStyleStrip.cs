using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Hazır yazı stili şeridi (G57-A hızlı stil kartlarının yazıdaki karşılığı): her hazır stil için küçük resim + ad kartı.
    /// Şerit yalnız OLAY verir (StyleRequested); stili kim uygulayacaksa (TextInspector → applyTextStyle komutu) dinler.
    /// </summary>
    internal sealed class TextStyleStrip : Control, IThemeContainer
    {
        private readonly List<StyleCard> _cards = new List<StyleCard>();

        public event EventHandler<StyleRequestedEventArgs> StyleRequested;

        public TextStyleStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AccessibleName = UiText.T("textInsp.textStyles");
            foreach (TextStyles.Preset p in TextStyles.All)
            {
                var card = new StyleCard(p.Name, EffectText.TextStyle(p.Name));
                string name = p.Name;
                card.Click += (o, e) => { var h = StyleRequested; if (h != null) h(this, new StyleRequestedEventArgs(name)); };
                _cards.Add(card);
                Controls.Add(card);
            }
        }

        public IList<StyleCard> Cards { get { return _cards; } }

        public void ApplyTheme() { Invalidate(); }

        /// <summary>Küçük resimleri üretir (ilk gösterimde; ağır değil ama yalnız gerektiğinde).</summary>
        public void LoadThumbs()
        {
            foreach (StyleCard c in _cards)
                if (!c.HasThumb) c.Thumb = TextStyleThumbs.Get(c.StyleName);
        }

        public int HeightForWidth(int width)
        {
            int perRow = Math.Max(1, (width + UiTheme.Space2) / (UiTheme.StyleCardWidth + UiTheme.Space2));
            int rows = (_cards.Count + perRow - 1) / perRow;
            return rows * StyleCard.CardHeight + Math.Max(0, rows - 1) * UiTheme.Space2 + UiTheme.Space2;
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int perRow = Math.Max(1, (Width + UiTheme.Space2) / (UiTheme.StyleCardWidth + UiTheme.Space2));
            for (int i = 0; i < _cards.Count; i++)
            {
                int row = i / perRow, col = i % perRow;
                _cards[i].SetBounds(col * (UiTheme.StyleCardWidth + UiTheme.Space2), row * (StyleCard.CardHeight + UiTheme.Space2), UiTheme.StyleCardWidth, StyleCard.CardHeight);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int h = HeightForWidth(Width);
            if (h != Height) Height = h;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(RoundRect.ParentBack(this));
        }
    }
}
