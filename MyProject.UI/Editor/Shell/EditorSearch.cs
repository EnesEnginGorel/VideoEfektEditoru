using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor.Shell
{
    /// <summary>Aramada çıkan bir satır: ne olduğu, hangi bölümden geldiği ve seçilince ne yapacağı.</summary>
    public sealed class SearchEntry
    {
        public string Title;
        public string Group;
        public string Keys;      // kısayol (yoksa null)
        public string Extra;     // yalnız eşleşmeye katılan ek metin (öteki dildeki ad…)
        public bool OnlyWhenTyped;   // yüzlerce olabilen adlar (efekt, geçiş, arka plan): kutu boşken listelenmez
        public Action Run;
    }

    /// <summary>
    /// Arama (Ctrl+K). Üst çubukta yalnız onu açan kutu durur; arama pencerenin ortasında, arkası kararmış bir kartta açılır. Kutu boşken de bütün
    /// özellikler sırayla listelenir: kullanıcı adını bilmediği şeyi gezerek bulur; efekt, geçiş ve kombo adları yazınca katılır.
    /// ↑/↓ gezer, Enter çalıştırır, Esc ya da dışarıya tık kapatır. Neyin arandığını form verir (Provider); her açılışta bir kez okunur.
    /// Kart formun çocuğudur, odak ve kısayollar formda kalır (ayrı pencere olsaydı her kapanışta kütüphane yeniden okunurdu). Karartma ise önizlemenin
    /// ekran kartı yüzeyini de örtebilsin diye odak almayan yarı saydam bir penceredir; kartın yeri ondan kesilir.
    /// </summary>
    public sealed class EditorSearch : Panel, IThemeContainer
    {
        private readonly SearchTrigger _trigger = new SearchTrigger { Dock = DockStyle.Fill };
        private readonly SearchCard _card;
        private Dimmer _dim;
        private List<SearchEntry> _all;
        private Form _form;

        public Func<IEnumerable<SearchEntry>> Provider { get; set; }
        /// <summary>Üst çubuktaki kutu: tık, Enter ya da Boşluk aramayı açar.</summary>
        public Control Trigger { get { return _trigger; } }
        public RoundInputBox Box { get { return _card.Box; } }
        /// <summary>Sonuç listesi (kaydırılan içeriğin tamamı).</summary>
        public Control Popup { get { return _card.List; } }
        /// <summary>Ortadaki kart: kutu ve listenin görünen parçası.</summary>
        public Control Card { get { return _card; } }
        public IList<SearchEntry> Results { get { return _card.List.Entries; } }
        public bool IsOpen { get { return _card.Visible; } }
        public bool IsDimmed { get { return _dim != null && _dim.Visible; } }

        public EditorSearch()
        {
            Height = UiTheme.ControlHeight + UiTheme.Space1;
            _card = new SearchCard { Visible = false };
            _card.List.Picked += Pick;
            _card.Cancelled += (s, e) => Pick(null);
            _card.Box.InnerTextBox.TextChanged += (s, e) => { if (IsOpen) UpdateResults(); };
            _card.Box.InnerTextBox.LostFocus += (s, e) => { if (_card.IsHandleCreated) _card.BeginInvoke(new Action(() => { if (!IsDisposed && !_card.ContainsFocus) ClosePopup(); })); };
            _trigger.Click += (s, e) => Open();
            Controls.Add(_trigger);
        }

        public void ApplyTheme() { BackColor = UiTheme.Background; }

        public void Open()
        {
            Form form = FindForm();
            if (form == null) return;
            if (_form != form)
            {
                _form = form;
                form.Controls.Add(_card);
                form.Move += (s, e) => ClosePopup();
                form.ClientSizeChanged += (s, e) => ClosePopup();
            }
            _all = Provider == null ? new List<SearchEntry>() : Provider().ToList();
            _card.Box.Text = "";
            UiTheme.Apply(_card);
            int w = Math.Min(UiTheme.SearchCardWidth, form.ClientSize.Width - 2 * UiTheme.Space4);
            int top = form.PointToClient(PointToScreen(new Point(0, Height))).Y + UiTheme.Space2;
            _card.MaxHeight = Math.Min(UiTheme.SearchCardHeight, form.ClientSize.Height - top - UiTheme.Space4);
            _card.SetBounds((form.ClientSize.Width - w) / 2, top, w, _card.MaxHeight);
            UpdateResults();
            _card.Visible = true;
            _card.BringToFront();
            if (_dim == null) { _dim = new Dimmer(); _dim.MouseDown += (s, e) => ClosePopup(); }
            _dim.ShowOver(form, _card.Bounds);
            _card.Box.Focus();
        }

        /// <summary>Kart sonuç sayısı kadar uzar: tek sonuçta altında boş alan kalmaz.</summary>
        private void ShowEntries(List<SearchEntry> entries)
        {
            _card.ShowEntries(entries);
            if (_card.Visible && _dim != null && _dim.Visible) _dim.ShowOver(_form, _card.Bounds);
        }

        public void ClosePopup()
        {
            if (_dim != null) _dim.Hide();
            _card.Visible = false;
            _all = null;
        }

        private void UpdateResults()
        {
            string needle = LibraryPanel.Normalize(_card.Box.Text.Trim());
            if (needle.Length == 0) { ShowEntries(_all.Where(x => !x.OnlyWhenTyped).ToList()); return; }
            string[] words = needle.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            ShowEntries(_all.Select(x => new { x, t = LibraryPanel.Normalize(x.Title), all = LibraryPanel.Normalize(x.Title + " " + x.Extra + " " + x.Group) })
                .Where(x => words.All(w => x.all.Contains(w)))
                .OrderBy(x => x.t.StartsWith(needle, StringComparison.Ordinal) ? 0 : x.t.Contains(" " + needle) ? 1 : x.t.Contains(needle) ? 2 : 3)   // adı öyle BAŞLAYAN önce
                .Select(x => x.x).ToList());
        }

        private void Pick(SearchEntry entry)
        {
            ClosePopup();
            if (_form != null) _form.ActiveControl = null;   // odak kutudan çıksın: kısayollar yeniden çalışır
            if (entry != null && entry.Run != null) entry.Run();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _dim != null) _dim.Dispose();
            if (disposing && !_card.IsDisposed) _card.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>Üst çubuktaki kutu görünümlü düğme.</summary>
        private sealed class SearchTrigger : RoundButton
        {
            private bool _hot;
            public SearchTrigger() { Text = UiText.T("shell.search"); AccessibleName = UiText.T("shell.searchName"); }
            protected override void OnMouseEnter(EventArgs e) { _hot = true; base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hot = false; base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(RoundRect.ParentBack(this));
                RoundRect.Smooth(g);
                var body = new RectangleF(1, 1, Width - 2, Height - 2);
                RoundRect.Fill(g, body, UiTheme.Radius, _hot ? UiTheme.SurfaceHover : UiTheme.InputBackground);
                RoundRect.Stroke(g, body, UiTheme.Radius, Focused && ShowFocusCues ? UiTheme.Accent : UiTheme.Border, UiTheme.InputBorderWidth);
                const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
                TextRenderer.DrawText(g, IconGlyphs.Search, UiTheme.IconFont(UiTheme.IconGlyphSize), new Rectangle(UiTheme.Space3, 0, UiTheme.InputGlyphWidth, Height), UiTheme.MutedText, flags);
                const string keys = "Ctrl+K";
                int x = UiTheme.Space3 + UiTheme.InputGlyphWidth + UiTheme.Space1, kw = TextRenderer.MeasureText(g, keys, UiTheme.CaptionFont, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + 1;
                TextRenderer.DrawText(g, keys, UiTheme.CaptionFont, new Rectangle(Width - UiTheme.Space3 - kw, 0, kw, Height), UiTheme.MutedText, flags);
                TextRenderer.DrawText(g, Text, UiTheme.BodyFont, new Rectangle(x, 0, Math.Max(0, Width - UiTheme.Space3 - kw - UiTheme.Space2 - x), Height), UiTheme.MutedText, flags);
            }
        }

        /// <summary>Formun üstünü örten, odak almayan yarı saydam pencere; kartın yeri açık kalır.</summary>
        private sealed class Dimmer : Form
        {
            public Dimmer()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                BackColor = UiTheme.PreviewBackground;
                Opacity = UiTheme.SearchDim;
                AccessibleRole = AccessibleRole.None;
            }

            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams { get { CreateParams p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; } }   // NOACTIVATE | TOOLWINDOW

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; }   // WM_MOUSEACTIVATE → etkinleşme, tıkı yine al
                base.WndProc(ref m);
            }

            public void ShowOver(Form form, Rectangle hole)
            {
                Bounds = form.RectangleToScreen(form.ClientRectangle);
                var region = new Region(new Rectangle(Point.Empty, form.ClientSize));
                using (System.Drawing.Drawing2D.GraphicsPath path = RoundRect.Path(hole, UiTheme.RadiusLarge)) region.Exclude(path);
                Region old = Region;
                Region = region;
                if (old != null) old.Dispose();
                if (!Visible) Show(form);
                Bounds = form.RectangleToScreen(form.ClientRectangle);
            }
        }

        /// <summary>Ortadaki kart: üstte yazı kutusu, altında kaydırılan liste.</summary>
        private sealed class SearchCard : Panel, IThemeContainer
        {
            public readonly RoundInputBox Box = new RoundInputBox { Dock = DockStyle.Top, Height = UiTheme.SearchCardBoxHeight, Glyph = IconGlyphs.Search, PlaceholderText = UiText.T("shell.searchExample"), AccessibleName = UiText.T("shell.searchName") };
            public readonly ResultList List = new ResultList();
            private readonly SmoothScrollPanel _scroll = new SmoothScrollPanel { Dock = DockStyle.Fill };
            public event EventHandler Cancelled;

            public SearchCard()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                Padding = new Padding(UiTheme.Space3, UiTheme.Space3, UiTheme.Space2, UiTheme.Space2);
                _scroll.Controls.Add(List);
                Controls.Add(_scroll);
                Controls.Add(new Panel { Dock = DockStyle.Top, Height = UiTheme.Space2 });
                Controls.Add(Box);
                _scroll.Resize += (s, e) => Fit();
                List.CurrentMoved += (s, e) => Reveal();
            }

            public void ApplyTheme() { BackColor = UiTheme.Surface; Invalidate(); }

            public int MaxHeight;

            public void ShowEntries(List<SearchEntry> entries)
            {
                _scroll.AutoScrollPosition = Point.Empty;
                List.SetEntries(entries);
                Height = Math.Min(MaxHeight, Padding.Vertical + Box.Height + UiTheme.Space2 + List.NeededHeight);
                Fit();
            }

            private void Fit()
            {
                int h = List.NeededHeight, w = _scroll.Width - (h > _scroll.Height ? UiTheme.ScrollBarAllowance : 0);
                List.SetBounds(0, _scroll.AutoScrollPosition.Y, w, h);
                _scroll.AutoScrollMinSize = new Size(0, h);
                _scroll.PerformLayout();   // boy değişirken atanan ölçü kaydırma aralığına hemen yansımıyordu (kart uzayınca liste kaymıyordu)
            }

            /// <summary>Oklarla gezilen satır görünür kalsın.</summary>
            private void Reveal()
            {
                Rectangle r = List.CurrentRect;
                int y = -_scroll.AutoScrollPosition.Y;
                if (r.Top < y) y = r.Top; else if (r.Bottom > y + _scroll.Height) y = r.Bottom - _scroll.Height; else return;
                _scroll.AutoScrollPosition = new Point(0, y);
            }

            protected override void OnSizeChanged(EventArgs e)
            {
                base.OnSizeChanged(e);
                Region old = Region;
                using (System.Drawing.Drawing2D.GraphicsPath path = RoundRect.Path(new RectangleF(0, 0, Width, Height), UiTheme.RadiusLarge)) Region = new Region(path);
                if (old != null) old.Dispose();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                RoundRect.Smooth(e.Graphics);
                RoundRect.Stroke(e.Graphics, RoundRect.Inset(new RectangleF(0, 0, Width, Height), 1), UiTheme.RadiusLarge, UiTheme.Border, UiTheme.InputBorderWidth);
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                switch (keyData)
                {
                    case Keys.Down: List.MoveBy(1); return true;
                    case Keys.Up: List.MoveBy(-1); return true;
                    case Keys.Enter: if (List.Current != null) List.PickCurrent(); return true;
                    case Keys.Escape: case Keys.Control | Keys.K: { var h = Cancelled; if (h != null) h(this, EventArgs.Empty); return true; }
                    case Keys.Tab: case Keys.Shift | Keys.Tab: return true;   // tek denetim: odak karartmanın arkasına kaçmasın
                }
                return base.ProcessCmdKey(ref msg, keyData);
            }
        }

        /// <summary>Açılan sonuç listesi: solda ad, sağda bölümü, en sağda kısayolu.</summary>
        private sealed class ResultList : Control, IThemeAware
        {
            private List<SearchEntry> _entries = new List<SearchEntry>();
            private int _current;
            public event Action<SearchEntry> Picked;
            public event EventHandler CurrentMoved;

            public ResultList()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                AccessibleRole = AccessibleRole.List;
                AccessibleName = UiText.T("shell.searchResults");
                Cursor = Cursors.Hand;
            }

            public IList<SearchEntry> Entries { get { return _entries; } }
            public SearchEntry Current { get { return _current >= 0 && _current < _entries.Count ? _entries[_current] : null; } }
            public int NeededHeight { get { return Math.Max(1, _entries.Count) * UiTheme.SearchRowHeight + 2 * UiTheme.Space2; } }
            public Rectangle CurrentRect { get { return RowRect(_current); } }
            public void PickCurrent() { var h = Picked; if (h != null) h(Current); }
            public void ApplyTheme() { Invalidate(); }

            public void SetEntries(List<SearchEntry> entries) { _entries = entries; _current = 0; Invalidate(); }

            public void MoveBy(int step)
            {
                if (_entries.Count == 0) return;
                _current = (_current + step + _entries.Count) % _entries.Count;
                AccessibleDescription = Current.Title;
                Invalidate();
                var h = CurrentMoved;
                if (h != null) h(this, EventArgs.Empty);
            }

            private Rectangle RowRect(int i) { return new Rectangle(UiTheme.Space2, UiTheme.Space2 + i * UiTheme.SearchRowHeight, Width - 2 * UiTheme.Space2, UiTheme.SearchRowHeight); }
            private int RowAt(Point p) { for (int i = 0; i < _entries.Count; i++) if (RowRect(i).Contains(p)) return i; return -1; }

            protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int i = RowAt(e.Location); if (i >= 0 && i != _current) { _current = i; Invalidate(); } }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                int i = RowAt(e.Location);
                var h = Picked;
                if (e.Button == MouseButtons.Left && i >= 0 && h != null) h(_entries[i]);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(UiTheme.Surface);
                RoundRect.Smooth(g);
                var left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
                if (_entries.Count == 0)
                {
                    TextRenderer.DrawText(g, UiText.T("shell.searchNone"), UiTheme.BodyFont, RowRect(0), UiTheme.MutedText, left);
                    return;
                }
                for (int i = 0; i < _entries.Count; i++)
                {
                    Rectangle r = RowRect(i);
                    if (i == _current) RoundRect.Fill(g, r, UiTheme.Radius, UiTheme.SurfaceHover);
                    SearchEntry x = _entries[i];
                    int keysLeft = r.Right - UiTheme.SearchKeysWidth, gw = Math.Min(r.Width / 3, TextRenderer.MeasureText(x.Group, UiTheme.CaptionFont).Width + UiTheme.Space1);
                    var right = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
                    TextRenderer.DrawText(g, x.Title, UiTheme.BoldFont, new Rectangle(r.X + UiTheme.Space1, r.Y, keysLeft - gw - UiTheme.Space2 - r.X, r.Height), UiTheme.Text, left);
                    TextRenderer.DrawText(g, x.Group, UiTheme.CaptionFont, new Rectangle(keysLeft - gw, r.Y, gw, r.Height), UiTheme.MutedText, right);
                    if (!string.IsNullOrEmpty(x.Keys)) TextRenderer.DrawText(g, x.Keys, UiTheme.CaptionFont, new Rectangle(keysLeft, r.Y, UiTheme.SearchKeysWidth - UiTheme.Space1, r.Height), UiTheme.MutedText, right);
                }
            }
        }
    }
}
