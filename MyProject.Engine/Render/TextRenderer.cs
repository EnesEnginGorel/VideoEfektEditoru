using System;
using System.Collections.Generic;
using MyProject.Effects;
using Newtonsoft.Json;
using SkiaSharp;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// Yazı izini tuvale çizer (G44). Compositor çizim sırasında yazı izine gelince çağırır; aynı SKCanvas çağrıları CPU ve GPU yüzeyinde çalışır.
    ///
    /// ÖLÇEK KURALI (neden 480p önizleme ile 1080p dışa aktarma aynı satır kırılımını verir):
    ///   Bütün yerleşim "1080p referans" birimiyle yapılır: yazı yüksekliği sizePx, tuval genişliği refW = genişlik × 1080 / yükseklik.
    ///   Satırlar bu birimde ölçülüp kırılır; çizerken tuvale k = yükseklik / 1080 ile ölçeklenir. Yani 480p'de yazı 2,25 kat küçük
    ///   ama aynı kelime aynı satırda biter (piksel ölçüp kırsaydık, küçük tuvalde yuvarlama farkları kırılımı kaydırırdı).
    ///
    /// ÇİZİM SIRASI (alttan üste), her şey blok merkezine göre:
    ///   1) arka kutu (varsa)   2) her kelime için: [vurgu kutusu] → gölge → kontur → dolgu
    ///   G69: dış hale (halo) varsa İKİ tur: önce bütün kelimelerin vurgu kutusu/gölge/halesi, sonra bütün kontur+dolgular;
    ///   böylece bir kelimenin halesi komşusunun yazısının üstüne binmez. Hale = konturdan daha geniş bir çizgi (genişlik 2·(kontur + hale));
    ///   üstüne kontur ve dolgu gelince dışta yalnız "hale" kalınlığında bir halka kalır.
    ///   Kontur dolgudan ÖNCE çizilir: kontur çizgisi yazı kenarının iki yanına yayılır (genişlik 2w); sonra dolgu üstüne gelip içteki
    ///   yarısını örter, geriye yalnız DIŞA taşan w kalınlığında bant görünür. Sonra çizseydik kontur harfin içini yer, harf inceleşirdi.
    ///   Gölge = aynı yazının bulanık, kaymış kopyası; bulanıklık Gauss sigma ≈ blurPx / 2 (sigma, "yarıçapın yarısı" kadar yumuşatır).
    ///   Kutuyu gölgeden ÖNCE çizeriz ki gölge kutunun üstüne düşsün (kutunun arkasında kalıp kaybolmasın).
    ///
    /// Yerleşim önbelleği: (metin, kelimeler, stil, refW) anahtarıyla satırlar/kelime kutuları bir kez hesaplanır; kare başına yalnız çizim.
    /// Belirlenimli: rastgelelik yok; aynı belge + zaman = aynı çizim komutları.
    /// </summary>
    internal sealed class TextRenderer
    {
        private const float RefHeight = 1080f;
        private const double SlideDistancePx = 60;   // kayma animasyonunda başlangıç uzaklığı (1080p referansı)
        private const int MaxCachedLayouts = 2000;
        // G69 "popShake" girişi: pop biter bitmez İKİ kare (30 kare/sn'de) titreme; sonra yazı yerine oturur.
        private const double ShakeStepMs = 1000.0 / 30.0;   // bir titreme konumunun süresi
        private const int ShakeSteps = 2;
        private const double ShakePx = 14;                  // 1080p referansı: kayma uzaklığı
        private const double ShakeDeg = 3;                  // eklenen dönme

        private readonly Dictionary<string, Layout> _layouts = new Dictionary<string, Layout>(StringComparer.Ordinal);

        /// <summary>Bir yazı öğesinin çizime hazır hâli (çözülmüş stil + yerleşim önbelleği).</summary>
        internal sealed class Prepared
        {
            public TextItem Item;
            public TextStyleSpec Spec;
            public string Key;
            public Layout Layout;
            public float LayoutRefW;
        }

        internal sealed class WordBox
        {
            public string Text;       // büyük/küçük harf uygulanmış
            public float X;           // sol kenar, blok merkezine göre (1080p referans px)
            public float Width;       // yerleşimdeki YER (vurgu ölçeği için genişletilmiş olabilir)
            public float TextW;       // yazının gerçek genişliği; yer içinde ortalanır
            public int Line;
            public int CharStart;     // bloktaki ilk harfin sırası (daktilo animasyonu için)
            public int WordIndex;     // item.Words içindeki sıra; kelimesiz metinde -1
            public float[] Advances;  // harf aralığı ≠ 0 ise harf başına ilerleme
            public List<GlyphFallback.Run> Runs;   // G82: yedek tip gereken kelimede parçalar; null = hepsi ana tipte (eski çizim yolu)
        }

        internal sealed class LineBox
        {
            public float Width;
            public float X0;          // satırın sol kenarı (hizaya göre)
        }

        internal sealed class Layout
        {
            public readonly List<WordBox> Words = new List<WordBox>();
            public readonly List<LineBox> Lines = new List<LineBox>();
            public float BlockW, BlockH, Asc, Desc, LineH, CapHeight;
            public int TotalChars;
            public float LineTop(int line) { return -BlockH / 2f + line * LineH; }
            public float Baseline(int line) { return LineTop(line) + Asc; }
        }

        public Prepared Prepare(TextItem item, string path, List<EngineError> errs)
        {
            TextStyleSpec spec = TextStyleSpec.Parse(item.Style, path + ".style", errs);
            if (spec == null) return null;
            var sb = new System.Text.StringBuilder();
            sb.Append(item.Text).Append('\u0001');
            if (item.Words != null)
                foreach (TextWord w in item.Words) sb.Append(w.Text).Append('\u0002');
            sb.Append('\u0001').Append(item.Style == null ? "" : item.Style.ToString(Formatting.None));
            return new Prepared { Item = item, Spec = spec, Key = sb.ToString() };
        }

        // ---------------------------------------------------------------- Yerleşim

        /// <summary>Testler ve denetçi için: öğenin yerleşimini (önbellekli) verir.</summary>
        internal Layout GetLayout(Prepared p, int canvasW, int canvasH)
        {
            float refW = canvasW * RefHeight / canvasH;
            if (p.Layout != null && Math.Abs(p.LayoutRefW - refW) < 0.01f) return p.Layout;
            string key = p.Key + "\u0003" + ((long)Math.Round(refW)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Layout l;
            if (!_layouts.TryGetValue(key, out l))
            {
                if (_layouts.Count >= MaxCachedLayouts) _layouts.Clear();
                l = BuildLayout(p, refW);
                _layouts[key] = l;
            }
            p.Layout = l;
            p.LayoutRefW = refW;
            return l;
        }

        internal static SKFont MakeFont(TextStyleSpec spec, SKTypeface face = null)
        {
            var font = new SKFont(face ?? FontLibrary.Get(spec.Font, spec.Bold), (float)spec.SizePx)
            {
                Subpixel = true,                       // alt piksel konumlama: ölçekli çizimde harf aralıkları titremez
                Hinting = SKFontHinting.None,          // ızgaraya oturtma yok: 480p ve 1080p aynı biçimi ölçekler
                Edging = SKFontEdging.Antialias
            };
            return font;
        }

        private static Layout BuildLayout(Prepared p, float refW)
        {
            TextStyleSpec spec = p.Spec;
            TextItem item = p.Item;
            var l = new Layout();
            using (SKFont font = MakeFont(spec))
            {
                SKFontMetrics m = font.Metrics;
                l.Asc = -m.Ascent;
                l.Desc = m.Descent;
                l.CapHeight = m.CapHeight;
                l.LineH = (float)(spec.SizePx * spec.LineHeight);
                float ls = (float)spec.LetterSpacingPx;
                float space = font.MeasureText(" ") + ls;
                float maxW = (float)(spec.MaxWidth * refW);

                // Parçalar (kelimeler): (metin, item.Words sırası, paragraf başı mı)
                var toks = new List<KeyValuePair<string, int>>();   // metin, wordIndex ; wordIndex = -2 → paragraf sonu işareti
                if (item.Words != null && item.Words.Count > 0)
                {
                    for (int i = 0; i < item.Words.Count; i++) toks.Add(new KeyValuePair<string, int>(item.Words[i].Text, i));
                }
                else
                {
                    string[] paras = (item.Text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                    for (int pi = 0; pi < paras.Length; pi++)
                    {
                        if (pi > 0) toks.Add(new KeyValuePair<string, int>(null, -2));
                        foreach (string w in paras[pi].Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                            toks.Add(new KeyValuePair<string, int>(w, -1));
                    }
                }

                string language = GlyphFallback.Language(item);   // G82: Han harflerinde yedek tip seçimi için
                int line = 0;
                float curW = 0;
                int countInLine = 0;
                int chars = 0;
                var lineWordStart = new List<int> { 0 };
                var lineWidths = new List<float>();
                foreach (KeyValuePair<string, int> t in toks)
                {
                    if (t.Value == -2)
                    {
                        // açık satır sonu (\n): satırı bitir
                        lineWidths.Add(curW);
                        line++; curW = 0; countInLine = 0; lineWordStart.Add(l.Words.Count);
                        continue;
                    }
                    string text = TextStyleSpec.ApplyCase(t.Key, spec.Case);
                    float[] adv;
                    List<GlyphFallback.Run> runs = GlyphFallback.Split(spec.Font, spec.Bold, text, language);
                    float textW = MeasureWord(spec, font, text, ls, runs, out adv);
                    // Vurgu ölçeği > 1 ise kelime büyüyünce komşusuna girmesin: her kelimeye büyümüş hâli kadar YER ayrılır (yazı yerinde ortalanır).
                    // Yer her karede aynıdır (vurgu gelip gidince kelimeler kaymaz); boşluk yine yazı tipinin boşluğu + harf aralığıdır.
                    float w = textW;
                    if (item.Words != null && item.Words.Count > 0 && spec.Highlight != null && spec.Highlight.Scale > 1.0) w = textW * (float)spec.Highlight.Scale;
                    if (countInLine > 0 && curW + space + w > maxW)
                    {
                        // kelime sığmıyor → yeni satır (kelime sınırından kaydırma)
                        lineWidths.Add(curW);
                        line++; curW = 0; countInLine = 0; lineWordStart.Add(l.Words.Count);
                    }
                    float x = countInLine > 0 ? curW + space : 0;
                    l.Words.Add(new WordBox { Text = text, X = x, Width = w, TextW = textW, Line = line, CharStart = chars, WordIndex = t.Value, Advances = adv, Runs = runs });
                    chars += text.Length;
                    curW = x + w;
                    countInLine++;
                }
                lineWidths.Add(curW);
                l.TotalChars = chars;

                float blockW = 0;
                foreach (float lw in lineWidths) blockW = Math.Max(blockW, lw);
                l.BlockW = blockW;
                int lines = lineWidths.Count;
                l.BlockH = (lines - 1) * l.LineH + l.Asc + l.Desc;
                foreach (float lw in lineWidths)
                {
                    float x0 = spec.Align == "left" ? -blockW / 2f : spec.Align == "right" ? blockW / 2f - lw : -lw / 2f;
                    l.Lines.Add(new LineBox { Width = lw, X0 = x0 });
                }
                foreach (WordBox wb in l.Words) wb.X += l.Lines[wb.Line].X0;
            }
            return l;
        }

        /// <summary>Kelimenin genişliği. Yedek tip gerekiyorsa (runs != null) her parça KENDİ tipiyle ölçülür; çizim aynı parçaları kullanır.</summary>
        private static float MeasureWord(TextStyleSpec spec, SKFont font, string text, float ls, List<GlyphFallback.Run> runs, out float[] advances)
        {
            advances = null;
            if (runs == null && (ls == 0f || text.Length == 0)) return font.MeasureText(text);
            if (ls != 0f) advances = new float[text.Length];
            float sum = 0;
            if (runs == null) MeasurePart(font, text, 0, text.Length, ls, advances, ref sum);
            else
                foreach (GlyphFallback.Run run in runs)
                {
                    using (SKFont f = MakeFont(spec, run.Face))
                    {
                        float before = sum;
                        MeasurePart(f, text, run.Start, run.Length, ls, advances, ref sum);
                        run.Width = sum - before;
                    }
                }
            return advances == null ? sum : sum - ls;   // son harften sonra aralık yok
        }

        private static void MeasurePart(SKFont font, string text, int start, int length, float ls, float[] advances, ref float sum)
        {
            if (advances == null) { sum += font.MeasureText(text.Substring(start, length)); return; }
            // harf harf: emoji gibi çift kod birimli karakter tek harftir (ikinci yarının ilerlemesi 0 kalır)
            for (int i = start; i < start + length; i += GlyphFallback.CharLength(text, i))
            {
                advances[i] = font.MeasureText(text.Substring(i, GlyphFallback.CharLength(text, i))) + ls;
                sum += advances[i];
            }
        }

        // ---------------------------------------------------------------- Çizim

        /// <summary>
        /// Yazıyı localMs anında (öğenin başına göre) çizer. x,y = blok merkezi (0–1), scale/rotationDeg/opacity keyframe'lerden okunmuş değerler.
        /// </summary>
        public void Draw(SKCanvas canvas, Prepared p, double localMs, int canvasW, int canvasH, double x, double y, double scale, double rotationDeg, double opacity)
        {
            TextStyleSpec spec = p.Spec;
            Layout lay = GetLayout(p, canvasW, canvasH);
            if (lay.Words.Count == 0) return;

            // ---- Giriş / çıkış animasyonu: blok düzeyi değerler
            double alpha = Math.Max(0.0, Math.Min(1.0, opacity));
            double scaleMul = 1.0, dy = 0.0, reveal = 1.0;
            bool hasWords = p.Item.Words != null && p.Item.Words.Count > 0;
            if (spec.In != null && spec.In.Ms > 0 && localMs < spec.In.Ms)
                Apply(spec.In, hasWords, Easing.Progress(spec.In.Curve, localMs / spec.In.Ms), true, ref alpha, ref scaleMul, ref dy, ref reveal);
            double remaining = p.Item.DurationMs - localMs;
            if (spec.Out != null && spec.Out.Ms > 0 && remaining < spec.Out.Ms)
                Apply(spec.Out, hasWords, Easing.Progress(spec.Out.Curve, Math.Max(0.0, remaining) / spec.Out.Ms), false, ref alpha, ref scaleMul, ref dy, ref reveal);
            if (alpha <= 0.0 || scale <= 0.0) return;
            double shakeX = 0.0, shakeY = 0.0, shakeDeg = 0.0;
            if (spec.In != null && spec.In.Kind == "popShake") Shake(p.Item.Id, localMs - spec.In.Ms, out shakeX, out shakeY, out shakeDeg);

            float k = canvasH / RefHeight;
            int shown = reveal >= 1.0 ? int.MaxValue : (int)Math.Ceiling(reveal * lay.TotalChars - 1e-9);
            if (shown <= 0) return;
            bool wordPop = hasWords && spec.In != null && spec.In.Kind == "wordPop";

            canvas.Save();
            try
            {
                canvas.Translate((float)(x * canvasW), (float)(y * canvasH));
                canvas.RotateDegrees((float)(rotationDeg + spec.TiltDeg + shakeDeg));
                canvas.Scale((float)(scale * scaleMul) * k);
                canvas.Translate((float)shakeX, (float)(dy + shakeY));

                float margin = Margin(spec, lay);
                bool layer = alpha < 0.999;
                if (layer)
                {
                    SKRect local = new SKRect(-lay.BlockW / 2f - margin, -lay.BlockH / 2f - margin, lay.BlockW / 2f + margin, lay.BlockH / 2f + margin);
                    // SaveLayer'ın sınır dikdörtgeni YEREL koordinattadır (şu anki matris ona uygulanır)
                    using (var lp = new SKPaint { Color = new SKColor(255, 255, 255, (byte)Math.Round(alpha * 255.0)) })
                        canvas.SaveLayer(local, lp);
                }

                using (SKFont font = MakeFont(spec))
                using (var paint = new SKPaint { IsAntialias = true })
                {
                    DrawBlockBox(canvas, spec, lay, paint);

                    bool halo = spec.Halo != null && spec.Halo.WidthPx > 0;
                    for (int pass = halo ? 0 : 1; pass < 2; pass++)   // halesiz stilde tek tur (eski çizim sırası aynen)
                    foreach (WordBox wb in lay.Words)
                    {
                        string text = wb.Text;
                        if (shown != int.MaxValue)
                        {
                            int vis = Math.Min(text.Length, shown - wb.CharStart);
                            if (vis > 0 && vis < text.Length && char.IsHighSurrogate(text[vis - 1])) vis--;   // daktilo emojiyi ortadan bölmesin
                            if (vis <= 0) continue;
                            text = vis < text.Length ? text.Substring(0, vis) : text;
                        }

                        double wAlpha = 1.0, wScale = 1.0;
                        bool active = false;
                        if (hasWords)
                        {
                            TextWord tw = p.Item.Words[wb.WordIndex];
                            if (wordPop)
                            {
                                if (localMs < tw.StartMs) continue;   // kelime kendi anına kadar görünmez
                                double u = spec.In.Ms > 0 ? (localMs - tw.StartMs) / spec.In.Ms : 1.0;
                                double e = Easing.Progress(spec.In.Curve, u);
                                wScale = 0.6 + 0.4 * e;
                                wAlpha = Math.Max(0.0, Math.Min(1.0, e));
                            }
                            else if (localMs < tw.StartMs) wAlpha = spec.UpcomingOpacity;
                            active = spec.Highlight != null && localMs >= tw.StartMs && localMs < tw.StartMs + tw.DurationMs;
                        }
                        DrawWord(canvas, font, paint, spec, lay, wb, text, wAlpha, wScale, active, margin, !halo || pass == 0, !halo || pass == 1);
                    }
                }

                if (layer) canvas.Restore();
            }
            finally
            {
                canvas.Restore();
            }
        }

        private static void Apply(TextAnimSpec a, bool hasWords, double prog, bool isIn, ref double alpha, ref double scaleMul, ref double dy, ref double reveal)
        {
            double pr = Math.Max(0.0, Math.Min(1.0, prog));
            string kind = a.Kind;
            if (kind == "wordPop" && !hasWords) kind = "pop";   // kelime zamanı yoksa bütün blok tek parça "pop" olur
            if (kind == "popShake") kind = "pop";               // G69: büyüme "pop" ile aynı; titreme Shake'te
            switch (kind)
            {
                case "fade": alpha *= pr; break;
                case "pop":
                    // ölçek 0,6 → 1 (outBack'te 1'i biraz aşıp döner: "zıplama"); opaklık da yükselir
                    scaleMul *= 0.6 + 0.4 * prog;
                    alpha *= pr;
                    break;
                case "slideUp":
                    dy += (isIn ? 1.0 : -1.0) * (1.0 - prog) * SlideDistancePx;
                    alpha *= pr;
                    break;
                case "slideDown":
                    dy += (isIn ? -1.0 : 1.0) * (1.0 - prog) * SlideDistancePx;
                    alpha *= pr;
                    break;
                case "typewriter": reveal = Math.Min(reveal, pr); break;
                case "wordPop": break;   // kelime düzeyinde (Draw içinde)
            }
        }

        /// <summary>
        /// G69 titreme: pop bittikten sonraki iki karede yazıyı bir yöne ShakePx kadar iter, ikinci karede yaklaşık ters yöne iter
        /// ve hafifçe döndürür. Yön yazının kimliğinden türer (System.Random yok): aynı proje her seferinde aynı titrer.
        /// sinceMs = pop'un bitişinden beri geçen süre; pencerenin dışında her şey 0.
        /// </summary>
        internal static void Shake(string itemId, double sinceMs, out double dx, out double dy, out double deg)
        {
            dx = 0; dy = 0; deg = 0;
            if (sinceMs < 0 || sinceMs >= ShakeSteps * ShakeStepMs) return;
            int step = (int)Math.Floor(sinceMs / ShakeStepMs);
            uint h = 2166136261u;                                   // FNV-1a: kimlik metnini tek sayıya karıştırır
            unchecked
            {
                foreach (char ch in itemId ?? "") h = (h ^ ch) * 16777619u;
                h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            }
            // yön kimlikten (0–359°); ikinci karede yarım tur ters + 25° sapma: iki kare birbirinden belirgin farklı
            double angle = ((h % 360u) + step * 205.0) * Math.PI / 180.0;
            dx = Math.Cos(angle) * ShakePx;
            dy = Math.Sin(angle) * ShakePx;
            deg = (step == 0 ? 1.0 : -1.0) * ((h & 1024u) != 0u ? ShakeDeg : -ShakeDeg);
        }

        /// <summary>Yazı bloğunun tuval pikselindeki boyu (kenar payı dahil).</summary>
        internal SKSize BlockSize(Prepared p, int canvasW, int canvasH, double scale)
        {
            Layout l = GetLayout(p, canvasW, canvasH);
            float k = (float)(canvasH / RefHeight * scale), m = Margin(p.Spec, l);
            return new SKSize((l.BlockW + 2 * m) * k, (l.BlockH + 2 * m) * k);
        }

        /// <summary>G101: tuval ortasına çizilen yazının (eğim, giriş/çıkış canlandırması ve gölge payı dahil) taşmadan sığdığı en büyük ölçek.</summary>
        internal double LargestScaleInside(Prepared p, int canvasW, int canvasH)
        {
            SKSize b = BlockSize(p, canvasW, canvasH, 1.0);
            double grow = 1.0, slack = ShakePx;
            if (p.Spec.In != null || p.Spec.Out != null) { grow = 1.2; slack += SlideDistancePx; }   // outBack/outElastic 1'i aşar; kayma 60 px
            double pad = 2 * slack * canvasH / RefHeight, w = b.Width + pad, h = b.Height + pad;
            double a = Math.Abs(p.Spec.TiltDeg) * Math.PI / 180.0, cos = Math.Abs(Math.Cos(a)), sin = Math.Abs(Math.Sin(a));
            return Math.Min(canvasW / ((w * cos + h * sin) * grow), canvasH / ((w * sin + h * cos) * grow));
        }

        private static float Margin(TextStyleSpec s, Layout l)
        {
            double m = 0.3 * s.SizePx + 12;
            if (s.Stroke != null) m += 2 * s.Stroke.WidthPx;
            if (s.Halo != null) m += 2 * s.Halo.WidthPx;
            if (s.Shadow != null) m += s.Shadow.BlurPx * 1.5 + Math.Abs(s.Shadow.DxPx) + Math.Abs(s.Shadow.DyPx);
            if (s.Box != null) m += s.Box.PaddingPx;
            if (s.Highlight != null && s.Highlight.Box != null) m += s.Highlight.Box.PaddingPx;
            if (s.Highlight != null) m += s.SizePx * Math.Max(0, s.Highlight.Scale - 1) * 1.5;
            return (float)m;
        }

        private static SKColor Col(uint rgb, double alpha)
        {
            return new SKColor((byte)((rgb >> 16) & 255), (byte)((rgb >> 8) & 255), (byte)(rgb & 255), (byte)Math.Round(Math.Max(0.0, Math.Min(1.0, alpha)) * 255.0));
        }

        private static void DrawBlockBox(SKCanvas canvas, TextStyleSpec spec, Layout lay, SKPaint paint)
        {
            TextBoxSpec b = spec.Box;
            if (b == null) return;
            paint.Reset();
            paint.IsAntialias = true;
            paint.Style = SKPaintStyle.Fill;
            paint.Color = Col(b.Rgb, b.Opacity);
            float pad = (float)b.PaddingPx, r = (float)b.RadiusPx;
            using (var path = new SKPath())
            {
                if (b.PerLine)
                {
                    // Satır kutuları TEK yola eklenir: örtüşen yerler iki kez koyulaşmasın (yarı saydam kutuda çift boyama görünür)
                    for (int i = 0; i < lay.Lines.Count; i++)
                    {
                        LineBox ln = lay.Lines[i];
                        if (ln.Width <= 0) continue;
                        float top = lay.LineTop(i);
                        path.AddRoundRect(new SKRect(ln.X0 - pad, top - pad, ln.X0 + ln.Width + pad, top + lay.Asc + lay.Desc + pad), r, r);
                    }
                }
                else
                {
                    path.AddRoundRect(new SKRect(-lay.BlockW / 2f - pad, -lay.BlockH / 2f - pad, lay.BlockW / 2f + pad, lay.BlockH / 2f + pad), r, r);
                }
                canvas.DrawPath(path, paint);
            }
        }

        /// <summary>under = vurgu kutusu, gölge ve (varsa) hale; over = kontur ve dolgu. Halesiz stilde ikisi aynı çağrıda true'dur.</summary>
        private static void DrawWord(SKCanvas canvas, SKFont font, SKPaint paint, TextStyleSpec spec, Layout lay, WordBox wb, string text,
            double alpha, double popScale, bool active, float margin, bool under, bool over)
        {
            float baseline = lay.Baseline(wb.Line);
            float cx = wb.X + wb.Width / 2f;
            float tx = cx - wb.TextW / 2f;   // yazının sol kenarı (yer içinde ortalı)
            float top = lay.LineTop(wb.Line);
            float cy = top + (lay.Asc + lay.Desc) / 2f;

            double scale = popScale;
            uint rgb = spec.Rgb;
            if (active)
            {
                scale *= spec.Highlight.Scale;                // vurgulu kelime kendi merkezinde büyür; satırdaki öteki kelimelerin x'i DEĞİŞMEZ
                if (spec.Highlight.Rgb.HasValue) rgb = spec.Highlight.Rgb.Value;
            }

            bool layer = alpha < 0.999;
            canvas.Save();
            try
            {
                if (layer)
                {
                    SKRect local = new SKRect(wb.X - margin, top - margin, wb.X + wb.Width + margin, top + lay.Asc + lay.Desc + margin);
                    using (var lp = new SKPaint { Color = new SKColor(255, 255, 255, (byte)Math.Round(Math.Max(0.0, alpha) * 255.0)) })
                        canvas.SaveLayer(local, lp);
                }
                if (scale != 1.0)
                {
                    canvas.Translate(cx, cy);
                    canvas.Scale((float)scale);
                    canvas.Translate(-cx, -cy);
                }

                // vurgu kutusu (kelimenin arkası)
                if (under && active && spec.Highlight.Box != null)
                {
                    TextBoxSpec hb = spec.Highlight.Box;
                    paint.Reset();
                    paint.IsAntialias = true;
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = Col(hb.Rgb, hb.Opacity);
                    float pad = (float)hb.PaddingPx;
                    canvas.DrawRoundRect(new SKRect(tx - pad, top - pad, tx + wb.TextW + pad, top + lay.Asc + lay.Desc + pad), (float)hb.RadiusPx, (float)hb.RadiusPx, paint);
                }

                // gölge
                if (under && spec.Shadow != null && spec.Shadow.Opacity > 0)
                {
                    TextShadowSpec sh = spec.Shadow;
                    paint.Reset();
                    paint.IsAntialias = true;
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = Col(sh.Rgb, sh.Opacity);
                    SKMaskFilter blur = sh.BlurPx > 0 ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)(sh.BlurPx / 2.0)) : null;
                    paint.MaskFilter = blur;
                    DrawString(canvas, spec, text, wb, tx + (float)sh.DxPx, baseline + (float)sh.DyPx, font, paint);
                    paint.MaskFilter = null;
                    if (blur != null) blur.Dispose();
                }

                // G69 hale: konturdan geniş çizgi; üstüne gelen kontur+dolgu ortasını örter, dışta halo.widthPx kalınlığında halka kalır
                if (under && spec.Halo != null && spec.Halo.WidthPx > 0)
                {
                    double strokeW = spec.Stroke == null ? 0 : spec.Stroke.WidthPx;
                    paint.Reset();
                    paint.IsAntialias = true;
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = (float)(2.0 * (strokeW + spec.Halo.WidthPx));
                    paint.StrokeJoin = SKStrokeJoin.Round;
                    paint.Color = Col(spec.Halo.Rgb, 1.0);
                    DrawString(canvas, spec, text, wb, tx, baseline, font, paint);
                }
                if (!over) return;   // finally bloğu Restore'ları yine yapar

                // kontur (dolgudan ÖNCE: iç yarısını dolgu örter, yalnız dışa taşan widthPx kalır)
                if (spec.Stroke != null && spec.Stroke.WidthPx > 0)
                {
                    paint.Reset();
                    paint.IsAntialias = true;
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = (float)(2.0 * spec.Stroke.WidthPx);
                    paint.StrokeJoin = SKStrokeJoin.Round;
                    paint.Color = Col(spec.Stroke.Rgb, 1.0);
                    DrawString(canvas, spec, text, wb, tx, baseline, font, paint);
                }

                // dolgu
                paint.Reset();
                paint.IsAntialias = true;
                paint.Style = SKPaintStyle.Fill;
                paint.Color = Col(rgb, 1.0);
                DrawString(canvas, spec, text, wb, tx, baseline, font, paint);
            }
            finally
            {
                canvas.Restore();
                if (layer) canvas.Restore();
            }
        }

        // layer = true iken Save + SaveLayer iki kez Restore ister; yukarıdaki finally ikisini de yapar
        private static void DrawString(SKCanvas canvas, TextStyleSpec spec, string text, WordBox wb, float x, float baseline, SKFont font, SKPaint paint)
        {
            if (wb.Runs == null)
            {
                if (wb.Advances == null) canvas.DrawText(text, x, baseline, font, paint);
                else DrawLetters(canvas, text, 0, text.Length, wb.Advances, x, baseline, font, paint);
                return;
            }
            // yedek tipli kelime: parça parça, ölçümdeki genişliklerle diz (text daktiloda kısalmış olabilir)
            float cx = x;
            foreach (GlyphFallback.Run run in wb.Runs)
            {
                if (run.Start >= text.Length) break;
                int length = Math.Min(run.Length, text.Length - run.Start);
                using (SKFont f = MakeFont(spec, run.Face))
                {
                    if (wb.Advances == null) canvas.DrawText(text.Substring(run.Start, length), cx, baseline, f, paint);
                    else DrawLetters(canvas, text, run.Start, length, wb.Advances, cx, baseline, f, paint);
                }
                cx += run.Width;
            }
        }

        // harf aralığı ≠ 0: harfleri tek tek, ölçümdeki ilerlemelerle diz
        private static void DrawLetters(SKCanvas canvas, string text, int start, int length, float[] advances, float x, float baseline, SKFont font, SKPaint paint)
        {
            float cx = x;
            for (int i = start; i < start + length; i += GlyphFallback.CharLength(text, i))
            {
                canvas.DrawText(text.Substring(i, GlyphFallback.CharLength(text, i)), cx, baseline, font, paint);
                cx += advances[i];
            }
        }
    }
}
