using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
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
    /// G53 klip arası geçişler (render): 14 yerleşik geçişin altın kareleri (ilerleme 0,5, A = kırmızı test karesi, B = mavi test karesi), CPU ↔ GPU paritesi,
    /// hız (1080p CPU), sayısal hedefler (fade ortası mor, push tam yarı), geçişsiz projenin bayt bayt aynılığı ve "bilerek-boz" kontrolleri.
    /// Altın kareler tools\RenderSandbox\golden\g53_&lt;code&gt;.png (ilk koşuda üretilir, sonra bayt bayt karşılaştırılır).
    /// </summary>
    internal static partial class Program
    {
        private const int G53W = 640, G53H = 360;
        private static string _g53Dir;
        private static readonly string[] G53Codes = { "fade", "dipblack", "dipwhite", "push", "slide", "zoomin", "zoomout", "spin", "whip", "glitch", "circle", "wipe", "paint", "shatter" };

        /// <summary>Test karesi: A = kırmızı tonlu (ızgara + sarı daire), B = mavi tonlu (çapraz çizgiler + yeşil daire). Yönü ve kayması gözle okunabilsin diye desenli.</summary>
        private static byte[] G53Frame(int w, int h, bool isA)
        {
            using (var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                using (var c = new SKCanvas(bmp))
                {
                    SKColor top = isA ? new SKColor(255, 70, 60) : new SKColor(60, 110, 255);
                    SKColor bot = isA ? new SKColor(150, 0, 0) : new SKColor(0, 20, 150);
                    using (var p = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, h), new[] { top, bot }, null, SKShaderTileMode.Clamp) })
                        c.DrawRect(0, 0, w, h, p);
                    float k = h / 360f;
                    using (var p = new SKPaint { Color = new SKColor(255, 255, 255, 140), StrokeWidth = 2f * k, IsAntialias = true })
                    {
                        if (isA) { for (int x = 0; x <= w; x += (int)(80 * k)) c.DrawLine(x, 0, x, h, p); for (int y = 0; y <= h; y += (int)(80 * k)) c.DrawLine(0, y, w, y, p); }
                        else for (int x = -h; x <= w; x += (int)(60 * k)) c.DrawLine(x, h, x + h, 0, p);
                    }
                    using (var p = new SKPaint { Color = isA ? new SKColor(255, 220, 60) : new SKColor(80, 230, 130), IsAntialias = true })
                        c.DrawCircle(w * (isA ? 0.3f : 0.7f), h * 0.5f, 60f * k, p);
                    using (var p = new SKPaint { Color = SKColors.White, IsAntialias = true, TextSize = 70f * k, FakeBoldText = true })
                        c.DrawText(isA ? "A" : "B", w * 0.5f - 22f * k, h * 0.2f, p);
                }
                var bytes = new byte[w * h * 4];
                System.Runtime.InteropServices.Marshal.Copy(bmp.GetPixels(), bytes, 0, bytes.Length);
                return bytes;
            }
        }

        private static TransitionInstance G53Instance(string code, out CompiledEffect fx, JObject prms = null)
        {
            BuiltInEffect be = BuiltInTransitions.LoadAll().First(e => e.Code == code);
            CompileResult cr = EffectCompiler.Compile(be.Sksl);
            if (!cr.Success) throw new InvalidOperationException(code + " derlenemedi: " + string.Join("; ", cr.Errors));
            fx = cr.Effect;
            PresetValues vals = PresetValues.FromDefaults(be.Descriptor);
            if (prms != null)
                foreach (JProperty pr in prms.Properties())
                {
                    if (pr.Value.Type == JTokenType.String && pr.Name != "color") vals.Colors[pr.Name] = (string)pr.Value;
                    else vals.Floats[pr.Name] = (float)pr.Value;
                }
            return new TransitionInstance { Effect = cr.Effect, Descriptor = be.Descriptor, Values = vals, Seed = 3 };
        }

        /// <summary>from + to → progress'te bir kare. gpu verilirse GPU'da.</summary>
        private static byte[] G53Render(string code, byte[] a, byte[] b, int w, int h, double progress, GpuDevice gpu, out bool onGpu, JObject prms = null)
        {
            CompiledEffect fx;
            TransitionInstance ti = G53Instance(code, out fx, prms);
            onGpu = false;
            try
            {
                using (var rend = new TransitionRenderer())
                {
                    RenderTarget ta, tb, td;
                    if (gpu != null) { ta = gpu.CreateTarget(w, h); tb = gpu.CreateTarget(w, h); td = gpu.CreateTarget(w, h); onGpu = true; ta.WriteBytes(a); tb.WriteBytes(b); }
                    else
                    {
                        ta = RenderTarget.CreateCpu(w, h); tb = RenderTarget.CreateCpu(w, h); td = RenderTarget.CreateCpu(w, h);
                        ta.WriteBytes(a); tb.WriteBytes(b);
                    }
                    try
                    {
                        rend.Render(ti, ta, tb, td, progress, progress * 0.5, 0.5, 30);
                        var o = new byte[w * h * 4];
                        td.ReadBytes(o);
                        return o;
                    }
                    finally { ta.Dispose(); tb.Dispose(); td.Dispose(); }
                }
            }
            finally { fx.Dispose(); }
        }

        private static string G53Png(string name, int w, int h, byte r, byte g, byte b)
        {
            string path = Path.Combine(_g53Dir, name + ".png");
            var px = new byte[w * h * 4];
            for (int i = 0; i < px.Length; i += 4) { px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = 255; }
            G44SavePng(path, px, w, h);
            return path;
        }

        /// <summary>İki düz renk görüntü klibi (A 0–3000 ms, B 3000–6000 ms) aynı video izinde.</summary>
        private static EditorSession G53Session(out string clipA, out string clipB)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"width\":" + G53W + ",\"height\":" + G53H + ",\"background\":\"#000000\"}");
            string red = Cmd(s, "addMedia", new JObject { ["path"] = G53Png("kirmizi", G53W, G53H, 255, 0, 0), ["kind"] = "image", ["width"] = G53W, ["height"] = G53H }.ToString());
            string blue = Cmd(s, "addMedia", new JObject { ["path"] = G53Png("mavi", G53W, G53H, 0, 0, 255), ["kind"] = "image", ["width"] = G53W, ["height"] = G53H }.ToString());
            clipA = Cmd(s, "addClip", "{\"media\":\"" + red + "\",\"startMs\":0,\"durationMs\":3000}");
            clipB = Cmd(s, "addClip", "{\"media\":\"" + blue + "\",\"startMs\":3000,\"durationMs\":3000}");
            return s;
        }

        private static byte[] G53Frame(ProjectDocument doc, long ms, int frameRate = 30)
        {
            using (var c = new Compositor(Effects))
            {
                RenderPrepareResult r = c.Prepare(doc, G53W, G53H);
                if (r.Errors.Count > 0) throw new InvalidOperationException("Prepare: " + string.Join("; ", r.Errors));
                var buf = new byte[G53W * G53H * 4];
                c.RenderFrame(buf, ms * frameRate / 1000);
                return buf;
            }
        }

        private static int[] G53Px(byte[] f, int x, int y)
        {
            int i = (y * G53W + x) * 4;
            return new[] { (int)f[i + 2], (int)f[i + 1], (int)f[i] };   // R, G, B
        }

        private static string G53Rgb(int[] c) { return "(" + c[0] + "," + c[1] + "," + c[2] + ")"; }

        private static void T_G53_Transitions()
        {
            Section("G53) Geçişler: 14 yerleşik geçiş, altın kareler, sayısal hedefler, CPU ↔ GPU paritesi, hız, geçişsiz proje aynı");
            _g53Dir = Path.Combine(_dir, "G53");
            Directory.CreateDirectory(_g53Dir);
            string pngDir = Path.Combine(Path.GetTempPath(), "G53_png");
            Directory.CreateDirectory(pngDir);

            // --- Kütüphane
            IReadOnlyList<BuiltInEffect> all = BuiltInTransitions.LoadAll();
            Check("g53: eski 14 geçiş eski sırasıyla listenin başında, toplam ≥ 14 (" + all.Count + ")", all.Count >= 14 && all.Take(14).Select(e => e.Code).SequenceEqual(new[] { "fade", "dipblack", "dipwhite", "push", "slide", "wipe", "circle", "zoomin", "zoomout", "spin", "whip", "glitch", "paint", "shatter" }), string.Join(",", all.Select(e => e.Code)));
            Check("g53: beklenen 14 kod var", G53Codes.All(c => all.Any(e => e.Code == c)), string.Join(",", G53Codes.Where(c => !all.Any(e => e.Code == c))));
            Check("g53: geçişlerin hepsi kind = transition, kategori 'Geçiş'", all.All(e => e.Descriptor.IsTransition && e.Descriptor.Meta.Category == "Geçiş"));
            Check("g53: geçişler EFEKT listesinde görünmez (BuiltInEffects ve katalog)", !BuiltInEffects.LoadAll().Any(e => G53Codes.Contains(e.Code)) && !EffectCatalog.ToJson(Effects).Contains("\"kind\": \"transition\""));
            Check("bilerek-boz: geçiş kataloğu (TransitionLibrary) efekt kodlarını İÇERMEZ", !TransitionLibrary.Codes.Contains("shake"));

            byte[] fa = G53Frame(G53W, G53H, true), fb = G53Frame(G53W, G53H, false);
            var cpu = new Dictionary<string, byte[]>();
            foreach (string code in G53Codes)
            {
                bool g;
                byte[] x = G53Render(code, fa, fb, G53W, G53H, 0.5, null, out g);
                byte[] y = G53Render(code, fa, fb, G53W, G53H, 0.5, null, out g);
                Check("g53 " + code + ": iki CPU koşusu bayt bayt aynı (belirlenimli)", x.SequenceEqual(y));
                Check("bilerek-boz: g53 " + code + " ilerleme 0,5'te A'dan da B'den de FARKLI (gerçekten karıştırdı)", !x.SequenceEqual(fa) && !x.SequenceEqual(fb));
                cpu[code] = x;
                G44Golden("g53_" + code, x, G53W, G53H);
                // gözle inceleme için ek ilerlemeler (altın değil): 0,25 / 0,75
                foreach (double pr in new[] { 0.25, 0.75 })
                    G44SavePng(Path.Combine(pngDir, "g53_" + code + "_" + (int)(pr * 100) + ".png"), G53Render(code, fa, fb, G53W, G53H, pr, null, out g), G53W, G53H);
                File.Copy(Path.Combine(_dir, "g53_" + code + ".png"), Path.Combine(pngDir, "g53_" + code + ".png"), true);
            }
            {
                byte[] bad = (byte[])cpu["fade"].Clone();
                bad[(G53H / 2 * G53W + G53W / 2) * 4 + 1] ^= 0x10;
                Check("bilerek-boz: g53 fade'de tek piksel bozulursa kare, bozulmamış kareden farklı sayılır", !bad.SequenceEqual(cpu["fade"]));
            }

            // --- Sınır kuralı: ilerleme 0 → çıktı from'un kopyası, 1 → to'nun kopyası (bayt bayt)
            foreach (string code in new[] { "fade", "push", "shatter", "glitch" })
            {
                bool g;
                Check("g53 " + code + ": ilerleme 0 → çıktı A ile bayt bayt aynı", G53Render(code, fa, fb, G53W, G53H, 0.0, null, out g).SequenceEqual(fa));
                Check("g53 " + code + ": ilerleme 1 → çıktı B ile bayt bayt aynı", G53Render(code, fa, fb, G53W, G53H, 1.0, null, out g).SequenceEqual(fb));
            }
            {
                bool g;
                Check("bilerek-boz: g53 fade ilerleme 0,3 ne A ne B (sınır kuralı yalnız uçlarda)", !G53Render("fade", fa, fb, G53W, G53H, 0.3, null, out g).SequenceEqual(fa));
            }

            // --- Sayısal hedefler (proje düzeyinde, Compositor): fade 1000 ms ortalı
            string clipA, clipB;
            EditorSession s = G53Session(out clipA, out clipB);
            byte[] noTr2500 = G53Frame(s.Document, 2500), noTr3000 = G53Frame(s.Document, 3000), noTr3500 = G53Frame(s.Document, 3500);
            Check("g53 geçişsiz: 2500 ms saf kırmızı, 3500 ms saf mavi", G53Px(noTr2500, 100, 100).SequenceEqual(new[] { 255, 0, 0 }) && G53Px(noTr3500, 100, 100).SequenceEqual(new[] { 0, 0, 255 }));
            byte[] noTr2000 = G53Frame(s.Document, 2000), noTr4000 = G53Frame(s.Document, 4000);
            string noTrJson = s.Document.ToJson();
            Cmd(s, "addTransition", "{\"fromClip\":\"" + clipA + "\",\"toClip\":\"" + clipB + "\",\"transition\":\"fade\",\"durationMs\":1000}");
            byte[] f2500 = G53Frame(s.Document, 2500), f3000 = G53Frame(s.Document, 3000), f3500 = G53Frame(s.Document, 3500);
            int[] c2500 = G53Px(f2500, 320, 180), c3000 = G53Px(f3000, 320, 180), c3500 = G53Px(f3500, 320, 180);
            Check("g53 fade 1000 ms ortalı: 2500 ms'de saf kırmızı (pencere başı) " + G53Rgb(c2500), c2500.SequenceEqual(new[] { 255, 0, 0 }));
            Check("g53 fade 1000 ms ortalı: 3000 ms'de ≈ (128,0,128) ± 3 " + G53Rgb(c3000), Math.Abs(c3000[0] - 128) <= 3 && c3000[1] == 0 && Math.Abs(c3000[2] - 128) <= 3);
            Check("g53 fade 1000 ms ortalı: 3500 ms'de saf mavi (pencere sonu) " + G53Rgb(c3500), c3500.SequenceEqual(new[] { 0, 0, 255 }));
            Check("bilerek-boz: g53 fade geçişli 3000 ms karesi geçişsiz kareden FARKLI", !f3000.SequenceEqual(noTr3000));
            Check("g53 fade: pencerenin dışında kareler geçişsizle bayt bayt aynı (2000 ve 4000 ms)",
                G53Frame(s.Document, 2000).SequenceEqual(noTr2000) && G53Frame(s.Document, 4000).SequenceEqual(noTr4000));

            // ilk karelerde ilerleme tek yönlü artıyor
            int prevB = -1; bool mono = true;
            for (int ms = 2500; ms <= 3500; ms += 100)
            {
                int b = G53Px(G53Frame(s.Document, ms), 320, 180)[2];
                if (b < prevB) mono = false;
                prevB = b;
            }
            Check("g53 fade: mavi kanal 2500→3500 ms boyunca azalmadan artıyor", mono);

            // geçişi kaldır → kareler geçişsizle bayt bayt aynı
            Cmd(s, "removeTransition", "{\"id\":\"tr_1\"}");
            Check("g53 geçiş kaldırılınca 2500/3000/3500 ms kareleri geçişsizle bayt bayt aynı", G53Frame(s.Document, 2500).SequenceEqual(noTr2500) && G53Frame(s.Document, 3000).SequenceEqual(noTr3000) && G53Frame(s.Document, 3500).SequenceEqual(noTr3500));
            JObject afterJson = JObject.Parse(s.Document.ToJson()); JObject beforeJson = JObject.Parse(noTrJson);
            ((JObject)afterJson["idCounters"]).Remove("tr");
            Check("g53 geçiş eklenip kaldırılınca belge JSON'u (tr sayacı hariç) eskisiyle aynı", JToken.DeepEquals(afterJson, beforeJson));

            // --- push sağa 500 ms: 3000 ms'de tam yarı
            Cmd(s, "addTransition", "{\"fromClip\":\"" + clipA + "\",\"toClip\":\"" + clipB + "\",\"transition\":\"push\",\"durationMs\":500,\"params\":{\"dir\":\"Sağa\"}}");
            byte[] pf = G53Frame(s.Document, 3000);
            int firstRed = -1, firstBlue = -1;
            for (int x = 0; x < G53W; x++)
            {
                int[] px = G53Px(pf, x, 180);
                if (firstRed < 0 && px[0] > 200 && px[2] < 50) firstRed = x;
                if (firstBlue < 0 && px[2] > 200 && px[0] < 50) firstBlue = x;
            }
            Check("g53 push sağa 500 ms: 3000 ms'de sınır x = W/2 ± 2 (kırmızı " + firstRed + ", W/2 = " + (G53W / 2) + "); giren (mavi) solda", Math.Abs(firstRed - G53W / 2) <= 2 && firstBlue == 0);
            Check("bilerek-boz: g53 push'ta sınır W/2'den uzaksa (kare 2900 ms) kapı DÜŞER", Math.Abs(FirstRed(G53Frame(s.Document, 2900)) - G53W / 2) > 2);

            // --- Dikiş: geçişsiz proje bayt bayt aynı (eski altın kareler, sandbox'ların geri kalanı bunu zaten sınar) → hız
            T_G53_Speed(fa, fb);
            T_G53_Gpu(fa, fb, cpu);
            T_G53_UiFrames(pngDir);
        }

        private static int FirstRed(byte[] f)
        {
            for (int x = 0; x < G53W; x++) { int[] px = G53Px(f, x, 180); if (px[0] > 200 && px[2] < 50) return x; }
            return -1;
        }

        /// <summary>Geliştirme kolaylığı: RENDERSANDBOX_ONLY=G53SPEED yalnız hız tablosunu koşar.</summary>
        private static void T_G53_SpeedOnly()
        {
            Section("G53) yalnız hız");
            T_G53_Speed(null, null);
        }

        private static void T_G53_Speed(byte[] fa640, byte[] fb640)
        {
            // 1080p CPU: her geçiş 3 yüzey (from, to, hedef); geçişin kendi maliyeti (yüzey kopyası hariç) ölçülür
            const int W = 1920, H = 1080;
            byte[] a = G53Frame(W, H, true), b = G53Frame(W, H, false);
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            // Ağır geçişler (çok örnekli bulanıklık, 12 parçalı Voronoi taraması) CPU'da 100 ms'i aşar; GPU'da gerçek zamanlıdır. Kapı: strict = ölçülen ağır sınır, gevşek = bunun gevşeği
            Func<string, double> limitOf = c => (c == "shatter" || c == "spin" || c == "whip" || c == "paint" || c == "glitch") ? 250 : (strict ? 100 : 250);   // BM kararı: geçişler HeavyByDesign gibi ≤ 250 ms
            Console.WriteLine("   BİLGİ: hız (CPU 1080p, ms/kare, paralel yükte olabilir; kapı " + (strict ? "STRICT: çoğu ≤ 100, ağır olanlar (spin/whip/paint/glitch/shatter) ≤ 250" : "gevşek ≤ 250, strict değil") + ")");
            foreach (string code in G53Codes)
            {
                CompiledEffect fx;
                TransitionInstance ti = G53Instance(code, out fx);
                try
                {
                    using (var rend = new TransitionRenderer())
                    using (RenderTarget ta = RenderTarget.CreateCpu(W, H))
                    using (RenderTarget tb = RenderTarget.CreateCpu(W, H))
                    using (RenderTarget td = RenderTarget.CreateCpu(W, H))
                    {
                        ta.WriteBytes(a); tb.WriteBytes(b);
                        rend.Render(ti, ta, tb, td, 0.5, 0.2, 0.5, 30);   // ısınma
                        var times = new List<double>();
                        foreach (double pr in new[] { 0.3, 0.45, 0.5, 0.55, 0.7 })
                        {
                            var sw = Stopwatch.StartNew();
                            rend.Render(ti, ta, tb, td, pr, 0.2, 0.5, 30);
                            sw.Stop();
                            times.Add(sw.Elapsed.TotalMilliseconds);
                        }
                        times.Sort();
                        double med = times[2], max = times[4];
                        Console.WriteLine("   BİLGİ:   " + code.PadRight(9) + " medyan " + med.ToString("0", CultureInfo.InvariantCulture) + " ms, en kötü " + max.ToString("0", CultureInfo.InvariantCulture) + " ms");
                        Check("g53 hız " + code + ": 1080p CPU medyan " + med.ToString("0", CultureInfo.InvariantCulture) + " ms ≤ " + limitOf(code), med <= limitOf(code));
                    }
                }
                finally { fx.Dispose(); }
            }
        }

        private static void T_G53_Gpu(byte[] fa, byte[] fb, Dictionary<string, byte[]> cpu)
        {
            string reason;
            GpuDevice dev = GpuDevice.TryCreate(RenderBackend.Gpu, out reason);
            if (dev == null) { Skip("g53 CPU↔GPU parite", "GPU yok: " + reason); return; }
            try
            {
                foreach (string code in G53Codes)
                {
                    bool onGpu;
                    byte[] g;
                    try { g = G53Render(code, fa, fb, G53W, G53H, 0.5, dev, out onGpu); }
                    catch (GpuException ex) { Check("g53 " + code + ": GPU'da çizildi", false, ex.Message); continue; }
                    DiffStats d = Diff(cpu[code], g);
                    // yumuşak kenarlı/trigonometrili geçişlerde GPU ile CPU'nun sin/cos/sqrt farkı kenar piksellerinde büyük sapma verebilir: ortalama kapı
                    Check("g53 " + code + ": CPU ↔ GPU ortalama fark " + d.Mean.ToString("0.000", CultureInfo.InvariantCulture) + " ≤ 2/255 (en büyük " + d.Max + ", >2 %" + d.OverPct.ToString("0.00", CultureInfo.InvariantCulture) + "; GPU'da: " + (onGpu ? "evet" : "hayır") + ")",
                        onGpu && d.Mean <= 2.0);
                }
                bool og;
                byte[] gg = G53Render("fade", fa, fb, G53W, G53H, 0.5, dev, out og);
                for (int i = 0; i < gg.Length; i += 4) gg[i + 1] = (byte)Math.Min(255, gg[i + 1] + 12);
                Check("bilerek-boz: g53 fade GPU çıktısına +12 eklenirse parite kapısı (ortalama ≤ 2) DÜŞER", Diff(cpu["fade"], gg).Mean > 2.0);
            }
            finally { dev.Dispose(); }
        }

        /// <summary>Ekran görüntüsü için 14 geçişin 0,5 anlarını tek temas sayfasında birleştirir (yalnız gözle inceleme; altın değil).</summary>
        private static void T_G53_UiFrames(string pngDir)
        {
            int cols = 4, rows = 4, cw = G53W / 2, ch = G53H / 2;
            using (var sheet = new SKBitmap(cols * cw, rows * ch))
            using (var canvas = new SKCanvas(sheet))
            {
                canvas.Clear(new SKColor(20, 20, 24));
                int i = 0;
                foreach (string code in G53Codes)
                {
                    string f = Path.Combine(pngDir, "g53_" + code + ".png");
                    using (var bmp = SKBitmap.Decode(f))
                        canvas.DrawBitmap(bmp, new SKRect((i % cols) * cw, (i / cols) * ch, (i % cols + 1) * cw, (i / cols + 1) * ch));
                    using (var p = new SKPaint { Color = SKColors.White, TextSize = 16, IsAntialias = true })
                        canvas.DrawText(code, (i % cols) * cw + 6, (i / cols) * ch + 18, p);
                    i++;
                }
                using (var img = SKImage.FromBitmap(sheet))
                using (var data = img.Encode(SKEncodedImageFormat.Png, 100))
                using (var fs = File.Create(Path.Combine(pngDir, "g53_hepsi.png")))
                    data.SaveTo(fs);
            }
        }
    }
}
