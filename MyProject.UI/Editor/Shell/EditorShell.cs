using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor.Shell
{
    /// <summary>
    /// Editörün iskeleti (G98): üst çubuk · [sol şerit | sol panel | orta | sağ panel] · zaman çizgisi. Yalnız YERLEŞTİRİR; içeriği form verir.
    /// Kural: sol = eklenir, orta = görülür, sağ = seçilinin ayarı, alt = zaman, üst = proje. Kart genişlikleri pencereye göre değişir;
    /// kullanıcı bir bölücüyü sürüklerse o ölçü artık onundur.
    /// </summary>
    public sealed class EditorShell : Panel
    {
        private readonly Panel _body = new Panel { Dock = DockStyle.Fill };
        private readonly Panel _upper = new Panel { Dock = DockStyle.Fill };
        private bool _userTimeline, _userLeft, _userRight, _fitting;

        public Panel TopBar { get; private set; }
        public NoticeBar Notice { get; private set; }
        public EditorRail Rail { get; private set; }
        public ShellCard LeftCard { get; private set; }
        public Panel Center { get; private set; }
        public ShellCard RightCard { get; private set; }
        public ShellCard TimelineCard { get; private set; }
        public Splitter LeftSplitter { get; private set; }
        public Splitter RightSplitter { get; private set; }
        public Splitter TimelineSplitter { get; private set; }

        public EditorShell(Panel topBar)
        {
            Dock = DockStyle.Fill;
            TopBar = topBar;
            TopBar.Dock = DockStyle.Top;
            TopBar.Height = UiTheme.ShellTopBarHeight;
            Notice = new NoticeBar { Dock = DockStyle.Top, Visible = false };
            Rail = new EditorRail { Dock = DockStyle.Left, Width = UiTheme.RailWidth };
            LeftCard = new ShellCard { Dock = DockStyle.Left, Width = UiTheme.ShellLeftWidth, Padding = new Padding(UiTheme.ShellCardPadding, UiTheme.ShellCardPadding, UiTheme.Space2, UiTheme.Space2) };
            RightCard = new ShellCard { Dock = DockStyle.Right, Width = UiTheme.ShellRightWidth, Padding = new Padding(UiTheme.Space1) };
            TimelineCard = new ShellCard { Dock = DockStyle.Bottom, Height = UiTheme.RowHeight * 11, Padding = new Padding(UiTheme.Space1) };
            Center = new Panel { Dock = DockStyle.Fill };
            LeftSplitter = NewSplitter(DockStyle.Left, UiTheme.ShellLeftWidthNarrow - UiTheme.Space5);
            RightSplitter = NewSplitter(DockStyle.Right, UiTheme.ShellRightWidthNarrow - UiTheme.Space5);
            TimelineSplitter = NewSplitter(DockStyle.Bottom, UiTheme.RowHeight * 5);

            // Dock sırası: Fill ilk eklenir; sonradan eklenen kenar önce yer alır; bölücü, boyutlandırdığı kartın hemen içinde durur
            var railGap = new Panel { Dock = DockStyle.Left, Width = UiTheme.ShellGap };
            _upper.Controls.Add(Center);
            _upper.Controls.Add(RightSplitter);
            _upper.Controls.Add(RightCard);
            _upper.Controls.Add(LeftSplitter);
            _upper.Controls.Add(LeftCard);
            _upper.Controls.Add(railGap);
            _upper.Controls.Add(Rail);
            _body.Padding = new Padding(UiTheme.ShellGap, 0, UiTheme.ShellGap, UiTheme.ShellGap);
            _body.Controls.Add(_upper);
            _body.Controls.Add(TimelineSplitter);
            _body.Controls.Add(TimelineCard);
            Controls.Add(_body);
            Controls.Add(Notice);
            Controls.Add(TopBar);
            TimelineSplitter.SplitterMoved += (s, e) => { if (!_fitting) _userTimeline = true; };
            LeftSplitter.SplitterMoved += (s, e) => { if (!_fitting) _userLeft = true; };
            RightSplitter.SplitterMoved += (s, e) => { if (!_fitting) _userRight = true; };
        }

        private static Splitter NewSplitter(DockStyle dock, int minSize)
        {
            var sp = new Splitter { Dock = dock, MinSize = minSize, MinExtra = UiTheme.RowHeight * 6 };
            if (dock == DockStyle.Bottom) sp.Height = UiTheme.ShellGap; else sp.Width = UiTheme.ShellGap;
            return sp;
        }

        /// <summary>Sol paneli açar/kapatır (şeritte açık bölüme yeniden basınca kapanır; önizleme genişler).</summary>
        public bool LeftOpen
        {
            get { return LeftCard.Visible; }
            set
            {
                if (LeftCard.Visible == value) return;
                _upper.SuspendLayout();
                LeftCard.Visible = value;
                LeftSplitter.Visible = value;
                _upper.ResumeLayout(true);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); FitCards(); }

        /// <summary>Kart ölçüleri: geniş pencerede prototipteki 292/304; dar pencerede önizlemeye yer kalsın diye küçülür. Zaman çizgisi yüksekliğin %40'ı.</summary>
        private void FitCards()
        {
            if (Width < UiTheme.SidePanelWidth || Height < UiTheme.SidePanelWidth) return;   // simge durumu
            _fitting = true;
            try
            {
                bool narrow = Width < UiTheme.ShellNarrowWidth, medium = Width < UiTheme.ShellMediumWidth;
                if (!_userLeft) LeftCard.Width = narrow ? UiTheme.ShellLeftWidthNarrow : medium ? UiTheme.ShellLeftWidthMedium : UiTheme.ShellLeftWidth;
                if (!_userRight) RightCard.Width = narrow ? UiTheme.ShellRightWidthNarrow : medium ? UiTheme.ShellRightWidthMedium : UiTheme.ShellRightWidth;
                int available = Height - UiTheme.ShellTopBarHeight;
                if (!_userTimeline) TimelineCard.Height = Math.Max(UiTheme.RowHeight * 8, Math.Min(UiTheme.RowHeight * 15, (int)(available * 0.45)));
                else TimelineCard.Height = Math.Min(TimelineCard.Height, Math.Max(UiTheme.RowHeight * 5, available - UiTheme.RowHeight * 7));
            }
            finally { _fitting = false; }
        }
    }

    /// <summary>Sol şerit: bölümler alt alta. Öğe yüksekliği RailCapacity (9) bölüm sığacak biçimde pencereye göre ayarlanır.</summary>
    public sealed class EditorRail : Panel
    {
        private readonly List<RailButton> _items = new List<RailButton>();
        private readonly ToolTip _tip = new ToolTip();

        public IList<RailButton> Items { get { return _items; } }

        public RailButton Add(RailIcon icon, string text, string tip)
        {
            var b = new RailButton(icon, text);
            b.TabIndex = _items.Count;
            _tip.SetToolTip(b, tip);
            _items.Add(b);
            Controls.Add(b);
            return b;
        }

        /// <summary>Bir öğenin yüksekliği: yer yoksa simgeye kadar küçülür, bol yerde büyümez.</summary>
        public static int ItemHeight(int available, int count)
        {
            return Math.Max(UiTheme.IconButtonSmallSize, Math.Min(UiTheme.RailItemMaxHeight, available / Math.Max(1, count)));
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int h = ItemHeight(Height, _items.Count);
            for (int i = 0; i < _items.Count; i++) _items[i].SetBounds(0, i * h, Width, h);
        }

        protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>Üst çubuğun altındaki ince bildirim satırı (kurtarılmış proje önerisi): yazı + eylem düğmeleri; pencere açmaz.</summary>
    public sealed class NoticeBar : Panel
    {
        private readonly Label _text = new Label { Dock = DockStyle.Fill, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly FlowLayoutPanel _buttons = new FlowLayoutPanel { Dock = DockStyle.Right, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };

        public NoticeBar()
        {
            Height = UiTheme.ControlHeight + UiTheme.Space2;
            Padding = new Padding(UiTheme.Space4, 0, UiTheme.Space3, UiTheme.Space2);
            Controls.Add(_text);
            Controls.Add(_buttons);
        }

        public string Message { get { return _text.Text; } set { _text.Text = value; } }

        public RoundButton AddButton(string text, Action click)
        {
            var b = new RoundButton { Text = text, AccessibleName = text, Kind = ButtonKind.Secondary, Margin = new Padding(UiTheme.Space1, 0, 0, 0) };
            b.Size = new Size(TextRenderer.MeasureText(text, UiTheme.BodyFont).Width + 2 * UiTheme.Space4, UiTheme.ControlHeight);
            b.Click += (s, e) => click();
            _buttons.Controls.Add(b);
            return b;
        }
    }

    /// <summary>
    /// Üst çubuk: ‹ · proje adı ⌄ · Kaydet/Kaydedildi · (ortada) arama · geri al · yinele · geçmiş · oran ⌄ · Dışa aktar. Ortadaki kutu daralan
    /// pencerede küçülür, yandakiler kırpılmaz.
    /// </summary>
    public sealed class EditorTopBar : Panel
    {
        private readonly List<Control> _left = new List<Control>(), _right = new List<Control>();
        private Control _center;

        public void Place(IEnumerable<Control> left, Control center, IEnumerable<Control> right)
        {
            _left.AddRange(left);
            _center = center;
            _right.AddRange(right);
            int tab = 0;
            foreach (Control c in _left.Concat(new[] { center }).Concat(_right)) { c.TabIndex = tab++; Controls.Add(c); c.SizeChanged += (s, e) => PerformLayout(); }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_center == null) return;
            int x = UiTheme.ShellGap;
            foreach (Control c in _left) { c.Location = new Point(x, (Height - c.Height) / 2); x = c.Right + UiTheme.Space1; }
            int r = Width - UiTheme.ShellGap;
            for (int i = _right.Count - 1; i >= 0; i--) { Control c = _right[i]; c.Location = new Point(r - c.Width, (Height - c.Height) / 2); r = c.Left - UiTheme.Space1; }
            int room = r - x - 2 * UiTheme.Space2;
            int w = Math.Max(0, Math.Min(UiTheme.SearchBoxWidth, room));
            // pencerenin tam ortası; soldaki ya da sağdaki grup uzunsa kalan aralığın içine itilir
            int cx = Math.Max(x + UiTheme.Space2, Math.Min((Width - w) / 2, r - UiTheme.Space2 - w));
            _center.Visible = w >= UiTheme.ButtonWidth;
            _center.SetBounds(cx, (Height - _center.Height) / 2, w, _center.Height);
        }
    }

    /// <summary>
    /// Zaman çizgisinin araç satırı: solda düzenleme araçları, ortada durum iletisi, sağda yakınlaştırma. Yer daralınca yazılar önem sırasıyla
    /// simgeye döner (sondan başa); en darda hepsi simgedir ve iletiye yine yer kalır.
    /// </summary>
    public sealed class TimelineToolbar : Panel
    {
        /// <summary>null = ayırıcı çizgi.</summary>
        private readonly List<EditStripButton> _tools = new List<EditStripButton>();
        private List<EditStripButton> _collapseOrder = new List<EditStripButton>();
        private Control _status, _zoom;
        private readonly List<int> _separators = new List<int>();

        public TimelineToolbar()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = UiTheme.TimelineToolbarHeight;
        }

        /// <param name="collapseOrder">Yazısı ilk kaybolacak düğmeden sonuncuya.</param>
        public void Place(IEnumerable<EditStripButton> tools, IEnumerable<EditStripButton> collapseOrder, Control status, Control zoom)
        {
            _tools.AddRange(tools);
            _collapseOrder = collapseOrder.ToList();
            _status = status;
            _zoom = zoom;
            foreach (EditStripButton b in _tools.Where(t => t != null)) { b.Kind = ButtonKind.Ghost; b.Height = UiTheme.ControlHeight; Controls.Add(b); }
            Controls.Add(status);
            Controls.Add(zoom);
        }

        /// <summary>Araçların hepsi simge mi (dar pencere)?</summary>
        public bool Compact { get; private set; }

        public void Arrange()
        {
            if (_status == null || Width <= 0) return;
            var texts = new HashSet<EditStripButton>(_collapseOrder);
            int statusMin = Math.Min(UiTheme.SidePanelWidth, Width / 4);
            int room = Width - _zoom.Width - statusMin - UiTheme.Space2 * 2;
            foreach (EditStripButton b in _collapseOrder)
            {
                if (ToolsWidth(texts) <= room) break;
                texts.Remove(b);
            }
            Compact = texts.Count == 0;
            _separators.Clear();
            int x = UiTheme.Space1;
            foreach (EditStripButton b in _tools)
            {
                if (b == null) { _separators.Add(x + UiTheme.Space1); x += 2 * UiTheme.Space1 + 1; continue; }
                bool text = texts.Contains(b);
                b.ShowText = text;
                b.SetBounds(x, (Height - b.Height) / 2, WidthOf(b, text), b.Height);
                x += b.Width + 2;
            }
            _zoom.Location = new Point(Width - _zoom.Width, (Height - _zoom.Height) / 2);
            _status.SetBounds(x + UiTheme.Space2, 1, Math.Max(0, _zoom.Left - x - UiTheme.Space2 * 2), Height - 2);
            Invalidate();
        }

        private static int WidthOf(EditStripButton b, bool text) { return b.NaturalWidth(text) + (text ? UiTheme.Space1 : 0); }

        private int ToolsWidth(HashSet<EditStripButton> texts)
        {
            int w = UiTheme.Space1;
            foreach (EditStripButton b in _tools) w += b == null ? 2 * UiTheme.Space1 + 1 : WidthOf(b, texts.Contains(b)) + 2;
            return w;
        }

        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Arrange(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(UiTheme.Border)) foreach (int x in _separators) e.Graphics.DrawLine(pen, x, Height / 4, x, Height - Height / 4);
        }
    }

    /// <summary>
    /// Durum iletisi: araçlarla yakınlaştırma arasındaki boşluğun ORTASINDA, en çok iki satır, sığmazsa "…" (tamamı ipucunda). Bilgi iletisi birkaç
    /// saniye sonra kaybolur (araç satırı sakin kalsın); hata Danger renginde ve yenisi gelene kadar durur. İçe aktarma/analiz sürerken altında ince ilerleme
    /// çubuğu, sağında İptal.
    /// </summary>
    public sealed class StatusView : Panel, IThemeContainer
    {
        private readonly RoundProgressBar _progress = new RoundProgressBar { Visible = false };
        private readonly RoundButton _cancel = new RoundButton { Kind = ButtonKind.Secondary, Visible = false, Text = UiText.T("common.abort"), AccessibleName = UiText.T("common.abort") };
        private readonly ToolTip _tip = new ToolTip();
        private string _message = "";
        private bool _error;
        private readonly System.Windows.Forms.Timer _fade = new System.Windows.Forms.Timer { Interval = UiTheme.StatusVisibleMs };
        private bool _faded;

        public event EventHandler CancelRequested;

        public StatusView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AccessibleRole = AccessibleRole.StatusBar;
            BackColor = UiTheme.Surface;
            _cancel.Size = new Size(TextRenderer.MeasureText(_cancel.Text, UiTheme.BodyFont).Width + 2 * UiTheme.Space3, UiTheme.ControlHeight);
            _cancel.Click += (s, e) => { var h = CancelRequested; if (h != null) h(this, EventArgs.Empty); };
            Controls.Add(_progress);
            Controls.Add(_cancel);
            _fade.Tick += (s, e) => { _fade.Stop(); _faded = !_progress.Visible; Invalidate(); };
        }

        /// <summary>İleti şu an ekranda yazılı mı (test)?</summary>
        public bool MessageShown { get { return !_faded && _message.Length > 0; } }
        public RoundButton CancelButton { get { return _cancel; } }
        public bool IsError { get { return _error; } }

        public void Show(string text, bool error)
        {
            _message = text ?? "";
            _error = error;
            AccessibleName = _message;
            _tip.SetToolTip(this, _message);
            _faded = false;
            _fade.Stop();
            if (!error) _fade.Start();
            Invalidate();
        }

        /// <summary>0–100 = görünür, eksi = gizli.</summary>
        public int Percent
        {
            get { return _progress.Visible ? (int)Math.Round(_progress.Value * 100) : -1; }
            set
            {
                _progress.Visible = _cancel.Visible = value >= 0;
                if (value >= 0) _progress.Value = Math.Max(0, Math.Min(100, value)) / 100.0;
                PerformLayout();
                Invalidate();
            }
        }

        public void ApplyTheme() { BackColor = UiTheme.Surface; Invalidate(); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            _cancel.Location = new Point(Width - _cancel.Width, (Height - _cancel.Height) / 2);
            _progress.SetBounds(0, Height - UiTheme.ProgressHeight - UiTheme.Space1, Math.Max(0, Width - _cancel.Width - UiTheme.Space2), UiTheme.ProgressHeight);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(RoundRect.ParentBack(this));
            if (_faded) return;
            bool busy = _progress.Visible;
            var area = busy ? new Rectangle(0, 0, _progress.Width, _progress.Top) : ClientRectangle;
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | (busy ? TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter : TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter);
            Size need = TextRenderer.MeasureText(e.Graphics, _message, UiTheme.CaptionFont, new Size(area.Width, int.MaxValue), flags);
            int h = Math.Min(area.Height, Math.Min(need.Height, UiTheme.CaptionFont.Height * (busy ? 1 : 2) + 2));
            var r = new Rectangle(area.X, area.Y + (area.Height - h) / 2, area.Width, h);
            TextRenderer.DrawText(e.Graphics, _message, UiTheme.CaptionFont, r, _error ? UiTheme.Danger : UiTheme.MutedText, flags);
        }

        protected override void Dispose(bool disposing) { if (disposing) { _tip.Dispose(); _fade.Dispose(); } base.Dispose(disposing); }
    }
}
