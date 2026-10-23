using System;
using System.Drawing;
using System.Windows.Forms;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Sekme başlıkları gizli TabControl: içerik sayfaları ve SelectedIndex olduğu gibi çalışır, başlık şeridini ise
    /// yukarıya konan SegmentedTabs çizer. Başlıklar iki yolla gizlenir: düz düğme görünümü + 1 px sekme yüksekliği
    /// ve Windows'un "sekme alanı hesabı" (TCM_ADJUSTRECT) iletisine alanı daraltmadan yanıt vermek (sayfa tüm alanı kaplar).
    /// </summary>
    internal sealed class HeaderlessTabControl : TabControl
    {
        private const int TcmAdjustRect = 0x1328;

        public HeaderlessTabControl()
        {
            Appearance = TabAppearance.FlatButtons;
            ItemSize = new Size(0, 1);
            SizeMode = TabSizeMode.Fixed;
            TabStop = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == TcmAdjustRect && !DesignMode)
            {
                m.Result = (IntPtr)1;   // alanı küçültme: sayfa denetimin tamamını kaplar
                return;
            }
            base.WndProc(ref m);
        }
    }
}
