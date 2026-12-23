using System;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// Panelde tek satır bloğu: üstte etiket (açıklaması varsa yanında küçük "?") ve sağda değer kutusu,
    /// altında (varsa) tam genişlik kaydırıcı, grafik ya da sekme çubuğu. Etiketi kendi çizer (kesilirse "…", tam metin araç ipucunda).
    /// Etiket de editör de yoksa (yalnız grafik) üst satır hiç yer kaplamaz. Dikey boşluk: satırın altında Space2.
    /// </summary>
    internal sealed class ParamRow : Control, IThemeContainer
    {
        private const TextFormatFlags LabelFlags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
            | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis;
        private const TextFormatFlags MeasureFlags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

        private readonly string _label;
        private readonly bool _hasHint;
        private readonly Control _editor;      // sağ üst (null olabilir)
        private readonly int _editorWidth;     // ≤ 0: etiket sütunundan sağ uca kadar
        private readonly Control _below;       // alt satır (null olabilir)
        private readonly bool _hasHeader;

        public ParamRow(string label, string hint, Control editor, int editorWidth, Control below)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            _label = label ?? string.Empty;
            _hasHint = !string.IsNullOrEmpty(hint);
            _editor = editor;
            _editorWidth = editorWidth;
            _below = below;
            _hasHeader = _label.Length > 0 || editor != null;
            Dock = DockStyle.Top;
            AccessibleName = _label;

            if (editor != null) Controls.Add(editor);
            if (below != null) Controls.Add(below);
            int height = _hasHeader ? UiTheme.ControlHeight : 0;
            if (below != null) height += (_hasHeader ? UiTheme.Space1 : 0) + below.Height;
            Height = height + UiTheme.Space2;
        }

        /// <summary>Sayı kutusunun genişliği: dar panelde bile ≥ ValueBoxWidth; birim yazısı varsa onun genişliği kadar daha.</summary>
        public static int EditorWidth(string unit)
        {
            if (string.IsNullOrEmpty(unit)) return UiTheme.ValueBoxWidth;
            return UiTheme.ValueBoxWidth + TextRenderer.MeasureText(unit, UiTheme.BodyFont, new Size(int.MaxValue, UiTheme.ControlHeight), MeasureFlags).Width + UiTheme.Space1;
        }

        /// <summary>Etikette görünen metin (test için).</summary>
        public string LabelText { get { return _label; } }

        private bool _dimmed;

        /// <summary>G80: koşulu sağlanmayan (kilitli) satırın etiketi soluk çizilir.</summary>
        public bool Dimmed
        {
            get { return _dimmed; }
            set { if (_dimmed == value) return; _dimmed = value; Invalidate(); }
        }

        public Control Editor { get { return _editor; } }
        public Control Below { get { return _below; } }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_editor != null)
            {
                int w = _editorWidth > 0 ? Math.Min(_editorWidth, Width) : Math.Max(0, Width - UiTheme.LabelWidth * 3 / 4);
                _editor.SetBounds(Width - w, 0, w, UiTheme.ControlHeight);
            }
            if (_below != null)
                _below.SetBounds(0, _hasHeader ? UiTheme.ControlHeight + UiTheme.Space1 : 0, Width, _below.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            if (_label.Length == 0) return;

            int labelRight = (_editor != null ? _editor.Left : Width) - UiTheme.Space2;
            int markerWidth = _hasHint ? TextRenderer.MeasureText("?", UiTheme.BoldFont, new Size(int.MaxValue, UiTheme.ControlHeight), MeasureFlags).Width + UiTheme.Space1 : 0;
            int available = Math.Max(0, labelRight - markerWidth);
            int textWidth = Math.Min(available, TextRenderer.MeasureText(g, _label, Font, new Size(int.MaxValue, UiTheme.ControlHeight), MeasureFlags).Width);

            TextRenderer.DrawText(g, _label, Font, new Rectangle(0, 0, textWidth, UiTheme.ControlHeight), _dimmed ? UiTheme.MutedText : UiTheme.Text, LabelFlags);
            if (_hasHint)
                TextRenderer.DrawText(g, "?", UiTheme.BoldFont, new Rectangle(textWidth + UiTheme.Space1, 0, markerWidth, UiTheme.ControlHeight),
                    UiTheme.MutedText, LabelFlags & ~TextFormatFlags.EndEllipsis);
        }
    }
}
