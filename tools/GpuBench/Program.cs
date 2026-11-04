using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace GpuBench
{
    /// <summary>
    /// G54 ölçüm konsolu (Sandbox DEĞİL, check.ps1'e girmez). `dotnet run --project tools\GpuBench -c Release -- [all|ecore]`
    ///   all   : Zincir A (1080p, 5 efekt) CPU ve GPU + GPU aşama dökümü + önizleme (480p, 2 klip + 2 efekt)
    ///   ecore : aynıları, süreç TEK E-çekirdeğine bağlı (zayıf işlemci benzetimi)
    /// Çıktı: stdout + %TEMP%\RenderSandbox\g54_bench_&lt;kip&gt;.txt (ilk satır GL_RENDERER). Ortanca, 2 ısınma + 10 koşu.
    /// </summary>
    internal static class Program
    {
        private const int W = 1920, H = 1080, Warm = 2, Runs = 10;
        private static readonly string[] ChainA = { "shake", "rgbsplit", "vignette", "lightleak", "filmgrain" };
        private static readonly StringBuilder Log = new StringBuilder();
        private static readonly IEffectSource Effects = new BuiltInEffectSource();
        private static string _dir;

        private static void P(string s) { Log.AppendLine(s); Console.WriteLine(s); }
        private static string F(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        private static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            MyProject.Video.PowerThrottling.DisableForCurrentProcess();
            string mode = args.Length > 0 ? args[0] : "all";
            if (mode != "all" && mode != "ecore") { Console.Error.WriteLine("kullanım: GpuBench [all|ecore]"); return 2; }
            _dir = Path.Combine(Path.GetTempPath(), "RenderSandbox");
            Directory.CreateDirectory(_dir);
            string outFile = Path.Combine(_dir, "g54_bench_" + mode + ".txt");

            GpuDevice dev = null;
            try
            {
                if (mode == "ecore")
                {
                    Process.GetCurrentProcess().ProcessorAffinity = (IntPtr)(1L << (Environment.ProcessorCount - 1));
                    System.Threading.Thread.Sleep(200);
                }
                string reason;
                dev = GpuDevice.TryCreate(RenderBackend.Gpu, out reason);
                P("GL_RENDERER: " + (dev != null ? dev.Renderer : "(yok: " + reason + ")"));
                if (dev != null) P("GL_VENDOR: " + dev.Vendor + " | GL_VERSION: " + dev.Version);
                P("kip=" + mode + "  mantıksal işlemci=" + Environment.ProcessorCount + "  affinity=0x" + ((long)Process.GetCurrentProcess().ProcessorAffinity).ToString("X")
                    + "  (paralel yükte mi: BM boş makinede yeniden ölçer; bu koşuda başka işlem çalışıyorsa sayılar kötümser)");

                ChainABench(dev);
                PreviewBench(dev);
            }
            catch (Exception ex) { P("HATA: " + ex); }
            finally { if (dev != null) dev.Dispose(); }
            File.WriteAllText(outFile, Log.ToString(), new UTF8Encoding(false));
            Console.WriteLine("-> " + outFile);
            return 0;
        }

        private static ProjectDocument MakeEffectDoc(IEnumerable<string> codes)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            foreach (string c in codes)
            {
                CommandResult r = s.Execute("addEffect", JObject.Parse("{\"effect\":\"" + c + "\",\"startMs\":0,\"envelope\":{\"attackMs\":100,\"holdMs\":2000,\"decayMs\":100,\"curve\":\"linear\"}}"));
                if (!r.Ok) throw new InvalidOperationException(c + ": " + string.Join("; ", r.Errors));
            }
            return s.Snapshot();
        }

        private static byte[] MakeInput(int w, int h)
        {
            // Belirlenimli test karesi: renk geçişleri + ince desen (gerçek video gibi ayrıntılı)
            var px = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    px[i] = (byte)((x * 255) / w); px[i + 1] = (byte)((y * 255) / h); px[i + 2] = (byte)(((x ^ y) & 31) * 8); px[i + 3] = 255;
                }
            return px;
        }

        private static double Median(List<double> v) { var c = v.OrderBy(x => x).ToList(); return c[c.Count / 2]; }

        private static void ChainABench(GpuDevice dev)
        {
            P("");
            P("== Zincir A: 1080p tek video karesi + 5 efekt (" + string.Join(", ", ChainA) + "), ms/kare ortanca (2 ısınma + " + Runs + " koşu) ==");
            ProjectDocument doc = MakeEffectDoc(ChainA);
            byte[] input = MakeInput(W, H);
            var output = new byte[input.Length];

            double cpu;
            using (var r = new Renderer(Effects, RenderBackend.Cpu))
            {
                r.Prepare(doc);
                var t = new List<double>();
                for (int i = 0; i < Warm + Runs; i++)
                {
                    var sw = Stopwatch.StartNew();
                    r.RenderFrame(input, output, W, H, 30);
                    if (i >= Warm) t.Add(sw.Elapsed.TotalMilliseconds);
                }
                cpu = Median(t);
            }
            P("CPU  toplam: " + F(cpu) + " ms   (" + F(1000.0 / cpu) + " kare/sn)");
            if (dev == null) { P("GPU  yok: ölçülemedi"); return; }

            using (var r = new Renderer(Effects, dev))
            {
                r.Prepare(doc);
                var tot = new List<double>();
                for (int i = 0; i < Warm + Runs; i++)
                {
                    var sw = Stopwatch.StartNew();
                    r.RenderFrame(input, output, W, H, 30);
                    if (i >= Warm) tot.Add(sw.Elapsed.TotalMilliseconds);
                }
                double total = Median(tot);
                P("GPU  toplam (yükle + 5 efekt + indir): " + F(total) + " ms   (" + F(1000.0 / total) + " kare/sn)   arka uç: " + r.BackendInfo);

                // Aşama dökümü: yükleme ve indirme ayrı ölçülür, zincir = toplam − yükleme − indirme (türetilmiş)
                var up = new List<double>(); var down = new List<double>();
                using (RenderTarget tin = dev.CreateTarget(W, H))
                using (RenderTarget tout = dev.CreateTarget(W, H))
                {
                    for (int i = 0; i < Warm + Runs; i++)
                    {
                        var sw = Stopwatch.StartNew();
                        tin.WriteBytes(input); dev.Flush();
                        double u = sw.Elapsed.TotalMilliseconds;
                        sw.Restart();
                        tout.ReadBytes(output);
                        double d = sw.Elapsed.TotalMilliseconds;
                        if (i >= Warm) { up.Add(u); down.Add(d); }
                    }
                }
                double mu = Median(up), md = Median(down);
                P("GPU  döküm: yükle " + F(mu) + " | zincir çizimi + flush (türetilmiş) " + F(Math.Max(0, total - mu - md)) + " | indir " + F(md) + " | toplam " + F(total));
                P(total <= (Environment.ProcessorCount > 0 && IsEcore() ? 45 : 33) ? "HEDEF ✅ (≤ " + (IsEcore() ? 45 : 33) + " ms)" : "HEDEF ❌ (> " + (IsEcore() ? 45 : 33) + " ms)");
            }
        }

        private static bool IsEcore() { return (long)Process.GetCurrentProcess().ProcessorAffinity == (1L << (Environment.ProcessorCount - 1)); }

        // ---------------------------------------------------------------- Önizleme: 480p, 2 video klibi (PiP) + 2 efekt

        private static void PreviewBench(GpuDevice dev)
        {
            P("");
            P("== Önizleme: 854x480 tuval, 2 video klibi (zemin + PiP) + 2 efekt (vignette, rgbsplit), kare başına render ms ortanca ==");
            MediaImporter.CacheDirectory = Path.Combine(_dir, "cache_bench");
            string src1 = Path.Combine(_dir, "bench_a.mp4"), src2 = Path.Combine(_dir, "bench_b.mp4");
            if (!File.Exists(src1)) Ffmpeg("-f lavfi -i \"testsrc2=size=1280x720:rate=30:duration=4\" -c:v libx264 -pix_fmt yuv420p \"" + src1 + "\"");
            if (!File.Exists(src2)) Ffmpeg("-f lavfi -i \"smptebars=size=1280x720:rate=30:duration=4\" -c:v libx264 -pix_fmt yuv420p \"" + src2 + "\"");
            ImportResult a = MediaImporter.Import(src1), b = MediaImporter.Import(src2);

            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"width\":1280,\"height\":720,\"background\":\"#000000\"}");
            string ma = Cmd(s, "addMedia", MediaJson(a)), mb = Cmd(s, "addMedia", MediaJson(b));
            Cmd(s, "addClip", "{\"media\":\"" + ma + "\",\"startMs\":0,\"inMs\":0,\"outMs\":3000}");
            string pip = Cmd(s, "addClip", "{\"media\":\"" + mb + "\",\"startMs\":0,\"inMs\":0,\"outMs\":3000}");
            Cmd(s, "setTransform", "{\"id\":\"" + pip + "\",\"scale\":0.4,\"x\":0.7,\"y\":0.3}");
            foreach (string e in new[] { "vignette", "rgbsplit" })
                Cmd(s, "addEffect", "{\"effect\":\"" + e + "\",\"startMs\":0,\"envelope\":{\"attackMs\":100,\"holdMs\":2800,\"decayMs\":100,\"curve\":\"linear\"}}");
            ProjectDocument doc = s.Snapshot();

            double cpu = PreviewRun(doc, null);
            P("CPU  önizleme render: " + F(cpu) + " ms/kare  (" + F(1000.0 / cpu) + " kare/sn kapasite)");
            if (dev == null) return;
            double gpu = PreviewRun(doc, dev);
            P("GPU  önizleme render (indirme dahil): " + F(gpu) + " ms/kare  (" + F(1000.0 / gpu) + " kare/sn kapasite)");
            var down = new List<double>();
            var buf = new byte[854 * 480 * 4];
            using (RenderTarget t = dev.CreateTarget(854, 480))
            {
                t.Clear(new SkiaSharp.SKColor(10, 20, 30));
                for (int i = 0; i < Warm + Runs; i++)
                {
                    dev.Flush();
                    var sw = Stopwatch.StartNew();
                    t.ReadBytes(buf);
                    if (i >= Warm) down.Add(sw.Elapsed.TotalMilliseconds);
                }
            }
            P("GPU  854x480 indirme tek başına: " + F(Median(down)) + " ms  (doğrudan-ekran gerekir mi: > 4 ms ise BM ayrı görev açar → " + (Median(down) > 4 ? "EVET" : "hayır") + ")");
            P("hedef: önizleme ≥ 30 kare/sn: " + (1000.0 / gpu >= 30 ? "✅" : "❌"));
        }

        private static double PreviewRun(ProjectDocument doc, GpuDevice dev)
        {
            using (var c = dev != null ? new Compositor(Effects, dev) : new Compositor(Effects))
            {
                RenderPrepareResult prep = c.Prepare(doc, 854, 480);
                if (!prep.Ok) throw new InvalidOperationException(string.Join("; ", prep.Errors));
                var buf = new byte[854 * 480 * 4];
                var t = new List<double>();
                for (int f = 0; f < 60; f++)
                {
                    var sw = Stopwatch.StartNew();
                    c.RenderFrame(buf, f);
                    if (f >= 10) t.Add(sw.Elapsed.TotalMilliseconds);
                }
                if (c.ReadErrors.Count > 0) throw new InvalidOperationException(string.Join("; ", c.ReadErrors));
                if (dev != null && !c.IsGpu) P("   UYARI: önizleme ölçümü sırasında GPU'dan düştü: " + c.BackendInfo);
                return Median(t);
            }
        }

        private static string MediaJson(ImportResult r)
        {
            VideoInfo i = r.WorkingInfo;
            return new JObject
            {
                ["path"] = r.WorkingCopyPath, ["kind"] = "video", ["durationMs"] = (long)Math.Round(i.Duration.TotalMilliseconds),
                ["width"] = i.DisplayWidth, ["height"] = i.DisplayHeight
            }.ToString();
        }

        private static string Cmd(EditorSession s, string name, string argsJson)
        {
            CommandResult r = s.Execute(name, JObject.Parse(argsJson));
            if (!r.Ok) throw new InvalidOperationException(name + " " + argsJson + " -> " + string.Join("; ", r.Errors));
            return r.CreatedIds.FirstOrDefault();
        }

        private static void Ffmpeg(string args)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfmpegPath, "-v error -y " + args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            using (Process p = Process.Start(psi))
            {
                p.ErrorDataReceived += (s, e) => { };
                p.BeginErrorReadLine();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException("ffmpeg başarısız (" + p.ExitCode + ")");
            }
        }
    }
}
