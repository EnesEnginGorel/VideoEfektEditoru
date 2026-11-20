using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MyProject.Effects;
using MyProject.Engine.Render;
using SkiaSharp;

namespace RenderSandbox
{
    /// <summary>
    /// G58: çok geçişli efektlerin (glow, lightrays, gaussblur) altın kareleri (CPU, 640x360, zarf tepesi) ve CPU ↔ GPU paritesi.
    /// Altın kareler tools\RenderSandbox\golden\g58_*.png (ilk koşuda üretilir, sonra bayt bayt karşılaştırılır).
    /// </summary>
    internal static partial class Program
    {
        private const int G58W = 640, G58H = 360;

        /// <summary>Altın sahne: koyu mavi gradyan, güneş (beyaz disk + sıcak çekirdek), ince beyaz çizgiler, %50 gri yama, küçük parlak noktalar.</summary>
        private static byte[] G58GoldenScene()
        {
            float k = G58H / 1080f;
            using (var bmp = new SKBitmap(new SKImageInfo(G58W, G58H, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                using (var c = new SKCanvas(bmp))
                {
                    using (var p = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, G58H), new[] { new SKColor(8, 12, 40), new SKColor(60, 30, 80) }, null, SKShaderTileMode.Clamp) })
                        c.DrawRect(0, 0, G58W, G58H, p);
                    using (var p = new SKPaint { Color = new SKColor(128, 128, 128), IsAntialias = false }) c.DrawRect(30, 200, 100, 100, p);
                    using (var p = new SKPaint { Color = SKColors.White, IsAntialias = true }) c.DrawCircle(G58W * 0.62f, G58H * 0.35f, 120f * k, p);
                    using (var p = new SKPaint { Color = new SKColor(255, 230, 180), IsAntialias = true }) c.DrawCircle(G58W * 0.62f, G58H * 0.35f, 60f * k, p);
                    using (var p = new SKPaint { Color = SKColors.White, StrokeWidth = 2f, IsAntialias = true }) { c.DrawLine(400, 220, 560, 330, p); c.DrawLine(250, 60, 250, 160, p); }
                    using (var p = new SKPaint { Color = SKColors.White, IsAntialias = true })
                        for (int i = 0; i < 6; i++) c.DrawCircle(170 + i * 28, 320, 3f, p);
                }
                var bytes = new byte[G58W * G58H * 4];
                System.Runtime.InteropServices.Marshal.Copy(bmp.GetPixels(), bytes, 0, bytes.Length);
                return bytes;
            }
        }

        private static readonly string[] G58GoldenCodes = { "glow", "lightrays", "gaussblur" };

        /// <summary>Varsayılan ayarlarla zarf tepesinde bir efekt çizer. gpu verilirse GPU'da.</summary>
        private static byte[] G58Render(string code, byte[] scene, GpuDevice gpu, out bool onGpu)
        {
            BuiltInEffect be = BuiltInEffects.LoadAll().First(e => e.Code == code);
            CompileResult cr = EffectCompiler.Compile(be.Sksl);
            if (!cr.Success) throw new InvalidOperationException(code + " derlenemedi: " + string.Join("; ", cr.Errors));
            onGpu = false;
            try
            {
                using (var chain = new EffectChain { Fps = 30 })
                {
                    if (gpu != null) chain.UseGpu(gpu);
                    chain.Items.Add(new EffectInstance { Effect = cr.Effect, Descriptor = be.Descriptor, Values = PresetValues.FromDefaults(be.Descriptor), StartSeconds = 0, Seed = 1234 });
                    var o = new byte[scene.Length];
                    chain.Render(scene, o, G58W, G58H, be.Descriptor.Meta.Envelope.AttackMs / 1000.0);
                    onGpu = gpu != null && chain.Gpu != null;
                    return o;
                }
            }
            finally { cr.Effect.Dispose(); }
        }

        private static void T_G58_MultiPass()
        {
            Section("G58) Çok geçişli efektler: altın kareler (CPU) + CPU ↔ GPU paritesi");
            byte[] scene = G58GoldenScene();
            var cpu = new Dictionary<string, byte[]>();
            foreach (string code in G58GoldenCodes)
            {
                bool g;
                byte[] a = G58Render(code, scene, null, out g);
                byte[] b = G58Render(code, scene, null, out g);
                Check("g58 " + code + ": iki CPU koşusu bayt bayt aynı (belirlenimli)", a.SequenceEqual(b));
                Check("bilerek-boz: g58 " + code + " çıktısı girdiden FARKLI (efekt gerçekten çizdi)", !a.SequenceEqual(scene));
                cpu[code] = a;
                G44Golden("g58_" + code, a, G58W, G58H);
            }
            {
                // bilerek-boz: altın kare karşılaştırıcısı bir pikseli bozulmuş kareyi yakalar
                byte[] bad = (byte[])cpu["glow"].Clone();
                bad[(G58H / 2 * G58W + G58W / 2) * 4 + 1] ^= 0x10;
                Check("bilerek-boz: g58 glow'da tek piksel bozulursa kare, bozulmamış kareden farklı sayılır", !bad.SequenceEqual(cpu["glow"]));
            }

            string reason;
            GpuDevice dev = GpuDevice.TryCreate(RenderBackend.Gpu, out reason);
            if (dev == null) { Skip("g58 CPU↔GPU parite", "GPU yok: " + reason); return; }
            try
            {
                foreach (string code in G58GoldenCodes)
                {
                    bool onGpu;
                    byte[] g;
                    try { g = G58Render(code, scene, dev, out onGpu); }
                    catch (GpuException ex) { Check("g58 " + code + ": GPU'da çizildi", false, ex.Message); continue; }
                    DiffStats d = Diff(cpu[code], g);
                    Check("g58 " + code + ": CPU ↔ GPU ortalama fark " + d.Mean.ToString("0.000", CultureInfo.InvariantCulture) + " ≤ 2/255 (en büyük " + d.Max + ", >2 %" + d.OverPct.ToString("0.00", CultureInfo.InvariantCulture) + "; GPU'da çizildi: " + (onGpu ? "evet" : "hayır") + ")",
                        onGpu && d.Mean <= 2.0);
                }
                // bilerek-boz: GPU çıktısı kasten bozulursa parite kapısı düşer
                bool og;
                byte[] gg = G58Render("glow", scene, dev, out og);
                for (int i = 0; i < gg.Length; i += 4) gg[i + 1] = (byte)Math.Min(255, gg[i + 1] + 12);
                Check("bilerek-boz: g58 glow GPU çıktısına +12 eklenirse parite kapısı (ortalama ≤ 2) DÜŞER", Diff(cpu["glow"], gg).Mean > 2.0);
            }
            finally { dev.Dispose(); }
        }
    }
}
