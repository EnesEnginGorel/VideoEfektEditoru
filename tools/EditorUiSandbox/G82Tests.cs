using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Editor;
using MyProject.Video;

namespace EditorUiSandbox
{
    /// <summary>
    /// G82-E4: "bütün pencereler kapandı ama MyProject.UI.exe yaşıyor" belirtisi. Her senaryo AYRI SÜREÇTE, özel masaüstünde koşar ve
    /// gerçek akışı kurar: Application.Run(giriş) → giriş gizlenir → menü ShowDialog → menüden modsuz EditorForm.Show(). Parola/oturum koduna
    /// dokunulmaz (sahte giriş ve menü formları). Pencereler kullanıcının yaptığı gibi SC_CLOSE ile kapatılır. Üst süreç, Main döndükten
    /// sonra 15 sn içinde çocuğun öldüğünü denetler; ölmezse iş parçacıklarını yazar ve YALNIZ o çocuğu sonlandırır.
    /// </summary>
    internal static partial class Program
    {
        private const string G82Arg = "--g82";                 // yalnız G82 (hızlı yineleme)
        private const string G82ChildArg = "--g82-kapanis";
        private const string G82Returned = "MAIN-DÖNDÜ ";
        private const int G82ExitLimitMs = 15000;

        [DllImport("user32.dll", EntryPoint = "PostMessage")] private static extern bool G82Post(IntPtr h, int msg, IntPtr w, IntPtr l);

        private static void G82UserClose(Form f)
        {
            if (f != null && !f.IsDisposed) G82Post(f.Handle, 0x0112, (IntPtr)0xF060, IntPtr.Zero);   // WM_SYSCOMMAND SC_CLOSE = X düğmesi
        }

        private static int RunG82Only()
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            _dir = Path.Combine(Path.GetTempPath(), "EditorUiSandbox_g82");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            Directory.CreateDirectory(_dir);
            try { RunG82Tests(); }
            catch (Exception ex) { Check("G82 beklenmeyen hata: " + ex, false); }
            Console.WriteLine(_failed == 0 ? "TÜM KONTROLLER GEÇTİ (" + _passed + ")" : _failed + " KONTROL KALDI (" + _passed + " geçti)");
            return _failed == 0 ? 0 : 1;
        }

        private static void RunG82Tests()
        {
            Section("G82-E4) pencereler kapanınca süreç ölüyor mu?");
            // sessiz bir ses izi: gerçek ses çıkışı (ve onun iş parçacıkları) açılsın ama hoparlörden ses gelmesin
            string small = Path.Combine(_dir, "kisa.mp4"), big = Path.Combine(_dir, "buyuk.mp4");
            Ffmpeg("-f lavfi -i \"testsrc2=size=640x360:rate=30:duration=4\" -f lavfi -i anullsrc=r=48000:cl=stereo -shortest -c:v libx264 -pix_fmt yuv420p -c:a aac \"" + small + "\"");
            Ffmpeg("-f lavfi -i \"testsrc2=size=1920x1080:rate=30:duration=40\" -c:v mpeg4 -q:v 3 \"" + big + "\"");

            var scenarios = new[]
            {
                new[] { "a", "editör kapat → menü kapat → giriş kapat" },
                new[] { "b", "menü kapat (editör açık) → giriş kapat" },
                new[] { "c1", "oynatma sürerken editör kapat → menü → giriş" },
                new[] { "c2", "oynatma sürerken menü ve girişi kapat (editör açık kalır)" },
                new[] { "d1", "içe aktarma sürerken editör kapat → menü → giriş" },
                new[] { "d2", "içe aktarma sürerken menü ve girişi kapat" },
                new[] { "e", "küçük resimler üretilirken editör kapat → menü → giriş" },
                new[] { "f1", "tam ekran önizleme açıkken editör kapat → menü → giriş" },
                new[] { "f2", "tam ekran açıkken menü ve girişi kapat" }
            };
            foreach (string[] s in scenarios)
            {
                G82Result r = G82RunChild(s[0], s[0].StartsWith("d") ? big : small);
                if (r.NoDesktop) { Console.WriteLine("   BİLGİ: özel masaüstü kurulamadı (" + r.Error + "); G82 atlandı."); return; }
                Check("(" + s[0] + ") " + s[1] + ": senaryo sonuna kadar koştu ve süreç " + G82ExitLimitMs / 1000 + " sn içinde öldü (" + r.Summary + ")", r.Completed && r.Died);
            }

            G82Result broken = G82RunChild("boz", small);
            Check("bilerek-boz: ön plan iş parçacığı başlatan senaryoda süreç ölmüyor ve test bunu yakalıyor (" + broken.Summary + ")", broken.Completed && !broken.Died);
        }

        private sealed class G82Result
        {
            public bool NoDesktop, Completed, Died;
            public string Error, Summary;
        }

