using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using MyProject.Effects;
using SkiaSharp;

// BM hız denemesi: aynı SkSL efektleri 1080p'de CPU (raster) ve GPU (Skia OpenGL) ile.
static class Program
{
    static readonly string[] Codes = { "flash", "vignette", "shake", "rgbsplit", "filmgrain", "crt", "vhs", "lightleak", "sketch", "heathaze", "zoomblur", "motionblur" };
    const int W = 1920, H = 1080, Warm = 2, Runs = 8;
    static readonly StringBuilder Log = new StringBuilder();
    static void P(string s) { Log.AppendLine(s); }

    [STAThread]
    static int Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0] : "all";   // all | ecore
        string outFile = args.Length > 1 ? args[1] : "result.txt";
        try
        {
            if (mode == "ecore")
            {
                // Zayıf işlemci benzetimi: süreci son mantıksal işlemciye (i7-14650HX'te E-çekirdek) bağla
                Process.GetCurrentProcess().ProcessorAffinity = (IntPtr)(1L << (Environment.ProcessorCount - 1));
                System.Threading.Thread.Sleep(200);
            }
            var all = BuiltInEffects.LoadAll().ToDictionary(e => e.Code);
            var input = MakeInput();
            var fx = new List<Tuple<string, BuiltInEffect, CompiledEffect>>();
            foreach (var c in Codes)
            {
                var r = EffectCompiler.Compile(all[c].Sksl);
                if (!r.Success) { P("DERLENMEDİ " + c + ": " + r.RawError); continue; }
                fx.Add(Tuple.Create(c, all[c], r.Effect));
            }
            P("mod=" + mode + "  mantıksal işlemci=" + Environment.ProcessorCount + "  affinity=0x" + ((long)Process.GetCurrentProcess().ProcessorAffinity).ToString("X"));

            var cpuOut = new Dictionary<string, byte[]>();
            P("");
            P("== CPU (Skia raster, tek iş parçacığı) 1920x1080, ms/kare ortanca ==");
            using (var dst = new SKBitmap(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul)))
                foreach (var t in fx)
                {
                    var b = NewBuilder(t.Item3.Native, t.Item2.Descriptor);
                    var times = new List<double>();
                    for (int i = 0; i < Warm + Runs; i++)
                    {
                        var sw = Stopwatch.StartNew();
                        using (var img = SKImage.FromPixels(input.PeekPixels()))
                        using (var sh = img.ToShader())
                        {
                            b.Children["image"] = sh;
                            using (var shader = b.Build())
                            using (var canvas = new SKCanvas(dst))
                            using (var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Src })
                                canvas.DrawRect(0, 0, W, H, paint);
                            b.Children["image"] = null;
                        }
                        if (i >= Warm) times.Add(sw.Elapsed.TotalMilliseconds);
                    }
                    cpuOut[t.Item1] = dst.Bytes;
                    P(string.Format(CultureInfo.InvariantCulture, "{0,-11} {1,8:F1}", t.Item1, Median(times)));
                }

            if (mode == "all") Gpu(fx, input, cpuOut);
        }
        catch (Exception ex) { P("HATA: " + ex); }
        File.WriteAllText(outFile, Log.ToString(), new UTF8Encoding(false));
        return 0;
    }

    static void Gpu(List<Tuple<string, BuiltInEffect, CompiledEffect>> fx, SKBitmap input, Dictionary<string, byte[]> cpuOut)
    {
        using (var form = new Form { Width = 64, Height = 64, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-2000, -2000) })
        using (var gl = new OpenTK.GLControl(new OpenTK.Graphics.GraphicsMode(new OpenTK.Graphics.ColorFormat(8, 8, 8, 8), 24, 8)) { Dock = DockStyle.Fill })
        {
            form.Controls.Add(gl);
            form.Show();
            gl.MakeCurrent();
            string renderer = OpenTK.Graphics.OpenGL.GL.GetString(OpenTK.Graphics.OpenGL.StringName.Renderer);
            string version = OpenTK.Graphics.OpenGL.GL.GetString(OpenTK.Graphics.OpenGL.StringName.Version);
            P("");
            P("== GPU (Skia OpenGL) renderer: " + renderer + " | GL " + version + " ==");
            using (var iface = GRGlInterface.Create())
            using (var gr = GRContext.CreateGl(iface))
            {
                if (gr == null) { P("GRContext oluşturulamadı"); return; }
                var info = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul);
                using (var surface = SKSurface.Create(gr, false, info))
                {
                    var read = new byte[W * H * 4];
                    var h = GCHandle.Alloc(read, GCHandleType.Pinned);
                    P("efekt        yükle  çiz+bekle  indir   TOPLAM | CPU'ya göre fark: en büyük / ortalama / >2 olan %");
                    foreach (var t in fx)
                    {
                        var b = NewBuilder(t.Item3.Native, t.Item2.Descriptor);
                        var up = new List<double>(); var dr = new List<double>(); var dn = new List<double>(); var tot = new List<double>();
                        for (int i = 0; i < Warm + Runs; i++)
                        {
                            var sAll = Stopwatch.StartNew();
                            var s = Stopwatch.StartNew();
                            using (var raster = SKImage.FromPixels(input.PeekPixels()))
                            using (var tex = raster.ToTextureImage(gr))
                            {
                                gr.Flush(true, true);
                                double tUp = s.Elapsed.TotalMilliseconds; s.Restart();
                                using (var sh = tex.ToShader())
                                {
                                    b.Children["image"] = sh;
                                    using (var shader = b.Build())
                                    using (var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Src })
                                        surface.Canvas.DrawRect(0, 0, W, H, paint);
                                    b.Children["image"] = null;
                                }
                                gr.Flush(true, true);
                                double tDraw = s.Elapsed.TotalMilliseconds; s.Restart();
                                surface.ReadPixels(info, h.AddrOfPinnedObject(), info.RowBytes, 0, 0);
                                double tDown = s.Elapsed.TotalMilliseconds;
                                if (i >= Warm) { up.Add(tUp); dr.Add(tDraw); dn.Add(tDown); tot.Add(sAll.Elapsed.TotalMilliseconds); }
                            }
                        }
                        byte[] c = cpuOut[t.Item1];
                        int max = 0; long sum = 0, over = 0;
                        for (int k = 0; k < read.Length; k++)
                        {
                            if ((k & 3) == 3) continue;
                            int d = Math.Abs(read[k] - c[k]); sum += d; if (d > max) max = d; if (d > 2) over++;
                        }
                        double n = read.Length * 3 / 4.0;
                        P(string.Format(CultureInfo.InvariantCulture, "{0,-11} {1,6:F1} {2,9:F1} {3,7:F1} {4,8:F1} | {5,3} / {6:F2} / {7:F2}%",
                            t.Item1, Median(up), Median(dr), Median(dn), Median(tot), max, sum / n, over * 100.0 / n));
                    }
                    h.Free();
                }
            }
        }
    }

    static SKRuntimeShaderBuilder NewBuilder(SKRuntimeEffect fx, EffectDescriptor d)
    {
        // builder dispose EDİLMEZ (CLAUDE.md tuzağı: bağlı efekti yok eder)
        var b = new SKRuntimeShaderBuilder(fx);
        var u = new HashSet<string>(fx.Uniforms);
        Action<string, float> f = (name, v) => { if (u.Contains(name)) b.Uniforms[name] = v; };
        if (u.Contains("uResolution")) b.Uniforms["uResolution"] = new float[] { W, H };
        f("uTime", 0.15f); f("uDuration", 0.6f); f("uProgress", 0.25f); f("uEnv", 1f); f("uIntensity", 1f);
        f("uSeed", 7f); f("uFrame", 5f); f("uScale", H / 1080f);
        foreach (var p in d.Params)
        {
            if (!u.Contains(p.Name)) continue;
            if (p.Type == "color")
            {
                string hx = (p.DefaultColor ?? "#FFFFFF").TrimStart('#');
                b.Uniforms[p.Name] = new float[] { Convert.ToInt32(hx.Substring(0, 2), 16) / 255f, Convert.ToInt32(hx.Substring(2, 2), 16) / 255f, Convert.ToInt32(hx.Substring(4, 2), 16) / 255f };
            }
            else b.Uniforms[p.Name] = (float)(p.Unit == "px" ? p.Default * (H / 1080.0) : p.Default);
        }
        return b;
    }

    static SKBitmap MakeInput()
    {
        // Belirlenimli test karesi: renk geçişleri + ince desen (gerçek video gibi ayrıntılı)
        var bmp = new SKBitmap(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul));
        var px = new byte[W * H * 4];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = (y * W + x) * 4;
                px[i] = (byte)((x * 255) / W); px[i + 1] = (byte)((y * 255) / H); px[i + 2] = (byte)(((x ^ y) & 31) * 8); px[i + 3] = 255;
            }
        Marshal.Copy(px, 0, bmp.GetPixels(), px.Length);
        return bmp;
    }

    static double Median(List<double> v) { v.Sort(); return v[v.Count / 2]; }
}
