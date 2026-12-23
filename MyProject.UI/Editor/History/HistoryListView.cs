using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Geçmiş listesi (G64): geri alınabilen adımlar en eski → en yeni, hemen ardından yinelenebilenler (soluk). Her satır iki çizgi:
    /// üstte komut adı (eşit aralıklı yazı) + sağda saat, altta kısa özet. Şu anki konum vurgulu. Satıra tıklamak
    /// <see cref="EditorSession.JumpTo"/> çağırır (tek geri al/yinele toplu hareketi). İş mantığı yok: etiketleri Engine üretir.
    /// Yalnız görünen satırlar çizilir, 200 satırda bile çizim tek kare bütçesinde kalır.
    /// </summary>
    public sealed class HistoryListView : Control, IThemeAware
    {
        /// <summary>Listenin ilk satırı: hiçbir adım uygulanmamış hal (JumpTo(-1)).</summary>
        public static string StartLabel { get { return UiText.T("history.start"); } }

        private EditorSession _session;
        private IReadOnlyList<HistoryEntry> _entries = new List<HistoryEntry>();
        private int _position;                 // uygulanmış adım sayısı
        private readonly ThinScrollBar _bar = new ThinScrollBar { Orientation = Orientation.Vertical, AccessibleName = UiText.T("history.scroll") };
        private int _scrollPx;
        private int _hover = -1;
        private int _lastCount = -1;

        public HistoryListView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = false;
            Font = UiTheme.BodyFont;
            AccessibleName = UiText.T("history.list");
            AccessibleRole = AccessibleRole.List;
            _bar.Dock = DockStyle.Right;
            _bar.Scroll += (s, e) => { _scrollPx = _bar.Value; Invalidate(); };
            Controls.Add(_bar);
        }

        /// <summary>Oturuma bağlanır: belge her değişince liste yeniden kurulur.</summary>
        public void Attach(EditorSession session)
        {
            if (_session != null) _session.Changed -= OnSessionChanged;
            _session = session;
            if (_session != null) _session.Changed += OnSessionChanged;
            Reload();
        }

        private void OnSessionChanged(object sender, DocumentChangedEventArgs e)
        {
            Reload();
        }

        /// <summary>Son çizimin süresi (ms). Tanı/test için.</summary>
        public double LastPaintMs { get; private set; }

        /// <summary>Listedeki satır sayısı (başlangıç satırı dahil).</summary>
        public int RowCount { get { return _entries.Count + 1; } }

        /// <summary>Şu anki konumun satırı (0 = başlangıç; k = k. adım uygulanmış son adım).</summary>
        public int CurrentRow { get { return _position; } }

        public int ScrollOffset { get { return _scrollPx; } }

        /// <summary>Satır r'nin yüzey dikdörtgeni (kaydırma uygulanmış; görünmüyorsa da hesaplanır).</summary>
        public Rectangle RowRect(int row)
        {
            return new Rectangle(0, row * UiTheme.HistoryRowHeight - _scrollPx, Math.Max(1, Width - (_bar.Visible ? _bar.Width : 0)), UiTheme.HistoryRowHeight);
        }

        /// <summary>Satırın komut adı (başlangıç satırı için <see cref="StartLabel"/>).</summary>
        public string RowCommand(int row)
        {
            return row == 0 ? StartLabel : EngineText.Of(_entries[row - 1].CommandText);
        }

        public string RowSummary(int row)
        {
            return row == 0 ? UiText.T("history.initialState") : EngineText.Of(_entries[row - 1].SummaryText);
        }

        public bool RowIsRedoable(int row)
        {
            return row > 0 && _entries[row - 1].IsRedoable;
        }

        /// <summary>Listeyi oturumdan yeniden kurar; yeni adım gelmişse en alta, aksi halde şu anki satıra kaydırır.</summary>
        public void Reload()
        {
            if (_session == null) { _entries = new List<HistoryEntry>(); _position = 0; }
            else { _entries = _session.History; _position = _session.HistoryPosition; }
            int total = RowCount;
            UpdateScrollRange();
            if (total > _lastCount && _lastCount >= 0) ScrollTo(MaxScroll());          // yeni komut: en alta
            else EnsureVisible(_position);
            _lastCount = total;
            Invalidate();
        }

        private int ContentHeight { get { return RowCount * UiTheme.HistoryRowHeight; } }

        private int MaxScroll() { return Math.Max(0, ContentHeight - Height); }

        private void UpdateScrollRange()
        {
            bool needBar = ContentHeight > Height && Height > 0;
            if (_bar.Visible != needBar) _bar.Visible = needBar;
            _bar.Minimum = 0;
            _bar.Maximum = Math.Max(0, ContentHeight - 1);
            _bar.LargeChange = Math.Max(1, Height);
            _bar.SmallChange = UiTheme.HistoryRowHeight;
            if (_scrollPx > MaxScroll()) _scrollPx = MaxScroll();
            _bar.Value = _scrollPx;
        }

        private void ScrollTo(int px)
        {
            _scrollPx = Math.Max(0, Math.Min(MaxScroll(), px));
            if (_bar.Value != _scrollPx) _bar.Value = _scrollPx;
        }

        /// <summary>Satırı görünür alana getirir (zaten görünüyorsa kaydırmaz).</summary>
        public void EnsureVisible(int row)
        {
            int top = row * UiTheme.HistoryRowHeight, bottom = top + UiTheme.HistoryRowHeight;
            if (top < _scrollPx) ScrollTo(top);
            else if (bottom > _scrollPx + Height) ScrollTo(bottom - Height);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateScrollRange();
        }

        public int HitRow(Point p)
        {
            if (p.X >= RowRect(0).Width) return -1;
            int row = (p.Y + _scrollPx) / UiTheme.HistoryRowHeight;
            return p.Y >= 0 && row >= 0 && row < RowCount ? row : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitRow(e.Location);
            if (h != _hover) { _hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollTo(_scrollPx - Math.Sign(e.Delta) * UiTheme.HistoryRowHeight * 2);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _session == null) return;
            int row = HitRow(e.Location);
            if (row < 0) return;
            // Satır k = k. adım uygulanmış hal (k = 0 başlangıç): JumpTo bir adım indeksi ister (k - 1)
            _session.JumpTo(row - 1);
        }

        public void ApplyTheme() { Invalidate(); }

        private static string TimeText(DateTime t)
        {
            DateTime local = t.Kind == DateTimeKind.Utc ? t.ToLocalTime() : t;
            return local.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var sw = Stopwatch.StartNew();
            Graphics g = e.Graphics;
            g.Clear(UiTheme.Surface);
            int width = RowRect(0).Width;
            int first = Math.Max(0, _scrollPx / UiTheme.HistoryRowHeight);
            int last = Math.Min(RowCount - 1, (_scrollPx + Height) / UiTheme.HistoryRowHeight);
            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            int lineH = UiTheme.HistoryRowHeight / 2;
            for (int row = first; row <= last; row++)
            {
                Rectangle r = RowRect(row);
                bool current = row == _position;
                bool redo = RowIsRedoable(row);
                if (current)
                {
                    using (var br = new SolidBrush(UiTheme.WithOpacity(UiTheme.Accent, UiTheme.HistoryCurrentOpacity))) g.FillRectangle(br, r);
                    using (var br = new SolidBrush(UiTheme.Accent)) g.FillRectangle(br, new Rectangle(r.Left, r.Top, UiTheme.Space1, r.Height));
                }
                else if (row == _hover)
                {
                    using (var br = new SolidBrush(UiTheme.SurfaceHover)) g.FillRectangle(br, r);
                }

                Color nameColor = redo ? UiTheme.Blend(UiTheme.Surface, UiTheme.Text, UiTheme.HistoryRedoOpacity) : UiTheme.Text;
                Color softColor = redo ? UiTheme.Blend(UiTheme.Surface, UiTheme.MutedText, UiTheme.HistoryRedoOpacity) : UiTheme.MutedText;
                int pad = UiTheme.Space3;
                string time = row == 0 ? "" : TimeText(_entries[row - 1].Time);
                var nameRect = new Rectangle(r.Left + pad, r.Top + UiTheme.Space1 / 2, width - 2 * pad - UiTheme.HistoryTimeWidth, lineH);
                var timeRect = new Rectangle(r.Right - pad - UiTheme.HistoryTimeWidth, nameRect.Top, UiTheme.HistoryTimeWidth, lineH);
                var sumRect = new Rectangle(r.Left + pad, r.Top + lineH, width - 2 * pad, lineH - UiTheme.Space1 / 2);
                TextRenderer.DrawText(g, RowCommand(row), UiTheme.MonoFont, nameRect, nameColor, flags | TextFormatFlags.Left);
                if (time.Length > 0) TextRenderer.DrawText(g, time, UiTheme.MonoFont, timeRect, softColor, flags | TextFormatFlags.Right);
                string summary = RowSummary(row);
                if (!string.IsNullOrEmpty(summary)) TextRenderer.DrawText(g, summary, UiTheme.CaptionFont, sumRect, softColor, flags | TextFormatFlags.Left);
            }
            sw.Stop();
            LastPaintMs = sw.Elapsed.TotalMilliseconds;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _session != null) { _session.Changed -= OnSessionChanged; _session = null; }
            base.Dispose(disposing);
        }
    }
}
