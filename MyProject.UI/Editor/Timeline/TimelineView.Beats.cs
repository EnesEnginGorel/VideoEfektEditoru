using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using MyProject.Engine.Analysis;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    // G46: cetvelde vuruş çizgileri + yakalama hedefi olarak vuruşlar. Analiz yoksa BeatLines null: çizim ve yakalama eskisi gibi.
    public partial class TimelineView
    {
        private IList<ProjectBeat> _beatLines;   // zamana göre sıralı (BeatGridCache böyle verir)
        private long[] _beatTimes = new long[0];

        /// <summary>Cetvelde gösterilecek vuruşlar (proje zamanı, sıralı). null/boş = çizgi yok. Her atamada yeniden çizilir.</summary>
        public IList<ProjectBeat> BeatLines
        {
            get { return _beatLines; }
            set
            {
                if ((value == null || value.Count == 0) && _beatTimes.Length == 0) { _beatLines = null; return; }   // analiz yokken her belge değişiminde yeniden çizdirme
                _beatLines = value;
                var t = new long[value == null ? 0 : value.Count];
                for (int i = 0; i < t.Length; i++) t[i] = value[i].AtMs;
                _beatTimes = t;
                if (!IsDisposed) Invalidate();
            }
        }

        private IList<long> _beatPlaces;

        /// <summary>
        /// G97 §C: vuruş panelinin gösterdiği yerler (ms): konacak ya da konmuş. Bütün katmanların üstünde sarı çizgi, cetvelde sarı nokta. null = yok.
        /// </summary>
        public IList<long> BeatPlaces
        {
            get { return _beatPlaces; }
            set
            {
                if (value != null && value.Count == 0) value = null;
                if (_beatPlaces == null && value == null || _beatPlaces != null && value != null && _beatPlaces.SequenceEqual(value)) return;
                _beatPlaces = value;
                if (!IsDisposed) Invalidate();
            }
        }

        private void DrawBeatPlaces(Graphics g, int cw, bool header)
        {
            if (_beatPlaces == null) return;
            int last = -2, dot = UiTheme.SmallGap * 2;
            if (header) RoundRect.Smooth(g);
            using (var brush = new SolidBrush(UiTheme.TimelineReach))
                foreach (long ms in _beatPlaces)
                {
                    int x = XAtMs(ms);
                    if (x < ContentLeft || x >= cw || x - last < 2) continue;
                    last = x;
                    if (!header) g.FillRectangle(brush, x, HeaderHeight, 1, CanvasHeight - HeaderHeight);   // DrawLine kenar yumuşatma açıkken 1 px kayıyordu
                    else
                    {
                        int top = HeaderHeight - dot - UiTheme.SmallGap;   // cetvel içeriği başlığın altında kırpılır: nokta bütünüyle içeride kalsın
                        g.FillRectangle(brush, x, top, 1, HeaderHeight - top);
                        g.FillEllipse(brush, x + 0.5f - dot / 2f, top, dot, dot);
                    }
                }
            if (header) g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        }

        /// <summary>İlk görünen vuruşun dizini (ikili arama): çizim yalnız görünen aralığı dolaşır, 600 vuruşta bile ucuz.</summary>
        private int FirstBeatAtOrAfter(long ms)
        {
            int lo = 0, hi = _beatTimes.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (_beatTimes[mid] < ms) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        /// <summary>
        /// Vuruş çizgileri. Cetvelin alt şeridinde: sıradan vuruş kısa ince çizgi, ölçü başı (downbeat) daha uzun ve 2 px kalın, vurgulu (accent) vurgu renginde ve en uzun.
        /// İçerik alanında yalnız ölçü başı ve vurgulu vuruşlar çok soluk uzun çizgi olur (klibi vuruşa oturtmak için göz kılavuzu).
        /// Vuruşlar 3 px'ten sık düşerse (çok uzaklaşınca) sıradan vuruşlar çizilmez: cetvel çizgi duvarına dönmesin.
        /// </summary>
        private void DrawBeatLines(Graphics g, int cw, bool header)
        {
            if (_beatLines == null || _beatTimes.Length == 0 || !header && _beatPlaces != null) return;   // sarı çizgiler varken içerikteki soluk kılavuzlar susar
            long first = _scrollMs - 1, last = _scrollMs + VisibleMs + 1;
            int i0 = FirstBeatAtOrAfter(first);
            int bottom = header ? HeaderHeight : CanvasHeight;
            int unit = UiTheme.SmallGap * 2;
            Color normal = Color.FromArgb(header ? 150 : 0, UiTheme.TimelineRulerText);
            Color strong = Color.FromArgb(header ? 230 : 46, UiTheme.TimelineRulerText);
            Color accent = header ? UiTheme.Accent : Color.FromArgb(70, UiTheme.Accent);
            double avgGapPx = _beatTimes.Length > 1 ? (_beatTimes[_beatTimes.Length - 1] - _beatTimes[0]) / (double)(_beatTimes.Length - 1) * _pps / 1000.0 : 100;
            bool drawNormal = header && avgGapPx >= 3;
            using (var penNormal = new Pen(normal))
            using (var penStrong = new Pen(strong, 2f))
            using (var penAccent = new Pen(accent, 2f))
            {
                for (int i = i0; i < _beatTimes.Length && _beatTimes[i] <= last; i++)
                {
                    ProjectBeat b = _beatLines[i];
                    int x = XAtMs(b.AtMs);
                    if (x < ContentLeft || x >= cw) continue;
                    int y0 = header ? HeaderHeight - (b.Accent ? unit * 3 : b.Downbeat ? unit * 2 : unit) : HeaderHeight;
                    if (b.Accent) g.DrawLine(penAccent, x, y0, x, bottom);
                    else if (b.Downbeat) g.DrawLine(penStrong, x, y0, x, bottom);
                    else if (drawNormal) g.DrawLine(penNormal, x, y0, x, bottom);
                }
            }
        }

        /// <summary>Yakalama hedeflerine vuruşlar eklenir (Yakala açıkken kenarlar vuruşa yapışır; Alt ile geçici kapanır).</summary>
        private void AddBeatSnapTargets(List<long> targets)
        {
            if (_beatTimes.Length == 0) return;
            // yalnız görünür aralığın biraz çevresi: 600 vuruşun hepsini her fare hareketinde dolaşmayız
            long margin = (long)(SnapPixels * 1000.0 / _pps) + 1;
            int i0 = FirstBeatAtOrAfter(_scrollMs - margin);
            long last = _scrollMs + VisibleMs + margin;
            for (int i = i0; i < _beatTimes.Length && _beatTimes[i] <= last; i++) targets.Add(_beatTimes[i]);
        }

        /// <summary>Test/tanı: cetvel + içerik vuruş çizgilerini verilen yüzeye <paramref name="repeats"/> kez çizer, çizim başına ortalama ms döner.</summary>
        public double MeasureBeatPaintMs(int repeats)
        {
            using (var bmp = new Bitmap(Math.Max(1, Width), Math.Max(1, Height)))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                DrawBeatLines(g, Width, true);   // ısınma
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < repeats; i++)
                {
                    DrawBeatLines(g, Width, true);
                    DrawBeatLines(g, Width, false);
                }
                return sw.Elapsed.TotalMilliseconds / Math.Max(1, repeats);
            }
        }
    }
}
