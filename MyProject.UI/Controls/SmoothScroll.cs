using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Kaydırırken iz kalmasın (G88 düzeltme 1). WinForms'un AutoScroll'u her adımda ekrandaki pikselleri kaydırıp açılan şerit için çizim İSTER;
    /// çizim iletisi (WM_PAINT) kuyrukta en düşük önceliklidir. Tekerlek/çubuk iletileri art arda gelince sıra ona gelmez, sonraki adım henüz
    /// çizilmemiş şeridi de kopyalar ve kartlar dilim dilim çoğalır. Çözüm: her adımın sonunda YALNIZ açılan şeridi beklemeden çizdirmek.
    /// </summary>
    internal static class SmoothScroll
    {
        [DllImport("user32.dll")] private static extern bool RedrawWindow(IntPtr hWnd, IntPtr rect, IntPtr region, uint flags);
        private const uint RDW_ALLCHILDREN = 0x80, RDW_UPDATENOW = 0x100;

        /// <summary>Kontrolün ve çocuklarının bekleyen çizimini hemen yapar; yeni bölge geçersiz kılmaz (temiz yer yeniden çizilmez).</summary>
        public static void PaintPending(Control c)
        {
            if (c.IsHandleCreated && c.Visible) RedrawWindow(c.Handle, IntPtr.Zero, IntPtr.Zero, RDW_ALLCHILDREN | RDW_UPDATENOW);
        }

        /// <summary>Odaklanan kontrolü görünür kılan kaydırma (Tab, ok tuşu): konuma burada gidilir ve çizilir. Dönüş: varılan konum (WinForms aynı yeri yeniden kaydırmaz).</summary>
        public static Point MoveTo(ScrollableControl c, Point target)
        {
            if (target != c.DisplayRectangle.Location)
            {
                c.AutoScrollPosition = new Point(-target.X, -target.Y);
                PaintPending(c);
            }
            return c.DisplayRectangle.Location;
        }
    }

    /// <summary>İz bırakmadan kayan Panel: tekerlek, kaydırma çubuğu, Tab/ok tuşu ve ScrollTo kapsanır.</summary>
    public class SmoothScrollPanel : Panel
    {
        private readonly ThinScrollSkin _skin;   // G98: ince tutamak

        public SmoothScrollPanel()
        {
            _skin = new ThinScrollSkin(this, base.WndProc);
            AutoScroll = true;
        }

        /// <summary>Kaydırma tutamağının pencere koordinatındaki yeri; kaydırılacak bir şey yoksa Empty (test).</summary>
        public Rectangle ScrollThumb { get { return _skin.Thumb; } }

        protected override void WndProc(ref Message m) { if (_skin == null) base.WndProc(ref m); else _skin.Process(ref m); }
        protected override void OnLayout(LayoutEventArgs levent) { base.OnLayout(levent); if (_skin != null) _skin.Sync(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); SmoothScroll.PaintPending(this); _skin.Repaint(); }
        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); SmoothScroll.PaintPending(this); _skin.Repaint(); }
        protected override Point ScrollToControl(Control activeControl) { return SmoothScroll.MoveTo(this, base.ScrollToControl(activeControl)); }

        /// <summary>İçeriğin y pikselini üste getirir (sınırları aşmaz).</summary>
        public void ScrollTo(int y) { SmoothScroll.MoveTo(this, new Point(DisplayRectangle.X, -Math.Max(0, y))); }
    }

    /// <summary>İz bırakmadan kayan FlowLayoutPanel (kart listeleri).</summary>
    public class SmoothFlowPanel : FlowLayoutPanel
    {
        private readonly ThinScrollSkin _skin;

        public SmoothFlowPanel() { _skin = new ThinScrollSkin(this, base.WndProc); }

        protected override void WndProc(ref Message m) { if (_skin == null) base.WndProc(ref m); else _skin.Process(ref m); }
        protected override void OnLayout(LayoutEventArgs levent) { base.OnLayout(levent); if (_skin != null) _skin.Sync(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); SmoothScroll.PaintPending(this); _skin.Repaint(); }
        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); SmoothScroll.PaintPending(this); _skin.Repaint(); }
        protected override Point ScrollToControl(Control activeControl) { return SmoothScroll.MoveTo(this, base.ScrollToControl(activeControl)); }
    }
}
