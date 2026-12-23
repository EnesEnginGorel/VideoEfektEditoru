using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace RenderSandbox
{
    /// <summary>
    /// G101 hareket bulanıklığı: kapalıyken ve hareket yokken bayt bayt aynı çıktı; hareket ederken iz (ayrı kopya yok, ışık korunur, sıçramada iz yok);
    /// klip (maske, kırpma, ayna, dönme, karışım), yazı ve kamera; CPU ve GPU; belirlenimlilik; 1080p hız ölçümü.
    /// </summary>
    internal static partial class Program
    {
        private const int MW = 320, MH = 180;
        private static string _g101Dir;

        private static void T_G101_MotionBlur()
        {
            Section("G101) Hareket bulanıklığı");
            _g101Dir = Path.Combine(_dir, "g101");
            Directory.CreateDirectory(_g101Dir);
            _g100Dir = _g101Dir;
            G101Off();
            G101Streak();
            G101Jumps();
            G101Geometry();
            G101Anchor();
            G101Others();
            G101Gpu();
            G101Speed();
        }

        // ---- kurulum

        private static string G101Bars(int w, int h)
        {
            string path = Path.Combine(_g101Dir, "bars" + w + "x" + h + ".png");
            if (File.Exists(path)) return path;
            using (var bmp = new SKBitmap(w, h))
            using (var c = new SKCanvas(bmp))
            using (var p = new SKPaint { IsAntialias = true })
            {
                c.Clear(new SKColor(30, 60, 110));
                for (int i = 0; i < 9; i++)
                {
                    p.Color = i % 3 == 0 ? new SKColor(250, 240, 220) : i % 3 == 1 ? new SKColor(220, 40, 50) : new SKColor(20, 200, 120);
                    c.DrawCircle(w * (0.08f + 0.105f * i), h * (0.25f + 0.25f * (i % 3)), h * 0.09f, p);
                }
                using (var fs = File.Create(path)) bmp.Encode(fs, SKEncodedImageFormat.Png, 100);
            }
            return path;
        }

        private static string G101Clip(EditorSession s, string png, int w, int h, long startMs = 0, long durationMs = 1000)
        {
            string md = Cmd(s, "addMedia", new JObject { ["path"] = png, ["kind"] = "image", ["width"] = w, ["height"] = h }.ToString());
            return Cmd(s, "addClip", "{\"media\":\"" + md + "\",\"startMs\":" + startMs + ",\"durationMs\":" + durationMs + "}");
        }

        private static void G101Key(EditorSession s, string id, string path, params object[] tvEase)
        {
            for (int i = 0; i < tvEase.Length; i += 3)
                Cmd(s, "setKeyframe", new JObject { ["id"] = id, ["path"] = path, ["tMs"] = Convert.ToInt64(tvEase[i]), ["v"] = Convert.ToDouble(tvEase[i + 1]), ["ease"] = (string)tvEase[i + 2] }.ToString());
        }

        private static void G101Amount(EditorSession s, string id, double amount)
        {
            var a = new JObject { ["amount"] = amount };
            if (id != null) a["id"] = id;
            Cmd(s, "setMotionBlur", a.ToString());
        }

        private static byte[] G101Frame(ProjectDocument doc, long frame, out int samples, RenderBackend backend = RenderBackend.Cpu, int w = MW, int h = MH)
        {
            using (var c = new Compositor(Effects, backend))
            {
                RenderPrepareResult r = c.Prepare(doc, w, h);
                if (r.Errors.Count > 0) throw new InvalidOperationException(string.Join("; ", r.Errors));
                var buf = new byte[w * h * 4];
                c.RenderFrame(buf, frame);
                samples = c.LastMotionSamples;
                if (backend == RenderBackend.Gpu && !c.IsGpu) throw new InvalidOperationException("GPU'dan CPU'ya düştü: " + c.BackendInfo);
                return buf;
            }
        }

        private static byte[] G101Frame(ProjectDocument doc, long frame) { int n; return G101Frame(doc, frame, out n); }

        private static void G101Png(byte[] bgra, string name, int w = MW, int h = MH)
        {
            using (var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                System.Runtime.InteropServices.Marshal.Copy(bgra, 0, bmp.GetPixels(), w * h * 4);
                using (var fs = File.Create(Path.Combine(_g101Dir, name + ".png"))) bmp.Encode(fs, SKEncodedImageFormat.Png, 100);
            }
        }

        private static double G101MeanDiff(byte[] a, byte[] b)
        {
            double sum = 0;
            for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
            return sum / (a.Length * 0.75);
        }

        // ---- testler

        private static void G101Off()
        {
            // Hareketli klip: motionBlur yok / 0 / öğe projeyi 0 ile eziyor → aynı bayt, hiç örnek yok
            Func<EditorSession> moving = () =>
            {
                EditorSession s = G100Session("30/1", 1000, MW, MH);
                string id = G101Clip(s, G101Bars(400, 225), 400, 225);
                G101Key(s, id, "transform.x", 0, 0.2, "linear", 200, 0.8, "linear");
                return s;
            };
            EditorSession plain = moving(), zero = moving(), own = moving();
            string cl = plain.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            G101Amount(zero, null, 0);
            G101Amount(own, null, 1);
            G101Amount(own, cl, 0);
            int n0, n1;
            byte[] a = G101Frame(plain.Snapshot(), 3), b = G101Frame(zero.Snapshot(), 3, out n0), c = G101Frame(own.Snapshot(), 3, out n1);
            Check("G101 kapalıyken (0, klibin kendi 0'ı) hareketli kare bayt bayt aynı, örnek yok", Same(a, b) && Same(a, c) && n0 == 0 && n1 == 0);
            Check("G101 proje değeri 0 belgeye yazılmaz", zero.Document.ToJson() == plain.Document.ToJson());

            // Açık ama o karede hareket yok (anahtarlar bitti) ya da öğe hiç hareketli değil
            G101Amount(plain, null, 1);
            int moved, still;
            G101Frame(plain.Snapshot(), 3, out moved);
            byte[] d = G101Frame(plain.Snapshot(), 9, out still);
            Check("G101 hareket bitince bayt bayt eski keskin kare, örnek yok (hareketliyken " + moved + ")", Same(d, G101Frame(own.Snapshot(), 9)) && still == 0 && moved >= 8);
        }

        /// <summary>Tek satırdaki parlaklık dizisi (yeşil kanal).</summary>
        private static int[] G101Row(byte[] f, int y, int w = MW)
        {
            var r = new int[w];
            for (int x = 0; x < w; x++) r[x] = f[(y * w + x) * 4 + 1];
            return r;
        }

        private static void G101Streak()
        {
            // Siyah zeminde 10 px beyaz kare, karede 96 px sola→sağa: iz düz bir çubuk olmalı
            EditorSession s = G100Session("30/1", 1000, MW, MH);
            Cmd(s, "setCanvas", "{\"background\":\"#000000\"}");
            string id = G101Clip(s, G100Color("beyaz", SKColors.White), G100W, G100H);
            Cmd(s, "setTransform", "{\"id\":\"" + id + "\",\"scale\":0.0625}");   // 20×11 px
            G101Key(s, id, "transform.x", 0, 0.1, "linear", 200, 1.9, "linear");   // karede 96 px
            G101Amount(s, id, 1);
            byte[] one = G101Frame(s.Snapshot(), 1), two = G101Frame(s.Snapshot(), 1);
            Check("G101 aynı kare iki kez bayt bayt aynı", Same(one, two));
            G101Png(one, "cubuk");
            // Satırları ortalayıp ışığa çevir: gren sütun ortalamasında silinir, ayrı kopya olsaydı tarak kalırdı
            var light = new double[MW];
            for (int x = 0; x < MW; x++) for (int y = MH / 2 - 4; y < MH / 2 + 4; y++) light[x] += Math.Pow(one[(y * MW + x) * 4 + 1] / 255.0, 2) / 8;
            int first = Array.FindIndex(light, v => v > 0.02), last = Array.FindLastIndex(light, v => v > 0.02);
            double lo = double.MaxValue, hi = 0;
            for (int x = first + 26; x <= last - 26; x++) { lo = Math.Min(lo, light[x]); hi = Math.Max(hi, light[x]); }
            Check("G101 iz boyu hareket kadar (96 + 20 px), ortası düz: ayrı kopya yok", Math.Abs(last - first - 116) <= 8 && hi / lo < 1.5,
                "x " + first + ".." + last + ", ışık " + Inv(lo) + ".." + Inv(hi));
            double after = 0;
            for (int i = 1; i < one.Length; i += 4) after += Math.Pow(one[i] / 255.0, 2);
            Check("G101 toplam ışık korunur (20 × 11,25 px beyaz alan)", Math.Abs(after / 225.0 - 1) < 0.05, Inv(after / 225.0));
            G101Amount(s, id, 0.5);
            int[] half = G101Row(G101Frame(s.Snapshot(), 1), MH / 2);
            int hf = Array.FindIndex(half, v => v > 36), hl = Array.FindLastIndex(half, v => v > 36);
            Check("G101 0,5 izin yarısı (48 + 20 px)", Math.Abs(hl - hf - 68) <= 8, (hl - hf).ToString());
        }

        private static void G101Jumps()
        {
            // "step" ile yer değiştiren klip hareket etmez: iki yerde soluk değil, tek yerde keskin
            EditorSession s = G100Session("30/1", 1000, MW, MH);
            string id = G101Clip(s, G100Color("beyaz", SKColors.White), G100W, G100H);
            Cmd(s, "setTransform", "{\"id\":\"" + id + "\",\"scale\":0.1}");
            G101Key(s, id, "transform.x", 0, 0.2, "step", 100, 0.8, "step");
            var sharp = new List<byte[]> { G101Frame(s.Snapshot(), 2), G101Frame(s.Snapshot(), 3) };
            G101Amount(s, id, 1);
            Check("G101 step sıçramasında iz yok", Same(sharp[0], G101Frame(s.Snapshot(), 2)) && Same(sharp[1], G101Frame(s.Snapshot(), 3)));

            // Klibin ilk karesi: iz klibin başından önceye uzanmaz (yarım iz)
            EditorSession f = G100Session("30/1", 1000, MW, MH);
            string fid = G101Clip(f, G100Color("beyaz", SKColors.White), G100W, G100H, 100, 500);
            Cmd(f, "setTransform", "{\"id\":\"" + fid + "\",\"scale\":0.0625}");
            G101Key(f, fid, "transform.x", 0, 0.1, "linear", 200, 1.9, "linear");
            G101Amount(f, fid, 1);
            int[] row = G101Row(G101Frame(f.Snapshot(), 3), MH / 2);
            int len = row.Count(v => v > 80);
            Check("G101 klibin ilk karesinde yarım iz (48 + 20 px)", Math.Abs(len - 68) <= 10, len.ToString());

            // Kare dalga modülatörü sıçrar: atladığı karede iki yer birden görünmez
            EditorSession m = G100Session("30/1", 1000, MW, MH);
            string mid = G101Clip(m, G100Color("beyaz", SKColors.White), G100W, G100H);
            Cmd(m, "setTransform", "{\"id\":\"" + mid + "\",\"scale\":0.0625}");
            Cmd(m, "setModulator", "{\"id\":\"" + mid + "\",\"target\":\"transform.x\",\"source\":\"lfo\",\"amount\":0.3,\"lfo\":{\"hz\":5,\"shape\":\"square\"}}");
            byte[][] still = Enumerable.Range(0, 8).Select(i => G101Frame(m.Snapshot(), i)).ToArray();
            G101Amount(m, mid, 1);
            Check("G101 kare dalganın sıçramasında iz yok (8 kare)", Enumerable.Range(0, 8).All(i => Same(still[i], G101Frame(m.Snapshot(), i))) && !Same(still[0], still[4]));
        }

        /// <summary>
        /// Bulanık yol klibi ayrı bir shader'la çizer. Çok kısa izde (≈ 1 px) sonuç olağan çizimle neredeyse aynı olmalı: yer, kırpma, ayna, dönme, maske,
        /// karışım ve küçültme aynı hesaplanıyor demektir. Karşı sınama: aynı klip 6 px kayık çizilince fark kat kat büyür.
        /// </summary>
        private static void G101Geometry()
        {
            var cases = new Dictionary<string, Action<EditorSession, string>>
            {
                { "düz", (s, id) => { } },
                { "dönme + ayna", (s, id) => Cmd(s, "setTransform", "{\"id\":\"" + id + "\",\"rotationDeg\":25,\"flipH\":true,\"scale\":0.7}") },
                { "odak noktası + dönme", (s, id) => Cmd(s, "setTransform", "{\"id\":\"" + id + "\",\"anchorX\":0.2,\"anchorY\":0.8,\"scale\":1.7,\"rotationDeg\":-20,\"flipV\":true}") },
                { "kırpma + opaklık", (s, id) => Cmd(s, "setTransform", "{\"id\":\"" + id + "\",\"opacity\":0.6,\"crop\":{\"l\":0.2,\"t\":0.1,\"r\":0.05,\"b\":0.3}}") },
                { "maske", (s, id) => Cmd(s, "setMask", "{\"id\":\"" + id + "\",\"mask\":{\"shape\":\"ellipse\",\"x\":0.4,\"y\":0.5,\"w\":0.5,\"h\":0.8,\"feather\":0.1}}") },
                { "maske + küçültme", (s, id) => { Cmd(s, "setTransform", "{\"id\":\"" + id + "\",\"scale\":0.3,\"flipV\":true}"); Cmd(s, "setMask", "{\"id\":\"" + id + "\",\"mask\":{\"shape\":\"rect\",\"x\":0.5,\"y\":0.4,\"w\":0.6,\"h\":0.5,\"invert\":true}}"); } },
                { "screen karışımı", (s, id) => Cmd(s, "setClip", "{\"id\":\"" + id + "\",\"blend\":\"screen\"}") }
            };
            foreach (var k in cases)
            {
                EditorSession s = G100Session("30/1", 1000, MW, MH);
                string id = G101Clip(s, G101Bars(1600, 900), 1600, 900);
                k.Value(s, id);
                G101Key(s, id, "transform.x", 0, 0.42, "linear", 1000, 0.58, "linear");   // karede ≈ 1,7 px
                byte[] sharp = G101Frame(s.Snapshot(), 6), shifted = G101Frame(s.Snapshot(), 10);
                G101Amount(s, id, 0.7);
                int n;
                byte[] blurred = G101Frame(s.Snapshot(), 6, out n);
                double near = G101MeanDiff(sharp, blurred), far = G101MeanDiff(sharp, shifted);
                Check("G101 " + k.Key + ": çok kısa izde olağan çizimle aynı yerde", n > 0 && near < far * 0.35, "fark " + Inv(near) + " (7 px kayık: " + Inv(far) + ")");
            }
        }

        /// <summary>Odak noktası: renkli daire (klibin 0,29 / 0,75'i) zoom ve dönmede yerinde kalır; odak ortadayken kayar.</summary>
        private static void G101Anchor()
        {
            var centers = new double[2][];
            for (int on = 0; on < 2; on++)
            {
                EditorSession s = G100Session("30/1", 1000, MW, MH);
                string id = G101Clip(s, G101Bars(1600, 900), 1600, 900);
                if (on == 1) Cmd(s, "setTransform", "{\"id\":\"" + id + "\",\"anchorX\":0.29,\"anchorY\":0.75}");
                G101Key(s, id, "transform.scale", 0, 1, "linear", 1000, 2, "linear");
                G101Key(s, id, "transform.rotationDeg", 0, 0, "linear", 1000, 40, "linear");
                ProjectDocument doc = s.Snapshot();
                centers[on] = new[] { G101Green(G101Frame(doc, 0)), G101Green(G101Frame(doc, 29)) }.SelectMany(v => v).ToArray();
            }
            double moved = Math.Abs(centers[1][2] - centers[1][0]) + Math.Abs(centers[1][3] - centers[1][1]);
            double control = Math.Abs(centers[0][2] - centers[0][0]) + Math.Abs(centers[0][3] - centers[0][1]);
            Check("G101 odaktaki daire zoom + dönmede yerinde (kayma " + Inv(moved) + " px; odak ortadayken " + Inv(control) + ")", moved < 1.5 && control > 20);
        }

        /// <summary>Tuvalin sol alt çeyreğindeki yeşil dairenin ağırlık merkezi.</summary>
        private static double[] G101Green(byte[] f)
        {
            double n = 0, sx = 0, sy = 0;
            for (int y = 0; y < MH; y++)
                for (int x = 0; x < MW; x++)
                {
                    int i = (y * MW + x) * 4;
                    if (f[i + 1] < 150 || f[i + 2] > 80 || Math.Abs(x - 93) > 45 || Math.Abs(y - 135) > 40) continue;
                    n++; sx += x; sy += y;
                }
            return n == 0 ? new double[] { -999, -999 } : new[] { sx / n, sy / n };
        }

        private static void G101Others()
        {
            // Yazı
            EditorSession t = G100Session("30/1", 1000, MW, MH);
            string tx = Cmd(t, "addText", "{\"text\":\"HIZ\",\"startMs\":0,\"durationMs\":1000,\"transform\":{\"y\":0.5,\"scale\":2}}");
            G101Key(t, tx, "transform.x", 0, 0.3, "linear", 1000, 0.7, "linear");
            byte[] slow = G101Frame(t.Snapshot(), 6), later = G101Frame(t.Snapshot(), 8);
            G101Amount(t, null, 0.6);
            int n;
            byte[] soft = G101Frame(t.Snapshot(), 6, out n);
            Check("G101 yazı: kısa izde olağan çizimle aynı yerde", n > 0 && G101MeanDiff(slow, soft) < G101MeanDiff(slow, later) * 0.35, Inv(G101MeanDiff(slow, soft)) + " / " + Inv(G101MeanDiff(slow, later)));
            G101Amount(t, null, 1);
            G101Key(t, tx, "transform.x", 100, 0.3, "linear", 300, 0.9, "linear");
            G101Key(t, tx, "transform.rotationDeg", 100, 0, "linear", 300, 40, "linear");
            G101Png(G101Frame(t.Snapshot(), 6, out n), "yazi");
            Check("G101 yazı hızlı harekette 12–16 örnek", n >= 12, n.ToString());

            // Kamera: sarsıntı ve yakınlaştırma
            EditorSession c = G100Session("30/1", 1000, MW, MH);
            G101Clip(c, G101Bars(1600, 900), 1600, 900);
            G101Key(c, "camera", "zoom", 0, 1, "linear", 1000, 1.3, "linear");
            byte[] cam = G101Frame(c.Snapshot(), 6), camLater = G101Frame(c.Snapshot(), 9);
            G101Amount(c, "camera", 0.6);
            byte[] camSoft = G101Frame(c.Snapshot(), 6, out n);
            Check("G101 kamera zoom: kısa izde olağan çizimle aynı yerde", n > 0 && G101MeanDiff(cam, camSoft) < G101MeanDiff(cam, camLater) * 0.35, Inv(G101MeanDiff(cam, camSoft)) + " / " + Inv(G101MeanDiff(cam, camLater)));
            Cmd(c, "setCamera", "{\"shake\":{\"amp\":0.05,\"freq\":10}}");
            G101Png(G101Frame(c.Snapshot(), 7, out n), "kamera");
            Check("G101 kamera sarsıntısı iz bırakır", n > 0);

            // Çok hızlı hareket (karede 480 px, 1080p'de): gözle bakılacak kare
            EditorSession x = G100Session("30/1", 1000, 1920, 1080);
            string big = G101Clip(x, G101Bars(1600, 900), 1600, 900);
            Cmd(x, "setTransform", "{\"id\":\"" + big + "\",\"scale\":0.6}");
            G101Key(x, big, "transform.x", 0, 0.0, "linear", 133, 1.0, "linear");
            G101Amount(x, null, 1);
            G101Png(G101Frame(x.Snapshot(), 2, out n, RenderBackend.Cpu, 1920, 1080), "cok_hizli", 1920, 1080);
            Check("G101 en hızlı harekette de 16 örnek", n == 16, n.ToString());
        }

        private static ProjectDocument G101HeavyDoc(int w, int h, double amount)
        {
            EditorSession s = G100Session("30/1", 1000, w, h);
            string id = G101Clip(s, G101Bars(1920, 1080), 1920, 1080);
            G101Key(s, id, "transform.x", 0, 0, "linear", 1000, 1, "linear");   // karede 64 px; tuvali hep kaplar
            G101Key(s, id, "transform.scale", 0, 2.5, "linear", 1000, 3.5, "linear");
            if (amount > 0) G101Amount(s, null, amount);
            return s.Snapshot();
        }

        private static void G101Gpu()
        {
            string reason;
            using (GpuDevice dev = GpuDevice.TryCreate(RenderBackend.Gpu, out reason))
                if (dev == null) { Console.WriteLine("  (GPU yok: " + reason + ")"); return; }
            ProjectDocument doc = G101HeavyDoc(MW, MH, 1);
            int n;
            byte[] cpu = G101Frame(doc, 3), gpu = G101Frame(doc, 3, out n, RenderBackend.Gpu), again = G101Frame(doc, 3, out n, RenderBackend.Gpu);
            G101Png(cpu, "cpu"); G101Png(gpu, "gpu");
            double diff = G101MeanDiff(cpu, gpu);
            Check("G101 GPU ile CPU aynı iz (ortalama fark " + Inv(diff) + "/255), GPU tekrarında aynı", n > 0 && diff < 1.5 && Same(gpu, again));
        }

        private static void G101Speed()
        {
            // CPU'da şeritler aynı anda çizilir: çöp toplayıcı çalışırken 15 kare, her biri ilkiyle bayt bayt aynı
            ProjectDocument stress = G101HeavyDoc(640, 360, 1);
            using (var c = new Compositor(Effects))
            using (var stop = new System.Threading.ManualResetEventSlim())
            {
                System.Threading.Tasks.Task gc = System.Threading.Tasks.Task.Run(() => { while (!stop.IsSet) { GC.Collect(); GC.KeepAlive(new byte[100000]); } });
                c.Prepare(stress, 640, 360);
                byte[] first = new byte[640 * 360 * 4], next = new byte[first.Length];
                c.RenderFrame(first, 3);
                bool same = true;
                for (int i = 0; i < 15; i++) { c.RenderFrame(next, 3); same &= Same(first, next); }
                stop.Set();
                gc.Wait();
                Check("G101 CPU şeritleri: çöp toplayıcı çalışırken 15 çizim bayt bayt aynı", same);
            }
            foreach (RenderBackend backend in new[] { RenderBackend.Cpu, RenderBackend.Gpu })
            {
                var ms = new double[2];
                string info = null;
                for (int on = 0; on < 2; on++)
                    using (var c = new Compositor(Effects, backend))
                    {
                        c.Prepare(G101HeavyDoc(1920, 1080, on), 1920, 1080);
                        var buf = new byte[1920 * 1080 * 4];
                        for (int i = 0; i < 3; i++) c.RenderFrame(buf, 1 + i);
                        var times = new List<double>();
                        for (int i = 0; i < 9; i++) { var sw = Stopwatch.StartNew(); c.RenderFrame(buf, 2 + i); times.Add(sw.Elapsed.TotalMilliseconds); }
                        ms[on] = times.OrderBy(v => v).ElementAt(4);
                        info = c.BackendInfo + ", " + c.LastMotionSamples + " örnek";
                    }
                Console.WriteLine("  1080p tam ekran klip, " + info + ": bulanıklıksız " + Inv(ms[0]) + " ms, bulanık " + Inv(ms[1]) + " ms, ek " + Inv(ms[1] - ms[0]) + " ms/kare");
            }
        }
    }
}
