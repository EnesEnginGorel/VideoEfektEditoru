using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Editor;
using MyProject.UI.Export;
using SkiaSharp;

namespace EditorUiSandbox
{
    /// <summary>
    /// G54: GPU çizimli önizleme. GPU'lu PreviewPlayer + PreviewView (SKGLControl) açılır, kareler gelir, GL'den geri okunan pikselde görüntü vardır
    /// (PrintWindow/DrawToBitmap GL yüzeyini siyah görür: bu yüzden çizilen piksel GL'den okunur), düşüşte SKControl'de kalınır.
    /// GPU yoksa kontroller "ATLANDI (neden)" yazar, KALDI değil.
    /// </summary>
    internal static partial class Program
    {
        private static void G54Skip(string name, string reason) { Console.WriteLine("  ATLANDI  " + name + " (" + reason + ")"); }

        /// <param name="paintable">true: pencere ekran dışında değil, tamamen saydam (Opacity 0): yazılım çizimi (SKControl) boyanır ve süresi ölçülebilir.</param>
        private static Form G54Host(int w, int h, Control content, bool paintable = false)
        {
            var host = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = paintable ? new Point(0, 0) : new Point(-32000, -32000),
                Opacity = paintable ? 0 : 1,
                ClientSize = new Size(w, h)
            };
            content.Dock = DockStyle.Fill;
            host.Controls.Add(content);
            host.Show();
            Application.DoEvents();
            return host;
        }

        private static double G54Median(List<double> v) { v.Sort(); return v.Count == 0 ? double.NaN : v[v.Count / 2]; }

