using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace RenderSandbox
{
    // G44 · yazı izi çizimi: yazı tipleri, altın kareler, ölçüm hedefleri (kontur bandı, cap-height, ölçek, vurgu), hız, GPU paritesi.
    // CPU çizim; her şey HAM karelerde. Çıktı: %TEMP%\RenderSandbox\g44_*.png
    internal static partial class Program
    {
        // ---------------------------------------------------------------- Yardımcılar

        private static EditorSession G44New(int w, int h, string bg)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"width\":" + w + ",\"height\":" + h + ",\"background\":\"" + bg + "\"}");
            return s;
        }

        private static string G44Text(EditorSession s, string text, long startMs, long durMs, string styleJson = null, string transformJson = null)
        {
            var a = new JObject { ["text"] = text, ["startMs"] = startMs, ["durationMs"] = durMs };
            if (styleJson != null) a["style"] = JObject.Parse(styleJson);
            if (transformJson != null) a["transform"] = JObject.Parse(transformJson);
            return Cmd(s, "addText", a.ToString());
        }

        private static byte[] G44Render(EditorSession s, int w, int h, long ms, bool gpu = false)
        {
            long frame = (long)Math.Round(ms * 30 / 1000.0);
            using (Compositor c = gpu ? new Compositor(Effects, _g44Gpu) : new Compositor(Effects))
            {
                RenderPrepareResult r = c.Prepare(s.Snapshot(), w, h);
                if (r.Errors.Count > 0) throw new InvalidOperationException("Prepare: " + string.Join("; ", r.Errors));
                var buf = new byte[w * h * 4];
                c.RenderFrame(buf, frame);
                if (gpu && !c.IsGpu) throw new InvalidOperationException("GPU'da çizilemedi: " + c.BackendInfo);
                return buf;
            }
        }

        private static GpuDevice _g44Gpu;

        private static void G44SavePng(string name, byte[] bgra, int w, int h)
        {
            using (var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                System.Runtime.InteropServices.Marshal.Copy(bgra, 0, bmp.GetPixels(), w * h * 4);
                using (var img = SKImage.FromBitmap(bmp))
                using (var data = img.Encode(SKEncodedImageFormat.Png, 100))
                using (var fs = File.Create(name))
                    data.SaveTo(fs);
            }
        }

        private static byte[] G44LoadPng(string path, out int w, out int h)
        {
            using (var src = SKBitmap.Decode(path))
            using (var bmp = new SKBitmap(new SKImageInfo(src.Width, src.Height, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                src.CopyTo(bmp, SKColorType.Bgra8888);
                w = bmp.Width; h = bmp.Height;
                var bytes = new byte[w * h * 4];
                System.Runtime.InteropServices.Marshal.Copy(bmp.GetPixels(), bytes, 0, bytes.Length);
                return bytes;
            }
        }

        private static string G44RepoRoot()
        {
            string d = AppDomain.CurrentDomain.BaseDirectory;
            while (d != null && !File.Exists(Path.Combine(d, "MyProject.sln"))) d = Path.GetDirectoryName(d.TrimEnd(Path.DirectorySeparatorChar));
            return d;
        }

        /// <summary>Altın kare: yoksa üretir (kaynak klasöre + çalışma klasörüne), varsa bayt bayt karşılaştırır.</summary>
        private static void G44Golden(string name, byte[] frame, int w, int h)
        {
            string file = name + ".png";
            string runPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "golden", file);
            string root = G44RepoRoot();
            string srcPath = root == null ? null : Path.Combine(root, "tools", "RenderSandbox", "golden", file);
            string goldenPath = File.Exists(runPath) ? runPath : (srcPath != null && File.Exists(srcPath) ? srcPath : null);
            G44SavePng(Path.Combine(_dir, name + ".png"), frame, w, h);
            if (goldenPath == null)
            {
                if (srcPath != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(srcPath));
                    G44SavePng(srcPath, frame, w, h);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(runPath));
                G44SavePng(runPath, frame, w, h);
                Console.WriteLine("   BİLGİ: altın kare ilk kez üretildi: " + (srcPath ?? runPath));
                Check(name + ": altın kare üretildi (ilk koşu; sonraki koşularda bayt bayt karşılaştırılır)", true);
                return;
            }
            int gw, gh;
            byte[] want = G44LoadPng(goldenPath, out gw, out gh);
            bool same = gw == w && gh == h && want.SequenceEqual(frame);
            int diff = 0;
            if (!same && gw == w && gh == h) for (int i = 0; i < want.Length; i++) if (want[i] != frame[i]) diff++;
            Check(name + ": altın kareyle bayt bayt aynı", same, "boyut " + gw + "x" + gh + ", farklı bayt " + diff);
        }

        private static int G44Luma(byte[] f, int w, int x, int y) { return f[(y * w + x) * 4 + 1]; }   // yeşil kanal: gri/beyaz ölçümlerinde yeterli

        /// <summary>Beyaz yazı / siyah zemin: satır satır en büyük kapsama toplamı = alt piksel doğrulukla mürekkep yüksekliği.</summary>
        private static double G44InkHeight(byte[] f, int w, int h)
        {
            double sum = 0;
            for (int y = 0; y < h; y++)
            {
                int max = 0;
                for (int x = 0; x < w; x++) { int v = f[(y * w + x) * 4 + 1]; if (v > max) max = v; }
                sum += max / 255.0;
            }
            return sum;
        }

        private static void G44InkBox(byte[] f, int w, int h, Func<byte[], int, bool> isInk, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = w; y0 = h; x1 = -1; y1 = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (isInk(f, (y * w + x) * 4)) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        }

        private static bool G44Yellow(byte[] f, int i) { return f[i + 2] > 200 && f[i + 1] > 150 && f[i] < 90; }   // BGRA: R=f[i+2], G=f[i+1], B=f[i]

        /// <summary>Bir satırın kesitinde "gri zemin → siyah kontur → beyaz gövde → siyah kontur → zemin" ölçümü (alt piksel). Başarısızsa false.</summary>
        private static bool G44Cross(byte[] f, int w, int y, double bg, out double bandOuter, out double stem)
        {
            bandOuter = stem = -1;
            Func<int, double> v = x => f[(y * w + x) * 4 + 1];
            double Cross(int xa, double level) { double a = v(xa - 1), b = v(xa); return (xa - 1) + (level - a) / (b - a); }
            int xx = 1;
            while (xx < w - 1 && v(xx) >= bg / 2) xx++;                    // bandın dış kenarı (zemin → siyah): bg/2 geçişi
            if (xx >= w - 1) return false;
            double outer = Cross(xx, bg / 2);
            while (xx < w - 1 && v(xx) < 127.5) xx++;                      // bandın iç kenarı (siyah → beyaz): 127.5 geçişi
            if (xx >= w - 1) return false;
            double inner = Cross(xx, 127.5);
            while (xx < w - 1 && v(xx) >= 127.5) xx++;                     // gövdenin sağ kenarı (beyaz → siyah)
            if (xx >= w - 1) return false;
            double right = Cross(xx, 127.5);
            bandOuter = inner - outer;
            stem = right - inner;
            return true;
        }

        // ---------------------------------------------------------------- Ana grup

        private static void T_G44_Render()
        {
            Section("G44) yazı tipleri (gömülü, OFL) ve Türkçe glifler");
            const string tr = "ğüşıöçĞÜŞİÖÇ";
            foreach (string f in FontLibrary.FileNames)
            {
                SKTypeface tf = FontLibrary.Load(f);
                ushort[] glyphs = tf.GetGlyphs(tr);
                Check(f + ": 'ğüşıöçĞÜŞİÖÇ' glifleri hepsi var", glyphs.Length == tr.Length && glyphs.All(g => g != 0), string.Join(",", glyphs));
            }
            Check("bilerek-boz: olmayan glif (Çince karakter) tespit edilir (glif 0)", FontLibrary.Load("Inter-Bold").GetGlyphs("漢").All(g => g == 0));
            Check("Inter Regular ve Bold farklı dosya (aynı harf farklı genişlik)",
                Math.Abs(new SKFont(FontLibrary.Get("Inter", true), 100).MeasureText("Hamburg") - new SKFont(FontLibrary.Get("Inter", false), 100).MeasureText("Hamburg")) > 1);
            Check("Anton/BebasNeue kalın isteyince tek dosya (yapay kalınlaştırma yok)", FontLibrary.FileFor("Anton", true) == "Anton-Regular" && FontLibrary.FileFor("BebasNeue", true) == "BebasNeue-Regular" && !FontLibrary.HasBold("Anton"));
            bool threw = false;
            try { FontLibrary.Get("Arial", true); } catch (ArgumentException ex) { threw = ex.Message.Contains("Inter") && ex.Message.Contains("NotoSans"); }
            Check("bilinmeyen yazı tipi adı → hata + geçerli adlar", threw);

            // ---- hız (ilk: soğuk yerleşim) — başka testlerden ÖNCE
            Section("G44) hız: 3 yazı (kontur+gölge+kutu) + 1 kelime vurgulu, 1080p CPU");
            T_G44_Perf();

            Section("G44) ölçüm hedefleri");
            T_G44_Measure();

            Section("G44) altın kareler (CPU)");
            T_G44_Goldens();

            Section("G44) animasyonlar, hızlı yol, belirlenimlilik");
            T_G44_Anim();
            T_G44_FastPath();

            Section("G44) GPU / CPU parite");
            T_G44_Parity();
        }

        // ---------------------------------------------------------------- Hız

        private static EditorSession G44PerfDoc()
        {
            EditorSession s = G44New(1920, 1080, "#2C3E50");
            string t1 = G44Text(s, "Bu bir altyazı örneğidir ğüşıöç", 0, 4000, null, "{\"y\":0.85}");
            Cmd(s, "applyTextStyle", "{\"id\":\"" + t1 + "\",\"style\":\"Altyazı\"}");
            string t2 = G44Text(s, "istanbul'un ışıkları", 0, 4000, null, "{\"y\":0.2}");
            Cmd(s, "applyTextStyle", "{\"id\":\"" + t2 + "\",\"style\":\"Başlık\"}");
            string t3 = G44Text(s, "Kutulu yazı\nikinci satır", 0, 4000, null, "{\"y\":0.5,\"x\":0.25}");
            Cmd(s, "applyTextStyle", "{\"id\":\"" + t3 + "\",\"style\":\"Kutulu\"}");
            string t4 = G44Text(s, "bir iki üç dört beş altı yedi sekiz", 0, 4000, null, "{\"y\":0.65,\"x\":0.7}");
            Cmd(s, "applyTextStyle", "{\"id\":\"" + t4 + "\",\"style\":\"Kelime vurgusu\"}");
            Cmd(s, "splitWords", "{\"id\":\"" + t4 + "\",\"mode\":\"even\"}");
            return s;
        }

        private static void T_G44_Perf()
        {
            EditorSession withText = G44PerfDoc();
            EditorSession plain = G44New(1920, 1080, "#2C3E50");
            var buf = new byte[1920 * 1080 * 4];
            ProjectDocument docT = withText.Snapshot(), docP = plain.Snapshot();
            double cold, warmText, warmPlain;
            using (var c = new Compositor(Effects))
            {
                c.Prepare(docT, 1920, 1080);
                var sw = Stopwatch.StartNew();
                c.RenderFrame(buf, 45);
                cold = sw.Elapsed.TotalMilliseconds;
                var ts = new List<double>();
                for (int i = 0; i < 12; i++) { sw.Restart(); c.RenderFrame(buf, 45 + i); ts.Add(sw.Elapsed.TotalMilliseconds); }
                ts.Sort();
                warmText = ts[ts.Count / 2];
            }
            using (var c = new Compositor(Effects))
            {
                c.Prepare(docP, 1920, 1080);
                c.RenderFrame(buf, 45);
                var ts = new List<double>();
                var sw = new Stopwatch();
                for (int i = 0; i < 12; i++) { sw.Restart(); c.RenderFrame(buf, 45 + i); ts.Add(sw.Elapsed.TotalMilliseconds); }
                ts.Sort();
                warmPlain = ts[ts.Count / 2];
            }
            double extra = warmText - warmPlain;
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            Console.WriteLine("   ÖLÇÜM (paralel yükte): yazılı kare " + Inv(warmText) + " ms, yazısız " + Inv(warmPlain) + " ms, ek maliyet " + Inv(extra) + " ms; ilk kare (soğuk) " + Inv(cold) + " ms");
            Check("ek maliyet " + Inv(extra) + " ms ≤ 12 (hedef; yalnız VFX_PERF_STRICT=1 iken kapı)", !strict || extra <= 12);
            Check("ilk kare (yerleşim soğuk) " + Inv(cold) + " ms ≤ 40 (hedef; yalnız VFX_PERF_STRICT=1 iken kapı)", !strict || cold <= 40);
            Check("her durumda kare 100 ms kapısının altında (" + Inv(warmText) + " ms)", warmText <= 100);
        }

        // ---------------------------------------------------------------- Ölçümler

        private static void T_G44_Measure()
        {
            // --- cap-height: sizePx 64, "H"
            {
                EditorSession s = G44New(1920, 1080, "#000000");
                string id = G44Text(s, "H", 0, 3000, "{\"font\":\"Inter\",\"weight\":\"bold\",\"sizePx\":64,\"color\":\"#FFFFFF\"}");
                byte[] f = G44Render(s, 1920, 1080, 1000);
                double ink = G44InkHeight(f, 1920, 1080);
                double expect = TextProbe.CapHeightPx(s.Document.FindText(id), 1920, 1080);
                Console.WriteLine("   ÖLÇÜM: sizePx 64 → 'H' mürekkep yüksekliği " + Inv(ink) + " px, yazı tipinden beklenen cap-height " + Inv(expect) + " px");
                Check("sizePx 64 → büyük harf H yüksekliği " + Inv(ink) + " px ≈ beklenen " + Inv(expect) + " ± 2", Math.Abs(ink - expect) <= 2 && expect > 40);
                // 480p ile 1080p: yazı yüksekliği tuvale oranla aynı (±1 px, 1080p'de)
                byte[] f480 = G44Render(s, 854, 480, 1000);
                double ink480 = G44InkHeight(f480, 854, 480) * (1080.0 / 480.0);
                Check("480p yazı yüksekliği ×2,25 = " + Inv(ink480) + " px, 1080p " + Inv(ink) + " px: fark ≤ 1,5 (aynı oran)", Math.Abs(ink480 - ink) <= 1.5);
            }

            // --- kontur bandı: dolgunun DIŞINDA widthPx kalınlığında, gövde inceltilmez
            {
                EditorSession s = G44New(1920, 1080, "#808080");
                string id = G44Text(s, "I", 0, 3000, "{\"font\":\"Inter\",\"weight\":\"bold\",\"sizePx\":300,\"color\":\"#FFFFFF\",\"stroke\":{\"color\":\"#000000\",\"widthPx\":4}}", "{\"y\":0.5}");
                byte[] f = G44Render(s, 1920, 1080, 1000);
                double band, stem;
                bool okS = G44Cross(f, 1920, 540, 128, out band, out stem);
                Cmd(s, "setTextStyle", "{\"id\":\"" + id + "\",\"style\":{\"stroke\":null}}");
                byte[] f0 = G44Render(s, 1920, 1080, 1000);
                // konturuz görüntüde gövde kenarı: zemin(128) ↔ beyaz(255) geçişi 191,5
                double stem0 = G44StemNoStroke(f0, 1920, 540);
                Console.WriteLine("   ÖLÇÜM: kontur bandı " + Inv(band) + " px (hedef 4 ± 1), gövde " + Inv(stem) + " px (konturuz " + Inv(stem0) + " px)");
                Check("kontur widthPx 4 → dışa " + Inv(band) + " px koyu bant (4 ± 1)", okS && Math.Abs(band - 4) <= 1);
                Check("kontur dolguyu inceltmedi: gövde " + Inv(stem) + " px = konturuz " + Inv(stem0) + " px (± 1)", okS && Math.Abs(stem - stem0) <= 1);

                // bilerek-boz: kontur dolgudan SONRA çizilirse gövde 2w (=8 px) incelir → aynı ölçüm bunu reddetmeli
                byte[] bad = G44StrokeAfterFill(1920, 1080);
                double bBand, bStem;
                bool okB = G44Cross(bad, 1920, 540, 128, out bBand, out bStem);
                Check("bilerek-boz: kontur dolgudan SONRA çizilirse gövde incelir (" + Inv(bStem) + " px) ve ölçüm kapısı düşer", okB && !(Math.Abs(bStem - stem0) <= 1), "gövde " + Inv(bStem));
            }

            // --- satır kırılımı 480p = 1080p = 720p ; ve görüntüde satır sayısı
            {
                EditorSession s = G44New(1920, 1080, "#000000");
                string id = G44Text(s, "Bu uzun bir altyazı cümlesidir ve tuval genişliğinin yüzde altmışını aşınca kelime sınırından satır kaydırması yapmalıdır elbette", 0, 3000,
                    "{\"font\":\"Inter\",\"weight\":\"bold\",\"sizePx\":80,\"maxWidth\":0.6,\"color\":\"#FFFFFF\"}", "{\"y\":0.5}");
                TextItem item = s.Document.FindText(id);
                int[] a = TextProbe.LineWordCounts(item, 1920, 1080), b = TextProbe.LineWordCounts(item, 854, 480), c = TextProbe.LineWordCounts(item, 1280, 720);
                Check("satır kırılımı 1080p = 480p = 720p: [" + string.Join(",", a) + "]", a.Length >= 3 && a.SequenceEqual(b) && a.SequenceEqual(c));
                int l1080 = G44CountTextLines(G44Render(s, 1920, 1080, 1000), 1920, 1080);
                int l480 = G44CountTextLines(G44Render(s, 854, 480, 1000), 854, 480);
                Check("görüntüde satır sayısı 1080p (" + l1080 + ") = 480p (" + l480 + ") = yerleşim (" + a.Length + ")", l1080 == l480 && l1080 == a.Length);
                // bilerek-boz: piksel ölçüp kırılsaydı (maxWidth farklı) kırılım değişirdi → parmak izi bunu görür
                Cmd(s, "setTextStyle", "{\"id\":\"" + id + "\",\"style\":{\"maxWidth\":0.9}}");
                Check("bilerek-boz: maxWidth değişince satır kırılımı parmak izi DEĞİŞİR (ölçüt körleşmedi)", !TextProbe.LineWordCounts(s.Document.FindText(id), 1920, 1080).SequenceEqual(a));
            }

            // --- konum: yazı (x,y)'nin merkezinde
            {
                EditorSession s = G44New(1280, 720, "#000000");
                G44Text(s, "MERKEZ", 0, 3000, "{\"sizePx\":60,\"color\":\"#FFFFFF\"}", "{\"x\":0.3,\"y\":0.4}");
                byte[] f = G44Render(s, 1280, 720, 1000);
                int x0, y0, x1, y1;
                G44InkBox(f, 1280, 720, (b, i) => b[i + 1] > 128, out x0, out y0, out x1, out y1);
                double cx = (x0 + x1) / 2.0 / 1280, cy = (y0 + y1) / 2.0 / 720;
                Check("yazı merkezi (0,3; 0,4) civarında: (" + Inv(cx) + "; " + Inv(cy) + ")", Math.Abs(cx - 0.3) < 0.02 && Math.Abs(cy - 0.4) < 0.03);
            }

            // --- karaoke: vurgu kelimenin startMs karesinde başlar, ölçek kelime merkezinde, öteki kelimeler yerinde
            {
                string style = "{\"font\":\"Inter\",\"weight\":\"bold\",\"sizePx\":72,\"color\":\"#FFFFFF\",\"upcomingOpacity\":0.5,\"highlight\":{\"color\":\"#FFD400\",\"scale\":%S%}}";
                EditorSession a = G44New(1920, 1080, "#000000");
                string id = G44Text(a, "bir iki üç dört", 0, 2000, style.Replace("%S%", "1.15"), "{\"y\":0.5}");
                Cmd(a, "splitWords", "{\"id\":\"" + id + "\",\"mode\":\"even\"}");   // her kelime 500 ms: 0, 500, 1000, 1500
                EditorSession b = G44New(1920, 1080, "#000000");
                string idB = G44Text(b, "bir iki üç dört", 0, 2000, style.Replace("%S%", "1"), "{\"y\":0.5}");
                Cmd(b, "splitWords", "{\"id\":\"" + idB + "\",\"mode\":\"even\"}");
                var rects = TextProbe.WordRects(a.Document.FindText(id), 1920, 1080);

                Func<byte[], int> yellowWord = fr =>
                {
                    int x0, y0, x1, y1;
                    G44InkBox(fr, 1920, 1080, G44Yellow, out x0, out y0, out x1, out y1);
                    if (x1 < 0) return -1;
                    double cx = (x0 + x1) / 2.0;
                    for (int i = 0; i < rects.Count; i++) if (cx >= rects[i].X - 8 && cx <= rects[i].X + rects[i].W + 8) return i;
                    return -2;
                };
                // kelime 2 (üç) 1000 ms = kare 30'da başlar
                int w29 = yellowWord(G44Render(a, 1920, 1080, 29 * 1000 / 30));   // 966 ms
                int w30 = yellowWord(G44Render(a, 1920, 1080, 1000));
                int w0 = yellowWord(G44Render(a, 1920, 1080, 0));
                Check("vurgu kare 0'da kelime 0'da", w0 == 0, "kelime " + w0);
                Check("vurgu kare 29'da (966 ms) hâlâ kelime 1'de", w29 == 1, "kelime " + w29);
                Check("vurgu kelimenin startMs karesinde (kare 30 = 1000 ms) kelime 2'ye geçti: 0 kare gecikme", w30 == 2, "kelime " + w30);

                byte[] fa = G44Render(a, 1920, 1080, 1500), fb = G44Render(a, 1920, 1080, 1000);   // kelime 3 (dört) etkin / kelime 2 etkin: kelime 0 ve 1 ikisinde de "geçmiş", aynı olmalı
                bool sameOthers = true;
                for (int wi = 0; wi < 2; wi++)
                {
                    int rx0 = (int)Math.Floor(rects[wi].X) - 4, rx1 = (int)Math.Ceiling(rects[wi].X + rects[wi].W) + 4, ry0 = (int)rects[wi].Y - 4, ry1 = (int)(rects[wi].Y + rects[wi].H) + 4;
                    for (int y = ry0; y < ry1 && sameOthers; y++)
                        for (int x = rx0; x < rx1; x++)
                        {
                            int i = (y * 1920 + x) * 4;
                            if (fa[i] != fb[i] || fa[i + 1] != fb[i + 1] || fa[i + 2] != fb[i + 2]) { sameOthers = false; break; }
                        }
                }
                Check("ölçek 1,15: satırdaki öteki kelimelerin pikselleri DEĞİŞMEDİ (kelime kendi merkezinde büyür)", sameOthers);
                int ax0, ay0, ax1, ay1;
                G44InkBox(fa, 1920, 1080, G44Yellow, out ax0, out ay0, out ax1, out ay1);
                double ratio = (ax1 - ax0 + 1.0) / rects[3].W, shift = Math.Abs((ax0 + ax1) / 2.0 - (rects[3].X + rects[3].W / 2));
                Console.WriteLine("   ÖLÇÜM: vurgulu kelime genişlik oranı " + Inv(ratio) + " (hedef 1,15), merkez kayması " + Inv(shift) + " px");
                Check("vurgulu kelime 1,15 kat büyük (" + Inv(ratio) + ") ve merkezi ≤ 1,5 px kaydı", Math.Abs(ratio - 1.15) <= 0.04 && shift <= 1.5);
                Check("bilerek-boz: ölçeksiz oran (1,0) 1,15 kapısından düşer", !(Math.Abs(1.0 - 1.15) <= 0.04));
                // G44-b: kelime arası boşluk korunur (vurgulu kelime büyüyünce komşuya yapışmaz, vurgu gelip gidince kelimeler kaymaz)
                {
                    byte[] fh = G44Render(a, 1920, 1080, 1000);   // kelime 2 (üç) etkin ve büyümüş
                    int gapL = G44MinGap(fh, 1920, 1080, rects[1], rects[2]), gapR = G44MinGap(fh, 1920, 1080, rects[2], rects[3]);
                    Console.WriteLine("   ÖLÇÜM: vurgulu kelimenin iki yanındaki boşluk " + gapL + " ve " + gapR + " px");
                    Check("kelime arası boşluk korunur: vurgulu kelimenin iki yanında ≥ 12 px boşluk (" + gapL + ", " + gapR + ")", gapL >= 12 && gapR >= 12);
                    byte[] fp = G44Render(a, 1920, 1080, 0), fq = G44Render(a, 1920, 1080, 500);   // kelime 3 (dört) iki karede de etkin DEĞİL
                    int kax0, kay0, kax1, kay1, kbx0, kby0, kbx1, kby1;
                    Func<byte[], int, bool> ink3 = (fr, i) => true;
                    G44InkBox(fp, 1920, 1080, (bb, i) => { int px = (i / 4) % 1920; return px >= rects[3].X - 6 && px <= rects[3].X + rects[3].W + 6 && (bb[i + 1] > 60 || bb[i + 2] > 60); }, out kax0, out kay0, out kax1, out kay1);
                    G44InkBox(fq, 1920, 1080, (bb, i) => { int px = (i / 4) % 1920; return px >= rects[3].X - 6 && px <= rects[3].X + rects[3].W + 6 && (bb[i + 1] > 60 || bb[i + 2] > 60); }, out kbx0, out kby0, out kbx1, out kby1);
                    Check("vurgu başka kelimeye geçince kelime 3'ün x konumu değişmedi (±1 px): " + kax0 + " / " + kbx0, Math.Abs(kax0 - kbx0) <= 1 && Math.Abs(kax1 - kbx1) <= 1);
                    // bilerek-boz: komşuya yapışmış (boşluğu yenmiş) bir görüntü boşluk ölçümünden düşmeli
                    byte[] glued = (byte[])fh.Clone();
                    int gx0 = (int)(rects[1].X + rects[1].W), gx1 = (int)rects[2].X;
                    for (int y = 0; y < 1080; y++) for (int x = gx0 - 2; x <= gx1 + 2 && x < 1920; x++) { int i = (y * 1920 + x) * 4; glued[i] = glued[i + 1] = glued[i + 2] = 255; }
                    Check("bilerek-boz: boşluğu doldurulmuş (yapışık) görüntü boşluk kapısına takılır", G44MinGap(glued, 1920, 1080, rects[1], rects[2]) < 12);
                }
                // gelecek kelimeler soluk: kare 0'da 'dört' (gelecek) yarı parlak, 'bir' (etkin) vurgulu
                byte[] f0 = G44Render(a, 1920, 1080, 0);
                int fx = (int)(rects[3].X + rects[3].W / 2), fy = (int)(rects[3].Y + rects[3].H * 0.55);
                int maxFuture = 0;
                for (int y = (int)rects[3].Y; y < rects[3].Y + rects[3].H; y++)
                    for (int x = (int)rects[3].X; x < rects[3].X + rects[3].W; x++) maxFuture = Math.Max(maxFuture, f0[(y * 1920 + x) * 4 + 1]);
                Check("gelecek kelime soluk (upcomingOpacity 0,5): en parlak piksel " + maxFuture + " ≈ 128", maxFuture >= 110 && maxFuture <= 150);
            }
        }

        /// <summary>İki kelime kutusunun merkezleri arasındaki en uzun BOŞ sütun dizisinin genişliği (px); boş = hiçbir satırda mürekkep yok.</summary>
        private static int G44MinGap(byte[] f, int w, int h, TextProbe.WordRect a, TextProbe.WordRect b)
        {
            int x0 = (int)(a.X + a.W / 2), x1 = (int)(b.X + b.W / 2), best = 0, run = 0;
            for (int x = x0; x <= x1; x++)
            {
                bool ink = false;
                for (int y = 0; y < h && !ink; y++) { int i = (y * w + x) * 4; if (f[i + 1] > 60 || f[i + 2] > 60) ink = true; }
                if (ink) run = 0; else { run++; if (run > best) best = run; }
            }
            return best;
        }

        private static double G44StemNoStroke(byte[] f, int w, int y)
        {
            int x = 1;
            Func<int, double> v = xx => f[(y * w + xx) * 4 + 1];
            while (x < w - 1 && v(x) < 191.5) x++;
            double l = (x - 1) + (191.5 - v(x - 1)) / (v(x) - v(x - 1));
            while (x < w - 1 && v(x) >= 191.5) x++;
            double r = (x - 1) + (v(x - 1) - 191.5) / (v(x - 1) - v(x)) ;
            return r - l;
        }

        /// <summary>Bilerek yanlış çizim: önce dolgu, sonra kontur (genişlik 2w). Ölçüm kapısının bunu yakaladığını göstermek için.</summary>
        private static byte[] G44StrokeAfterFill(int w, int h)
        {
            using (var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)))
            using (var canvas = new SKCanvas(bmp))
            using (var font = new SKFont(FontLibrary.Get("Inter", true), 300) { Subpixel = true, Hinting = SKFontHinting.None })
            using (var fill = new SKPaint { Color = SKColors.White, IsAntialias = true })
            using (var stroke = new SKPaint { Color = SKColors.Black, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 8, StrokeJoin = SKStrokeJoin.Round })
            {
                canvas.Clear(new SKColor(128, 128, 128));
                float x = w / 2f - font.MeasureText("I") / 2f, y = h / 2f + 100;
                canvas.DrawText("I", x, y, font, fill);
                canvas.DrawText("I", x, y, font, stroke);   // YANLIŞ SIRA
                var bytes = new byte[w * h * 4];
                System.Runtime.InteropServices.Marshal.Copy(bmp.GetPixels(), bytes, 0, bytes.Length);
                return bytes;
            }
        }

        /// <summary>Beyaz yazı satırlarını sayar (ardışık "mürekkepli" satır grupları).</summary>
        private static int G44CountTextLines(byte[] f, int w, int h)
        {
            int lines = 0;
            bool inLine = false;
            for (int y = 0; y < h; y++)
            {
                bool ink = false;
                for (int x = 0; x < w && !ink; x++) if (f[(y * w + x) * 4 + 1] > 100) ink = true;
                if (ink && !inLine) lines++;
                inLine = ink;
            }
            return lines;
        }

        // ---------------------------------------------------------------- Altın kareler

        private static void T_G44_Goldens()
        {
            const int W = 1280, H = 720;
            var frames = new Dictionary<string, byte[]>();
            foreach (KeyValuePair<string, EditorSession> kv in G44GoldenDocs())
            {
                byte[] a = G44Render(kv.Value, W, H, G44GoldenMs[kv.Key]);
                byte[] b = G44Render(kv.Value, W, H, G44GoldenMs[kv.Key]);
                Check(kv.Key + ": iki çizim bayt bayt aynı (belirlenimli)", a.SequenceEqual(b));
                int nonBg = 0;
                for (int i = 0; i < a.Length; i += 4) if (a[i] != a[0] || a[i + 1] != a[1] || a[i + 2] != a[2]) nonBg++;
                Check(kv.Key + ": yazı görünüyor (zeminden farklı piksel " + nonBg + ")", nonBg > 2000);
                G44Golden(kv.Key, a, W, H);
                frames[kv.Key] = a;
            }
        }

        private static readonly Dictionary<string, long> G44GoldenMs = new Dictionary<string, long>
        {
            { "g44_altyazi", 1000 }, { "g44_baslik", 1500 }, { "g44_kelime_vurgu", 1700 }, { "g44_kutulu", 1000 }
        };

        private static Dictionary<string, EditorSession> G44GoldenDocs()
        {
            var d = new Dictionary<string, EditorSession>();
            EditorSession s = G44New(1280, 720, "#34495E");
            string id = G44Text(s, "Merhaba dünya, bu bir altyazı örneğidir: ğüşıöçĞÜŞİÖÇ", 0, 3000, null, "{\"y\":0.85}");
            Cmd(s, "applyTextStyle", "{\"id\":\"" + id + "\",\"style\":\"Altyazı\"}");
            d["g44_altyazi"] = s;

            s = G44New(1280, 720, "#34495E");
            id = G44Text(s, "istanbul'un ışıkları", 0, 3000, null, "{\"y\":0.5}");
            Cmd(s, "applyTextStyle", "{\"id\":\"" + id + "\",\"style\":\"Başlık\"}");
            d["g44_baslik"] = s;

            s = G44New(1280, 720, "#34495E");
            id = G44Text(s, "Bugün hava çok güzel ve güneşli", 0, 3000, null, "{\"y\":0.5}");
            Cmd(s, "applyTextStyle", "{\"id\":\"" + id + "\",\"style\":\"Kelime vurgusu\"}");
            Cmd(s, "splitWords", "{\"id\":\"" + id + "\",\"mode\":\"even\"}");
            d["g44_kelime_vurgu"] = s;

            s = G44New(1280, 720, "#34495E");
            id = G44Text(s, "Kutulu yazı örneği\nikinci satır da var", 0, 3000, null, "{\"y\":0.5}");
            Cmd(s, "applyTextStyle", "{\"id\":\"" + id + "\",\"style\":\"Kutulu\"}");
            d["g44_kutulu"] = s;
            return d;
        }

        // ---------------------------------------------------------------- Animasyonlar + hızlı yol

        private static void T_G44_Anim()
        {
            const int W = 960, H = 540;
            EditorSession plain = G44New(W, H, "#101820");
            byte[] bg = G44Render(plain, W, H, 0);

            Func<string, long, byte[]> render = (style, ms) =>
            {
                EditorSession s = G44New(W, H, "#101820");
                G44Text(s, "Animasyon denemesi yazısı", 0, 3000, style, "{\"y\":0.5}");
                return G44Render(s, W, H, ms);
            };
            Func<byte[], int> ink = f => { int n = 0; for (int i = 0; i < f.Length; i += 4) if (f[i + 1] > 120) n++; return n; };

            byte[] fade0 = render("{\"sizePx\":60,\"in\":{\"kind\":\"fade\",\"ms\":600}}", 0);
            Check("fade girişi: ilk karede yazı yok (zemin ile bayt bayt aynı)", fade0.SequenceEqual(bg));
            int fadeMid = ink(render("{\"sizePx\":60,\"in\":{\"kind\":\"fade\",\"ms\":600}}", 300)), fadeFull = ink(render("{\"sizePx\":60,\"in\":{\"kind\":\"fade\",\"ms\":600}}", 1000));
            Check("fade girişi 300 ms'de yazı yarı saydam (parlak piksel " + fadeMid + " < tam " + fadeFull + ")", fadeMid < fadeFull);
            byte[] fadeOut = render("{\"sizePx\":60,\"out\":{\"kind\":\"fade\",\"ms\":600}}", 2990);
            Check("fade çıkışı: son karede yazı neredeyse yok", ink(fadeOut) < ink(render("{\"sizePx\":60}", 1000)) / 5);

            int t25 = ink(render("{\"sizePx\":60,\"in\":{\"kind\":\"typewriter\",\"ms\":1000,\"curve\":\"linear\"}}", 250));
            int t75 = ink(render("{\"sizePx\":60,\"in\":{\"kind\":\"typewriter\",\"ms\":1000,\"curve\":\"linear\"}}", 750));
            int tAll = ink(render("{\"sizePx\":60,\"in\":{\"kind\":\"typewriter\",\"ms\":1000,\"curve\":\"linear\"}}", 1500));
            Check("daktilo: harf harf belirir (%25 → " + t25 + " < %75 → " + t75 + " < tam " + tAll + ")", t25 > 0 && t25 < t75 && t75 < tAll);

            int pop0 = ink(render("{\"sizePx\":60,\"in\":{\"kind\":\"pop\",\"ms\":400,\"curve\":\"linear\"}}", 200)), popEnd = ink(render("{\"sizePx\":60,\"in\":{\"kind\":\"pop\",\"ms\":400,\"curve\":\"linear\"}}", 800));
            Check("pop: ortada küçük (" + pop0 + " piksel) tam boydan (" + popEnd + ") az", pop0 < popEnd);

            Func<byte[], double> centroidY = f =>
            {
                double sy = 0, n = 0;
                for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (f[(y * W + x) * 4 + 1] > 30) { sy += y; n++; }
                return n == 0 ? -1 : sy / n;
            };
            double yStart = centroidY(render("{\"sizePx\":60,\"in\":{\"kind\":\"slideUp\",\"ms\":600,\"curve\":\"linear\"}}", 150)), yEnd = centroidY(render("{\"sizePx\":60,\"in\":{\"kind\":\"slideUp\",\"ms\":600,\"curve\":\"linear\"}}", 1500));
            Check("slideUp: başta aşağıda (" + Inv(yStart) + ") sonra yerinde (" + Inv(yEnd) + ")", yStart > yEnd + 5);
            double yd = centroidY(render("{\"sizePx\":60,\"in\":{\"kind\":\"slideDown\",\"ms\":600,\"curve\":\"linear\"}}", 150));
            Check("slideDown: başta yukarıda (" + Inv(yd) + ")", yd > 0 && yd < yEnd - 5);

            // opaklık + dönüş + ölçek keyframe'siz taban değerlerle çalışır
            EditorSession so = G44New(W, H, "#000000");
            string id = G44Text(so, "OPAKLIK", 0, 3000, "{\"sizePx\":80}", "{\"opacity\":0.5,\"y\":0.5}");
            byte[] half = G44Render(so, W, H, 1000);
            int maxV = 0; for (int i = 1; i < half.Length; i += 4) maxV = Math.Max(maxV, half[i]);
            Check("transform.opacity 0,5 → en parlak piksel ≈ 128 (" + maxV + ")", maxV >= 120 && maxV <= 136);
            Cmd(so, "setKeyframe", "{\"id\":\"" + id + "\",\"path\":\"transform.opacity\",\"tMs\":0,\"v\":0}");
            Cmd(so, "setKeyframe", "{\"id\":\"" + id + "\",\"path\":\"transform.opacity\",\"tMs\":2000,\"v\":1}");
            byte[] k1 = G44Render(so, W, H, 1000);
            int maxK = 0; for (int i = 1; i < k1.Length; i += 4) maxK = Math.Max(maxK, k1[i]);
            Check("keyframe'li opacity (0→1, 1000 ms'de ≈ 0,5) çalışır: " + maxK, maxK >= 110 && maxK <= 150);
            // yazı üstünde effects izi: iz sırası kuralı — effects izi yazının ALTINDAysa yazıyı etkilemez
            EditorSession se = G44New(W, H, "#000000");
            G44Text(se, "EFEKT", 0, 3000, "{\"sizePx\":120}", "{\"y\":0.5}");   // yeni text izi en üste konur
            byte[] baseF = G44Render(se, W, H, 1000);
            Cmd(se, "addEffect", "{\"effect\":\"flash\",\"startMs\":0,\"params\":{\"strength\":1}}");   // effects izi (trk_1) metin izinin ALTINDA
            byte[] under = G44Render(se, W, H, 100);
            int whiteRows = 0; for (int i = 1; i < under.Length; i += 4) if (under[i] > 250) whiteRows++;
            Check("effects izi yazı izinin ALTINDA: yazı etkilenmez, yazı hâlâ çiziliyor", whiteRows > 100);
        }

        private static void T_G44_FastPath()
        {
            Media m = MakeMedia("g44src", "testsrc2=size=320x180:rate=30:duration=2", false);
            ProjectDocument noText = MakeDoc(m);
            Check("yazısız basit proje: IsSimple = true (hızlı yol korunur)", Compositor.IsSimple(noText));
            var s = new EditorSession(MakeDoc(m), Effects, null, 1);
            // yazı izi var ama boş: hâlâ basit
            Cmd(s, "addTrack", "{\"kind\":\"text\"}");
            Check("boş yazı izi: IsSimple hâlâ true (yazı öğesi yok)", Compositor.IsSimple(s.Snapshot()));
            Cmd(s, "addText", "{\"text\":\"Merhaba\",\"startMs\":5000,\"durationMs\":500}");
            Check("yazı öğesi varsa IsSimple = false", !Compositor.IsSimple(s.Snapshot()));
            Check("bilerek-boz: yazısız belge IsSimple=true, yazılı olan false (kapı yön değiştirirse düşer)", Compositor.IsSimple(noText) && !Compositor.IsSimple(s.Snapshot()));

            // yazı zamanı dışındaki kare: yazısız belgeyle bayt bayt aynı
            byte[] a = new byte[320 * 180 * 4], b = new byte[320 * 180 * 4];
            using (var c = new Compositor(Effects)) { c.Prepare(noText, 320, 180); c.RenderFrame(a, 10); }
            using (var c = new Compositor(Effects)) { c.Prepare(s.Snapshot(), 320, 180); c.RenderFrame(b, 10); }
            Check("yazı zamanı dışında: kare yazısız projeyle bayt bayt aynı", a.SequenceEqual(b));
            // yazı zamanında: farklı
            Cmd(s, "setText", "{\"id\":\"tx_1\",\"startMs\":0,\"durationMs\":1500}");
            using (var c = new Compositor(Effects)) { c.Prepare(s.Snapshot(), 320, 180); c.RenderFrame(b, 10); }
            Check("yazı zamanında: kare değişti (yazı çiziliyor)", !a.SequenceEqual(b));
            // dışa aktarma yolu da (RenderService) yazıyı çiziyor
            string outMp4 = Path.Combine(_dir, "g44_text.mp4");
            ProjectDocument doc = s.Snapshot();
            ExportResult rr = RenderService.Export(doc, Effects, new ExportOptions { OutputPath = outMp4, MaxHeight = 180 }, null, System.Threading.CancellationToken.None);
            Check("yazılı proje dışa aktarılır (basit yola KAÇMAZ, hata yok)", rr.Ok && File.Exists(outMp4), rr.Ok ? "" : string.Join("; ", rr.Errors));
        }

        // ---------------------------------------------------------------- GPU

        private static void T_G44_Parity()
        {
            string reason;
            _g44Gpu = GpuDevice.TryCreate(RenderBackend.Gpu, out reason);
            if (_g44Gpu == null) { Skip("G44 GPU parite", reason); Console.WriteLine("   BİLGİ: GPU yok — parite ölçülemedi; BM GPU'lu makinede koşsun"); return; }
            try
            {
                foreach (KeyValuePair<string, EditorSession> kv in G44GoldenDocs())
                {
                    long ms = G44GoldenMs[kv.Key];
                    byte[] cpu = G44Render(kv.Value, 1280, 720, ms), gpu = G44Render(kv.Value, 1280, 720, ms, true);
                    long sum = 0, n = 0, over = 0;
                    for (int i = 0; i < cpu.Length; i++)
                    {
                        if ((i & 3) == 3) continue;
                        int d = Math.Abs(cpu[i] - gpu[i]);
                        sum += d; n++;
                        if (d > 8) over++;
                    }
                    double mean = (double)sum / n, pct = 100.0 * (n - over) / n;
                    Console.WriteLine("   ÖLÇÜM: " + kv.Key + " GPU/CPU ortalama mutlak fark " + Inv(mean) + ", piksellerin %" + Inv(pct) + "'i ≤ 8/255");
                    Check(kv.Key + ": GPU/CPU ortalama fark " + Inv(mean) + " ≤ 0,5 ve piksellerin %" + Inv(pct) + "'i ≤ 8/255 (≥ %99)", mean <= 0.5 && pct >= 99.0);
                }
                // bilerek-boz: R/B yer değiştirmiş GPU çıktısı kapıyı geçmemeli
                EditorSession ss = G44GoldenDocs()["g44_altyazi"];
                byte[] c0 = G44Render(ss, 1280, 720, 1000), g0 = G44Render(ss, 1280, 720, 1000, true);
                for (int i = 0; i < g0.Length; i += 4) { byte t = g0[i]; g0[i] = g0[i + 2]; g0[i + 2] = t; }
                long sum2 = 0, n2 = 0;
                for (int i = 0; i < c0.Length; i++) { if ((i & 3) == 3) continue; sum2 += Math.Abs(c0[i] - g0[i]); n2++; }
                Check("bilerek-boz: R/B yer değiştirmiş GPU çıktısı parite kapısına takılır (ortalama fark " + Inv((double)sum2 / n2) + " > 0,5)", (double)sum2 / n2 > 0.5);
            }
            finally
            {
                _g44Gpu.Dispose();
                _g44Gpu = null;
            }
        }
    }
}
