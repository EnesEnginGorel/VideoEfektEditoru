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
                        result = new ThumbnailResult { Key = r.Key, Loop = r.Loop, Width = r.Width, Height = r.Height, Error = "Geçiş küçük resmi çizilemedi: " + ex.Message };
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
                    double u = r.Loop ? i / (double)(LoopFrames - 1) : 0.5;
                    double progress = r.Loop ? Easing.Progress(curve, u) : 0.5;   // durağan resim ham 0,5 (kesme anı); döngü geçişin gerçek eğrisiyle
                    renderer.Render(inst, ta, tb, td, progress, u * 0.5, 0.5, 30);
                    var px = new byte[r.Width * r.Height * 4];
                    td.ReadBytes(px);
                    frames.Add(px);
                }
            }
            return new ThumbnailResult { Key = r.Key, Loop = r.Loop, Width = r.Width, Height = r.Height, Frames = frames, FrameIntervalMs = r.Loop ? LoopIntervalMs : 0 };
        }

        private TransitionInstance InstanceFor(string code)
        {
            TransitionInstance inst;
            if (_instances.TryGetValue(code, out inst)) return inst;
            BuiltInEffect be = BuiltInTransitions.LoadAll().First(e => e.Code == code);
            CompileResult cr = EffectCompiler.Compile(be.Sksl);
            if (!cr.Success) throw new InvalidOperationException(code + " derlenemedi: " + string.Join("; ", cr.Errors));
            inst = new TransitionInstance { Effect = cr.Effect, Descriptor = be.Descriptor, Values = PresetValues.FromDefaults(be.Descriptor), Seed = 3 };
            _instances[code] = inst;
            return inst;
        }

        /// <summary>Test karesi (boyuta göre önbellekli).</summary>
        private byte[] TestFrame(int w, int h, bool isA)
        {
            string key = w + "x" + h + (isA ? "A" : "B");
            byte[] bytes;
            if (_frames.TryGetValue(key, out bytes)) return bytes;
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
            _frames[key] = bytes;
            return bytes;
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
