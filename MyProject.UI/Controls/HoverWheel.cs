using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// "İmlecin altındaki kaydırılsın": Windows fare tekerleği mesajını İMLECİN ALTINDAKİ pencereye değil ODAĞI olan pencereye gönderir.
    /// Odak başka yerdeyse (ör. zaman çizgisi) parametre paneli üstünde dönen tekerlek panele hiç ulaşmaz — panel kaymaz.
    /// Bu sınıf kayıtlı kökler (ParamPanel, ItemInspector) içindeki bir denetimin üstünde dönen tekerleği imlecin altındaki denetime yollar;
    /// oradan normal yol işler: Ctrl+tekerlek ScrubSlider'da değer adımı, çıplak tekerlek ebeveyne çıkıp kaydırma alanını kaydırır.
    /// </summary>
    public static class HoverWheel
    {
        private const int WM_MOUSEWHEEL = 0x020A;

        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private static readonly List<WeakReference> Roots = new List<WeakReference>();
        private static Filter _filter;

        /// <summary>Bu iş parçacığına gelen toplam tekerlek mesajı sayısı (test: gerçek tekerlek gerçekten ulaştı mı?).</summary>
        public static int WheelMessagesSeen { get; private set; }

        /// <summary>root ve altındaki denetimlerin üstünde dönen tekerlek, odak nerede olursa olsun imlecin altındaki denetime gider.</summary>
        public static void Register(Control root)
        {
            if (root == null) return;
            lock (Roots)
            {
                Roots.RemoveAll(w => !w.IsAlive);
                foreach (WeakReference w in Roots) if (ReferenceEquals(w.Target, root)) return;
                Roots.Add(new WeakReference(root));
                if (_filter == null)
                {
                    _filter = new Filter();
                    Application.AddMessageFilter(_filter);
                }
            }
        }

        private static bool UnderRoot(Control c)
        {
            lock (Roots)
                for (; c != null; c = c.Parent)
                    foreach (WeakReference w in Roots)
                        if (ReferenceEquals(w.Target, c)) return true;
            return false;
        }

        private sealed class Filter : IMessageFilter
        {
            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != WM_MOUSEWHEEL) return false;
                WheelMessagesSeen++;
                long lp = m.LParam.ToInt64();
                var screen = new Point(unchecked((short)(lp & 0xFFFF)), unchecked((short)((lp >> 16) & 0xFFFF)));
                IntPtr under = WindowFromPoint(screen);
                if (under == IntPtr.Zero || under == m.HWnd) return false;       // zaten doğru pencereye geliyor
                Control target = Control.FromHandle(under);
                if (target == null || !UnderRoot(target)) return false;          // bizim kökümüzün dışı: dokunma
                SendMessage(under, m.Msg, m.WParam, m.LParam);
                return true;
            }
        }
    }
}
