using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace RenderSandbox
{
    /// <summary>
    /// Render katmanının (Renderer, RenderService, vfxcli) konsol testi. Argümansız çalışır, çıktıyı %TEMP%\RenderSandbox'a yazar.
    /// Her kontrol GEÇTİ/KALDI yazar; sonda "TÜM KONTROLLER GEÇTİ", çıkış kodu 0/1.
    /// </summary>
    internal static partial class Program
    {
        private static int _failed;
        private static int _passed;
        private static int _sabotageChecks;   // G39: adı "bilerek-boz:" ile başlayan kontroller
        private static string _dir;
        private static readonly IEffectSource Effects = new BuiltInEffectSource();

        private sealed class Media
        {
            public string Path;
            public int Width, Height;
            public long DurationMs;
            public FrameRate Fps;
            public bool HasAudio;
        }

        private sealed class ListProgress : IProgress<double>
        {
            public readonly List<double> Values = new List<double>();
            public Action<double> OnReport;
            public void Report(double value) { Values.Add(value); if (OnReport != null) OnReport(value); }
        }

        private static int Main()
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006)
            Console.OutputEncoding = new UTF8Encoding(false);
            _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RenderSandbox");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            Directory.CreateDirectory(_dir);
            MediaImporter.CacheDirectory = System.IO.Path.Combine(_dir, "cache");
            Console.WriteLine("Çalışma klasörü: " + _dir + "  (çalışma kopyası önbelleği: " + MediaImporter.CacheDirectory + ")");

            try
            {
                // Geliştirme kolaylığı: RENDERSANDBOX_ONLY=G54 yalnız G54 grubunu koşar (check.ps1 bunu ayarlamaz: hepsi koşar)
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G54") { T28_G54(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "K1") { T_K1_TransitionParity(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G58") { T_G58_MultiPass(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G51") { T_G51_Factory(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G53") { T_G53_Transitions(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G53SPEED") { T_G53_SpeedOnly(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G63") { T_G63_Key(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G44") { T_G44_Render(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G59") { T_G59_Generators(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G42") { T_G42_Render(); T_G42_MixSpeed(); T_G42_PreviewLatency(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G68") { T_G68_ClipTime(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G82") { T_G82_Fonts(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G83") { T_G83_Alpha(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G100") { T_G100_Frames(); goto Summary; }
                if (Environment.GetEnvironmentVariable("RENDERSANDBOX_ONLY") == "G101") { T_G101_MotionBlur(); goto Summary; }
                Media m = MakeMedia("main", "testsrc2=size=1280x720:rate=30:duration=4", true);
                T01_EmptyDoc(m);
                T02_Determinism(m);
                T03_Timing(m);
                T04_Flash(m);
                T05_MixZero(m);
                T06_Order(m);
                T07_Cache(m);
                T08_Errors(m);
                T09_Png(m);
                string mp4 = T10_Export(m);
                T11_PreviewEqualsOutput(m, mp4);
                T12_AvSync();
                T13_Cancel(m);
                T14_Cli(m);
                T15_Performance();
                T16_Scrub();
                T17_ThumbnailSource(m);
                T18_CliScenesGif();
                T19_ReadFailures(m);
                T20_Compose();
                T21_Determinism();
                T22_ImageAlpha();
                T23_LinearLight();
                T24_LinearMeasure();
                T25_ComposedExport();
                T26_FastPathAndPreview(m);
                T27_LinearBeforeAfter();
                T28_G54();
                T_G42_Render();
                T_G42_MixSpeed();
                T_G42_PreviewLatency();
                T_G43c_Hidden();
                T_G44_Render();
                T_G57B_Blend();
                T_G58_MultiPass();
                T_G51_Factory();
                T_G60_Modulator();
                T_G53_Transitions();
                T_K1_TransitionParity();
                T_G63_Key();
                T_G59_Generators(); // G59 üretici katman
                T_G52_Port(); // G52 shaders.com taşıması
                T_G68_ClipTime();
                T_G69_Hit(); // G69 darbe karesi, Çizgi roman yazısı
                T_G82_Fonts(); // G82 eksik harf
                T_G83_Alpha(); // G83 şeffaf video + PNG dizisi
                T_G100_Frames(); // G100 kare doğruluğu
                T_G101_MotionBlur(); // G101 hareket bulanıklığı
            }
            catch (Exception ex)
            {
                Check("beklenmeyen istisna", false, ex.ToString());
            }

            Summary:
            Console.WriteLine();
            Console.WriteLine("bilerek-boz kontrolü: " + _sabotageChecks + " koştu");
            if (_failed == 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ (" + _passed + ")"); return 0; }
            Console.WriteLine(_failed + " KONTROL KALDI (" + _passed + " geçti)");
            return 1;
        }

        // ---------------------------------------------------------------- Yardımcılar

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

        /// <summary>ffmpeg'i çalıştırır (stderr asenkron okunur); çıkış kodu 0 değilse istisna.</summary>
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
                if (p.ExitCode != 0) throw new InvalidOperationException("ffmpeg başarısız (" + p.ExitCode + "): " + err + "  args: " + args);
            }
        }

        /// <summary>lavfi kaynağından test videosu üretir ve MediaImporter ile çalışma kopyasına çevirir.</summary>
        private static Media MakeMedia(string name, string lavfiVideo, bool withAudio)
        {
            string src = System.IO.Path.Combine(_dir, name + "_src.mp4");
            string args = "-f lavfi -i \"" + lavfiVideo + "\"";
            if (withAudio) args += " -f lavfi -i \"sine=frequency=440:duration=10\" -c:a aac -shortest";
            args += " -c:v libx264 -pix_fmt yuv420p \"" + src + "\"";
            Ffmpeg(args);
            return Import(src);
        }

        private static Media Import(string src)
        {
            ImportResult r = MediaImporter.Import(src);
            VideoInfo i = r.WorkingInfo;
            return new Media
            {
                Path = r.WorkingCopyPath,
                Width = i.DisplayWidth,
                Height = i.DisplayHeight,
                DurationMs = (long)Math.Round(i.Duration.TotalMilliseconds),
                Fps = i.Fps,
                HasAudio = i.HasAudio
            };
        }

        private static ProjectDocument MakeDoc(Media m, IEffectSource effects, params string[] commands)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(m.Fps), effects, null, 1);
            CommandResult r = s.Execute("setMedia", new JObject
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

        private static ProjectDocument MakeDoc(Media m, params string[] commands) { return MakeDoc(m, Effects, commands); }

        private static string Add(string effect, long startMs, string extra = null)
        {
            return "{\"command\":\"addEffect\",\"args\":{\"effect\":\"" + effect + "\",\"startMs\":" + startMs + (extra != null ? "," + extra : "") + "}}";
        }

        private static string Shake30(long startMs) { return Add("shake", startMs, "\"seed\":4242,\"params\":{\"amplitude\":30}"); }

        /// <summary>Çalışma kopyasının frameIndex'inci karesini (efektsiz) okur.</summary>
        private static byte[] ReadFrame(string path, int w, int h, FrameRate fps, long frameIndex)
        {
            var buf = new byte[w * h * 4];
            using (var r = new FrameReader(path, w, h, fps, TimeMap.MsOfFrame(fps, frameIndex) / 1000.0, "bt709"))
                if (!r.ReadFrame(buf)) throw new InvalidOperationException("kare okunamadı: " + frameIndex + " " + r.LastError);
            return buf;
        }

        private static byte[] RenderOne(Renderer r, byte[] input, int w, int h, long frame)
        {
            var o = new byte[input.Length];
            r.RenderFrame(input, o, w, h, frame);
            return o;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>Ortalama mutlak bayt farkı (0–255 ölçeği).</summary>
        private static double Mad(byte[] a, byte[] b)
        {
            long sum = 0;
            for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
            return (double)sum / a.Length;
        }

        private static double MeanLuma(byte[] bgra)
        {
            double sum = 0;
            int n = bgra.Length / 4;
            for (int i = 0; i < bgra.Length; i += 4) sum += 0.114 * bgra[i] + 0.587 * bgra[i + 1] + 0.299 * bgra[i + 2];
            return sum / n;
        }

        private static byte[] Render(ProjectDocument doc, Media m, long frame, byte[] input)
        {
            using (var r = new Renderer(Effects))
            {
                r.Prepare(doc);
                return RenderOne(r, input, m.Width, m.Height, frame);
            }
        }

        // ---------------------------------------------------------------- Kontroller

        private static void T01_EmptyDoc(Media m)
        {
            Section("1) Boş belge: çıktı girdiyle bayt bayt aynı");
            byte[] input = ReadFrame(m.Path, m.Width, m.Height, m.Fps, 31);
            byte[] output = Render(MakeDoc(m), m, 31, input);
            Check("boş belge → RenderFrame çıktısı = girdi", Same(input, output));
        }

        private static void T02_Determinism(Media m)
        {
            Section("2) Belirlenimlilik: iki ayrı Renderer, aynı çıktı");
            // shake+flash ikilisi kare 31 (≈1033 ms) anında aktif olsun diye 1000 ms'de başlar
            ProjectDocument doc = MakeDoc(m, Shake30(1000), Add("flash", 1000));
            byte[] input = ReadFrame(m.Path, m.Width, m.Height, m.Fps, 31);
            byte[] a = Render(doc, m, 31, input);
            byte[] b = Render(doc, m, 31, input);
            Check("iki Renderer, kare 31 → bayt bayt aynı", Same(a, b));
            Check("efektli çıktı girdiden farklı (test anlamlı)", !Same(a, input), "MAD=" + Inv(Mad(a, input)));

            string png = System.IO.Path.Combine(_dir, "frame31_fx.png");
            RenderFrameResult r = RenderService.RenderFrameToPng(doc, Effects, 1033, png);
            Check("frame31_fx.png yazıldı (RenderFrameToPng, 1033 ms = kare 31)", r.Ok && r.FrameIndex == 31 && File.Exists(png), string.Join("; ", r.Errors));
            Console.WriteLine("   PNG: " + png);
        }

        private static void T03_Timing(Media m)
        {
            Section("3) Zamanlama: shake startMs 1000 (zarf 40/0/300 exp)");
            ProjectDocument doc = MakeDoc(m, Add("shake", 1000, "\"seed\":4242"));
            using (var r = new Renderer(Effects))
            {
                r.Prepare(doc);
                byte[] in29 = ReadFrame(m.Path, m.Width, m.Height, m.Fps, 29);
                byte[] in31 = ReadFrame(m.Path, m.Width, m.Height, m.Fps, 31);
                byte[] in42 = ReadFrame(m.Path, m.Width, m.Height, m.Fps, 42);
                Check("kare 29 (≈967 ms, efektten önce) = girdi", Same(in29, RenderOne(r, in29, m.Width, m.Height, 29)));
                double mad = Mad(in31, RenderOne(r, in31, m.Width, m.Height, 31));
                Check("kare 31 (≈1033 ms) girdiden FARKLI (MAD=" + Inv(mad) + " > 1.0)", mad > 1.0);
                Check("kare 42 (1400 ms, zarf bitti) = girdi", Same(in42, RenderOne(r, in42, m.Width, m.Height, 42)));
            }
        }

        private static void T04_Flash(Media m)
        {
            Section("4) Flash: strength 0.85 #FFFFFF, zarf 33/0/250");
            ProjectDocument doc = MakeDoc(m, Add("flash", 1000,
                "\"params\":{\"strength\":0.85,\"color\":\"#FFFFFF\"},\"envelope\":{\"attackMs\":33,\"holdMs\":0,\"decayMs\":250,\"curve\":\"exp\"}"));
            byte[] input = ReadFrame(m.Path, m.Width, m.Height, m.Fps, 31);
            byte[] output = Render(doc, m, 31, input);
            double delta = MeanLuma(output) - MeanLuma(input);
            Check("kare 31 ortalama luma +" + Inv(delta) + " (en az +40)", delta >= 40);
        }

        private static void T05_MixZero(Media m)
        {
            Section("5) Mix 0 → çıktı girdiyle aynı");
            ProjectDocument doc = MakeDoc(m, Add("shake", 1000, "\"mix\":0"));
            byte[] input = ReadFrame(m.Path, m.Width, m.Height, m.Fps, 31);
            Check("mix=0 olan shake kare 31'de girdiyle aynı", Same(input, Render(doc, m, 31, input)));
        }

        private static void T06_Order(Media m)
        {
            Section("6) Sıra önemli: [shake, rgbsplit] ≠ [rgbsplit, shake]");
            // Not: shake (yalnız konum kaydırır) ile flash (yalnız piksel rengi karıştırır) matematiksel olarak YER DEĞİŞTİREBİLİR
            // (önce kaydır sonra boya = önce boya sonra kaydır), çıktı bayt bayt aynı çıkar. Sıranın etkisini göstermek için
            // ikisi de konuma bakan shake + rgbsplit çifti kullanılır: shake görüntüyü büyütüp kaydırır, rgbsplit'in kanal
            // ofsetini de büyütür (sıra tersine dönünce ofset büyümez).
            string shake = Add("shake", 1000, "\"seed\":4242,\"params\":{\"amplitude\":60}");
            string split = Add("rgbsplit", 1000, "\"params\":{\"shift\":40}");
            ProjectDocument a = MakeDoc(m, shake, split);
            // aynı iki öğe, moveItem ile ters sıraya alınır
            ProjectDocument b = MakeDoc(m, shake, split, "{\"command\":\"moveItem\",\"args\":{\"id\":\"fx_2\",\"toIndex\":0}}");
            Check("moveItem sonrası belge sırası [fx_2, fx_1]", b.EffectsTrack.Items[0].Id == "fx_2");
            byte[] input = ReadFrame(m.Path, m.Width, m.Height, m.Fps, 31);
            byte[] ra = Render(a, m, 31, input);
            byte[] rb = Render(b, m, 31, input);
            long diff = 0;
            for (int i = 0; i < ra.Length; i++) if (ra[i] != rb[i]) diff++;
            Check("kare 31'de iki sıra FARKLI (" + diff + " bayt, MAD=" + Inv(Mad(ra, rb)) + ")", diff > 0 && Mad(ra, rb) > 0.05);

            ProjectDocument c = MakeDoc(m, shake, Add("flash", 1000));
            ProjectDocument d = MakeDoc(m, shake, Add("flash", 1000), "{\"command\":\"moveItem\",\"args\":{\"id\":\"fx_2\",\"toIndex\":0}}");
            Console.WriteLine("   (bilgi) shake+flash çifti sıradan bağımsız mı: " + (Same(Render(c, m, 31, input), Render(d, m, 31, input)) ? "evet, bayt bayt aynı" : "hayır"));
        }

        private static void T07_Cache(Media m)
        {
            Section("7) Önbellek: yeniden derleme yok, ısınmış Prepare hızlı");
            ProjectDocument doc = MakeDoc(m, Shake30(1000), Add("flash", 1000));
            using (var r = new Renderer(Effects))
            {
                r.Prepare(doc);
                int first = r.CompileCount;
                r.Prepare(doc);
                Check("aynı belgeyle 2. Prepare → CompileCount artmadı (" + first + " → " + r.CompileCount + ")", first == 2 && r.CompileCount == first);
            }

            var cmds = new List<string>();
            for (int i = 0; i < 50; i++) cmds.Add(Add(i % 2 == 0 ? "shake" : "flash", i * 20));
            ProjectDocument big = MakeDoc(m, cmds.ToArray());
            using (var r = new Renderer(Effects))
            {
                r.Prepare(big);   // ısındır
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < 20; i++) r.Prepare(big);
                sw.Stop();
                double ms = sw.Elapsed.TotalMilliseconds / 20;
                Check("50 öğeli belgede ısınmış Prepare ortalama " + Inv(ms) + " ms (< 5)", ms < 5.0);
                Check("50 öğe hâlâ yalnız 2 derleme", r.CompileCount == 2, "CompileCount=" + r.CompileCount);
            }
        }

        private static void T08_Errors(Media m)
        {
            Section("8) Hatalar: bilinmeyen efekt, derleme hatası");
            ProjectDocument good = MakeDoc(m, Add("shake", 1000), Add("flash", 1000));
            JObject json = JObject.Parse(good.ToJson());
            int fxTrack = json["tracks"].Select((t, i) => new { t, i }).First(x => (string)x.t["kind"] == "effects").i;   // v2: video izi 0, effects izi 1
            json["tracks"][fxTrack]["items"][0]["effect"] = "shak";   // elle düzenleme gibi
            ProjectLoadResult loaded = ProjectDocument.Parse(json.ToString());
            Check("elle düzenlenmiş belge ayrıştırılır", loaded.Success, string.Join("; ", loaded.Errors));
            using (var r = new Renderer(Effects))
            {
                RenderPrepareResult p = r.Prepare(loaded.Document);
                EngineError e = p.Errors.FirstOrDefault();
                Check("UNKNOWN_EFFECT raporlandı, hint 'shake' içeriyor, path items[0].effect",
                    e != null && e.Code == "UNKNOWN_EFFECT" && e.Hint != null && e.Hint.Contains("shake") && e.Path == "tracks[" + fxTrack + "].items[0].effect",
                    e == null ? "hata yok" : e.ToString());
                Check("diğer öğe (flash) yine zincirde: ActiveItemCount=1", p.ActiveItemCount == 1 && !p.Ok);
                byte[] input = ReadFrame(m.Path, m.Width, m.Height, m.Fps, 31);
                Check("hatalı belge yine de render edilir (flash uygulandı)", !Same(input, RenderOne(r, input, m.Width, m.Height, 31)));
            }

            // Derlenmeyen kullanıcı efekti
            string fxDir = System.IO.Path.Combine(_dir, "fx");
            Directory.CreateDirectory(fxDir);
            string[] lines =
            {
                "/*{",
                "  \"schemaVersion\": 1,",
                "  \"code\": \"bad\",",
                "  \"name\": \"Bozuk\",",
                "  \"category\": \"Test\",",
                "  \"description\": \"Derlenmeyen deneme efekti.\",",
                "  \"blend\": \"normal\",",
                "  \"envelope\": { \"attackMs\": 40, \"holdMs\": 0, \"decayMs\": 300, \"curve\": \"exp\" }",
                "}*/",
                "uniform shader image;",
                "half4 main(float2 p) {",
                "    return image.eval(p + nonexistent_name);",
                "}"
            };
            File.WriteAllText(System.IO.Path.Combine(fxDir, "bad.sksl"), string.Join("\n", lines), new UTF8Encoding(false));
            File.WriteAllText(System.IO.Path.Combine(fxDir, "broken.sksl"), "bu bir efekt değil", new UTF8Encoding(false));
            int expectedLine = Array.FindIndex(lines, l => l.Contains("nonexistent_name")) + 1;

            var dirSource = new DirectoryEffectSource(fxDir);
            Check("DirectoryEffectSource: bad yüklendi, broken LoadErrors'ta", dirSource.Codes.Contains("user/bad") && dirSource.LoadErrors.Any(x => x.StartsWith("broken.sksl:")),
                string.Join(" | ", dirSource.LoadErrors));
            var composite = new CompositeEffectSource(Effects, dirSource);
            ProjectDocument withBad = MakeDoc(m, composite, Add("user/bad", 1000), Add("flash", 1000));
            using (var r = new Renderer(composite))
            {
                RenderPrepareResult p = r.Prepare(withBad);
                EngineError e = p.Errors.FirstOrDefault();
                Check("COMPILE_ERROR, message'da 'Satır " + expectedLine + "'",
                    e != null && e.Code == "COMPILE_ERROR" && e.Message.Contains("Satır " + expectedLine + ":"), e == null ? "hata yok" : e.Message);
                int c1 = r.CompileCount;
                r.Prepare(withBad);
                Check("derleme hatası da önbellekte: yeniden derlenmedi", r.CompileCount == c1);
            }

            // Export hatalı belgeyle başlamaz
            ExportResult ex = RenderService.Export(withBad, composite, new ExportOptions { OutputPath = System.IO.Path.Combine(_dir, "nope.mp4"), MaxHeight = 180 }, null, CancellationToken.None);
            Check("Export: efekt hatası varsa yapılmaz (Ok=false, PrepareErrors dolu, dosya yok)",
                !ex.Ok && ex.PrepareErrors.Count == 1 && !File.Exists(System.IO.Path.Combine(_dir, "nope.mp4")));
        }

        private static void T09_Png(Media m)
        {
            Section("9) RenderFrameToPng boyutları");
            ProjectDocument doc = MakeDoc(m, Add("shake", 1000));
            string full = System.IO.Path.Combine(_dir, "png_full.png");
            string small = System.IO.Path.Combine(_dir, "png_360.png");
            RenderFrameResult a = RenderService.RenderFrameToPng(doc, Effects, 1033, full);
            RenderFrameResult b = RenderService.RenderFrameToPng(doc, Effects, 1033, small, 360);
            int[] sa = PngSize(full), sb = PngSize(small);
            Check("tam boy PNG " + sa[0] + "x" + sa[1] + " (1280x720)", a.Ok && sa[0] == 1280 && sa[1] == 720);
            Check("--height 360 PNG " + sb[0] + "x" + sb[1] + " (640x360)", b.Ok && sb[0] == 640 && sb[1] == 360);
            RenderFrameResult noMedia = RenderService.RenderFrameToPng(MakeEmptyNoMedia(), Effects, 0, small);
            Check("medya yok → NO_MEDIA", !noMedia.Ok && noMedia.Errors[0].Code == "NO_MEDIA");
        }

        private static ProjectDocument MakeEmptyNoMedia() { return ProjectDocument.CreateEmpty(new FrameRate(30, 1)); }

        private static int[] PngSize(string path)
        {
            using (SKBitmap bmp = SKBitmap.Decode(path)) return new[] { bmp.Width, bmp.Height };
        }

        private static string T10_Export(Media m)
        {
            Section("10) Export (shake+flash, 4 sn)");
            ProjectDocument doc = MakeDoc(m, Shake30(1000), Add("flash", 1000));
            string mp4 = System.IO.Path.Combine(_dir, "export.mp4");
            var progress = new ListProgress();
            ExportResult r = RenderService.Export(doc, Effects, new ExportOptions { OutputPath = mp4 }, progress, CancellationToken.None);
            Check("Export başarılı", r.Ok && File.Exists(mp4), string.Join("; ", r.Errors));
            VideoInfo info = VideoInfo.Probe(mp4);
            long frames = info.FrameCount ?? (long)Math.Round(info.Duration.TotalSeconds * 30);
            Check("mp4 " + info.Width + "x" + info.Height + " @ " + info.Fps, info.Width == 1280 && info.Height == 720 && info.Fps == new FrameRate(30, 1));
            Check("kare sayısı " + frames + " (120 ±1; yazılan " + r.FramesWritten + ")", Math.Abs(frames - 120) <= 1 && Math.Abs(r.FramesWritten - 120) <= 1);
            Check("ses var", info.HasAudio);
            bool monotone = true;
            for (int i = 1; i < progress.Values.Count; i++) if (progress.Values[i] < progress.Values[i - 1]) monotone = false;
            int distinct = progress.Values.Distinct().Count();
            Check("ilerleme azalmıyor, son 1.0, " + distinct + " farklı değer (≥ 5)",
                monotone && progress.Values.Count > 0 && progress.Values.Last() == 1.0 && distinct >= 5,
                "değerler: " + string.Join(",", progress.Values.Select(Inv)));
            Console.WriteLine("   Export hızı: " + Inv(r.FramesPerSecond) + " kare/sn (" + Inv(r.Elapsed.TotalSeconds) + " sn)");
            return mp4;
        }

        private static void T11_PreviewEqualsOutput(Media m, string mp4)
        {
            Section("11) Önizleme = çıktı");
            ProjectDocument doc = MakeDoc(m, Shake30(1000), Add("flash", 1000));
            byte[] input = ReadFrame(m.Path, m.Width, m.Height, m.Fps, 31);
            byte[] preview = Render(doc, m, 31, input);
            byte[] fromMp4 = ReadFrame(mp4, m.Width, m.Height, m.Fps, 31);
            double mad = Mad(preview, fromMp4);
            Check("önizleme karesi ile mp4 karesi arasında MAD=" + Inv(mad) + " (< 3.0)", mad < 3.0);
            string png = System.IO.Path.Combine(_dir, "export_frame31.png");
            RenderService.WritePng(fromMp4, m.Width, m.Height, png);
            Console.WriteLine("   PNG: " + png);
        }

        private static void T12_AvSync()
        {
            Section("12) A/V senkronu: beyaz kare t=1.000 + bip t=1.000");
            string src = System.IO.Path.Combine(_dir, "sync_src.mp4");
            Ffmpeg("-f lavfi -i \"color=c=black:s=320x240:r=30:d=3,drawbox=x=0:y=0:w=iw:h=ih:color=white:t=fill:enable='gte(t,1)'\" "
                + "-f lavfi -i \"aevalsrc='if(gte(t,1),0.8*sin(2*PI*1000*t),0)':s=48000:d=3\" "
                + "-c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"" + src + "\"");
            Media sm = Import(src);
            ProjectDocument doc = MakeDoc(sm);
            string outPath = System.IO.Path.Combine(_dir, "sync_out.mp4");
            ExportResult r = RenderService.Export(doc, Effects, new ExportOptions { OutputPath = outPath }, null, CancellationToken.None);
            Check("efektsiz Export başarılı", r.Ok && File.Exists(outPath), string.Join("; ", r.Errors));

            // Görüntü: ilk beyaz kare (ortalama luma > 128)
            VideoInfo info = VideoInfo.Probe(outPath);
            int w = info.DisplayWidth, h = info.DisplayHeight;
            long whiteFrame = -1;
            var buf = new byte[w * h * 4];
            using (var rd = new FrameReader(outPath, w, h, info.Fps, 0, "bt709"))
            {
                long i = 0;
                while (rd.ReadFrame(buf)) { if (MeanLuma(buf) > 128) { whiteFrame = i; break; } i++; }
            }
            double videoT = whiteFrame < 0 ? -1 : info.Fps.TimeOfFrame(whiteFrame);

            // Ses: çıktıyı 48 kHz mono s16le'ye çöz, genliği eşiği aşan ilk örnek (yöntem: ham PCM okuma)
            double audioT = FirstLoudSampleSeconds(outPath);
            double diff = Math.Abs(videoT - audioT);
            Check("ilk beyaz kare t=" + Inv(videoT) + " sn, ses başlangıcı t=" + Inv(audioT) + " sn, fark " + Inv(diff * 1000) + " ms (≤ 34)",
                whiteFrame >= 0 && audioT >= 0 && diff <= 0.034);
        }

        private static double FirstLoudSampleSeconds(string path)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfmpegPath,
                "-v error -i \"" + path + "\" -vn -ac 1 -ar 48000 -f s16le pipe:1")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            var ms = new MemoryStream();
            using (Process p = Process.Start(psi))
            {
                p.ErrorDataReceived += (s, e) => { };
                p.BeginErrorReadLine();
                p.StandardOutput.BaseStream.CopyTo(ms);
                p.WaitForExit();
            }
            byte[] pcm = ms.ToArray();
            for (int i = 0; i + 1 < pcm.Length; i += 2)
            {
                short s = (short)(pcm[i] | (pcm[i + 1] << 8));
                if (Math.Abs((int)s) > 8000) return (i / 2) / 48000.0;
            }
            return -1;
        }

        /// <summary>Bu sürecin çocuğu olan ffmpeg.exe sayısı (paralel başka ffmpeg'ler sayımı bozmasın).</summary>
        private static int MyFfmpegChildren()
        {
            int me = Process.GetCurrentProcess().Id;
            using (var searcher = new ManagementObjectSearcher("SELECT ProcessId FROM Win32_Process WHERE Name='ffmpeg.exe' AND ParentProcessId=" + me.ToString(CultureInfo.InvariantCulture)))
            using (ManagementObjectCollection c = searcher.Get())
                return c.Count;
        }

        private static void T13_Cancel(Media m)
        {
            Section("13) İptal: %25'te dur, dosya ve ffmpeg kalmasın");
            ProjectDocument doc = MakeDoc(m, Shake30(1000), Add("flash", 1000));
            string mp4 = System.IO.Path.Combine(_dir, "cancel.mp4");
            Check("başlangıçta bu sürecin ffmpeg çocuğu yok", MyFfmpegChildren() == 0);
            int during = 0;
            using (var cts = new CancellationTokenSource())
            {
                var progress = new ListProgress();
                progress.OnReport = v =>
                {
                    if (v >= 0.25 && !cts.IsCancellationRequested) { during = MyFfmpegChildren(); cts.Cancel(); }
                };
                bool cancelled = false;
                try { RenderService.Export(doc, Effects, new ExportOptions { OutputPath = mp4 }, progress, cts.Token); }
                catch (OperationCanceledException) { cancelled = true; }
                Check("OperationCanceledException fırlatıldı", cancelled);
            }
            Check("iptal anında 2 ffmpeg (okuyucu + yazıcı) çalışıyordu: " + during, during == 2);
            Check("yarım çıktı dosyası silindi", !File.Exists(mp4));
            int after = -1;
            for (int i = 0; i < 30; i++) { after = MyFfmpegChildren(); if (after == 0) break; Thread.Sleep(100); }
            Check("yetim ffmpeg yok (" + after + ")", after == 0);
        }

        // ---------------------------------------------------------------- vfxcli

        private sealed class CliResult
        {
            public int Code;
            public string Out;
            public string Err;
        }

        private static CliResult Cli(string args, string stdin = null)
        {
            string exe = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vfxcli.exe");
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = stdin != null,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false)
            };
            var err = new StringBuilder();
            using (Process p = Process.Start(psi))
            {
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
                p.BeginErrorReadLine();
                if (stdin != null)
                {
                    byte[] bytes = new UTF8Encoding(false).GetBytes(stdin);
                    p.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                    p.StandardInput.Close();
                }
                string stdout = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return new CliResult { Code = p.ExitCode, Out = stdout, Err = err.ToString() };
            }
        }

        private static string Q(string path) { return "\"" + path + "\""; }

        private static void T14_Cli(Media m)
        {
            Section("14) vfxcli uçtan uca");
            string srcVideo = System.IO.Path.Combine(_dir, "main_src.mp4");
            string proj = System.IO.Path.Combine(_dir, "cli.vfxproj");
            string cache = System.IO.Path.Combine(_dir, "cache");

            CliResult n = Cli("new " + Q(proj) + " " + Q(srcVideo) + " --cache-dir " + Q(cache));
            Check("new → çıkış 0, proje dosyası var", n.Code == 0 && File.Exists(proj), n.Out + n.Err);
            JObject projJson = File.Exists(proj) ? SafeParse(File.ReadAllText(proj, Encoding.UTF8)) : null;
            string sourcePath = projJson == null ? null : (string)projJson.SelectToken("media[0].sourcePath");
            Check("new → .vfxproj'da media.sourcePath = girdi videonun tam yolu", sourcePath == System.IO.Path.GetFullPath(srcVideo), sourcePath ?? "(yok)");
            CliResult n2 = Cli("new " + Q(proj) + " " + Q(srcVideo) + " --cache-dir " + Q(cache));
            Check("new (dosya var, --force yok) → çıkış 1", n2.Code == 1 && n2.Out.Contains("--force"));

            string two = "[" + Add("shake", 1000, "\"seed\":4242") + "," + Add("flash", 1000) + "]";
            CliResult a = Cli("apply " + Q(proj) + " -", two);
            JObject aj = SafeParse(a.Out);
            Check("apply (shake + flash, stdin) → çıkış 0, createdIds [fx_1, fx_2]",
                a.Code == 0 && aj != null && string.Join(",", aj["createdIds"].Select(t => (string)t)) == "fx_1,fx_2", a.Out + a.Err);

            CliResult d = Cli("describe " + Q(proj));
            Check("describe 'fx_1 shake' içeriyor", d.Code == 0 && d.Out.Contains("fx_1 shake"), d.Out);

            string png = System.IO.Path.Combine(_dir, "cli_frame.png");
            CliResult f = Cli("frame " + Q(proj) + " --at 1033 --out " + Q(png));
            Check("frame --at 1033 → çıkış 0, PNG var", f.Code == 0 && File.Exists(png), f.Out + f.Err);

            string mp4 = System.IO.Path.Combine(_dir, "cli_360.mp4");
            CliResult r = Cli("render " + Q(proj) + " --out " + Q(mp4) + " --height 360");
            VideoInfo vi = File.Exists(mp4) ? VideoInfo.Probe(mp4) : null;
            Check("render --height 360 → çıkış 0, mp4 640x360", r.Code == 0 && vi != null && vi.Width == 640 && vi.Height == 360, r.Out + r.Err);
            Check("render ilerlemeyi stderr'e '%NN' satırları olarak yazdı", r.Err.Contains("%100") && r.Err.Contains("%"));

            string bad = "{\"command\":\"addEffect\",\"args\":{\"effect\":\"shak\",\"startMs\":500}}";
            CliResult ba = Cli("apply " + Q(proj) + " -", bad);
            JObject bj = SafeParse(ba.Out);
            JToken err0 = bj == null ? null : bj["errors"].FirstOrDefault();
            Check("apply 'shak' → çıkış 1, UNKNOWN_EFFECT, hint 'shake'",
                ba.Code == 1 && err0 != null && (string)err0["code"] == "UNKNOWN_EFFECT" && ((string)err0["hint"] ?? "").Contains("shake"), ba.Out);
            CliResult dry = Cli("apply " + Q(proj) + " - --dry-run", Add("shake", 2000));
            CliResult d2 = Cli("describe " + Q(proj));
            Check("apply --dry-run kaydetmez (zincir hâlâ 2 efekt)", dry.Code == 0 && d2.Out.Contains("Efekt zinciri (2)"), d2.Out);

            CliResult u = Cli("rendr");
            Check("bilinmeyen alt komut 'rendr' → çıkış 2, 'render' önerisi", u.Code == 2 && (u.Out + u.Err).Contains("'render'"), u.Out + u.Err);

            CliResult c = Cli("commands");
            JArray ca = SafeParseArray(c.Out);
            Check("commands → geçerli JSON dizi, en az 29 komut (G42: setTrack)", c.Code == 0 && ca != null && ca.Count >= 29, ca == null ? c.Out : ca.Count.ToString());

            string fxDir = System.IO.Path.Combine(_dir, "cli_fx");
            Directory.CreateDirectory(fxDir);
            File.WriteAllText(System.IO.Path.Combine(fxDir, "e2e_tint.sksl"),
                "/*{\n  \"schemaVersion\": 1,\n  \"code\": \"e2e_tint\",\n  \"name\": \"Tint\",\n  \"category\": \"Test\",\n  \"description\": \"Kırmızıyı artırır.\",\n"
                + "  \"blend\": \"normal\",\n  \"envelope\": { \"attackMs\": 40, \"holdMs\": 0, \"decayMs\": 300, \"curve\": \"exp\" }\n}*/\n"
                + "uniform shader image;\nuniform float uEnv;\nhalf4 main(float2 p) {\n    half4 c = image.eval(p);\n    c.r = half(min(1.0, c.r + 0.5 * uEnv));\n    return c;\n}\n",
                new UTF8Encoding(false));
            CliResult cat = Cli("catalog --effects-dir " + Q(fxDir));
            JArray catArr = SafeParseArray(cat.Out);
            Check("catalog --effects-dir → 'user/e2e_tint' var", cat.Code == 0 && catArr != null && catArr.Any(t => (string)t["code"] == "user/e2e_tint"), cat.Out);
        }

        // ---------------------------------------------------------------- 18) vfxcli scenes + GIF (G32)

        private static void T18_CliScenesGif()
        {
            Section("18) vfxcli scenes (--json, --add-markers, --place) + render --out .gif");
            // 3 parça × 1 sn (hareketli desen / renk çubukları / düz kırmızı) → kesmeler 1000 ve 2000 ms
            string src = System.IO.Path.Combine(_dir, "scenes_src.mp4");
            Ffmpeg("-f lavfi -i \"testsrc2=size=640x360:rate=30:duration=1\" -f lavfi -i \"smptebars=size=640x360:rate=30:duration=1\""
                + " -f lavfi -i \"color=c=red:size=640x360:rate=30:duration=1\" -filter_complex \"[0:v][1:v][2:v]concat=n=3:v=1[v]\" -map \"[v]\""
                + " -c:v libx264 -pix_fmt yuv420p \"" + src + "\"");
            string cache = System.IO.Path.Combine(_dir, "cache");
            string proj = System.IO.Path.Combine(_dir, "scenes.vfxproj");
            string fresh = System.IO.Path.Combine(_dir, "scenes_fresh.vfxproj");
            CliResult n = Cli("new " + Q(proj) + " " + Q(src) + " --cache-dir " + Q(cache));
            Check("new (3 sahneli video) → çıkış 0", n.Code == 0, n.Out + n.Err);
            File.Copy(proj, fresh, true);   // işaretsiz/efektsiz hâli: geri alma denemesi ve --place için

            // a) --json: [{atMs, score}]
            CliResult s = Cli("scenes " + Q(src) + " --json");
            JArray cuts = SafeParseArray(s.Out);
            bool two = s.Code == 0 && cuts != null && cuts.Count == 2;
            Check("scenes <video> --json → çıkış 0, 2 kesme", two, s.Out + s.Err);
            if (two)
                Check("kesmeler 1000 ± 40 ve 2000 ± 40 ms, score sayı",
                    Math.Abs((long)cuts[0]["atMs"] - 1000) <= 40 && Math.Abs((long)cuts[1]["atMs"] - 2000) <= 40
                    && cuts[0]["score"].Type == JTokenType.Float, cuts.ToString());
            CliResult sp = Cli("scenes " + Q(proj) + " --json");
            JArray pcuts = SafeParseArray(sp.Out);
            Check("scenes <proje> --json → projenin videosu taranır, 2 kesme", sp.Code == 0 && pcuts != null && pcuts.Count == 2, sp.Out + sp.Err);
            CliResult bad = Cli("scenes " + Q(src) + " --threshold 1.2");
            Check("--threshold 1.2 → çıkış 2, mesajda aralık 0.05–0.95", bad.Code == 2 && bad.Out.Contains("0.05") && bad.Out.Contains("0.95"), bad.Out);
            CliResult notProj = Cli("scenes " + Q(src) + " --add-markers");
            Check("--add-markers video ile → çıkış 2 (proje ister)", notProj.Code == 2, notProj.Out);

            // b) --add-markers: 2 işaret, tek Batch (revision 1; aynı komutlar tek Undo ile geri alınır)
            CliResult mk = Cli("scenes " + Q(proj) + " --add-markers");
            JObject mj = SafeParse(mk.Out);
            ProjectLoadResult after = ProjectFile.Load(proj);
            bool marked = mk.Code == 0 && mj != null && after.Success && after.Document.Markers.Count == 2;
            Check("--add-markers → çıkış 0, kayıtlı projede 2 işaret (label 'kesme')",
                marked && after.Document.Markers.TrueForAll(x => x.Label == "kesme"), mk.Out + mk.Err);
            if (marked)
            {
                Check("işaret anları kesme anlarıyla aynı", after.Document.Markers[0].AtMs == (long)mj["cuts"][0]["atMs"] && after.Document.Markers[1].AtMs == (long)mj["cuts"][1]["atMs"]);
                Check("tek Batch: revision 1, createdIds [mk_1, mk_2]",
                    (long)mj["revision"] == 1 && string.Join(",", mj["createdIds"].Select(t => (string)t)) == "mk_1,mk_2", mk.Out);
                var session = new EditorSession(ProjectFile.Load(fresh).Document, Effects);
                CommandResult replay = session.ExecuteBatch((JArray)mj["commands"]);
                bool undone = replay.Ok && session.Document.Markers.Count == 2 && session.Undo();
                Check("aynı komutlar tek geri alma adımı: 1 Undo → 0 işaret, geri alınacak başka adım yok",
                    undone && session.Document.Markers.Count == 0 && !session.CanUndo);
            }

            // c) --place flash: 2 öğe, startMs = kesme − 40
            string placed = System.IO.Path.Combine(_dir, "scenes_place.vfxproj");
            File.Copy(fresh, placed, true);
            CliResult pl = Cli("scenes " + Q(placed) + " --place flash");
            JObject pj = SafeParse(pl.Out);
            ProjectLoadResult pdoc = ProjectFile.Load(placed);
            List<EffectItem> items = pdoc.Success ? pdoc.Document.EffectsTrack.Items : new List<EffectItem>();
            bool placedOk = pl.Code == 0 && pj != null && items.Count == 2 && items.TrueForAll(i => i.Effect == "flash");
            Check("--place flash → çıkış 0, 2 flash öğesi", placedOk, pl.Out + pl.Err);
            if (placedOk)
                Check("startMs = kesme − 40 (" + items[0].StartMs + ", " + items[1].StartMs + ")",
                    items[0].StartMs == (long)pj["cuts"][0]["atMs"] - 40 && items[1].StartMs == (long)pj["cuts"][1]["atMs"] - 40);
            CliResult big = Cli("scenes " + Q(placed) + " --place flash --offset-ms -5000");
            ProjectLoadResult bdoc = ProjectFile.Load(placed);
            Check("--offset-ms -5000 → başlangıçlar 0'a kıstırıldı",
                big.Code == 0 && bdoc.Success && bdoc.Document.EffectsTrack.Items.Skip(2).All(i => i.StartMs == 0) && bdoc.Document.EffectsTrack.Items.Count == 4, big.Out);
            CliResult unk = Cli("scenes " + Q(placed) + " --place flsh");
            JObject uj = SafeParse(unk.Out);
            JToken ue = uj == null ? null : uj["errors"].FirstOrDefault();
            Check("--place flsh → çıkış 1, UNKNOWN_EFFECT, hint 'flash', proje değişmedi",
                unk.Code == 1 && ue != null && (string)ue["code"] == "UNKNOWN_EFFECT" && ((string)ue["hint"] ?? "").Contains("flash")
                && ProjectFile.Load(placed).Document.EffectsTrack.Items.Count == 4, unk.Out);

            // d) render --out .gif (proje: işaretli + 2 flash)
            string gif = System.IO.Path.Combine(_dir, "scenes.gif");
            int tempBefore = Directory.GetFiles(System.IO.Path.GetTempPath(), "vfxcli_gif_*.mp4").Length;
            CliResult g = Cli("render " + Q(placed) + " --out " + Q(gif) + " --fps 15 --width 320");
            JObject gj = SafeParse(g.Out);
            Check("render --out .gif → çıkış 0, GIF var", g.Code == 0 && gj != null && (bool)gj["ok"] && File.Exists(gif), g.Out + g.Err);
            if (File.Exists(gif))
            {
                VideoInfo gi = VideoInfo.Probe(gif);
                Check("GIF genişliği 320 (" + gi.Width + "x" + gi.Height + ")", gi.Width == 320 && gi.Height == 180);
            }
            Check("geçici mp4 silindi", Directory.GetFiles(System.IO.Path.GetTempPath(), "vfxcli_gif_*.mp4").Length <= tempBefore);
            CliResult gf = Cli("render " + Q(placed) + " --out " + Q(gif) + " --fps 60");
            Check("--fps 60 → çıkış 2, aralık 5–30", gf.Code == 2 && gf.Out.Contains("5–30"), gf.Out);
            CliResult mf = Cli("render " + Q(placed) + " --out " + Q(System.IO.Path.Combine(_dir, "x.mp4")) + " --fps 15");
            Check("mp4 çıktısında --fps → çıkış 2", mf.Code == 2, mf.Out);
        }

        private static JObject SafeParse(string text)
        {
            try { return JObject.Parse(text); } catch (Exception) { return null; }
        }

        private static JArray SafeParseArray(string text)
        {
            try { return JArray.Parse(text); } catch (Exception) { return null; }
        }

        /// <summary>
        /// Uzun koşu: 150 kare art arda. Windows güç kısması (EcoQoS) birkaç saniye sonra devreye girip kareleri 5–7 kat
        /// yavaşlatırdı; ilk 30 ile son 30 karenin ortalaması arasındaki oran ≤ 1.5 olmalı.
        /// </summary>
        private static void T15b_LongRun(ProjectDocument doc, Media hd, byte[] input)
        {
            var output = new byte[input.Length];
            var ms = new double[150];
            using (var r = new Renderer(Effects))
            {
                r.Prepare(doc);
                r.RenderFrame(input, output, hd.Width, hd.Height, 5); // ısınma
                for (int i = 0; i < ms.Length; i++)
                {
                    var sw = Stopwatch.StartNew();
                    r.RenderFrame(input, output, hd.Width, hd.Height, 5 + (i % 40));
                    sw.Stop();
                    ms[i] = sw.Elapsed.TotalMilliseconds;
                }
            }
            double first = 0, last = 0;
            for (int i = 0; i < 30; i++) { first += ms[i]; last += ms[ms.Length - 1 - i]; }
            first /= 30; last /= 30;
            double ratio = last / first;
            Console.WriteLine("   uzun koşu (150 kare): ilk 30 = " + Inv(first) + " ms, son 30 = " + Inv(last) + " ms, oran = " + Inv(ratio));
            // Oran yalnız VFX_PERF_STRICT=1 iken kapı; yoksa aşım uyarı olarak yazılır
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            if (ratio > 1.5 && !strict) Console.WriteLine("   UYARI (süreç kısılıyor olabilir): oran " + Inv(ratio) + " > 1.5");
            Check("uzun koşu oranı " + Inv(ratio) + " (sınır 1.5)", !strict || ratio <= 1.5);
        }

        private static void T15_Performance()
        {
            Section("15) Başarım (bilgi): 1920x1080, 3 efekt");
            Media hd = MakeMedia("hd", "testsrc2=size=1920x1080:rate=30:duration=2", true);
            string longEnv = "\"envelope\":{\"attackMs\":40,\"holdMs\":2000,\"decayMs\":300,\"curve\":\"exp\"}";
            ProjectDocument doc = MakeDoc(hd, Add("shake", 0, longEnv), Add("rgbsplit", 0, longEnv), Add("flash", 0, longEnv));
            byte[] input = ReadFrame(hd.Path, hd.Width, hd.Height, hd.Fps, 10);
            var output = new byte[input.Length];
            using (var r = new Renderer(Effects))
            {
                RenderPrepareResult p = r.Prepare(doc);
                r.RenderFrame(input, output, hd.Width, hd.Height, 5);   // ısınma (ilk kullanım)
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < 30; i++) r.RenderFrame(input, output, hd.Width, hd.Height, 5 + i);
                sw.Stop();
                double ms = sw.Elapsed.TotalMilliseconds / 30;
                Console.WriteLine("   " + hd.Width + "x" + hd.Height + ", " + p.ActiveItemCount + " efekt: " + Inv(ms) + " ms/kare (RenderFrame, okuma ve yazma hariç)");
                // Hız yalnız VFX_PERF_STRICT=1 iken kapı; yoksa aşım uyarı olarak yazılır (makine yüklü olabilir)
                bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
                if (ms > 150 && !strict) Console.WriteLine("   UYARI (yavaş, makine yüklü olabilir): " + Inv(ms) + " ms/kare > 150");
                Check("ms/kare " + Inv(ms) + " (sınır 150)", p.ActiveItemCount == 3 && (!strict || ms <= 150));
            }
            T15b_LongRun(doc, hd, input);
            string mp4 = System.IO.Path.Combine(_dir, "hd_export.mp4");
            ExportResult e = RenderService.Export(doc, Effects, new ExportOptions { OutputPath = mp4 }, null, CancellationToken.None);
            Console.WriteLine("   1080p Export (okuma + efekt + x264 + ses): " + Inv(e.FramesPerSecond) + " kare/sn");
            Check("1080p Export başarılı", e.Ok && File.Exists(mp4), string.Join("; ", e.Errors));
        }

        /// <summary>Koşul doğru olana kadar (en çok timeoutMs) bekler; geçen ms'yi döndürür, zaman aşımında -1.</summary>
        private static long WaitFor(Func<bool> cond, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (cond()) return sw.ElapsedMilliseconds;
                Thread.Sleep(1);
            }
            return cond() ? sw.ElapsedMilliseconds : -1;
        }

        private static void T16_Scrub()
        {
            Section("16) Sürükleyerek arama (scrub): 60 Seek / 1 sn, son istek kazanır");
            // Çalışma kopyası gibi sık anahtar kareli (-g 15) 20 sn'lik 720p test videosu
            string path = System.IO.Path.Combine(_dir, "scrub_20s.mp4");
            if (!File.Exists(path))
                Ffmpeg("-f lavfi -i \"testsrc2=size=1280x720:rate=30:duration=20\" -c:v libx264 -pix_fmt yuv420p -g 15 \"" + path + "\"");

            var fps = new FrameRate(30, 1);
            const long last = 599; // 20 sn × 30 kare − 1
            ProjectDocument empty = new EditorSession(ProjectDocument.CreateEmpty(fps), Effects, null, 1).Snapshot();
            using (var p = new PreviewPlayer(Effects))
            {
                p.SetDocument(empty);
                p.Open(path, fps, 1280, 720, 20000);
                p.Seek(last);
                long ready = WaitFor(() => p.CurrentFrame == last && p.FramesRendered > 0, 15000);
                Check("hazırlık: son kareye gidildi (kare " + p.CurrentFrame + ")", ready >= 0);
                Thread.Sleep(100);

                // a–d: sondan başa 1 sn'de 60 Seek (≈16–17 ms arayla)
                int restarts0 = p.ReaderRestarts;
                int rendered0 = p.FramesRendered;
                int targetOk = 0;
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < 60; i++)
                {
                    long frame = (long)Math.Round(last * (59 - i) / 59.0);
                    // Seek'i i. fare hareketinin zamanına (i × 1000/59 ms) kadar bekleyip gönder: Sleep(16) Windows'ta ~31 ms'ye yuvarlanır
                    while (sw.Elapsed.TotalMilliseconds < i * 1000.0 / 59) Thread.Yield();
                    p.Seek(frame);
                    if (p.TargetFrame == frame) targetOk++;
                }
                long dragMs = sw.ElapsedMilliseconds;
                int renderedDuring = p.FramesRendered - rendered0;
                long toZero = WaitFor(() => p.CurrentFrame == 0 && p.TargetFrame == 0, 10000);
                int restarts = p.ReaderRestarts - restarts0;
                Console.WriteLine("   Ölçüm: sürükleme " + dragMs + " ms; yeniden başlatma " + restarts + " (önce: 60); 0'a varış son Seek'ten "
                    + toZero + " ms sonra (önce: 4200 ms); sürüklerken çizilen kare " + renderedDuring);

                Check("a) her Seek'ten hemen sonra TargetFrame = istenen kare (" + targetOk + "/60)", targetOk == 60);

                bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
                if (toZero < 0 || toZero > 300)
                    if (!strict) Console.WriteLine("   UYARI (süreç kısılıyor ya da makine yüklü olabilir): 0'a varış " + toZero + " ms > 300");
                Check("b) son Seek'ten sonra kare 0'a " + toZero + " ms'de ulaştı (sınır 300, yalnız VFX_PERF_STRICT=1 iken kapı; hiç ulaşmama kapı)",
                    toZero >= 0 && (!strict || toZero <= 300));
                // Sayı süreyle sınırlı (1 sn / ~70 ms ≈ 14–15) ve makine hızına göre oynar; sınır ≤ 20: eski davranışa (60) göre hâlâ 3 kat iyileşme
                Check("c) ffmpeg yeniden başlatma artışı " + restarts + " (≤ 20; önce 60)", restarts <= 20);
                Check("d) sürüklerken çizilen kare " + renderedDuring + " (≥ 5): görüntü de değişiyor", renderedDuring >= 5);

                // e: 10 kare adımı bekleme olmadan → istenen kare birikir
                p.Seek(100);
                WaitFor(() => p.CurrentFrame == 100 && p.TargetFrame == 100, 5000);
                long start = p.TargetFrame;
                for (int i = 0; i < 10; i++) p.StepFrames(1);
                long targetNow = p.TargetFrame;
                long stepped = WaitFor(() => p.CurrentFrame == start + 10, 5000);
                Check("e) StepFrames(+1) × 10 → TargetFrame " + start + " → " + targetNow + " (beklenen " + (start + 10) + "), işlendikten sonra CurrentFrame " + p.CurrentFrame,
                    targetNow == start + 10 && stepped >= 0 && p.TargetFrame == start + 10);

                // f: oynarken Seek → oynatma yeni konumdan sürer
                p.Seek(100);
                WaitFor(() => p.CurrentFrame == 100, 5000);
                p.Play();
                Thread.Sleep(200);
                p.Seek(300);
                Thread.Sleep(400);
                long afterPlaySeek = p.CurrentFrame;
                bool playingStill = p.IsPlaying;
                p.Pause();
                Check("f) oynarken Seek(300) → 400 ms sonra CurrentFrame " + afterPlaySeek + " (> 300), oynatma sürüyor", afterPlaySeek > 300 && playingStill);
            }
        }

        // ---------------------------------------------------------------- 17) Küçük resim kaynağı (G23)

        /// <summary>ThumbnailRenderer'a istekleri verir; her anahtar için sonuç gelene kadar bekler (≤ timeoutMs). Sonuçlar "anahtar|S" biçiminde döner.</summary>
        private static Dictionary<string, ThumbnailResult> RunThumbs(ThumbnailRenderer tr, IList<ThumbnailRequest> requests, int timeoutMs, out long elapsedMs)
        {
            var got = new Dictionary<string, ThumbnailResult>();
            EventHandler<ThumbnailResult> handler = (s, r) => { lock (got) got[r.Key + "|" + (r.Loop ? "L" : "S")] = r; };
            tr.Ready += handler;
            var sw = Stopwatch.StartNew();
            foreach (ThumbnailRequest r in requests) tr.Request(r);
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                lock (got) if (got.Count >= requests.Count) break;
                Thread.Sleep(2);
            }
            elapsedMs = sw.ElapsedMilliseconds;
            tr.Ready -= handler;
            lock (got) return new Dictionary<string, ThumbnailResult>(got);
        }

        private static ThumbnailSource SourceOf(Media m, long atMs)
        {
            return new ThumbnailSource { VideoPath = m.Path, Fps = m.Fps, AtMs = atMs, MediaWidth = m.Width, MediaHeight = m.Height };
        }

        private static void T17_ThumbnailSource(Media m)
        {
            Section("17) Küçük resim kaynağı: açık videonun karesi");
            using (var tr = new ThumbnailRenderer(Effects))
            {
                long ms;
                const int W = 160, H = 90;
                var flash0 = new JObject { ["params"] = new JObject { ["strength"] = 0.0 } };

                // a) kaynaklı istek → videonun o anındaki ölçeklenmiş kare; örnek kareden farklı
                var reqs = new List<ThumbnailRequest>
                {
                    new ThumbnailRequest { Key = "kaynakli", EffectRef = "flash", Values = flash0, Width = W, Height = H, Source = SourceOf(m, 1000) },
                    new ThumbnailRequest { Key = "ornek", EffectRef = "flash", Values = flash0, Width = W, Height = H },
                    new ThumbnailRequest { Key = "ters", EffectRef = "invert", Width = W, Height = H, Source = SourceOf(m, 1000) }
                };
                Dictionary<string, ThumbnailResult> res = RunThumbs(tr, reqs, 15000, out ms);
                ThumbnailResult withSrc = res.ContainsKey("kaynakli|S") ? res["kaynakli|S"] : null;
                ThumbnailResult sample = res.ContainsKey("ornek|S") ? res["ornek|S"] : null;
                ThumbnailResult inv = res.ContainsKey("ters|S") ? res["ters|S"] : null;
                bool ok = withSrc != null && withSrc.Error == null && withSrc.Frames.Count == 1 && sample != null && sample.Error == null;
                Check("a) üç istek de bitti, hatasız (" + ms + " ms)", ok && inv != null && inv.Error == null, withSrc != null ? withSrc.Error : "sonuç yok");
                if (ok)
                {
                    byte[] reference = ReadFrame(m.Path, W, H, m.Fps, 30);   // 1000 ms = 30. kare; ffmpeg'in doğrudan 160x90 küçültmesi
                    double near = Mad(withSrc.Frames[0], reference);
                    double far = Mad(sample.Frames[0], withSrc.Frames[0]);
                    Console.WriteLine("   Ölçüm: kaynaklı ↔ ffmpeg 160x90 referansı MAD " + Inv(near) + "; kaynaklı ↔ örnek kare MAD " + Inv(far));
                    Check("a1) kaynaklı kare (efekt gücü 0) videonun 1000 ms karesine yakın (MAD " + Inv(near) + " ≤ 12)", near <= 12);
                    Check("a2) kaynaklı kare örnek kareden FARKLI (MAD " + Inv(far) + " ≥ 20)", far >= 20);
                    if (inv != null && inv.Error == null)
                    {
                        var flipped = new byte[reference.Length];
                        for (int i = 0; i < flipped.Length; i++) flipped[i] = (i % 4 == 3) ? (byte)255 : (byte)(255 - reference[i]);
                        double nearInv = Mad(inv.Frames[0], flipped);
                        Check("a3) invert → kaynak karenin tersi (MAD " + Inv(nearInv) + " ≤ 12)", nearInv <= 12);
                    }
                }

                // b) dikey video, 160x90 küçük resim: cover → sol/sağ sütunlar siyah değil
                Media portrait = MakeMedia("dikey", "testsrc2=size=720x1280:rate=30:duration=2", false);
                res = RunThumbs(tr, new List<ThumbnailRequest>
                {
                    new ThumbnailRequest { Key = "dikey", EffectRef = "flash", Values = flash0, Width = W, Height = H, Source = SourceOf(portrait, 500) }
                }, 15000, out ms);
                ThumbnailResult pres = res.ContainsKey("dikey|S") ? res["dikey|S"] : null;
                if (pres != null && pres.Error == null)
                {
                    byte[] px = pres.Frames[0];
                    Func<int, double> columnLuma = x =>
                    {
                        double sum = 0;
                        for (int y = 0; y < H; y++) { int i = (y * W + x) * 4; sum += 0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2]; }
                        return sum / H;
                    };
                    double left = columnLuma(0), right = columnLuma(W - 1), mid = columnLuma(W / 2);
                    Console.WriteLine("   Ölçüm: dikey kaynak sütun parlaklığı sol " + Inv(left) + ", orta " + Inv(mid) + ", sağ " + Inv(right));
                    Check("b) 720x1280 kaynak → 160x90 küçük resimde sol/sağ sütunlar siyah DEĞİL (cover)", left > 20 && right > 20);
                }
                else Check("b) dikey kaynak çizildi", false, pres != null ? pres.Error : "sonuç yok");

                // c) aynı kaynakla tüm yerleşik efektler: TEK okuma, toplam ≤ 1000 ms
                var codes = Effects.Codes.ToList();
                int reads0 = tr.SourceReadCount;
                var many = codes.Select(c => new ThumbnailRequest { Key = "efekt-" + c, EffectRef = c, Width = W, Height = H, Source = SourceOf(m, 2000) }).ToList();
                res = RunThumbs(tr, many, 20000, out ms);
                int errors = res.Values.Count(r => r.Error != null);
                int reads = tr.SourceReadCount - reads0;
                Console.WriteLine("   Ölçüm: " + codes.Count + " küçük resim " + ms + " ms; kaynak okuma sayısı " + reads + "; son okuma " + tr.LastSourceReadMs + " ms");
                Check("c1) " + codes.Count + " efektin hepsi çizildi, hatasız (" + res.Count + " sonuç, " + errors + " hata)", res.Count == codes.Count && errors == 0);
                Check("c2) aynı kaynak karesi TEK kez okundu (" + reads + ")", reads == 1);
                bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
                if (ms > 1000 && !strict) Console.WriteLine("   UYARI (efektler ilk kez derleniyor / makine yüklü olabilir): " + ms + " ms > 1000");
                Check("c3) toplam süre " + ms + " ms (sınır 1000; yalnız VFX_PERF_STRICT=1 iken kapı)", !strict || ms <= 1000);

                // d) bozuk yol → Error dolu (istisna yok), sonraki istek çalışıyor
                ThumbnailSource bad = SourceOf(m, 500);
                bad.VideoPath = System.IO.Path.Combine(_dir, "yok_boyle_dosya.mp4");
                res = RunThumbs(tr, new List<ThumbnailRequest>
                {
                    new ThumbnailRequest { Key = "bozuk", EffectRef = "flash", Width = W, Height = H, Source = bad }
                }, 10000, out ms);
                ThumbnailResult broken = res.ContainsKey("bozuk|S") ? res["bozuk|S"] : null;
                Check("d1) bozuk yol → Error dolu ve SourceFailed (" + (broken != null ? broken.Error : "sonuç yok") + ")",
                    broken != null && !string.IsNullOrEmpty(broken.Error) && broken.SourceFailed && broken.Frames.Count == 0);
                res = RunThumbs(tr, new List<ThumbnailRequest>
                {
                    new ThumbnailRequest { Key = "sonra", EffectRef = "flash", Width = W, Height = H, Source = SourceOf(m, 500) }
                }, 10000, out ms);
                Check("d2) bozuk istekten sonraki istek çalışıyor", res.ContainsKey("sonra|S") && res["sonra|S"].Error == null && res["sonra|S"].Frames.Count == 1);
            }
        }
    }
}