        private static G82Result G82RunChild(string scenario, string video)
        {
            string outFile = Path.Combine(_dir, "cocuk_" + scenario + ".txt");
            string args = G82ChildArg + " " + scenario + " \"" + outFile + "\" \"" + video + "\"";
            string threads = null;
            string error;
            // bilerek-boz senaryosu ölmeyeceği için kısa beklenir; ötekiler içe aktarma + 15 sn
            int timeout = scenario == "boz" ? 30000 : 90000;
            int code = PrivateDesktop.Run(System.Reflection.Assembly.GetExecutingAssembly().Location, args, timeout, out error, pid => threads = G82Threads(pid));
            DateTime end = DateTime.UtcNow;
            var r = new G82Result { Error = error };
            if (code == int.MinValue) { r.NoDesktop = true; return r; }

            string[] lines = File.Exists(outFile) ? File.ReadAllLines(outFile, Encoding.UTF8) : new string[0];
            string returned = lines.FirstOrDefault(l => l.StartsWith(G82Returned, StringComparison.Ordinal));
            r.Completed = returned != null && lines.Any(l => l == "SENARYO-BİTTİ") && !lines.Any(l => l.StartsWith("HATA", StringComparison.Ordinal));
            double afterMain = returned == null ? double.NaN
                : (end - new DateTime(long.Parse(returned.Substring(G82Returned.Length)), DateTimeKind.Utc)).TotalMilliseconds;
            r.Died = threads == null && code == 0 && afterMain <= G82ExitLimitMs;
            r.Summary = "çıkış " + code + (double.IsNaN(afterMain) ? ", Main dönmedi" : ", Main'den sonra " + Inv(afterMain / 1000.0) + " sn");
            foreach (string l in lines.Where(l => !l.StartsWith(G82Returned, StringComparison.Ordinal) && l != "SENARYO-BİTTİ")) Console.WriteLine("      " + scenario + ": " + l);
            if (threads != null) Console.WriteLine("      " + scenario + ": ölmedi, sonlandırılmadan önceki iş parçacıkları → " + threads);
            return r;
        }

        private static string G82Threads(int pid)
        {
            using (Process p = Process.GetProcessById(pid))
                return p.Threads.Count + " iş parçacığı: " + string.Join(", ", p.Threads.Cast<ProcessThread>().Select(t =>
                    t.Id + " " + t.ThreadState + (t.ThreadState == System.Diagnostics.ThreadState.Wait ? "/" + t.WaitReason : "")));
        }

        // ---------------------------------------------------------------- Çocuk süreç

        private static int RunG82Child(string[] args)
        {
            string scenario = args[1], video = args[3];
            _dir = Path.GetDirectoryName(args[2]);
            using (var log = new StreamWriter(args[2], false, new UTF8Encoding(false)) { AutoFlush = true })
            {
                Console.SetOut(log);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.EnableVisualStyles();
                MediaImporter.CacheDirectory = Path.Combine(_dir, "cache_" + scenario);
                MyProject.UI.Settings.UserSettings.PathOverride = Path.Combine(_dir, "settings_" + scenario + ".json");
                ShortcutMap.SettingsPathOverride = Path.Combine(_dir, "shortcuts_" + scenario + ".json");
                MyProject.UI.Editor.Project.ProjectController.AutosaveDirectoryOverride = Path.Combine(_dir, "autosave_" + scenario);
                EditorForm.PreviewBackend = RenderBackend.Cpu;

                var login = new Form { Text = "sahte giriş", Size = new Size(300, 200) };
                bool loggedIn = false;
                login.Shown += (s, e) =>
                {
                    if (loggedIn) return;
                    loggedIn = true;
                    login.BeginInvoke(new Action(() =>
                    {
                        // LoginForm.btnLogin_Click ile aynı sıra: Hide → menü ShowDialog → Show
                        login.Hide();
                        using (var menu = new Form { Text = "sahte ana menü", Size = new Size(300, 300) })
                        {
                            menu.Shown += async (s2, e2) =>
                            {
                                try { await G82Scenario(scenario, video, menu); }
                                catch (Exception ex) { log.WriteLine("HATA " + ex); G82UserClose(menu); }
                            };
                            menu.ShowDialog();
                        }
                        login.Show();
                        G82UserClose(login);
                    }));
                };
                Application.Run(login);
                log.WriteLine(G82Returned + DateTime.UtcNow.Ticks);
            }
            return 0;
        }

        private static async Task G82Scenario(string scenario, string video, Form menu)
        {
            if (scenario == "boz")
            {
                new Thread(() => Thread.Sleep(Timeout.Infinite)) { IsBackground = false, Name = "g82-boz" }.Start();
                Console.WriteLine("SENARYO-BİTTİ");
                G82UserClose(menu);
                return;
            }

            var editor = new TestEditorForm(Effects) { Size = new Size(1280, 800) };
            editor.Show();   // ana menü düğmesi gibi: modsuz, sahipsiz
            await Task.Delay(400);
            Task open = editor.OpenVideoAsync(video);
            bool keepEditor = scenario == "b" || scenario.EndsWith("2", StringComparison.Ordinal);

            if (scenario.StartsWith("d", StringComparison.Ordinal))
            {
                await Task.Delay(150);
                Console.WriteLine("kapatırken içe aktarma sürüyor: " + !open.IsCompleted);
            }
            else
            {
                await open;
                if (scenario != "e") await Task.Delay(800);
                if (scenario.StartsWith("c", StringComparison.Ordinal))
                {
                    editor.Player.Play();
                    await Task.Delay(700);
                    Console.WriteLine("kapatırken oynatma sürüyor: " + editor.Player.IsPlaying);
                }
                if (scenario.StartsWith("f", StringComparison.Ordinal))
                {
                    editor.ToggleFullscreen();
                    await Task.Delay(500);
                    Console.WriteLine("tam ekran açık: " + (editor.Fullscreen != null));
                }
            }

            if (!keepEditor)
            {
                G82UserClose(editor);
                await Task.Delay(700);
                Console.WriteLine("editör kapandı: " + editor.IsDisposed);
            }
            Console.WriteLine("SENARYO-BİTTİ");
            G82UserClose(menu);
        }
    }
}
