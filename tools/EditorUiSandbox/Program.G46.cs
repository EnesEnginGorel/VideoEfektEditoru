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
using MyProject.Engine.Analysis;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G46: "♪ Vuruşlar ▾" ve "Platform ▾" yazılı düğmeleri + menüleri, cetvelde vuruş çizgileri, güvenli alan katmanı.
    /// Tıklamalar GERÇEK fare mesajlarıyla gider (düğme → menü → öğe; iletişimde pill/Koy). Menü açılmazsa (kilitli oturum) gerçek fare testi BİLGİ ile atlanır.
    /// Ekran görüntüleri: screen_g46_dark.png, screen_g46_light.png, screen_g46_guvenli_alan.png.
    /// </summary>
    internal static partial class Program
    {
        private static void G46Wav(string path, float[] mono)
        {
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int bytes = mono.Length * 4;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(48000); w.Write(48000 * 4); w.Write((short)4); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                foreach (float f in mono) { short s = (short)Math.Max(-32768, Math.Min(32767, Math.Round(f * 32767.0))); w.Write(s); w.Write(s); }
            }
        }

        private static float[] G46Clicks(double bpm, double seconds)
        {
            var x = new float[(int)(seconds * 48000)];
            uint s = 12345;
            double period = 60000.0 / bpm;
            for (double t = 300; t < seconds * 1000 - 100; t += period)
            {
                int start = (int)Math.Round(t * 48.0);
                for (int i = 0; i < 480 && start + i < x.Length; i++)
                {
                    s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                    x[start + i] += (float)(0.5 * (s / 2147483648.0 - 1.0) * (1.0 - i / 480.0));
                }
            }
            return x;
        }

        private static float[] G46Tone(double seconds)
        {
            var x = new float[(int)(seconds * 48000)];
            double amp = Math.Pow(10, -10 / 20.0);
            for (int i = 0; i < x.Length; i++) x[i] = (float)(amp * Math.Sin(2 * Math.PI * 1000.0 * i / 48000.0));
            return x;
        }

        private static TestEditorForm G46NewForm(Media video)
        {
            var form = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Pump(() => false, 300);
            Task open = form.OpenVideoAsync(video.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 300);
            return form;
        }

        private static string G46AddAudio(EditorForm form, string wav, long ms)
        {
            Execute(form, "addMedia", new JObject { ["path"] = wav, ["durationMs"] = ms });
            string md = form.Session.Document.MediaPool.Last().Id;
            CommandResult r = form.Session.Execute("addClip", new JObject { ["media"] = md, ["startMs"] = 0 });
            Application.DoEvents();
            return r.CreatedIds[0];
        }

        /// <summary>Düğmeye gerçek tık → menü açılır → öğeye gerçek tık. Menü açılmazsa false (kilitli oturum).</summary>
        private static bool G46Menu(RoundButton btn, ContextMenuStrip menu, string text)
        {
            G64Click(btn, btn.Width / 2, btn.Height / 2);
            Pump(() => menu.Visible, 1500);
            if (!menu.Visible) return false;
            ToolStripItem item = menu.Items.Cast<ToolStripItem>().First(i => i.Text == text);
            Rectangle r = item.Bounds;
            int x = r.Left + r.Width / 2, y = r.Top + r.Height / 2;
            MouseMsg(menu, 0x0200, 0, x, y);
            MouseMsg(menu, 0x0201, MK_LBUTTON_, x, y);
            MouseMsg(menu, 0x0202, 0, x, y);
            Application.DoEvents();
            if (menu.Visible) menu.Close();
            return true;
        }

        /// <summary>Modal iletişim açılınca (zamanlayıcı) pill/düğmeye gerçek tık atar.</summary>
        private static void G46DialogClicker(string title, Action<Form> act)
        {
            var timer = new System.Windows.Forms.Timer { Interval = 80 };
            timer.Tick += (s, e) =>
            {
                Form dlg = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == title && f.Visible);
                if (dlg == null) return;
                timer.Stop();
                act(dlg);
            };
            timer.Start();
        }

        private static void G46Shot(EditorForm form, string file)
        {
            string png = Path.Combine(_dir, file);
            string how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents);
            Console.WriteLine("   PNG: " + png + " — " + how);
            Check("ekran görüntüsü " + file + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
        }

        private static byte[] G46Preview(EditorForm form)
        {
            Size sz; Rectangle reg;
            return G64Region(form, out sz, out reg);
        }

        private static void RunG46Tests(Media unused)
        {
            Section("G46) ♪ Vuruşlar ve Platform menüleri, vuruş çizgileri, güvenli alan");
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            string dir = Path.Combine(_dir, "g46");
            Directory.CreateDirectory(dir);
            Media video = MakeMedia("g46", "testsrc2=size=1280x720:rate=30:duration=12", false);
            string click = Path.Combine(dir, "tik120.wav");
            G46Wav(click, G46Clicks(120, 12));

            TestEditorForm form = G46NewForm(video);
            EditorSession s = form.Session;
            string audioClip = G46AddAudio(form, click, 12000);
            var beats = form.Beats;

            // ---------------------------------------------------------------- 1) Yazılı düğmeler
            Check("'♪ Vuruşlar ▾' ve 'Platform ▾' yazılı düğmeler görünür", beats.BeatsButton.Text == "♪ Vuruşlar ▾" && beats.PlatformButton.Text == "Platform ▾"
                && beats.BeatsButton.Visible && beats.PlatformButton.Visible && beats.BeatsButton.Width > 60 && beats.PlatformButton.Right <= form.Toolbar.Width);
            Check("menü öğeleri yazılı: Vuruşları bul · Seçili efekti her vuruşa koy… · Seçili klipleri vuruşa hizala · Sessiz yerleri kes…",
                new[] { "Vuruşları bul", "Seçili efekti her vuruşa koy…", "Seçili klipleri vuruşa hizala", "Sessiz yerleri kes…" }.All(t => beats.BeatsMenu.Items.Cast<ToolStripItem>().Any(i => i.Text == t)));
            Check("Platform menüsü: Reels/TikTok/Shorts/YouTube/Kare + güvenli alan anahtarı",
                beats.PlatformMenu.Items.Cast<ToolStripItem>().Any(i => i.Text.StartsWith("Instagram Reels")) && beats.PlatformMenu.Items.Cast<ToolStripItem>().Any(i => i.Text == "Güvenli alanı göster")
                && beats.PlatformMenu.Items.Cast<ToolStripItem>().Any(i => i.Text.StartsWith("Kare")));
            Check("analizden önce cetvelde vuruş çizgisi yok", form.Timeline.BeatLines == null);

            // ---------------------------------------------------------------- 2) Vuruşları bul (arka plan)
            int ticks = 0;
            var tick = new System.Windows.Forms.Timer { Interval = 20 };
            tick.Tick += (o, e) => { if (beats.Busy) ticks++; };
            tick.Start();
            bool real = G46Menu(beats.BeatsButton, beats.BeatsMenu, "Vuruşları bul");
            if (!real)
            {
                Console.WriteLine("  BİLGİ  menü gerçek fareyle açılmadı (kilitli oturum olabilir): gerçek fare adımları atlandı, BM kilitsiz koşsun; doğrudan çağrıyla sürülüyor");
                beats.FindBeatsAsync();
            }
            bool busyNow = beats.Busy;
            Pump(() => !beats.Busy && beats.Grid != null, 60000);
            tick.Stop();
            Check("analiz arka planda: başlarken Busy, UI iletileri işlendi (zamanlayıcı " + ticks + " kez çaldı), bitince Busy değil", busyNow && ticks >= 2 && !beats.Busy, busyNow + "/" + ticks);
            Check("analiz sonrası vuruş çizgileri: ~24 vuruş (12 sn, 120 BPM)", beats.Grid != null && form.Timeline.BeatLines != null && Math.Abs(form.Timeline.BeatLines.Count - 24) <= 2,
                form.Timeline.BeatLines == null ? "yok" : form.Timeline.BeatLines.Count.ToString());
            Check("durum çubuğu: '♪ … BPM … vuruş cetvelde çizildi'", form.StatusFullText.Contains("BPM") && form.StatusFullText.Contains("cetvelde"), form.StatusFullText);

            // cetvelde gerçekten çizilmiş mi (piksel)
            form.Timeline.FitToProject();
            Pump(() => false, 200);
            ProjectBeat db = form.Timeline.BeatLines.First(b => b.Downbeat && form.Timeline.XAtMs(b.AtMs) > form.Timeline.ContentLeft + 20);
            int bx = form.Timeline.XAtMs(db.AtMs), by = form.Timeline.HeaderHeight - 4;
            using (var bmp = new Bitmap(form.Timeline.Width, form.Timeline.Height))
            {
                form.Timeline.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                Color on = bmp.GetPixel(Math.Min(bmp.Width - 1, bx), by), off = bmp.GetPixel(Math.Min(bmp.Width - 1, bx + 6), by);
                int d = Math.Abs(on.R - off.R) + Math.Abs(on.G - off.G) + Math.Abs(on.B - off.B);
                Check("cetvelde ölçü başı çizgisi çizildi (vuruş x'inde piksel komşudan farklı, fark " + d + ")", d > 60);
            }

            // 600 vuruşla çizim süresi
            IList<ProjectBeat> real24 = form.Timeline.BeatLines;
            var fake = Enumerable.Range(0, 600).Select(i => new ProjectBeat { AtMs = 300 + i * 500L, Strength = 0.5, Downbeat = i % 4 == 0, Accent = i % 32 == 0 }).ToList();
            form.Timeline.BeatLines = fake;
            form.Timeline.PixelsPerSecond = 1;   // alt sınıra kıstırılır: en çok vuruş görünür
            double ms = double.MaxValue;
            for (int i = 0; i < 5; i++) ms = Math.Min(ms, form.Timeline.MeasureBeatPaintMs(10));
            string perf = "cetvel+içerik vuruş çizimi 600 vuruşta " + ms.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms (paralel yükte olabilir)";
            if (strict) Check(perf + " ≤ 16 ms", ms <= 16); else Console.WriteLine("  " + (ms <= 16 ? "BİLGİ" : "UYARI") + "  " + perf + " — VFX_PERF_STRICT=1 değil");
            Check("çizim bütçesi (≤ 50 ms) — kaba kapı", ms <= 50, ms.ToString());
            form.Timeline.BeatLines = real24;
            form.Timeline.FitToProject();

            // ---------------------------------------------------------------- 3) Seçili efekti her vuruşa koy (gerçek iletişim)
            Execute(form, "addEffect", JObject.Parse("{\"effect\":\"flash\",\"startMs\":100}"));
            string fxId = s.Document.AllItems().Last().Id;
            form.Timeline.SelectById(fxId);
            Application.DoEvents();
            string beforePlace = s.Document.ToJson();
            int histBefore = s.History.Count;
            bool dialogHandled = false;
            G46DialogClicker("Her vuruşa efekt koy", dlg =>
            {
                var every = (SegmentedTabs)G64Find(dlg, "Hangi vuruşlar");
                Rectangle pill = every.PillRect(2);
                G64Click(every, pill.Left + pill.Width / 2, pill.Top + pill.Height / 2);   // her 4.
                var ok = (RoundButton)G64Find(dlg, "Vuruşlara koy");
                dialogHandled = ok.Enabled;
                G64Click(ok, ok.Width / 2, ok.Height / 2);
            });
            if (real) G46Menu(beats.BeatsButton, beats.BeatsMenu, "Seçili efekti her vuruşa koy…");
            else { beats.PlaceDialogOverride = (e, st, r) => new MyProject.UI.Editor.Beats.PlaceOnBeatsChoice { Every = 4 }; beats.PlaceSelectedEffect(); beats.PlaceDialogOverride = null; }
            Pump(() => false, 200);
            int flashes = s.Document.AllItems().Count(e => e.Effect == "flash");
            int downbeats = form.Timeline.BeatLines.Count(b => b.Downbeat);
            Check("her 4. vuruşa efekt kondu: 1 özgün + ~6 yeni (downbeat sayısı " + downbeats + "), toplam " + flashes, flashes >= 1 + downbeats - 1 && flashes <= 1 + downbeats + 1, flashes + "");
            Check("geçmişte TEK yeni satır: placeOnBeats · N efekt", s.History.Count == histBefore + 1 && s.History.Last().Command == "placeOnBeats" && s.History.Last().Label.EndsWith("efekt"), s.History.Last().Label);
            Check("Geçmiş panelinde de görünür (son satır komutu placeOnBeats)", form.HistoryPanel.List.RowCommand(form.HistoryPanel.List.RowCount - 1) == "placeOnBeats");
            Check("durum çubuğu başarıyı söyler", form.StatusFullText.Contains("efekt") && form.StatusFullText.Contains("Ctrl+Z"), form.StatusFullText);
            s.Undo();
            Application.DoEvents();
            Check("tek geri al: belge bayt bayt ilk hâl", s.Document.ToJson() == beforePlace);
            if (real) Check("iletişimde 'Koy' etkin (gerçek tık zinciri çalıştı)", dialogHandled);

            // bilerek-boz: efekt seçili değilken menü öğesi hata yazar, belge değişmez
            form.Timeline.SelectById(null);
            Application.DoEvents();
            long rev = s.Revision;
            beats.PlaceSelectedEffect();
            Check("bilerek-boz: efekt seçili değil → kırmızı uyarı, belge değişmedi", s.Revision == rev && form.StatusFullText.Contains("efekt seçin"), form.StatusFullText);

            // ---------------------------------------------------------------- 4) Klibi vuruşa hizala
            Execute(form, "moveClip", JObject.Parse("{\"id\":\"cl_1\",\"startMs\":380}"));
            form.Timeline.SelectById("cl_1");
            Application.DoEvents();
            if (real)
            {
                // G72: hizalama önce küçük bir pencere açar (kenar + en çok kaydırma); varsayılanlarla "Hizala"
                G46DialogClicker("Vuruşa hizala", dlg => { var ok = (RoundButton)G64Find(dlg, "Vuruşa hizala"); G64Click(ok, ok.Width / 2, ok.Height / 2); });
                G46Menu(beats.BeatsButton, beats.BeatsMenu, "Seçili klipleri vuruşa hizala");
            }
            else { beats.AlignDialogOverride = () => new MyProject.UI.Editor.Beats.AlignChoice(); beats.AlignSelected(); beats.AlignDialogOverride = null; }
            long start = s.Document.FindClip("cl_1").StartMs;
            Check("seçili klip en yakın vuruşa oturdu (380 → ~300)", Math.Abs(start - 300) <= 40, start.ToString());
            s.Undo();
            Check("hizalama tek adımda geri alındı (klip yine 380)", s.Document.FindClip("cl_1").StartMs == 380);
            Execute(form, "moveClip", JObject.Parse("{\"id\":\"cl_1\",\"startMs\":0}"));

            // ---------------------------------------------------------------- 5) Platform ▾ + güvenli alan
            byte[] baseline = G46Preview(form);
            int origW = s.Document.Canvas.Width, origH = s.Document.Canvas.Height;
            bool realP = G46Menu(beats.PlatformButton, beats.PlatformMenu, "Instagram Reels (9:16)");
            if (!realP) beats.SetPlatform(MyProject.Engine.PlatformTable.Find("reels"));
            Pump(() => form.Preview.ImageRect.Height > form.Preview.ImageRect.Width, 3000);
            Check("Platform → Reels: tuval 1080×1920, belgede platform=reels", s.Document.Canvas.Width == 1080 && s.Document.Canvas.Height == 1920 && s.Document.Platform == "reels");
            Check("geçmiş satırı setPlatform · Instagram Reels…", s.History.Last().Command == "setPlatform" && s.History.Last().Label.Contains("Reels"), s.History.Last().Label);
            Check("güvenli alan kapalıyken önizleme katmanı yok", form.Preview.SafeArea == null);
            byte[] off1 = G46Preview(form);
            var safeItem = beats.PlatformMenu.Items.Cast<ToolStripItem>().OfType<ToolStripMenuItem>().First(i => i.Text == "Güvenli alanı göster");
            if (realP) G46Menu(beats.PlatformButton, beats.PlatformMenu, "Güvenli alanı göster"); else safeItem.Checked = true;
            Pump(() => false, 300);
            double[] rect = form.Preview.SafeArea;
            double[] want = MyProject.Engine.PlatformTable.Find("reels").SafeRect;
            Check("güvenli alan açıldı: dikdörtgen tablodaki oranlarla (y 0,08; h 0,72; w 0,88)", beats.SafeAreaVisible && rect != null && rect.Zip(want, (a, b) => Math.Abs(a - b) < 1e-9).All(x => x));
            byte[] on1 = G46Preview(form);
            Check("açıkken önizleme DEĞİŞTİ (karartılan bölge + kesik çizgi)", !on1.SequenceEqual(off1));
            G46Shot(form, "screen_g46_guvenli_alan.png");
            safeItem.Checked = false;
            Pump(() => false, 300);
            byte[] off2 = G46Preview(form);
            Check("overlay kapalıyken önizleme bayt bayt eski", form.Preview.SafeArea == null && off2.SequenceEqual(off1));
            s.Undo();
            Pump(() => false, 300);
            Check("platform geri alınınca tuval eski (" + origW + "×" + origH + ") ve alan yok", s.Document.Platform == null && s.Document.Canvas.Width == origW && s.Document.Canvas.Height == origH);
            // bilerek-boz: güvenli alan platformsuz projede açılamaz (katman çizilmez)
            safeItem.Checked = true;
            Pump(() => false, 100);
            Check("bilerek-boz: platform yokken anahtar açık olsa da önizleme katmanı çizilmez + uyarı", form.Preview.SafeArea == null && form.StatusFullText.Contains("platform"), form.StatusFullText);
            safeItem.Checked = false;
            if (!baseline.SequenceEqual(G46Preview(form))) Console.WriteLine("  BİLGİ  önizleme başlangıç karesi platform denemesinden sonra farklı (tuval/oran değişti: beklenen)");

            // ---------------------------------------------------------------- 6) Ekran görüntüleri (vuruş çizgili düzen)
            form.Timeline.FitToProject();
            form.Timeline.SelectById(null);
            Pump(() => false, 200);
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Pump(() => false, 300);
                G46Shot(form, "screen_g46_" + (theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light") + ".png");
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            form.Close();
            Application.DoEvents();

            // ---------------------------------------------------------------- 7) Sessiz yerleri kes (gerçek onay iletişimi)
            string speech = Path.Combine(dir, "konusma.wav");
            var sm = new List<float>(); sm.AddRange(G46Tone(3)); sm.AddRange(new float[2 * 48000]); sm.AddRange(G46Tone(3));
            G46Wav(speech, sm.ToArray());
            TestEditorForm f2 = G46NewForm(video);
            G46AddAudio(f2, speech, 8000);
            bool real2 = true;
            f2.Beats.FindBeatsAsync();
            Pump(() => !f2.Beats.Busy && f2.Beats.Grid != null || (!f2.Beats.Busy), 60000);
            string before2 = f2.Session.Document.ToJson();
            Func<IEnumerable<ClipItem>> audioClips = () => f2.Session.Document.Tracks.Where(t => t.Kind == ProjectDocument.AudioKind).SelectMany(t => t.Clips);
            G46DialogClicker("Sessiz yerleri kes", dlg =>
            {
                var cut = (RoundButton)G64Find(dlg, "Sessizlikleri kes");
                G64Click(cut, cut.Width / 2, cut.Height / 2);
            });
            real2 = G46Menu(f2.Beats.BeatsButton, f2.Beats.BeatsMenu, "Sessiz yerleri kes…");
            if (!real2) { f2.Beats.ConfirmCutOverride = () => true; f2.Beats.CutSilences(); }
            Pump(() => false, 300);
            var clips = audioClips().OrderBy(c => c.StartMs).ToList();
            long end = clips.Count == 0 ? 0 : clips.Max(c => Timeline.ClipEndMs(c));
            Check("sessiz yer kesildi: iki ses klibi, boşluk kapalı, toplam ≈ 6240 ms (" + end + ")", clips.Count == 2 && Math.Abs(end - 6240) <= 40 && Math.Abs(clips[1].StartMs - Timeline.ClipEndMs(clips[0])) <= 1);
            Check("geçmişte TEK satır: cutSilences · …", f2.Session.History.Last().Command == "cutSilences", f2.Session.History.Last().Label);
            f2.Session.Undo();
            Check("kesme tek adımda geri alındı (bayt bayt ilk hâl)", f2.Session.Document.ToJson() == before2);
            // bilerek-boz: vazgeç → belge değişmez
            f2.Beats.ConfirmCutOverride = () => false;
            long rev2 = f2.Session.Revision;
            f2.Beats.CutSilences();
            Check("bilerek-boz: onayda Vazgeç → belge ve revision değişmedi", f2.Session.Revision == rev2);
            f2.Close();
            Application.DoEvents();
        }
    }
}
