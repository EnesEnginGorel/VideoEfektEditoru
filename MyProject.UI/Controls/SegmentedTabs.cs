using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Yan yana "hap" düğmelerden sekme çubuğu (TabControl başlıklarının yerine). Seçili hap Accent zeminli, diğerleri Ghost.
    /// Yalnız başlıkları çizer; içeriği değiştirmek SelectedIndexChanged'i dinleyen kullanıcının işidir.
    /// Klavye: ← → seçimi değiştirir.
    /// </summary>
    [DefaultEvent("SelectedIndexChanged")]
    public class SegmentedTabs : Control, IThemeAware
    {
        private int _selected = -1;
        private int _hover = -1;

        public event EventHandler SelectedIndexChanged;

        public SegmentedTabs()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Font = UiTheme.BodyFont;
            Cursor = Cursors.Hand;
            Items.CollectionChanged += OnItemsChanged;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth, UiTheme.ControlHeight); } }

        /// <summary>Sekme başlıkları.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ObservableCollection<string> Items { get; } = new ObservableCollection<string>();

        /// <summary>Seçili sekmenin dizini (-1: yok).</summary>
        [DefaultValue(-1)]
        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                int v = Items.Count == 0 ? -1 : Math.Max(-1, Math.Min(Items.Count - 1, value));
                if (v == _selected) return;
                _selected = v;
                Invalidate();
                var h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Sakin görünüm (G98, sağ panelin sekmeleri): sekmeler genişliği eşit paylaşır, seçili olan vurgu mavisi yerine yükseltilmiş yüzeydir;
        /// böylece ekrandaki tek mavi düğme ana eylem kalır.
        /// </summary>
        [DefaultValue(false)]
        public bool Quiet { get; set; }

        public void ApplyTheme() { Invalidate(); }

        private Action<Graphics, int, Rectangle, Color> _itemPainter;

        /// <summary>
        /// G38: hapın içine metnin solunda CurveIconWidth × CurveIconHeight minik çizim yapan fonksiyon (g, dizin, alan, renk).
        /// Null = yalnız metin. Tüm haplar metinle sığmazsa (dar panel) yalnız çizim gösterilir; ad AccessibleName/ipucunda kalır.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Action<Graphics, int, Rectangle, Color> ItemPainter
        {
            get { return _itemPainter; }
            set { _itemPainter = value; Invalidate(); }
        }

        /// <summary>Şu an yalnız çizim mi gösteriliyor (metin sığmadı)?</summary>
        [Browsable(false)]
        public bool IconOnly { get { return _itemPainter != null && FullWidth(false) > Width; } }

        private int FullWidth(bool iconOnly)
        {
            int inset = UiTheme.FocusRingWidth + UiTheme.FocusRingGap;
            int w = 2 * inset;
            for (int i = 0; i < Items.Count; i++) w += PillWidthFor(i, iconOnly) + (i > 0 ? UiTheme.Space1 : 0);
            return w;
        }

        private int PillWidthFor(int i, bool iconOnly)
        {
            if (Quiet) return (Width - 2 * (UiTheme.FocusRingWidth + UiTheme.FocusRingGap) - UiTheme.Space1 * (Items.Count - 1)) / Math.Max(1, Items.Count);
            if (_itemPainter == null) return TextRenderer.MeasureText(Items[i], UiTheme.BoldFont, new Size(int.MaxValue, Height), Flags).Width + 2 * UiTheme.PillPaddingX;   // G67-b: yatay iç boşluk belirteçten
            if (iconOnly) return UiTheme.CurveIconWidth + 2 * UiTheme.Space3;
            return UiTheme.CurveIconWidth + UiTheme.Space1 + TextRenderer.MeasureText(Items[i], UiTheme.BoldFont, new Size(int.MaxValue, Height), Flags).Width + 2 * UiTheme.Space2;
        }

        private void OnItemsChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (_selected >= Items.Count) SelectedIndex = Items.Count - 1;
            else if (_selected < 0 && Items.Count > 0) SelectedIndex = 0;
            Invalidate();
        }

        // ---------------------------------------------------------------- Yerleşim

        private int PillWidth(int i)
        {
            return PillWidthFor(i, IconOnly);
        }

        private const TextFormatFlags Flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

        /// <summary>Hapın dikdörtgeni (odak halkasına yer kalsın diye kontrolün içinden küçültülmüş gövde).</summary>
        public Rectangle PillRect(int index)
        {
            int inset = UiTheme.FocusRingWidth + UiTheme.FocusRingGap;
            int x = inset;
            for (int i = 0; i < index; i++) x += PillWidth(i) + UiTheme.Space1;
            return new Rectangle(x, inset, PillWidth(index), Height - 2 * inset);
        }

        /// <summary>Tüm hapları sığdıran genişlik.</summary>
        public int PreferredWidth
        {
            get
            {
                if (Items.Count == 0) return 0;
                return PillRect(Items.Count - 1).Right + UiTheme.FocusRingWidth + UiTheme.FocusRingGap;
            }
        }

        private int HitTest(Point p)
        {
            for (int i = 0; i < Items.Count; i++) if (PillRect(i).Contains(p)) return i;
            return -1;
        }

        // ---------------------------------------------------------------- Etkileşim

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            if (h != _hover) { _hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            Focus();
            int hit = HitTest(e.Location);
            if (hit >= 0) SelectedIndex = hit;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return (keyData & Keys.KeyCode) == Keys.Left || (keyData & Keys.KeyCode) == Keys.Right || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Left) { SelectedIndex = _selected - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { SelectedIndex = _selected + 1; e.Handled = true; }
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            if (Quiet) RoundRect.Fill(g, new RectangleF(0, 0, Width, Height), UiTheme.Radius, UiTheme.InputBackground);

            for (int i = 0; i < Items.Count; i++)
            {
                Rectangle r = PillRect(i);
                bool selected = i == _selected;
                Color text = UiTheme.Text;
                if (selected && Quiet) RoundRect.Fill(g, r, UiTheme.Radius, UiTheme.SurfaceHover);
                else if (selected) { RoundRect.Fill(g, r, r.Height / 2f, UiTheme.Accent); text = UiTheme.AccentText; }
                else if (i == _hover && Enabled) RoundRect.Fill(g, r, r.Height / 2f, UiTheme.SurfaceHover);
                if (!Enabled) text = UiTheme.WithOpacity(text, UiTheme.DisabledOpacity);

                if (_itemPainter != null)
                {
                    bool iconOnly = IconOnly;
                    int contentW = iconOnly ? UiTheme.CurveIconWidth : r.Width - 2 * UiTheme.Space2;
                    int left = iconOnly ? r.Left + (r.Width - UiTheme.CurveIconWidth) / 2 : r.Left + UiTheme.Space2;
                    var icon = new Rectangle(left, r.Top + (r.Height - UiTheme.CurveIconHeight) / 2, UiTheme.CurveIconWidth, UiTheme.CurveIconHeight);
                    _itemPainter(g, i, icon, text);
                    if (!iconOnly)
                    {
                        int tx = icon.Right + UiTheme.Space1;
                        TextRenderer.DrawText(g, Items[i], selected ? UiTheme.BoldFont : Font, new Rectangle(tx, r.Top, Math.Max(0, left + contentW - tx), r.Height), text,
                            Flags | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    }
                }
                else
                    TextRenderer.DrawText(g, Items[i], selected ? UiTheme.BoldFont : Font, r, text,
                        Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                if (selected && Focused && Enabled && ShowFocusCues) RoundRect.FocusRing(g, r, r.Height / 2f);
            }
        }
    }
}
