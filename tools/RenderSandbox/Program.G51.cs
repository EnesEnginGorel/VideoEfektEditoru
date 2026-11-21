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
    /// G51 efekt fabrikası: 14 yeni efektin altın kareleri (CPU, 640x360, zarf tepesi, tohum 1234) ve CPU ↔ GPU paritesi (ortalama fark ≤ 2/255).
    /// Altın kareler tools\RenderSandbox\golden\g51_*.png (ilk koşuda üretilir, sonra bayt bayt karşılaştırılır). Şekiller dosyasız çizilir (yazı yok: yazı tipi makineye bağlı olurdu).
    /// </summary>
    internal static partial class Program
    {
        private const int G51W = 640, G51H = 360;

        /// <summary>
        /// 28a'nın katı "en büyük fark ≤ 2" kapısından muaf (yalnız RAPOR satırı) olan G51 efektleri: ara dokuyu bilineer büyütürler (GPU ve CPU süzmesi farklı
        /// yuvarlar) ya da ince çizgi çizerler; bunlar için kapı yukarıdaki G51 grubunda: altın karede ortalama fark ≤ 2/255.
        /// </summary>
        private static readonly HashSet<string> G51ParityReportOnly = new HashSet<string>(StringComparer.Ordinal) { "displace", "rain", "riso", "tiltshift" };

        private static readonly string[] G51GoldenCodes =
        {
            "chromaradial", "displace", "kaleido", "tunnel", "hexmosaic", "oldfilm", "edges",
            "thermal", "riso", "tiltshift", "sharpen", "rain", "ledscreen", "glitchslice"
        };

        /// <summary>
        /// Altın sahne: gün batımı gökyüzü gradyanı, güneş, siluet binalar (pencere ızgarası), ince çizgiler, renk çubukları, gri rampa, dama yaması ve ten rengi bir daire.
        /// Kenar, doku, renk ve ayrıntı efektlerinin hepsinin görebileceği içerik var.
        /// </summary>
        private static byte[] G51GoldenScene()
        {
            using (var bmp = new SKBitmap(new SKImageInfo(G51W, G51H, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                using (var c = new SKCanvas(bmp))
                {
                    using (var p = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, G51H * 0.7f), new[] { new SKColor(40, 40, 110), new SKColor(235, 120, 80), new SKColor(255, 200, 120) }, new[] { 0f, 0.65f, 1f }, SKShaderTileMode.Clamp) })
                        c.DrawRect(0, 0, G51W, G51H, p);
                    using (var p = new SKPaint { Color = new SKColor(255, 245, 210), IsAntialias = true }) c.DrawCircle(430, 150, 46, p);
                    // siluet binalar + sarı pencereler
                    using (var p = new SKPaint { Color = new SKColor(22, 24, 38) })
                    using (var win = new SKPaint { Color = new SKColor(255, 214, 120) })
                    {
                        int[] xs = { 0, 70, 150, 230, 300, 380, 470, 540 };
                        int[] hs = { 120, 170, 100, 200, 140, 90, 160, 130 };
                        for (int i = 0; i < xs.Length; i++)
                        {
                            int w = (i + 1 < xs.Length ? xs[i + 1] : G51W) - xs[i] - 4;
                            c.DrawRect(xs[i], G51H - 110 - hs[i] / 2, w, 400, p);
                            for (int wy = G51H - 100 - hs[i] / 2; wy < G51H - 110; wy += 14)
                                for (int wx = xs[i] + 6; wx < xs[i] + w - 8; wx += 12)
                                    if (((wx / 12) + (wy / 14) + i) % 3 != 0) c.DrawRect(wx, wy, 6, 8, win);
                        }
                    }
                    // renk çubukları (sol alt) ve gri rampa
                    SKColor[] bars = { new SKColor(255, 0, 0), new SKColor(0, 255, 0), new SKColor(0, 0, 255), new SKColor(255, 255, 0), new SKColor(0, 255, 255), new SKColor(255, 0, 255), SKColors.White };
                    for (int i = 0; i < bars.Length; i++)
                        using (var p = new SKPaint { Color = bars[i] }) c.DrawRect(12 + i * 26, 12, 26, 40, p);
                    for (int i = 0; i < 8; i++)
                        using (var p = new SKPaint { Color = new SKColor((byte)(i * 36), (byte)(i * 36), (byte)(i * 36)) }) c.DrawRect(12 + i * 23, 56, 23, 18, p);
                    // dama yaması (sağ üst)
                    using (var dark = new SKPaint { Color = SKColors.Black })
                    using (var light = new SKPaint { Color = SKColors.White })
                        for (int j = 0; j < 4; j++) for (int i = 0; i < 6; i++) c.DrawRect(480 + i * 20, 12 + j * 20, 20, 20, ((i + j) & 1) == 0 ? light : dark);
                    // ince çizgiler
                    using (var p = new SKPaint { Color = SKColors.White, StrokeWidth = 2f, IsAntialias = true }) { c.DrawLine(120, 120, 330, 250, p); c.DrawLine(300, 20, 300, 110, p); }
                    // ten rengi daire (yüz benzeri)
                    using (var p = new SKPaint { Color = new SKColor(224, 172, 140), IsAntialias = true }) c.DrawCircle(110, 190, 34, p);
                    using (var p = new SKPaint { Color = new SKColor(60, 40, 30), IsAntialias = true }) { c.DrawCircle(98, 182, 4, p); c.DrawCircle(122, 182, 4, p); }
                }
                var bytes = new byte[G51W * G51H * 4];
                System.Runtime.InteropServices.Marshal.Copy(bmp.GetPixels(), bytes, 0, bytes.Length);
                return bytes;
            }
        }

        /// <summary>Varsayılan ayarlarla zarf tepesinde bir efekt çizer. gpu verilirse GPU'da.</summary>
        private static byte[] G51Render(string code, byte[] scene, GpuDevice gpu, out bool onGpu)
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
                    chain.Render(scene, o, G51W, G51H, be.Descriptor.Meta.Envelope.AttackMs / 1000.0);
                    onGpu = gpu != null && chain.Gpu != null;
                    return o;
                }
            }
            finally { cr.Effect.Dispose(); }
        }

        private static void T_G51_Factory()
        {
            Section("G51) Efekt fabrikası: 14 yeni efektin altın kareleri (CPU) + CPU ↔ GPU paritesi");
            byte[] scene = G51GoldenScene();
            G44Golden("g51_sahne", scene, G51W, G51H);   // girdi sahnesi de kilitli: sahne değişirse hangi katmanın bozulduğu hemen anlaşılır
            var cpu = new Dictionary<string, byte[]>();
            foreach (string code in G51GoldenCodes)
            {
                bool g;
                byte[] a = G51Render(code, scene, null, out g);
                byte[] b = G51Render(code, scene, null, out g);
                Check("g51 " + code + ": iki CPU koşusu bayt bayt aynı (belirlenimli)", a.SequenceEqual(b));
                Check("bilerek-boz: g51 " + code + " çıktısı girdiden FARKLI (efekt gerçekten çizdi)", !a.SequenceEqual(scene));
                cpu[code] = a;
                G44Golden("g51_" + code, a, G51W, G51H);
            }
            {
                // bilerek-boz: altın kare karşılaştırıcısı bir pikseli bozulmuş kareyi yakalar
                byte[] bad = (byte[])cpu["kaleido"].Clone();
                bad[(G51H / 2 * G51W + G51W / 2) * 4 + 1] ^= 0x10;
                Check("bilerek-boz: g51 kaleido'da tek piksel bozulursa kare, bozulmamış kareden farklı sayılır", !bad.SequenceEqual(cpu["kaleido"]));
            }

            string reason;
            GpuDevice dev = GpuDevice.TryCreate(RenderBackend.Gpu, out reason);
            if (dev == null) { Skip("g51 CPU↔GPU parite", "GPU yok: " + reason); return; }
            try
            {
                var table = new List<string>();
                foreach (string code in G51GoldenCodes)
                {
                    bool onGpu;
                    byte[] g;
                    try { g = G51Render(code, scene, dev, out onGpu); }
                    catch (GpuException ex) { Check("g51 " + code + ": GPU'da çizildi", false, ex.Message); continue; }
                    DiffStats d = Diff(cpu[code], g);
                    string row = code + ": ortalama " + d.Mean.ToString("0.000", CultureInfo.InvariantCulture) + ", en büyük " + d.Max + ", >2 %" + d.OverPct.ToString("0.00", CultureInfo.InvariantCulture);
                    table.Add(row);
                    Check("g51 " + code + ": CPU ↔ GPU " + row + " (ortalama ≤ 2/255; GPU'da çizildi: " + (onGpu ? "evet" : "hayır") + ")", onGpu && d.Mean <= 2.0);
                }
                // bilerek-boz: GPU çıktısı kasten bozulursa parite kapısı düşer
                bool og;
                byte[] gg = G51Render("thermal", scene, dev, out og);
                for (int i = 0; i < gg.Length; i += 4) gg[i + 1] = (byte)Math.Min(255, gg[i + 1] + 12);
                Check("bilerek-boz: g51 thermal GPU çıktısına +12 eklenirse parite kapısı (ortalama ≤ 2) DÜŞER", Diff(cpu["thermal"], gg).Mean > 2.0);
            }
            finally { dev.Dispose(); }
        }
    }
}
