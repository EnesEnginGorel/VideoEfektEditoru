using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Text.RegularExpressions;
using MyProject.Video;

namespace VideoSandbox
{
    // G17: MediaImporter (çalışma kopyası) ve G04 iyileştirmelerinin testleri (17-26)
    internal static partial class Program
    {
        private static string _cache;
        private static string _big;        // 10 sn 1920x1080 kaynak
        private static readonly Dictionary<string, ImportResult> Imported = new Dictionary<string, ImportResult>();

        private sealed class ActionProgress : IProgress<double>
        {
            private readonly Action<double> _action;
            public ActionProgress(Action<double> action) { _action = action; }
            public void Report(double value) { _action(value); }
        }

        private static string Inv(double v, string f = "F3")
        {
            return v.ToString(f, CultureInfo.InvariantCulture);
        }

        private static string Describe(VideoInfo i)
        {
            return i.Width + "x" + i.Height + " (görünen " + i.DisplayWidth + "x" + i.DisplayHeight + "), fps=" + i.Fps + (i.IsVariableFrameRate ? " VFR" : "")
                + ", süre=" + Inv(i.Duration.TotalSeconds) + " sn, kare=" + i.FrameCount + ", rot=" + i.Rotation + ", SAR=" + i.SampleAspectRatio
                + ", " + i.PixelFormat + ", renk=" + i.ColorSpace + "/" + i.ColorPrimaries + "/" + i.ColorTransfer + ", ses=" + (i.AudioCodec ?? "yok");
        }

        private static string ProbeText(string args)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfprobePath, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            using (var p = Process.Start(psi))
            {
                string text = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return text;
            }
        }

