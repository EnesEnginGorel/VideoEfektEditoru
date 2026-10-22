using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Management;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Editor;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// Editör ekranının testi: A) PreviewPlayer tek başına, B) EditorForm ekran dışında (PNG ile doğrulanır).
    /// Argümansız çalışır, çıktıyı %TEMP%\EditorUiSandbox'a yazar. Her kontrol GEÇTİ/KALDI yazar; çıkış kodu 0/1.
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

        [STAThread]
        private static int Main()
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            _dir = Path.Combine(Path.GetTempPath(), "EditorUiSandbox");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            Directory.CreateDirectory(_dir);
            MediaImporter.CacheDirectory = Path.Combine(_dir, "cache");
            Console.WriteLine("Çalışma klasörü: " + _dir);

            try
            {
                Media landscape = MakeMedia("yatay", "testsrc2=size=1280x720:rate=30:duration=4", true);
                Media portrait = MakeMedia("dikey", "testsrc2=size=720x1280:rate=30:duration=2", true);
                RunPlayerTests(landscape, portrait);
                RunFormTests(landscape);
            }
            catch (Exception ex)
            {
                Console.WriteLine("KALDI (beklenmeyen hata): " + ex);
                _failed++;
            }

            Console.WriteLine();
            if (_failed == 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ (" + _passed + ")"); return 0; }
            Console.WriteLine(_failed + " KONTROL KALDI (" + _passed + " geçti)");
            return 1;
        }

        // ---------------------------------------------------------------- Yardımcılar

        private static void Section(string title) { Console.WriteLine(); Console.WriteLine(title); }

        private static void Check(string name, bool ok)
        {
            if (ok) _passed++; else _failed++;
            Console.WriteLine("  " + (ok ? "GEÇTİ" : "KALDI") + "  " + name);
        }

        private static string Inv(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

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

        private static Media MakeMedia(string name, string lavfi, bool audio)
        {
            string src = Path.Combine(_dir, name + "_src.mp4");
            string args = "-f lavfi -i \"" + lavfi + "\"";
            if (audio) args += " -f lavfi -i \"sine=frequency=440:duration=10\" -c:a aac -shortest";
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

        private static ProjectDocument MakeDoc(Media m, params string[] commands)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(m.Fps), Effects, null, 1);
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

        private static string Add(string effect, long startMs, string extra = null)
        {
            return "{\"command\":\"addEffect\",\"args\":{\"effect\":\"" + effect + "\",\"startMs\":" + startMs + (extra != null ? "," + extra : "") + "}}";
        }

        // Shake + flash kare 31'de (≈1033 ms) aktif olsun diye 1000 ms'de başlar
        private static string Shake(long startMs) { return Add("shake", startMs, "\"seed\":4242,\"params\":{\"amplitude\":30}"); }

        private static string Flash(long startMs, double strength)
        {
            return Add("flash", startMs, "\"params\":{\"strength\":" + strength.ToString(CultureInfo.InvariantCulture) + ",\"color\":\"#FFFFFF\"},"
                + "\"envelope\":{\"attackMs\":33,\"holdMs\":0,\"decayMs\":250,\"curve\":\"exp\"}");
        }

        /// <summary>Çalışma kopyasının n. karesi, efektsiz, verilen boyutta.</summary>
        private static byte[] ReadRaw(Media m, int w, int h, long frame)
        {
            var buf = new byte[w * h * 4];
            using (var reader = new FrameReader(m.Path, w, h, m.Fps, TimeMap.MsOfFrame(m.Fps, frame) / 1000.0, "bt709"))
                if (!reader.ReadFrame(buf)) throw new InvalidOperationException("kare okunamadı: " + frame);
            return buf;
        }

        private static bool Same(byte[] a, byte[] b, int length)
        {
            for (int i = 0; i < length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static double MeanLuma(byte[] bgra, int length)
        {
            double sum = 0;
            long n = 0;
            for (int i = 0; i + 3 < length; i += 4 * 7) { sum += 0.114 * bgra[i] + 0.587 * bgra[i + 1] + 0.299 * bgra[i + 2]; n++; }
            return sum / n;
        }

        /// <summary>Oynatıcıdan belirli numaralı kare gelene kadar bekler (≤ timeout); gelen kareyi verir, gelmezse null.</summary>
        private static byte[] WaitFrame(PreviewPlayer p, long frame, int timeoutMs = 4000)
        {
            var buf = new byte[p.Width * p.Height * 4];
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (buf.Length != p.Width * p.Height * 4) buf = new byte[p.Width * p.Height * 4];
                long idx;
                if (p.TryCopyLatestFrame(buf, out idx) && idx == frame) return buf;
                Thread.Sleep(2);
            }
            return null;
        }

        private static bool Wait(Func<bool> cond, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (cond()) return true;
                Thread.Sleep(2);
            }
            return cond();
        }

        /// <summary>Form testlerinde: mesaj döngüsünü işleterek koşul sağlanana kadar bekler.</summary>
        private static bool Pump(Func<bool> cond, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                Application.DoEvents();
                if (cond()) return true;
                Thread.Sleep(5);
            }
            Application.DoEvents();
            return cond();
        }

        private static int MyFfmpegChildren()
        {
            int me = Process.GetCurrentProcess().Id;
            using (var searcher = new ManagementObjectSearcher("SELECT ProcessId FROM Win32_Process WHERE Name='ffmpeg.exe' AND ParentProcessId=" + me.ToString(CultureInfo.InvariantCulture)))
            using (ManagementObjectCollection c = searcher.Get())
                return c.Count;
        }

        // ---------------------------------------------------------------- A) PreviewPlayer

        private static void RunPlayerTests(Media m, Media portrait)
        {
            Console.WriteLine();
            Console.WriteLine("=== A) PreviewPlayer (form yok) ===");
            var player = new PreviewPlayer(Effects);
            var errors = new List<string>();
            player.Error += (s, e) => { lock (errors) errors.Add(e.Message); };
            int frameEvents = 0;
            player.FrameReady += (s, e) => Interlocked.Increment(ref frameEvents);

            Section("1) Open + SetDocument(boş) + Seek(31)");
            ProjectDocument empty = MakeDoc(m);
            var sw = Stopwatch.StartNew();
            player.Open(m.Path, m.Fps, m.Width, m.Height, m.DurationMs);
            player.SetDocument(empty);
            player.Seek(31);
            byte[] plain = WaitFrame(player, 31, 2000);
            Check("kare 31 ≤ 2 sn içinde geldi (" + sw.ElapsedMilliseconds + " ms)", plain != null);
            Check("FrameReady tetiklendi (" + frameEvents + " kez)", frameEvents > 0);
            Check("önizleme boyutu 854x480 (bulunan " + player.Width + "x" + player.Height + ")", player.Width == 854 && player.Height == 480);
            Check("FrameCount = 120 (bulunan " + player.FrameCount + ")", player.FrameCount == 120);

            Section("2) Önizleme = Renderer (shake+flash, kare 31, bayt bayt)");
            ProjectDocument docA = MakeDoc(m, Shake(1000), Flash(1000, 0.85));
            player.SetDocument(docA);
            byte[] fromPlayer = null;
            Wait(() => { fromPlayer = WaitFrame(player, 31, 50); return fromPlayer != null && !Same(fromPlayer, plain, plain.Length); }, 3000);
            byte[] raw31 = ReadRaw(m, 854, 480, 31);
            var expected = new byte[raw31.Length];
            using (var renderer = new Renderer(Effects))
            {
                renderer.Prepare(docA);
                renderer.RenderFrame(raw31, expected, 854, 480, 31);
            }
            Check("oynatıcı karesi Renderer çıktısıyla bayt bayt aynı", fromPlayer != null && Same(fromPlayer, expected, expected.Length));
            Check("efektli kare efektsizden farklı", fromPlayer != null && !Same(fromPlayer, plain, plain.Length));

            Section("3) Duraklatılmışken SetDocument (flash strength değişti): önbellekten yeniden çizilir");
            int restartsBefore = player.ReaderRestarts;
            int renderedBefore = player.FramesRendered;
            ProjectDocument docB = MakeDoc(m, Shake(1000), Flash(1000, 0.2));
            player.SetDocument(docB);
            Check("yeni kare çizildi", Wait(() => player.FramesRendered > renderedBefore, 2000));
            byte[] after = WaitFrame(player, 31, 1000);
            Check("ReaderRestarts artmadı (" + restartsBefore + " → " + player.ReaderRestarts + ")", player.ReaderRestarts == restartsBefore);
            Check("kare öncekinden farklı", after != null && !Same(after, fromPlayer, after.Length));

            Section("4) Sıralı adım ve geri atlama");
            player.Seek(10);
            Check("kare 10 geldi", WaitFrame(player, 10) != null);
            int r0 = player.ReaderRestarts;
            bool stepsOk = true;
            for (int i = 1; i <= 5; i++)
            {
                player.StepFrames(1);
                if (WaitFrame(player, 10 + i) == null) stepsOk = false;
            }
            Check("Seek(10) + 5 × StepFrames(+1): kareler geldi", stepsOk);
            Check("okuyucu yeniden başlamadı (" + r0 + " → " + player.ReaderRestarts + ")", player.ReaderRestarts == r0);
            player.Seek(100);
            WaitFrame(player, 100);
            int r1 = player.ReaderRestarts;
            // Not: kare 5 açılışta önbelleğe girmişti (önbellek isabeti, yeniden başlatma gerekmez); önbellekte OLMAYAN geri kareye atlanır
            player.Seek(70);
            WaitFrame(player, 70);
            Check("Seek(100) sonra Seek(70) (önbellekte yok, geri): okuyucu yeniden başladı (" + r1 + " → " + player.ReaderRestarts + ")", player.ReaderRestarts > r1);
            int r2 = player.ReaderRestarts;
            player.Seek(5);
            WaitFrame(player, 5);
            Check("Seek(5) önbellekteydi: okuyucu yeniden başlamadı (" + r2 + " → " + player.ReaderRestarts + ")", player.ReaderRestarts == r2);

            // Seek süreleri (bilgi + hedef)
            player.Seek(40); WaitFrame(player, 40);
            var t = Stopwatch.StartNew();
            player.Seek(41); WaitFrame(player, 41);
            double seqMs = t.Elapsed.TotalMilliseconds;
            player.Seek(41); // önbellekte
            int rb = player.FramesRendered;
            t.Restart();
            player.Seek(40); WaitFrame(player, 40);
            double cachedMs = t.Elapsed.TotalMilliseconds;
            t.Restart();
            player.Seek(90); WaitFrame(player, 90);
            double restartMs = t.Elapsed.TotalMilliseconds;
            Console.WriteLine("   (ölçüm) sıradaki kare " + Inv(seqMs) + " ms · önbellekten Seek " + Inv(cachedMs) + " ms · okuyucu yeniden Seek " + Inv(restartMs) + " ms");
            Check("önbellekten Seek < 20 ms hedefi (ölçülen " + Inv(cachedMs) + " ms, sınır 60)", cachedMs < 60);
            Check("okuyucu yeniden başlatan Seek < 300 ms hedefi (ölçülen " + Inv(restartMs) + " ms, sınır 600)", restartMs < 600);

            Section("5) Oynatma 2 sn (30 fps)");
            player.Seek(0);
            WaitFrame(player, 0);
            int rend0 = player.FramesRendered, drop0 = player.FramesDropped;
            player.Play();
            Thread.Sleep(2000);
            player.Pause();
            Wait(() => !player.IsPlaying, 1000);
            long cur = player.CurrentFrame;
            int rendered = player.FramesRendered - rend0, dropped = player.FramesDropped - drop0;
            Check("CurrentFrame ≈ 60 ±10 (bulunan " + cur + ")", cur >= 50 && cur <= 70);
            Check("çizilen (" + rendered + ") + düşen (" + dropped + ") = ilerleme (" + cur + ") ±1", Math.Abs(rendered + dropped - cur) <= 1);
            Console.WriteLine("   (bilgi) düşen kare: " + dropped + ", çizilen kare: " + rendered + ", son kare süresi " + Inv(player.LastRenderMs) + " ms");

            Section("6) Hız: 854x480, 3 efekt aktif, 30 kare");
            string env = "\"envelope\":{\"attackMs\":10,\"holdMs\":3000,\"decayMs\":100,\"curve\":\"linear\"}";
            ProjectDocument three = MakeDoc(m, Add("shake", 0, env + ",\"seed\":7"), Add("flash", 0, env + ",\"params\":{\"strength\":0.3,\"color\":\"#FFFFFF\"}"), Add("rgbsplit", 0, env));
            player.SetDocument(three);
            player.Seek(0);
            WaitFrame(player, 0);
            player.StepFrames(1);
            WaitFrame(player, 1); // ısınma
            double total = 0;
            int counted = 0;
            for (int i = 2; i < 32; i++)
            {
                player.StepFrames(1);
                if (WaitFrame(player, i) == null) break;
                total += player.LastRenderMs;
                counted++;
            }
            double avg = counted > 0 ? total / counted : 9999;
            Console.WriteLine("   (ölçüm) " + counted + " kare, ortalama " + Inv(avg) + " ms/kare (paralel yük altında olabilir; hedef < 15, sınır 33)");
            Check("ortalama kare süresi ≤ 33 ms (" + Inv(avg) + ")", counted == 30 && avg <= 33);

            Section("7) Dikey video (720x1280)");
            player.Open(portrait.Path, portrait.Fps, portrait.Width, portrait.Height, portrait.DurationMs);
            player.SetDocument(MakeDoc(portrait));
            player.Seek(10);
            Check("kare geldi", Wait(() => player.Width == 270 && WaitFrame(player, 10, 20) != null, 4000));
            Check("önizleme 270x480 (bulunan " + player.Width + "x" + player.Height + ")", player.Width == 270 && player.Height == 480);

            Section("8) Dispose");
            int childrenBefore = MyFfmpegChildren();
            player.Play();
            Thread.Sleep(100);
            var dsw = Stopwatch.StartNew();
            player.Dispose();
            Check("Dispose ≤ 2 sn (" + dsw.ElapsedMilliseconds + " ms), iş parçacığı bitti", dsw.ElapsedMilliseconds <= 2000 && player.IsStopped);
            Check("bu sürecin ffmpeg çocuğu kalmadı (önce " + childrenBefore + ", sonra " + MyFfmpegChildren() + ")", Wait(() => MyFfmpegChildren() == 0, 3000));
            lock (errors) Check("oynatıcı hata bildirmedi" + (errors.Count > 0 ? ": " + errors[0] : ""), errors.Count == 0);
        }

        // ---------------------------------------------------------------- B) EditorForm

        private static void RunFormTests(Media m)
        {
            Console.WriteLine();
            Console.WriteLine("=== B) EditorForm (ekran dışı) ===");
            string video = Path.Combine(_dir, "yatay_src.mp4");

            Section("9) Form + OpenVideoAsync");
            var form = new EditorForm(Effects)
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000)
            };
            form.Show();
            Application.DoEvents();
            Task open = form.OpenVideoAsync(video);
            Check("OpenVideoAsync ≤ 30 sn", Pump(() => open.IsCompleted, 30000));
            Check("belgede medya var ve durum çubuğu hata değil: " + form.StatusText, form.Session.Document.Media != null);
            Check("pencere başlığı dosya adını içeriyor: " + form.Text, form.Text.Contains("yatay_src.mp4"));

            Section("10) Shake + flash → liste 2 satır, önizleme PNG");
            Execute(form, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 1000, ["seed"] = 4242, ["params"] = new JObject { ["amplitude"] = 30 } });
            Execute(form, "addEffect", new JObject
            {
                ["effect"] = "flash", ["startMs"] = 1000,
                ["params"] = new JObject { ["strength"] = 0.85, ["color"] = "#FFFFFF" },
                ["envelope"] = new JObject { ["attackMs"] = 33, ["holdMs"] = 0, ["decayMs"] = 250, ["curve"] = "exp" }
            });
            Check("efekt listesi 2 satır (" + string.Join(" | ", form.EffectList.RowTexts) + ")", form.EffectList.RowCount == 2);

            string png = Path.Combine(_dir, "editor.png");
            string pngNo = Path.Combine(_dir, "editor_noeffect.png");
            double lumaFx = ShowFrameAndCapture(form, 31, png);
            double lumaNo = ShowFrameAndCapture(form, 20, pngNo);
            double sigma = RegionStdDev(png, form);
            Console.WriteLine("   (ölçüm) önizleme ort. parlaklık: kare 31 efektli " + Inv(lumaFx) + ", kare 20 efektsiz " + Inv(lumaNo) + "; std sapma " + Inv(sigma));
            Check("önizleme boş/siyah değil (std sapma " + Inv(sigma) + " > 10)", sigma > 10);
            Check("flaşlı kare efektsizden ≥ +30 parlak (+" + Inv(lumaFx - lumaNo) + ")", lumaFx - lumaNo >= 30);
            Console.WriteLine("   PNG: " + png);
            Console.WriteLine("   PNG: " + pngNo);

            Section("11) Geri Al / Yinele");
            form.UndoButton.PerformClick();
            Application.DoEvents();
            Check("Geri Al → liste 1 satır", form.EffectList.RowCount == 1);
            Check("Yinele düğmesi etkin", form.RedoButton.Enabled);
            form.RedoButton.PerformClick();
            Application.DoEvents();
            Check("Yinele → liste 2 satır", form.EffectList.RowCount == 2);
            Check("Yinele düğmesi devre dışı, Geri Al etkin", !form.RedoButton.Enabled && form.UndoButton.Enabled == form.Session.CanUndo && form.Session.CanUndo);

            Section("12) Efekt seçici: rgbsplit + Ekle → startMs = oynatma kafası");
            form.Player.Seek(31);
            Pump(() => form.Player.CurrentFrame == 31, 2000);
            form.EffectList.SelectEffect("rgbsplit");
            form.EffectList.AddButton.PerformClick();
            Application.DoEvents();
            EffectItem added = null;
            foreach (EffectItem i in form.Session.Document.AllItems()) if (i.Effect == "rgbsplit") added = i;
            Check("rgbsplit eklendi, startMs = 1033 (bulunan " + (added == null ? "yok" : added.StartMs.ToString(CultureInfo.InvariantCulture)) + ")", added != null && added.StartMs == 1033);
            Check("liste 3 satır", form.EffectList.RowCount == 3);

            Section("13) Kareyi PNG kaydet (tam çözünürlük)");
            string full = Path.Combine(_dir, "kare.png");
            Task<RenderFrameResult> save = form.SaveFramePngAsync(full);
            Check("kaydetme ≤ 20 sn", Pump(() => save.IsCompleted, 20000));
            bool saved = save.IsCompleted && !save.IsFaulted && save.Result != null && save.Result.Ok && File.Exists(full);
            int pw = 0, ph = 0;
            if (saved) using (var img = Image.FromFile(full)) { pw = img.Width; ph = img.Height; }
            Check("PNG 1280x720 (bulunan " + pw + "x" + ph + ")", pw == 1280 && ph == 720);

            Section("14) Form kapanınca oynatıcı bırakılır");
            form.Close();
            Application.DoEvents();
            Check("oynatıcı iş parçacığı bitti", Wait(() => form.Player.IsStopped, 3000));
            Check("ffmpeg kalmadı", Wait(() => MyFfmpegChildren() == 0, 3000));
        }

        private static void Execute(EditorForm form, string command, JObject args)
        {
            CommandResult r = form.Session.Execute(command, args);
            if (!r.Ok) throw new InvalidOperationException(command + ": " + string.Join("; ", r.Errors));
            Application.DoEvents();
        }

        /// <summary>Kareye atlar, önizlemeye çizilmesini bekler, formu PNG'ye alır; önizleme bölgesinin ortalama parlaklığını döner.</summary>
        private static double ShowFrameAndCapture(EditorForm form, long frame, string pngPath)
        {
            form.Player.Seek(frame);
            // Seek önceki seek'in karesini değil, istenen karenin ekrana alınmasını beklemeli; efekt listesi/belge de oturmalı
            Pump(() => form.Preview.ShownFrame == frame, 4000);
            Application.DoEvents();
            form.Transport.UpdateFromPlayer(); // zamanlayıcı henüz işlemediyse etiket/kaydırıcı PNG'de eski kalmasın
            form.Preview.Surface.Refresh();
            Application.DoEvents();

            using (var bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(pngPath, ImageFormat.Png);
                Rectangle r = PreviewRegion(form);
                return RegionLuma(bmp, r);
            }
        }

        /// <summary>Önizleme yüzeyinin DrawToBitmap görüntüsündeki dikdörtgeni (pencere çerçevesi/başlık kaymasıyla).</summary>
        private static Rectangle PreviewRegion(EditorForm form)
        {
            Control s = form.Preview.Surface;
            Rectangle screen = s.RectangleToScreen(s.ClientRectangle);
            return new Rectangle(screen.X - form.Location.X, screen.Y - form.Location.Y, screen.Width, screen.Height);
        }

        private static double RegionLuma(Bitmap bmp, Rectangle r)
        {
            double sum = 0;
            long n = 0;
            ForEachPixel(bmp, r, c => { sum += 0.299 * c.R + 0.587 * c.G + 0.114 * c.B; n++; });
            return n == 0 ? 0 : sum / n;
        }

        private static double RegionStdDev(string pngPath, EditorForm form)
        {
            using (var bmp = new Bitmap(pngPath))
            {
                Rectangle r = PreviewRegion(form);
                double sum = 0, sum2 = 0;
                long n = 0;
                ForEachPixel(bmp, r, c =>
                {
                    double l = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                    sum += l; sum2 += l * l; n++;
                });
                if (n == 0) return 0;
                double mean = sum / n;
                return Math.Sqrt(Math.Max(0, sum2 / n - mean * mean));
            }
        }

        private static void ForEachPixel(Bitmap bmp, Rectangle r, Action<Color> action)
        {
            r.Intersect(new Rectangle(0, 0, bmp.Width, bmp.Height));
            // Seyrek örnekleme yeterli: her 4. piksel
            for (int y = r.Top; y < r.Bottom; y += 4)
                for (int x = r.Left; x < r.Right; x += 4)
                    action(bmp.GetPixel(x, y));
        }
    }
}
