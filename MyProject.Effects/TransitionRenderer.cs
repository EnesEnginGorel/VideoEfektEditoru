using System;
using System.Collections.Generic;
using SkiaSharp;

namespace MyProject.Effects
{
    /// <summary>
    /// G53: çizime hazır bir geçiş (efektin kardeşi): derlenmiş shader + tanım + parametre değerleri + tohum.
    /// Efekttekinin aksine zarf ve zincir yoktur; geçişin tek girdisi ilerlemedir (0 → çıkan klip, 1 → giren klip).
    /// </summary>
    public sealed class TransitionInstance
    {
        public CompiledEffect Effect { get; set; }
        public EffectDescriptor Descriptor { get; set; }
        public PresetValues Values { get; set; }
        /// <summary>uSeed (parçalı geçişlerde: cam kırılması, boya, glitch dilimleri).</summary>
        public int Seed { get; set; }
    }

    /// <summary>
    /// G53: iki yüzeyi (from, to) geçiş shader'ıyla tek yüzeye karıştırır. CPU ve GPU AYNI koddur (yalnız hedefe çizim RenderTarget'ın içindedir).
    ///
    /// Sınır kuralı (seçimimiz): ilerleme 0 ya da altındaysa çıktı = from'un KOPYASI, 1 ya da üstündeyse = to'nun kopyası;
    /// shader bu iki uçta HİÇ çalışmaz. Böylece "uProgress 0 → çıktı from ile bayt bayt aynı" shader'ın kendi hesabına (yuvarlama, kenar yumuşatma) bağlı kalmaz,
    /// ve geçişin başında/sonunda ek maliyet yoktur. İlerlemeye eğriyi (inOutCubic gibi) çağıran (Engine) uygular; buraya hazır ilerleme gelir.
    ///
    /// Yalnız tek (render) iş parçacığından kullanılır. Skia nesneleri sahibine aittir: bu sınıf yalnız kare başına Build() çıktısını bırakır.
    /// </summary>
    public sealed class TransitionRenderer : IDisposable
    {
        private static readonly SKColor Sentinel = new SKColor(255, 0, 255, 255);
        // GPU'da shader ilk kullanımda sınanır (derlenmediyse Skia çizimi SESSİZCE atlar → sessiz bozuk kare olmasın)
        private readonly HashSet<CompiledEffect> _gpuVerified = new HashSet<CompiledEffect>();

        /// <summary>
        /// from + to → destination. progress 0..1 (eğri uygulanmış). localSeconds: geçişin başından geçen süre; durationSeconds: toplam süre; fps: uFrame için.
        /// Üç yüzey de aynı boyutta ve BİRBİRİNDEN FARKLI olmalı.
        /// </summary>
        public void Render(TransitionInstance t, RenderTarget from, RenderTarget to, RenderTarget destination,
            double progress, double localSeconds, double durationSeconds, double fps)
        {
            if (t == null) throw new ArgumentNullException("t");
            if (from == null) throw new ArgumentNullException("from");
            if (to == null) throw new ArgumentNullException("to");
            if (destination == null) throw new ArgumentNullException("destination");
            if (ReferenceEquals(from, to) || ReferenceEquals(from, destination) || ReferenceEquals(to, destination))
                throw new ArgumentException("from, to ve destination üç ayrı yüzey olmalı.");
            int w = destination.Width, h = destination.Height;
            if (from.Width != w || from.Height != h || to.Width != w || to.Height != h)
                throw new ArgumentException("from (" + from.Width + "x" + from.Height + "), to (" + to.Width + "x" + to.Height + ") ve destination (" + w + "x" + h + ") aynı boyutta olmalı.");

            if (progress <= 0.0) { Copy(from, destination); return; }
            if (progress >= 1.0) { Copy(to, destination); return; }

            CompiledEffect fx = t.Effect;
            float scale = h / 1080f;   // @unit px parametreleri 1080p pikselidir
            fx.SetFloats("uResolution", new float[] { w, h });
            fx.SetFloat("uProgress", (float)progress);
            fx.SetFloat("uTime", (float)localSeconds);
            fx.SetFloat("uDuration", (float)durationSeconds);
            fx.SetFloat("uSeed", t.Seed);
            fx.SetFloat("uFrame", (float)Math.Floor(localSeconds * fps + 0.5));
            fx.SetFloat("uScale", scale);

            foreach (EffectParam p in t.Descriptor.Params)
            {
                if (p.Type == "color")
                {
                    string hex;
                    if (!t.Values.Colors.TryGetValue(p.Name, out hex)) hex = p.DefaultColor;
                    fx.SetFloats(p.Name, TextHelp.HexToRgb01(hex));
                }
                else
                {
                    float v;
                    if (!t.Values.Floats.TryGetValue(p.Name, out v)) v = (float)p.Default;
                    v = (float)p.Quantize(v);
                    if (p.Unit == "px") v *= scale;
                    fx.SetFloat(p.Name, v);
                }
            }

            using (SKImage fromImage = from.Snapshot())
            using (SKImage toImage = to.Snapshot())
            {
                fx.SetNamedImage("from", fromImage);
                fx.SetNamedImage("to", toImage);
                using (SKShader shader = fx.Build())
                {
                    if (destination.IsGpu && _gpuVerified.Add(fx)) Probe(shader, destination);
                    using (var scope = destination.Draw())
                    using (var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Src })
                        scope.Canvas.DrawRect(0, 0, w, h, paint);
                }
            }
        }

        /// <summary>Düz kopya (Src: karışım hesabı yok, bayt bayt aynı).</summary>
        public static void Copy(RenderTarget source, RenderTarget destination)
        {
            using (var scope = destination.Draw())
            using (var paint = new SKPaint { BlendMode = SKBlendMode.Src })
            using (SKImage image = source.Snapshot())
                scope.Canvas.DrawImage(image, 0, 0, paint);
        }

        private static void Probe(SKShader shader, RenderTarget like)
        {
            using (RenderTarget probe = like.CreateSibling(4, 4))
            {
                probe.Clear(Sentinel);
                using (var scope = probe.Draw())
                using (var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Src })
                    scope.Canvas.DrawRect(0, 0, 4, 4, paint);
                var px = new byte[4 * 4 * 4];
                probe.ReadBytes(px);
                bool untouched = true;
                for (int i = 0; i < px.Length; i += 4)
                    if (px[i] != Sentinel.Blue || px[i + 1] != Sentinel.Green || px[i + 2] != Sentinel.Red || px[i + 3] != 255) { untouched = false; break; }
                if (untouched) throw new GpuException("Geçiş GPU'da çizilemedi (shader GPU'da derlenmemiş olabilir).");
            }
        }

        public void Dispose()
        {
            _gpuVerified.Clear();
        }
    }
}
