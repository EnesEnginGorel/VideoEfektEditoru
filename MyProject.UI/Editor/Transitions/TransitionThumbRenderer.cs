using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MyProject.Effects;
using MyProject.Engine.Render;
using SkiaSharp;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// G53: geçiş kartlarının küçük resimleri. Test karesiyle çizilir: A = kırmızı (ızgara + sarı daire + "A"), B = mavi (çapraz çizgiler + yeşil daire + "B").
    /// Durağan resim = ilerleme 0,5 anı; fareyle üstüne gelince oynayan döngü = ilerleme 0 → 1 (geçişin kendi eğrisiyle).
    /// Skia nesneleri (derlenmiş geçişler, yüzeyler) yalnız bu sınıfın KENDİ iş parçacığında yaşar (CLAUDE.md "İş parçacığı"); UI'ya bitmiş BGRA bayt dizileri
    /// ThumbnailResult olarak verilir (LibraryCard.ApplyResult aynı biçimi okur). UI'yı ve DB'yi bilmez.
    /// </summary>
    internal sealed class TransitionThumbRenderer : IDisposable
    {
        private const int LoopFrames = 16;
        private const double StillProgress = 0.38;
        private const int LoopIntervalMs = 70;

        private sealed class Request
        {
            public string Key;
            public string Code;
            public bool Loop;
            public int Width, Height;
        }

        private readonly BlockingCollection<Request> _queue = new BlockingCollection<Request>();
        private readonly Thread _thread;
        private readonly Dictionary<string, TransitionInstance> _instances = new Dictionary<string, TransitionInstance>(StringComparer.Ordinal);
        private readonly Dictionary<string, byte[]> _frames = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private bool _disposed;

        /// <summary>Hazır küçük resim (render iş parçacığından gelir: dinleyici UI'ya BeginInvoke ile geçmelidir).</summary>
        public event EventHandler<ThumbnailResult> Ready;

        public TransitionThumbRenderer()
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "TransitionThumbs" };
            _thread.Start();
        }

        public void RequestStill(string key, string code, int width, int height)
        {
            Add(new Request { Key = key, Code = code, Loop = false, Width = width, Height = height });
        }

        public void RequestLoop(string key, string code, int width, int height)
        {
            Add(new Request { Key = key, Code = code, Loop = true, Width = width, Height = height });
        }

        private void Add(Request r)
        {
            if (_disposed || r.Width < 2 || r.Height < 2) return;
            try { _queue.Add(r); } catch (InvalidOperationException) { }   // kapanırken
        }

        private void Run()
        {
            TransitionRenderer renderer = new TransitionRenderer();
            try
            {
                foreach (Request r in _queue.GetConsumingEnumerable())
                {
                    ThumbnailResult result;
                    try { result = Render(renderer, r); }
                    catch (Exception ex)
                    {
                        result = new ThumbnailResult { Key = r.Key, Loop = r.Loop, Width = r.Width, Height = r.Height, Error = UiText.F("trans.thumbFailed", ex.Message) };
                    }
                    var h = Ready;
                    if (h != null) h(this, result);
                }
            }
            finally
            {
                renderer.Dispose();
                foreach (TransitionInstance t in _instances.Values) t.Effect.Dispose();
                _instances.Clear();
            }
        }

        private ThumbnailResult Render(TransitionRenderer renderer, Request r)
        {
            TransitionInstance inst = InstanceFor(r.Code);
            byte[] a = TestFrame(r.Width, r.Height, true), b = TestFrame(r.Width, r.Height, false);
            var frames = new List<byte[]>();
            string curve = inst.Descriptor.Meta.TransitionCurve;
            using (RenderTarget ta = RenderTarget.CreateCpu(r.Width, r.Height))
            using (RenderTarget tb = RenderTarget.CreateCpu(r.Width, r.Height))
            using (RenderTarget td = RenderTarget.CreateCpu(r.Width, r.Height))
            {
                ta.WriteBytes(a);
                tb.WriteBytes(b);
                int n = r.Loop ? LoopFrames : 1;
                for (int i = 0; i < n; i++)
                {
                    double u = r.Loop ? i / (double)(LoopFrames - 1) : StillProgress;
                    double progress = r.Loop ? Easing.Progress(curve, u) : StillProgress;   // durağan resim ortadan biraz önce: tam ortada kararma simsiyah, flaş bembeyazdı; döngü geçişin gerçek eğrisiyle
                    renderer.Render(inst, ta, tb, td, progress, u * 0.5, 0.5, 30);
                    var px = new byte[r.Width * r.Height * 4];
                    td.ReadBytes(px);
                    // G52: resmin üstüne ad YAZILMAZ — ad kartın altındaki etikette tek kez görünür (tema renginde, iki temada okunur)
                    frames.Add(px);
                }
            }
            return new ThumbnailResult { Key = r.Key, Loop = r.Loop, Width = r.Width, Height = r.Height, Frames = frames, FrameIntervalMs = r.Loop ? LoopIntervalMs : 0 };
        }

        /// <summary>
        /// Küçük resmin altına yarı saydam koyu şerit + geçişin adını (beyaz) yazar. Neden şerit? Beyaza geçen "dipwhite" gibi geçişlerde
        /// resim beyazlaşır; beyaz yazı beyaz zeminde kaybolur. Koyu şeritle yazının ARKASI her zaman koyudur → okunur.
        /// Şerit ve yazı rengi UiTheme belirteçleridir; resim BGRA ön-çarpımlı bayt dizisidir, doğrudan üstüne çizilir.
        /// G52: kartlarda ad iki kez göründüğü için küçük resim çizimi bunu artık ÇAĞIRMIYOR (ad kartın altındaki etikette).
        /// Yöntem ve kontrast ölçümü G67-b testleri (ExportUiSandbox) kullandığı için duruyor.
        /// </summary>
        internal static void DrawNameBand(byte[] bgra, int w, int h, string name)
        {
            RectangleBand(w, h, out int bandTop, out int bandH);
            var handle = System.Runtime.InteropServices.GCHandle.Alloc(bgra, System.Runtime.InteropServices.GCHandleType.Pinned);
            try
            {
                var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
                using (var bmp = new SKBitmap())
                {
                    bmp.InstallPixels(info, handle.AddrOfPinnedObject(), w * 4);
                    using (var c = new SKCanvas(bmp))
                    {
                        Color(UiTheme.ThumbLabelBand, UiTheme.ThumbLabelBandOpacity, out SKColor band);
                        using (var p = new SKPaint { Color = band })
                            c.DrawRect(0, bandTop, w, bandH, p);
                        using (var tf = SKTypeface.FromFamilyName(UiTheme.BoldFont.Name, SKFontStyle.Bold))
                        using (var p = new SKPaint { Color = new SKColor(UiTheme.ThumbLabelText.R, UiTheme.ThumbLabelText.G, UiTheme.ThumbLabelText.B), IsAntialias = true, Typeface = tf })
                        {
                            p.TextSize = Math.Max(6f, bandH * 0.62f);
                            string text = name ?? "";
                            float maxW = w - 2f * Math.Max(2, w / 40);
                            while (text.Length > 1 && p.MeasureText(text) > maxW) text = text.Substring(0, text.Length - 1);   // sığmazsa sondan kes
                            // dikey ortalama: yazı tabanı = şerit ortası + yazı boyunun ~%35'i
                            c.DrawText(text, Math.Max(2, w / 40), bandTop + bandH / 2f + p.TextSize * 0.35f, p);
                        }
                    }
                }
            }
            finally { handle.Free(); }
        }

        private static void RectangleBand(int w, int h, out int top, out int height)
        {
            height = Math.Max(2, (int)Math.Round(h * UiTheme.ThumbLabelBandHeightRatio));
            top = h - height;
        }

        private static void Color(System.Drawing.Color c, double opacity, out SKColor result)
        {
            result = new SKColor(c.R, c.G, c.B, (byte)Math.Round(255 * opacity));
        }

        /// <summary>
        /// Test: şeridin YAZININ arkasındaki ortalama zemin rengi (resmin şerit bölgesindeki ortalaması, koyu şerit üstüne karışmış) ile
        /// yazı rengi arasındaki WCAG kontrast oranı. Bayt dizisi DrawNameBand'den ÖNCEki resimdir.
        /// WCAG: oran = (Laçık + 0,05) / (Lkoyu + 0,05); L = 0,2126 R + 0,7152 G + 0,0722 B (doğrusal ışığa çevrilmiş renkler).
        /// </summary>
        internal static double LabelContrast(byte[] bgraBefore, int w, int h)
        {
            return LabelContrast(bgraBefore, w, h, UiTheme.ThumbLabelBandOpacity);
        }

        /// <summary>Aynı ölçüm, şerit saydamlığı verilerek (test: şerit olmasaydı kontrast ne olurdu?).</summary>
        internal static double LabelContrast(byte[] bgraBefore, int w, int h, double a)
        {
            RectangleBand(w, h, out int top, out int bandH);
            double r = 0, g = 0, b = 0; long n = 0;
            for (int y = top; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    b += bgraBefore[i]; g += bgraBefore[i + 1]; r += bgraBefore[i + 2]; n++;
                }
            r /= n; g /= n; b /= n;
            double rr = UiTheme.ThumbLabelBand.R * a + r * (1 - a), gg = UiTheme.ThumbLabelBand.G * a + g * (1 - a), bb = UiTheme.ThumbLabelBand.B * a + b * (1 - a);
            double lBack = RelativeLuminance(rr, gg, bb);
            double lText = RelativeLuminance(UiTheme.ThumbLabelText.R, UiTheme.ThumbLabelText.G, UiTheme.ThumbLabelText.B);
            double hi = Math.Max(lBack, lText), lo = Math.Min(lBack, lText);
            return (hi + 0.05) / (lo + 0.05);
        }

        private static double RelativeLuminance(double r, double g, double b)
        {
            return 0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b);
        }

        private static double Linear(double c8)
        {
            double c = c8 / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        private TransitionInstance InstanceFor(string code)
        {
            TransitionInstance inst;
            if (_instances.TryGetValue(code, out inst)) return inst;
            inst = CompileInstance(code);
            _instances[code] = inst;
            return inst;
        }

        private static TransitionInstance CompileInstance(string code)
        {
            BuiltInEffect be = BuiltInTransitions.LoadAll().First(e => e.Code == code);
            CompileResult cr = EffectCompiler.Compile(be.Sksl);
            if (!cr.Success) throw new InvalidOperationException(code + " derlenemedi: " + string.Join("; ", cr.Errors));
            return new TransitionInstance { Effect = cr.Effect, Descriptor = be.Descriptor, Values = PresetValues.FromDefaults(be.Descriptor), Seed = 3 };
        }

        /// <summary>Test karesi (boyuta göre önbellekli).</summary>
        private byte[] TestFrame(int w, int h, bool isA)
        {
            string key = w + "x" + h + (isA ? "A" : "B");
            byte[] bytes;
            if (_frames.TryGetValue(key, out bytes)) return bytes;
            bytes = MakeTestFrame(w, h, isA);
            _frames[key] = bytes;
            return bytes;
        }

        private static byte[] MakeTestFrame(int w, int h, bool isA)
        {
            byte[] bytes;
            using (var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                using (var c = new SKCanvas(bmp))
                {
                    SKColor top = isA ? new SKColor(255, 70, 60) : new SKColor(60, 110, 255);
                    SKColor bot = isA ? new SKColor(150, 0, 0) : new SKColor(0, 20, 150);
                    using (var p = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, h), new[] { top, bot }, null, SKShaderTileMode.Clamp) })
                        c.DrawRect(0, 0, w, h, p);
                    float k = h / 360f;
                    using (var p = new SKPaint { Color = new SKColor(255, 255, 255, 140), StrokeWidth = Math.Max(1f, 2f * k), IsAntialias = true })
                    {
                        int stepA = Math.Max(4, (int)(80 * k));
                        if (isA) { for (int x = 0; x <= w; x += stepA) c.DrawLine(x, 0, x, h, p); for (int y = 0; y <= h; y += stepA) c.DrawLine(0, y, w, y, p); }
                        else for (int x = -h; x <= w; x += Math.Max(4, (int)(60 * k))) c.DrawLine(x, h, x + h, 0, p);
                    }
                    using (var p = new SKPaint { Color = isA ? new SKColor(255, 220, 60) : new SKColor(80, 230, 130), IsAntialias = true })
                        c.DrawCircle(w * (isA ? 0.3f : 0.7f), h * 0.5f, 60f * k, p);
                    using (var p = new SKPaint { Color = SKColors.White, IsAntialias = true, TextSize = 70f * k, FakeBoldText = true })
                        c.DrawText(isA ? "A" : "B", w * 0.5f - 22f * k, h * 0.2f, p);
                }
                bytes = new byte[w * h * 4];
                System.Runtime.InteropServices.Marshal.Copy(bmp.GetPixels(), bytes, 0, bytes.Length);
            }
            return bytes;
        }

        /// <summary>
        /// Test: geçişin küçük resimde (ilerleme 0, .25, .5, .75, 1) EN KÖTÜ etiket kontrastı. Kendi Skia nesnelerini bu iş parçacığında
        /// kurar ve bırakır (çizici iş parçacığına dokunmaz).
        /// </summary>
        internal static double MeasureWorstLabelContrast(string code, int w, int h)
        {
            TransitionInstance inst = CompileInstance(code);
            double worst = double.MaxValue;
            try
            {
                using (var renderer = new TransitionRenderer())
                using (RenderTarget ta = RenderTarget.CreateCpu(w, h))
                using (RenderTarget tb = RenderTarget.CreateCpu(w, h))
                using (RenderTarget td = RenderTarget.CreateCpu(w, h))
                {
                    ta.WriteBytes(MakeTestFrame(w, h, true));
                    tb.WriteBytes(MakeTestFrame(w, h, false));
                    foreach (double u in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 })
                    {
                        renderer.Render(inst, ta, tb, td, u, u * 0.5, 0.5, 30);
                        var px = new byte[w * h * 4];
                        td.ReadBytes(px);
                        worst = Math.Min(worst, LabelContrast(px, w, h));
                    }
                }
            }
            finally { inst.Effect.Dispose(); }
            return worst;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _queue.CompleteAdding();
            // iş parçacığı kuyruğu bitirip Skia nesnelerini kendi içinde bırakır; kapanışta beklemeyiz (arka plan iş parçacığı)
        }
    }
}
