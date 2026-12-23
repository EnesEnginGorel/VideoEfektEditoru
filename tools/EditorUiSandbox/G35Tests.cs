using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G35: A1 "Oynat'a basınca hiçbir şey olmuyor" kanıt testi (gerçek fare olay zinciri), önizleme sesi (sahte çıkışla),
    /// tam ekran önizleme.
    /// </summary>
    internal static partial class Program
    {
        private const string ClickProbeArg = "--g35-click-probe";
        private static readonly List<FakeAudioOutput> FakeOutputs = new List<FakeAudioOutput>();
        private static volatile bool _fakeOpenFails;

        /// <summary>Sandbox'ın varsayılan ses çıkışı: hoparlör çalmaz, gerçek zamanlı tüketir (testler ölçebilsin).</summary>
        private static IAudioOutput NewFakeOutput()
        {
            var f = new FakeAudioOutput { FailOpen = _fakeOpenFails };
            lock (FakeOutputs) FakeOutputs.Add(f);
            return f;
        }

        private static FakeAudioOutput LastFake()
        {
            lock (FakeOutputs) return FakeOutputs.Count == 0 ? null : FakeOutputs[FakeOutputs.Count - 1];
        }

        private static int FakeCount()
        {
            lock (FakeOutputs) return FakeOutputs.Count;
        }

        /// <summary>
        /// Sahte ses çıkışı: yazılan örnekleri GERÇEK ZAMANDA "çalar" (48000 örnek/sn), kuyruk 250 ms'yi geçerse Write bekler,
        /// kuyruk boşalırsa (besleyici yetişemezse) konum da durur — gerçek waveOut gibi.
        /// </summary>
        internal sealed class FakeAudioOutput : IAudioOutput
        {
            private const long Capacity = AudioReader.SampleRate / 4;
            private readonly object _lock = new object();
            private readonly Stopwatch _clock = new Stopwatch();
            private long _written, _playedBase;
            private bool _paused;
            public bool FailOpen;
            public int Opens, Writes, Resets;
            public long TotalWrittenFrames;

            public float Volume { get; set; } = 1f;

            public bool Open(out string error)
            {
                Opens++;
                error = FailOpen ? "Ses aygıtı bulunamadı (test): önizleme sessiz oynatılıyor." : null;
                return !FailOpen;
            }

            private long PlayedLocked()
            {
                long p = _playedBase + (long)(_clock.Elapsed.TotalSeconds * AudioReader.SampleRate);
                if (p < _written) return p;
                // Kuyruk bitti: hoparlör susar, konum ilerlemez (yeni veri gelince sürer)
                _playedBase = _written;
                if (_clock.IsRunning) _clock.Restart(); else _clock.Reset();
                return _written;
            }

            public bool Write(byte[] data, int count, Func<bool> cancel)
            {
                long frames = count / AudioReader.BytesPerFrame;
                while (true)
                {
                    lock (_lock)
                    {
                        long queued = _written - PlayedLocked();
                        if (queued + frames <= Capacity || queued == 0)
                        {
                            _written += frames;
                            TotalWrittenFrames += frames;
                            Writes++;
                            if (!_paused && !_clock.IsRunning) _clock.Start();
                            return true;
                        }
                    }
                    if (cancel != null && cancel()) return false;
                    Thread.Sleep(2);
                }
            }

            public void Pause() { lock (_lock) { PlayedLocked(); _paused = true; _clock.Stop(); } }
            public void Resume() { lock (_lock) { _paused = false; if (_written > _playedBase) _clock.Start(); } }

            public void Reset()
            {
                lock (_lock)
                {
                    Resets++;
                    _written = 0;
                    _playedBase = 0;
                    _clock.Reset();
                }
            }

            public long PlayedFrames { get { lock (_lock) return PlayedLocked(); } }
            public bool HasQueued { get { lock (_lock) return PlayedLocked() < _written; } }
            public void Dispose() { }
        }

        // ================================================================ Çalıştırıcı

        private static void RunG35Tests(Media landscape, Media portrait, Media silent)
        {
            Console.WriteLine();
            Console.WriteLine("=== G35) Oynat tıklaması, önizleme sesi, tam ekran ===");
            RunClickTests(landscape);
            RunAudioTests(landscape, silent);
            RunRealDeviceTest(landscape);
            RunFullscreenTests(landscape, portrait);
        }

        // ---------------------------------------------------------------- A1: gerçek fare olay zinciri

        private static void RunClickTests(Media m)
        {
            Section("G35-1) A1 kök neden: gerçek tık Click'i kaç kez tetikliyor?");
            // Yapısal bekçi (ekran kilitli olsa da çalışır): StandardClick + UserPaint Button → çift Click
            MethodInfo getStyle = typeof(Control).GetMethod("GetStyle", BindingFlags.Instance | BindingFlags.NonPublic);
            using (var rb = new RoundButton())
            using (var ts = new ToggleSwitch())
            {
                Check("RoundButton StandardClick KAPALI (Button kendi OnMouseUp'ında Click verir; ikisi açıkken tık 2 Click)",
                    !(bool)getStyle.Invoke(rb, new object[] { ControlStyles.StandardClick }));
                Check("ToggleSwitch StandardClick KAPALI (CheckBox: 2 Click = iki kez değiş = değişmemiş)",
                    !(bool)getStyle.Invoke(ts, new object[] { ControlStyles.StandardClick }));
            }

            // Gerçek giriş masaüstünde SendInput (ekran kilitliyse WindowFromPoint kilit ekranını verir → BİLGİ)
            RealMouseClickTest();

            // Ayrı bir Windows masaüstünde (CreateDesktop) çocuk süreç: orada WindowFromPoint bizim penceremizi verir, ekran
            // kilitli olsa da WM_LBUTTONDOWN/UP → WmMouseUp → OnMouseUp → OnClick zincirinin TAMAMI gerçek fare gibi çalışır.
            string outFile = Path.Combine(_dir, "g35_click_probe.txt");
            string video = Path.Combine(_dir, "yatay_src.mp4");
            string args = ClickProbeArg + " " + Q(outFile) + " " + Q(m.Path) + " " + m.Fps + " " + m.Width.ToString(CultureInfo.InvariantCulture) + " "
                + m.Height.ToString(CultureInfo.InvariantCulture) + " " + m.DurationMs.ToString(CultureInfo.InvariantCulture) + " " + Q(video)
                + " " + Q(MediaImporter.CacheDirectory);
            string error;
            int exit = PrivateDesktop.Run(Assembly.GetExecutingAssembly().Location, args, 180000, out error);
            if (exit == int.MinValue)
            {
                Console.WriteLine("  BİLGİ  özel masaüstünde tık testi yapılamadı (" + error + "); yalnız yapısal kontrol geçerli.");
                return;
            }
            if (!File.Exists(outFile)) { Check("tık testi çocuğu sonuç yazdı (çıkış kodu " + exit + ")", false); return; }
            foreach (string line in File.ReadAllLines(outFile, Encoding.UTF8))
            {
                int bar = line.IndexOf('|');
                if (bar < 0) continue;
                string kind = line.Substring(0, bar), text = line.Substring(bar + 1);
                if (kind == "OK") Check(text, true);
                else if (kind == "FAIL") Check(text, false);
                else Console.WriteLine("  BİLGİ  " + text);
            }
            Check("tık testi çocuğu düzgün bitti (çıkış kodu " + exit + ")", exit == 0);
        }

        private static string Q(string s) { return "\"" + s + "\""; }

        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
        private const int WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202;

        private static void RealMouseClickTest()
        {
            using (var f = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), Size = new Size(300, 120), TopMost = true, ShowInTaskbar = false })
            {
                var b = new RoundButton { Text = "Oynat", Location = new Point(20, 20), Size = new Size(150, 40), TabStop = false };
                int clicks = 0;
                b.Click += (s, e) => clicks++;
                f.Controls.Add(b);
                f.Show();
                f.Activate();
                Pump(() => false, 300);
                Point c = b.PointToScreen(new Point(b.Width / 2, b.Height / 2));
                if (WindowFromPoint(c) != b.Handle)
                {
                    Console.WriteLine("  BİLGİ  SendInput gerçek fare testi atlandı: ekran kilitli ya da düğmenin üstünde başka pencere var.");
                    return;
                }
                Point old = Cursor.Position;
                SetCursorPos(c.X, c.Y);
                mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);   // sol tuş bas
                mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);   // bırak
                Pump(() => clicks > 0, 1000);
                Pump(() => false, 200);
                SetCursorPos(old.X, old.Y);
                Check("SendInput gerçek fare tıkı → RoundButton.Click TAM 1 kez (bulunan " + clicks + ")", clicks == 1);
            }
        }

        /// <summary>Düğmeye gerçek farenin gönderdiği iki mesajı yollar (koordinat düğmenin ortası).</summary>
        private static void MessageClick(Control c)
        {
            IntPtr lp = (IntPtr)(((c.Height / 2) << 16) | (c.Width / 2));
            SendMessage(c.Handle, WM_LBUTTONDOWN, (IntPtr)1, lp);
            SendMessage(c.Handle, WM_LBUTTONUP, IntPtr.Zero, lp);
        }

        // ---------------------------------------------------------------- Çocuk süreç (özel masaüstünde)

        private static int RunClickProbeChild(string[] args)
        {
            string outFile = args[1];
            var lines = new List<string>();
            Action<string, bool> check = (name, ok) => lines.Add((ok ? "OK|" : "FAIL|") + name);
            Action<string> info = text => lines.Add("INFO|" + text);
            int exit = 1;
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                var watchdog = new System.Threading.Timer(_ =>
                {
                    lines.Add("FAIL|tık testi çocuğu 150 sn'de bitmedi");
                    File.WriteAllLines(outFile, lines, Encoding.UTF8);
                    Environment.Exit(2);
                }, null, 150000, Timeout.Infinite);
                _dir = Path.GetDirectoryName(outFile);
                MediaImporter.CacheDirectory = args[8];
                MyProject.UI.Settings.UserSettings.PathOverride = Path.Combine(_dir, "settings_child.json");
                MyProject.UI.Editor.Project.ProjectController.AutosaveDirectoryOverride = Path.Combine(_dir, "autosave_child");
                PreviewPlayer.DefaultAudioOutput = NewFakeOutput;
                var media = new Media
                {
                    Path = args[2],
                    Fps = FrameRate.Parse(args[3]),
                    Width = int.Parse(args[4], CultureInfo.InvariantCulture),
                    Height = int.Parse(args[5], CultureInfo.InvariantCulture),
                    DurationMs = long.Parse(args[6], CultureInfo.InvariantCulture)
                };
                string sourceVideo = args[7];
                using (var host = new Form { Opacity = 0, ShowInTaskbar = false })
                {
                    host.Shown += (s, e) => host.BeginInvoke(new Action(() =>
                    {
                        try { ChildChecks(media, sourceVideo, check, info); exit = 0; }
                        catch (Exception ex) { check("tık testi çocuğu beklenmeyen hata: " + ex, false); }
                        host.Close();
                    }));
                    Application.Run(host);
                }
                watchdog.Dispose();
            }
            catch (Exception ex) { check("tık testi çocuğu başlatılamadı: " + ex.Message, false); }
            File.WriteAllLines(outFile, lines, Encoding.UTF8);
            return exit;
        }

        private static void ChildChecks(Media m, string sourceVideo, Action<string, bool> check, Action<string> info)
        {
            var form = new TestEditorForm(Effects) { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
            form.Show();
            form.Activate();
            Pump(() => false, 200);
            Point center = form.Transport.PlayButton.PointToScreen(new Point(form.Transport.PlayButton.Width / 2, form.Transport.PlayButton.Height / 2));
            check("özel masaüstünde WindowFromPoint(Oynat'ın ortası) = Oynat düğmesi (gerçek tıkın şartı)", WindowFromPoint(center) == form.Transport.PlayButton.Handle);

            Execute(form, "setMedia", new JObject
            {
                ["path"] = m.Path, ["fps"] = m.Fps.ToString(), ["durationMs"] = m.DurationMs, ["width"] = m.Width, ["height"] = m.Height
            });
            Pump(() => form.Preview.ShownFrame >= 0, 5000);

            // 1) Oynat'a gerçek tık (mesaj zinciri) — düzeltmeden önce 20/20 denemede Oynat → hemen Durdur oluyordu
            int fails = 0, doubleClicks = 0;
            const int tries = 5;
            for (int i = 0; i < tries; i++)
            {
                form.Player.Pause();
                form.Player.Seek(0);
                Pump(() => !form.Player.IsPlaying && form.Player.CurrentFrame == 0, 2000);
                int clicks = 0;
                EventHandler h = (s, e) => clicks++;
                form.Transport.PlayButton.Click += h;
                int play0 = form.Player.PlayRequests, pause0 = form.Player.PauseRequests;
                MessageClick(form.Transport.PlayButton);
                Pump(() => false, 600);
                form.Transport.PlayButton.Click -= h;
                bool ok = form.Player.IsPlaying && form.Player.CurrentFrame >= 10 && form.Player.PlayRequests == play0 + 1 && form.Player.PauseRequests == pause0;
                if (!ok) fails++;
                if (clicks != 1) doubleClicks++;
                if (i == 0)
                    info("Oynat'a tık #1: Click " + clicks + " kez, Play isteği " + (form.Player.PlayRequests - play0) + ", Pause isteği " + (form.Player.PauseRequests - pause0)
                        + ", kare 0 → " + form.Player.CurrentFrame + ", kuyruk " + form.Player.QueueLength + ", işlenen komut " + form.Player.CommandsProcessed
                        + ", son komuttan bu yana " + form.Player.MsSinceLastCommand.ToString("0", CultureInfo.InvariantCulture) + " ms");
            }
            check("Oynat'a gerçek tık (WM_LBUTTONDOWN/UP) → her seferinde TAM 1 Click (" + (tries - doubleClicks) + "/" + tries + ")", doubleClicks == 0);
            check("Oynat'a gerçek tık → oynuyor ve kafa ilerliyor, Pause isteği yok (" + (tries - fails) + "/" + tries + ")", fails == 0);
            check("(d) kuyruk boş ve komutlar işleniyor (kuyruk " + form.Player.QueueLength + ", son komut " + form.Player.MsSinceLastCommand.ToString("0", CultureInfo.InvariantCulture) + " ms önce)",
                form.Player.QueueLength == 0 && form.Player.MsSinceLastCommand >= 0 && form.Player.MsSinceLastCommand < 2000);

            // 2) Oynarken ikinci tık → durur
            MessageClick(form.Transport.PlayButton);
            check("oynarken tık → durdu", Pump(() => !form.Player.IsPlaying, 1000));

            // 3) Kare ileri düğmesi: tek tık = tek kare (çift Click iki kare atlatıyordu)
            form.Player.Seek(10);
            Pump(() => form.Player.CurrentFrame == 10, 2000);
            MessageClick(form.Transport.ForwardButton);
            Pump(() => false, 300);
            check("'kare ▶' gerçek tık → TAM 1 kare (10 → " + form.Player.TargetFrame + ")", form.Player.TargetFrame == 11);

            // 4) Odak başka kontroldeyken (zaman çizgisi / arama kutusu) ilk tık da çalışır mı
            RoundInputBox search = AllControls<RoundInputBox>(form).FirstOrDefault(c => c.Visible);
            if (search != null)
            {
                search.InnerTextBox.Focus();
                Pump(() => false, 100);
                form.Player.Seek(0);
                Pump(() => form.Player.CurrentFrame == 0, 2000);
                MessageClick(form.Transport.PlayButton);
                check("odak arama kutusundayken Oynat'a ilk tık oynatır (odak almakla kalmaz)", Pump(() => form.Player.IsPlaying && form.Player.CurrentFrame > 5, 2000));
                form.Player.Pause();
                Pump(() => !form.Player.IsPlaying, 1000);
            }
            form.Timeline.Focus();
            form.Player.Seek(0);
            Pump(() => form.Player.CurrentFrame == 0, 2000);
            MessageClick(form.Transport.PlayButton);
            check("odak zaman çizgisindeyken Oynat'a ilk tık oynatır", Pump(() => form.Player.IsPlaying && form.Player.CurrentFrame > 5, 2000));
            form.Player.Pause();
            Pump(() => !form.Player.IsPlaying, 1000);

            // 5) ToggleSwitch: tek tık tek değişim
            using (var tf = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), Size = new Size(200, 100), TopMost = true })
            {
                var ts = new ToggleSwitch { Location = new Point(10, 10), Size = new Size(60, 30) };
                tf.Controls.Add(ts);
                tf.Show();
                Pump(() => false, 100);
                MessageClick(ts);
                Pump(() => false, 100);
                check("ToggleSwitch gerçek tık → açıldı (çift Click'te değişmeden kalıyordu)", ts.Checked);
            }

            // 6) (c) Açılış yolları: sürükle-bırak ile video açma sonrası Oynat'a tık
            form.Close();
            Pump(() => false, 200);
            var f2 = new TestEditorForm(Effects) { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
            f2.Show();
            f2.Activate();
            DropFileOnForm(f2, sourceVideo);
            if (Pump(() => f2.Session.Document.Media != null && !f2.IsImporting && f2.Preview.ShownFrame >= 0, 60000))
            {
                MessageClick(f2.Transport.PlayButton);
                check("(c) video sürükle-bırak ile açıldı → Oynat'a tık oynatır", Pump(() => f2.Player.IsPlaying && f2.Player.CurrentFrame > 5, 2000));
                f2.Player.Pause();
            }
            else check("(c) sürükle-bırak ile video açılamadı: " + f2.StatusText, false);
            f2.Close();
            Pump(() => false, 200);

            // 7) (c) Uygulamanın kendi kurucusu: new EditorForm() (yerleşik + kullanıcı efektleri, BLL kütüphanesi; veritabanı gerekir)
            EditorForm f3 = null;
            try { f3 = new EditorForm(); }
            catch (Exception ex) { info("(c) new EditorForm() kurulamadı (veritabanı yok olabilir): " + ex.Message); }
            if (f3 != null)
            {
                f3.StartPosition = FormStartPosition.Manual;
                f3.Location = new Point(0, 0);
                f3.Show();
                f3.Activate();
                Execute(f3, "setMedia", new JObject
                {
                    ["path"] = m.Path, ["fps"] = m.Fps.ToString(), ["durationMs"] = m.DurationMs, ["width"] = m.Width, ["height"] = m.Height
                });
                Pump(() => f3.Preview.ShownFrame >= 0, 5000);
                MessageClick(f3.Transport.PlayButton);
                check("(c) uygulamanın kurucusu new EditorForm() → oynatıcı bağlı, Oynat'a tık oynatır", Pump(() => f3.Player.IsPlaying && f3.Player.CurrentFrame > 5, 2000));
                f3.Player.Pause();
                f3.Close();
            }
        }

        private static List<T> AllControls<T>(Control parent) where T : Control
        {
            var list = new List<T>();
            CollectControls(parent, list);
            return list;
        }

        // ---------------------------------------------------------------- Ses (sahte çıkış)

        private static void RunAudioTests(Media m, Media silent)
        {
            Section("G35-2) Önizleme sesi: sahte çıkış (gerçek zamanlı tüketir)");
            ProjectDocument doc = MakeDoc(m);
            int created0 = FakeCount();
            var player = new PreviewPlayer(Effects);
            var errors = new List<string>();
            player.Error += (s, e) => { lock (errors) errors.Add(e.Message); };
            player.SetDocument(doc);
            player.Open(m.Path, m.Fps, m.Width, m.Height, m.DurationMs);
            Check("açılış karesi geldi", WaitFrame(player, 0, 5000) != null);
            Check("açmak ses yolunu açmadı (çıkış yalnız Oynat'ta)", FakeCount() == created0 && player.AudioStarts == 0);

            player.Play();
            Check("Oynat → ses saati başladı (AudioClockMs ≥ 0)", Wait(() => player.AudioClockMs >= 0, 3000));
            FakeAudioOutput fake = LastFake();
            Thread.Sleep(600);
            long played = fake == null ? 0 : fake.PlayedFrames;
            Check("çalınan örnek arttı (" + played + " > " + (AudioReader.SampleRate * 3 / 10) + ")", played > AudioReader.SampleRate * 3 / 10);

            // Eşzamanlama: ses saati ile çizilen karenin zamanı arasındaki fark
            var diffs = new List<double>();
            for (int i = 0; i < 40; i++)
            {
                long clock = player.AudioClockMs;
                long frame = player.CurrentFrame;
                if (clock >= 0 && player.IsPlaying) diffs.Add(clock - TimeMap.MsOfFrame(m.Fps, frame));
                Thread.Sleep(15);
            }
            diffs.Sort();
            double worst = diffs.Count == 0 ? double.MaxValue : Math.Max(Math.Abs(diffs[0]), Math.Abs(diffs[diffs.Count - 1]));
            Console.WriteLine("   (ölçüm) ses saati − kare zamanı: en küçük " + (diffs.Count > 0 ? Inv(diffs[0]) : "-") + " ms, ortanca "
                + (diffs.Count > 0 ? Inv(diffs[diffs.Count / 2]) : "-") + " ms, en büyük " + (diffs.Count > 0 ? Inv(diffs[diffs.Count - 1]) : "-") + " ms (" + diffs.Count + " örnek)");
            Check("ses saati ile kafa farkı ≤ 40 ms (en kötü " + Inv(worst) + " ms)", diffs.Count >= 20 && worst <= 40);

            player.Pause();
            Check("Pause → durdu", Wait(() => !player.IsPlaying, 1000));
            Thread.Sleep(50);
            long w0 = fake == null ? 0 : fake.TotalWrittenFrames;
            Thread.Sleep(300);
            Check("Pause → ses durdu: yeni örnek yazılmıyor, ses saati kapalı, çalınan sayaç sıfırlandı",
                fake != null && fake.TotalWrittenFrames == w0 && player.AudioClockMs == -1 && fake.PlayedFrames == 0);

            // Seek: oynarken yeni konumdan yeniden başlar
            player.Seek(0);
            Wait(() => player.CurrentFrame == 0, 2000);
            player.Play();
            Wait(() => player.AudioClockMs >= 0, 3000);
            int starts0 = player.AudioStarts;
            player.Seek(60);   // 2000 ms
            bool restarted = Wait(() => player.AudioStarts > starts0 && player.AudioClockMs >= 2000, 3000);
            long clockAfter = player.AudioClockMs;
            Check("oynarken Seek(60) → ses yeniden başladı, ses saati yeni konumdan (" + clockAfter + " ms, beklenen 2000–2500)",
                restarted && clockAfter >= 2000 && clockAfter <= 2500);
            Check("Seek sonrası kafa da yeni konumdan ilerliyor (kare " + player.CurrentFrame + " ≥ 60)", Wait(() => player.CurrentFrame >= 62, 2000));

            // Ses seviyesi ve sessiz: örnekler çıkışın Volume'u ile çarpılır
            player.SetVolume(0.5, false);
            Check("ses seviyesi %50 → çıkış Volume 0,5", Wait(() => fake != null && Math.Abs(LastFake().Volume - 0.5f) < 1e-6, 1000));
            player.SetVolume(0.5, true);
            Check("Sessiz → çıkış Volume 0 (saat sürer: kafa ilerlemeye devam)", Wait(() => LastFake().Volume == 0f, 1000) && player.IsPlaying);
            player.SetVolume(0.8, false);
            player.Pause();
            Wait(() => !player.IsPlaying, 1000);

            // Sona varınca ses durur
            player.Seek(m.FrameCountHint() - 10);
            Wait(() => player.CurrentFrame == m.FrameCountHint() - 10, 3000);
            player.Play();
            Check("sona varınca oynatma ve ses durdu", Wait(() => !player.IsPlaying, 3000) && Wait(() => player.AudioClockMs == -1, 500));
            player.Dispose();
            lock (errors) Check("oynatıcı hata bildirmedi" + (errors.Count > 0 ? ": " + errors[0] : ""), errors.Count == 0);

            Section("G35-3) Sessiz video: ses yolu hiç açılmaz");
            int created1 = FakeCount();
            var p2 = new PreviewPlayer(Effects);
            p2.SetDocument(MakeDoc(silent));
            p2.Open(silent.Path, silent.Fps, silent.Width, silent.Height, silent.DurationMs);
            WaitFrame(p2, 0, 5000);
            p2.Play();
            Check("sessiz video oynuyor (Stopwatch saati)", Wait(() => p2.CurrentFrame >= 10, 3000));
            Check("ses çıkışı hiç yaratılmadı, AudioStarts = 0, ses saati -1 (" + (FakeCount() - created1) + ", " + p2.AudioStarts + ", " + p2.AudioClockMs + ")",
                FakeCount() == created1 && p2.AudioStarts == 0 && p2.AudioClockMs == -1);
            p2.Dispose();

            Section("G35-4) Ses aygıtı yok: sessiz devam, bir kez bilgi");
            _fakeOpenFails = true;
            var p3 = new PreviewPlayer(Effects);
            int notices = 0;
            p3.AudioNotice += (s, e) => Interlocked.Increment(ref notices);
            p3.SetDocument(MakeDoc(m));
            p3.Open(m.Path, m.Fps, m.Width, m.Height, m.DurationMs);
            WaitFrame(p3, 0, 5000);
            p3.Play();
            Check("aygıt yokken görüntü yine oynuyor", Wait(() => p3.CurrentFrame >= 10, 3000));
            p3.Pause();
            Wait(() => !p3.IsPlaying, 1000);
            p3.Play();
            Wait(() => p3.IsPlaying, 1000);
            Thread.Sleep(200);
            Check("bilgi mesajı TAM 1 kez (iki Oynat'ta) (" + notices + ")", notices == 1);
            p3.Dispose();
            _fakeOpenFails = false;
        }

        /// <summary>Gerçek waveOut aygıtıyla küçük deneme: ses seviyesi 0 (hoparlörden ses çıkmaz), ses saati gerçekten ilerliyor mu.</summary>
        private static void RunRealDeviceTest(Media m)
        {
            Section("G35-5) Gerçek ses aygıtı (waveOut, seviye 0: duyulmaz)");
            string error;
            using (var probe = new WaveOutAudioOutput())
            {
                if (!probe.Open(out error))
                {
                    Console.WriteLine("  BİLGİ  gerçek ses aygıtı açılamadı (" + error + "); el denemesini başmühendis yapacak.");
                    return;
                }
            }
            var player = new PreviewPlayer(Effects, () => new WaveOutAudioOutput());
            player.SetVolume(0, true);
            player.SetDocument(MakeDoc(m));
            player.Open(m.Path, m.Fps, m.Width, m.Height, m.DurationMs);
            WaitFrame(player, 0, 5000);
            player.Play();
            bool started = Wait(() => player.AudioClockMs > 0, 3000);
            var diffs = new List<double>();
            var sw = Stopwatch.StartNew();
            long clock0 = player.AudioClockMs;
            for (int i = 0; i < 40; i++)
            {
                long clock = player.AudioClockMs;
                long frame = player.CurrentFrame;
                if (clock >= 0 && player.IsPlaying) diffs.Add(clock - TimeMap.MsOfFrame(m.Fps, frame));
                Thread.Sleep(15);
            }
            double wallMs = sw.Elapsed.TotalMilliseconds;
            long advanced = player.AudioClockMs - clock0;
            player.Pause();
            Wait(() => !player.IsPlaying, 1000);
            player.Dispose();
            diffs.Sort();
            double worst = diffs.Count == 0 ? double.MaxValue : Math.Max(Math.Abs(diffs[0]), Math.Abs(diffs[diffs.Count - 1]));
            Console.WriteLine("   (ölçüm) gerçek aygıt: ses saati " + Inv(wallMs) + " ms'de " + advanced + " ms ilerledi; ses − kare en kötü " + Inv(worst) + " ms");
            Check("gerçek aygıtta ses saati başladı ve gerçek zamanla ilerliyor (±25 %)", started && advanced > wallMs * 0.75 && advanced < wallMs * 1.25);
            Check("gerçek aygıtta ses − kare farkı ≤ 40 ms (en kötü " + Inv(worst) + ")", diffs.Count >= 20 && worst <= 40);
        }

        // ---------------------------------------------------------------- Tam ekran

        private static void RunFullscreenTests(Media m, Media portrait)
        {
            Section("G35-6) Tam ekran önizleme");
            var form = new TestEditorForm(Effects)
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000)
            };
            form.Show();
            Application.DoEvents();
            Execute(form, "setMedia", new JObject
            {
                ["path"] = m.Path, ["fps"] = m.Fps.ToString(), ["durationMs"] = m.DurationMs, ["width"] = m.Width, ["height"] = m.Height
            });
            Pump(() => form.Preview.ShownFrame >= 0, 5000);

            // (b) Boşluk: arama kutusundayken yazıya gider, zaman çizgisindeyken Oynat/Durdur
            RoundInputBox search = AllControls<RoundInputBox>(form).FirstOrDefault(c => c.Visible);
            if (search != null)
            {
                form.ActiveControl = search.InnerTextBox;
                Check("(b) odak arama kutusundayken Boşluk/F/J kısayol DEĞİL (yazıya gider)",
                    !form.Transport.HandleKey(Keys.Space) && !form.Transport.HandleKey(Keys.F) && !form.Transport.HandleKey(Keys.J));
            }
            try { form.ActiveControl = form.Timeline; } catch (ArgumentException) { }
            bool spaceHandled = form.Transport.HandleKey(Keys.Space);
            Check("(b) odak zaman çizgisindeyken Boşluk → Oynat", spaceHandled && Pump(() => form.Player.IsPlaying, 1500));

            long before = form.Player.CurrentFrame;
            form.ToggleFullscreen();
            FullscreenPreviewForm fs = form.Fullscreen;
            Check("Tam ekran açıldı (kenarlıksız, formun ekranını kaplıyor)", fs != null && Pump(() => fs.Visible, 2000)
                && fs.FormBorderStyle == FormBorderStyle.None && fs.Bounds == Screen.FromControl(form).Bounds);
            Check("oynarken açılınca oynamaya devam (kafa " + before + " → ilerliyor), tam ekran görünümü kare çiziyor",
                fs != null && Pump(() => form.Player.IsPlaying && form.Player.CurrentFrame > before + 10 && fs.View.ShownFrame > before, 3000));

            // Fare kıpırdamazsa şerit gizlenir; hareket (ya da tuş) gösterir
            if (fs != null)
            {
                fs.SimulateIdle(true);
                Check("boşta: alt şerit gizlendi", !fs.BarVisible);
                fs.SimulateIdle(false);
                Check("hareket: alt şerit göründü", fs.BarVisible);
                InvokeCmdKey(fs, Keys.Space);
                Check("tam ekranda Boşluk → durdu", Pump(() => !form.Player.IsPlaying, 1500));
                long f0 = form.Player.TargetFrame;
                InvokeCmdKey(fs, Keys.Right);
                Check("tam ekranda → bir kare (" + f0 + " → " + form.Player.TargetFrame + ")", form.Player.TargetFrame == f0 + 1);
                form.Player.Play();
                Pump(() => form.Player.IsPlaying, 1000);
                InvokeCmdKey(fs, Keys.Escape);
                Check("Esc → tam ekran kapandı", Pump(() => form.Fullscreen == null && fs.IsDisposed, 2000));
                long after = form.Player.CurrentFrame;
                Check("çıkınca editör aynı oynatıcıyla sürüyor (oynuyor, editör görünümü kare alıyor)",
                    Pump(() => form.Player.IsPlaying && form.Preview.ShownFrame > after, 2000));
            }
            form.Player.Pause();
            Pump(() => !form.Player.IsPlaying, 1000);

            Check("F tuşu → tam ekran", form.Transport.HandleKey(Keys.F) && Pump(() => form.Fullscreen != null && form.Fullscreen.Visible, 2000));
            fs = form.Fullscreen;
            if (fs != null)
            {
                InvokeCmdKey(fs, Keys.F);
                Check("tam ekranda F → çıktı", Pump(() => form.Fullscreen == null, 2000));
            }
            InvokeDoubleClick(form.Preview.Surface);
            Check("önizlemeye çift tık → tam ekran", Pump(() => form.Fullscreen != null && form.Fullscreen.Visible, 2000));
            fs = form.Fullscreen;
            if (fs != null)
            {
                InvokeDoubleClick(fs.View.Surface);
                Check("tam ekranda çift tık → çıktı", Pump(() => form.Fullscreen == null, 2000));
            }
            form.Transport.FullscreenButton.PerformClick();
            Check("'Tam ekran' düğmesi → tam ekran", Pump(() => form.Fullscreen != null, 2000));
            fs = form.Fullscreen;
            if (fs != null)
            {
                fs.Transport.FullscreenButton.PerformClick();   // tam ekrandaki "Çık (Esc)"
                Check("tam ekrandaki 'Çık' düğmesi → çıktı", Pump(() => form.Fullscreen == null, 2000));
            }

            // Ses ayarı iki çubuk arasında ortak (aynı oynatıcı)
            form.Transport.VolumeSlider.Value = 40;
            form.Transport.ToggleMute();   // G43-c2: 🔊 artık ses panelini açar; sessiz aç/kapa panelin içindeki düğmede
            Application.DoEvents();
            Check("ses düğmesi → Sessiz simgesi (etkin), oynatıcı sessiz %40", form.Transport.IsMuted && form.Player.Muted && Math.Abs(form.Player.Volume - 0.4) < 1e-6
                && form.Transport.MuteButton.Glyph == IconGlyphs.Mute && form.Transport.MuteButton.Checked);
            form.ToggleFullscreen();
            fs = form.Fullscreen;
            Check("tam ekran çubuğu aynı ses ayarını gösteriyor", fs != null && fs.Transport.IsMuted && (int)fs.Transport.VolumeSlider.Value == 40);
            if (fs != null) { fs.Close(); Pump(() => form.Fullscreen == null, 2000); }
            form.Transport.ToggleMute();
            form.Transport.VolumeSlider.Value = 80;
            Application.DoEvents();

            // Ekran görüntüleri: editör (yeni oynatma çubuğu) iki temada + tam ekran
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Application.DoEvents();
                string name = theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light";
                string png = Path.Combine(_dir, "screen_g35_editor_" + name + ".png");
                string how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents);
                Console.WriteLine("  BİLGİ  " + png + " — " + how);
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            form.Location = new Point(-32000, -32000);
            Application.DoEvents();

            // Dikey video: görüntü ekranın ortasında, oranı doğru
            Execute(form, "setMedia", new JObject
            {
                ["path"] = portrait.Path, ["fps"] = portrait.Fps.ToString(), ["durationMs"] = portrait.DurationMs, ["width"] = portrait.Width, ["height"] = portrait.Height
            });
            Pump(() => form.Player.Width == 270 && form.Preview.ShownFrame >= 0, 5000);
            form.ToggleFullscreen();
            fs = form.Fullscreen;
            if (fs == null) { Check("dikey: tam ekran açıldı", false); }
            else
            {
                Pump(() => fs.View.ImageRect.Width > 0, 3000);
                Pump(() => false, 200);
                RectangleF r = fs.View.ImageRect;
                Size area = fs.View.Surface.ClientSize;
                double expectedW = area.Height * 270.0 / 480.0;
                double cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;
                Console.WriteLine("   (ölçüm) dikey tam ekran: alan " + area.Width + "x" + area.Height + ", görüntü " + Inv(r.Left) + "," + Inv(r.Top) + " " + Inv(r.Width) + "x" + Inv(r.Height));
                Check("dikey: yükseklik ekranı doldurur, genişlik 9:16 (±1 px) (" + Inv(r.Width) + " ≈ " + Inv(expectedW) + ")",
                    Math.Abs(r.Height - area.Height) <= 1 && Math.Abs(r.Width - expectedW) <= 1);
                Check("dikey: görüntü ekranın ortasında (±1 px) (merkez " + Inv(cx) + "," + Inv(cy) + ")",
                    Math.Abs(cx - area.Width / 2.0) <= 1 && Math.Abs(cy - area.Height / 2.0) <= 1);
                fs.SimulateIdle(true);
                string png = Path.Combine(_dir, "screen_g35_fullscreen_portrait.png");
                string how = SandboxShared.ScreenCapture.Capture(fs, png, Application.DoEvents);
                Console.WriteLine("  BİLGİ  " + png + " — " + how);
                fs.Close();
                Pump(() => form.Fullscreen == null, 2000);
            }

            form.Close();
            Application.DoEvents();
            Check("form kapandı, oynatıcı iş parçacığı bitti", Wait(() => form.Player.IsStopped, 3000));
        }

        private static void InvokeCmdKey(Form f, Keys key)
        {
            var msg = new Message();
            MethodInfo mi = typeof(Form).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic);
            mi.Invoke(f, new object[] { msg, key });
            Application.DoEvents();
        }

        private static void InvokeDoubleClick(Control c)
        {
            typeof(Control).GetMethod("OnDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, new object[] { EventArgs.Empty });
            Application.DoEvents();
        }

        private static long FrameCountHint(this Media m)
        {
            return Math.Max(1, TimeMap.FrameAtMs(m.Fps, m.DurationMs));
        }
    }

    /// <summary>
    /// Bir exe'yi AYRI bir Windows masaüstünde (CreateDesktop) çalıştırır. O masaüstündeki pencereler ekran kilitliyken de
    /// WindowFromPoint'te görünür: gerçek fare olay zinciri (WM_LBUTTONDOWN/UP) test edilebilir. Gerçek kullanıcının
    /// fareciğine/ekranına dokunmaz.
    /// </summary>
    internal static class PrivateDesktop
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public int cb;
            public string lpReserved, lpDesktop, lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr devmode, int flags, uint access, IntPtr sa);
        [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcess(string app, string cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string cwd, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
        [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(IntPtr h, out uint code);
        [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr h, uint code);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

        private const uint GENERIC_ALL = 0x10000000;
        private const uint CREATE_NO_WINDOW = 0x08000000;

        /// <summary>Çıkış kodu; masaüstü/süreç yaratılamazsa int.MinValue ve error.</summary>
        public static int Run(string exe, string args, int timeoutMs, out string error, Action<int> beforeKill = null)
        {
            error = null;
            string name = "EditorUiSandbox_" + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture);
            IntPtr desk = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, GENERIC_ALL, IntPtr.Zero);
            if (desk == IntPtr.Zero) { error = "CreateDesktop hata " + Marshal.GetLastWin32Error(); return int.MinValue; }
            try
            {
                var si = new STARTUPINFO { cb = Marshal.SizeOf(typeof(STARTUPINFO)), lpDesktop = name };
                PROCESS_INFORMATION pi;
                if (!CreateProcess(exe, "\"" + exe + "\" " + args, IntPtr.Zero, IntPtr.Zero, false, CREATE_NO_WINDOW, IntPtr.Zero, null, ref si, out pi))
                {
                    error = "CreateProcess hata " + Marshal.GetLastWin32Error();
                    return int.MinValue;
                }
                try
                {
                    if (WaitForSingleObject(pi.hProcess, (uint)timeoutMs) != 0)
                    {
                        beforeKill?.Invoke(pi.dwProcessId);   // G82: sonlandırmadan önce tanı (yalnız bu çocuk)
                        TerminateProcess(pi.hProcess, 3);
                        error = "çocuk süreç " + timeoutMs / 1000 + " sn'de bitmedi";
                        return 3;
                    }
                    uint code;
                    GetExitCodeProcess(pi.hProcess, out code);
                    return (int)code;
                }
                finally
                {
                    CloseHandle(pi.hProcess);
                    CloseHandle(pi.hThread);
                }
            }
            finally { CloseDesktop(desk); }
        }
    }
}
