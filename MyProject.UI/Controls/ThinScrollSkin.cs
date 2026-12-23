using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// AutoScroll'lu bir panelin Windows kaydırma çubuğu yerine ince tutamak (G98). Kaydırmanın kendisi WinForms'ta kalır (tekerlek, Tab, AutoScrollPosition);
    /// burada yalnız pencerenin çerçeve bölgesi değişir: sistem çubukları kaldırılır, sağda ScrollBarSize genişliğinde bir şerit ayrılır ve tutamak oraya çizilir.
    /// Böylece ne ayrı renkli bir sütun ne de iki çubuğun kesiştiği gri köşe kalır; yatay çubuk hiç görünmez.
    /// Kullanım: kontrolün WndProc'u <see cref="Process"/>'i, OnLayout'u <see cref="Sync"/>'i çağırır.
    /// </summary>
    internal sealed class ThinScrollSkin
    {
        public delegate void BaseProc(ref Message m);

        private const int WM_PAINT = 0x000F, WM_NCCALCSIZE = 0x0083, WM_NCHITTEST = 0x0084, WM_NCPAINT = 0x0085, WM_NCMOUSEMOVE = 0x00A0, WM_NCLBUTTONDOWN = 0x00A1,
            WM_NCLBUTTONDBLCLK = 0x00A3, WM_NCMOUSELEAVE = 0x02A2, WM_MOUSEMOVE = 0x0200, WM_LBUTTONUP = 0x0202, WM_CAPTURECHANGED = 0x0215, WM_PRINT = 0x0317;
        private const int GWL_STYLE = -16, WS_HSCROLL = 0x00100000, WS_VSCROLL = 0x00200000, HTCLIENT = 1, HTBORDER = 18, PRF_NONCLIENT = 2;
        private const uint SWP_FRAME = 0x0020 | 0x0001 | 0x0002 | 0x0004 | 0x0010;   // FRAMECHANGED | NOSIZE | NOMOVE | NOZORDER | NOACTIVATE

        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct TRACK { public int Size; public uint Flags; public IntPtr Hwnd; public uint Hover; }
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr GetWindowDC(IntPtr h);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool TrackMouseEvent(ref TRACK t);

        private readonly ScrollableControl _c;
        private bool _reserved;    // şerit şu an ayrılmış mı
        private bool _hot, _dragging;
        private int _grab;         // sürüklemede fare ile tutamağın üstü arası

        private readonly BaseProc _base;

        public ThinScrollSkin(ScrollableControl control, BaseProc wndProc) { _c = control; _base = wndProc; }

        private bool Needed { get { return _c.VerticalScroll.Visible; } }
        private int MaxValue { get { return Math.Max(0, _c.VerticalScroll.Maximum - _c.VerticalScroll.LargeChange + 1); } }

        /// <summary>Tutamağın pencere koordinatındaki yeri; kaydırılacak bir şey yoksa Empty (test de kullanır).</summary>
        public Rectangle Thumb
        {
            get
            {
                if (!_reserved || MaxValue <= 0) return Rectangle.Empty;
                int track = _c.Height - 2 * UiTheme.ScrollBarEndPad;
                double share = Math.Min(1.0, _c.VerticalScroll.LargeChange / (double)(_c.VerticalScroll.Maximum + 1));
                int length = Math.Max(Math.Min(UiTheme.ScrollBarMinThumb, track), (int)(track * share));
                int thick = _hot || _dragging ? UiTheme.ScrollBarThickness : UiTheme.ScrollBarThickness - 2;
                int y = UiTheme.ScrollBarEndPad + (int)Math.Round((track - length) * Math.Min(1.0, -_c.AutoScrollPosition.Y / (double)MaxValue));
                return new Rectangle(_c.Width - (UiTheme.ScrollBarSize + thick) / 2, y, thick, length);
            }
        }

        /// <summary>Yerleşimden sonra: çubuk gereği değiştiyse çerçeve yeniden hesaplanır (sistem çubuğu stili olmadığı için Windows bunu kendisi yapmaz).</summary>
        public void Sync()
        {
            if (!_c.IsHandleCreated) return;
            if (_reserved != Needed) SetWindowPos(_c.Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_FRAME);
            else Repaint();
        }

        public void Process(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_NCCALCSIZE:
                    int style = GetWindowLong(m.HWnd, GWL_STYLE);
                    if ((style & (WS_HSCROLL | WS_VSCROLL)) != 0) SetWindowLong(m.HWnd, GWL_STYLE, style & ~(WS_HSCROLL | WS_VSCROLL));
                    _base(ref m);
                    _reserved = Needed;
                    if (_reserved)
                    {
                        var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));   // ilk alan: yeni iç alan
                        r.Right = Math.Max(r.Left, r.Right - UiTheme.ScrollBarSize);
                        Marshal.StructureToPtr(r, m.LParam, false);
                    }
                    return;
                case WM_NCPAINT:
                    _base(ref m);
                    Repaint();
                    return;
                case WM_PAINT:
                    _base(ref m);
                    Repaint();
                    return;
                case WM_PRINT:   // DrawToBitmap
                    _base(ref m);
                    if (_reserved && (m.LParam.ToInt64() & PRF_NONCLIENT) != 0) using (Graphics g = Graphics.FromHdc(m.WParam)) Draw(g);
                    return;
                case WM_NCHITTEST:
                    _base(ref m);
                    if (_reserved && WindowPoint(m.LParam).X >= _c.Width - UiTheme.ScrollBarSize) m.Result = (IntPtr)HTBORDER;
                    return;
                case WM_NCLBUTTONDOWN:
                case WM_NCLBUTTONDBLCLK:
                    if (_reserved && Press(WindowPoint(m.LParam))) { m.Result = IntPtr.Zero; return; }
                    break;
                case WM_NCMOUSEMOVE:
                    if (_reserved) SetHot(true);
                    break;
                case WM_NCMOUSELEAVE:
                    SetHot(false);
                    break;
                case WM_MOUSEMOVE:
                    if (_dragging) { Drag(unchecked((short)((m.LParam.ToInt64() >> 16) & 0xFFFF))); return; }
                    break;
                case WM_LBUTTONUP:
                    if (_dragging) { _c.Capture = false; return; }
                    break;
                case WM_CAPTURECHANGED:
                    if (_dragging) { _dragging = false; Repaint(); }
                    break;
            }
            _base(ref m);
        }

        private Point WindowPoint(IntPtr lParam)
        {
            RECT r;
            GetWindowRect(_c.Handle, out r);
            long v = lParam.ToInt64();
            return new Point(unchecked((short)(v & 0xFFFF)) - r.Left, unchecked((short)((v >> 16) & 0xFFFF)) - r.Top);
        }

        private bool Press(Point p)
        {
            Rectangle thumb = Thumb;
            if (thumb.IsEmpty) return false;
            if (p.Y >= thumb.Top && p.Y < thumb.Bottom)
            {
                _dragging = true;
                _grab = p.Y - thumb.Top;
                _c.Capture = true;
                Repaint();
            }
            else MoveTo(-_c.AutoScrollPosition.Y + (p.Y < thumb.Top ? -1 : 1) * _c.VerticalScroll.LargeChange);   // tutamağın dışı: bir sayfa
            return true;
        }

        private void Drag(int y)
        {
            int free = _c.Height - 2 * UiTheme.ScrollBarEndPad - Thumb.Height;
            if (free > 0) MoveTo((int)Math.Round((y - _grab - UiTheme.ScrollBarEndPad) * (double)MaxValue / free));
        }

        private void MoveTo(int value)
        {
            _c.AutoScrollPosition = new Point(0, Math.Max(0, Math.Min(MaxValue, value)));
            SmoothScroll.PaintPending(_c);
            Repaint();
        }

        private void SetHot(bool on)
        {
            if (on)
            {
                var t = new TRACK { Size = Marshal.SizeOf(typeof(TRACK)), Flags = 0x12, Hwnd = _c.Handle };   // TME_LEAVE | TME_NONCLIENT
                TrackMouseEvent(ref t);
            }
            if (_hot == on) return;
            _hot = on;
            Repaint();
        }

        /// <summary>Şeridi hemen çizer.</summary>
        public void Repaint()
        {
            if (!_reserved || !_c.IsHandleCreated || !_c.Visible) return;
            IntPtr dc = GetWindowDC(_c.Handle);
            if (dc == IntPtr.Zero) return;
            try { using (Graphics g = Graphics.FromHdc(dc)) Draw(g); }
            finally { ReleaseDC(_c.Handle, dc); }
        }

        private void Draw(Graphics g)
        {
            var strip = new Rectangle(_c.Width - UiTheme.ScrollBarSize, 0, UiTheme.ScrollBarSize, _c.Height);
            using (var buffer = new Bitmap(Math.Max(1, strip.Width), Math.Max(1, strip.Height)))   // titremesin
            {
                using (Graphics b = Graphics.FromImage(buffer))
                {
                    b.Clear(_c.BackColor);
                    Rectangle thumb = Thumb;
                    if (!thumb.IsEmpty)
                    {
                        thumb.Offset(-strip.X, 0);
                        RoundRect.Smooth(b);
                        RoundRect.Fill(b, thumb, thumb.Width / 2f, _hot || _dragging ? UiTheme.MutedText : UiTheme.Border);
                    }
                }
                g.DrawImageUnscaled(buffer, strip.Location);
            }
        }
    }
}
