using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using MyProject.Effects;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// Hızlı stil kartlarının küçük resimleri: efekt, örnek bir sahnenin üstüne CPU ile çizilir.
    /// ARKA PLANDA üretilir (tek çalışan iş parçacığı: Skia nesneleri yalnız orada yaşar, UI iş parçacığı hiç kilitlenmez) ve ÖNBELLEKLİDİR:
    /// aynı (efekt kodu + shader metni + stil adı) ikinci kez istenirse hemen hazırdır. Bitince istek sahibi kontrolün iş parçacığında
    /// geri çağrılır.
    /// </summary>
    internal static class StyleThumbs
    {
        /// <summary>Üretim boyutu (kartın dört katı): @unit px parametreleri 1080p referanslıdır, küçük karede ince çizgiler (kıvılcım) kaybolmasın.</summary>
        public const int RenderWidth = 768, RenderHeight = 432;

        /// <summary>Kıvılcım küçük resminde parçacık boyutu çarpanı (yalnız görüntü; stil değerleri değişmez).</summary>
        private const float ThumbSizeBoost = 5f;

        private sealed class Job
        {
            public string Key;
            public EffectDescriptor Descriptor;
            public string ValuesJson;      // {"params":{...},"envelope":{...}} ; null = girdi sahnesi
            public Control Owner;
            public Action Done;
        }

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>();
        private static readonly HashSet<string> Pending = new HashSet<string>();
        private static readonly BlockingCollection<Job> Queue = new BlockingCollection<Job>();
        private static Thread _worker;

        // Yalnız çalışan iş parçacığının dokunduğu durum
        private static readonly Dictionary<string, CompiledEffect> Compiled = new Dictionary<string, CompiledEffect>();
        private static SKBitmap _scene;
        private static byte[] _sceneBytes;

        public static string KeyOf(EffectDescriptor d, string styleName)
        {
            return d.Meta.Code + "|" + d.Sksl.GetHashCode().ToString("X") + "|" + (styleName ?? "<varsayılan>");
        }

        /// <summary>Hazırsa küçük resim (çağıran DISPOSE ETMEZ; önbelleğe aittir), değilse null.</summary>
        public static Bitmap TryGet(string key)
        {
            lock (Gate) { Bitmap b; return Cache.TryGetValue(key, out b) ? b : null; }
        }

        /// <summary>İsteği kuyruğa koyar; hazır olunca (ya da zaten hazırsa hemen) done, owner'ın iş parçacığında çağrılır. Üretilemezse done çağrılmaz.</summary>
        public static void Request(EffectDescriptor d, string styleName, string valuesJson, Control owner, Action done)
        {
            string key = KeyOf(d, styleName);
            lock (Gate)
            {
                if (Cache.ContainsKey(key)) { if (owner != null && owner.IsHandleCreated) owner.BeginInvoke(done); return; }
                if (!Pending.Add(key)) return;
            }
            EnsureWorker();
            Queue.Add(new Job { Key = key, Descriptor = d, ValuesJson = valuesJson, Owner = owner, Done = done });
        }

        private static void EnsureWorker()
        {
            lock (Gate)
            {
                if (_worker != null) return;
                _worker = new Thread(Work) { IsBackground = true, Name = "StyleThumbs" };
                _worker.Start();
            }
        }

        private static void Work()
        {
            foreach (Job job in Queue.GetConsumingEnumerable())
            {
                Bitmap bmp = null;
                try { bmp = Render(job); }
                catch (Exception) { bmp = null; }   // küçük resim süs; hata kartı bozmaz (kart boş kalır)
                lock (Gate)
                {
                    Pending.Remove(job.Key);
                    if (bmp != null) Cache[job.Key] = bmp;
                }
                if (bmp != null && job.Owner != null)
                {
                    try { if (job.Owner.IsHandleCreated && !job.Owner.IsDisposed) job.Owner.BeginInvoke(job.Done); }
                    catch (InvalidOperationException) { }
                }
            }
        }

        private static Bitmap Render(Job job)
        {
            EffectDescriptor d = job.Descriptor;
            if (_scene == null) _scene = BuildScene(RenderWidth, RenderHeight);
            if (job.ValuesJson == null) return ToBitmap(_scene);

            string ck = d.Meta.Code + "|" + d.Sksl.GetHashCode();
            CompiledEffect fx;
            if (!Compiled.TryGetValue(ck, out fx))
            {
                CompileResult cr = EffectCompiler.Compile(d.Sksl);
                if (!cr.Success) return null;
                if (Compiled.Count > 12) { foreach (var v in Compiled.Values) v.Dispose(); Compiled.Clear(); }
                fx = cr.Effect;
                Compiled[ck] = fx;
            }
            PresetParseResult pv = PresetValues.TryParse(job.ValuesJson, d);
            if (!pv.Success) return null;

            // İnce parçacık efektlerinde (kıvılcım çizgisi ~4 px) 96×54'lük kartta çizgi kaybolur: YALNIZ bu küçük resim kopyasında
            // 'size' (piksel) büyütülür. Stilin kendi değerleri (preset, ParamPanel, motor) DEĞİŞMEZ: pv bu işe özel bir kopyadır.
            float boosted;
            if (d.Meta.Code == "sparks" && pv.Values.Floats.TryGetValue("size", out boosted)) pv.Values.Floats["size"] = boosted * ThumbSizeBoost;

            // Hangi an? "En çok görünen" an: zarfın birkaç noktasında çizilir, örnek sahneden EN ÇOK ayrılan kare seçilir
            // (flaş ilk 40 ms'de, kıvılcım yayıldıktan sonra, ışık sızıntısı tutmada en güçlüdür; tek sabit an hepsine uymaz).
            EnvelopeSpec ev = pv.Values.Envelope;
            if (_sceneBytes == null)
            {
                _sceneBytes = new byte[RenderWidth * RenderHeight * 4];
                Marshal.Copy(_scene.GetPixels(), _sceneBytes, 0, _sceneBytes.Length);
            }
            SKBitmap best = null;
            long bestScore = -1;
            var buf = new byte[_sceneBytes.Length];
            using (var chain = new EffectChain { Fps = 30 })
            {
                chain.Items.Add(new EffectInstance { Effect = fx, Descriptor = d, Values = pv.Values, StartSeconds = 0, Seed = 1234 });
                foreach (double frac in new[] { 0.0, 0.08, 0.2, 0.4, 0.65 })
                {
                    double t = ev.AttackMs / 1000.0 + frac * (ev.HoldMs + ev.DecayMs) / 1000.0;
                    var dst = new SKBitmap(new SKImageInfo(RenderWidth, RenderHeight, SKColorType.Bgra8888, SKAlphaType.Premul));
                    chain.Render(_scene, dst, t);
                    Marshal.Copy(dst.GetPixels(), buf, 0, buf.Length);
                    long score = 0;
                    for (int i = 0; i < buf.Length; i += 4)
                        score += Math.Abs(buf[i] - _sceneBytes[i]) + Math.Abs(buf[i + 1] - _sceneBytes[i + 1]) + Math.Abs(buf[i + 2] - _sceneBytes[i + 2]);
                    if (score > bestScore) { if (best != null) best.Dispose(); best = dst; bestScore = score; }
                    else dst.Dispose();
                }
            }
            using (best) return ToBitmap(best);
        }

        /// <summary>Örnek sahne: koyu mavi→mor gökyüzü gradyanı, parlak bir daire (güneş), alt şeritte koyu zemin. Efektler ona uygulanır.</summary>
        private static SKBitmap BuildScene(int w, int h)
        {
            var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var c = new SKCanvas(bmp))
            using (var sky = new SKPaint())
            using (var sun = new SKPaint { IsAntialias = true, Color = new SKColor(255, 224, 160) })
            using (var ground = new SKPaint { Color = new SKColor(30, 34, 52) })
            {
                sky.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, h), new[] { new SKColor(34, 52, 112), new SKColor(120, 70, 130) }, null, SKShaderTileMode.Clamp);
                c.DrawRect(0, 0, w, h, sky);
                c.DrawCircle(w * 0.5f, h * 0.45f, h * 0.16f, sun);
                c.DrawRect(0, h * 0.78f, w, h * 0.22f, ground);
            }
            return bmp;
        }

        private static Bitmap ToBitmap(SKBitmap src)
        {
            var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, src.Width, src.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int bytes = src.Width * src.Height * 4;
                var buf = new byte[bytes];
                Marshal.Copy(src.GetPixels(), buf, 0, bytes);
                for (int i = 3; i < bytes; i += 4) buf[i] = 255;   // kare opaktır
                Marshal.Copy(buf, 0, data.Scan0, bytes);
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }
    }
}
