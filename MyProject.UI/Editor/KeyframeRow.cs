using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Bir sayının o anki keyframe durumu (saf hesap; ekran bilmez): alanda kaç anahtar var, kafa (yerel ms) bir anahtarın üstünde mi,
    /// önünde / arkasında anahtar var mı. LayerInspector'daki ◇ ◈ ◆ kuralının aynısı.
    /// </summary>
    public struct KeyframeState
    {
        public int Count;
        public bool Here, HasPrev, HasNext;
        /// <summary>Kafa anahtarın üstündeyse kaçıncısı (1'den); değilse 0.</summary>
        public int HereIndex;

        public static KeyframeState Of(IAnimatable owner, string path, long localMs)
        {
            var s = new KeyframeState();
            List<Keyframe> keys;
            if (owner == null || !owner.Animations.TryGetValue(path, out keys) || keys.Count == 0) return s;
            s.Count = keys.Count;
            int at = keys.FindIndex(k => k.TMs == localMs);
            s.Here = at >= 0;
            s.HereIndex = at + 1;
            s.HasPrev = keys.Any(k => k.TMs < localMs);
            s.HasNext = keys.Any(k => k.TMs > localMs);
            return s;
        }
    }

    /// <summary>Dock = Top ile alt alta dizilen kart içeriğinin görsel sırasını korur (G70).</summary>
    internal static class DockOrder
    {
        /// <summary>
        /// Görsel sıra = Controls sırasının tersi. Gizliyken penceresi hiç oluşmamış bir denetim ilk kez gösterilince WinForms bu sırayı
        /// karıştırır (satırlar baş aşağı dizilir); burada yeniden kurulur. Sıra zaten doğruysa hiçbir şey değişmez.
        /// <paramref name="visualOrder"/> kapsayıcının BÜTÜN çocuklarını yukarıdan aşağıya vermelidir.
        /// </summary>
        public static void Keep(Control parent, IList<Control> visualOrder)
        {
            int count = visualOrder.Count;
            for (int i = count - 1; i >= 0; i--)
            {
                int wanted = count - 1 - i;
                if (parent.Controls.GetChildIndex(visualOrder[i]) != wanted) parent.Controls.SetChildIndex(visualOrder[i], wanted);
            }
        }
    }

    /// <summary>
    /// Kaydırma alanı + keyframe düğmeleri (G70). G98 Aşama 2: tek satırdır; düğmeler ayarın üst satırında, değerin solunda durur (ScrubSide):
    ///   [ad ........ ▷ ‹ ◆ › değer] ve altında ince çizgi   — ◇ anahtar yok · ◈ anahtar başka anda · ◆ kafada anahtar var; ‹ › yalnız anahtar varken.
    /// Kaç anahtar olduğu ◆ düğmesinin ipucunda ve erişilebilir açıklamasında yazar.
    /// Yalnız görünüm: ◆ / ◀ / ▶ tıklamasının ne yapacağına satırı kullanan denetçi karar verir (komut gönderir).
    /// </summary>
    internal sealed class KeyframeRow : Control, IThemeContainer
    {

        private readonly ScrubSlider _scrub;
        private readonly Control _side;
        private readonly EditStripButton _prev, _key, _next;
        private KeyframeState _state;
        private readonly ToolTip _tips;
        private string _disabledReason;
        private bool _reasonShown;

        public KeyframeRow(ScrubSlider scrub, Control side, ToolTip tips)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _scrub = scrub;
            _side = side;
            _tips = tips;
            string label = scrub.Label;
            _prev = Button("◀", UiText.F("keyframe.prevName", label));
            _key = Button("◇", UiText.F("keyframe.toggleName", label));
            _next = Button("▶", UiText.F("keyframe.nextName", label));
            if (tips != null)
            {
                tips.SetToolTip(_prev, UiText.T("keyframe.prevTip"));
                tips.SetToolTip(_key, UiText.T("keyframe.toggleTip"));
                tips.SetToolTip(_next, UiText.T("keyframe.nextTip"));
            }
            _key.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) ShowKeyMenu(); };   // G107: klip ve yazıdaki gibi
            Dock = DockStyle.Top;
            AccessibleName = label;
            scrub.Stacked = true;
            if (side != null) Controls.Add(side);   // önce eklenen üstte: düğmeler kaydırıcının üst satırında durur
            Controls.Add(_key);
            Controls.Add(_prev);
            Controls.Add(_next);
            Controls.Add(scrub);
            _prev.Visible = false;
            _next.Visible = false;
            Height = NaturalHeight;
        }

        /// <summary>
        /// ◆ kapalıyken NEDEN kapalı olduğu. Kapalı düğme fare almaz (kendi ipucu çıkmaz), o yüzden satırın fare hareketinden gösterilir.
        /// </summary>
        public string DisabledReason
        {
            get { return _disabledReason; }
            set { _disabledReason = value; if (string.IsNullOrEmpty(value)) ShowReason(false); }
        }

        /// <summary>Neden ipucu şu an gösteriliyor mu (test)?</summary>
        public bool ReasonShown { get { return _reasonShown; } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            ShowReason(!_key.Enabled && !string.IsNullOrEmpty(_disabledReason) && _key.Bounds.Contains(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); ShowReason(false); }

        private void ShowReason(bool on)
        {
            if (on == _reasonShown || _tips == null) return;
            _reasonShown = on;
            if (on) _tips.Show(_disabledReason, this, _key.Left, _key.Bottom + UiTheme.Space1);
            else _tips.Hide(this);
        }

        private static EditStripButton Button(string glyph, string name)
        {
            var b = new EditStripButton { Glyph = glyph, GlyphIsText = true, AccessibleName = name };
            ScrubSide.Style(b);
            return b;
        }

        /// <summary>◆ sağ tık → "Bu alanın tüm anahtarlarını sil". Komutu satırı kullanan denetçi gönderir.</summary>
        public event EventHandler ClearKeysRequested;

        /// <summary>Açık ◆ menüsü (test); kapalıysa null.</summary>
        public ContextMenuStrip OpenKeyMenu { get; private set; }

        private void ShowKeyMenu()
        {
            if (ClearKeysRequested == null) return;
            var menu = new ContextMenuStrip();
            ThemeToolStripRenderer.Style(menu);
            var clear = new ToolStripMenuItem(LayerInspector.ClearKeysText + (_state.Count > 0 ? " (" + _state.Count + ")" : "")) { Enabled = _state.Count > 0 };
            clear.Click += (s, e) => { var h = ClearKeysRequested; if (h != null) h(this, EventArgs.Empty); };
            menu.Items.Add(clear);
            OpenKeyMenu = menu;
            menu.Closed += (s, e) =>
            {
                if (OpenKeyMenu == menu) OpenKeyMenu = null;
                if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(menu.Dispose));
            };
            menu.Show(_key, new Point(0, _key.Height));
        }

        public ScrubSlider Scrub { get { return _scrub; } }
        public EditStripButton PrevButton { get { return _prev; } }
        public EditStripButton KeyButton { get { return _key; } }
        public EditStripButton NextButton { get { return _next; } }
        public KeyframeState State { get { return _state; } }

        /// <summary>◆ ipucundaki durum yazısı (alan anahtarsızsa boş).</summary>
        public string StatusText
        {
            get
            {
                if (_state.Count == 0) return "";
                return _state.Here ? UiText.F("keyframe.here", _state.HereIndex, _state.Count) : UiText.F("keyframe.count", _state.Count);
            }
        }

        /// <summary>Gösterimi günceller.</summary>
        public void SetState(KeyframeState state)
        {
            bool keyed = state.Count > 0;
            _state = state;
            string glyph = state.Here ? "◆" : (keyed ? "◈" : "◇");
            if (_key.Glyph != glyph) _key.Glyph = glyph;
            _key.Checked = state.Here;
            _prev.Visible = keyed;
            _next.Visible = keyed;
            _prev.Enabled = state.HasPrev;
            _next.Enabled = state.HasNext;
            if (_tips != null)
            {
                string tip = UiText.T("keyframe.toggleTip");
                _tips.SetToolTip(_key, keyed ? StatusText + "\n" + tip : tip);
            }
            _key.AccessibleDescription = StatusText;
            PerformLayout();
        }

        /// <summary>Açık haldeki yükseklik (satır kapalı bölümde 0 yükseklikteyken de doğru değer).</summary>
        public int NaturalHeight { get { return UiTheme.ScrubStackedHeight + UiTheme.Space2; } }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_key == null) return;
            _scrub.SetBounds(0, 0, Width, UiTheme.ScrubStackedHeight);
            ScrubSide.Arrange(_scrub, _side, _key, _prev, _next, _state.Count > 0);
        }

        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(RoundRect.ParentBack(this)); }
    }
}
