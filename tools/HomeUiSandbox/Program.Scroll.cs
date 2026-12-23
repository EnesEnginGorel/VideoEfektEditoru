using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.UI;
using MyProject.UI.Home;
using MyProject.UI.Presets;
using MyProject.UI.Projects;

namespace HomeUiSandbox
{
    /// <summary>
    /// G88 düzeltme 1: kaydırırken kartların izi kalıyor mu? Tekerlek ve çubuk iletileri art arda gönderilir, ileti döngüsü BOŞALTILMAZ ve her adımda
    /// pencerenin kendi yüzeyi (GetDC + BitBlt) okunur. DrawToBitmap/PrintWindow kullanılmaz: ikisi de pencereyi yeniden çizdirip hatayı gizler.
    /// Sonra aynı konumlara dönülür, her şey baştan çizdirilir ve iki görüntü karşılaştırılır.
    /// </summary>
    internal static partial class Program
    {
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, int rop);
        [DllImport("user32.dll")] private static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr rgn, uint flags);
        [DllImport("user32.dll")] private static extern int SetScrollInfo(IntPtr h, int bar, ref ScrollInfo si, bool redraw);

        [StructLayout(LayoutKind.Sequential)]
        private struct ScrollInfo { public int Size, Mask, Min, Max, Page, Pos, TrackPos; }

        private const uint RdwInvalidate = 1, RdwErase = 4, RdwAllChildren = 0x80, RdwUpdateNow = 0x100;

        private sealed class ScrollResult
        {
            public double WorstShare;      // yanlış piksel payının en büyüğü (0..1)
            public int BadSteps, Steps;
            public double MedianMs, WorstMs;
            public override string ToString()
            {
                return BadSteps + "/" + Steps + " adım bozuk, en kötü " + (WorstShare * 100).ToString("0.0") + "% piksel; adım ortanca " + MedianMs.ToString("0.0") + " ms, en kötü " + WorstMs.ToString("0.0") + " ms";
            }
        }

        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);

        /// <summary>
        /// Ekran dışındaki pencereye Windows çizdirmez (yüzey boş okunur). Pencere ekrana alınır ama bütün pencerelerin ARKASINA ve odak almadan:
        /// DWM her pencerenin yüzeyini ayrı tutar, üstü örtülü olsa da kendi pikselleri okunur; bilgisayarın başındaki kişi rahatsız olmaz.
        /// </summary>
        private static void PlaceBehind(Form f)
        {
            SetWindowPos(f.Handle, (IntPtr)1 /* HWND_BOTTOM */, 0, 0, 0, 0, 0x0001 | 0x0010 /* NOSIZE | NOACTIVATE */);
            Pump(() => false, 200);
        }

        /// <summary>Okunan yüzey gerçekten pencerenin içeriği mi? Tek renk okunuyorsa ölçüm anlamsızdır ve KALDI olur.</summary>
        private static void CheckReadable(string name, ScrollableControl c)
        {
            using (Bitmap a = Surface(c))
            {
                int colors = CountColors(a);
                Check(name + ": yüzey okunuyor (" + a.Width + "×" + a.Height + ", " + colors + " renk)", colors > 200, "yüzey boş: ölçüm geçersiz");
            }
        }

        private static Bitmap Surface(Control c)
        {
            var bmp = new Bitmap(c.ClientSize.Width, c.ClientSize.Height, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                IntPtr to = g.GetHdc(), from = GetDC(c.Handle);
                BitBlt(to, 0, 0, bmp.Width, bmp.Height, from, 0, 0, 0x00CC0020);
                ReleaseDC(c.Handle, from);
                g.ReleaseHdc(to);
            }
            return bmp;
        }

        /// <summary>Kanal farkı 24'ü aşan piksellerin payı.</summary>
        private static double Different(Bitmap a, Bitmap b)
        {
            var r = new Rectangle(0, 0, a.Width, a.Height);
            BitmapData x = a.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb), y = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            var p = new byte[x.Stride * a.Height];
            var q = new byte[p.Length];
            Marshal.Copy(x.Scan0, p, 0, p.Length);
            Marshal.Copy(y.Scan0, q, 0, q.Length);
            a.UnlockBits(x);
            b.UnlockBits(y);
            int bad = 0;
            for (int i = 0; i < p.Length; i += 4)
                if (Math.Abs(p[i] - q[i]) > 24 || Math.Abs(p[i + 1] - q[i + 1]) > 24 || Math.Abs(p[i + 2] - q[i + 2]) > 24) bad++;
            return bad / (p.Length / 4.0);
        }

        private static void Wheel(Control c, int notches) { SendMessage(c.Handle, 0x020A, (IntPtr)(notches * 120 << 16), IntPtr.Zero); }

        private static void ScrollBarMessage(Control c, int code) { SendMessage(c.Handle, 0x0115, (IntPtr)code, IntPtr.Zero); }

        /// <summary>Çubuğun tutamağını o konuma sürüklemek: çubuk konumu + SB_THUMBTRACK (fiziksel imleç gerekmez).</summary>
        private static void ThumbTo(Control c, int pos)
        {
            var si = new ScrollInfo { Size = Marshal.SizeOf(typeof(ScrollInfo)), Mask = 4, Pos = pos };
            SetScrollInfo(c.Handle, 1, ref si, true);
            ScrollBarMessage(c, 5);
        }

        private static List<Action> ScrollSteps(ScrollableControl c)
        {
            var steps = new List<Action>();
            for (int i = 0; i < 6; i++) steps.Add(() => Wheel(c, -1));
            for (int i = 0; i < 3; i++) steps.Add(() => Wheel(c, 1));
            for (int i = 0; i < 4; i++) steps.Add(() => ScrollBarMessage(c, 1));    // ok düğmesi: satır aşağı
            steps.Add(() => ScrollBarMessage(c, 3));                                // iz tıklaması: sayfa aşağı
            steps.Add(() => ScrollBarMessage(c, 2));
            for (int i = 1; i <= 6; i++) { int y = i * 47; steps.Add(() => ThumbTo(c, y)); }
            for (int i = 5; i >= 0; i--) { int y = i * 61; steps.Add(() => ThumbTo(c, y)); }
            return steps;
        }

        private static ScrollResult MeasureScroll(ScrollableControl c, IList<Action> steps, string png, bool strictMoves = true)
        {
            c.AutoScrollPosition = Point.Empty;
            Application.DoEvents();
            RedrawWindow(c.Handle, IntPtr.Zero, IntPtr.Zero, RdwInvalidate | RdwErase | RdwAllChildren | RdwUpdateNow);
            var result = new ScrollResult { Steps = steps.Count };
            // Odak halkası ve üstünde-durma görüntüsü adımdan adıma değişir; klavye ölçümünde temiz görüntü o yüzden her adımın hemen ardından alınır
            if (!strictMoves) return MeasureInPlace(c, steps, result);

            // 1) Art arda adımlar: ne DoEvents ne Update
            var seen = new List<KeyValuePair<int, Bitmap>>();
            foreach (Action step in steps)
            {
                step();
                seen.Add(new KeyValuePair<int, Bitmap>(-c.AutoScrollPosition.Y, Surface(c)));
            }
            if (seen.Select(s => s.Key).Distinct().Count() < 5) throw new InvalidOperationException("kaydırma olmadı: ölçüm anlamsız");

            // 2) Aynı konumda temiz görüntü
            int worst = -1;
            for (int i = 0; i < seen.Count; i++)
            {
                c.AutoScrollPosition = new Point(0, seen[i].Key);
                RedrawWindow(c.Handle, IntPtr.Zero, IntPtr.Zero, RdwInvalidate | RdwErase | RdwAllChildren | RdwUpdateNow);
                using (Bitmap clean = Surface(c))
                {
                    double share = Different(seen[i].Value, clean);
                    if (share > 0.0005) result.BadSteps++;
                    if (share > result.WorstShare) { result.WorstShare = share; worst = i; }
                }
            }
            if (png != null) seen[Math.Max(0, worst)].Value.Save(png, ImageFormat.Png);
            foreach (var s in seen) s.Value.Dispose();

            // 3) Adım süresi: kaydırma + açılan şeritlerin çizimi bitene dek
            c.AutoScrollPosition = Point.Empty;
            Application.DoEvents();
            var times = new List<double>();
            for (int round = 0; round < 3; round++)
                foreach (Action step in steps)
                {
                    var sw = Stopwatch.StartNew();
                    step();
                    RedrawWindow(c.Handle, IntPtr.Zero, IntPtr.Zero, RdwAllChildren | RdwUpdateNow);
                    times.Add(sw.Elapsed.TotalMilliseconds);
                }
            times.Sort();
            result.MedianMs = times[times.Count / 2];
            result.WorstMs = times[times.Count - 1];
            return result;
        }

        private static ScrollResult MeasureInPlace(ScrollableControl c, IList<Action> steps, ScrollResult result)
        {
            var times = new List<double>();
            var stops = new HashSet<int>();
            foreach (Action step in steps)
            {
                var sw = Stopwatch.StartNew();
                step();
                times.Add(sw.Elapsed.TotalMilliseconds);
                stops.Add(c.AutoScrollPosition.Y);
                using (Bitmap seen = Surface(c))
                {
                    RedrawWindow(c.Handle, IntPtr.Zero, IntPtr.Zero, RdwInvalidate | RdwErase | RdwAllChildren | RdwUpdateNow);
                    using (Bitmap clean = Surface(c))
                    {
                        double share = Different(seen, clean);
                        if (share > 0.01) result.BadSteps++;   // odak çerçevesinin kendisi (ince çizgi) sonra çizilir; şerit izi bundan çok büyüktür
                        result.WorstShare = Math.Max(result.WorstShare, share);
                    }
                }
            }
            Check("klavye sayfayı kaydırıyor (" + stops.Count + " ayrı konum)", stops.Count >= 4);
            times.Sort();
            result.MedianMs = times[times.Count / 2];
            result.WorstMs = times[times.Count - 1];
            return result;
        }

        /// <summary>bilerek-boz: düzeltmesiz (düz) FlowLayoutPanel aynı ölçümde KALMALI; kalmıyorsa ölçüm kördür.</summary>
        private static void CheckMeasureSeesTrails()
        {
            using (var f = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = Off, Size = new Size(900, 700) })
            {
                var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true };
                for (int i = 0; i < 40; i++) flow.Controls.Add(new ProjectCard(new UserProject { Name = "Kart " + i, FilePath = "x", CreatedAt = DateTime.Now }, false, DateTime.Now));
                f.Controls.Add(flow);
                UiTheme.Apply(f);
                f.Show();
                PlaceBehind(f);
                ScrollResult r = MeasureScroll(flow, ScrollSteps(flow), null);
                Check("bilerek-boz: düz FlowLayoutPanel'de iz yakalanıyor (" + r.BadSteps + "/" + r.Steps + " adım)", r.BadSteps > r.Steps / 2);
            }
        }

        /// <summary>Kontrolü 60 kez baştan çizdirir (en iyi yarının ortalaması, ms): kaydırma dışı gürültüden arınmış çizim maliyeti.</summary>
        private static double PaintCost(Control c)
        {
            var t = new List<double>();
            for (int i = 0; i < 60; i++)
            {
                var sw = Stopwatch.StartNew();
                RedrawWindow(c.Handle, IntPtr.Zero, IntPtr.Zero, RdwInvalidate | RdwErase | RdwAllChildren | RdwUpdateNow);
                t.Add(sw.Elapsed.TotalMilliseconds);
            }
            return t.OrderBy(x => x).Take(30).Average();
        }

        private static void TestScroll()
        {
            Section("13) Kaydırma: iz kalmıyor (pencere yüzeyinden, ileti döngüsü boşaltılmadan)");
            Reset();
            for (int i = 0; i < 40; i++)
                AddProject("Kaydırma " + i, 40 - i, 10000, i % 3 == 0 ? 1080 : 1920, i % 3 == 0 ? 1920 : 1080, i % 7 == 6 ? -1 : i);
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            CheckMeasureSeesTrails();
            string dir = Path.Combine(_dir, "png");
            Directory.CreateDirectory(dir);

            using (HomeForm f = Open(screen.Width, screen.Height))
            {
                HomeProjectsPage page = f.ProjectsPage;
                PlaceBehind(f);
                CheckReadable("ana ekran, " + page.RowCount + " proje", page.ScrollPanel);
                ProjectCard wide = page.GridCards.First(k => k.HasThumbnail && k.Project.CanvasWidth == 1920);
                PaintCost(wide);
                var cache = (Bitmap)typeof(ProjectCard).GetField("_thumbCache", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(wide);
                Color outer = cache.GetPixel(cache.Width / 2, 0), inner = cache.GetPixel(cache.Width / 2, 1);
                Check("küçük resmin kenarı temiz: ilk satır opak ve ikinciyle aynı renkte, köşe saydam", outer.A == 255 && Math.Abs(outer.G - inner.G) < 12 && Math.Abs(outer.R - inner.R) < 12 && cache.GetPixel(0, 0).A == 0, outer + " / " + inner);
                Console.WriteLine("BİLGİ  tam çizim maliyeti: resimli kart " + PaintCost(page.GridCards.First(k => k.HasThumbnail && k.Project.CanvasWidth == 1920)).ToString("0.00") + " ms, dikey resimli "
                    + PaintCost(page.GridCards.First(k => k.HasThumbnail && k.Project.CanvasWidth == 1080)).ToString("0.00") + " ms, resimsiz " + PaintCost(page.GridCards.First(k => !k.HasThumbnail)).ToString("0.00")
                    + " ms, devam kartı " + PaintCost(page.Hero).ToString("0.00") + " ms, bütün sayfa " + PaintCost(page.ScrollPanel).ToString("0.0") + " ms");
                ScrollResult r = MeasureScroll(page.ScrollPanel, ScrollSteps(page.ScrollPanel), Path.Combine(dir, "kaydirma_ana.png"));
                Check("ana ekran Projelerim: " + r, r.BadSteps == 0);

                // Klavye: her adım kendi yolundan (PageDown/End/Home/PageUp komut tuşu; Tab ve ok tuşu odağı taşır, sayfa peşinden kayar)
                var keys = new List<Action>();
                Action<Keys> press = k =>
                {
                    Control at = Deepest(f) ?? page.Hero;
                    var m = Message.Create(at.Handle, 0x100, (IntPtr)(int)k, IntPtr.Zero);
                    at.PreProcessMessage(ref m);
                };
                foreach (Keys k in new[] { Keys.PageDown, Keys.PageDown, Keys.PageUp, Keys.End, Keys.Home }) { Keys key = k; keys.Add(() => press(key)); }
                keys.Add(() => page.GridCards[0].Focus());
                for (int i = 0; i < 34; i++) { Keys key = i % 2 == 0 ? Keys.Tab : Keys.Down; keys.Add(() => press(key)); }
                r = MeasureScroll(page.ScrollPanel, keys, null, false);
                Check("ana ekran, PageDown/Up, Home/End, Tab, ok tuşu: " + r, r.BadSteps == 0);

                f.Close();
            }

            using (var f = new ProjectsForm { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = Off })
            {
                f.Size = screen.Size;
                f.Show();
                Pump(() => f.ThumbnailsLoaded, 5000);
                PlaceBehind(f);
                var flow = All(f).OfType<FlowLayoutPanel>().First(p => p.AutoScroll);
                CheckReadable("Projelerim penceresi", flow);
                ScrollResult r = MeasureScroll(flow, ScrollSteps(flow), Path.Combine(dir, "kaydirma_eski_pencere.png"));
                Check("Projelerim penceresi (ProjectsView): " + r, r.BadSteps == 0);
                f.Close();
            }

            int shake = new EffectLibraryService().GetEffects().First(e => e.IsBuiltIn && e.Code == "shake").EffectDefinitionId;
            var presets = new EffectPresetService();
            for (int i = 0; i < 60; i++)
                presets.SavePreset(new EffectPreset { Name = "Kaydırma " + i, EffectDefinitionId = shake, ParamValuesJson = "{\"schemaVersion\":1}" });
            try
            {
                using (var f = new PresetManagerForm { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = Off })
                {
                    f.Size = new Size(1280, 720);
                    f.Show();
                    Pump(() => false, 2500);   // küçük resimler gelsin
                    PlaceBehind(f);
                    var flow = All(f).OfType<FlowLayoutPanel>().First(p => p.AutoScroll && p.Controls.Count >= 60);
                    CheckReadable("Ayarlar kartları", flow);
                    ScrollResult r = MeasureScroll(flow, ScrollSteps(flow), Path.Combine(dir, "kaydirma_preset.png"));
                    Check("Ayarlar kartları (PresetManagerView): " + r, r.BadSteps == 0);
                    f.Close();
                }
            }
            finally { DbConnectionFactory.ExecuteNonQuery("DELETE FROM EffectPresets WHERE UserId = @U;", new[] { new SqlParameter("@U", _uid) }); }

            using (HomeForm f = Open(1, 1))
            {
                f.ShowPage(HomePage.Settings);
                Application.DoEvents();
                Check("Ayarlar sayfası en küçük pencerede (" + f.Width + "×" + f.Height + ") hiç kaymıyor", !f.SettingsPage.VerticalScroll.Visible && !f.SettingsPage.HorizontalScroll.Visible);
                f.Close();
            }
        }

        private static int CountColors(Bitmap b)
        {
            var set = new HashSet<int>();
            for (int y = 0; y < b.Height; y += 5) for (int x = 0; x < b.Width; x += 5) set.Add(b.GetPixel(x, y).ToArgb());
            return set.Count;
        }
    }
}
