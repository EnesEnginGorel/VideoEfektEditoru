using System;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// G80: "@showIf" koşullu parametre satırının sarmalayıcısı: içteki satır (kaydırma alanı, sekmeler…) + altında kısa not yeri.
    /// Notun yeri BAŞTAN ayrılır: kontrol eden seçim değişince yalnız yazı görünür/kaybolur ve kontroller kilitlenir/açılır,
    /// hiçbir satır kaymaz (panel sıçramaz, kaydırma konumu korunur).
    /// </summary>
    internal sealed class ConditionRow : Control, IThemeContainer
    {
        private const TextFormatFlags NoteFlags = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.Top;

        private readonly Control _inner;
        private readonly string _note;
        private bool _locked;

        public ConditionRow(Control inner, string note)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _inner = inner;
            _note = note ?? string.Empty;
            Dock = DockStyle.Top;
            inner.Dock = DockStyle.None;
            AccessibleName = inner.AccessibleName;
            Controls.Add(inner);
            Height = NaturalHeight;
        }

        public Control Inner { get { return _inner; } }

        /// <summary>Koşul sağlanmıyor mu (not yazılı)?</summary>
        public bool Locked
        {
            get { return _locked; }
            set { if (_locked == value) return; _locked = value; AccessibleDescription = value ? _note : null; Invalidate(); }
        }

        /// <summary>Koşulun metni (kilitli olmasa da).</summary>
        public string Note { get { return _note; } }

        /// <summary>Ekranda yazan not (kilitli değilse boş).</summary>
        public string VisibleNote { get { return _locked ? _note : string.Empty; } }

        /// <summary>Açık haldeki yükseklik (satır kapalı "Gelişmiş" bölümünde 0 yükseklikteyken de doğru değer).</summary>
        public int NaturalHeight { get { return InnerHeight + NoteHeight() + UiTheme.Space2; } }

        private int InnerHeight
        {
            get { var keys = _inner as MyProject.UI.Editor.KeyframeRow; return keys != null ? keys.NaturalHeight : _inner.Height; }
        }

        private int NoteHeight()
        {
            int width = Width > 0 ? Width : UiTheme.LabelWidth * 2;
            return TextRenderer.MeasureText(_note, UiTheme.CaptionFont, new Size(width, int.MaxValue), NoteFlags).Height;
        }

        /// <summary>İçteki satırın yüksekliği ya da genişlik değişince yeniden ölçülür (kapalı bölümde 0 kalır).</summary>
        public void Remeasure()
        {
            if (Height == 0) return;
            int h = NaturalHeight;
            if (Height != h) Height = h;
        }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            Remeasure();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_inner == null) return;
            _inner.SetBounds(0, 0, Width, InnerHeight);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            if (!_locked) return;
            TextRenderer.DrawText(g, _note, UiTheme.CaptionFont, new Rectangle(0, InnerHeight, Width, NoteHeight()), UiTheme.MutedText, NoteFlags);
        }
    }
}
