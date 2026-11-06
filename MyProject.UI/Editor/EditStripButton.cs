using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Düzenleme şeridinin yazılı düğmesi (Medya ekle, Böl, Sil, Ses…). RoundButton'dır (ikincil, birincil DEĞİL); "Checked" iken
    /// vurgu renginde ince çerçeve çizer (ör. Ses paneli açıkken) ve zemin rengi değişmez, böylece ekranda tek birincil düğme kalır.
    /// </summary>
    public sealed class EditStripButton : RoundButton
    {
        private bool _checked;

        public EditStripButton()
        {
            Kind = ButtonKind.Secondary;
            TabStop = false;   // Space/oklar forma gider (kısayol), düğme odak çalmaz
        }

        /// <summary>Etkin durum (ör. Ses paneli açık).</summary>
        public bool Checked
        {
            get { return _checked; }
            set { if (_checked == value) return; _checked = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!_checked) return;
            RoundRect.Smooth(e.Graphics);
            var body = new RectangleF(UiTheme.FocusRingWidth, UiTheme.FocusRingWidth, Width - 2 * UiTheme.FocusRingWidth, Height - 2 * UiTheme.FocusRingWidth);
            RoundRect.Stroke(e.Graphics, body, UiTheme.Radius, UiTheme.Accent, UiTheme.FocusRingWidth + 1f);
        }
    }
}
