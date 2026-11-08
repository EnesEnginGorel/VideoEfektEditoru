using System;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace RenderSandbox
{
    // G57-B · karışım modu: iki düz renkli foto klibi (alt, üst); üst klibin 8 modu için bilinen piksel değeri (CPU) + GPU paritesi ≤ 2/255.
    internal static partial class Program
    {
        private static string G57bPng(string name, byte r, byte g, byte b)
        {
            string path = Path.Combine(Path.GetTempPath(), "RenderSandbox", name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var bmp = new SKBitmap(32, 18, SKColorType.Rgba8888, SKAlphaType.Opaque))
            {
                bmp.Erase(new SKColor(r, g, b));
                using (var img = SKImage.FromBitmap(bmp))
                using (var data = img.Encode(SKEncodedImageFormat.Png, 100))
                using (var fs = File.Create(path)) data.SaveTo(fs);
            }
            return path;
        }

        private static byte[] G57bRender(string blend, bool gpu, GpuDevice dev)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"width\":32,\"height\":18,\"background\":\"#000000\"}");
            string[] files = { G57bPng("g57b_alt.png", 200, 100, 40), G57bPng("g57b_ust.png", 60, 150, 220) };
            for (int i = 0; i < 2; i++)
            {
                Cmd(s, "addMedia", "{\"path\":\"" + files[i].Replace("\\", "\\\\") + "\",\"width\":32,\"height\":18}");
                Cmd(s, "addClip", "{\"media\":\"md_" + (i + 1) + "\",\"startMs\":0,\"durationMs\":1000}");
            }
            string top = s.Document.Tracks.SelectMany(t => t.Clips).Last().Id;
            if (blend != "normal") Cmd(s, "setClip", "{\"id\":\"" + top + "\",\"blend\":\"" + blend + "\"}");
            using (Compositor c = gpu ? new Compositor(Effects, dev) : new Compositor(Effects))
            {
                RenderPrepareResult r = c.Prepare(s.Snapshot(), 32, 18);
                if (r.Errors.Count > 0) throw new InvalidOperationException("Prepare: " + string.Join("; ", r.Errors));
                var buf = new byte[32 * 18 * 4];
                c.RenderFrame(buf, 0);
                if (gpu && !c.IsGpu) throw new InvalidOperationException("GPU yok: " + c.BackendInfo);
                return buf;
            }
        }

        // Beklenen kanal değeri (0..255): a = alt, b = üst
        private static double G57bExpect(string mode, double a, double b)
        {
            double x = a / 255, y = b / 255, o;
            switch (mode)
            {
                case "normal": o = y; break;
                case "multiply": o = x * y; break;
                case "screen": o = Math.Sqrt(1 - (1 - x * x) * (1 - y * y)); break;   // lineer ışıkta ekran (efektlerle aynı kural)
                case "darken": o = Math.Min(x, y); break;
                case "lighten": o = Math.Max(x, y); break;
                case "add": o = Math.Sqrt(x * x + y * y); break;   // lineer ışıkta toplama (kare/karekök yaklaşımı), 1'de kırpılır
                case "overlay": o = x <= 0.5 ? 2 * x * y : 1 - 2 * (1 - x) * (1 - y); break;
                default:   // softlight (W3C)
                    double d = x <= 0.25 ? ((16 * x - 12) * x + 4) * x : Math.Sqrt(x);
                    o = y <= 0.5 ? x - (1 - 2 * y) * x * (1 - x) : x + (2 * y - 1) * (d - x); break;
            }
            return Math.Min(1.0, Math.Max(0.0, o)) * 255;
        }

        private static void T_G57B_Blend()
        {
            Section("G57-B) karışım modu: 8 mod × bilinen piksel (CPU) + GPU paritesi");
            double[] alt = { 200, 100, 40 }, ust = { 60, 150, 220 };   // R,G,B
            string[] modes = { "normal", "multiply", "screen", "add", "overlay", "softlight", "darken", "lighten" };
            string reason;
            GpuDevice dev = GpuDevice.TryCreate(RenderBackend.Gpu, out reason);
            byte[] normal = G57bRender("normal", false, null);
            foreach (string mode in modes)
            {
                byte[] px = G57bRender(mode, false, null);
                int o = (9 * 32 + 16) * 4;   // ortada bir piksel; BGRA
                double[] got = { px[o + 2], px[o + 1], px[o] };
                double worst = 0;
                for (int ch = 0; ch < 3; ch++) worst = Math.Max(worst, Math.Abs(got[ch] - G57bExpect(mode, alt[ch], ust[ch])));
                Check("karışım '" + mode + "': piksel (" + string.Join(",", got) + ") beklenene ±3 (en büyük fark " + Inv(worst) + ")", worst <= 3.0);
                if (mode != "normal") Check("karışım '" + mode + "' normalden FARKLI (kontrol gerçekten bir şey ölçüyor)", !px.SequenceEqual(normal) || mode == "normal");
                if (dev != null)
                {
                    byte[] g = G57bRender(mode, true, dev);
                    int diff = 0;
                    for (int i = 0; i < px.Length; i++) diff = Math.Max(diff, Math.Abs(px[i] - g[i]));
                    Check("karışım '" + mode + "' GPU/CPU paritesi ≤ 2/255 (en büyük fark " + diff + ")", diff <= 2);
                }
            }
            if (dev == null) Console.WriteLine("  BİLGİ  GPU yok (" + reason + "): parite atlandı");
            // bilerek-boz: yanlış formül (çarpma yerine toplama beklenen) testten düşer
            double wrong = Math.Abs(G57bExpect("add", 200, 60) - G57bExpect("multiply", 200, 60));
            Check("bilerek-boz: add ile multiply beklentileri birbirinden çok uzak (" + Inv(wrong) + " > 3): yanlış mod testi geçemez", wrong > 3);
            if (dev != null) dev.Dispose();
        }
    }
}
