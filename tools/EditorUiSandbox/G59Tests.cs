using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G59: üretici katman arayüzü. GERÇEK fare mesajı yolu: "Üretici ▾" → menüde "Gradyan" → 5 sn'lik klip + TEK geri alma adımı → katman denetçisinde tür "Desen"
    /// → "Üretici ayarları →" → parametre sürükle → önizleme değişir → "← Klip ayarlarına dön". Videosuz projede düğme çalışır.
    /// Görüntüler: screen_g59_{dark,light}.png, screen_g59_layer_dark.png, g59_generators_sheet.png (%TEMP%\G59_png'ye de kopyalanır).
    /// </summary>
    internal static partial class Program
    {
        private delegate bool G59EnumProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint threadId, G59EnumProc callback, IntPtr lParam);
        [DllImport("user32.dll", EntryPoint = "WindowFromPoint")] private static extern IntPtr G59WindowFromPoint(Point p);

        /// <summary>Bu iş parçacığında açık (görünür) açılır menü; yoksa null. RoundComboBox'ın listesi yerel nesne olduğundan pencereden bulunur.</summary>
        private static ToolStripDropDown G59OpenMenu()
        {
            ToolStripDropDown found = null;
            EnumThreadWindows(GetCurrentThreadId(), (h, l) =>
            {
                var menu = Control.FromHandle(h) as ToolStripDropDown;
                if (menu != null && menu.Visible) found = menu;
                return found == null;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>Açık menüde metni verilen satıra fare mesajlarıyla (hareket, bas, bırak) tıklar.</summary>
        private static bool G59ClickMenuItem(ToolStripDropDown menu, string text)
        {
            ToolStripItem item = menu == null ? null : menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Text == text);
            if (item == null) return false;
            int x = item.Bounds.Left + item.Bounds.Width / 2, y = item.Bounds.Top + item.Bounds.Height / 2;
            MouseMsg(menu, 0x0200, 0, x, y);
            MouseMsg(menu, 0x0201, MK_LBUTTON_, x, y);
            if (!menu.IsDisposed && menu.Visible) MouseMsg(menu, 0x0202, 0, x, y);
            Application.DoEvents();
            return true;
        }

        private static Bitmap G59PreviewShot(EditorForm form)
        {
            form.Preview.Surface.Refresh();
            Application.DoEvents();
            Rectangle region = PreviewRegion(form);
            using (var bmp = new Bitmap(form.Width, form.Height, PixelFormat.Format32bppArgb))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                RectangleF ir = form.Preview.ImageRect;
                var image = new Rectangle(region.X + (int)ir.Left + 2, region.Y + (int)ir.Top + 2, Math.Max(1, (int)ir.Width - 4), Math.Max(1, (int)ir.Height - 4));
                image.Intersect(new Rectangle(0, 0, bmp.Width, bmp.Height));
                return bmp.Clone(image, PixelFormat.Format32bppArgb);
            }
        }

        /// <summary>İki önizleme görüntüsünde belirgin (kanal farkı toplamı &gt; 24) değişen piksel oranı.</summary>
        private static double G59Changed(Bitmap a, Bitmap b)
        {
            if (a.Size != b.Size) return 1;
            int n = 0, changed = 0;
            for (int y = 0; y < a.Height; y += 3)
                for (int x = 0; x < a.Width; x += 3)
                {
                    Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                    n++;
                    if (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 24) changed++;
                }
            return n == 0 ? 0 : (double)changed / n;
        }

        private static double G59Luma(Bitmap b)
        {
            double s = 0; int n = 0;
            for (int y = 0; y < b.Height; y += 4)
                for (int x = 0; x < b.Width; x += 4) { Color c = b.GetPixel(x, y); s += 0.299 * c.R + 0.587 * c.G + 0.114 * c.B; n++; }
            return n == 0 ? 0 : s / n;
        }

        private static void G59Copy(string png)
        {
            string copy = Path.Combine(Path.GetTempPath(), "G59_png");
            Directory.CreateDirectory(copy);
            try { File.Copy(png, Path.Combine(copy, Path.GetFileName(png)), true); } catch (IOException) { }
        }

        private static void G59Shot(EditorForm form, string name, bool darkOnly = false)
        {
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                if (darkOnly && theme == MyProject.UI.ThemeKind.Light) continue;
                MyProject.UI.UiTheme.SetTheme(theme);
                Application.DoEvents();
                Pump(() => false, 500);
                string tn = theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light";
                string png = Path.Combine(_dir, "screen_g59_" + (name.Length > 0 ? name + "_" : "") + tn + ".png");
                string how;
                try { how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents); }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    // özel masaüstünde ekrandan okuma yok: formun kendi çizimi kaydedilir
                    using (var bmp = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(png, ImageFormat.Png);
                    }
                    how = "DrawToBitmap (ekran görüntüsü alınamadı: " + ex.Message + ")";
                }
                Console.WriteLine("   PNG: " + png + " — " + how);
                Check("ekran görüntüsü g59 " + name + " " + tn + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
                G59Copy(png);
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Application.DoEvents();
        }

        /// <summary>8 üreticinin varsayılan ayarlarıyla 4×2 tablo (Türkçe adlarıyla): gözle denetim görüntüsü.</summary>
        private static void G59Sheet()
        {
            const int W = 480, H = 270, Gap = 12, Caption = 30;
            var codes = GeneratorLibrary.Codes.ToList();
            string png = Path.Combine(_dir, "g59_generators_sheet.png");
            var frames = new List<byte[]>();
            using (var sheet = new Bitmap(Gap + 4 * (W + Gap), Gap + 2 * (H + Caption + Gap), PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(sheet))
            {
                g.Clear(MyProject.UI.UiTheme.Background);
                for (int i = 0; i < codes.Count && i < 8; i++)
                {
                    ProjectDocument doc;
                    var errors = new List<EngineError>();
                    if (!ProjectDocument.TryCreateVideoless(null, W, H, "30", 4000, out doc, errors)) throw new InvalidOperationException(string.Join("; ", errors));
                    var s = new EditorSession(doc, Effects, null, 1);
                    CommandResult r = s.Execute("addGenerator", new JObject { ["generator"] = codes[i], ["durationMs"] = 4000, ["seed"] = 1 });
                    if (!r.Ok) throw new InvalidOperationException(string.Join("; ", r.Errors));
                    var buf = new byte[W * H * 4];
                    using (var c = new Compositor(Effects))
                    {
                        c.Prepare(s.Snapshot(), W, H);
                        c.RenderFrame(buf, 30);
                    }
                    frames.Add(buf);
                    int x = Gap + (i % 4) * (W + Gap), y = Gap + (i / 4) * (H + Caption + Gap);
                    GCHandle pin = GCHandle.Alloc(buf, GCHandleType.Pinned);
                    try
                    {
                        using (var frame = new Bitmap(W, H, W * 4, PixelFormat.Format32bppPArgb, pin.AddrOfPinnedObject()))
                            g.DrawImage(frame, new Rectangle(x, y, W, H));
                    }
                    finally { pin.Free(); }
                    string name = GeneratorLibrary.Resolve(Effects, codes[i]).Meta.Name;
                    TextRenderer.DrawText(g, name, MyProject.UI.UiTheme.BodyFont, new Rectangle(x, y + H, W, Caption), MyProject.UI.UiTheme.Text,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                sheet.Save(png, ImageFormat.Png);
            }
            G59Copy(png);
            Console.WriteLine("   PNG: " + png);
            Check("g59_generators_sheet.png: 8 üretici (4×2) Türkçe adlarıyla yazıldı", File.Exists(png) && frames.Count == 8 && new FileInfo(png).Length > 20000);
            Check("tablodaki 8 kare birbirinden farklı", frames.Select(f => Convert.ToBase64String(System.Security.Cryptography.SHA256.Create().ComputeHash(f))).Distinct().Count() == 8);
        }

        // ---------------------------------------------------------------- Kilitli ekran: aynı testler özel masaüstündeki çocuk süreçte

        private const string G59ChildArg = "--g59-child";

        [StructLayout(LayoutKind.Sequential)] private struct G59LastInput { public uint Size; public uint Time; }
        [DllImport("user32.dll", EntryPoint = "GetLastInputInfo")] private static extern bool G59GetLastInputInfo(ref G59LastInput info);

        /// <summary>Fare/klavyeye en az 60 sn'dir dokunulmadı mı.</summary>
        private static bool G59UserIdle()
        {
            var info = new G59LastInput { Size = 8 };
            return G59GetLastInputInfo(ref info) && unchecked((uint)Environment.TickCount - info.Time) >= 60000;
        }

        /// <summary>Bu masaüstünde gerçek tık mümkün mü (WindowFromPoint kendi düğmemizi veriyor mu)? Kilit ekranında ya da üstte başka pencere varken hayır.</summary>
        private static bool G59RealClicksPossible()
        {
            using (var probe = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true, ClientSize = new Size(200, 100) })
            {
                var button = new Button { Dock = DockStyle.Fill };
                probe.Controls.Add(button);
                probe.Show();
                ForceForeground(probe);
                Pump(() => false, 150);
                return G59WindowFromPoint(button.PointToScreen(new Point(button.Width / 2, button.Height / 2))) == button.Handle;
            }
        }

        private static void RunG59Tests(Media m)
        {
            Section("G59) Üretici katman: 'Üretici ▾' → menü → klip, tür değiştirme, 'Üretici ayarları →', videosuz proje (gerçek fare mesajları)");
            // kullanıcı bilgisayar başındayken pencereleri araya girip tıkları bozmasın: gerçek masaüstü yalnız boş (≥ 60 sn girişsiz) ve tıklanabilirken
            if (G59UserIdle() && G59RealClicksPossible()) { G59Body(m); return; }

            Console.WriteLine("   BİLGİ: masaüstü kullanımda, kilitli ya da üstte başka pencere: testler ÖZEL bir masaüstündeki çocuk süreçte koşuyor (BM boş ve kilitsiz makinede koşsun).");
            string outFile = Path.Combine(_dir, "g59_child.txt");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string args = G59ChildArg + " \"" + outFile + "\" \"" + m.Path + "\" " + m.Fps + " " + m.Width.ToString(inv) + " " + m.Height.ToString(inv) + " " + m.DurationMs.ToString(inv)
                + " \"" + MediaImporter.CacheDirectory + "\"";
            string error;
            int code = PrivateDesktop.Run(System.Reflection.Assembly.GetExecutingAssembly().Location, args, 240000, out error);
            if (code == int.MinValue) { Console.WriteLine("   BİLGİ: özel masaüstü kurulamadı (" + error + "); G59 tık testleri atlandı, BM kilitsiz koşsun."); return; }
            bool finished = false;
            if (File.Exists(outFile))
                foreach (string line in File.ReadAllLines(outFile, Encoding.UTF8))
                {
                    if (line == "G59-BİTTİ") { finished = true; continue; }
                    Console.WriteLine(line);
                    if (line.StartsWith("  GEÇTİ", StringComparison.Ordinal)) _passed++;
                    else if (line.StartsWith("  KALDI", StringComparison.Ordinal)) _failed++;
                }
            Check("özel masaüstündeki G59 çocuk süreci sonuna kadar koştu (çıkış " + code + (error != null ? ", " + error : "") + ")", finished && code == 0);
        }

        private static int RunG59Child(string[] args)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            using (var writer = new StreamWriter(args[1], false, new UTF8Encoding(false)) { AutoFlush = true })
            {
                Console.SetOut(writer);
                _dir = Path.GetDirectoryName(args[1]);
                MediaImporter.CacheDirectory = args[7];
                MyProject.UI.Settings.UserSettings.PathOverride = Path.Combine(_dir, "settings_g59.json");
                ShortcutMap.SettingsPathOverride = Path.Combine(_dir, "shortcuts_g59.json");
                MyProject.UI.Editor.Project.ProjectController.AutosaveDirectoryOverride = Path.Combine(_dir, "autosave_g59");
                PreviewPlayer.DefaultAudioOutput = NewFakeOutput;
                EditorForm.PreviewBackend = RenderBackend.Cpu;
                MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
                var media = new Media
                {
                    Path = args[2], Fps = FrameRate.Parse(args[3]), Width = int.Parse(args[4], inv), Height = int.Parse(args[5], inv), DurationMs = long.Parse(args[6], inv)
                };
                int exit = 1;
                using (var host = new Form { Opacity = 0, ShowInTaskbar = false })
                {
                    host.Shown += (s, e) => host.BeginInvoke(new Action(() =>
                    {
                        try { G59Body(media); exit = 0; writer.WriteLine("G59-BİTTİ"); }
                        catch (Exception ex) { Check("G59 çocuk süreci beklenmeyen hata: " + ex, false); }
                        host.Close();
                    }));
                    Application.Run(host);
                }
                return exit;
            }
        }

        private static void G59Body(Media m)
        {
            G59Sheet();

            var form = new TestEditorForm(Effects)
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(10, 10),
                TopMost = true
            };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Pump(() => false, 300);
            Task open = form.OpenVideoAsync(m.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 300);

            EditorSession s = form.Session;
            LayerInspector li = form.LayerInspector;
            ItemInspector ii = form.Inspector;
            EditStripButton gb = form.GeneratorButton;
            form.Transport.CloseVolumePopup();

            Check("'Üretici ▾' düğmesi araç satırında, Medya/Yazı'nın sağında, etkin; ipucu tam metin",
                gb.Visible && gb.Enabled && gb.Parent == form.AddTextButton.Parent && gb.Left > form.AddTextButton.Left
                && EditorForm.GeneratorTip == "Üretici: video gerekmeyen, formülle çizilen katman (gradyan, desen, gürültü, lens parlaması…)");
            var five = new[] { form.SplitButton, form.DeleteButton, form.KeyframeButton, form.AddMediaButton, form.AddTextButton };
            Console.WriteLine("   BİLGİ: 1280×800'de düğme metinleri: " + string.Join(", ", five.Concat(new[] { gb }).Select(b => "'" + b.Text + "' w" + b.Width))
                + "; yuva " + form.Transport.ToolSlot.Width + ", satır " + form.Transport.Width);
            Check("eski beş düğmenin metni 1280×800'de hâlâ görünür (G43-c kuralı bozulmadı)", five.All(b => b.Text.Length > 0));
            var row = new Control[] { form.Transport.PlayButton, form.Transport.ForwardButton, form.AddTextButton, gb, form.AudioButton, form.Transport.MuteButton, form.Transport.FullscreenButton };
            var rects = row.Select(c => c.RectangleToScreen(c.ClientRectangle)).ToList();
            Rectangle tr = form.Transport.RectangleToScreen(form.Transport.ClientRectangle);
            Check("Üretici düğmesi komşularıyla çakışmaz ve satırın içinde", rects.All(r => tr.Contains(r))
                && Enumerable.Range(0, rects.Count).All(a => Enumerable.Range(a + 1, rects.Count - a - 1).All(b => !rects[a].IntersectsWith(rects[b]))));
            form.ClientSize = new Size(1600, 900);
            Pump(() => false, 400);
            Check("geniş pencerede (1600) düğme YAZILI: 'Üretici ▾' (şimdi '" + gb.Text + "')", gb.Text == "Üretici ▾");

            // ---------------------------------------------------------------- 1) Menü → Gradyan: klip + TEK geri alma adımı
            form.Player.Seek(30);
            Pump(() => form.Preview.ShownFrame == 30, 5000);
            Pump(() => false, 300);
            Bitmap videoShot = G59PreviewShot(form);
            long playhead = form.Transport.PlayheadMs;
            string jsonBefore = s.Document.ToJson();
            int hist = s.History.Count;
            long rev = s.Revision;
            MessageClick(gb);
            bool opened = Pump(() => form.GeneratorMenu.Visible, 3000);
            if (!opened)
            {
                Point at = gb.PointToScreen(new Point(gb.Width / 2, gb.Height / 2));
                IntPtr hit = G59WindowFromPoint(at);
                Control hc = Control.FromHandle(hit);
                Console.WriteLine("   BİLGİ: 'Üretici ▾' tıkı menü açmadı (ekran kilitli olabilir); BM kilitsiz koşsun. nokta " + at + ", altındaki: " + (hc == null ? hit.ToString() : hc.GetType().Name + " " + hc.AccessibleName)
                    + ", ön planda " + (GetForegroundWindow() == form.Handle) + ", düğme " + gb.Width + "x" + gb.Height + " enabled " + gb.Enabled + " menü öğesi " + form.GeneratorMenu.Items.Count);
            }
            string[] names = form.GeneratorMenu.Items.Cast<ToolStripItem>().Select(i => i.Text).ToArray();
            string[] expected = GeneratorLibrary.Codes.Select(c => GeneratorLibrary.Resolve(Effects, c).Meta.Name).ToArray();
            Check("tık → menü açıldı: 8 üretici, Türkçe adlarla (" + string.Join(", ", names) + ")", opened && names.Length == 8 && names.SequenceEqual(expected) && names[0] == "Gradyan");
            if (!opened) { form.Close(); Application.DoEvents(); return; }
            G59ClickMenuItem(form.GeneratorMenu, "Gradyan");
            Func<ClipItem> gen = () => s.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.Generator != null);
            bool added = Pump(() => gen() != null, 10000);
            Check("menüde 'Gradyan' tıkı → üretici klip eklendi", added);
            if (!added) { form.Close(); Application.DoEvents(); return; }
            string clipId = gen().Id, fxId = gen().Generator.Id;
            Pump(() => li.Visible && li.ItemId == clipId, 3000);
            Check("klip oynatma kafasında (" + playhead + " ms), 5 sn, üretici gradient: " + gen().StartMs + "/" + gen().DurationMs, gen().StartMs == playhead && gen().DurationMs == 5000 && gen().Generator.Effect == "gradient");
            Check("TEK geri alma adımı (history +1, revision +1)", s.History.Count == hist + 1 && s.Revision == rev + 1, (s.History.Count - hist) + "/" + (s.Revision - rev));
            Check("eklenen klip seçili; durum çubuğu: 'Gradyan eklendi: sağdaki denetçiden ayarlayın.'", form.Timeline.SelectedIds.Count == 1 && form.Timeline.SelectedIds[0] == clipId && form.StatusText == "Gradyan eklendi: sağdaki denetçiden ayarlayın.", form.StatusText);
            Check("katman denetçisi 'Üretici' kartıyla açıldı; arka plan kartı yok", li.Visible && li.ItemId == clipId && li.GeneratorSectionShown && !li.BackgroundSectionShown && li.TitleText.Contains("Üretici") && li.VisibleSectionTitles[0] == "Üretici", li.TitleText + " | " + string.Join(",", li.VisibleSectionTitles));
            Check("ses/hız bölümü gizli; temel (dönüşüm) ve maske bölümleri duruyor", !li.VisibleSectionTitles.Any(t => t.Contains("Hız") || t.Contains("ses")) && li.VisibleSectionTitles.Any(t => t.Contains("Maske")), string.Join(",", li.VisibleSectionTitles));
            Check("zaman çizgisi adı 'Gradyan' ve küçük kare hazır", form.Timeline.GeneratorClipLabel(clipId) == "Gradyan" && Pump(() => { form.Timeline.Refresh(); return form.Timeline.GeneratorThumbnailReady(clipId); }, 15000));
            Pump(() => false, 600);
            Bitmap gradShot = G59PreviewShot(form);
            Check("önizleme gradyanı gösteriyor (videodan farklı: %" + (G59Changed(videoShot, gradShot) * 100).ToString("0") + ")", G59Changed(videoShot, gradShot) > 0.5);

            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => gen() == null, 3000);
            Check("Ctrl+Z → klip tamamen gitti; belge eklemeden öncekiyle bayt bayt aynı", gen() == null && s.Document.ToJson() == jsonBefore);
            s.Redo();
            Pump(() => gen() != null, 3000);
            form.Timeline.SelectById(clipId);
            Pump(() => li.Visible && li.ItemId == clipId && li.GeneratorSectionShown, 3000);
            Check("yinele → aynı klip ve üretici kimliği geri", gen() != null && gen().Id == clipId && gen().Generator.Id == fxId);
            // bileşik → basit önizlemeye dönüşte oynatıcı kare 0'a atlıyor (eski davranış): üretici klibin içine geri sar
            form.Player.Seek(45);
            Pump(() => form.Preview.ShownFrame == 45, 5000);

            // ---------------------------------------------------------------- 2) Tür kutusu: Desen
            hist = s.History.Count;
            MessageClick(li.GeneratorBox);
            ToolStripDropDown list = null;
            Pump(() => (list = G59OpenMenu()) != null, 3000);
            Check("tür kutusu tıkı → liste açıldı (8 tür)", list != null && list.Items.Count == 8);
            bool clicked = G59ClickMenuItem(list, "Desen");
            Pump(() => gen().Generator.Effect == "pattern", 5000);
            Pump(() => false, 300);
            Check("listede 'Desen' tıkı → setGenerator: klip ve üretici kimliği aynı, tür pattern, TEK geri alma adımı",
                clicked && gen().Id == clipId && gen().Generator.Id == fxId && gen().Generator.Effect == "pattern" && s.History.Count == hist + 1 && li.GeneratorBox.SelectedIndex == GeneratorLibrary.Codes.ToList().IndexOf("pattern"),
                gen().Generator.Effect + " " + (s.History.Count - hist));
            Check("zaman çizgisi adı 'Desen' oldu", form.Timeline.GeneratorClipLabel(clipId) == "Desen");
            Pump(() => false, 600);
            Bitmap patShot = G59PreviewShot(form);
            Check("önizleme desene döndü (%" + (G59Changed(gradShot, patShot) * 100).ToString("0") + " piksel değişti)", G59Changed(gradShot, patShot) > 0.2);
            li.ScrollHost.AutoScrollPosition = Point.Empty;
            G59Shot(form, "layer", true);

            // ---------------------------------------------------------------- 3) Üretici ayarları → parametre → klip ayarlarına dön
            Check("bilerek-boz: ayarlar açılmadan '← Klip ayarlarına dön' görünmez", !form.GeneratorBackShown);
            MessageClick(li.GeneratorSettingsButton);
            bool shown = Pump(() => ii.Visible && ii.ItemId == fxId, 3000);
            Pump(() => false, 300);
            Check("'Üretici ayarları →' gerçek tık → ItemInspector üretici öğesini gösteriyor; geri düğmesi görünür",
                shown && !li.Visible && form.GeneratorBackShown && form.GeneratorBackButton.Visible && form.GeneratorBackButton.Text == "← Klip ayarlarına dön" && ii.TitleText.StartsWith(fxId), ii.TitleText);
            ScrubSlider scale = ii.ParamPanel.GetSlider("scale");
            Check("desenin parametreleri otomatik çizildi (scale kaydırıcısı)", scale != null);
            if (scale != null)
            {
                ii.ScrollToTop();
                Pump(() => false, 200);
                BringIntoView(ii.ScrollHost, scale);
                Pump(() => false, 300);
                Func<double> value = () => gen().Generator.Params["scale"] == null ? 120 : (double)gen().Generator.Params["scale"];
                double v0 = value();
                hist = s.History.Count;
                Bitmap beforeDrag = G59PreviewShot(form);
                int y = scale.Height / 2, x0 = scale.Width / 3;
                MouseMsg(scale, 0x0201, MK_LBUTTON_, x0, y);
                for (int k = 1; k <= 6; k++) { MouseMsg(scale, 0x0200, MK_LBUTTON_, x0 + k * scale.Width / 18, y); Pump(() => false, 30); }
                MouseMsg(scale, 0x0202, 0, x0 + scale.Width / 3, y);
                Pump(() => value() != v0, 3000);
                Pump(() => false, 700);
                Check("scale kaydırıcısı sürüklendi (" + v0 + " → " + value() + "), TEK geri alma adımı", value() > v0 && s.History.Count == hist + 1, value() + " / " + (s.History.Count - hist));
                Bitmap afterDrag = G59PreviewShot(form);
                Check("parametre değişince önizleme değişti (%" + (G59Changed(beforeDrag, afterDrag) * 100).ToString("0") + ")", G59Changed(beforeDrag, afterDrag) > 0.05);
                ii.ScrollToTop();
                G59Shot(form, "");
                beforeDrag.Dispose(); afterDrag.Dispose();
            }
            MessageClick(form.GeneratorBackButton);
            bool back = Pump(() => li.Visible && li.ItemId == clipId, 3000);
            Check("'← Klip ayarlarına dön' → katman denetçisi geri (klip hâlâ seçili), geri düğmesi gizli", back && !ii.Visible && !form.GeneratorBackShown && form.Timeline.SelectedIds.Contains(clipId));
            string other = s.Document.Tracks.SelectMany(t => t.Clips).First(c => c.Generator == null).Id;
            form.Timeline.SelectById(other);
            Pump(() => li.ItemId == other, 2000);
            Check("bilerek-boz: video klibinde 'Üretici' kartı YOK", li.Visible && !li.GeneratorSectionShown && !li.VisibleSectionTitles.Contains("Üretici"));
            videoShot.Dispose(); gradShot.Dispose(); patShot.Dispose();
            form.Close();
            Application.DoEvents();

            // ---------------------------------------------------------------- 4) Videosuz proje
            ProjectDocument empty;
            var errs = new List<EngineError>();
            Check("videosuz 9:16 proje kuruldu", ProjectDocument.TryCreateVideoless(null, 720, 1280, "30", 6000, out empty, errs));
            string path = Path.Combine(_dir, "g59_videosuz.vfxproj");
            File.WriteAllText(path, empty.ToJson(), new UTF8Encoding(false));
            var f2 = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(f2);
            f2.Show();
            f2.ClientSize = new Size(1600, 900);
            ForceForeground(f2);
            Pump(() => false, 300);
            Task<bool> load = f2.Project.OpenPathAsync(path);
            Pump(() => load.IsCompleted, 30000);
            Pump(() => false, 400);
            Check("videosuz projede 'Üretici ▾' görünür ve ETKİN", load.IsCompleted && load.Result && f2.Session.Document.Media == null && f2.GeneratorButton.Visible && f2.GeneratorButton.Enabled);
            MessageClick(f2.GeneratorButton);
            Pump(() => f2.GeneratorMenu.Visible, 3000);
            G59ClickMenuItem(f2.GeneratorMenu, "Plazma");
            Func<ClipItem> g2 = () => f2.Session.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.Generator != null);
            bool ok2 = Pump(() => g2() != null, 10000);
            Check("videosuz projede menüden 'Plazma' → klip eklendi (iz yoksa açıldı)", ok2 && g2().Generator.Effect == "plasma");
            Pump(() => f2.Preview.ImageRect.Width > 10 && f2.Preview.ShownFrame >= 0, 10000);
            Pump(() => false, 800);
            if (ok2)
            {
                using (Bitmap shot = G59PreviewShot(f2))
                    Check("videosuz projede önizleme siyah değil (parlaklık " + G59Luma(shot).ToString("0") + ")", G59Luma(shot) > 30);
                f2.Player.Seek(60);
                Pump(() => f2.Preview.ShownFrame == 60, 5000);
                Check("oynatma kafası ileri gidebiliyor (kare 60)", f2.Preview.ShownFrame == 60, f2.Preview.ShownFrame + "");
                G59Shot(f2, "videoless", true);
            }
            f2.Close();
            Application.DoEvents();
            RunG59bTests(m);   // G59-b: düzeltme turu (G59bTests.cs)
        }
    }
}
