using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Project;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// Editör ekranının testi: A) PreviewPlayer tek başına, B) EditorForm ekran dışında (PNG ile doğrulanır).
    /// Argümansız çalışır, çıktıyı %TEMP%\EditorUiSandbox'a yazar. Her kontrol GEÇTİ/KALDI yazar; çıkış kodu 0/1.
    /// </summary>
    internal static partial class Program
    {
        private static int _failed;
        // Yerleşik efekt sayısı sabit değil (M2'de efekt eklendikçe artar): testler bunu kütüphaneden okur
        private static readonly int BuiltInCount = MyProject.Effects.BuiltInEffects.LoadAll().Count;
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

        /// <summary>Test formu: engelleyici hata penceresi (MessageBox) açmaz, KALDI yazar. Sessiz asılmayı önler.</summary>
        private sealed class TestEditorForm : EditorForm
        {
            public TestEditorForm(IEffectSource effects, IEditorLibrary library = null) : base(effects, library)
            {
                Project.Dialogs = new FakeProjectDialogs();   // gerçek "Kaydet?" / dosya seçici testte açılmasın
            }

            /// <summary>Pencere etkinleşmesini taklit eder (gerçek odak olmadan OnActivated yolunu çalıştırır).</summary>
            public void RaiseActivated() { OnActivated(EventArgs.Empty); }

            /// <summary>G83: "PNG dizisi mi?" sorusunun testteki cevabı (yoksa gerçek pencere açılır).</summary>
            public Func<MyProject.Video.PngSequenceInfo, SequenceChoice> SequenceAnswer;
            internal override SequenceChoice AskSequence(MyProject.Video.PngSequenceInfo sequence)
            {
                return SequenceAnswer != null ? SequenceAnswer(sequence) : base.AskSequence(sequence);
            }

            protected override void ShowBlockingError(string message)
            {
                _failed++;
                Console.WriteLine("  KALDI  engelleyici hata penceresi açılacaktı: " + message);
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006)
            // G35 tık testinin çocuk süreci (ayrı masaüstünde; check.ps1 argümansız çalıştırır)
            if (args.Length > 0 && args[0] == ClickProbeArg) return RunClickProbeChild(args);
            if (args.Length > 0 && args[0] == G59ChildArg) return RunG59Child(args);   // G59: kilitli ekranda tık testleri özel masaüstünde
            if (args.Length > 0 && args[0] == G68ChildArg) return RunG68Child(args);   // G68: aynı yöntem
            if (args.Length > 0 && (args[0] == G71Arg || args[0] == G71ChildArg)) return RunG71Entry(args);   // G71: aynı yöntem ("--g71" = yalnız G71)
            if (args.Length > 1 && args[0] == G70ChildArg) return RunG70Child(args);   // G70: aynı yöntem ("--g70-child --only" = yalnız G70)
            if (args.Length > 3 && args[0] == G82ChildArg) return RunG82Child(args);   // G82: kapanış senaryosu (ayrı süreç)
            if (args.Length > 0 && (args[0] == G98Arg || args[0] == G9834Arg || args[0] == G107Arg || args[0] == G98ShotsArg || args[0] == G98ChildArg)) return RunG98Entry(args);   // G98: yeni düzen
            if (args.Length > 0 && (args[0] == G96Arg || args[0] == G96ShotsArg || args[0] == G96ChildArg)) return RunG96Entry(args);   // G96: "--g96" = yalnız G96
            if (args.Length > 0 && args[0] == G82Arg) return RunG82Only();               // "--g82" = yalnız G82
            if (args.Length > 1 && args[0] == PartArg) return RunPartOnDesktop(args[1]);   // "--parca 2" = 2. parça kendi masaüstünde (2..5)
            Console.OutputEncoding = new UTF8Encoding(false);
            if (args.Length > 1 && args[0] == PartChildArg) Console.SetOut(new StreamWriter(args[1], false, new UTF8Encoding(false)) { AutoFlush = true });
            // Önizleme sesi testte hoparlörden çalmasın: gerçek zamanlı tüketen sahte çıkış (G35)
            PreviewPlayer.DefaultAudioOutput = NewFakeOutput;
            // G54: testlerde önizleme CPU'da (GL yüzeyi DrawToBitmap'te siyah çıkar); GPU yolu G54Tests'te açıkça sınanır
            EditorForm.PreviewBackend = MyProject.Engine.Render.RenderBackend.Cpu;
            // İşlenmemiş istisna modal pencere açıp check.ps1'i kilitlemesin: konsola yaz, çıkış kodu 1
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Console.WriteLine("KALDI  işlenmemiş istisna: " + e.ExceptionObject); Environment.Exit(1); };

            // Testler gerçek bir mesaj döngüsünün içinde çalışır (uygulamadaki gibi): "await" sonrası devam, havuz iş parçacığına değil
            // UI (STA) iş parçacığına döner. Konsolda döngü yoksa devam havuzda sürer ve ilk kez gösterilen bir kontrolün tutamağı
            // (AllowDrop → OLE) STA dışında yaratılıp "DragDrop kaydı yapılamadı" hatası verir.
            // Bekçi: bir adım sessizce asılırsa (ör. modal pencere) check.ps1 sonsuza dek beklemesin (G109: 2–5. parçalar ~15 dakika tutuyor, 1. parça da var; sınır 15'ten 25'e çıktı)
            var watchdog = new System.Threading.Timer(_ =>
            {
                Console.WriteLine("KALDI  zaman aşımı: EditorUiSandbox 25 dakikada bitmedi (bir adım asılı kalmış olabilir)");
                Environment.Exit(1);
            }, null, TimeSpan.FromMinutes(25), System.Threading.Timeout.InfiniteTimeSpan);
            int exit = 1;
            using (var host = new Form { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) })
            {
                host.Shown += (s, e) => host.BeginInvoke(new Action(() => { exit = RunAll(); host.Close(); }));
                Application.Run(host);
            }
            return exit;
        }

        private static int RunAll()
        {
            _dir = Path.Combine(Path.GetTempPath(), "EditorUiSandbox");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            Directory.CreateDirectory(_dir);
            MediaImporter.CacheDirectory = Path.Combine(_dir, "cache");
            // Tema düğmesi/SetTheme ayarı KAYDEDER: kullanıcının gerçek ayar dosyasına dokunulmasın (ThemeUiSandbox ile aynı yöntem)
            MyProject.UI.Settings.UserSettings.PathOverride = Path.Combine(_dir, "settings.json");
            MyProject.UI.Editor.ShortcutMap.SettingsPathOverride = Path.Combine(_dir, "shortcuts.json");   // G43-b: gerçek %APPDATA% dosyasına dokunma
            try { File.Delete(MyProject.UI.Editor.ShortcutMap.SettingsPath); } catch (IOException) { }
            // Otomatik kayıtlar da test klasörüne (kullanıcının gerçek kurtarma dosyalarına dokunulmasın)
            ProjectController.AutosaveDirectoryOverride = Path.Combine(_dir, "autosave");
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Console.WriteLine("Çalışma klasörü: " + _dir);

            try
            {
                Media landscape = MakeMedia("yatay", "testsrc2=size=1280x720:rate=30:duration=4", true);
                Media portrait = MakeMedia("dikey", "testsrc2=size=720x1280:rate=30:duration=2", true);
                Media silent = MakeMedia("sessiz", "testsrc2=size=640x360:rate=30:duration=2", false);
                if (Environment.GetEnvironmentVariable("G89_ONLY") == "1") RunG89Tests(landscape);   // hızlı yineleme (yalnız G89); check.ps1 bu değişkeni kurmaz
                else if (Environment.GetEnvironmentVariable("G50B_ONLY") == "1")
                {
                    RunG50bTests(landscape);   // hızlı yineleme (yalnız G50-b); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G42_ONLY") == "1")
                {
                    RunG42Tests(landscape);   // hızlı yineleme (yalnız G42); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G43_ONLY") == "1")
                {
                    RunG43Tests(landscape);   // hızlı yineleme (yalnız G43/G43-b/G43-c); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G44_ONLY") == "1")
                {
                    RunG44Tests(landscape);   // hızlı yineleme (yalnız G44); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G54_ONLY") == "1")
                {
                    RunG54Tests(landscape);   // hızlı yineleme (yalnız G54); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G57B_ONLY") == "1")
                {
                    RunG57bTests(landscape);   // hızlı yineleme (yalnız G57-B); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G53_ONLY") == "1")
                {
                    RunG53Tests(landscape);   // hızlı yineleme (yalnız G53)
                }
                else if (Environment.GetEnvironmentVariable("G64_ONLY") == "1")
                {
                    RunG64Tests(landscape);   // hızlı yineleme (yalnız G64); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G63_ONLY") == "1")
                {
                    RunG63Tests(landscape);   // hızlı yineleme (yalnız G63); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G59_ONLY") == "1")
                {
                    RunG59Tests(landscape);   // hızlı yineleme (yalnız G59); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G47_ONLY") == "1")
                {
                    RunG47Tests(landscape);   // hızlı yineleme (yalnız G47); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G46_ONLY") == "1")
                {
                    RunG46Tests(landscape);   // hızlı yineleme (yalnız G46); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G49_ONLY") == "1")
                {
                    RunG49Tests(landscape);   // hızlı yineleme (yalnız G49); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G79_ONLY") == "1")
                {
                    RunG79Tests(landscape);   // hızlı yineleme (yalnız G79); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G80_ONLY") == "1")
                {
                    RunG80Tests(landscape);   // hızlı yineleme (yalnız G80); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G81_ONLY") == "1")
                {
                    RunG81Tests(landscape);   // hızlı yineleme (yalnız G81); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("T52_ONLY") == "1")
                {
                    RunT52Tests(landscape);   // hızlı yineleme (yalnız T5-2)
                }
                else if (Environment.GetEnvironmentVariable("G86_ONLY") == "1")
                {
                    RunG86Tests(landscape);   // hızlı yineleme (yalnız G86); check.ps1 bu değişkeni kurmaz
                    RunG862Tests(landscape);
                    RunG862CopyTests(landscape);
                    RunG93Tests(landscape);
                }
                else if (Environment.GetEnvironmentVariable("G68_ONLY") == "1")
                {
                    RunG68Tests(landscape);   // hızlı yineleme (yalnız G68); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("T2B_ONLY") == "1")
                {
                    RunT2bTests(landscape);   // hızlı yineleme (yalnız T2b); check.ps1 bu değişkeni kurmaz
                }
                else if (Environment.GetEnvironmentVariable("G83_ONLY") == "1")
                {
                    RunG83Tests(landscape);   // hızlı yineleme (yalnız G83); check.ps1 bu değişkeni kurmaz
                }
                else
                {
                    Part(2, "Player", () => RunPlayerTests(landscape, portrait));
                    Part(2, "Form", () => RunFormTests(landscape));
                    Part(1, "G35", () => RunG35Tests(landscape, portrait, silent));
                    Part(2, "G38", () => RunG38Tests(landscape));
                    Part(2, "Inspector", () => RunInspectorTests(landscape));
                    Part(2, "Layout", () => RunLayoutTests());
                    Part(2, "Shell", () => RunShellTests(landscape));
                    Part(1, "Project", () => RunProjectTests());
                    Part(1, "G49", () => RunG49Tests(landscape));
                    Part(2, "Library", () => RunLibraryTests());
                    Part(2, "G54", () => RunG54Tests(landscape));
                    Part(2, "G50", () => RunG50Tests(landscape));
                    Part(1, "G50b", () => RunG50bTests(landscape));
                    Part(1, "G42", () => RunG42Tests(landscape));
                    Part(2, "G43", () => RunG43Tests(landscape));
                    Part(2, "G44", () => RunG44Tests(landscape));
                    Part(3, "G57b", () => RunG57bTests(landscape));
                    Part(3, "G64", () => RunG64Tests(landscape));
                    Part(3, "G46", () => RunG46Tests(landscape));
                    Part(3, "G60", () => RunG60Tests(landscape));
                    Part(1, "G53", () => RunG53Tests(landscape));
                    Part(2, "G47", () => RunG47Tests(landscape));   // G47: Kütüphanem
                    Part(3, "G63", () => RunG63Tests(landscape));   // G63: Arka planı kaldır (renk anahtarı)
                    Part(3, "G59", () => RunG59Tests(landscape));   // G59: üretici katman
                    Part(3, "G52", () => RunG52Tests(landscape));   // G52: geçiş kartları (ızgara, tek ad) + shaders.com geçişi ekleme
                    Part(3, "G69", () => RunG69Tests(landscape));   // G69: darbe karesi, vuruşlarda geçiş, Çizgi roman
                    Part(4, "G68", () => RunG68Tests(landscape));   // G68: klip zamanı (hız rampası, kare dondurma, ters oynatma)
                    Part(4, "G71", () => RunG71Tests(landscape));   // G71: klip / yazı / kamera denetçisi eşliği
                    Part(4, "G70", () => RunG70Tests(landscape));   // G70: efekt denetçisi eşliği
                    Part(4, "G98-34", () => RunG98Bound("test34"));   // G98: Medya ile ekleme, Değiştir…, vuruş paneli, arama ("--g98-34")
                    Part(4, "G107", () => RunG98Bound("test107"));   // G107 + G109: tempo, kelime düzeltme, anahtar silme, yazı bölme ("--g107")
                    Part(5, "G72", () => RunG72Tests(landscape));   // G72: vuruş / sessizlik / platform ayarları, işaret adı
                    Part(5, "G82", () => RunG82Tests());   // G82: pencereler kapanınca süreç ölüyor mu
                    Part(5, "G79", () => RunG79Tests(landscape));   // G79: ◇ bütün ayarlar, Eğri düğmesi, Ctrl+D sona kadar
                    Part(5, "G83", () => RunG83Tests(landscape));   // G83: PNG dizisi ekleme
                    Part(5, "G80", () => RunG80Tests(landscape));   // G80: koşullu ayar satırları (@showIf)
                    Part(5, "T2b", () => RunT2bTests(landscape));   // T2b: ses efekti + kesme araçları
                    Part(5, "G81", () => RunG81Tests(landscape));   // G81: Göster her yerde, favoriler, katlanan kategoriler
                    Part(5, "G86", () => RunG86Tests(landscape));   // G86-1: editörün İngilizcesi
                    Part(5, "G93", () => RunG93Tests(landscape));   // G93: İngilizce hata iletisi ve geçmiş
                    Part(5, "G862", () => RunG862Tests(landscape));   // G86-2: denetçiler, kütüphane, efekt adları
                    Part(5, "G862C", () => RunG862CopyTests(landscape));   // G86-2: çoğaltma/yapıştırma hiçbir şey düşürmez
                    Part(5, "G89", () => RunG89Tests(landscape));   // G89: kombo editörün içinde
                    Part(5, "G96", () => RunG96Tests(landscape));   // G96: zaman çizgisi katmanları
                    Part(5, "T52", () => RunT52Tests(landscape));   // T5-2: müzik penceresi + kesim raporu
                }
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

        private const string PartArg = "--parca", PartChildArg = "--parca-cocuk";

        /// <summary>
        /// 2–5. parçalardan birini AYRI bir Windows masaüstünde koşar (pencereler öteki parçaları örtmez, gerçek fareye dokunmaz) ve günlüğünü yazar.
        /// 1. parça gerçek imleç ve tekerlek kullandığı için burada koşamaz: EDITORUI_PART=1 ile gerçek ekranda koşulur.
        /// </summary>
        private static int RunPartOnDesktop(string part)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (part.Length != 1 || part[0] < '2' || part[0] > '5') { Console.WriteLine("KALDI  --parca yalnız 2..5 olabilir (verilen: " + part + "); 1. parça için EDITORUI_PART=1 kullanın"); return 1; }
            Environment.SetEnvironmentVariable("EDITORUI_PART", part);
            string log = Path.Combine(Path.GetTempPath(), "EditorUiSandbox_parca" + part + ".log");
            string error;
            int code = PrivateDesktop.Run(System.Reflection.Assembly.GetExecutingAssembly().Location, PartChildArg + " \"" + log + "\"", 16 * 60 * 1000, out error);
            if (File.Exists(log)) Console.WriteLine(File.ReadAllText(log, Encoding.UTF8));
            if (error != null) Console.WriteLine("KALDI  ayrı masaüstü: " + error);
            return error != null ? 1 : code;
        }

        /// <summary>
        /// Tam koşunun bir adımı. EDITORUI_PART = 1..5 ise yalnız o parça koşar (ayrı TEMP klasörleriyle; 2–5 "--parca" ile kendi masaüstünde koşarsa hepsi aynı anda çalışabilir);
        /// değişken yoksa hepsi sırayla koşar. 1 = gerçek fare imlecini ya da ekrandan okumayı kullananlar (tek süreçte, gerçek ekranda), 2 = pencere / SQL, 3, 4, 5 = denetçi ve araçlar.
        /// </summary>
        private static void Part(int part, string name, Action run)
        {
            string only = Environment.GetEnvironmentVariable("EDITORUI_PART");
            if (!string.IsNullOrEmpty(only) && (only.Length != 1 || only[0] < '1' || only[0] > '5'))
                throw new ArgumentException("EDITORUI_PART 1..5 olmalı (verilen: " + only + ").");
            if (!string.IsNullOrEmpty(only) && only != part.ToString(CultureInfo.InvariantCulture)) return;
            var sw = Stopwatch.StartNew();
            run();
            Console.WriteLine("  ADIM " + name + " (parça " + part + "): " + sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " sn");
        }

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

        /// <summary>Küçük resim bekleme süresi: kart sayısıyla orantılı (M2'de yerleşik efekt 16'dan ~44'e çıkıyor; sabit süre sahte KALDI verir).</summary>
        private static int ThumbWaitMs(int baseMs) { return baseMs + 250 * BuiltInCount; }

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
            // Hız yalnız VFX_PERF_STRICT=1 iken kapı; yoksa aşım uyarı olarak yazılır (makine yüklü olabilir)
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            if (avg > 33 && !strict) Console.WriteLine("   UYARI (yavaş, makine yüklü olabilir): " + Inv(avg) + " ms/kare > 33");
            Check("ortalama kare süresi ≤ 33 ms (" + Inv(avg) + ")", counted == 30 && (!strict || avg <= 33));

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
            var form = new TestEditorForm(Effects)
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
            Check("pencere başlığı proje adını (videonun adı) ve '*' içeriyor: " + form.Text, form.Text.StartsWith("yatay_src* — "));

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
            form.Tabs.SelectedIndex = 1; // Liste sekmesi (Ekle düğmesi görünür olmalı)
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

            Section("13b) Home / End kısayolu (G20)");
            form.ActiveControl = form.Timeline; // odak yazı kutusunda değil (orada Home/End satır başı/sonu içindir)
            form.Player.Seek(60);
            Pump(() => form.Player.CurrentFrame == 60, 2000);
            long lastFrame = form.Player.FrameCount - 1;
            bool endHandled = form.Transport.HandleKey(Keys.End);
            Check("End işlendi ve istenen kare hemen son kare (" + form.Player.TargetFrame + " = " + lastFrame + ")", endHandled && form.Player.TargetFrame == lastFrame);
            Check("End → çizilen kare de son kareye geldi", Pump(() => form.Player.CurrentFrame == lastFrame, 3000));
            bool homeHandled = form.Transport.HandleKey(Keys.Home);
            Check("Home işlendi ve istenen kare hemen 0", homeHandled && form.Player.TargetFrame == 0);
            Check("Home → çizilen kare de 0'a geldi", Pump(() => form.Player.CurrentFrame == 0, 3000));
            Check("oynatma kafası ms'i istenen kareyi gösteriyor (" + form.Transport.PlayheadMs + " ms)", form.Transport.PlayheadMs == 0);

            Section("13c) Pencere etkinleşince kullanıcı efektleri yalnız DEĞİŞTİYSE yeniden hazırlanır (G20)");
            {
                string template = MyProject.UI.Effects.EffectTemplates.NewEffectText(null);
                var userSource = new UserEffectSource(new[] { MyProject.Effects.EffectDescriptor.Parse(template).Descriptor });
                var f2 = new TestEditorForm(new CompositeEffectSource(Effects, userSource))
                {
                    ShowInTaskbar = false,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-32000, -32000)
                };
                f2.Show();
                Application.DoEvents();
                int n0 = f2.Player.DocumentUpdates;
                f2.RaiseActivated();
                f2.RaiseActivated();
                Check("efektler değişmedi: iki etkinleşmede SetDocument çağrılmadı (" + (f2.Player.DocumentUpdates - n0) + ")", f2.Player.DocumentUpdates == n0);

                string edited = template.Replace("benim_efektim", "ikinci_efekt");
                userSource.Replace(new[] { MyProject.Effects.EffectDescriptor.Parse(edited).Descriptor });
                f2.RaiseActivated();
                Check("kod değişti: SetDocument bir kez çağrıldı (" + (f2.Player.DocumentUpdates - n0) + ")", f2.Player.DocumentUpdates == n0 + 1);
                f2.RaiseActivated();
                Check("aynı durumda tekrar etkinleşme: yeniden hazırlama yok", f2.Player.DocumentUpdates == n0 + 1);

                // yalnız SkSL metni değişti (kod aynı): yine yeniden hazırlanır
                string body = edited.Replace("float dx = a * sin(", "float dx = a * cos(");
                var bodyParsed = MyProject.Effects.EffectDescriptor.Parse(body);
                if (bodyParsed.Success && body != edited)
                {
                    userSource.Replace(new[] { bodyParsed.Descriptor });
                    f2.RaiseActivated();
                    Check("yalnız SkSL metni değişti: SetDocument bir kez daha çağrıldı (" + (f2.Player.DocumentUpdates - n0) + ")", f2.Player.DocumentUpdates == n0 + 2);
                }
                else Check("şablonda 'sin(' yok ya da ayrıştırılamadı: SkSL-değişti denetimi atlandı", false);
                f2.Close();
                Application.DoEvents();
            }

            Section("14) Form kapanınca oynatıcı bırakılır");
            form.Close();
            Application.DoEvents();
            Check("oynatıcı iş parçacığı bitti", Wait(() => form.Player.IsStopped, 3000));
            Check("ffmpeg kalmadı", Wait(() => MyFfmpegChildren() == 0, 3000));
        }

        // ---------------------------------------------------------------- C) Parametreler sekmesi (DB'siz)

        private sealed class FakeLibrary : IEditorLibrary
        {
            public IList<PresetChoice> GetPresets()
            {
                return new List<PresetChoice>
                {
                    new PresetChoice
                    {
                        PresetId = 1, Name = "Sahte Dalga", EffectRef = "wave",
                        Params = new JObject { ["amplitude"] = 30 },
                        Envelope = new JObject { ["attackMs"] = 20, ["holdMs"] = 100, ["decayMs"] = 300, ["curve"] = "linear" }
                    }
                };
            }

            public DataResult<EffectPreset> SaveItemAsPreset(EffectItem item, string name)
            {
                return DataResult<EffectPreset>.Fail("sahte kütüphane kaydetmez");
            }

            public EffectDefinition FindEffect(string effectRef)
            {
                return null;
            }

            public bool CanSaveCombos { get { return false; } }   // G89: kaydeden sahte kütüphane G89Tests.ComboLibrary
            public bool ComboExists(string name) { return false; }
            public DataResult<int> SaveCombo(string name, JObject content, bool overwrite) { return DataResult<int>.Fail("sahte kütüphane kaydetmez"); }

            // Sahte paket: shake@0, flash@0, shake@250 (sourcePackId 99)
            public IList<PackChoice> GetPacks()
            {
                return new List<PackChoice>
                {
                    new PackChoice
                    {
                        PackId = 99, Name = "Sahte Darbe", ItemCount = 3, TotalMs = 590,
                        Items = new List<PackItemInfo>
                        {
                            new PackItemInfo { OffsetMs = 0, DurationMs = 340, EffectRef = "shake" },
                            new PackItemInfo { OffsetMs = 0, DurationMs = 283, EffectRef = "flash" },
                            new PackItemInfo { OffsetMs = 250, DurationMs = 340, EffectRef = "shake" }
                        }
                    }
                };
            }

            public DataResult<JObject> GetPackPlacement(int packId)
            {
                if (packId != 99) return DataResult<JObject>.Fail("sahte paket yok: " + packId);
                return DataResult<JObject>.Ok(new JObject
                {
                    ["sourcePackId"] = 99,
                    ["items"] = new JArray
                    {
                        new JObject { ["effect"] = "shake", ["offsetMs"] = 0, ["label"] = "Sahte Darbe" },
                        new JObject { ["effect"] = "flash", ["offsetMs"] = 0, ["label"] = "Sahte Darbe" },
                        new JObject { ["effect"] = "shake", ["offsetMs"] = 250, ["label"] = "Sahte Darbe" }
                    }
                });
            }
        }

        private static EffectItem Item(EditorForm form, string id)
        {
            return form.Session.Document.FindItem(id);
        }

        private static double Strength(EditorForm form, string id)
        {
            return (double)Item(form, id).Params["strength"];
        }

        /// <summary>Belge değişince önizlemenin yeniden çizilmesini bekler, sonra verilen karenin piksellerini verir.</summary>
        private static byte[] RenderedFrame(EditorForm form, long frame)
        {
            int before = form.Player.FramesRendered;
            Pump(() => form.Player.FramesRendered > before, 3000);
            Pump(() => false, 200); // art arda değişimlerin oturması
            return WaitFrame(form.Player, frame, 2000);
        }

        private static double MeanAbsDiff(byte[] a, byte[] b)
        {
            double sum = 0;
            long n = 0;
            for (int i = 0; i + 3 < a.Length; i += 4 * 5)
            {
                sum += Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]);
                n += 3;
            }
            return sum / n;
        }

        private static void CollectControls<T>(Control parent, List<T> into) where T : Control
        {
            foreach (Control c in parent.Controls)
            {
                var t = c as T;
                if (t != null) into.Add(t);
                CollectControls(c, into);
            }
        }

        private static void RunInspectorTests(Media m)
        {
            Console.WriteLine();
            Console.WriteLine("=== C) Parametreler sekmesi (ekran dışı, DB'siz) ===");
            string video = Path.Combine(_dir, "yatay_src.mp4");
            var form = new TestEditorForm(Effects, new FakeLibrary())
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000)
            };
            form.Show();
            Application.DoEvents();
            Task open = form.OpenVideoAsync(video);
            Pump(() => open.IsCompleted, 30000);
            Execute(form, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 1000, ["seed"] = 4242, ["params"] = new JObject { ["amplitude"] = 30 } });
            Execute(form, "addEffect", new JObject
            {
                ["effect"] = "flash", ["startMs"] = 1000,
                ["params"] = new JObject { ["strength"] = 0.85, ["color"] = "#FFFFFF" },
                ["envelope"] = new JObject { ["attackMs"] = 33, ["holdMs"] = 0, ["decayMs"] = 250, ["curve"] = "exp" }
            });
            form.Tabs.SelectedIndex = 0; // Parametreler
            Application.DoEvents();

            Section("15) fx_2 seç → başlık ve ParamPanel satırları");
            // G98: seçim yokken boş bir "Bir efekt seçin" yazısı değil, projenin ayarları (tuval rengi, oran) durur
            Check("seçim yokken sağda Proje paneli görünür, efekt denetçisi gizli", form.ProjectPanel.Visible && !form.Inspector.Visible);
            form.EffectList.Select(1);
            Application.DoEvents();
            Check("SelectedItemId = fx_2 (" + form.EffectList.SelectedItemId + ")", form.EffectList.SelectedItemId == "fx_2");
            // G98: iç kimlik ("fx_2") kullanıcıya gösterilmez; başlık efektin adı + zamanı. Kimlik SelectedItemId'den sınanır (üstte).
            Check("başlıkta efekt adı ve zamanı var, iç kimlik yok: " + form.Inspector.TitleText, form.Inspector.TitleText.StartsWith("Flaş · Efekt") && form.Inspector.TitleText.Contains("1,00") && !form.Inspector.TitleText.Contains("fx_"));
            Check("ParamPanel: strength, cx, cy (float) + color + shape (G57-A seçim satırı) (" + form.Inspector.ParamPanel.FloatRowCount + " float, " + form.Inspector.ParamPanel.ColorRowCount + " renk)",
                form.Inspector.ParamPanel.FloatRowCount == 3 && form.Inspector.ParamPanel.ColorRowCount == 1 && form.Inspector.ParamPanel.ChoiceParamNames.Count == 1 && form.Inspector.ParamPanel.GetNumeric("strength") != null);

            Section("16) 20 tiklik sürükleme = tek Geri Al, panel yeniden kurulmadı");
            MyProject.UI.Controls.ScrubSlider num = form.Inspector.ParamPanel.GetNumeric("strength");
            int rebinds = form.Inspector.RebindCount;
            long revBefore = form.Session.Revision;
            for (int i = 0; i <= 20; i++)
            {
                num.Value = 0.50 + 0.01 * i;
                Application.DoEvents();
                Thread.Sleep(50);
            }
            Application.DoEvents();
            Check("belgede strength 0.70 (" + Inv(Strength(form, "fx_2")) + ")", Math.Abs(Strength(form, "fx_2") - 0.70) < 0.001);
            Check("sürükleme boyunca panel yeniden kurulmadı (sayaç " + rebinds + " → " + form.Inspector.RebindCount + ", aynı ScrubSlider nesnesi)",
                form.Inspector.RebindCount == rebinds && ReferenceEquals(num, form.Inspector.ParamPanel.GetNumeric("strength")));
            Console.WriteLine("   (bilgi) 21 değişim, " + (form.Session.Revision - revBefore) + " belge sürümü");
            form.UndoButton.PerformClick();
            Application.DoEvents();
            Check("TEK Geri Al → strength eski değer 0.85 (" + Inv(Strength(form, "fx_2")) + ")", Math.Abs(Strength(form, "fx_2") - 0.85) < 0.001);
            Check("Geri Al sonrası panel belgeye döndü (" + Inv((double)form.Inspector.ParamPanel.GetNumeric("strength").Value) + ")",
                Math.Abs((double)form.Inspector.ParamPanel.GetNumeric("strength").Value - 0.85) < 0.001);

            Section("17) Önizleme canlı: strength 0.2 ↔ 0.9, kare 31");
            form.Player.Seek(31);
            Pump(() => form.Preview.ShownFrame == 31, 3000);
            form.Inspector.ParamPanel.GetNumeric("strength").Value = 0.2;
            byte[] low = RenderedFrame(form, 31);
            double lumaLow = low == null ? 0 : MeanLuma(low, low.Length);
            form.Inspector.ParamPanel.GetNumeric("strength").Value = 0.9;
            byte[] high = RenderedFrame(form, 31);
            double lumaHigh = high == null ? 0 : MeanLuma(high, high.Length);
            Console.WriteLine("   (ölçüm) ort. parlaklık: strength 0.2 → " + Inv(lumaLow) + ", 0.9 → " + Inv(lumaHigh));
            Check("kareler geldi ve 0.9, 0.2'den en az +40 parlak (+" + Inv(lumaHigh - lumaLow) + ")", low != null && high != null && lumaHigh - lumaLow >= 40);

            Section("18) Ortak ayarlar: başlangıç 1500, karışım 0");
            form.Inspector.StartBox.Value = 1500;
            Application.DoEvents();
            Check("belgede startMs = 1500 (" + Item(form, "fx_2").StartMs + ")", Item(form, "fx_2").StartMs == 1500);
            string row = form.EffectList.RowTexts[1];
            Check("liste satırı '1.500–1.783 sn' içeriyor: " + row, row.Contains("1.500–1.783 sn"));
            form.Player.Seek(46);
            Pump(() => form.Preview.ShownFrame == 46, 3000);
            byte[] withFx = RenderedFrame(form, 46);
            form.Inspector.MixBox.Value = 0;   // Görünürlük % (0–100)
            byte[] noMix = RenderedFrame(form, 46);
            byte[] plain46 = ReadRaw(m, 854, 480, 46);
            double dFx = withFx == null ? 0 : MeanAbsDiff(withFx, plain46);
            double dNo = noMix == null ? 999 : MeanAbsDiff(noMix, plain46);
            Console.WriteLine("   (ölçüm) efektsiz kareden ort. mutlak fark: mix 1 → " + Inv(dFx) + ", mix 0 → " + Inv(dNo));
            Check("mix 1'de kare efektsizden farklı (" + Inv(dFx) + " > 5)", dFx > 5);
            Check("mix 0 → kare efektsizle aynı (fark " + Inv(dNo) + " < 1)", dNo < 1);
            Check("belgede mix = 0", Item(form, "fx_2").Mix == 0.0);

            Section("19) Seçim Geri Al / Yinele'de korunur");
            double mixNow = Item(form, "fx_2").Mix;
            form.UndoButton.PerformClick();
            Application.DoEvents();
            bool undoOk = form.EffectList.SelectedItemId == "fx_2"
                && Math.Abs(form.Inspector.MixBox.Value / 100.0 - Item(form, "fx_2").Mix) < 0.006
                && (long)form.Inspector.StartBox.Value == Item(form, "fx_2").StartMs;
            Check("Geri Al → hâlâ fx_2, kutular belgeyle aynı (mix " + Inv(mixNow) + " → " + Inv(Item(form, "fx_2").Mix) + ")", undoOk);
            form.RedoButton.PerformClick();
            Application.DoEvents();
            bool redoOk = form.EffectList.SelectedItemId == "fx_2"
                && Math.Abs(form.Inspector.MixBox.Value / 100.0 - Item(form, "fx_2").Mix) < 0.006
                && Math.Abs((double)form.Inspector.ParamPanel.GetNumeric("strength").Value - Strength(form, "fx_2")) < 0.001;
            Check("Yinele → hâlâ fx_2, panel belgeyle aynı", redoOk);

            Section("20) Varsayılanlara dön = tek komut, tek Geri Al");
            long rev0 = form.Session.Revision;
            form.Inspector.DefaultsButton.PerformClick();
            Application.DoEvents();
            Check("tek belge sürümü arttı (" + rev0 + " → " + form.Session.Revision + ")", form.Session.Revision == rev0 + 1);
            Check("strength varsayılan 0.85, renk #FFF2C0 (" + Inv(Strength(form, "fx_2")) + ", " + (string)Item(form, "fx_2").Params["color"] + ")",
                Math.Abs(Strength(form, "fx_2") - 0.85) < 0.001 && string.Equals((string)Item(form, "fx_2").Params["color"], "#FFF2C0", StringComparison.OrdinalIgnoreCase));
            Check("panel varsayılanı gösteriyor", Math.Abs((double)form.Inspector.ParamPanel.GetNumeric("strength").Value - 0.85) < 0.001);
            form.UndoButton.PerformClick();
            Application.DoEvents();
            Check("tek Geri Al → renk #FFFFFF'e döndü (" + (string)Item(form, "fx_2").Params["color"] + ")",
                string.Equals((string)Item(form, "fx_2").Params["color"], "#FFFFFF", StringComparison.OrdinalIgnoreCase));

            Section("21) Sahte kütüphane: preset uygula");
            form.Tabs.SelectedIndex = 1; // Liste
            form.Player.Seek(31);
            Pump(() => form.Player.CurrentFrame == 31, 2000);
            Check("preset listesinde 1 satır (" + form.EffectList.PresetPicker.Items.Count + ")", form.EffectList.PresetPicker.Items.Count == 1);
            int before = form.EffectList.RowCount;
            form.EffectList.PresetApplyButton.PerformClick();
            Application.DoEvents();
            EffectItem applied = null;
            foreach (EffectItem i in form.Session.Document.AllItems()) if (i.Effect == "wave") applied = i;
            Check("wave öğesi eklendi, startMs = oynatma kafası " + form.Transport.PlayheadMs + " (bulunan " + (applied == null ? "yok" : applied.StartMs.ToString(CultureInfo.InvariantCulture)) + ")",
                applied != null && applied.StartMs == form.Transport.PlayheadMs && form.EffectList.RowCount == before + 1);
            Check("amplitude 30, zarf presetten (attack 20), etiket = preset adı",
                applied != null && Math.Abs((double)applied.Params["amplitude"] - 30) < 0.001 && applied.Envelope.AttackMs == 20 && applied.Label == "Sahte Dalga");
            Check("yeni öğe otomatik seçildi (" + form.EffectList.SelectedItemId + ")", applied != null && form.EffectList.SelectedItemId == applied.Id && form.Inspector.ItemId == applied.Id);

            // PNG: Parametreler sekmesi açık, fx_2 seçili
            form.Tabs.SelectedIndex = 0;
            form.EffectList.SelectById("fx_2");
            Application.DoEvents();
            Section("25) Dar panelde kullanılabilir boyutlar");
            form.Inspector.PerformLayout();
            Application.DoEvents();
            // G38: sayı kutusu + kaydırıcı yerine tek satır ScrubSlider; denetçi genişliğinde etiket + değer kesilmeden sığar
            var tracks = new List<MyProject.UI.Controls.ScrubSlider>();
            var nums = new List<MyProject.UI.Controls.NumberBox>();
            var legacy = new List<Control>();
            CollectControls(form.Inspector, tracks);
            CollectControls(form.Inspector, nums);
            CollectControls(form.Inspector, legacy);
            int minTrack = int.MaxValue, truncated = 0;
            string truncatedNames = "";
            foreach (var t in tracks)
            {
                if (!t.Visible) continue;
                minTrack = Math.Min(minTrack, t.Width);
                using (var bmp = new Bitmap(Math.Max(1, t.Width), Math.Max(1, t.Height))) t.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                if (t.LabelTruncated) { truncated++; truncatedNames += " " + t.Label; }
            }
            Check("her ScrubSlider ≥ 200 px ve iki satırlı (G98 Aşama 2: 40 px) (" + tracks.Count + " adet, en dar " + minTrack + ", denetçi " + form.Inspector.Width + " px)",
                tracks.Count > 0 && minTrack >= 200 && tracks.All(t => t.Stacked && t.Height == MyProject.UI.UiTheme.ScrubStackedHeight));
            Check("denetçide etiket + değer kesilmeden sığıyor (kesik:" + (truncated == 0 ? " yok" : truncatedNames) + ")", truncated == 0);
            Check("denetçide NumberBox kalmadı (" + nums.Count + ")", nums.Count == 0);
            Check("Etiket kutusu ≥ 150 px (" + form.Inspector.LabelBox.Width + ")", form.Inspector.LabelBox.Width >= 150);
            int squares = 0;
            foreach (Control c in legacy) if (c is TrackBar || c is NumericUpDown) squares++;
            Check("Parametreler panelinde kare TrackBar / NumericUpDown kalmadı (" + squares + ")", squares == 0);
            Check("üç kart var: Ortak ayarlar / Parametreler / Zarf (" + form.Inspector.CommonCard.HeaderText + " · " + form.Inspector.ParametersCard.HeaderText + " · " + form.Inspector.EnvelopeCard.HeaderText + ")",
                form.Inspector.CommonCard.HeaderText == "Ortak ayarlar" && form.Inspector.ParametersCard.HeaderText == "Parametreler" && form.Inspector.EnvelopeCard.HeaderText == "Zarf");
            Check("Zarf kartında grafik + 3 kutu + eğri sekmesi çalışıyor (grafik " + form.Inspector.ParamPanel.Graph.Height + " px)",
                form.Inspector.ParamPanel.Graph.Height == MyProject.UI.UiTheme.EnvelopeGraphHeight && form.Inspector.ParamPanel.CurveTabs.Items.Count == 4);
            // Bölümün açık/kapalı durumu seçim değişince sıfırlanmaz (G98 Aşama 2: katlanan bölüm artık "Gelişmiş")
            form.Inspector.AdvancedCard.Collapsed = false;
            form.EffectList.SelectById("fx_1");
            Application.DoEvents();
            form.EffectList.SelectById("fx_2");
            Application.DoEvents();
            Check("'Gelişmiş' açık kaldı (seçim değişti, durum korundu)", !form.Inspector.AdvancedCard.Collapsed);
            form.Inspector.AdvancedCard.Collapsed = true;
            Application.DoEvents();

            // Üç kartın hepsi görünsün diye pencere PNG için uzatılır (Parametreler paneli kaydırma gerektirmesin)
            Size normalSize = form.ClientSize;
            form.ClientSize = new Size(normalSize.Width, normalSize.Height + 460);
            Application.DoEvents();
            form.Inspector.ScrollToTop();
            string pngParams = Path.Combine(_dir, "editor_params.png");
            ShowFrameAndCapture(form, 46, pngParams);
            Console.WriteLine("   PNG: " + pngParams);
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Light);
            Application.DoEvents();
            string pngParamsLight = Path.Combine(_dir, "editor_params_light.png");
            ShowFrameAndCapture(form, 46, pngParamsLight);
            Console.WriteLine("   PNG: " + pngParamsLight);
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            form.ClientSize = normalSize;
            Application.DoEvents();

            form.Close();
            Application.DoEvents();
        }

        // ---------------------------------------------------------------- E) Düzen + kütüphane paneli + bırakma (DB'siz)

        private static EditorForm NewOffscreenForm(IEditorLibrary library)
        {
            var form = new TestEditorForm(Effects, library)
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000)
            };
            form.Show();
            Application.DoEvents();
            return form;
        }

        private static Rectangle InForm(EditorForm form, Control c)
        {
            return form.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
        }

        /// <summary>Zaman çizgisine, TimelineSandbox'taki gibi, OnDragDrop ile kütüphane verisi bırakır (gerçek imleç yok).</summary>
        /// <summary>Efektin bulunduğu katmanın sırası (0 = en alttaki); yoksa -1.</summary>
        private static int LayerOf(EditorForm form, EffectItem item)
        {
            return item == null ? -1 : form.Session.Document.Tracks.FindIndex(t => t.Items.Contains(item));
        }

        private static void DropOnTimeline(TimelineView t, TimelineDropData data, long atMs, int lane)
        {
            int x = t.XAtMs(atMs);
            int y = t.HeaderHeight + t.LaneHeight * lane + 5;
            var obj = new DataObject();
            obj.SetData(typeof(TimelineDropData), data);
            Point screen = t.PointToScreen(new Point(x, y));
            var args = new DragEventArgs(obj, 0, screen.X, screen.Y, DragDropEffects.Copy, DragDropEffects.Copy);
            System.Reflection.BindingFlags f = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(TimelineView).GetMethod("OnDragEnter", f).Invoke(t, new object[] { args });
            typeof(TimelineView).GetMethod("OnDragOver", f).Invoke(t, new object[] { args });
            typeof(TimelineView).GetMethod("OnDragDrop", f).Invoke(t, new object[] { args });
            Application.DoEvents();
        }

        /// <summary>Forma dosya bırakır (Explorer'dan sürükleme): FileDrop verisiyle OnDragDrop.</summary>
        private static void DropFileOnForm(EditorForm form, string path)
        {
            var obj = new DataObject(DataFormats.FileDrop, new[] { path });
            var args = new DragEventArgs(obj, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy);
            System.Reflection.BindingFlags f = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(Control).GetMethod("OnDragDrop", f).Invoke(form, new object[] { args });
            Application.DoEvents();
        }

        private static void SavePng(EditorForm form, string pngPath)
        {
            Application.DoEvents();
            using (var bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(pngPath, ImageFormat.Png);
            }
        }

        private static void RunLayoutTests()
        {
            Console.WriteLine();
            Console.WriteLine("=== E) CapCut düzeni, kütüphane paneli, bırakma (ekran dışı, DB'siz) ===");
            string video = Path.Combine(_dir, "yatay_src.mp4");

            // Video açık form
            EditorForm form = NewOffscreenForm(new FakeLibrary());
            Task open = form.OpenVideoAsync(video);
            Pump(() => open.IsCompleted, 30000);
            Execute(form, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 500, ["seed"] = 4242 });
            Execute(form, "addEffect", new JObject { ["effect"] = "flash", ["startMs"] = 1000 });
            form.Timeline.PixelsPerSecond = 100;
            form.Timeline.ScrollMs = 0;

            Section("26) Düzen: kütüphane solda, parametreler sağda, zaman çizgisi altta; 1280x800'de taşma yok");
            Application.DoEvents();
            Rectangle lib = InForm(form, form.Library), tabs = InForm(form, form.Tabs), prev = InForm(form, form.Preview), tl = InForm(form, form.Timeline);
            Rectangle tr = InForm(form, form.Transport);
            Console.WriteLine("   (ölçüm) istemci " + form.ClientSize.Width + "x" + form.ClientSize.Height + " · kütüphane " + lib + " · önizleme " + prev + " · sağ " + tabs + " · zaman çizgisi " + tl);
            Check("kütüphane solda, önizleme ortada, sağ sekmeler sağda (" + lib.Right + " ≤ " + prev.Left + ", " + prev.Right + " ≤ " + tabs.Left + ")",
                lib.Left >= InForm(form, form.Shell.Rail).Right && lib.Right <= prev.Left && prev.Right <= tabs.Left && tabs.Right <= form.ClientSize.Width && tabs.Right >= form.ClientSize.Width - 2 * UiTheme.ShellGap);   // G98: solda şerit, kenarda kart payı
            Check("zaman çizgisi altta, tam genişlik, önizleme + oynatma çubuğunun altında",
                tl.Top >= tr.Bottom - 1 && tl.Top >= prev.Bottom - 1 && tl.Left <= 2 * UiTheme.ShellGap && tl.Right >= form.ClientSize.Width - 2 * UiTheme.ShellGap);   // G98: kart payı
            Check("sağ kartın sayfaları: ayarlar (varsayılan), 'Projedeki efektler' (eski 'Liste') ve 'Geçmiş'", form.Tabs.TabPages.Count == 3 && form.Tabs.SelectedIndex == 0
                && form.Tabs.TabPages[0].Text == "Parametreler" && form.Tabs.TabPages[1].Text == "Projedeki efektler" && form.Tabs.TabPages[2].Text == "Geçmiş");
            bool inside = true;
            string outside = "";
            foreach (Control c in new Control[] { form.Library, form.Tabs, form.Preview, form.Transport, form.Timeline })
            {
                Rectangle r = InForm(form, c);
                if (!new Rectangle(Point.Empty, form.ClientSize).Contains(r)) { inside = false; outside += c.GetType().Name + " " + r + "; "; }
            }
            Check("ana bölgelerin hiçbiri form dışına taşmıyor " + outside, inside);
            var sizes = new List<Control>();
            CollectControls(form.Library, sizes);
            CollectControls(form.Tabs, sizes);
            bool childrenInside = true;
            foreach (Control c in sizes)
            {
                if (!c.Visible || c is TabPage && c != ((TabControl)c.Parent).SelectedTab) continue;
                Rectangle r = InForm(form, c);
                // Kaydırılabilir kartlı alanın (AutoScroll) çocukları kaydırma ile görünür olur: dikeyde ekran dışı normal, yatayda taşmamalı
                var scroller = c.Parent as ScrollableControl;
                bool scrolled = scroller != null && scroller.AutoScroll;
                Rectangle bounds = new Rectangle(Point.Empty, form.ClientSize);
                bool ok = scrolled ? r.Left >= bounds.Left && r.Right <= bounds.Right : bounds.Contains(r);
                if (r.Width > 0 && r.Height > 0 && !ok) { childrenInside = false; Console.WriteLine("   taşan: " + c.GetType().Name + " " + r); }
            }
            Check("kütüphane ve sağ panelin görünür alt kontrolleri de form içinde", childrenInside);
            Check("video açık: boş durum metni gizli", form.EmptyPreviewText == null);

            Section("27) Efektler sekmesi: 16 yerleşik efekt, gruplar, Türkçe harf duyarsız arama");
            IList<string> titles = form.Library.VisibleTitles("efektler");
            IList<string> groups = form.Library.VisibleGroups("efektler");
            Console.WriteLine("   gruplar: " + string.Join(", ", groups));
            Check("16 efekt kartı (" + titles.Count + ")", titles.Count == BuiltInCount);
            // M2'de yeni kategoriler (ör. Işık) eklenebilir: temel beşi bu sırayla gelmeli
            string[] baseGroups = { "Darbe", "Renk", "Bozulma", "Doku", "Çerçeve" };
            Check("gruplar sırayla Darbe, Renk, Bozulma, Doku, Çerçeve (+ yeniler)", groups.Where(g => baseGroups.Contains(g)).SequenceEqual(baseGroups));
            form.Library.SetSearch("efektler", "SARS");
            IList<string> sars = form.Library.VisibleTitles("efektler");
            Check("\"SARS\" → Sarsıntı (" + string.Join("|", sars) + ")", sars.Contains("Sarsıntı") && sars.All(t => t.Contains("Sarsıntı")));
            form.Library.SetSearch("efektler", "dalg");
            IList<string> dalg = form.Library.VisibleTitles("efektler");
            Check("\"dalg\" → Dalga (" + string.Join("|", dalg) + ")", dalg.Count == 1 && dalg[0] == "Dalga");
            form.Library.SetSearch("efektler", "FLAS");
            Check("\"FLAS\" → Flaş (ş/s farkı da önemsiz)", form.Library.VisibleTitles("efektler").Contains("Flaş"));
            form.Library.SetSearch("efektler", "");
            Check("arama silinince 16 kart geri geldi", form.Library.VisibleTitles("efektler").Count == BuiltInCount);
            Check("Presetler: sahte kütüphanedeki 'Sahte Dalga'; Paketler: 'Sahte Darbe'",
                form.Library.VisibleTitles("presetler").Contains("Sahte Dalga") && form.Library.VisibleTitles("paketler").Contains("Sahte Darbe"));

            Section("28) Efekt kartına çift tık → addEffect, startMs = oynatma kafası; tek Geri Al");
            form.Player.Seek(31);
            Pump(() => form.Player.CurrentFrame == 31, 2000);
            int n0 = form.Session.Document.AllItems().Count();
            bool activated = form.Library.ActivateTitle("efektler", "Vinyet");
            Application.DoEvents();
            EffectItem vig = form.Session.Document.AllItems().FirstOrDefault(i => i.Effect == "vignette");
            Check("vignette eklendi, startMs 1033 (" + (vig == null ? "yok" : vig.StartMs.ToString(CultureInfo.InvariantCulture)) + ")", activated && vig != null && vig.StartMs == 1033);
            Check("yeni öğe seçildi (" + form.EffectList.SelectedItemId + ")", vig != null && form.EffectList.SelectedItemId == vig.Id);
            form.UndoButton.PerformClick();
            Application.DoEvents();
            Check("TEK Geri Al → öğe sayısı eski değere döndü", form.Session.Document.AllItems().Count() == n0);

            Section("29) Preset bırak → amplitude 30, zarf presetten");
            TimelineDropData presetData = form.Library.DataFor("Sahte Dalga");
            Check("DataFor: Kind Preset, PresetId 1", presetData != null && presetData.Kind == TimelineDropKind.Preset && presetData.PresetId == 1);
            DropOnTimeline(form.Timeline, presetData, 2500, 0);
            EffectItem wave = form.Session.Document.AllItems().FirstOrDefault(i => i.Effect == "wave");
            Check("wave eklendi: startMs 2500, amplitude 30, etiket = preset adı",
                wave != null && wave.StartMs == 2500 && Math.Abs((double)wave.Params["amplitude"] - 30) < 0.001 && wave.Label == "Sahte Dalga");
            Check("dolu efekt katmanına bırakıldı → üstünde yeni katman (G96)", wave != null && LayerOf(form, wave) > form.Session.Document.Tracks.IndexOf(form.Session.Document.EffectsTrack));
            TimelineDropData effData = form.Library.DataFor("Pozlama Vuruşu");
            DropOnTimeline(form.Timeline, effData, 1800, 1);
            EffectItem expo = form.Session.Document.AllItems().FirstOrDefault(i => i.Effect == effData.EffectRef);
            Check("efekt bırakma da çalışır: startMs 1800, efekt katmanında", expo != null && expo.StartMs == 1800 && LayerOf(form, expo) >= 0);

            Section("30) Paket bırak (2000 ms) → 3 öğe, sourcePackId, TEK Geri Al hepsini kaldırır");
            int before = form.Session.Document.AllItems().Count();
            long rev = form.Session.Revision;
            DropOnTimeline(form.Timeline, form.Library.DataFor("Sahte Darbe"), 2000, 0);
            List<EffectItem> placed = form.Session.Document.AllItems().Where(i => i.SourcePackId.HasValue).ToList();
            Check("3 öğe eklendi (" + placed.Count + "), tek belge sürümü (" + rev + " → " + form.Session.Revision + ")",
                placed.Count == 3 && form.Session.Document.AllItems().Count() == before + 3 && form.Session.Revision == rev + 1);
            Check("startMs 2000 / 2000 / 2250 (" + string.Join("/", placed.Select(p => p.StartMs)) + "), sourcePackId 99",
                placed.Count == 3 && placed[0].StartMs == 2000 && placed[1].StartMs == 2000 && placed[2].StartMs == 2250 && placed.All(p => p.SourcePackId == 99));
            Check("durum çubuğu: " + form.StatusText, form.StatusText.Contains("Sahte Darbe kombosu 2.000 sn'ye yerleştirildi (3 efekt)"));
            form.UndoButton.PerformClick();
            Application.DoEvents();
            Check("TEK Geri Al → paket öğeleri gitti", form.Session.Document.AllItems().Count() == before && !form.Session.Document.AllItems().Any(i => i.SourcePackId.HasValue));

            Section("33a) editor_layout_dark.png / editor_layout_light.png / library_cards_dark.png");
            form.Tabs.SelectedIndex = 0;
            form.Library.SelectTab("efektler");
            form.EffectList.SelectById("fx_2");
            Pump(() => form.Library.ThumbnailCount("efektler") == BuiltInCount, ThumbWaitMs(5000));
            Pump(() => false, 400);   // son kare güncellemeleri otursun
            string layoutPng = Path.Combine(_dir, "editor_layout_dark.png");
            ShowFrameAndCapture(form, 31, layoutPng);
            Check("PNG yazıldı: " + layoutPng, File.Exists(layoutPng));
            Console.WriteLine("   PNG: " + layoutPng);
            // G25: GERÇEK ekran görüntüsü, video açık (bilgi amaçlı, KALDI sayılmaz)
            string screenPng = Path.Combine(_dir, "screen_editor_dark.png");
            string how = SandboxShared.ScreenCapture.Capture(form, screenPng, Application.DoEvents);
            Console.WriteLine("   screen_editor_dark.png (" + how + "): başlık çubuğu " + SandboxShared.ScreenCapture.Describe(screenPng, form, form, "title")
                + "; kütüphane sağ kenar " + SandboxShared.ScreenCapture.Describe(screenPng, form, form.Library, "right")
                + "; zaman çizgisi alt şerit " + SandboxShared.ScreenCapture.Describe(screenPng, form, form.Timeline, "bottom") + " -> " + screenPng);
            string cardsPng = Path.Combine(_dir, "library_cards_dark.png");
            SaveControlPng(form.Library, cardsPng);
            Check("PNG yazıldı: " + cardsPng, File.Exists(cardsPng));
            Console.WriteLine("   PNG: " + cardsPng);
            string packsPng = Path.Combine(_dir, "library_packs_dark.png");
            form.Library.SelectTab("paketler");
            Pump(() => false, 200);
            SaveControlPng(form.Library, packsPng);
            Console.WriteLine("   PNG: " + packsPng);
            form.Library.SelectTab("efektler");
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Light);
            Pump(() => false, 200);
            layoutPng = Path.Combine(_dir, "editor_layout_light.png");
            ShowFrameAndCapture(form, 31, layoutPng);
            Check("PNG yazıldı: " + layoutPng, File.Exists(layoutPng));
            Console.WriteLine("   PNG: " + layoutPng);
            string cardsLight = Path.Combine(_dir, "library_cards_light.png");
            SaveControlPng(form.Library, cardsLight);
            Console.WriteLine("   PNG: " + cardsLight);
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 200);

            Section("(ek) Karışım 0 ipucu");
            form.Inspector.MixBox.Value = 0;
            Application.DoEvents();
            Check("Görünürlük 0 → 'Görünürlük 0 = efekt görünmez' ipucu görünür", form.Inspector.MixHintVisible);
            form.Inspector.MixBox.Value = 100;
            Application.DoEvents();
            Check("Görünürlük 100 → ipucu gizli", !form.Inspector.MixHintVisible);

            form.Close();
            Application.DoEvents();

            // Videosuz form
            EditorForm empty = NewOffscreenForm(new FakeLibrary());
            empty.Timeline.PixelsPerSecond = 100;

            Section("31) Video yokken bırakma → belge değişmedi, 'Önce bir video ya da görsel ekle'");
            Check("boş durum metni görünür: " + empty.EmptyPreviewText, empty.EmptyPreviewText == "Videonu buraya bırak");
            long erev = empty.Session.Revision;
            empty.Library.ActivateTitle("efektler", "Vinyet");
            Check("çift tık: belge değişmedi, durum '" + empty.StatusText + "'", empty.Session.Revision == erev && empty.StatusText.Contains("Önce bir video ya da görsel ekle"));
            DropOnTimeline(empty.Timeline, empty.Library.DataFor("Sahte Darbe"), 1000, 0);
            Check("paket bırakma: belge değişmedi, durum '" + empty.StatusText + "'", empty.Session.Revision == erev && empty.StatusText.Contains("Önce bir video ya da görsel ekle"));

            Section("33b) editor_empty_dark.png / editor_empty_light.png");
            Pump(() => empty.Library.ThumbnailCount("efektler") == BuiltInCount, ThumbWaitMs(5000));
            string emptyPng = Path.Combine(_dir, "editor_empty_dark.png");
            SavePng(empty, emptyPng);
            Check("PNG yazıldı: " + emptyPng, File.Exists(emptyPng));
            Console.WriteLine("   PNG: " + emptyPng);
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Light);
            Pump(() => false, 200);
            emptyPng = Path.Combine(_dir, "editor_empty_light.png");
            SavePng(empty, emptyPng);
            Check("PNG yazıldı: " + emptyPng, File.Exists(emptyPng));
            Console.WriteLine("   PNG: " + emptyPng);
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 200);

            Section("32) Video dosyası sürükle-bırak: .txt reddedilir, .mp4 açılır");
            string txt = Path.Combine(_dir, "not.txt");
            File.WriteAllText(txt, "video degil");
            DropFileOnForm(empty, txt);
            Check("'.txt' → açılmadı, durumda açıklama: " + empty.StatusText, empty.Session.Document.Media == null && !empty.IsImporting && empty.StatusText.Contains(".mp4"));
            DropFileOnForm(empty, video);
            Check("'.mp4' → video açıldı (≤ 30 sn)", Pump(() => empty.Session.Document.Media != null && !empty.IsImporting, 30000));
            Check("açılınca boş durum metni gizlendi", empty.EmptyPreviewText == null);
            empty.Close();
            Application.DoEvents();
        }

        private static void SaveControlPng(Control c, string pngPath)
        {
            Application.DoEvents();
            using (var bmp = new Bitmap(c.Width, c.Height))
            {
                c.DrawToBitmap(bmp, new Rectangle(0, 0, c.Width, c.Height));
                bmp.Save(pngPath, ImageFormat.Png);
            }
        }

        // ---------------------------------------------------------------- F) Kabuk, küçük resim kaynağı, tema (G23)

        private static void RunShellTests(Media m)
        {
            Console.WriteLine();
            Console.WriteLine("=== F) Kabuk, küçük resimler (açık videonun karesi), tema (G23; ekran dışı, DB'siz) ===");
            string video = Path.Combine(_dir, "yatay_src.mp4");
            EditorForm form = NewOffscreenForm(new FakeLibrary());
            var readyErrors = new List<string>();
            form.Thumbnails.Ready += (s, r) => { if (r.Error != null) lock (readyErrors) readyErrors.Add(r.Key + ": " + r.Error); };

            Section("35e) Video yokken efekt kartlarında küçük resim (örnek kare, ≤ 5 sn)");
            form.ShowSection(EditorForm.SectionEffects);   // G98: boş projede sol panel Medya ile açılır; efekt kartları bölümü açılınca çizilir
            bool got = Pump(() => form.Library.ThumbnailCount("efektler") == BuiltInCount, ThumbWaitMs(5000));
            Check("16 efekt kartının hepsinde küçük resim (" + form.Library.ThumbnailCount("efektler") + ")", got);
            Check("kaynak yok → örnek kare (ThumbnailSourceAtMs = " + form.ThumbnailSourceAtMs + ")", form.ThumbnailSourceAtMs == -1);
            LibraryCard flash = form.Library.CardFor("efektler", "Flaş");
            Check("'Flaş' kartı hatasız ve küçük resimli", flash != null && flash.HasStill && !flash.HasError);
            Size thumbSize = flash == null ? Size.Empty : flash.ThumbRect.Size;
            Console.WriteLine("   (ölçüm) küçük resim " + thumbSize.Width + "x" + thumbSize.Height + ", kart " + (flash == null ? "-" : flash.Width + "x" + flash.Height));
            Check("küçük resim 16:9 (" + thumbSize.Width + "x" + thumbSize.Height + ")", flash != null && Math.Abs(thumbSize.Width * 9 - thumbSize.Height * 16) <= 16);
            Check("panel 320 px: 2 sütun (ikinci kart ilkinin sağında)", TwoColumns(form));

            Section("35f) Video açılınca kaynak değişti, küçük resimler yeniden istendi");
            int v0 = form.Library.ThumbSourceVersion, req0 = form.Library.StillRequestCount;
            int rendered0 = form.Thumbnails.RenderedCount, reads0 = form.Thumbnails.SourceReadCount;
            Task open = form.OpenVideoAsync(video);
            Check("OpenVideoAsync ≤ 30 sn", Pump(() => open.IsCompleted, 30000));
            Check("kaynak an = min(1000, süre/3) = 1000 ms (bulunan " + form.ThumbnailSourceAtMs + ")", form.ThumbnailSourceAtMs == 1000);
            Check("kaynak sürümü arttı (" + v0 + " → " + form.Library.ThumbSourceVersion + ")", form.Library.ThumbSourceVersion == v0 + 1);
            Check("durağan küçük resimler yeniden istendi (+" + (form.Library.StillRequestCount - req0) + " istek, ≥ 16)", form.Library.StillRequestCount - req0 >= BuiltInCount);
            Check("kaynak kare okundu ve istekler bitti", Pump(() => form.Thumbnails.SourceReadCount > reads0 && form.Thumbnails.RenderedCount >= rendered0 + BuiltInCount, ThumbWaitMs(8000)));
            lock (readyErrors) Check("küçük resim hatası yok" + (readyErrors.Count > 0 ? ": " + readyErrors[0] : ""), readyErrors.Count == 0);
            Check("kartlar küçük resimli kaldı (16)", form.Library.ThumbnailCount("efektler") == BuiltInCount);
            Check("durumda hata yok: " + form.StatusText, !form.StatusText.Contains("açılamadı"));

            Section("35g) Kafa 1 sn durunca bir kez yenilendi; oynarken yenilenmedi");
            int v1 = form.Library.ThumbSourceVersion;
            form.Player.Seek(90);   // 3000 ms
            bool changed = Pump(() => form.Library.ThumbSourceVersion == v1 + 1, 4000);
            Check("kafa 3000 ms'de ≥ 1 sn durunca kaynak yenilendi (an " + form.ThumbnailSourceAtMs + ")", changed && form.ThumbnailSourceAtMs == 3000);
            Pump(() => false, 1600);
            Check("bir kez yenilendi, tekrarlanmadı (sürüm " + form.Library.ThumbSourceVersion + ")", form.Library.ThumbSourceVersion == v1 + 1);
            int v2 = form.Library.ThumbSourceVersion;
            long headBefore = form.Transport.PlayheadMs;
            form.Player.Play();
            Pump(() => false, 600);   // video 4 sn: 3000 ms'den 600 ms oynarsa bitişe (4000) varmaz, hâlâ oynuyor
            long headDuring = form.Transport.PlayheadMs;
            bool playing = form.Player.IsPlaying;
            Check("oynarken kaynak yenilenmedi (kafa " + headBefore + " → " + headDuring + " ms, sürüm " + form.Library.ThumbSourceVersion + ")",
                playing && headDuring > headBefore && form.Library.ThumbSourceVersion == v2 && form.ThumbnailSourceAtMs == 3000);
            form.Player.Pause();

            Section("35h) Karta fare gelince küçük resim döngüde oynar; çıkınca durur");
            LibraryCard hoverCard = form.Library.CardFor("efektler", "Flaş");
            Pump(() => form.Library.ThumbnailCount("efektler") == BuiltInCount, ThumbWaitMs(4000));
            hoverCard.SimulateHover(true);
            bool animating = Pump(() => hoverCard.IsAnimating && hoverCard.HasLoop, 5000);
            Check("döngü oynuyor (IsAnimating, HasLoop)", animating);
            int frame0 = hoverCard.ShownFrameIndex;
            Pump(() => hoverCard.ShownFrameIndex != frame0, 1500);
            Check("kare ilerliyor (" + frame0 + " → " + hoverCard.ShownFrameIndex + ")", hoverCard.ShownFrameIndex != frame0);
            hoverCard.SimulateHover(false);
            Check("fare çıkınca döngü durdu", !hoverCard.IsAnimating);

            Section("35i) Sürükleme/çift tık verisi aynı");
            TimelineDropData data = form.Library.DataFor("Flaş");
            Check("DataFor = kartın verisi (Effect, flash)", data != null && ReferenceEquals(data, hoverCard.Data) && data.Kind == TimelineDropKind.Effect && data.EffectRef == "flash");
            int n0 = form.Session.Document.EffectsTrack.Items.Count;
            hoverCard.SimulateActivate();
            Application.DoEvents();
            Check("karta çift tık → addEffect (öğe sayısı " + n0 + " → " + form.Session.Document.EffectsTrack.Items.Count + ")",
                form.Session.Document.EffectsTrack.Items.Count == n0 + 1 && form.Session.Document.EffectsTrack.Items.Last().Effect == "flash");
            form.UndoButton.PerformClick();
            Application.DoEvents();

            Section("35j) Tema düğmesi: UiTheme.Current ve form zemini değişir");
            ThemeKind before = MyProject.UI.UiTheme.Current;
            form.ToggleTheme();
            Application.DoEvents();
            ThemeKind after = MyProject.UI.UiTheme.Current;
            Check("tema değişti (" + before + " → " + after + ")", after != before);
            Check("form zemini yeni Background", form.BackColor.ToArgb() == MyProject.UI.UiTheme.Background.ToArgb());
            Check("üst çubuk zemini yeni Background", form.Toolbar.BackColor.ToArgb() == MyProject.UI.UiTheme.Background.ToArgb());
            form.ToggleTheme();
            Application.DoEvents();
            Check("ikinci tık eski temaya döndürdü", MyProject.UI.UiTheme.Current == before && form.BackColor.ToArgb() == MyProject.UI.UiTheme.Background.ToArgb());

            Section("35k) Kabuk: ToolStripButton yok, sağ sekmeler SegmentedTabs ile eşli, tarama kutusu");
            var strips = new List<ToolStrip>();
            CollectControls(form.Toolbar, strips);
            Check("araç şeridinde Windows ToolStrip yok", strips.Count == 0);
            form.ShowPage(1);
            Application.DoEvents();
            Check("sağ kart: 'Projedeki efektler' sayfası açıldı, 3 sayfa var (G98: sekme hapları yok)", form.Tabs.SelectedIndex == 1 && form.Tabs.TabPages.Count == 3);
            form.ShowPage(0);
            Application.DoEvents();
            Check("üst çubuk düğmeleri RoundButton: Kaydet, Geri Al, Yinele, Dışa aktar",
                new Control[] { form.SaveButton, form.UndoButton, form.RedoButton, form.ExportButton }.All(c => c is MyProject.UI.Controls.RoundButton));
            var search = new List<MyProject.UI.Controls.RoundInputBox>();
            CollectControls(form.Library, search);
            Check("her sekmede yuvarlak çerçeveli arama kutusu (" + search.Count + ")", search.Count == 4);

            Section("35l) Kaynak kare okunamazsa kartlar örnek kareye düşer (hata yazısı değil görüntü)");
            int failures0 = form.Library.SourceFailureCount;
            form.Library.SetThumbnailSource(new ThumbnailSource
            {
                VideoPath = Path.Combine(_dir, "silinmis_video.mp4"), Fps = m.Fps, AtMs = 500, MediaWidth = m.Width, MediaHeight = m.Height
            });
            Check("kaynak hatası bir kez sayıldı", Pump(() => form.Library.SourceFailureCount == failures0 + 1, 8000));
            Pump(() => form.Library.ThumbnailCount("efektler") == BuiltInCount, ThumbWaitMs(5000));
            Check("16 kartın hepsi yine küçük resimli, hata kartı yok",
                form.Library.ThumbnailCount("efektler") == BuiltInCount && form.Library.VisibleTitles("efektler").All(t => !form.Library.CardFor("efektler", t).HasError));

            form.Close();
            Application.DoEvents();
        }

        // ---------------------------------------------------------------- G) Proje dosyası: kaydet/aç, kirli, dış değişiklik, otomatik kayıt (G26)

        /// <summary>Testte gerçek pencere açmayan diyaloglar: yanıtlar önceden verilir, her soru sayılır.</summary>
        private sealed class FakeProjectDialogs : IProjectDialogs
        {
            public SaveChangesAnswer SaveAnswer = SaveChangesAnswer.Discard;
            public bool LoadExternalAnswer;
            public string OpenPath, SavePath, VideoPath;
            public int AskSaveCount, AskLoadCount, PickVideoCount, ErrorCount;
            public string LastDefaultName, LastSaveDir, LastError;

            public SaveChangesAnswer AskSaveChanges(string projectName) { AskSaveCount++; return SaveAnswer; }
            public bool AskLoadExternal(string projectName) { AskLoadCount++; return LoadExternalAnswer; }
            public string PickOpenPath(string initialDirectory) { return OpenPath; }
            public string PickSavePath(string defaultName, string initialDirectory) { LastDefaultName = defaultName; LastSaveDir = initialDirectory; return SavePath; }
            public string PickVideo(string missingName, string initialDirectory) { PickVideoCount++; return VideoPath; }
            public void ShowError(string title, string message) { ErrorCount++; LastError = title + ": " + message; }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>Kullanıcının X'e basması (WM_SYSCOMMAND/SC_CLOSE): kodla Close()'dan farklı olarak kaydedilmemiş değişiklik sorulur.</summary>
        private static void UserClose(Form form)
        {
            SendMessage(form.Handle, 0x0112, new IntPtr(0xF060), IntPtr.Zero);
            Application.DoEvents();
        }

        private static FakeProjectDialogs DialogsOf(EditorForm form)
        {
            var d = new FakeProjectDialogs();
            form.Project.Dialogs = d;
            return d;
        }

        private static bool Done(Task t, int timeoutMs = 30000)
        {
            return Pump(() => t.IsCompleted, timeoutMs);
        }

        private static string Sha(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path)));
        }

        private static void RunProjectTests()
        {
            Console.WriteLine();
            Console.WriteLine("=== G) Proje dosyası (.vfxproj) ===");
            string projDir = Path.Combine(_dir, "projeler");
            // Önceki testlerin (kodla kapatılan kirli formlar) otomatik kayıtları kurtarma testini karıştırmasın
            if (Directory.Exists(ProjectController.AutosaveDirectory)) Directory.Delete(ProjectController.AutosaveDirectory, true);
            Directory.CreateDirectory(projDir);
            string clipSrc = Path.Combine(_dir, "klip.mp4");
            Ffmpeg("-f lavfi -i \"testsrc2=size=320x180:rate=30:duration=2\" -c:v libx264 -pix_fmt yuv420p \"" + clipSrc + "\"");
            string projPath = Path.Combine(projDir, "demo.vfxproj");

            Section("30) Kaydet → yeni form → Aç: aynı proje");
            var f1 = NewOffscreenForm(null);
            FakeProjectDialogs d1 = DialogsOf(f1);
            Check("boş editör kirli değil, başlık 'Adsız proje — …': " + f1.Text, !f1.Project.IsDirty && f1.Text == "Adsız proje — Video Efekt Editörü");
            Done(f1.OpenVideoAsync(clipSrc));
            Execute(f1, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 300, ["seed"] = 11 });
            Execute(f1, "addMarker", new JObject { ["atMs"] = 900, ["label"] = "vuruş" });
            Check("video + komutlardan sonra kirli, başlık '*' içeriyor: " + f1.Text, f1.Project.IsDirty && f1.Text == "klip* — Video Efekt Editörü");
            Check("media.sourcePath = açılan video", f1.Session.Document.Media.SourcePath == Path.GetFullPath(clipSrc));
            d1.SavePath = projPath;
            bool saved = f1.Project.Save();
            Check("ilk Kaydet = Farklı Kaydet: varsayılan ad videonun adı ('" + d1.LastDefaultName + "'), klasör Belgeler\\Video Efekt Projeleri",
                saved && d1.LastDefaultName == "klip" && d1.LastSaveDir == ProjectController.DefaultProjectDirectory);
            Check("kayıt sonrası kirli değil, başlık yıldızsız: " + f1.Text, File.Exists(projPath) && !f1.Project.IsDirty && f1.Text == "demo — Video Efekt Editörü");
            Check("yan dosya kalmadı (.tmp/.bak)", !File.Exists(projPath + ".tmp") && !File.Exists(projPath + ".bak"));
            Check("Kaydet ≤ 100 ms (" + f1.Project.LastSaveMs + " ms)", f1.Project.LastSaveMs <= 100);
            Check("son projelerde başta", f1.Project.RecentProjects.Count > 0 && string.Equals(f1.Project.RecentProjects[0], projPath, StringComparison.OrdinalIgnoreCase));
            string describe1 = f1.Session.DescribeProject();
            f1.Close();

            var f2 = NewOffscreenForm(null);
            FakeProjectDialogs d2 = DialogsOf(f2);
            Task<bool> open2 = f2.Project.OpenPathAsync(projPath);
            Check("Aç ≤ 30 sn ve başarılı", Done(open2) && open2.Result);
            Check("DescribeProject aynı", f2.Session.DescribeProject() == describe1);
            Check("açılan proje kirli değil, başlık 'demo — …', geri alma geçmişi boş: " + f2.Text, !f2.Project.IsDirty && f2.Text == "demo — Video Efekt Editörü" && !f2.Session.CanUndo);
            Check("önizleme açık (boş durum gizli)", f2.EmptyPreviewText == null && Pump(() => f2.Player.FramesRendered > 0, 5000));

            Section("31) Kirli bayrağı");
            Execute(f2, "addMarker", new JObject { ["atMs"] = 1500 });
            Check("komut sonrası '*': " + f2.Text, f2.Project.IsDirty && f2.Text.StartsWith("demo*"));
            f2.Session.Undo();
            Check("Geri Al kayıtlı hâle döndü → yıldız kalktı", !f2.Project.IsDirty && !f2.Text.Contains("*"));
            f2.Session.Redo();
            Check("Yinele → yeniden '*'", f2.Project.IsDirty);
            Check("Kaydet → yıldız yok", f2.Project.Save() && !f2.Project.IsDirty && !f2.Text.Contains("*"));

            Section("32) Kendi kaydımız yeniden yükleme tetiklemiyor");
            int checks0 = f2.Project.ExternalCheckCount, loads0 = f2.Project.ExternalLoadCount;
            Execute(f2, "addMarker", new JObject { ["atMs"] = 1700 });
            f2.Project.Save();
            bool sawEvent = Pump(() => f2.Project.ExternalCheckCount > checks0, 2000);
            Pump(() => false, 500);
            Check("izleyici kendi yazımımızı gördü (inceleme +" + (f2.Project.ExternalCheckCount - checks0) + ")", sawEvent);
            Check("yükleme sayacı değişmedi, belge kirli değil, geri alma geçmişi korundu", f2.Project.ExternalLoadCount == loads0 && !f2.Project.IsDirty && f2.Session.CanUndo);

            Section("33) Dış değişiklik: dosya başka programdan değişti");
            f2.EffectList.SelectById("fx_1");
            f2.Player.Seek(20);
            Pump(() => f2.Player.TargetFrame == 20, 2000);
            string beforeExternal = f2.Session.Document.ToJson();
            var other = new EditorSession(f2.Session.Snapshot(), Effects, null, 3);
            Must(other.Execute("addEffect", new JObject { ["effect"] = "flash", ["startMs"] = 500, ["seed"] = 2 }));
            Must(other.Execute("addMarker", new JObject { ["atMs"] = 100, ["label"] = "llm" }));
            string otherJson = other.Document.ToJson();
            var sw = Stopwatch.StartNew();
            ProjectFile.Save(projPath, other.Document);   // vfxcli / MCP / LLM gibi: atomik yazım
            bool loaded = Pump(() => f2.Session.Document.ToJson() == otherJson, 2000);
            long loadMs = sw.ElapsedMilliseconds;
            Check("≤ 2 sn içinde editör dosyadaki belgeyi gösteriyor (" + loadMs + " ms)", loaded);
            Check("tek yükleme, soru sorulmadı (belge kirli değildi), kirli değil", f2.Project.ExternalLoadCount == loads0 + 1 && d2.AskLoadCount == 0 && !f2.Project.IsDirty);
            Check("durum çubuğu: " + f2.StatusText, f2.StatusText.Contains("dışarıda değişti") && f2.StatusText.Contains("Ctrl+Z"));
            Check("kafa konumu korundu (kare " + f2.Player.TargetFrame + ")", f2.Player.TargetFrame == 20);
            Check("seçili öğe korundu (" + f2.EffectList.SelectedItemId + ")", f2.EffectList.SelectedItemId == "fx_1");
            Check("liste yeni öğeyi gösteriyor (" + f2.EffectList.RowCount + " satır)", f2.EffectList.RowCount == 2);
            f2.UndoButton.PerformClick();
            Check("Ctrl+Z (Geri Al) eskiye döndü ve belge artık kirli", f2.Session.Document.ToJson() == beforeExternal && f2.Project.IsDirty);

            // Kirliyken dış değişiklik: sorulur; "Benimkini koru" → belge değişmez
            other.Execute("addMarker", new JObject { ["atMs"] = 1800 });
            d2.LoadExternalAnswer = false;
            ProjectFile.Save(projPath, other.Document);
            Check("kirliyken soruldu", Pump(() => d2.AskLoadCount == 1, 2000));
            Pump(() => false, 300);
            Check("'Benimkini koru' → belge değişmedi", f2.Session.Document.ToJson() == beforeExternal && f2.Project.IsDirty);
            d2.LoadExternalAnswer = true;
            other.Execute("addMarker", new JObject { ["atMs"] = 1900 });
            string other2 = other.Document.ToJson();
            ProjectFile.Save(projPath, other.Document);
            Check("'Dosyadaki sürümü yükle' → yüklendi, kirli değil", Pump(() => f2.Session.Document.ToJson() == other2, 2000) && d2.AskLoadCount == 2 && !f2.Project.IsDirty);

            Section("34) Bozuk dosya yazılırsa belge değişmez; sonraki geçerli yazımda yüklenir");
            string good = f2.Session.Document.ToJson();
            int loadsBad = f2.Project.ExternalLoadCount;
            File.WriteAllText(projPath, "{ \"schemaVersion\": 1, \"tracks\": [ bozuk", new UTF8Encoding(false));
            bool reported = Pump(() => f2.StatusText.Contains("geçersiz"), 2000);
            Check("hata durum çubuğunda: " + f2.StatusText, reported);
            Check("belge değişmedi", f2.Session.Document.ToJson() == good && f2.Project.ExternalLoadCount == loadsBad);
            other.Execute("addMarker", new JObject { ["atMs"] = 1950 });
            string fixedJson = other.Document.ToJson();
            ProjectFile.Save(projPath, other.Document);
            Check("düzeltilmiş dosya yüklendi", Pump(() => f2.Session.Document.ToJson() == fixedJson, 2000) && f2.Project.ExternalLoadCount == loadsBad + 1);

            Section("35) Otomatik kayıt asıl dosyaya yazmaz; kurtarma önerisi");
            string projHash = Sha(projPath);
            f2.Project.AutosaveIntervalMs = 200;
            f2.Project.SilentSaveEnabled = false;   // G49: dosyalı projede varsayılan sessiz kayıt asıl dosyaya yazar; bu bölüm kurtarma kopyasını (eski yol) sınar
            Execute(f2, "addMarker", new JObject { ["atMs"] = 1990, ["label"] = "kurtar" });
            string autosave = f2.Project.AutosavePath;
            Check("otomatik kayıt dosyası oluştu: " + Path.GetFileName(autosave), Pump(() => File.Exists(autosave), 3000)
                && autosave.StartsWith(ProjectController.AutosaveDirectory, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(autosave).StartsWith("demo_"));
            Pump(() => false, 300);
            ProjectLoadResult auto = ProjectFile.Load(autosave);
            Check("otomatik kayıt geçerli proje ve kirli belgeyle aynı", auto.Success && auto.Document.ToJson() == f2.Session.Document.ToJson());
            Check("asıl proje dosyası DEĞİŞMEDİ", Sha(projPath) == projHash);
            string unsavedDescribe = f2.Session.DescribeProject();
            f2.Close();   // kodla kapatma: soru yok; belge kirli → otomatik kayıt kurtarma için kalır
            Check("kirli kapanış sonrası otomatik kayıt duruyor", File.Exists(autosave));

            var f3 = NewOffscreenForm(null);
            DialogsOf(f3);
            Check("açılışta kurtarma önerisi (sormadan açmadan)", Pump(() => f3.RecoveryOffer != null, 3000) && f3.Session.Document.Media == null);
            Check("öneri adı 'demo'", f3.RecoveryOffer != null && f3.RecoveryOffer.Name == "demo");
            Task rec = f3.AnswerRecoveryAsync(EditorForm.RecoveryAnswer.Open);
            Done(rec);
            Check("'Aç' → kurtarılan belge aynı, kirli, dosyasız: " + f3.Text,
                f3.Session.DescribeProject() == unsavedDescribe && f3.Project.IsDirty && f3.Project.FilePath == null && f3.Text.StartsWith("demo*"));
            Check("kurtarılan otomatik kayıt dosyası silindi", !File.Exists(autosave));
            f3.Project.New();   // Discard yanıtı: temiz yeni proje
            Check("Yeni: boş belge, kirli değil", f3.Session.Document.Media == null && !f3.Project.IsDirty && f3.Text == "Adsız proje — Video Efekt Editörü");
            f3.Close();

            // Sil ve 7 gün sınırı
            string stale = Path.Combine(ProjectController.AutosaveDirectory, "eski_0badc0de.vfxproj");
            string fresh = Path.Combine(ProjectController.AutosaveDirectory, "taze_00c0ffee.vfxproj");
            File.Copy(projPath, stale, true);
            File.Copy(projPath, fresh, true);
            File.SetLastWriteTime(stale, DateTime.Now.AddDays(-8));
            var f4 = NewOffscreenForm(null);
            DialogsOf(f4);
            Check("7 günden eski önerilmedi, taze önerildi", Pump(() => f4.RecoveryOffer != null, 3000) && f4.RecoveryOffer.Name == "taze");
            Done(f4.AnswerRecoveryAsync(EditorForm.RecoveryAnswer.Delete));
            Check("'Sil' → dosya silindi, başka öneri yok", !File.Exists(fresh) && f4.RecoveryOffer == null && f4.Session.Document.Media == null);
            f4.Close();
            Check("temiz kapanışta otomatik kayıt kalmadı", Directory.GetFiles(ProjectController.AutosaveDirectory, "*.vfxproj").All(p => p == stale));

            Section("36) Çalışma kopyası silinmiş projede videoyu yeniden bağlama");
            // a) sourcePath'ten yeniden içe aktarma
            string reDir = Path.Combine(_dir, "yeniden");
            Directory.CreateDirectory(reDir);
            string reSrc = Path.Combine(reDir, "kaynak.mp4");
            File.Copy(clipSrc, reSrc, true);
            ImportResult work = MediaImporter.Import(reSrc);
            var rs = new EditorSession(ProjectDocument.CreateEmpty(work.WorkingInfo.Fps), Effects, null, 1);
            Must(rs.Execute("setMedia", ProjectController.MediaArgs(work, reSrc)));
            Must(rs.Execute("addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 100, ["seed"] = 1 }));
            string reProj = Path.Combine(reDir, "yeniden.vfxproj");
            ProjectFile.Save(reProj, rs.Document);
            File.Delete(work.WorkingCopyPath);
            var f5 = NewOffscreenForm(null);
            FakeProjectDialogs d5 = DialogsOf(f5);
            Task<bool> open5 = f5.Project.OpenPathAsync(reProj);
            Check("açıldı (≤ 30 sn)", Done(open5) && open5.Result && Pump(() => !f5.IsImporting, 30000));
            Check("çalışma kopyası yeniden üretildi: " + f5.StatusText, File.Exists(f5.Session.Document.Media.Path) && f5.StatusText.Contains("yeniden hazırlandı"));
            // Not: önbellek anahtarı kaynaktan türediği için yeniden üretilen kopya çoğu zaman AYNI yolda → belge dosyayla aynı kalabilir (kirli olmayabilir)
            Check("setMedia tek geri alma adımı; efektler duruyor; seçici açılmadı",
                f5.Session.CanUndo && d5.PickVideoCount == 0 && f5.Session.Document.EffectsTrack.Items.Count == 1);
            Check("önizleme yeni kopyayı oynatıyor", Pump(() => f5.Player.FramesRendered > 0, 5000) && f5.EmptyPreviewText == null);
            // b) kaynak da yok, proje klasöründe de yok → "videoyu bul…" seçicisi
            Must(rs.Execute("setMedia", new JObject
            {
                ["path"] = Path.Combine(reDir, "yok_kopya.mp4"), ["sourcePath"] = Path.Combine(_dir, "yok", "kayip.mp4"),
                ["fps"] = "30/1", ["durationMs"] = 2000, ["width"] = 320, ["height"] = 180
            }));
            ProjectFile.Save(reProj, rs.Document);
            d5.SaveAnswer = SaveChangesAnswer.Discard;
            d5.VideoPath = reSrc;
            Task<bool> open6 = f5.Project.OpenPathAsync(reProj);
            Check("'videoyu bul…' seçicisi soruldu ve video bağlandı",
                Done(open6) && Pump(() => !f5.IsImporting, 30000) && d5.PickVideoCount == 1 && File.Exists(f5.Session.Document.Media.Path)
                && f5.Session.Document.Media.SourcePath == Path.GetFullPath(reSrc) && f5.StatusText.Contains("seçtiğiniz"));
            // c) bozuk proje → anlaşılır hata, belge değişmez
            string broken = Path.Combine(reDir, "bozuk.vfxproj");
            File.WriteAllText(broken, "{\"schemaVersion\":1,\"fps\":\"30/1\",\"tracks\":[{\"id\":\"trk_1\",\"kind\":\"ses\",\"items\":[]}]}", new UTF8Encoding(false));
            string keep = f5.Session.Document.ToJson();
            Task<bool> open7 = f5.Project.OpenPathAsync(broken, true);
            Check("bozuk proje: hata kutusu (ne yanlış + ipucu), belge değişmedi",
                Done(open7) && !open7.Result && d5.ErrorCount == 1 && d5.LastError.Contains("Bilinmeyen iz türü") && d5.LastError.Contains("İpucu") && f5.Session.Document.ToJson() == keep);

            Section("37) Kapatma / Yeni sorusu, sürükle-bırak, son projeler");
            f5.Project.SilentSaveEnabled = false;   // G49: dosyalı projede varsayılan sessiz kayıt sormaz (G49 bölümünde sınanır); burada eski "sor" yolu
            Execute(f5, "addMarker", new JObject { ["atMs"] = 10 });
            d5.SaveAnswer = SaveChangesAnswer.Cancel;
            int asked = d5.AskSaveCount;
            string keep2 = f5.Session.Document.ToJson();
            Check("kirliyken Yeni → soruldu, İptal → belge aynı", !f5.Project.New() && d5.AskSaveCount == asked + 1 && f5.Session.Document.ToJson() == keep2);
            UserClose(f5);
            Check("kirliyken X → soruldu, İptal → pencere açık", d5.AskSaveCount == asked + 2 && !f5.IsDisposed && f5.Visible);
            d5.SaveAnswer = SaveChangesAnswer.Discard;
            UserClose(f5);
            Check("'Kaydetme' → pencere kapandı", Pump(() => f5.IsDisposed, 2000) && d5.AskSaveCount == asked + 3);

            var f6 = NewOffscreenForm(null);
            DialogsOf(f6);
            DropFileOnForm(f6, projPath);
            Check(".vfxproj bırakıldı → açıldı", Pump(() => f6.Project.FilePath != null && string.Equals(f6.Project.FilePath, projPath, StringComparison.OrdinalIgnoreCase), 5000)
                && f6.Session.Document.ToJson() == ProjectFile.Load(projPath).Document.ToJson());

            string missing = Path.Combine(projDir, "silinmis.vfxproj");
            MyProject.UI.Settings.UserSettings.AddRecentProject(missing);
            f6.ProjectMenu.Show(f6.ProjectButton, new Point(0, f6.ProjectButton.Height));
            Application.DoEvents();
            var recentMenu = f6.ProjectMenu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == "Son projeler");
            ToolStripMenuItem missingItem = recentMenu == null ? null : recentMenu.DropDownItems.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == "silinmis");
            string[] top = f6.ProjectMenu.Items.OfType<ToolStripMenuItem>().Select(i => i.Text + (string.IsNullOrEmpty(i.ShortcutKeyDisplayString) ? "" : " " + i.ShortcutKeyDisplayString)).ToArray();
            Check("menü: " + string.Join(" | ", top), top.SequenceEqual(new[] { "Yeni", "Aç… Ctrl+O", "Kaydet Ctrl+S", "Farklı Kaydet… Ctrl+Shift+S", "Son projeler" }));
            Check("son projeler: dosyası olmayan gri ama tıklanabilir", missingItem != null && missingItem.Enabled && missingItem.ForeColor == UiTheme.MutedText
                && recentMenu.DropDownItems.OfType<ToolStripMenuItem>().Any(i => i.Text == "demo" && i.ForeColor != UiTheme.MutedText));
            Check("son projeler en çok 8", recentMenu != null && recentMenu.DropDownItems.Count <= 8);
            List<string> primaries = PrimaryButtons(f6.Toolbar);   // araç şeridinde: Proje menüsü eklenince de birincil yalnız Dışa Aktar (Oynat oynatma çubuğunun kendi birincili)
            Check("araç şeridinde tek birincil düğme (" + string.Join(", ", primaries) + ")", primaries.Count == 1 && primaries[0] == "Dışa aktar");

            // Menü ekran görüntüleri: koyu ve açık tema
            foreach (ThemeKind kind in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(kind);
                f6.ProjectMenu.Close();
                string name = kind == ThemeKind.Dark ? "koyu" : "acik";
                string png = Path.Combine(_dir, "screen_project_menu_" + name + ".png");
                string how = CaptureWithMenu(f6, png);
                Check("screen_project_menu_" + name + ".png yazıldı (" + how + ") → " + png, File.Exists(png) && new FileInfo(png).Length > 0);
            }
            UiTheme.SetTheme(ThemeKind.Dark);
            f6.ProjectMenu.Close();

            if (missingItem != null) missingItem.PerformClick();
            Check("dosyası olmayana tıklayınca listeden çıktı", Pump(() => !f6.Project.RecentProjects.Any(p => p.EndsWith("silinmis.vfxproj")), 2000));
            f6.Close();

            Section("38) Ayar dosyası: eski biçim okunur, tema ve son projeler birbirini silmez");
            string settings = MyProject.UI.Settings.UserSettings.FilePath;
            File.WriteAllText(settings, "{\"schemaVersion\":1,\"theme\":\"light\"}", new UTF8Encoding(false));
            Check("eski settings.json: tema açık, son projeler boş", MyProject.UI.Settings.UserSettings.LoadTheme() == ThemeKind.Light
                && MyProject.UI.Settings.UserSettings.LoadRecentProjects().Count == 0);
            for (int i = 0; i < 10; i++) MyProject.UI.Settings.UserSettings.AddRecentProject(Path.Combine(projDir, "p" + i + ".vfxproj"));
            List<string> recent = MyProject.UI.Settings.UserSettings.LoadRecentProjects();
            Check("10 eklendi → 8 kaldı, en yenisi başta; tema hâlâ açık", recent.Count == 8 && recent[0].EndsWith("p9.vfxproj")
                && MyProject.UI.Settings.UserSettings.LoadTheme() == ThemeKind.Light);
            MyProject.UI.Settings.UserSettings.SaveTheme(ThemeKind.Dark);
            Check("tema kaydı son projeleri silmedi", MyProject.UI.Settings.UserSettings.LoadRecentProjects().Count == 8);
            UiTheme.SetTheme(ThemeKind.Dark);
        }

        private static void Must(CommandResult r)
        {
            if (!r.Ok) throw new InvalidOperationException("komut başarısız: " + string.Join("; ", r.Errors));
        }

        private static List<string> PrimaryButtons(Control root)
        {
            var buttons = new List<MyProject.UI.Controls.RoundButton>();
            CollectControls(root, buttons);
            return buttons.Where(b => b.Visible && b.Kind == MyProject.UI.Controls.ButtonKind.Primary).Select(b => b.Text).ToList();
        }

        /// <summary>Formu ekrana alır, Proje menüsünü açar ve ekranı (menü dahil) PNG'ye yazar; ekran yakalanamazsa DrawToBitmap birleşimi.</summary>
        private static string CaptureWithMenu(EditorForm form, string pngPath)
        {
            Rectangle oldBounds = form.Bounds;
            try
            {
                Rectangle area = Screen.PrimaryScreen.WorkingArea;
                form.Location = new Point(area.Left + 10, area.Top + 10);
                form.TopMost = true;
                form.Activate();
                for (int i = 0; i < 5; i++) { Application.DoEvents(); Thread.Sleep(40); }
                form.ProjectMenu.Show(form.ProjectButton, new Point(0, form.ProjectButton.Height));
                ToolStripMenuItem recent = form.ProjectMenu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == "Son projeler");
                if (recent != null) recent.ShowDropDown();
                for (int i = 0; i < 8; i++) { Application.DoEvents(); Thread.Sleep(40); }

                Rectangle menuRect = form.ProjectMenu.Bounds;
                if (recent != null && recent.DropDown.Visible) menuRect = Rectangle.Union(menuRect, recent.DropDown.Bounds);
                Rectangle shot = new Rectangle(form.Left, form.Top, Math.Max(form.Width / 2, menuRect.Right - form.Left + UiTheme.Space4), Math.Max(form.Height / 2, menuRect.Bottom - form.Top + UiTheme.Space4));
                using (var screen = new Bitmap(shot.Width, shot.Height))
                using (var composed = new Bitmap(shot.Width, shot.Height))
                {
                    using (var g = Graphics.FromImage(screen)) g.CopyFromScreen(shot.Location, Point.Empty, shot.Size);
                    // Yedek: formu ve menüyü kendileri çizer (ekran görüntüsü alınamayan oturum için)
                    using (var full = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(full, new Rectangle(0, 0, form.Width, form.Height));
                        using (var g = Graphics.FromImage(composed))
                        {
                            g.DrawImage(full, 0, 0);
                            foreach (ToolStrip strip in new ToolStrip[] { form.ProjectMenu, recent != null && recent.DropDown.Visible ? recent.DropDown : null })
                            {
                                if (strip == null) continue;
                                using (var mb = new Bitmap(strip.Width, strip.Height))
                                {
                                    strip.DrawToBitmap(mb, new Rectangle(0, 0, strip.Width, strip.Height));
                                    g.DrawImage(mb, strip.Left - shot.Left, strip.Top - shot.Top);
                                }
                            }
                        }
                    }
                    double diff = MeanAbsDiffBitmaps(screen, composed);
                    bool screenOk = diff < 20;
                    (screenOk ? screen : composed).Save(pngPath, ImageFormat.Png);
                    return (screenOk ? "CopyFromScreen" : "DrawToBitmap birleşimi") + ", fark " + diff.ToString("0.0", CultureInfo.InvariantCulture);
                }
            }
            finally
            {
                form.ProjectMenu.Close();
                form.TopMost = false;
                form.Bounds = oldBounds;
                Application.DoEvents();
            }
        }

        private static double MeanAbsDiffBitmaps(Bitmap a, Bitmap b)
        {
            double sum = 0;
            long n = 0;
            for (int y = 0; y < a.Height; y += 7)
                for (int x = 0; x < a.Width; x += 7)
                {
                    Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                    sum += (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B)) / 3.0;
                    n++;
                }
            return n == 0 ? 0 : sum / n;
        }

        private static MyProject.UI.Controls.SegmentedTabs FindSegmented(Control root, string firstItem)
        {
            var segs = new List<MyProject.UI.Controls.SegmentedTabs>();
            CollectControls(root, segs);
            return segs.FirstOrDefault(s => s.Items.Count > 0 && s.Items[0] == firstItem);
        }

        /// <summary>Efektler sekmesinde ilk iki kartın yan yana (aynı satır) durduğunu söyler.</summary>
        private static bool TwoColumns(EditorForm form)
        {
            LibraryCard a = form.Library.CardFor("efektler", form.Library.VisibleTitles("efektler")[0]);
            LibraryCard b = form.Library.CardFor("efektler", form.Library.VisibleTitles("efektler")[1]);
            return a != null && b != null && a.Top == b.Top && b.Left > a.Right - 1;
        }

        // ---------------------------------------------------------------- D) Gerçek kütüphane köprüsü (DB'li)

        private const string TestEmail = "editorui.sandbox@example.com";

        private static int EnsureTestUser()
        {
            object id = DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;", new[] { new SqlParameter("@Email", TestEmail) });
            if (id != null) return Convert.ToInt32(id);
            object roleId = DbConnectionFactory.ExecuteScalar("SELECT RoleId FROM Roles WHERE RoleName = @R;", new[] { new SqlParameter("@R", "User") });
            DbConnectionFactory.ExecuteNonQuery(@"
                INSERT INTO Users (Email, FirstName, LastName, BirthDate, PasswordHash, PasswordSalt, PasswordIterations, RoleId, IsActive, MustChangePassword, CreatedAt)
                VALUES (@Email, 'EditorUi', 'Sandbox', NULL, @Hash, @Salt, 100000, @RoleId, 0, 1, SYSDATETIME());",
                new[]
                {
                    new SqlParameter("@Email", TestEmail),
                    new SqlParameter("@Hash", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@Salt", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@RoleId", Convert.ToInt32(roleId))
                });
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;", new[] { new SqlParameter("@Email", TestEmail) }));
        }

        /// <summary>Yalnız test kullanıcısının verisi: PackItems → Packs → EffectPresets → EffectDefinitions (kullanıcının kendisi kalır).</summary>
        private static void CleanupTestUser()
        {
            string[] sql =
            {
                "DELETE FROM PackItems WHERE PackId IN (SELECT PackId FROM Packs WHERE UserId IN (SELECT UserId FROM Users WHERE Email = @E));",
                "DELETE FROM Packs WHERE UserId IN (SELECT UserId FROM Users WHERE Email = @E);",
                "DELETE FROM EffectPresets WHERE UserId IN (SELECT UserId FROM Users WHERE Email = @E);",
                "DELETE FROM EffectDefinitions WHERE UserId IN (SELECT UserId FROM Users WHERE Email = @E);"
            };
            foreach (string q in sql) DbConnectionFactory.ExecuteNonQuery(q, new[] { new SqlParameter("@E", TestEmail) });
        }

        private static void RunLibraryTests()
        {
            Console.WriteLine();
            Console.WriteLine("=== D) Gerçek kütüphane köprüsü (BllEditorLibrary, DB) ===");
            try { DbConnectionFactory.ExecuteScalar("SELECT 1;"); }
            catch (Exception ex)
            {
                Check("SQL Server'a bağlanıldı (localhost, Windows kimlik doğrulaması): " + ex.Message, false);
                return;
            }

            try
            {
                CleanupTestUser();
                int userId = EnsureTestUser();
                new EffectLibraryService().SyncBuiltIns();
                CurrentSession.Start(userId, TestEmail, "EditorUi", "Sandbox", "User");
                RunLibraryChecks(userId);
            }
            finally
            {
                try { CleanupTestUser(); CurrentSession.Clear(); }
                catch (Exception ex) { Check("temizlik: " + ex.Message, false); }
            }
        }

        private static void RunLibraryChecks(int userId)
        {
            var lib = new BllEditorLibrary();
            var scratch = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            scratch.Execute("setMedia", new JObject { ["path"] = "x.mp4", ["fps"] = "30/1", ["durationMs"] = 4000, ["width"] = 1280, ["height"] = 720 });
            CommandResult added = scratch.Execute("addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 500, ["seed"] = 4242, ["intensity"] = 2.0, ["params"] = new JObject { ["amplitude"] = 33 } });
            Check("(hazırlık) fx_1 shake eklendi", added.Ok);
            EffectItem fx1 = scratch.Document.FindItem("fx_1");

            Section("22) SaveItemAsPreset → DB'de preset, amplitude 33, intensity yok");
            DataResult<EffectPreset> saved = lib.SaveItemAsPreset(fx1, "Editörden Shake");
            Check("kayıt başarılı: " + saved.Message, saved.Success);
            object json = DbConnectionFactory.ExecuteScalar("SELECT ParamValuesJson FROM EffectPresets WHERE UserId = @U AND Name = @N;",
                new[] { new SqlParameter("@U", userId), new SqlParameter("@N", "Editörden Shake") });
            string text = json as string ?? "";
            JObject parsed = text.Length > 0 ? JObject.Parse(text) : new JObject();
            Check("ParamValuesJson amplitude 33 (" + (parsed["params"] != null ? (string)parsed["params"]["amplitude"] : "yok") + ")",
                parsed["params"] != null && Math.Abs((double)parsed["params"]["amplitude"] - 33) < 0.001);
            Check("ParamValuesJson'da intensity/mix/seed/startMs alanı YOK",
                !text.Contains("intensity") && !text.Contains("\"mix\"") && !text.Contains("seed") && !text.Contains("startMs"));
            Check("zarf yazıldı (attackMs " + (parsed["envelope"] != null ? (string)parsed["envelope"]["attackMs"] : "yok") + ")", parsed["envelope"] != null && (int)parsed["envelope"]["attackMs"] == 40);

            Section("23) Aynı adla ikinci kayıt reddedilir");
            DataResult<EffectPreset> dup = lib.SaveItemAsPreset(fx1, "Editörden Shake");
            Check("başarısız ve mesaj 'zaten var' içeriyor: " + dup.Message, !dup.Success && dup.Message.Contains("zaten var"));

            Section("24) GetPresets → Uygula");
            IList<PresetChoice> presets = lib.GetPresets();
            PresetChoice mine = null;
            foreach (PresetChoice p in presets) if (p.Name == "Editörden Shake") mine = p;
            Check("GetPresets kaydedileni döner (EffectRef shake)", mine != null && mine.EffectRef == "shake");

            string video = Path.Combine(_dir, "yatay_src.mp4");
            var form = new TestEditorForm(Effects, lib)
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000)
            };
            form.Show();
            Application.DoEvents();
            Task open = form.OpenVideoAsync(video);
            Pump(() => open.IsCompleted, 30000);
            int chosen = -1;
            for (int i = 0; i < form.EffectList.PresetPicker.Items.Count; i++)
                if (((PresetChoice)form.EffectList.PresetPicker.Items[i]).Name == "Editörden Shake") chosen = i;
            Check("preset seçicide kayıtlı preset var", chosen >= 0);
            if (chosen >= 0)
            {
                form.Tabs.SelectedIndex = 1; // Liste sekmesi (Uygula düğmesi görünür olmalı)
                form.EffectList.PresetPicker.SelectedIndex = chosen;
                form.EffectList.PresetApplyButton.PerformClick();
                Application.DoEvents();
                EffectItem applied = null;
                foreach (EffectItem i in form.Session.Document.AllItems()) if (i.Effect == "shake") applied = i;
                Check("yeni öğe amplitude 33 (" + (applied == null ? "yok" : (string)applied.Params["amplitude"]) + ")",
                    applied != null && Math.Abs((double)applied.Params["amplitude"] - 33) < 0.001);
            }

            // Arayüzden kaydetme akışı: ad sorusu sahte, sonuç durum çubuğunda
            form.Inspector.AskName = suggestion => "Arayüzden " + suggestion;
            form.Tabs.SelectedIndex = 0;
            Application.DoEvents();
            form.Inspector.SavePresetButton.PerformClick();
            Application.DoEvents();
            Check("Preset olarak kaydet düğmesi → durum çubuğu: " + form.StatusText, form.StatusText.Contains("kaydedildi"));
            Check("kaydedilen preset listeye geldi (" + form.EffectList.PresetPicker.Items.Count + " preset)", form.EffectList.PresetPicker.Items.Count == 2);
            Check("kütüphane panelinin Presetler sekmesinde de var", form.Library.VisibleTitles("presetler").Contains("Editörden Shake") && form.Library.VisibleTitles("presetler").Any(t => t.StartsWith("Arayüzden")));

            Section("34) Gerçek paket: PackService ile 2 öğeli paket → GetPacks → Paketler sekmesi → bırak → placePack");
            DataResult<Pack> pk = new PackService().SavePack(new Pack { Name = "Editör Paketi" }, new List<PackItem>
            {
                new PackItem { EffectPresetId = saved.Data.EffectPresetId, OffsetMs = 0 },
                new PackItem { EffectPresetId = saved.Data.EffectPresetId, OffsetMs = 250 }
            });
            Check("(hazırlık) paket kaydedildi: " + pk.Message, pk.Success);
            PackChoice choice = lib.GetPacks().FirstOrDefault(p => p.Name == "Editör Paketi");
            Check("GetPacks paketi döner: ItemCount 2, TotalMs 590 (250 + 40+0+300)", choice != null && choice.ItemCount == 2 && choice.TotalMs == 590);
            form.Library.Reload();
            Check("Paketler sekmesinde görünüyor", form.Library.VisibleTitles("paketler").Contains("Editör Paketi"));
            TimelineDropData packData = form.Library.DataFor("Editör Paketi");
            int itemsBefore = form.Session.Document.EffectsTrack.Items.Count;
            form.Timeline.PixelsPerSecond = 100;
            form.Timeline.ScrollMs = 0;
            DropOnTimeline(form.Timeline, packData, 1000, 0);
            List<EffectItem> realPlaced = form.Session.Document.EffectsTrack.Items.Where(i => choice != null && i.SourcePackId == choice.PackId).ToList();
            Check("placePack Ok: 2 öğe, startMs 1000/1250, sourcePackId = paket (" + string.Join("/", realPlaced.Select(p => p.StartMs)) + "), durum: " + form.StatusText,
                realPlaced.Count == 2 && form.Session.Document.EffectsTrack.Items.Count == itemsBefore + 2 && realPlaced[0].StartMs == 1000 && realPlaced[1].StartMs == 1250);

            form.Close();
            Application.DoEvents();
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