        /// <summary>Anahtar kare zamanları (sn).</summary>
        private static List<double> KeyFrameTimes(string path)
        {
            string text = ProbeText("-v error -select_streams v:0 -skip_frame nokey -show_entries frame=pts_time -of csv=p=0 " + Q(path));
            var list = new List<double>();
            foreach (string line in text.Split('\n'))
            {
                string first = line.Trim().Split(',')[0];
                double t;
                if (double.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out t)) list.Add(t);
            }
            return list;
        }

        private static ImportResult ImportChecked(string name, string path)
        {
            ImportResult r = MediaImporter.Import(path);
            Imported[name] = r;
            Console.WriteLine("    " + name + ": " + r.Plan.Reason + "  [" + Inv(r.Elapsed.TotalSeconds, "F2") + " sn, önbellek=" + r.FromCache + "]");
            Console.WriteLine("      kopya: " + Describe(r.WorkingInfo));
            return r;
        }

        private static void MidFramePng(string videoPath, double seconds, string pngPath)
        {
            Ffmpeg("-y -ss " + Inv(seconds) + " -i " + Q(videoPath) + " -frames:v 1 " + Q(pngPath));
        }

        // ---------- 17 ----------

        private static void Step17Plan()
        {
            VideoInfo input = VideoInfo.Probe(Path.Combine(_work, "input.mp4"));
            ImportPlan p = MediaImporter.Plan(input);
            Console.WriteLine("    input.mp4: " + p.Reason);
            Check("input.mp4 -> 30/1, 1280x720, ToneMap false", p.TargetFps.ToString() == "30/1" && p.Width == 1280 && p.Height == 720 && !p.ToneMap,
                p.TargetFps + " " + p.Width + "x" + p.Height + " " + p.ToneMap);
            Check("input.mp4 ses var", p.HasAudio);

            VideoInfo vfr = VideoInfo.Probe(Path.Combine(_work, "vfr.mp4"));
            p = MediaImporter.Plan(vfr);
            Console.WriteLine("    vfr.mp4: " + p.Reason);
            Check("vfr.mp4 -> NearestStandard(avg)", vfr.IsVariableFrameRate && p.TargetFps == FrameRate.NearestStandard(vfr.Fps.Value), p.TargetFps.ToString());
            Check("Reason \"VFR\" ile başlıyor", p.Reason.StartsWith("VFR ", StringComparison.Ordinal), p.Reason);

            p = MediaImporter.Plan(VideoInfo.Probe(Path.Combine(_work, "rot.mp4")));
            Console.WriteLine("    rot.mp4: " + p.Reason);
            Check("rot.mp4 -> 720x1280", p.Width == 720 && p.Height == 1280, p.Width + "x" + p.Height);
            Check("Reason döndürmeyi anlatıyor", p.Reason.Contains("döndürme 90°"), p.Reason);

            p = MediaImporter.Plan(VideoInfo.Probe(Path.Combine(_work, "sar.mp4")));
            Console.WriteLine("    sar.mp4: " + p.Reason);
            Check("sar.mp4 -> 854x480", p.Width == 854 && p.Height == 480, p.Width + "x" + p.Height);

            p = MediaImporter.Plan(VideoInfo.Probe(Path.Combine(_work, "hdr.mp4")));
            Console.WriteLine("    hdr.mp4: " + p.Reason);
            Check("hdr.mp4 -> ToneMap true", p.ToneMap);
            Check("Reason HDR (HLG) diyor", p.Reason.Contains("HDR (HLG) → SDR"), p.Reason);

            string k4 = Path.Combine(_work, "uhd.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=3840x2160:rate=30 -t 1 -c:v libx264 -preset ultrafast -pix_fmt yuv420p " + Q(k4));
            p = MediaImporter.Plan(VideoInfo.Probe(k4));
            Console.WriteLine("    uhd.mp4: " + p.Reason);
            Check("3840x2160 -> 1920x1080", p.Width == 1920 && p.Height == 1080, p.Width + "x" + p.Height);

            string k4v = Path.Combine(_work, "uhd_dikey.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=2160x3840:rate=30 -t 1 -c:v libx264 -preset ultrafast -pix_fmt yuv420p " + Q(k4v));
            p = MediaImporter.Plan(VideoInfo.Probe(k4v));
            Console.WriteLine("    uhd_dikey.mp4: " + p.Reason);
            Check("2160x3840 -> 1080x1920", p.Width == 1080 && p.Height == 1920, p.Width + "x" + p.Height);

            p = MediaImporter.Plan(VideoInfo.Probe(Path.Combine(_work, "ntsc.mp4")));
            Check("30000/1001 CFR -> 30000/1001 aynen", p.TargetFps.Num == 30000 && p.TargetFps.Den == 1001, p.TargetFps.ToString());
        }

        // ---------- 18 ----------

        private static void Step18Import()
        {
            _cache = Path.Combine(_work, "cache");
            MediaImporter.CacheDirectory = _cache;
            Console.WriteLine("    FfmpegCapabilities: zscale=" + FfmpegCapabilities.HasFilter("zscale") + ", tonemap=" + FfmpegCapabilities.HasFilter("tonemap")
                + ", yok-filtre=" + FfmpegCapabilities.HasFilter("olmayanfiltre"));
            Console.WriteLine("    " + FfmpegCapabilities.Version);
            Check("HasFilter(\"zscale\") ve (\"tonemap\") true, olmayan false",
                FfmpegCapabilities.HasFilter("zscale") && FfmpegCapabilities.HasFilter("tonemap") && !FfmpegCapabilities.HasFilter("olmayanfiltre"));

            string silent = Path.Combine(_work, "sessiz.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=640x360:rate=25 -t 2 -c:v libx264 -pix_fmt yuv420p " + Q(silent));

            string[][] sources =
            {
                new[] { "vfr", "vfr.mp4" }, new[] { "rot", "rot.mp4" }, new[] { "sar", "sar.mp4" }, new[] { "hdr", "hdr.mp4" },
                new[] { "uhd", "uhd.mp4" }, new[] { "sessiz", "sessiz.mp4" }
            };
            foreach (string[] s in sources)
            {
                try
                {
                    ImportResult r = ImportChecked(s[0], Path.Combine(_work, s[1]));
                    bool ok = r.WorkingInfo.Rotation == 0 && r.WorkingInfo.SampleAspectRatio == "1:1" && !r.WorkingInfo.IsHdr && !r.WorkingInfo.IsVariableFrameRate
                        && r.WorkingInfo.DisplayWidth == r.Plan.Width && r.WorkingInfo.DisplayHeight == r.Plan.Height && r.WorkingInfo.ColorSpace == "bt709";
                    Check(s[0] + ": kopya doğrulamadan geçti (bt709, CFR, rot 0, SAR 1:1, boyut)", ok);

                    List<double> keys = KeyFrameTimes(r.WorkingCopyPath);
                    double maxGap = 0;
                    for (int i = 1; i < keys.Count; i++) maxGap = Math.Max(maxGap, keys[i] - keys[i - 1]);
                    Console.WriteLine("      anahtar kareler: " + string.Join(", ", keys.ConvertAll(k => Inv(k, "F2")).ToArray()));
                    Check(s[0] + ": anahtar kareler <= 0,5 sn arayla", keys.Count > 0 && Math.Abs(keys[0]) < 0.01 && maxGap <= 0.51, "en büyük aralık " + Inv(maxGap));
                }
                catch (Exception ex)
                {
                    Fail(s[0] + " içe aktarma", ex.GetType().Name + ": " + ex.Message);
                }
            }
            Check("sessiz kopyada ses yok", Imported.ContainsKey("sessiz") && !Imported["sessiz"].WorkingInfo.HasAudio);
            Check("vfr kopyası: sabit kare hızı hedefte", Imported.ContainsKey("vfr") && Imported["vfr"].WorkingInfo.Fps == Imported["vfr"].Plan.TargetFps);
        }

        // ---------- 19 ----------

        private static void Step19Cache()
        {
            MediaImporter.CacheDirectory = _cache;
            string src = Path.Combine(_work, "rot.mp4");
            ImportResult first = MediaImporter.Import(src); // 18'de zaten üretildi -> önbellekte
            var sw = Stopwatch.StartNew();
            ImportResult second = MediaImporter.Import(src);
            sw.Stop();
            Console.WriteLine("    ikinci Import: FromCache=" + second.FromCache + ", " + sw.ElapsedMilliseconds + " ms (Elapsed " + Inv(second.Elapsed.TotalMilliseconds, "F0") + " ms)");
            Check("İkinci Import FromCache = true", second.FromCache);
            Check("Önbellekten açma < 300 ms", sw.ElapsedMilliseconds < 300, sw.ElapsedMilliseconds + " ms");
            Check("Aynı kopya yolu", first.WorkingCopyPath == second.WorkingCopyPath);
            Check("Önbellekte plan geri geldi", second.Plan.Width == 720 && second.Plan.Height == 1280 && second.Plan.Reason == first.Plan.Reason);

            string key = Path.GetFileNameWithoutExtension(second.WorkingCopyPath);
            string sidecar = Path.Combine(_cache, key + ".json");
            Check("Sidecar var ve anahtar 16 hex", File.Exists(sidecar) && Regex.IsMatch(key, "^[0-9a-f]{16}$"), key);
            string text = File.ReadAllText(sidecar, Encoding.UTF8);
            Console.WriteLine("    sidecar: " + text.Replace("\r", "").Replace("\n", " "));
            Check("Sidecar sourcePath, ffmpegVersion, pipelineVersion içeriyor", text.Contains("sourcePath") && text.Contains("ffmpegVersion") && text.Contains("pipelineVersion") && text.Contains("createdUtc"));

            // Kaynağın değişme zamanı değişince yeni kopya
            string copy = Path.Combine(_work, "degisen.mp4");
            File.Copy(Path.Combine(_work, "sar.mp4"), copy, true);
            ImportResult a = MediaImporter.Import(copy);
            File.SetLastWriteTimeUtc(copy, File.GetLastWriteTimeUtc(copy).AddMinutes(5));
            ImportResult b = MediaImporter.Import(copy);
            Check("Yazma zamanı değişince FromCache = false ve yeni yol", !b.FromCache && a.WorkingCopyPath != b.WorkingCopyPath, a.FromCache + "/" + b.FromCache);

            // Bozuk sidecar -> yeniden üretilir
            File.WriteAllText(Path.Combine(_cache, Path.GetFileNameWithoutExtension(b.WorkingCopyPath) + ".json"), "{ bozuk");
            ImportResult c = MediaImporter.Import(copy);
            Check("Bozuk sidecar önbellek sayılmaz (yeniden üretildi)", !c.FromCache);
            Check("Önbellekte .part dosyası kalmadı", Directory.GetFiles(_cache, "*.part.mp4").Length == 0);
        }

        // ---------- 20 / 21 ----------

        private static void EnsureBig()
        {
            if (_big != null && File.Exists(_big)) return;
            _big = Path.Combine(_work, "buyuk_1080p.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=1920x1080:rate=30 -f lavfi -i sine=frequency=440:sample_rate=48000 -t 10 -c:v libx264 -preset ultrafast -pix_fmt yuv420p -c:a aac " + Q(_big));
        }

        /// <summary>Bu test sürecinin KENDİ ffmpeg çocukları (G86: makinedeki başka ffmpeg'ler sayılmaz).</summary>
        private static int FfmpegProcessCount()
        {
            int me;
            using (Process self = Process.GetCurrentProcess()) me = self.Id;
            using (var searcher = new System.Management.ManagementObjectSearcher("SELECT ProcessId FROM Win32_Process WHERE Name='ffmpeg.exe' AND ParentProcessId=" + me.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            using (System.Management.ManagementObjectCollection c = searcher.Get())
                return c.Count;
        }

        private static void Step20Cancel()
        {
            EnsureBig();
            string dir = Path.Combine(_work, "cache_iptal");
            MediaImporter.CacheDirectory = dir;
            int before = FfmpegProcessCount();
            var cts = new CancellationTokenSource();
            double seen = 0;
            bool canceled = false;
            try
            {
                MediaImporter.Import(_big, new ActionProgress(v =>
                {
                    seen = v;
                    if (v > 0.2 && !cts.IsCancellationRequested) cts.Cancel();
                }), cts.Token);
            }
            catch (OperationCanceledException) { canceled = true; }
            Console.WriteLine("    iptal anındaki ilerleme >= " + Inv(seen, "F2"));
            Check("OperationCanceledException fırlatıldı", canceled);
            string[] left = Directory.Exists(dir) ? Directory.GetFileSystemEntries(dir) : new string[0];
            Check("Önbellek klasöründe .part/.mp4/.json yok", left.Length == 0, string.Join(", ", left));

            Thread.Sleep(500);
            int after = FfmpegProcessCount();
            Check("Yetim ffmpeg süreci yok", after <= before, "önce " + before + ", sonra " + after + " (yalnız bu testin çocukları)");
            // bilerek-boz: sayaç gerçekten kendi çocuğumuzu görüyor (hep 0 dönen bir sayaç yukarıdaki kontrolü boşuna geçirirdi)
            var psi = new ProcessStartInfo(FfmpegLocator.FfmpegPath, "-v error -f lavfi -i testsrc2=size=64x36:rate=30 -f null -") { UseShellExecute = false, CreateNoWindow = true };
            using (Process child = Process.Start(psi))
            {
                Thread.Sleep(300);
                int during = FfmpegProcessCount();
                try { child.Kill(); child.WaitForExit(5000); }
                catch (InvalidOperationException) { }
                Check("G86 bilerek-boz: çalışan kendi ffmpeg çocuğumuz sayılıyor", during == before + 1, "önce " + before + ", çalışırken " + during);
            }

            // Daha başlamadan iptal edilmiş belirteç
            var pre = new CancellationTokenSource();
            pre.Cancel();
            Check("Önceden iptal edilmiş belirteç -> OperationCanceledException", Throws<OperationCanceledException>(() => MediaImporter.Import(_big, null, pre.Token)));
        }

        private static void Step21Progress()
        {
            EnsureBig();
            MediaImporter.CacheDirectory = Path.Combine(_work, "cache_ilerleme");
            var values = new List<double>();
            ImportResult r = MediaImporter.Import(_big, new ActionProgress(v => { lock (values) values.Add(v); }));
            bool monotonic = true;
            for (int i = 1; i < values.Count; i++) if (values[i] < values[i - 1]) monotonic = false;
            var distinct = new HashSet<double>(values);
            Console.WriteLine("    " + values.Count + " rapor, " + distinct.Count + " farklı değer; ilk=" + (values.Count > 0 ? Inv(values[0], "F3") : "-")
                + " son=" + (values.Count > 0 ? Inv(values[values.Count - 1], "F3") : "-"));
            Check("İlerleme azalmıyor", monotonic);
            Check("Son değer 1.0", values.Count > 0 && values[values.Count - 1] == 1.0);
            Check("En az 5 farklı değer", distinct.Count >= 5, distinct.Count.ToString());
            double sec = r.Elapsed.TotalSeconds;
            Console.WriteLine("    1080p 10 sn CFR içe aktarma süresi: " + Inv(sec, "F2") + " sn" + (sec < 10 ? "" : "  (UYARI: hedef < 10 sn; paralel görevler yanıltabilir)"));
            Check("1080p kopya 1920x1080, 300 kare (±2)", r.WorkingInfo.DisplayWidth == 1920 && r.WorkingInfo.DisplayHeight == 1080 && Math.Abs(r.WorkingInfo.FrameCount.GetValueOrDefault() - 300) <= 2,
                r.WorkingInfo.DisplayWidth + "x" + r.WorkingInfo.DisplayHeight + " " + r.WorkingInfo.FrameCount);
        }

        // ---------- 22 ----------

        private static void Step22Sync()
        {
            MediaImporter.CacheDirectory = Path.Combine(_work, "cache_sync");
            ImportResult r = MediaImporter.Import(Path.Combine(_work, "sync_in.mp4"));
            string wc = r.WorkingCopyPath;
            FrameRate rate = r.WorkingInfo.Fps;
            int w = r.WorkingInfo.DisplayWidth, h = r.WorkingInfo.DisplayHeight;
            var buffer = new byte[w * h * 4];

            double videoTime = -1;
            using (var reader = new FrameReader(wc, w, h, rate, 0, r.WorkingInfo.ColorSpace))
            {
                long index = 0;
                while (reader.ReadFrame(buffer))
                {
                    if (MeanBrightness(buffer) > 128) { videoTime = reader.TimeOfFrame(index); break; }
                    index++;
                }
            }
            string silence = FfmpegText("-nostats -i " + Q(wc) + " -af silencedetect=n=-40dB:d=0.2 -f null -");
            Match m = Regex.Match(silence, @"silence_end:\s*(-?\d+(\.\d+)?)");
            double audioTime = m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : -1;
            double diff = Math.Abs(audioTime - videoTime);
            Console.WriteLine("    İlk beyaz kare = " + Inv(videoTime, "F4") + " sn, ses başlangıcı = " + Inv(audioTime, "F4") + " sn, fark = " + Inv(diff, "F4") + " sn");
            Check("Beyaz kare ve ses başlangıcı bulundu", videoTime >= 0 && audioTime >= 0);
            Check("|ses - görüntü| <= 0.034 sn", videoTime >= 0 && audioTime >= 0 && diff <= 0.034, Inv(diff, "F4"));
        }

        // ---------- 23 ----------

        private static void Step23HdrPng()
        {
            ImportResult r;
            if (!Imported.TryGetValue("hdr", out r)) { MediaImporter.CacheDirectory = _cache; r = MediaImporter.Import(Path.Combine(_work, "hdr.mp4")); }
            string png = Path.Combine(_work, "hdr_wc.png");
            MidFramePng(r.WorkingCopyPath, r.WorkingInfo.Duration.TotalSeconds / 2, png);
            Check("hdr_wc.png yazıldı", File.Exists(png) && new FileInfo(png).Length > 0);

            // Bilgi: kaynak turuncu (255,128,0) HLG'ydi; ton eşlemeden sonra orta piksel
            var buffer = new byte[r.WorkingInfo.DisplayWidth * r.WorkingInfo.DisplayHeight * 4];
            int[] px = ReadCenterPixel(r.WorkingCopyPath, r.WorkingInfo.DisplayWidth, r.WorkingInfo.DisplayHeight, buffer);
            Console.WriteLine("    hdr_wc.png: " + png + "  (orta piksel R,G,B = " + px[0] + "," + px[1] + "," + px[2] + ")");
        }

        // ---------- 24 ----------

        private static void Step24Bom()
        {
            var oldEncoding = Console.InputEncoding;
            bool oldFlag = FrameWriter.SkipStdinBomFix;
            try
            {
                try { Console.InputEncoding = new UTF8Encoding(true); }
                catch (IOException ex)
                {
                    Console.WriteLine("    Console.InputEncoding ayarlanamadı (konsol yok: " + ex.Message + ") — test atlandı");
                    Check("BOM yedeği (konsol olmadığından atlandı)", true);
                    return;
                }
                FrameWriter.SkipStdinBomFix = true;
                int preamble = Console.InputEncoding.GetPreamble().Length;
                Console.WriteLine("    InputEncoding BOM'lu: preamble=" + preamble + " bayt (BOM yazılırsa yedeğin atlaması gereken bayt sayısı)");

                string output = Path.Combine(_work, "bom.mp4");
                var rate = new FrameRate(10, 1);
                const int W = 160, H = 90;
                var buffer = new byte[W * H * 4];
                using (var writer = new FrameWriter(output, W, H, rate, null, 8))
                {
                    for (int i = 0; i < 10; i++)
                    {
                        byte r = (byte)(i * 25), g = (byte)(255 - i * 25), b = 100;
                        for (int p = 0; p < buffer.Length; p += 4) { buffer[p] = b; buffer[p + 1] = g; buffer[p + 2] = r; buffer[p + 3] = 255; }
                        writer.WriteFrame(buffer);
                    }
                    writer.Finish();
                }

                int good = 0;
                using (var reader = new FrameReader(output, W, H, rate))
                {
                    for (int i = 0; i < 10 && reader.ReadFrame(buffer); i++)
                    {
                        int o = ((H / 2) * W + W / 2) * 4;
                        int rr = buffer[o + 2], gg = buffer[o + 1], bb = buffer[o];
                        if (Math.Abs(rr - i * 25) <= 6 && Math.Abs(gg - (255 - i * 25)) <= 6 && Math.Abs(bb - 100) <= 6) good++;
                    }
                }
                Console.WriteLine("    " + good + "/10 kare rengi doğru"
                    + (preamble == 0 ? "  (NOT: .NET bu durumda BOM'u önsöz saymadı, test BOM üretmedi; yedek devreye girmedi, ham kareler yine de doğru)" : ""));
                Check("10/10 kare renkleri ±6 doğru (BOM yedeği)", good == 10, good + "/10");
            }
            finally
            {
                FrameWriter.SkipStdinBomFix = oldFlag;
                try { Console.InputEncoding = oldEncoding; } catch (IOException) { }
            }
        }

        // ---------- 25 ----------

        private static void Step25ReaderCtor()
        {
            ImportResult r;
            if (!Imported.TryGetValue("sar", out r)) { MediaImporter.CacheDirectory = _cache; r = MediaImporter.Import(Path.Combine(_work, "sar.mp4")); }
            string wc = r.WorkingCopyPath;
            int w = r.WorkingInfo.DisplayWidth, h = r.WorkingInfo.DisplayHeight;
            FrameRate fps = r.WorkingInfo.Fps;
            var a = new byte[w * h * 4];
            var b = new byte[w * h * 4];

            const int Runs = 6;
            long oldMs = 0, newMs = 0;
            for (int i = 0; i < Runs; i++)
            {
                var sw = Stopwatch.StartNew();
                using (var reader = new FrameReader(wc, w, h, fps, 0.0)) reader.ReadFrame(a);
                oldMs += sw.ElapsedMilliseconds;
                sw.Restart();
                using (var reader = new FrameReader(wc, w, h, fps, 0.0, r.WorkingInfo.ColorSpace)) reader.ReadFrame(b);
                newMs += sw.ElapsedMilliseconds;
            }
            Console.WriteLine("    ilk kareye kadar ortalama: eski ctor (ffprobe'lu) " + (oldMs / Runs) + " ms, yeni ctor " + (newMs / Runs) + " ms");
            bool same = true;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) { same = false; break; }
            Check("İlk kare iki ctor'da bayt bayt aynı", same);
            Check("Yeni ctor eski ctor'dan hızlı (ffprobe çalışmıyor)", newMs < oldMs, newMs + " ms vs " + oldMs + " ms");

            // Etiketsiz (null) kaynak: BT.709 varsayımı yine çalışır
            using (var reader = new FrameReader(wc, w, h, fps, 0.0, null))
                Check("sourceColorSpace null ile açılıyor", reader.ReadFrame(a));
        }

        // ---------- 26 ----------

        private static void Step26Real()
        {
            string dir = @"C:\Proje\testdata";
            if (!Directory.Exists(dir))
            {
                Console.WriteLine("    atlandı: " + dir + " yok (gerçek klip testi yapılmadı)");
                return;
            }
            var files = new List<string>();
            files.AddRange(Directory.GetFiles(dir, "*.mp4"));
            files.AddRange(Directory.GetFiles(dir, "*.mov"));
            if (files.Count == 0)
            {
                Console.WriteLine("    atlandı: " + dir + " içinde *.mp4 / *.mov yok");
                return;
            }
            MediaImporter.CacheDirectory = Path.Combine(_work, "cache_real");
            foreach (string f in files)
            {
                string name = Path.GetFileNameWithoutExtension(f);
                try
                {
                    VideoInfo src = VideoInfo.Probe(f);
                    Console.WriteLine("    " + Path.GetFileName(f) + " kaynak: " + Describe(src));
                    ImportResult r = MediaImporter.Import(f);
                    Console.WriteLine("      plan: " + r.Plan.Reason + "  (" + Inv(r.Elapsed.TotalSeconds, "F1") + " sn)");
                    Console.WriteLine("      kopya: " + Describe(r.WorkingInfo));
                    string png = Path.Combine(_work, "real_" + name + ".png");
                    MidFramePng(r.WorkingCopyPath, r.WorkingInfo.Duration.TotalSeconds / 2, png);
                    Console.WriteLine("      orta kare: " + png);
                    Check(Path.GetFileName(f) + ": içe aktarma + doğrulama + PNG", File.Exists(png));
                }
                catch (Exception ex)
                {
                    Fail(Path.GetFileName(f) + " içe aktarma", ex.GetType().Name + ": " + ex.Message);
                }
            }
        }
    }
}
