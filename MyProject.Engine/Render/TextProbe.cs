using System.Collections.Generic;
using System.Linq;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// Yazı yerleşimini ÇİZMEDEN ölçer (testler ve araçlar için): satır kırılımı, kelime dikdörtgenleri, büyük harf yüksekliği.
    /// Çizimle aynı TextRenderer yerleşimini kullanır; yani burada görülen, ekranda görülendir.
    /// </summary>
    public static class TextProbe
    {
        /// <summary>Tuval pikselinde bir kelimenin kutusu (animasyon ve keyframe'siz, öğenin taban dönüşümüyle).</summary>
        public sealed class WordRect
        {
            public string Text { get; set; }
            public int Line { get; set; }
            public double X { get; set; }
            public double Y { get; set; }
            public double W { get; set; }
            public double H { get; set; }
        }

        private static TextRenderer.Layout Layout(TextItem item, int canvasW, int canvasH)
        {
            var errs = new List<EngineError>();
            var tr = new TextRenderer();
            TextRenderer.Prepared p = tr.Prepare(item, "text", errs);
            if (p == null) throw new System.ArgumentException("Yazı stili geçersiz: " + string.Join("; ", errs.Select(e => e.ToString())));
            return tr.GetLayout(p, canvasW, canvasH);
        }

        /// <summary>Her satırdaki kelime sayısı (satır kırılımının parmak izi: 480p ve 1080p aynı olmalı).</summary>
        public static int[] LineWordCounts(TextItem item, int canvasW, int canvasH)
        {
            TextRenderer.Layout l = Layout(item, canvasW, canvasH);
            var counts = new int[l.Lines.Count];
            foreach (TextRenderer.WordBox w in l.Words) counts[w.Line]++;
            return counts;
        }

        public static List<WordRect> WordRects(TextItem item, int canvasW, int canvasH)
        {
            TextRenderer.Layout l = Layout(item, canvasW, canvasH);
            double k = canvasH / 1080.0;
            double s = item.Transform.Scale * k;
            double cx = item.Transform.X * canvasW, cy = item.Transform.Y * canvasH;
            var list = new List<WordRect>();
            foreach (TextRenderer.WordBox w in l.Words)
            {
                float top = l.LineTop(w.Line);
                list.Add(new WordRect { Text = w.Text, Line = w.Line, X = cx + (w.X + (w.Width - w.TextW) / 2f) * s, Y = cy + top * s, W = w.TextW * s, H = (l.Asc + l.Desc) * s });
            }
            return list;
        }

        /// <summary>
        /// G57-B: yazı bloğunun (satırların kapladığı dikdörtgen) boyutu, tuval pikseli, ölçek 1 için (tuval tutamakları bunu yazının dönüşüm ölçeğiyle çarpar).
        /// Yazı stili geçersizse ya da yazı boşsa false.
        /// </summary>
        public static bool BlockSizeAtUnitScale(TextItem item, int canvasW, int canvasH, out double width, out double height)
        {
            width = 0; height = 0;
            var errs = new List<EngineError>();
            var tr = new TextRenderer();
            TextRenderer.Prepared p = tr.Prepare(item, "text", errs);
            if (p == null) return false;
            TextRenderer.Layout l = tr.GetLayout(p, canvasW, canvasH);
            if (l.Words.Count == 0) return false;
            double k = canvasH / 1080.0;
            width = l.BlockW * k;
            height = l.BlockH * k;
            return true;
        }

        /// <summary>Büyük harf (cap-height) yüksekliği, tuval pikseli: yazı tipinin ölçüsü × sizePx × tuvale ölçek.</summary>
        public static double CapHeightPx(TextItem item, int canvasW, int canvasH)
        {
            TextRenderer.Layout l = Layout(item, canvasW, canvasH);
            return l.CapHeight * (canvasH / 1080.0) * item.Transform.Scale;
        }
    }
}
