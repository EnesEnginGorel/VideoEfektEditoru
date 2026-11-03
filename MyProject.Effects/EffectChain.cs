using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace MyProject.Effects
{
    /// <summary>
    /// Sıralı efekt zinciri: kare → efekt1 → ara yüzey → efekt2 → … → hedef.
    /// Sıra önemlidir (önce bükme sonra renk ≠ önce renk sonra bükme).
    /// Ara sonuçlar iki yüzey arasında gidip gelir ("ping-pong"): bir efekt A'dan okuyup B'ye yazar, sonraki B'den okuyup A'ya.
    /// Aynı yüzeyden okuyup aynı yüzeye yazmak yarım güncellenmiş piksellere yol açardı.
    /// </summary>
    public sealed class EffectChain : IDisposable
    {
        public List<EffectInstance> Items { get; } = new List<EffectInstance>();
        /// <summary>Kare hızı; yalnız uFrame = floor(zaman * Fps + 0.5) için kullanılır.</summary>
        public double Fps { get; set; } = 30;

        private SKBitmap _pingA;
        private SKBitmap _pingB;
        private SKBitmap _byteIn;
        private SKBitmap _byteOut;
        private LinearBlend _linear;

        /// <summary>
        /// true (varsayılan): add/screen ışık efektleri lineer ışık uzayında karışır (G40). false = eski davranış (gamma kodlu sayılar
        /// doğrudan toplanır); yalnız karşılaştırma ve "bilerek-boz" testi için.
        /// </summary>
        public static bool LinearLightBlend = true;

        /// <summary>Ham BGRA8888 (Premul, kareler opak) bayt dizisiyle çalışan sürüm. Diziler en az w*h*4 bayt olmalı.</summary>
        public void Render(byte[] bgraIn, byte[] bgraOut, int width, int height, double timeSeconds)
        {
            if (bgraIn == null) throw new ArgumentNullException("bgraIn");
            if (bgraOut == null) throw new ArgumentNullException("bgraOut");
            if (width <= 0 || height <= 0) throw new ArgumentException("Kare boyutu pozitif olmalı: " + width + "x" + height);
            long need = (long)width * height * 4;
            if (bgraIn.Length < need) throw new ArgumentException("bgraIn çok kısa: " + width + "x" + height + " için en az " + need + " bayt gerekir, verilen " + bgraIn.Length + ".");
            if (bgraOut.Length < need) throw new ArgumentException("bgraOut çok kısa: " + width + "x" + height + " için en az " + need + " bayt gerekir, verilen " + bgraOut.Length + ".");
            if (ReferenceEquals(bgraIn, bgraOut)) throw new ArgumentException("bgraIn ve bgraOut aynı dizi olamaz.");

            Ensure(ref _byteIn, width, height);
            Ensure(ref _byteOut, width, height);
            CopyToBitmap(bgraIn, _byteIn);
            Render(_byteIn, _byteOut, timeSeconds);
            CopyFromBitmap(_byteOut, bgraOut);
        }

        public void Render(SKBitmap source, SKBitmap destination, double timeSeconds)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (destination == null) throw new ArgumentNullException("destination");
            if (ReferenceEquals(source, destination)) throw new ArgumentException("source ve destination aynı bitmap olamaz.");
            if (source.Width != destination.Width || source.Height != destination.Height)
                throw new ArgumentException("source (" + source.Width + "x" + source.Height + ") ve destination (" + destination.Width + "x" + destination.Height + ") aynı boyutta olmalı.");

            var active = new List<EffectInstance>(Items.Count);
            foreach (var it in Items)
                if (it.Mix > 0f && it.IsActiveAt(timeSeconds)) active.Add(it);

            if (active.Count == 0)
            {
                Copy(source, destination);
                return;
            }

            int w = source.Width, h = source.Height;
            if (active.Count >= 2) Ensure(ref _pingA, w, h);
            if (active.Count >= 3) Ensure(ref _pingB, w, h);

            SKBitmap current = source;
            for (int k = 0; k < active.Count; k++)
            {
                bool last = k == active.Count - 1;
                SKBitmap target = last ? destination : (k % 2 == 0 ? _pingA : _pingB);
                ApplyOne(active[k], current, target, timeSeconds);
                current = target;
            }
        }

        private void ApplyOne(EffectInstance inst, SKBitmap input, SKBitmap output, double timeSeconds)
        {
            int w = input.Width, h = input.Height;
            CompiledEffect fx = inst.Effect;
            double localSec = timeSeconds - inst.StartSeconds;
            double durSec = inst.Values.Envelope.TotalMs / 1000.0;
            float scale = h / 1080f;   // @unit px parametreleri 1080p pikselidir

            // Standart uniform'lar (yalnız shader'ın bildirdikleri atanır)
            fx.SetFloats("uResolution", new float[] { w, h });
            fx.SetFloat("uTime", (float)localSec);
            fx.SetFloat("uDuration", (float)durSec);
            fx.SetFloat("uProgress", durSec > 0 ? (float)(localSec / durSec) : 0f);
            fx.SetFloat("uEnv", (float)inst.Values.Envelope.Evaluate(localSec * 1000.0));
            fx.SetFloat("uIntensity", inst.Intensity);
            fx.SetFloat("uSeed", inst.Seed);
            fx.SetFloat("uFrame", (float)Math.Floor(timeSeconds * Fps + 0.5));
            fx.SetFloat("uScale", scale);

            // Kullanıcı parametreleri
            foreach (var p in inst.Descriptor.Params)
            {
                if (p.Type == "color")
                {
                    string hex;
                    if (!inst.Values.Colors.TryGetValue(p.Name, out hex)) hex = p.DefaultColor;
                    fx.SetFloats(p.Name, TextHelp.HexToRgb01(hex));
                }
                else
                {
                    float v;
                    if (!inst.Values.Floats.TryGetValue(p.Name, out v)) v = (float)p.Default;
                    if (p.Unit == "px") v *= scale;   // 12 px (1080p) → 480p'de 5,33 px: görüntüye oranı aynı kalır
                    fx.SetFloat(p.Name, v);
                }
            }

            using (SKImage image = SKImage.FromPixels(input.PeekPixels()))
            {
                fx.SetImage(image);
                using (SKShader shader = fx.Build())
                using (var canvas = new SKCanvas(output))
                using (var paint = new SKPaint())
                {
                    paint.Shader = shader;
                    var rect = new SKRect(0, 0, w, h);
                    string blend = inst.Descriptor != null ? inst.Descriptor.Meta.Blend : "normal";
                    if ((blend == "add" || blend == "screen") && LinearLightBlend)
                    {
                        // Işık efekti (add/screen): kare olduğu gibi konur, ışık üstüne LİNEER uzayda karışır (LinearBlend: ışığı lineere aç, topla/screen, geri kodla).
                        // Gamma kodlu sayıları doğrudan toplamak orta tonları patlatır; yumuşak parıltı için lineer.
                        using (var copy = new SKPaint { BlendMode = SKBlendMode.Src }) canvas.DrawImage(image, 0, 0, copy);   // Src: düz kopya (SrcOver karışım hesabı yok, ~1 ms kazanç)
                        if (_linear == null) _linear = new LinearBlend();
                        using (SKBlender blender = _linear.Build(blend == "screen", inst.Mix))
                        {
                            paint.Blender = blender;
                            canvas.DrawRect(rect, paint);
                        }
                    }
                    else if (blend != null && blend != "normal")
                    {
                        // Overlay efekti: shader SİYAH zeminde ışık (ya da renk) üretir; motor onu girdinin ÜSTÜNE karışım moduyla bindirir.
                        // Kareler opak → Premul = düz renk, aşağıdaki formüller doğrudan 0–1 renk değerleri üzerinde geçerli (k = kare, ı = ışık):
                        //   add      (Plus)    : k + ı             → parlaklık toplanır, beyaza doyar: "patlama" hissi (flaş halkası, kıvılcım)
                        //   screen   (Screen)  : 1 − (1−k)(1−ı)    → asla 1'i aşmaz, yumuşak aydınlatır (ışık sızıntısı)
                        //   multiply (Multiply): k · ı             → yalnız karartır (gölge, renk filtresi); beyaz = etkisiz
                        // Siyah ışık (ı = 0) add/screen'de kareyi değiştirmez: uEnv = 0 → kare aynen kalır.
                        // Mix, boyanın alfası olur: ı yerine Mix·ı bindirilir (add: k + Mix·ı; screen/multiply: kare ile sonucun Mix karışımı).
                        canvas.DrawImage(image, 0, 0);
                        paint.BlendMode = blend == "add" ? SKBlendMode.Plus : blend == "screen" ? SKBlendMode.Screen : SKBlendMode.Multiply;
                        paint.Color = new SKColor(255, 255, 255, (byte)Math.Round(Math.Min(1f, Math.Max(0f, inst.Mix)) * 255f));
                        canvas.DrawRect(rect, paint);
                    }
                    else if (inst.Mix >= 1f)
                    {
                        paint.BlendMode = SKBlendMode.Src;
                        canvas.DrawRect(rect, paint);
                    }
                    else
                    {
                        // Önce girdiyi koy, üstüne efekt çıktısını Mix opaklığıyla bindir
                        canvas.DrawImage(image, 0, 0);
                        paint.BlendMode = SKBlendMode.SrcOver;
                        paint.Color = new SKColor(255, 255, 255, (byte)Math.Round(Math.Max(0f, inst.Mix) * 255f));
                        canvas.DrawRect(rect, paint);
                    }
                }
            }
        }

        private static void Copy(SKBitmap source, SKBitmap destination)
        {
            using (var canvas = new SKCanvas(destination))
            using (var paint = new SKPaint { BlendMode = SKBlendMode.Src })
            using (var image = SKImage.FromPixels(source.PeekPixels()))
            {
                canvas.DrawImage(image, 0, 0, paint);
            }
        }

        private static void Ensure(ref SKBitmap bmp, int w, int h)
        {
            if (bmp != null && bmp.Width == w && bmp.Height == h) return;
            if (bmp != null) bmp.Dispose();
            bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        }

        private static void CopyToBitmap(byte[] src, SKBitmap bmp)
        {
            int rowBytes = bmp.Width * 4;
            IntPtr dst = bmp.GetPixels();
            if (bmp.RowBytes == rowBytes)
            {
                Marshal.Copy(src, 0, dst, rowBytes * bmp.Height);
                return;
            }
            for (int y = 0; y < bmp.Height; y++)
                Marshal.Copy(src, y * rowBytes, dst + y * bmp.RowBytes, rowBytes);
        }

        private static void CopyFromBitmap(SKBitmap bmp, byte[] dst)
        {
            int rowBytes = bmp.Width * 4;
            IntPtr src = bmp.GetPixels();
            if (bmp.RowBytes == rowBytes)
            {
                Marshal.Copy(src, dst, 0, rowBytes * bmp.Height);
                return;
            }
            for (int y = 0; y < bmp.Height; y++)
                Marshal.Copy(src + y * bmp.RowBytes, dst, y * rowBytes, rowBytes);
        }

        /// <summary>Zincirin kendi yüzeylerini bırakır. Efektleri (CompiledEffect) bırakmaz; onlar sahibine aittir.</summary>
        public void Dispose()
        {
            if (_pingA != null) { _pingA.Dispose(); _pingA = null; }
            if (_pingB != null) { _pingB.Dispose(); _pingB = null; }
            if (_byteIn != null) { _byteIn.Dispose(); _byteIn = null; }
            if (_byteOut != null) { _byteOut.Dispose(); _byteOut = null; }
            if (_linear != null) { _linear.Dispose(); _linear = null; }
        }
    }
}
