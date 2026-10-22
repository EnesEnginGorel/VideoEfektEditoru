using System;
using System.Drawing;
using System.Windows.Forms;

namespace MyProject.UI.Effects
{
    /// <summary>
    /// Satır numaralı kod kutusu: solda numara sütunu, sağda tek aralıklı yazı tipiyle düz metin.
    /// Tab = 4 boşluk, sözcük kaydırma yok (uzun satır yana kayar; satır numarası kod satırıyla hizalı kalır).
    /// İş mantığı yok: yalnız metin ve satır konumu verir.
    /// </summary>
    public class CodeEditorBox : UserControl
    {
        private readonly RichTextBox _text = new RichTextBox();
        private readonly Panel _gutter = new Panel();

        public CodeEditorBox()
        {
            _text.Dock = DockStyle.Fill;
            _text.Font = UiTheme.MonoFont;
            _text.WordWrap = false;
            _text.AcceptsTab = true;
            _text.DetectUrls = false;
            _text.ScrollBars = RichTextBoxScrollBars.Both;
            _text.BorderStyle = BorderStyle.None;
            _text.BackColor = UiTheme.Surface;
            _text.ForeColor = UiTheme.Text;
            _text.HideSelection = false;   // odak başka yere geçse de seçili satır (GoToLine) görünür kalır

            _gutter.Dock = DockStyle.Left;
            _gutter.Width = UiTheme.GutterWidth;
            _gutter.BackColor = UiTheme.GutterBackground;
            _gutter.Paint += (s, e) => PaintGutter(e.Graphics);

            Controls.Add(_text);
            Controls.Add(_gutter);   // Left sonra eklenir: Fill'in solunda durur

            _text.TextChanged += (s, e) => { _gutter.Invalidate(); OnTextChangedInside(); };
            _text.VScroll += (s, e) => _gutter.Invalidate();
            _text.SelectionChanged += (s, e) => OnCaretMoved();
            _text.KeyDown += OnKeyDownInside;
            _text.Resize += (s, e) => _gutter.Invalidate();
            _text.FontChanged += (s, e) => _gutter.Invalidate();
        }

        /// <summary>Metin değişti (yazma, yapıştırma ya da Text atama).</summary>
        public event EventHandler CodeChanged;

        /// <summary>İmleç başka satıra geçti ya da taşındı.</summary>
        public event EventHandler CaretMoved;

        public string Code
        {
            get { return _text.Text; }
            set { _text.Text = value ?? ""; }
        }

        /// <summary>İmlecin bulunduğu 1 tabanlı satır.</summary>
        public int CaretLine
        {
            get { return _text.GetLineFromCharIndex(_text.SelectionStart) + 1; }
        }

        /// <summary>Metindeki satır sayısı (boş metin = 1).</summary>
        public int LineCount
        {
            get { return _text.GetLineFromCharIndex(_text.TextLength) + 1; }
        }

        /// <summary>İmleci 1 tabanlı satırın başına götürür ve satırı seçer. Aralık dışı satır en yakın uca çekilir.</summary>
        public void GoToLine(int line)
        {
            int index = Math.Max(0, Math.Min(LineCount, line) - 1);
            int start = _text.GetFirstCharIndexFromLine(index);
            if (start < 0) return;
            int end = index + 1 < LineCount ? _text.GetFirstCharIndexFromLine(index + 1) - 1 : _text.TextLength;
            _text.Select(start, Math.Max(0, end - start));
            _text.ScrollToCaret();
            _text.Focus();
        }

        /// <summary>Kod kutusunun kendisi (odak/klavye için).</summary>
        public new bool Focus()
        {
            return _text.Focus();
        }

        private void OnTextChangedInside()
        {
            var handler = CodeChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void OnCaretMoved()
        {
            var handler = CaretMoved;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        /// <summary>Tab tuşu: sekme karakteri yerine 4 boşluk.</summary>
        private void OnKeyDownInside(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Tab && !e.Control && !e.Alt)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                _text.SelectedText = new string(' ', UiTheme.CodeTabSpaces);
            }
        }

        /// <summary>Görünen satırların numaralarını, kod satırlarının yüksekliğine hizalı çizer.</summary>
        private void PaintGutter(Graphics g)
        {
            int first = _text.GetLineFromCharIndex(_text.GetCharIndexFromPosition(new Point(0, 0)));
            int last = LineCount - 1;
            var flags = TextFormatFlags.Right | TextFormatFlags.Top | TextFormatFlags.NoPadding;
            int lineHeight = _text.Font.Height;
            int caretLine = CaretLine - 1;
            for (int i = first; i <= last; i++)
            {
                int start = _text.GetFirstCharIndexFromLine(i);
                if (start < 0) break;
                int y = _text.GetPositionFromCharIndex(start).Y;
                if (y > _gutter.Height) break;
                var rect = new Rectangle(0, y, _gutter.Width - UiTheme.SmallGap, lineHeight);
                TextRenderer.DrawText(g, (i + 1).ToString(), i == caretLine ? UiTheme.BoldFont : _text.Font, rect, i == caretLine ? UiTheme.Text : UiTheme.GutterText, flags);
            }
        }
    }
}
