using System.Windows.Forms;
using MyProject.UI.Editor;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// İki satırlı ayarın (ScrubSlider.Stacked) üst satırındaki düğmeler: ▷ ‹ ◆ › ve sağında değer (G98 Aşama 2). Bütün denetçi satırları aynı yeri kullanır.
    /// ◆'nin yeri anahtar olsa da olmasa da aynıdır: ilk anahtar konunca ‹ › iki yanına açılır, düğme imlecin altından kaçmaz.
    /// </summary>
    internal static class ScrubSide
    {
        public const int ButtonWidth = 20;

        /// <summary>Düğme kutusuz: yalnız işaret; üstüne gelince zemini belirir.</summary>
        public static void Style(EditStripButton b)
        {
            b.Kind = ButtonKind.Ghost;
            b.Width = ButtonWidth;
            b.Height = UiTheme.ScrubTopLine;
            b.TabStop = false;
        }

        /// <summary>Düğmeleri kaydırıcının üst satırına, değer sütununun soluna dizer. key null = satırda anahtar düğmesi yok.</summary>
        public static void Arrange(ScrubSlider scrub, Control sweep, Control key, Control prev, Control next, bool keyed)
        {
            if (scrub.Width <= 0) return;
            int x = scrub.Width - scrub.ValueColumnWidth;
            int reserve = 0;
            if (key != null)
            {
                next.Location = new System.Drawing.Point(x - ButtonWidth, 0);
                key.Location = new System.Drawing.Point(x - 2 * ButtonWidth, 0);
                prev.Location = new System.Drawing.Point(x - 3 * ButtonWidth, 0);
                x -= 3 * ButtonWidth;
                reserve = (keyed ? 3 : 2) * ButtonWidth;
            }
            if (sweep != null)
            {
                sweep.Location = new System.Drawing.Point(x - sweep.Width, (UiTheme.ScrubTopLine - sweep.Height) / 2);
                reserve = scrub.Width - scrub.ValueColumnWidth - sweep.Left;
            }
            scrub.TopReserve = reserve;
            // Düğmelerin yeri kaydırıcının penceresinden kesilir: üst üste binen iki pencere kalmaz (ekran görüntüsünde ve kapalı düğmenin ipucunda sıra karışmasın)
            System.Drawing.Region old = scrub.Region;
            var region = new System.Drawing.Region(new System.Drawing.Rectangle(0, 0, scrub.Width, scrub.Height));
            if (key != null) { region.Exclude(key.Bounds); if (keyed) { region.Exclude(prev.Bounds); region.Exclude(next.Bounds); } }
            if (sweep != null) region.Exclude(sweep.Bounds);
            scrub.Region = region;
            if (old != null) old.Dispose();
        }
    }
}