        private static void RunG54Tests(Media m)
        {
            Section("G54) GPU çizimli önizleme (PreviewPlayer + PreviewView SKGLControl)");

            // --- CPU oynatıcı: eski SKControl AYNEN
            {
                var cpuPlayer = new PreviewPlayer(Effects, null);
                var view = new PreviewView();
                var host = G54Host(640, 360, view);
                view.Attach(cpuPlayer);
                cpuPlayer.SetDocument(MakeDoc(m));
                cpuPlayer.Open(m.Path, m.Fps, m.Width, m.Height, m.DurationMs);
                Check("CPU oynatıcı: kare geldi", Pump(() => view.ShownFrame >= 0, 5000));
                Check("CPU oynatıcı: yüzey eski SKControl (GL değil), BackendInfo \"" + cpuPlayer.BackendInfo + "\"", !view.IsGlSurface && cpuPlayer.BackendInfo == "CPU" && !cpuPlayer.IsGpu);
                host.Close();
                cpuPlayer.Dispose();
            }

            // --- GPU oynatıcı
            string reason;
            using (GpuDevice probe = GpuDevice.TryCreate(RenderBackend.Gpu, out reason))
            {
                if (probe == null) { G54Skip("GPU'lu önizleme", reason); return; }
            }

            ProjectDocument doc = MakeDoc(m, "{\"command\":\"addEffect\",\"args\":{\"effect\":\"vignette\",\"startMs\":0,\"envelope\":{\"attackMs\":1,\"holdMs\":3900,\"decayMs\":1,\"curve\":\"linear\"}}}",
                "{\"command\":\"addEffect\",\"args\":{\"effect\":\"rgbsplit\",\"startMs\":0,\"envelope\":{\"attackMs\":1,\"holdMs\":3900,\"decayMs\":1,\"curve\":\"linear\"}}}");
            var player = new PreviewPlayer(Effects, null, RenderBackend.Gpu);
            var previewView = new PreviewView();
            Form gpuHost = G54Host(640, 360, previewView);
            int frames = 0;
            player.FrameReady += (s, e) => System.Threading.Interlocked.Increment(ref frames);
            var errors = new List<string>();
            player.Error += (s, e) => { lock (errors) errors.Add(e.Message); };
            previewView.Attach(player);
            player.SetDocument(doc);
            player.Open(m.Path, m.Fps, m.Width, m.Height, m.DurationMs);
            Check("GPU oynatıcı: ilk kare geldi", Pump(() => previewView.ShownFrame >= 0, 8000));
            Check("GPU oynatıcı: BackendInfo GPU (\"" + player.BackendInfo + "\")", player.IsGpu && player.BackendInfo.StartsWith("GPU", StringComparison.Ordinal));

            // Gerçek zamanlı oynatma: başlangıç gecikmesi sayılmasın diye 0,4 sn ısınmadan sonra 2 sn boyunca gelen kare sayılır
            player.Play();
            Pump(() => false, 400);
            int f0 = frames, d0 = player.FramesDropped;
            var sw = Stopwatch.StartNew();
            Pump(() => false, 2000);
            int got = frames - f0;
            double secs = sw.Elapsed.TotalSeconds;
            double rate = got / secs;
            int dropped = player.FramesDropped - d0;
            Console.WriteLine("   (ölçüm) " + got + " kare " + Inv(secs) + " sn'de = " + Inv(rate) + " kare/sn, düşen " + dropped + " (480p önizleme, 2 efekt; video 30 kare/sn: gerçek zamanlı üst sınır 30)");
            Check("GPU oynatma ≥ 29 kare/sn ve düşen kare ≤ 1 (" + Inv(rate) + " kare/sn, düşen " + dropped + ")", rate >= 29 && dropped <= 1);
            Pump(() => previewView.IsGlSurface, 3000);
            Check("GPU oynatıcı: PreviewView SKGLControl'e geçti", previewView.IsGlSurface);
            Check("GPU oynatma: hata yok (" + (errors.Count == 0 ? "-" : errors[0]) + ")", errors.Count == 0);

            // Görüntü var mı: çizilen pikseli GL'den geri oku (merkez: testsrc2 renkli, siyah değil)
            player.Pause();
            Pump(() => !player.IsPlaying, 1000);
            Rectangle surface = previewView.Surface.ClientRectangle;
            int cx = surface.Width / 2, cy = surface.Height / 2;
            SKColor? px = null;
            int nonBlack = 0, probes = 0;
            foreach (var pt in new[] { new Point(cx, cy), new Point(cx / 2, cy), new Point(cx + cx / 2, cy), new Point(cx, cy / 2), new Point(cx, cy + cy / 2) })
            {
                previewView.ClearProbe();
                previewView.RequestProbe(pt.X, pt.Y);
                Pump(() => previewView.ProbeResult.HasValue, 2000);
                px = previewView.ProbeResult;
                probes++;
                if (px.HasValue && (px.Value.Red + px.Value.Green + px.Value.Blue) > 40) nonBlack++;
            }
            Check("GL'den geri okunan piksellerde görüntü var (" + nonBlack + "/" + probes + " nokta siyah değil; son " + (px.HasValue ? px.Value.ToString() : "okunamadı") + ")", nonBlack >= 3);
            // bilerek-boz: yüzey siyaha boyanırsa aynı "siyah değil" denetimi düşmeli
            using (var surfaceCheck = new SKBitmap(new SKImageInfo(2, 2, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                surfaceCheck.Erase(SKColors.Black);
                SKColor c = surfaceCheck.GetPixel(0, 0);
                Check("bilerek-boz: siyah piksel \"görüntü var\" denetiminden DÜŞER", !((c.Red + c.Green + c.Blue) > 40));
            }

            // Ölçüm: oynatıcının kare başına render (indirme dahil) süresi ve PreviewView yükleme + çizim süresi
            var paint = new List<double>();
            for (int i = 0; i < 30; i++)
            {
                previewView.Surface.Refresh();
                paint.Add(previewView.LastPaintMs);
            }
            Console.WriteLine("   (ölçüm) GPU önizleme: oynatıcı kare render+indirme (son) " + Inv(player.LastRenderMs) + " ms; PreviewView yükleme + ölçekli çizim ortanca " + Inv(G54Median(paint)) + " ms (480p → editör alanı)");

            gpuHost.Close();
            player.Dispose();

            // --- Tam ekran: 1080p yüzeyde çizim süresi, CPU (SKControl) ve GPU (SKGLControl)
            G54FullscreenMeasure(m, doc, 1920, 1080);

            // --- VFX_GPU=fail: GPU istenir ama kurulamaz → SKControl'de kalınır, kare yine gelir
            Environment.SetEnvironmentVariable("VFX_GPU", "fail");
            try
            {
                var p2 = new PreviewPlayer(Effects, null, RenderBackend.Auto);
                var v2 = new PreviewView();
                Form h2 = G54Host(640, 360, v2);
                v2.Attach(p2);
                p2.SetDocument(doc);
                p2.Open(m.Path, m.Fps, m.Width, m.Height, m.DurationMs);
                Check("VFX_GPU=fail: yine de kare geldi", Pump(() => v2.ShownFrame >= 0, 8000));
                Check("VFX_GPU=fail: BackendInfo CPU(...) (\"" + p2.BackendInfo + "\"), yüzey SKControl", p2.BackendInfo.StartsWith("CPU (", StringComparison.Ordinal) && !p2.IsGpu && !v2.IsGlSurface);
                h2.Close();
                p2.Dispose();
            }
            finally { Environment.SetEnvironmentVariable("VFX_GPU", null); }

            G54EditorAuto(m);

            // --- Dışa aktarma diyaloğu: "Tam doğru (CPU)" seçeneği ve çizim bilgi satırı
            using (var dlg = new ExportDialog(doc, Effects, "g54.mp4"))
            {
                Check("ExportDialog: \"Tam doğru (CPU)\" varsayılan işaretsiz, seçenek Auto (" + dlg.BuildOptions().Backend + ")",
                    !dlg.ExactCpuCheck.Checked && dlg.BuildOptions().Backend == RenderBackend.Auto);
                Check("ExportDialog: bilgi satırı otomatik (\"" + dlg.BackendText + "\")", dlg.BackendText.StartsWith("Çizim:", StringComparison.Ordinal));
                dlg.ExactCpuCheck.Checked = true;
                Check("ExportDialog: işaretlenince seçenek Cpu, satır \"" + dlg.BackendText + "\"", dlg.BuildOptions().Backend == RenderBackend.Cpu && dlg.BackendText.Contains("CPU"));
            }
        }

        /// <summary>EditorForm uygulamadaki gibi Auto ile açılır: oynatıcı GPU'da, önizleme SKGLControl, GL'den okunan pikselde görüntü var.</summary>
        private static void G54EditorAuto(Media m)
        {
            RenderBackend old = EditorForm.PreviewBackend;
            EditorForm.PreviewBackend = RenderBackend.Auto;
            EditorForm form = null;
            try
            {
                form = NewOffscreenForm(new FakeLibrary());
                System.Threading.Tasks.Task open = form.OpenVideoAsync(m.Path);
                Check("EditorForm (Auto): video açıldı", Pump(() => open.IsCompleted, 30000));
                Check("EditorForm (Auto): kare geldi", Pump(() => form.Preview.ShownFrame >= 0, 8000));
                Check("EditorForm (Auto): oynatıcı GPU'da (\"" + form.Player.BackendInfo + "\"), önizleme SKGLControl", Pump(() => form.Preview.IsGlSurface, 4000) && form.Player.IsGpu);
                Rectangle r = form.Preview.Surface.ClientRectangle;
                form.Preview.ClearProbe();
                form.Preview.RequestProbe(r.Width / 2, r.Height / 2);
                Pump(() => form.Preview.ProbeResult.HasValue, 2000);
                SKColor? px = form.Preview.ProbeResult;
                Check("EditorForm (Auto): GL'den okunan merkez pikseli siyah değil (" + (px.HasValue ? px.Value.ToString() : "okunamadı") + ")",
                    px.HasValue && (px.Value.Red + px.Value.Green + px.Value.Blue) > 40);
            }
            finally
            {
                if (form != null) form.Close();
                EditorForm.PreviewBackend = old;
            }
        }

        private static void G54FullscreenMeasure(Media m, ProjectDocument doc, int w, int h)
        {
            var cpuT = new List<double>();
            var gpuT = new List<double>();
            for (int pass = 0; pass < 2; pass++)
            {
                bool gpu = pass == 1;
                var p = new PreviewPlayer(Effects, null, gpu ? RenderBackend.Gpu : RenderBackend.Cpu);
                var v = new PreviewView { Borderless = true };
                Form host = G54Host(w, h, v, true);
                v.Attach(p);
                p.SetDocument(doc);
                p.Open(m.Path, m.Fps, m.Width, m.Height, m.DurationMs);
                Pump(() => v.ShownFrame >= 0, 8000);
                if (gpu) Pump(() => v.IsGlSurface, 3000);
                for (int i = 0; i < 25; i++)
                {
                    v.Surface.Refresh();
                    if (i >= 5) (gpu ? gpuT : cpuT).Add(v.LastPaintMs);
                }
                if (gpu && !v.IsGlSurface) Console.WriteLine("   (not) tam ekran GPU ölçümünde yüzey GL değildi");
                host.Close();
                p.Dispose();
            }
            Console.WriteLine("   (ölçüm) tam ekran " + w + "x" + h + " çizim süresi ortanca: CPU SKControl " + Inv(G54Median(cpuT)) + " ms | GPU SKGLControl " + Inv(G54Median(gpuT)) + " ms (480p kare ölçeklenerek)");
        }
    }
}
