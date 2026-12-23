using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G96: zaman çizgisi katmanları. "--g96" = yalnız bu bölüm; "--g96-goruntu &lt;klasör&gt;" = onay görüntüleri (koyu + açık, TR + EN, iki boy).
    /// İkisi de AYRI bir Windows masaüstünde koşar: gerçek imlece ve kullanıcının ekranına dokunmaz.
    /// </summary>
    internal static partial class Program
    {
        private const string G96Arg = "--g96", G96ShotsArg = "--g96-goruntu", G96ChildArg = "--g96-cocuk";

        private static int RunG96Entry(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (args[0] != G96ChildArg)
            {
                bool shots = args[0] == G96ShotsArg;
                string log = Path.Combine(Path.GetTempPath(), shots ? "g96_goruntu.log" : "g96.log");
                string mode = shots ? Path.GetFullPath(args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "G96_png")) : "test";
                string error;
                int code = PrivateDesktop.Run(System.Reflection.Assembly.GetExecutingAssembly().Location, G96ChildArg + " \"" + log + "\" \"" + mode + "\"", 8 * 60 * 1000, out error);
                if (File.Exists(log)) Console.WriteLine(File.ReadAllText(log, Encoding.UTF8));
                if (error != null) Console.WriteLine("KALDI  ayrı masaüstü: " + error);
                return error != null ? 1 : code;
            }
            Console.SetOut(new StreamWriter(args[1], false, new UTF8Encoding(false)) { AutoFlush = true });
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            int exit = 1;
            using (var host = new Form { Opacity = 0, ShowInTaskbar = false })
            {
                host.Shown += (s, e) => host.BeginInvoke(new Action(() =>
                {
                    _dir = Path.Combine(Path.GetTempPath(), args[2] == "test" ? "EditorUiSandbox_g96" : "EditorUiSandbox_g96png");
                    if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
                    Directory.CreateDirectory(_dir);
                    G71Isolate();
                    try
                    {
                        if (args[2] == "test") RunG96Tests(MakeMedia("yatay", "testsrc2=size=1280x720:rate=30:duration=4", true));
                        else G96Shots(args[2]);
                    }
                    catch (Exception ex) { Check("G96 beklenmeyen hata: " + ex, false); }
                    Console.WriteLine(_failed == 0 ? "TÜM KONTROLLER GEÇTİ (" + _passed + ")" : _failed + " KONTROL KALDI (" + _passed + " geçti)");
                    exit = _failed == 0 ? 0 : 1;
                    host.Close();
                }));
                Application.Run(host);
            }
            return exit;
        }

        // ---------------------------------------------------------------- Onay görüntüleri

        /// <summary>Prototipteki projenin aynısı: Gece yolu → Sahil → Zirve, üstte küçük "Dağ", ikisinin arasında efektler, en üstte yazı, altta müzik.</summary>
        private static TestEditorForm G96Scene(out string selected)
        {
            string proto = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ornek");   // csproj çıktı klasörüne kopyalar
            string night = Path.Combine(_dir, "Gece yolu.mp4"), beach = Path.Combine(_dir, "Sahil.jpg"), peak = Path.Combine(_dir, "Zirve.jpg"), mountain = Path.Combine(_dir, "Dağ.jpg"), music = Path.Combine(_dir, "Phonk, 120 BPM.wav");
            if (!File.Exists(night))
            {
                // Prototip görselleri 4 sütunluk efekt dökümü: ilk kutu efektsiz sahnedir
                const string tile = "crop=640:360:0:0,scale=1280:720";
                Ffmpeg("-loop 1 -i \"" + Path.Combine(proto, "s_sehir.jpg") + "\" -t 4 -r 30 -vf \"" + tile + "\" -c:v libx264 -pix_fmt yuv420p \"" + night + "\"");
                foreach (string[] pair in new[] { new[] { "s_sahil.jpg", beach }, new[] { "s_dag.jpg", peak }, new[] { "s_dag.jpg", mountain } })
                    Ffmpeg("-i \"" + Path.Combine(proto, pair[0]) + "\" -vf \"" + tile + "\" -frames:v 1 \"" + pair[1] + "\"");
                // G98 Aşama 2: gerçek müzik (motorun kendi Phonk'u). Eski kısık sinüs sesinde dalga düz çizgi gibi görünüyordu; çizim doğruydu.
                MyProject.Engine.Audio.Music.MusicFiles.Write(music, "phonk", new Dictionary<string, double> { { "bpm", 120 }, { "durationMs", 16000 } }, 3);
            }
            var form = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
            form.Show();
            Pump(() => false, 200);
            Task open = form.OpenVideoAsync(night);
            Pump(() => open.IsCompleted, 30000);
            EditorSession s = form.Session;
            string v1 = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Id, fx = s.Document.EffectsTrack.Id;
            Func<string, long, long, string, string> image = (path, at, len, track) =>
            {
                string md = s.Execute("addMedia", new JObject { ["path"] = path, ["kind"] = "image", ["width"] = 1280, ["height"] = 720 }).CreatedIds[0];
                return s.Execute("addClip", new JObject { ["media"] = md, ["startMs"] = at, ["durationMs"] = len, ["track"] = track }).CreatedIds[0];
            };
            image(beach, 4000, 4500, v1);
            image(peak, 8500, 3500, v1);
            string v2 = s.Execute("addTrack", new JObject { ["kind"] = "video" }).CreatedIds[0];
            G79Run(form, "moveTrack", new JObject { ["id"] = v2, ["index"] = s.Document.Tracks.Count - 1 });
            string small = image(mountain, 4700, 2500, v2);
            G79Run(form, "setTransform", new JObject { ["id"] = small, ["x"] = 0.78, ["y"] = 0.24, ["scale"] = 0.36 });
            G79Run(form, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 1500, ["durationMs"] = 1000, ["seed"] = 3, ["track"] = fx });
            selected = s.Execute("addEffect", new JObject { ["effect"] = "glow", ["startMs"] = 4000, ["durationMs"] = 2750, ["seed"] = 3, ["track"] = fx }).CreatedIds[0];
            G79Run(form, "addEffect", new JObject { ["effect"] = "flash", ["startMs"] = 8000, ["durationMs"] = 1000, ["seed"] = 3, ["track"] = fx });
            foreach (int t in new[] { 0, 1000, 2700 }) G79Run(form, "setKeyframe", new JObject { ["id"] = selected, ["path"] = "intensity", ["tMs"] = t, ["v"] = t == 1000 ? 1.0 : 0.6 });
            string text = s.Execute("addText", new JObject { ["text"] = "GÜN BATIMI", ["startMs"] = 4300, ["durationMs"] = 3200 }).CreatedIds[0];
            G79Run(form, "setTransform", new JObject { ["id"] = text, ["y"] = 0.8 });
            string audio = s.Execute("addTrack", new JObject { ["kind"] = "audio" }).CreatedIds[0];
            string mu = s.Execute("addMedia", new JObject { ["path"] = music, ["kind"] = "audio", ["durationMs"] = 16000 }).CreatedIds[0];
            G79Run(form, "addClip", new JObject { ["media"] = mu, ["startMs"] = 0, ["outMs"] = 12000, ["track"] = audio });
            return form;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        /// <summary>Pencereyi ekrandan büyük de olsa tam istenen iç boyuta getirir (WinForms kendi başına ekran boyunda keser).</summary>
        private static void G96SetClient(Form form, Size size)
        {
            form.MaximumSize = new Size(4000, 3000);
            Size border = form.Size - form.ClientSize;
            SetWindowPos(form.Handle, IntPtr.Zero, 0, 0, size.Width + border.Width, size.Height + border.Height, 0x0014);
            Application.DoEvents();
            Check("pencere iç boyutu " + size.Width + "×" + size.Height, form.ClientSize == size, form.ClientSize.ToString());
        }

        private static void G96Save(Form form, string path)
        {
            using (var bmp = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
            {
                // Ayrı masaüstü ekran kadardır ve dışarı taşan parça çizilmez: büyük pencere kaydırılarak parça parça alınır
                const int w = 1280, h = 720;
                Point home = form.Location;
                using (var full = new Bitmap(form.Width, form.Height))
                using (Graphics g = Graphics.FromImage(bmp))
                    for (int y = 0; y < form.Height; y += h)
                        for (int x = 0; x < form.Width; x += w)
                        {
                            form.Location = new Point(-x, -y);
                            form.Refresh();
                            Application.DoEvents();
                            Point at = form.PointToScreen(Point.Empty);
                            form.DrawToBitmap(full, new Rectangle(0, 0, form.Width, form.Height));
                            g.DrawImage(full, new Rectangle(x + form.Left - at.X, y + form.Top - at.Y, w, h), new Rectangle(x, y, w, h), GraphicsUnit.Pixel);
                        }
                form.Location = home;
                bmp.Save(path, ImageFormat.Png);
            }
            Check("görüntü " + Path.GetFileName(path), new FileInfo(path).Length > 5000);
        }

        /// <summary>Sürükleme sırasındaki mavi çizgi, yasak hâli, boş katman ve "+ Katman ekle" (iki tema); fare gerçek pencere mesajlarıyla basılı tutulur.</summary>
        private static void G96Details(TestEditorForm form, string dir)
        {
            form.ClientSize = new Size(1280, 720);
            TimelineView t = form.Timeline;
            EditorSession s = form.Session;
            int split = form.Shell.TimelineSplitter.SplitPosition;
            foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(theme);
                string tag = theme == ThemeKind.Dark ? "koyu" : "acik";
                t.FitToProject();
                Pump(() => false, 400);
                string shake = s.Document.AllItems().First(e => e.Effect == "shake").Id, clip = s.Document.Tracks.SelectMany(x => x.Clips).Last(c => s.Document.FindMedia(c.Media).Path.EndsWith("Dağ.jpg")).Id;
                Track text = s.Document.Tracks.First(x => x.Kind == ProjectDocument.TextKind), audio = s.Document.Tracks.First(x => x.Kind == ProjectDocument.AudioKind);
                Rectangle textRow = t.GetTrackHeaderBounds(text.Id);
                Point from = G96Mid(t.GetItemBounds(shake));
                G96Press(t, from, new Point(from.X + 60, textRow.Bottom - 1));
                Check("çekim: araya bırakma çizgisi var", t.NewLayerLineY >= 0);
                G96Save(form, Path.Combine(dir, "surukle_araya_" + tag + ".png"));
                MouseMsg(t, WM_MOUSEMOVE_, MK_LBUTTON_, from.X, from.Y);
                G96Release(t, from);

                string low = s.Document.Tracks.First(x => x.Kind == ProjectDocument.VideoKind).Id;
                s.Execute("setTrack", new JObject { ["id"] = low, ["locked"] = true });
                Pump(() => false, 50);
                from = G96Mid(t.GetItemBounds(clip));
                G96Press(t, from, new Point(from.X, t.GetTrackHeaderBounds(low).Y + 24));
                Check("çekim: yasak nedeni var: " + t.DropRefusal, !string.IsNullOrEmpty(t.DropRefusal));
                G96Save(form, Path.Combine(dir, "surukle_yasak_" + tag + ".png"));
                MouseMsg(t, WM_MOUSEMOVE_, MK_LBUTTON_, from.X, from.Y);
                G96Release(t, from);
                s.Undo();

                foreach (string kind in new[] { "video", "audio", "text", "effects" }) s.Execute("addTrack", new JObject { ["kind"] = kind });
                form.ClientSize = new Size(1280, 1000);
                form.Shell.TimelineSplitter.SplitPosition = 520;
                Pump(() => false, 400);
                G96Key(t, Keys.Tab);
                G96Key(t, Keys.Right);
                G96Key(t, Keys.Right);
                G96Save(form, Path.Combine(dir, "bos_katmanlar_" + tag + ".png"));
                G96Key(t, Keys.Escape);
                G96Key(t, Keys.Tab);
                while (t.FocusedHeaderName != UiText.T("timeline.addLayerName")) G96Key(t, Keys.Down);
                G96Save(form, Path.Combine(dir, "katman_ekle_" + tag + ".png"));
                G96Key(t, Keys.Escape);
                for (int i = 0; i < 4; i++) s.Undo();
                form.ClientSize = new Size(1280, 720);
                form.Shell.TimelineSplitter.SplitPosition = split;
            }
        }

        private static void G96Shots(string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (UiLanguage language in new[] { UiLanguage.Turkish, UiLanguage.English })
            {
                UiText.SetLanguage(language);
                string fx;
                TestEditorForm form = G96Scene(out fx);
                foreach (Size size in new[] { new Size(1280, 720), new Size(1920, 1080) })
                {
                    G96SetClient(form, size);
                    Pump(() => !form.Timeline.StripsLoading, 5000);
                    form.Timeline.FitToProject();
                    form.Player.Seek(152);
                    form.Timeline.SelectById(fx);
                    foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
                    {
                        UiTheme.SetTheme(theme);
                        Pump(() => false, 500);
                        G96Save(form, Path.Combine(dir, (language == UiLanguage.English ? "en" : "tr") + "_" + (theme == ThemeKind.Dark ? "koyu" : "acik") + "_" + size.Width + "x" + size.Height + ".png"));
                    }
                }
                if (language == UiLanguage.Turkish) G96Details(form, dir);
                form.Close();
                Application.DoEvents();
                form.Dispose();
            }
            UiText.SetLanguage(UiLanguage.Turkish);
        }
    }
}
