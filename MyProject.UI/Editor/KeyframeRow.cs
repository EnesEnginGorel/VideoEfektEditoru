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
    /// Kaydırma alanı + keyframe düğmeleri (G70; LayerInspector'daki KeyLine + ◀ ◆ ▶ kalıbının paylaşılan hâli). Dar panelde kaydırma alanı
    /// daralmasın diye iki satırdır:
    ///   1. satır: [kaydırma alanı] [(varsa) Göster ▷] [◆]           — ◇ anahtar yok · ◈ anahtar başka anda · ◆ (vurgu çerçeveli) kafada anahtar var
    ///   2. satır (YALNIZ alan anahtarlıyken): [◀] "yazılı durum" [▶]  — vurgu renginde; kafa anahtarın üstündeyse yazı vurgu zeminli şerit olur
    /// Yalnız görünüm: ◆ / ◀ / ▶ tıklamasının ne yapacağına satırı kullanan denetçi karar verir (komut gönderir).
    /// </summary>
    internal sealed class KeyframeRow : Control, IThemeContainer
    {
        internal const int GlyphButtonWidth = 24;
        private const int StripGap = 2;

        private readonly ScrubSlider _scrub;
        private readonly Control _side;
        private readonly EditStripButton _prev, _key, _next;
        private KeyframeState _state;

        public KeyframeRow(ScrubSlider scrub, Control side, ToolTip tips)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _scrub = scrub;
            _side = side;
            string label = scrub.Label;
            _prev = Button("◀", label + ": önceki anahtar");
            _key = Button("◇", label + ": anahtar ekle / sil");
            _next = Button("▶", label + ": sonraki anahtar");
            if (tips != null)
            {
                tips.SetToolTip(_prev, "Önceki anahtara git");
                tips.SetToolTip(_key, "Keyframe: oynatma çizgisinde anahtar ekle / sil (dolu ◆ = burada anahtar var, ◈ = başka anda var, ◇ = yok)");
                tips.SetToolTip(_next, "Sonraki anahtara git");
            }
            Dock = DockStyle.Top;
            AccessibleName = label;
            Controls.Add(scrub);
            if (side != null) Controls.Add(side);
            Controls.Add(_key);
            Controls.Add(_prev);
            Controls.Add(_next);
            _prev.Visible = false;
            _next.Visible = false;
            Height = HeightFor(false);
        }

        private static EditStripButton Button(string glyph, string name)
        {
            return new EditStripButton
            {
                Glyph = glyph, GlyphIsText = true, AccessibleName = name, TabStop = false,
                Width = GlyphButtonWidth, Height = UiTheme.ControlHeight - UiTheme.Space1 * 2
            };
        }

        public ScrubSlider Scrub { get { return _scrub; } }
        public EditStripButton PrevButton { get { return _prev; } }
        public EditStripButton KeyButton { get { return _key; } }
        public EditStripButton NextButton { get { return _next; } }
        public KeyframeState State { get { return _state; } }

        /// <summary>İkinci satırdaki yazı (alan anahtarsızsa boş). Test/tanı için de.</summary>
        public string StatusText
        {
            get
            {
                if (_state.Count == 0) return "";
                return _state.Here ? "◆ Buradaki anahtar " + _state.HereIndex + "/" + _state.Count : "Anahtarlı: " + _state.Count + " anahtar";
            }
        }

        private static int HeightFor(bool keyed)
        {
            return UiTheme.ScrubHeight + (keyed ? StripGap + UiTheme.ControlHeight - UiTheme.Space1 * 2 : 0) + UiTheme.Space2;
        }

        /// <summary>Gösterimi günceller. Satır yüksekliği değiştiyse true (kapsayıcı kartlarını yeniden ölçmeli).</summary>
        public bool SetState(KeyframeState state)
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
            Invalidate();
            return SetHeightFor(keyed);
        }

        private bool _tall;

        private bool SetHeightFor(bool keyed)
        {
            if (_tall == keyed) return false;
            _tall = keyed;
            // Yükseklik 0 = kapalı "Gelişmiş" bölümünde gizli satır: kapsayıcı açarken NaturalHeight'ı kullanır
            if (Height != 0) Height = HeightFor(keyed);
            return true;
        }

        /// <summary>Açık haldeki yükseklik (satır kapalı bölümde 0 yükseklikteyken de doğru değer).</summary>
        public int NaturalHeight { get { return HeightFor(_tall); } }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_key == null) return;
            int right = Width;
            _key.Location = new Point(right - _key.Width, (UiTheme.ScrubHeight - _key.Height) / 2);
            right = _key.Left - UiTheme.Space1;
            if (_side != null)
            {
                _side.Location = new Point(right - _side.Width, (UiTheme.ScrubHeight - _side.Height) / 2);
                right = _side.Left - UiTheme.Space1;
            }
            _scrub.SetBounds(0, 0, Math.Max(0, right), UiTheme.ScrubHeight);
            int y = UiTheme.ScrubHeight + StripGap;
            _prev.Location = new Point(0, y);
            _next.Location = new Point(Width - _next.Width, y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            if (_state.Count == 0) return;
            var strip = new Rectangle(GlyphButtonWidth + UiTheme.Space1, UiTheme.ScrubHeight + StripGap,
                Math.Max(0, Width - 2 * (GlyphButtonWidth + UiTheme.Space1)), UiTheme.ControlHeight - UiTheme.Space1 * 2);
            Color fore = UiTheme.Accent;
            if (_state.Here)
            {
                RoundRect.Smooth(g);
                RoundRect.Fill(g, new RectangleF(strip.X, strip.Y, strip.Width, strip.Height), UiTheme.RadiusSmall, UiTheme.Accent);
                fore = UiTheme.AccentText;
            }
            else
                using (var pen = new Pen(UiTheme.Accent))
                    g.DrawLine(pen, strip.Left, strip.Bottom - 1, strip.Right - 1, strip.Bottom - 1);
            TextRenderer.DrawText(g, StatusText, UiTheme.CaptionFont, strip, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }
}
