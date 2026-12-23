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
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Export;
using MyProject.UI.Settings;
using MyProject.Video;
using SkiaSharp;

namespace ExportUiSandbox
{
    /// <summary>
    /// Dışa aktarma diyaloğunun (ExportDialog, ExportEta) konsol testi. DB yok. Argümansız çalışır, çıktıyı %TEMP%\ExportUiSandbox'a yazar.
    /// </summary>
    internal static partial class Program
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
            public TestDialog(ProjectDocument doc, string name) : base(doc, Effects, name) { EnsureWinFormsContext(); }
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
            // Konsol uygulamasında Progress<T> UI iş parçacığına dönebilsin (gerçek uygulamadaki gibi): bağlam yoksa rapor havuz
            // iş parçacığında çalışır ve ilerleme çubuğu ile yazı "yarım güncellenmiş" okunabilir (test yarışı)
            System.Threading.SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

            _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ExportUiSandbox");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            Directory.CreateDirectory(_dir);
            MediaImporter.CacheDirectory = System.IO.Path.Combine(_dir, "cache");
            Console.WriteLine("Çalışma klasörü: " + _dir);
            // Koyu/açık PNG için SetTheme çağrılır: gerçek kullanıcının settings.json'una dokunma
            UserSettings.PathOverride = System.IO.Path.Combine(_dir, "settings.json");
            UiTheme.SetTheme(ThemeKind.Dark);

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
                T16_ClipAudio(m);
                T08_BadEffect(m);
                T13_CorruptSource(m);
                T12_Controls(doc);
                T14_G67(m, doc);
                T15_G67b(m, doc);
            }
            catch (Exception ex)
            {
                Check("beklenmeyen istisna", false, ex.ToString());
            }

            Console.WriteLine();
            Console.WriteLine("bilerek-boz kontrolü: " + _sabotageChecks + " koştu");
            if (_failed == 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ (" + _passed + ")"); return 0; }
            Console.WriteLine(_failed + " KONTROL KALDI (" + _passed + " geçti)");
            return 1;
        }

        // ---------------------------------------------------------------- Yardımcılar

        private static int _sabotageChecks;   // G39: adı "bilerek-boz:" ile başlayan kontroller

        private static void Check(string name, bool ok, string detail = null)
        {
            if (name.StartsWith("bilerek-boz:", StringComparison.Ordinal)) _sabotageChecks++;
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

        /// <summary>
        /// Gerçek uygulamada (Application.Run) Progress&lt;T&gt; raporları UI iş parçacığına döner. Konsol testinde pencereler kapanınca WinForms
        /// bağlamı kalkar (düz SynchronizationContext kalır → raporlar havuz iş parçacığında koşar ve çubuk/yazı "yarım güncel" okunur):
        /// her diyalogtan önce WinForms bağlamını geri koy.
        /// </summary>
        private static void EnsureWinFormsContext()
        {
            if (!(SynchronizationContext.Current is WindowsFormsSynchronizationContext))
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        }

        private static System.Threading.Tasks.Task<ExportResult> Start(ExportDialog d)
        {
            EnsureWinFormsContext();   // Progress<T> bağlamı StartAsync anında yakalar
            return d.StartAsync();
        }

        private static int _sampled, _mismatch;

        /// <summary>İlerleme çubuğunun değeri ile yazıdaki yüzde AYNI olmalı (aynı kaynaktan beslenir).</summary>
        private static void SampleProgress(ExportDialog d)
        {
            string t = d.ProgressText;
            if (!t.StartsWith("%")) return;
            int end = 1;
            while (end < t.Length && char.IsDigit(t[end])) end++;
            int pct = int.Parse(t.Substring(1, end - 1), CultureInfo.InvariantCulture);
            _sampled++;
            if (Math.Abs(d.ProgressBar.Value - pct) > 1e-9) { _mismatch++; Console.WriteLine("   uyuşmazlık: çubuk=" + d.ProgressBar.Value + " yazı=" + t); }
        }

        private static void SelectResolution(ExportDialog d, string text)
        {
            d.ResolutionTabs.SelectedIndex = d.ResolutionChoices.IndexOf(text);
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
                Check("'480p', '720p', 'Kaynak' var, küçükten büyüğe, Kaynak en sonda",
                    c.Count == 3 && c[0] == "480p" && c[1] == "720p" && c[2] == "Kaynak");
                Check("'1080p' YOK (büyütme yok)", !c.Contains("1080p"));
                Check("varsayılan seçim 'Kaynak' (MaxHeight null)", d.BuildOptions().MaxHeight == null && d.ResolutionTabs.SelectedIndex == 2);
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
            ExportResult r;
            using (var timer = new System.Windows.Forms.Timer { Interval = 20 })
            using (var d = new TestDialog(doc, "demo"))
            {
                timer.Tick += (s, e) => ticks++;
                d.OutputPath = mp4;
                SelectResolution(d, "480p");
                d.QualityTabs.SelectedIndex = 1;
                d.AudioCheck.Checked = true;
                d.Show();
                Application.DoEvents();
                Snapshot(d, "export_dialog_dark.png");
                // G25: GERÇEK ekran görüntüsü (bilgi amaçlı, KALDI sayılmaz)
                string screenPng = System.IO.Path.Combine(_dir, "screen_export_dark.png");
                string how = SandboxShared.ScreenCapture.Capture(d, screenPng, Application.DoEvents);
                Console.WriteLine("   screen_export_dark.png (" + how + "): başlık çubuğu " + SandboxShared.ScreenCapture.Describe(screenPng, d, d, "title")
                    + "; durum kutusu dikey çubuk " + SandboxShared.ScreenCapture.Describe(screenPng, d, d.StatusBox, "right") + " -> " + screenPng);
                UiTheme.SetTheme(ThemeKind.Light);
                Snapshot(d, "export_dialog_light.png");
                UiTheme.SetTheme(ThemeKind.Dark);

                ExportOptions o = d.BuildOptions();
                Check("BuildOptions: MaxHeight=480, CRF=23, ses", o.MaxHeight == 480 && o.Crf == 23 && o.IncludeAudio);

                timer.Start();
                var task = Start(d);
                r = Pump(task, () =>
                {
                    double v = d.ProgressFraction;
                    if (values.Count == 0 || v != values[values.Count - 1]) values.Add(v);
                    SampleProgress(d);
                    // (ara durum PNG'si 5b'de: 480p o kadar hızlı biter ki %50 anı yakalanamaz)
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
                // export_progress_dark.png: 5b'de, orijinal boyutta (yavaş) ara durumda alınır
                Check("İlerleme çubuğu ile yüzde yazısı hep aynı (" + _sampled + " örnek, " + _mismatch + " uyuşmazlık)", _sampled >= 5 && _mismatch == 0);
                Check("Bitince çubuk 100, yazı %100, belirsiz mod kapalı", d.ProgressBar.Value == 100 && d.ProgressText.StartsWith("%100") && !d.ProgressBar.Indeterminate,
                    d.ProgressBar.Value + " / " + d.ProgressText);
                d.Close();
            }

            // 480p dışa aktarma ~0,5 sn sürer ve Export en sık 100 ms'de bir rapor verir; ilerlemenin yeterince ayrıntılı
            // geldiğini orijinal çözünürlükte (daha yavaş) doğrularız.
            Section("5b) İlerleme ayrıntısı (orijinal çözünürlük)");
            var fullValues = new List<double>();
            bool midShot = false;
            using (var d = new TestDialog(doc, "demo"))
            {
                d.OutputPath = System.IO.Path.Combine(_dir, "outfull.mp4");
                d.Show();
                ExportResult fr = Pump(Start(d), () =>
                {
                    double v = d.ProgressFraction;
                    SampleProgress(d);
                    if (!midShot && v >= 0.4 && v < 0.9) { midShot = true; Snapshot(d, "export_progress_dark.png"); }
                    if (fullValues.Count == 0 || v != fullValues[fullValues.Count - 1]) fullValues.Add(v);
                });
                if (fullValues.Count == 0 || d.ProgressFraction != fullValues[fullValues.Count - 1]) fullValues.Add(d.ProgressFraction);
                bool mono = true;
                for (int i = 1; i < fullValues.Count; i++) if (fullValues[i] < fullValues[i - 1]) mono = false;
                Check("orijinal boy Ok", fr.Ok);
                Check("export_progress_dark.png ara durumda (%40–90) alındı", midShot);
                Check("ilerleme azalmıyor, son 1.0, " + fullValues.Distinct().Count() + " farklı değer (≥ 5)",
                    mono && fullValues[fullValues.Count - 1] == 1.0 && fullValues.Distinct().Count() >= 5, string.Join(",", fullValues.Select(Inv)));
                Check("orijinal boy: çubuk ile yüzde yazısı hep aynı (toplam " + _sampled + " örnek, " + _mismatch + " uyuşmazlık)", _sampled >= 20 && _mismatch == 0);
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
                var task = Start(d);
                var cancelBtn = (RoundButton)d.CancelExportButton;
                bool dangerWhileRunning = false;
                r = Pump(task, () =>
                {
                    if (!cancelled && d.ProgressFraction >= 0.25) { cancelled = true; dangerWhileRunning = cancelBtn.Kind == ButtonKind.Danger && cancelBtn.Enabled; d.Cancel(); }
                });
                Check("çalışırken İptal düğmesi Danger türünde ve etkin; bitince Secondary", dangerWhileRunning && cancelBtn.Kind == ButtonKind.Secondary);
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
                ExportResult r = Pump(Start(d), null);
                Check("dışa aktarma Ok (" + string.Join("; ", r.Errors.Select(e => e.Message)) + ")", r.Ok && File.Exists(mp4));
                if (File.Exists(mp4)) Check("çıktıda ses yok", !VideoInfo.Probe(mp4).HasAudio);
            }
        }

        /// <summary>G94-A3: çok klipli projede ses anahtarı ilk videoya değil zaman çizgisindeki kliplere bakar.</summary>
        private static void T16_ClipAudio(Media loud)
        {
            Section("16) G94-A3 ses anahtarı: sessiz video + müzik, hiç ses yok, sesli medya ama klibi yok");
            string silent = System.IO.Path.Combine(_dir, "cache_a3_sessiz.mp4"), music = System.IO.Path.Combine(_dir, "a3_muzik.wav");
            Ffmpeg("-f lavfi -i \"testsrc2=size=1280x720:rate=30:duration=3\" -c:v libx264 -pix_fmt yuv420p \"" + silent + "\"");
            Ffmpeg("-f lavfi -i \"sine=frequency=330:duration=3\" \"" + music + "\"");
            var sm = new Media { Path = silent, Width = 1280, Height = 720, DurationMs = 3000, Fps = new FrameRate(30, 1) };
            Func<string, string, string> media = (path, kind) => new Newtonsoft.Json.Linq.JObject
            {
                ["command"] = "addMedia",
                ["args"] = kind == "audio" ? new Newtonsoft.Json.Linq.JObject { ["path"] = path, ["durationMs"] = 3000 }
                                           : new Newtonsoft.Json.Linq.JObject { ["path"] = path, ["durationMs"] = 3000, ["width"] = 1280, ["height"] = 720 }
            }.ToString();
            const string clip = "{\"command\":\"addClip\",\"args\":{\"media\":\"md_2\",\"startMs\":0}}";

            string mp4 = System.IO.Path.Combine(_dir, "a3_muzikli.mp4");
            using (var d = new TestDialog(MakeDoc(sm, media(music, "audio"), clip), "a3"))
            {
                Check("sessiz video + müzik: ses anahtarı açık ve etkin", d.AudioCheck.Enabled && d.AudioCheck.Checked && d.BuildOptions().IncludeAudio);
                d.OutputPath = mp4;
                SelectResolution(d, "480p");
                ExportResult r = Pump(Start(d), null);
                Check("sessiz video + müzik: çıkan dosyada ses akışı var", r.Ok && File.Exists(mp4) && VideoInfo.Probe(mp4).HasAudio, string.Join("; ", r.Errors.Select(e => e.Message)));
            }
            const string second = "{\"command\":\"addClip\",\"args\":{\"media\":\"md_2\",\"startMs\":3000}}";
            using (var d = new TestDialog(MakeDoc(sm, media(silent, "video"), second), "a3"))
                Check("iki sessiz video: ses anahtarı kapalı", !d.AudioCheck.Enabled && !d.AudioCheck.Checked);
            using (var d = new TestDialog(MakeDoc(loud, media(silent, "video"), second, "{\"command\":\"removeItem\",\"args\":{\"id\":\"cl_1\"}}"), "a3"))
                Check("ilk videonun sesi var ama klibi zaman çizgisinde değil: ses anahtarı kapalı", !d.AudioCheck.Enabled && !d.AudioCheck.Checked);
        }

        private static void T12_Controls(ProjectDocument doc)
        {
            Section("12) Kit kontrolleri: ToggleSwitch (Ses), SegmentedTabs (çözünürlük, kalite)");
            using (var d = new TestDialog(doc, "kit"))
            {
                d.Show();
                Application.DoEvents();
                Check("'Ses' ve 'Bitince klasörü aç' ToggleSwitch", d.AudioCheck is ToggleSwitch && d.OpenFolderCheck is ToggleSwitch && !d.OpenFolderCheck.Checked);
                Check("çözünürlük ve kalite SegmentedTabs", d.ResolutionTabs is SegmentedTabs && d.QualityTabs is SegmentedTabs);
                Check("kaynakta ses var → 'Ses' açık ve etkin", d.AudioCheck.Checked && d.AudioCheck.Enabled);

                d.AudioCheck.Checked = false;
                Check("ToggleSwitch kapalı → IncludeAudio = false", !d.BuildOptions().IncludeAudio);
                d.AudioCheck.Checked = true;
                Check("ToggleSwitch açık → IncludeAudio = true", d.BuildOptions().IncludeAudio);

                SelectResolution(d, "480p");
                int h480 = d.BuildOptions().MaxHeight ?? -1;
                SelectResolution(d, "720p");
                int h720 = d.BuildOptions().MaxHeight ?? -1;
                SelectResolution(d, "Kaynak");
                int? hSource = d.BuildOptions().MaxHeight;
                Check("SegmentedTabs çözünürlük: 480p → 480, 720p → 720, Kaynak → boyutu değiştirme (null)", h480 == 480 && h720 == 720 && hSource == null, h480 + "/" + h720 + "/" + hSource);

                // Gerçek tıklama yolu: 720p hapına fare mesajı
                int idx720 = d.ResolutionChoices.IndexOf("720p");
                Rectangle pill = d.ResolutionTabs.PillRect(idx720);
                d.ResolutionTabs.SelectedIndex = 0;
                SendClick(d.ResolutionTabs, pill.Left + pill.Width / 2, pill.Top + pill.Height / 2);
                Check("720p hapına tıklama → seçim 720p", d.ResolutionTabs.SelectedIndex == idx720 && d.BuildOptions().MaxHeight == 720, d.ResolutionTabs.SelectedIndex.ToString());

                d.QualityTabs.SelectedIndex = 2;
                Check("SegmentedTabs kalite: 3. seçenek → CRF 28", d.BuildOptions().Crf == 28);
                d.Close();
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private static void SendClick(Control c, int x, int y)
        {
            IntPtr pt = (IntPtr)((y << 16) | (x & 0xFFFF));
            SendMessage(c.Handle, 0x200, IntPtr.Zero, pt);        // WM_MOUSEMOVE
            SendMessage(c.Handle, 0x201, (IntPtr)1, pt);          // WM_LBUTTONDOWN
            SendMessage(c.Handle, 0x202, IntPtr.Zero, pt);        // WM_LBUTTONUP
        }

        private static void T08_BadEffect(Media m)
        {
            Section("8) Bozuk efekt (yok_boyle)");
            ProjectDocument good = MakeDoc(m, Add("flash", 1000));
            var json = Newtonsoft.Json.Linq.JObject.Parse(good.ToJson());
            int fxTrack = json["tracks"].Select((t, i) => new { t, i }).First(x => (string)x.t["kind"] == "effects").i;   // v2: video izi 0, effects izi 1
            json["tracks"][fxTrack]["items"][0]["effect"] = "yok_boyle";
            ProjectLoadResult loaded = ProjectDocument.Parse(json.ToString());
            Check("belge ayrıştırıldı", loaded.Success, string.Join("; ", loaded.Errors));

            string mp4 = System.IO.Path.Combine(_dir, "bad.mp4");
            using (var d = new TestDialog(loaded.Document, "bozuk"))
            {
                d.OutputPath = mp4;
                ExportResult r = Pump(Start(d), null);
                Check("Ok=false, dosya yok", !r.Ok && !File.Exists(mp4));
                Console.WriteLine("   StatusText: " + d.StatusText.Replace("\r\n", " / "));
                Check("StatusText hata kodunu ve mesajı gösteriyor", d.StatusText.Contains("UNKNOWN_EFFECT") && d.StatusText.Contains("yok_boyle"));
            }
        }
    }
}
