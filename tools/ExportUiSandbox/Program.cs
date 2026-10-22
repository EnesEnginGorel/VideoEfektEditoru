using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Export;
using MyProject.Video;
using SkiaSharp;

namespace ExportUiSandbox
{
    /// <summary>
    /// Dışa aktarma diyaloğunun (ExportDialog, ExportEta) konsol testi. DB yok. Argümansız çalışır, çıktıyı %TEMP%\ExportUiSandbox'a yazar.
    /// </summary>
    internal static class Program
    {
        private static int _failed;
        private static int _passed;
        private static string _dir;
        private static readonly IEffectSource Effects = new BuiltInEffectSource();

        private sealed class Media
        {
            public string Path;
            public int Width, Height;
            public long DurationMs;
            public FrameRate Fps;
        }

        /// <summary>Onay kutularını susturan test diyaloğu.</summary>
        private sealed class TestDialog : ExportDialog
        {
            public TestDialog(ProjectDocument doc, string name) : base(doc, Effects, name) { }
            protected override bool ConfirmOverwrite(string path) { return true; }
            protected override bool ConfirmCancelOnClose() { return true; }
        }

        [STAThread]
        private static int Main()
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006)
            Console.OutputEncoding = new UTF8Encoding(false);
            // İşlenmemiş istisna modal pencere açıp check.ps1'i kilitlemesin: konsola yaz, çıkış kodu 1
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Console.WriteLine("KALDI  işlenmemiş istisna: " + e.ExceptionObject); Environment.Exit(1); };
            Application.EnableVisualStyles();
            // Konsol uygulamasında Progress<T> UI iş parçacığına dönebilsin

            _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ExportUiSandbox");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            Directory.CreateDirectory(_dir);
            MediaImporter.CacheDirectory = System.IO.Path.Combine(_dir, "cache");
            Console.WriteLine("Çalışma klasörü: " + _dir);

            try
            {
                Media m = MakeMedia("main", true);
                ProjectDocument doc = MakeDoc(m, Add("shake", 1000, "\"seed\":4242,\"params\":{\"amplitude\":30}"), Add("flash", 1000));
                T01_Eta();
                T02_Resolutions(doc);
                T03_DefaultName(doc);
                string mp4 = T04_05_10_Export(doc);
                T09_PreviewEqualsOutput(doc, mp4);
                T06_Cancel(doc);
                T07_Silent();
                T08_BadEffect(m);
            }
            catch (Exception ex)
            {
                Check("beklenmeyen istisna", false, ex.ToString());
            }

            Console.WriteLine();
            if (_failed == 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ (" + _passed + ")"); return 0; }
            Console.WriteLine(_failed + " KONTROL KALDI (" + _passed + " geçti)");
            return 1;
        }

        // ---------------------------------------------------------------- Yardımcılar

        private static void Check(string name, bool ok, string detail = null)
        {
            if (ok) _passed++; else _failed++;
            Console.WriteLine((ok ? "GEÇTİ  " : "KALDI  ") + name + (!ok && detail != null ? "  -> " + detail : ""));
        }

        private static void Section(string title)
        {
            Console.WriteLine();
            Console.WriteLine("== " + title);
        }

        private static string Inv(double d) { return d.ToString("0.###", CultureInfo.InvariantCulture); }

        private static void Ffmpeg(string args)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfmpegPath, "-v error -y " + args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            var err = new StringBuilder();
            using (Process p = Process.Start(psi))
            {
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
                p.BeginErrorReadLine();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException("ffmpeg başarısız (" + p.ExitCode + "): " + err);
            }
        }

        /// <summary>1280x720, 30/1, 3 sn test videosu üretir ve MediaImporter ile çalışma kopyasına çevirir.</summary>
        private static Media MakeMedia(string name, bool withAudio)
        {
            string src = System.IO.Path.Combine(_dir, name + "_src.mp4");
            string args = "-f lavfi -i \"testsrc2=size=1280x720:rate=30:duration=3\"";
            if (withAudio) args += " -f lavfi -i \"sine=frequency=440:duration=3\" -c:a aac -shortest";
            args += " -c:v libx264 -pix_fmt yuv420p \"" + src + "\"";
            Ffmpeg(args);

            ImportResult r = MediaImporter.Import(src);
            VideoInfo i = r.WorkingInfo;
            return new Media
            {
                Path = r.WorkingCopyPath,
                Width = i.DisplayWidth,
                Height = i.DisplayHeight,
                DurationMs = (long)Math.Round(i.Duration.TotalMilliseconds),
                Fps = i.Fps
            };
        }

        private static string Add(string effect, long startMs, string extra = null)
        {
            return "{\"command\":\"addEffect\",\"args\":{\"effect\":\"" + effect + "\",\"startMs\":" + startMs + (extra != null ? "," + extra : "") + "}}";
        }

        private static ProjectDocument MakeDoc(Media m, params string[] commands)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(m.Fps), Effects, null, 1);
            CommandResult r = s.Execute("setMedia", new Newtonsoft.Json.Linq.JObject
            {
                ["path"] = m.Path, ["fps"] = m.Fps.ToString(), ["durationMs"] = m.DurationMs, ["width"] = m.Width, ["height"] = m.Height
            });
            if (!r.Ok) throw new InvalidOperationException("setMedia: " + string.Join("; ", r.Errors));
            foreach (string c in commands)
            {
                r = s.Execute(c);
                if (!r.Ok) throw new InvalidOperationException(c + " -> " + string.Join("; ", r.Errors));
            }
            return s.Snapshot();
        }

        /// <summary>Görev bitene kadar mesaj döngüsünü işletir (form yanıt veriyor mu testi); her turda tick çağrılır.</summary>
        private static T Pump<T>(System.Threading.Tasks.Task<T> task, Action tick)
        {
            while (!task.IsCompleted)
            {
                Application.DoEvents();
                if (tick != null) tick();
                Thread.Sleep(5);
            }
            return task.GetAwaiter().GetResult();
        }

        private static int MyFfmpegChildren()
        {
            int me = Process.GetCurrentProcess().Id;
            using (var searcher = new ManagementObjectSearcher("SELECT ProcessId FROM Win32_Process WHERE Name='ffmpeg.exe' AND ParentProcessId=" + me.ToString(CultureInfo.InvariantCulture)))
            using (ManagementObjectCollection c = searcher.Get())
                return c.Count;
        }

        private static double Mad(byte[] a, byte[] b)
        {
            long sum = 0;
            for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
            return (double)sum / a.Length;
        }

        private static void Snapshot(Form f, string pngName)
        {
            Application.DoEvents();
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                string path = System.IO.Path.Combine(_dir, pngName);
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                Console.WriteLine("   PNG: " + path);
            }
        }

        private static void SelectResolution(ExportDialog d, string text)
        {
            d.ResolutionBox.SelectedIndex = d.ResolutionChoices.IndexOf(text);
        }

        // ---------------------------------------------------------------- Kontroller

        private static void T01_Eta()
        {
            Section("1) ExportEta: 10 sn'de biten sabit hızlı iş");
            var eta = new ExportEta();
            TimeSpan? at2 = eta.Update(0.02, TimeSpan.FromSeconds(0.2));
            Check("%2'de 'hesaplanıyor' (Remaining=null, metin: " + eta.Text + ")", at2 == null && eta.Text.Contains("hesaplanıyor"));

            eta = new ExportEta();
            TimeSpan? at50 = null;
            for (double t = 0.5; t <= 5.0; t += 0.5) at50 = eta.Update(t / 10.0, TimeSpan.FromSeconds(t));
            Check("%50'de kalan ≈ 5 sn (±1): " + (at50.HasValue ? Inv(at50.Value.TotalSeconds) : "yok"),
                at50.HasValue && Math.Abs(at50.Value.TotalSeconds - 5.0) <= 1.0);
            Check("biçim: 72 sn → 01:12", ExportEta.Format(TimeSpan.FromSeconds(72)) == "01:12");
        }

        private static void T02_Resolutions(ProjectDocument doc)
        {
            Section("2) Çözünürlük listesi (1280x720 kaynak)");
            using (var d = new TestDialog(doc, "x"))
            {
                IList<string> c = d.ResolutionChoices;
                Console.WriteLine("   seçenekler: " + string.Join(" | ", c));
                Check("'Orijinal', '720p', '480p' var",
                    c.Any(s => s.StartsWith("Orijinal")) && c.Contains("720p") && c.Contains("480p"));
                Check("'1080p' YOK (büyütme yok)", !c.Contains("1080p"));
            }
        }

        private static void T03_DefaultName(ProjectDocument doc)
        {
            Section("3) Varsayılan dosya adı");
            using (var d = new TestDialog(doc, "ExportUiSandboxDemo.mov"))
            {
                string name = System.IO.Path.GetFileName(d.OutputPath);
                string dir = System.IO.Path.GetDirectoryName(d.OutputPath);
                Check("'" + name + "' = ExportUiSandboxDemo_efektli.mp4",
                    name.StartsWith("ExportUiSandboxDemo_efektli", StringComparison.Ordinal) && name.EndsWith(".mp4"));
                Check("klasör = Videolar", string.Equals(dir, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), StringComparison.OrdinalIgnoreCase));
            }
            string p1 = ExportDialog.ChooseOutputPath(_dir, "demo.mp4");
            Check("boş klasörde demo_efektli.mp4", System.IO.Path.GetFileName(p1) == "demo_efektli.mp4");
            File.WriteAllText(p1, "x");
            string p2 = ExportDialog.ChooseOutputPath(_dir, "demo.mp4");
            Check("dosya varken '_2' eki: " + System.IO.Path.GetFileName(p2), System.IO.Path.GetFileName(p2) == "demo_efektli_2.mp4");
        }

        private static string T04_05_10_Export(ProjectDocument doc)
        {
            Section("4) StartAsync 480p / CRF 23 / ses  +  5) ilerleme ve yanıt verme  +  10) PNG'ler");
            string mp4 = System.IO.Path.Combine(_dir, "out480.mp4");
            var values = new List<double>();
            int ticks = 0;
            bool shotTaken = false;
            ExportResult r;
            using (var timer = new System.Windows.Forms.Timer { Interval = 20 })
            using (var d = new TestDialog(doc, "demo"))
            {
                timer.Tick += (s, e) => ticks++;
                d.OutputPath = mp4;
                SelectResolution(d, "480p");
                d.QualityBox.SelectedIndex = 1;
                d.AudioCheck.Checked = true;
                d.Show();
                Application.DoEvents();
                Snapshot(d, "export_dialog.png");

                ExportOptions o = d.BuildOptions();
                Check("BuildOptions: MaxHeight=480, CRF=23, ses", o.MaxHeight == 480 && o.Crf == 23 && o.IncludeAudio);

                timer.Start();
                var task = d.StartAsync();
                r = Pump(task, () =>
                {
                    double v = d.ProgressFraction;
                    if (values.Count == 0 || v != values[values.Count - 1]) values.Add(v);
                    if (!shotTaken && v >= 0.5) { shotTaken = true; Snapshot(d, "export_progress.png"); }
                });
                timer.Stop();
                double last = d.ProgressFraction;
                if (values.Count == 0 || last != values[values.Count - 1]) values.Add(last);

                Check("Ok (" + string.Join("; ", r.Errors.Select(e => e.Message)) + ")", r.Ok && File.Exists(mp4));
                Check("StatusText 'Bitti' içeriyor: " + d.StatusText, d.StatusText.Contains("Bitti"));

                VideoInfo info = VideoInfo.Probe(mp4);
                long frames = info.FrameCount ?? (long)Math.Round(info.Duration.TotalSeconds * 30);
                Check("mp4 " + info.Width + "x" + info.Height + " @ " + info.Fps + ", kare " + frames + " (90 ±1), ses var",
                    info.Width == 854 && info.Height == 480 && info.Fps == new FrameRate(30, 1) && Math.Abs(frames - 90) <= 1 && info.HasAudio);

                bool monotone = true;
                for (int i = 1; i < values.Count; i++) if (values[i] < values[i - 1]) monotone = false;
                Check("ilerleme azalmıyor, son 1.0 (480p, " + values.Distinct().Count() + " değer)",
                    monotone && values.Count > 0 && values[values.Count - 1] == 1.0, string.Join(",", values.Select(Inv)));
                Check("UI yanıt verdi: zamanlayıcı " + ticks + " kez tetiklendi (≥ 5)", ticks >= 5);
                Check("export_progress.png alındı", shotTaken);
                d.Close();
            }

            // 480p dışa aktarma ~0,5 sn sürer ve Export en sık 100 ms'de bir rapor verir; ilerlemenin yeterince ayrıntılı
            // geldiğini orijinal çözünürlükte (daha yavaş) doğrularız.
            Section("5b) İlerleme ayrıntısı (orijinal çözünürlük)");
            var fullValues = new List<double>();
            using (var d = new TestDialog(doc, "demo"))
            {
                d.OutputPath = System.IO.Path.Combine(_dir, "outfull.mp4");
                d.Show();
                ExportResult fr = Pump(d.StartAsync(), () =>
                {
                    double v = d.ProgressFraction;
                    if (fullValues.Count == 0 || v != fullValues[fullValues.Count - 1]) fullValues.Add(v);
                });
                if (fullValues.Count == 0 || d.ProgressFraction != fullValues[fullValues.Count - 1]) fullValues.Add(d.ProgressFraction);
                bool mono = true;
                for (int i = 1; i < fullValues.Count; i++) if (fullValues[i] < fullValues[i - 1]) mono = false;
                Check("orijinal boy Ok", fr.Ok);
                Check("ilerleme azalmıyor, son 1.0, " + fullValues.Distinct().Count() + " farklı değer (≥ 5)",
                    mono && fullValues[fullValues.Count - 1] == 1.0 && fullValues.Distinct().Count() >= 5, string.Join(",", fullValues.Select(Inv)));
                d.Close();
            }

            Section("11) Başarım (bilgi)");
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            Console.WriteLine("   480p dışa aktarma: " + Inv(r.FramesPerSecond) + " kare/sn");
            if (r.FramesPerSecond < 15 && !strict) Console.WriteLine("   UYARI (yavaş, makine yüklü olabilir): " + Inv(r.FramesPerSecond) + " kare/sn < 15");
            Check("480p hız " + Inv(r.FramesPerSecond) + " kare/sn (sınır 15, yalnız VFX_PERF_STRICT=1 iken kapı)", !strict || r.FramesPerSecond >= 15);
            return mp4;
        }

        private static void T09_PreviewEqualsOutput(ProjectDocument doc, string mp4)
        {
            Section("9) Önizleme = çıktı (kare 31, 480p)");
            string png = System.IO.Path.Combine(_dir, "preview31.png");
            RenderFrameResult fr = RenderService.RenderFrameToPng(doc, Effects, 1033, png, 480);
            Check("RenderFrameToPng kare 31, " + fr.Width + "x" + fr.Height, fr.Ok && fr.FrameIndex == 31 && fr.Width == 854 && fr.Height == 480);

            byte[] preview;
            using (SKBitmap bmp = SKBitmap.Decode(png, new SKImageInfo(854, 480, SKColorType.Bgra8888, SKAlphaType.Premul)))
                preview = bmp.Bytes;
            var fromMp4 = new byte[854 * 480 * 4];
            using (var rd = new FrameReader(mp4, 854, 480, new FrameRate(30, 1), TimeMap.MsOfFrame(new FrameRate(30, 1), 31) / 1000.0, "bt709"))
                if (!rd.ReadFrame(fromMp4)) throw new InvalidOperationException("mp4 karesi okunamadı");
            double mad = Mad(preview, fromMp4);
            Check("önizleme ile mp4 karesi MAD=" + Inv(mad) + " (< 3.0)", mad < 3.0);
        }

        private static void T06_Cancel(ProjectDocument doc)
        {
            Section("6) İptal (~%25)");
            string mp4 = System.IO.Path.Combine(_dir, "cancel.mp4");
            Check("başlangıçta bu sürecin ffmpeg çocuğu yok", MyFfmpegChildren() == 0);
            ExportResult r;
            bool cancelled = false;
            using (var d = new TestDialog(doc, "demo"))
            {
                d.OutputPath = mp4;
                d.Show();
                var task = d.StartAsync();
                r = Pump(task, () =>
                {
                    if (!cancelled && d.ProgressFraction >= 0.25) { cancelled = true; d.Cancel(); }
                });
                Check("sonuç iptal (CANCELLED), WasCancelled", !r.Ok && r.Errors[0].Code == ErrorCodes.Cancelled && d.WasCancelled, d.StatusText);
                Check("StatusText: " + d.StatusText, d.StatusText.Contains("İptal edildi"));
                d.Close();
            }
            Check("çıktı dosyası YOK", !File.Exists(mp4));
            int after = -1;
            for (int i = 0; i < 30; i++) { after = MyFfmpegChildren(); if (after == 0) break; Thread.Sleep(100); }
            Check("yetim ffmpeg yok (" + after + ")", after == 0);
        }

        private static void T07_Silent()
        {
            Section("7) Sessiz kaynak");
            Media sm = MakeMedia("silent", false);
            ProjectDocument doc = MakeDoc(sm, Add("flash", 1000));
            string mp4 = System.IO.Path.Combine(_dir, "silent_out.mp4");
            using (var d = new TestDialog(doc, "sessiz"))
            {
                Check("'Sesi dahil et' devre dışı", !d.AudioCheck.Enabled && !d.AudioCheck.Checked);
                d.OutputPath = mp4;
                SelectResolution(d, "480p");
                ExportResult r = Pump(d.StartAsync(), null);
                Check("dışa aktarma Ok (" + string.Join("; ", r.Errors.Select(e => e.Message)) + ")", r.Ok && File.Exists(mp4));
                if (File.Exists(mp4)) Check("çıktıda ses yok", !VideoInfo.Probe(mp4).HasAudio);
            }
        }

        private static void T08_BadEffect(Media m)
        {
            Section("8) Bozuk efekt (yok_boyle)");
            ProjectDocument good = MakeDoc(m, Add("flash", 1000));
            var json = Newtonsoft.Json.Linq.JObject.Parse(good.ToJson());
            json["tracks"][0]["items"][0]["effect"] = "yok_boyle";
            ProjectLoadResult loaded = ProjectDocument.Parse(json.ToString());
            Check("belge ayrıştırıldı", loaded.Success, string.Join("; ", loaded.Errors));

            string mp4 = System.IO.Path.Combine(_dir, "bad.mp4");
            using (var d = new TestDialog(loaded.Document, "bozuk"))
            {
                d.OutputPath = mp4;
                ExportResult r = Pump(d.StartAsync(), null);
                Check("Ok=false, dosya yok", !r.Ok && !File.Exists(mp4));
                Console.WriteLine("   StatusText: " + d.StatusText.Replace("\r\n", " / "));
                Check("StatusText hata kodunu ve mesajı gösteriyor", d.StatusText.Contains("UNKNOWN_EFFECT") && d.StatusText.Contains("yok_boyle"));
            }
        }
    }
}
