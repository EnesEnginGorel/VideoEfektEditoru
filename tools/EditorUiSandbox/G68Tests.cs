using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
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
    /// G68 klip zamanı arayüzü, GERÇEK fare yoluyla (WM_ mesajları): katman denetçisinde "Hız rampası ▾" menüsü, "Rampayı kaldır", "Kareyi dondur",
    /// "Ters oynat"; zaman çizgisi sağ tık menüsü; ters kopya şeridi (İptal / Yeniden dene); kopyala-yapıştır, çoğalt ve ters klipte kenar kırpma.
    /// Ekran görüntüleri koyu + açık: screen_g68_*.png (%TEMP%\G68_png'ye de kopyalanır). Kilitli ekranda tık testleri BİLGİ ile atlanır (BM kilitsiz koşar).
    /// </summary>
    internal static partial class Program
    {
        private static void G68Png(string name, Action<string> save)
        {
            string png = Path.Combine(_dir, "screen_g68_" + name + ".png");
            save(png);
            string copy = Path.Combine(Path.GetTempPath(), "G68_png");
            Directory.CreateDirectory(copy);
            try { File.Copy(png, Path.Combine(copy, Path.GetFileName(png)), true); } catch (IOException) { }
            Check("ekran görüntüsü " + Path.GetFileName(png) + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 1500);
        }

        private static void G68Shots(EditorForm form, string name)
        {
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Pump(() => false, 400);
                G68Png(name + (theme == MyProject.UI.ThemeKind.Dark ? "_dark" : "_light"), png =>
                {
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
                });
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Application.DoEvents();
        }

        private static void G68MenuShot(ContextMenuStrip menu, string name)
        {
            G68Png(name, png =>
            {
                using (var bmp = new Bitmap(menu.Width, menu.Height, PixelFormat.Format32bppArgb))
                {
                    menu.DrawToBitmap(bmp, new Rectangle(0, 0, menu.Width, menu.Height));
                    bmp.Save(png, ImageFormat.Png);
                }
            });
        }

        /// <summary>Açık menünün maddesine gerçek fare mesajlarıyla tıklar.</summary>
        private static bool G68ClickItem(ContextMenuStrip menu, string startsWith)
        {
            ToolStripItem item = menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Text.StartsWith(startsWith, StringComparison.Ordinal));
            if (item == null) return false;
            Rectangle r = item.Bounds;
            int x = r.Left + r.Width / 2, y = r.Top + r.Height / 2;
            MouseMsg(menu, 0x0200, 0, x, y);
            MouseMsg(menu, 0x0201, MK_LBUTTON_, x, y);
            MouseMsg(menu, 0x0202, 0, x, y);
            Application.DoEvents();
            if (menu.Visible) menu.Close();
            return true;
        }

        /// <summary>Zaman çizgisindeki klibin çubuğuna gerçek sağ tık → açılan menü (açılmazsa null).</summary>
        private static ContextMenuStrip G68RightClick(EditorForm form, string clipId)
        {
            TimelineView tl = form.Timeline;
            Rectangle bar = tl.GetItemBounds(clipId);
            int x = bar.Left + Math.Min(bar.Width / 2, 60), y = bar.Top + bar.Height / 2;
            MouseMsg(tl, WM_RBUTTONDOWN_, 0x0002, x, y);
            MouseMsg(tl, WM_RBUTTONUP_, 0, x, y);
            Pump(() => tl.OpenMenu != null && tl.OpenMenu.Visible, 1500);
            return tl.OpenMenu;
        }

        private static void G68Seek(EditorForm form, long ms)
        {
            form.Player.Seek((int)(ms * 30 / 1000));
            Pump(() => Math.Abs(form.Transport.PlayheadMs - ms) <= 1, 3000);
            Pump(() => false, 200);
        }

        /// <summary>Denetçideki bir kontrolü görünür yapıp gerçek tıklar.</summary>
        private static void G68Click(LayerInspector li, Control c)
        {
            BringIntoView(li.ScrollHost, c);
            Pump(() => false, 80);
            MessageClick(c);
            Application.DoEvents();
        }

        private const string G68ChildArg = "--g68-child";

        private static void RunG68Tests(Media m)
        {
            Section("G68) klip zamanı: hız rampası, kare dondurma, ters oynatma (gerçek fare mesajları)");
            // G59 ile aynı kural: gerçek masaüstü yalnız boşta ve tıklanabilirken; değilse (kilitli ekran) aynı testler ÖZEL masaüstündeki çocuk süreçte
            if (G59UserIdle() && G59RealClicksPossible()) { G68Body(m); return; }

            Console.WriteLine("   BİLGİ: masaüstü kullanımda, kilitli ya da üstte başka pencere: G68 testleri ÖZEL bir masaüstündeki çocuk süreçte koşuyor (BM boş ve kilitsiz makinede de koşsun).");
            string outFile = Path.Combine(_dir, "g68_child.txt");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string args = G68ChildArg + " \"" + outFile + "\" \"" + m.Path + "\" " + m.Fps + " " + m.Width.ToString(inv) + " " + m.Height.ToString(inv) + " " + m.DurationMs.ToString(inv)
                + " \"" + MediaImporter.CacheDirectory + "\"";
            string error;
            int code = PrivateDesktop.Run(System.Reflection.Assembly.GetExecutingAssembly().Location, args, 360000, out error);
            if (code == int.MinValue) { Console.WriteLine("   BİLGİ: özel masaüstü kurulamadı (" + error + "); G68 tık testleri atlandı, BM kilitsiz koşsun."); return; }
            bool finished = false;
            if (File.Exists(outFile))
                foreach (string line in File.ReadAllLines(outFile, System.Text.Encoding.UTF8))
                {
                    if (line == "G68-BİTTİ") { finished = true; continue; }
                    Console.WriteLine(line);
                    if (line.StartsWith("  GEÇTİ", StringComparison.Ordinal)) _passed++;
                    else if (line.StartsWith("  KALDI", StringComparison.Ordinal)) _failed++;
                }
            Check("özel masaüstündeki G68 çocuk süreci sonuna kadar koştu (çıkış " + code + (error != null ? ", " + error : "") + ")", finished && code == 0);
        }

        private static int RunG68Child(string[] args)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            using (var writer = new StreamWriter(args[1], false, new System.Text.UTF8Encoding(false)) { AutoFlush = true })
            {
                Console.SetOut(writer);
                _dir = Path.GetDirectoryName(args[1]);
                MediaImporter.CacheDirectory = args[7];
                MyProject.UI.Settings.UserSettings.PathOverride = Path.Combine(_dir, "settings_g68.json");
                ShortcutMap.SettingsPathOverride = Path.Combine(_dir, "shortcuts_g68.json");
                MyProject.UI.Editor.Project.ProjectController.AutosaveDirectoryOverride = Path.Combine(_dir, "autosave_g68");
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
                        try { G68Body(media); exit = 0; writer.WriteLine("G68-BİTTİ"); }
                        catch (Exception ex) { Check("G68 çocuk süreci beklenmeyen hata: " + ex, false); }
                        host.Close();
                    }));
                    Application.Run(host);
                }
                return exit;
            }
        }

        private static void G68Body(Media m)
        {
            var form = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1400, 860);
            ForceForeground(form);
            Pump(() => false, 300);
            Task open = form.OpenVideoAsync(m.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 400);

            EditorSession s = form.Session;
            LayerInspector li = form.LayerInspector;
            TimelineView tl = form.Timeline;
            string first = s.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            Func<string, ClipItem> clip = id => s.Document.FindClip(id);
            Func<List<ClipItem>> clips = () => s.Document.Tracks.SelectMany(t => t.Clips).OrderBy(c => c.StartMs).ToList();

            tl.SelectById(first);
            Pump(() => li.Visible && li.ItemId == first, 2000);
            Check("klip seçilince 'Hız ve ses' bölümünde YAZILI düğmeler: 'Hız rampası ▾', 'Rampayı kaldır' (pasif), 'Kareyi dondur'; 'Ters oynat' anahtarı kapalı; süre 1000 ms",
                li.Visible && li.RampButton.Text == "Hız rampası ▾" && li.RampRemoveButton.Text == "Rampayı kaldır" && !li.RampRemoveButton.Enabled
                && li.FreezeButton.Text == "Kareyi dondur" && !li.ReverseSwitch.Checked && li.FreezeMsBox.Value == 1000 && li.RampInfoText.Contains("rampa yok"));
            Check("eski bölüm listesi değişmedi", li.VisibleSectionTitles.SequenceEqual(new[] { "Temel", "Hız ve ses", "Maske", "Animasyon" }));

            // ---------------------------------------------------------------- 1) Hız rampası ▾
            string original = s.Document.ToJson();
            long rev = s.Revision;
            G68Click(li, li.RampButton);
            Pump(() => li.OpenRampMenu != null && li.OpenRampMenu.Visible, 1500);
            ContextMenuStrip ramps = li.OpenRampMenu;
            bool real = ramps != null && ramps.Visible;
            if (!real) Console.WriteLine("   BİLGİ: rampa menüsü gerçek tıkla açılmadı (ekran kilitli olabilir); BM kilitsiz koşsun.");
            Check("'Hız rampası ▾' gerçek tık → menü açıldı: 6 rampa, her birinde eğri resmi ve Türkçe ad",
                real && ramps.Items.Count == 6 && ramps.Items.Cast<ToolStripItem>().All(i => i.Image != null) && ramps.Items[0].Text.StartsWith("Yavaşla → hızlan") && ramps.Items.Cast<ToolStripItem>().Any(i => i.Text.StartsWith("Kahraman")));
            if (real)
            {
                G68MenuShot(ramps, "rampmenu_dark");
                G68ClickItem(ramps, "Yavaşla → hızlan");
            }
            else li.ApplyRamp("slowFast");
            Pump(() => clip(first).Animations.ContainsKey("speed"), 2000);
            Pump(() => false, 300);
            long len = Timeline.ClipLengthMs(clip(first));
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Light);   // açık temada aynı menünün görüntüsü
            Pump(() => false, 200);
            using (ContextMenuStrip lightMenu = li.BuildRampMenu())
            {
                lightMenu.Show(form, new Point(40, 40));
                Pump(() => false, 200);
                G68MenuShot(lightMenu, "rampmenu_light");
                lightMenu.Close();
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 200);
            Check("menüden 'Yavaşla → hızlan' → klibin hız anahtarları, süre " + len + " ms (uzadı), TEK geri al adımı",
                clip(first).Animations.ContainsKey("speed") && len > m.DurationMs * 1.4 && s.Revision == rev + 1);
            Check("durum satırı rampayı ve ses uyarısını söyler; 'Rampayı kaldır' etkin; satır 0,25× gösterir",
                form.StatusText.Contains("Yavaşla → hızlan") && form.StatusText.Contains("ses") && li.RampRemoveButton.Enabled && li.RampInfoText.Contains("0,25×"));
            tl.FitToProject();
            Pump(() => false, 200);
            Rectangle bar = tl.GetItemBounds(first);
            PointF[] curve = tl.SpeedCurveOf(first);
            Check("zaman çizgisi: çubuk yeni süre kadar (" + bar.Width + " px ≈ " + Inv(len * tl.PixelsPerSecond / 1000) + ") ve üstünde hız eğrisi; ortada en alçak (yavaş)",
                Math.Abs(bar.Width - len * tl.PixelsPerSecond / 1000) <= 2 && curve != null && curve.Length > 10
                && curve[curve.Length / 2].Y > curve[0].Y + 3 && curve.Max(p => p.Y) <= bar.Bottom && curve.Min(p => p.Y) >= bar.Top);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => !clip(first).Animations.ContainsKey("speed"), 2000);
            Check("Ctrl+Z → belge rampadan öncekiyle BAYT BAYT aynı", s.Document.ToJson() == original);
            Check("bilerek-boz: rampasız klipte eğri çizilmez", tl.SpeedCurveOf(first) == null);
            long originalLength = Timeline.ClipLengthMs(clip(first));
            s.Redo();
            Pump(() => li.RampRemoveButton.Enabled, 2000);
            long revRemove = s.Revision;
            G68Click(li, li.RampRemoveButton);
            Pump(() => !clip(first).Animations.ContainsKey("speed"), 2000);
            Check("'Rampayı kaldır' gerçek tık → anahtarlar silindi, süre eski hâline (" + Timeline.ClipLengthMs(clip(first)) + " = " + originalLength + "), tek adım",
                !clip(first).Animations.ContainsKey("speed") && Timeline.ClipLengthMs(clip(first)) == originalLength && s.Revision == revRemove + 1);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => s.Document.ToJson() == original, 2000);

            // Rampa aralığı + "Sağdakiler kaysın": kafadan sonrası
            tl.SelectById(first);
            Pump(() => li.ItemId == first, 2000);
            Check("'Rampa aralığı' kutusu (Tüm klip · Kafadan sonrası · Kafaya kadar) ve açık 'Sağdakiler kaysın' anahtarı",
                li.RampRangeBox.Items.Count == 3 && li.RampRangeBox.SelectedIndex == 0 && li.RampRippleSwitch.Checked);
            G68Seek(form, 2000);
            li.RampRangeBox.SelectedIndex = 1;
            long revRange = s.Revision;
            li.ApplyRamp("slowStop");
            Pump(() => clip(first).Animations.ContainsKey("speed"), 2000);
            Check("'Kafadan sonrası': ilk 2000 ms 1× kalır, sonrası yavaşlar (en yavaş 0,15×); tek adım",
                clip(first).Animations.ContainsKey("speed") && Math.Abs(Animatable.ValueAt(clip(first), "speed", 1000) - 1.0) < 1e-9
                && Math.Abs(clip(first).Animations["speed"].Min(k => k.V) - 0.15) < 1e-9 && s.Revision == revRange + 1 && form.StatusText.Contains("kafadan sonrası"));
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => s.Document.ToJson() == original, 2000);
            G68Seek(form, 0);
            revRange = s.Revision;
            li.ApplyRamp("slowStop");
            Pump(() => false, 150);
            Check("bilerek-boz: kafa klibin başındayken aralıklı rampa uygulanmaz, nedenini söyler", s.Revision == revRange && form.StatusText.Contains("içine getirin"));
            li.RampRangeBox.SelectedIndex = 0;

            // ---------------------------------------------------------------- 2) Kareyi dondur (denetçi)
            tl.SelectById(first);
            Pump(() => li.ItemId == first, 2000);
            G68Seek(form, 0);
            rev = s.Revision;
            G68Click(li, li.FreezeButton);
            Pump(() => false, 200);
            Check("bilerek-boz: kafa klibin başındayken 'Kareyi dondur' hiçbir şey değiştirmez, nedenini söyler", s.Revision == rev && form.StatusText.Contains("içine getirin"));
            G68Seek(form, 2000);
            li.FreezeMsBox.Value = 500;
            rev = s.Revision;
            G68Click(li, li.FreezeButton);
            Pump(() => clips().Count == 3, 2000);
            Pump(() => false, 300);
            ClipItem frozen = clips().FirstOrDefault(c => c.FreezeAtMs.HasValue);
            Check("'Kareyi dondur' gerçek tık → 3 klip; donmuş parça 2000'de, 500 ms, kaynak 2000; TEK adım (bulunan: "
                + (frozen == null ? "yok" : frozen.StartMs + " / " + frozen.DurationMs + " / " + frozen.FreezeAtMs) + ", adım " + (s.Revision - rev) + ")",
                frozen != null && frozen.StartMs == 2000 && frozen.DurationMs == 500 && frozen.FreezeAtMs == 2000 && s.Revision == rev + 1);
            if (frozen != null)
            {
                Check("zaman çizgisinde donmuş parça '❄ Donmuş' yazar; sağ parça 2500'de", tl.CaptionOf(frozen.Id) == "❄ Donmuş" && clips()[2].StartMs == 2500);
                tl.SelectById(frozen.Id);
                Pump(() => li.ItemId == frozen.Id, 2000);
                Pump(() => false, 200);
                Check("donmuş parça seçilince denetçi 'Donmuş kare'; hız bölümü gizli", li.TitleText.Contains("Donmuş kare") && !li.VisibleSectionTitles.Contains("Hız ve ses"));
            }

            // ---------------------------------------------------------------- 3) Ters oynat (denetçi) + hazırlık şeridi
            string right = clips()[2].Id;
            tl.SelectById(right);
            Pump(() => li.ItemId == right, 2000);
            rev = s.Revision;
            G68Click(li, li.ReverseSwitch);
            Pump(() => clip(right).Reverse, 2000);
            Check("'Ters oynat' gerçek tık → klip ters; TEK adım; başlık 'Klip (ters)'; çubukta ⟲",
                clip(right).Reverse && s.Revision == rev + 1 && li.ReverseSwitch.Checked && li.TitleText.Contains("(ters)") && tl.CaptionOf(right).StartsWith("⟲"));
            bool shown = tl.ReverseBar.State == ReverseProxyBar.BarState.Working || ReverseSources.Missing(s.Document).Count == 0;
            bool ready = Pump(() => ReverseSources.Missing(s.Document).Count == 0 && tl.ReverseBar.State == ReverseProxyBar.BarState.Idle, 60000);
            Check("ters kopya arka planda hazırlandı (şerit göründü, bitince kayboldu)", shown && ready && !tl.ReverseBar.Visible && form.StatusText.Length > 0);
            G68Seek(form, 3500);
            Pump(() => false, 600);
            G68Shots(form, "inspector");

            // ---------------------------------------------------------------- 4) Sağ tık menüsü
            ContextMenuStrip menu = G68RightClick(form, right);
            bool menuReal = menu != null && menu.Visible;
            if (!menuReal) Console.WriteLine("   BİLGİ: sağ tık menüsü açılmadı (ekran kilitli olabilir); BM kilitsiz koşsun.");
            ToolStripMenuItem rev1 = menuReal ? menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text.StartsWith("Ters oynat", StringComparison.Ordinal)) : null;
            Check("sağ tık menüsünde 'Kareyi dondur' ve işaretli 'Ters oynat ✓'", menuReal && rev1 != null && rev1.Checked && rev1.Text == "Ters oynat ✓" && menu.Items.OfType<ToolStripMenuItem>().Any(i => i.Text == "Kareyi dondur" && i.Enabled));
            if (menuReal)
            {
                G68MenuShot(menu, "contextmenu_dark");
                rev = s.Revision;
                G68ClickItem(menu, "Ters oynat");
                Pump(() => !clip(right).Reverse, 2000);
                Check("menüden 'Ters oynat' (gerçek tık) → düz oynuyor; TEK adım", !clip(right).Reverse && s.Revision == rev + 1);
                menu = G68RightClick(form, right);
                G68ClickItem(menu, "Ters oynat");
                Pump(() => clip(right).Reverse, 2000);
                G68Seek(form, 3300);
                menu = G68RightClick(form, right);
                int before = clips().Count;
                G68ClickItem(menu, "Kareyi dondur");
                Pump(() => clips().Count == before + 2, 2000);
                Pump(() => false, 300);
                ClipItem second = clips().Where(c => c.FreezeAtMs.HasValue).OrderBy(c => c.StartMs).Last();
                Check("menüden 'Kareyi dondur' → kafada (3300) 1000 ms'lik ikinci donmuş parça; seçildi", clips().Count == before + 2 && second.StartMs == 3300 && second.DurationMs == 1000 && tl.SelectedIds.Contains(second.Id));
                ContextMenuStrip frozenMenu = G68RightClick(form, second.Id);
                Check("bilerek-boz: donmuş parçanın menüsünde 'Kareyi dondur' / 'Ters oynat' yok",
                    frozenMenu != null && !frozenMenu.Items.OfType<ToolStripMenuItem>().Any(i => i.Text == "Kareyi dondur" || i.Text.StartsWith("Ters oynat", StringComparison.Ordinal)));
                if (frozenMenu != null) frozenMenu.Close();
            }
            Pump(() => ReverseSources.Missing(s.Document).Count == 0 && tl.ReverseBar.State == ReverseProxyBar.BarState.Idle, 60000);

            // ---------------------------------------------------------------- 5) Çoğalt / kopyala-yapıştır yeni alanları taşır
            ClipItem frozenOne = clips().First(c => c.FreezeAtMs.HasValue);
            ClipItem reversedOne = clips().First(c => c.Reverse);
            long end = Timeline.ProjectDurationMs(s.Document);
            tl.SelectByIds(new[] { frozenOne.Id, reversedOne.Id });
            tl.CopySelection();
            G68Seek(form, Math.Min(end - 100, 1000));
            int count = clips().Count;
            Check("kopyala-yapıştır çalıştı", tl.PasteAtPlayhead() && clips().Count == count + 2);
            List<ClipItem> pasted = tl.SelectedIds.Select(id => clip(id)).Where(c => c != null).ToList();
            Check("yapıştırılan donmuş parça aynı kare ve süre; ters klip yine ters, aynı kaynak aralığı",
                pasted.Any(c => c.FreezeAtMs == frozenOne.FreezeAtMs && c.DurationMs == frozenOne.DurationMs)
                && pasted.Any(c => c.Reverse && c.InMs == reversedOne.InMs && c.OutMs == reversedOne.OutMs));
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => clips().Count == count, 2000);

            // Rampalı klip: çoğalt ve yapıştır rampayı aynen taşır (süre aynı)
            Execute(form, "applySpeedRamp", new JObject { ["id"] = first, ["ramp"] = "montage" });
            string ramped = SpeedText(clip(first));
            long rampedLen = Timeline.ClipLengthMs(clip(first));
            count = clips().Count;
            Check("rampalı klibi çoğalt: kopyada aynı hız anahtarları ve süre", tl.DuplicateItem(first) && clips().Count == count + 1
                && clips().Count(c => SpeedText(c) == ramped && Timeline.ClipLengthMs(c) == rampedLen) == 2);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => clips().Count == count, 2000);
            tl.SelectById(first);
            tl.CopySelection();
            Check("rampalı klibi yapıştır: kopyada aynı hız anahtarları ve süre", tl.PasteAtPlayhead() && clips().Count(c => SpeedText(c) == ramped && Timeline.ClipLengthMs(c) == rampedLen) == 2);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => clips().Count == count, 2000);

            // Ters + rampalı + donmuş: zaman çizgisi görüntüsü
            tl.SelectById(first);
            tl.FitToProject();
            G68Seek(form, 500);
            Pump(() => ReverseSources.Missing(s.Document).Count == 0 && tl.ReverseBar.State == ReverseProxyBar.BarState.Idle, 60000);
            Pump(() => false, 800);
            BringIntoView(li.ScrollHost, li.FreezeButton);
            G68Shots(form, "timeline");

            // ---------------------------------------------------------------- 6) Ters klipte kenar sürükleme
            ClipItem last = clips().Last(c => !c.IsImage);
            if (!last.Reverse) Execute(form, "setClip", new JObject { ["id"] = last.Id, ["reverse"] = true });
            tl.SelectById(last.Id);
            tl.PixelsPerSecond = 100;
            tl.ScrollMs = Math.Max(0, last.StartMs - 500);
            Pump(() => false, 200);
            long inBefore = clip(last.Id).InMs, outBefore = clip(last.Id).OutMs;
            Rectangle lb = tl.GetItemBounds(last.Id);
            int y = lb.Top + lb.Height / 2;
            tl.ModifierOverride = Keys.Alt;   // yapışma kapalı: belirlenimli
            G68Drag(tl, lb.Right - 2, y, lb.Right - 52, y);
            Check("ters klipte SAĞ kenarı 50 px sola sürükle: kaynağın BAŞI (inMs) ilerler, outMs aynı (in " + inBefore + "→" + clip(last.Id).InMs + ")",
                clip(last.Id).InMs > inBefore + 300 && clip(last.Id).OutMs == outBefore);
            lb = tl.GetItemBounds(last.Id);
            long startBefore = clip(last.Id).StartMs, endBefore = Timeline.ClipEndMs(clip(last.Id)), inNow = clip(last.Id).InMs;
            G68Drag(tl, lb.Left + 2, y, lb.Left + 52, y);
            Check("ters klipte SOL kenarı 50 px sağa sürükle: kaynağın SONU (outMs) geri gelir, sağ kenar yerinde (out " + outBefore + "→" + clip(last.Id).OutMs + ")",
                clip(last.Id).OutMs < outBefore - 300 && clip(last.Id).InMs == inNow && clip(last.Id).StartMs > startBefore && Math.Abs(Timeline.ClipEndMs(clip(last.Id)) - endBefore) <= 1);
            tl.ModifierOverride = null;

            form.Close();
            Application.DoEvents();
            G68CancelBar();
        }

        private static string SpeedText(ClipItem c)
        {
            List<Keyframe> keys;
            return c.Animations.TryGetValue("speed", out keys) ? string.Join(" ", keys.Select(k => k.TMs + ":" + Inv(k.V) + ":" + k.Ease)) : "";
        }

        private static void G68Drag(Control c, int x0, int y0, int x1, int y1)
        {
            MouseMsg(c, 0x0201, MK_LBUTTON_, x0, y0);
            for (int i = 1; i <= 5; i++) MouseMsg(c, 0x0200, MK_LBUTTON_, x0 + (x1 - x0) * i / 5, y0 + (y1 - y0) * i / 5);
            MouseMsg(c, 0x0202, 0, x1, y1);
            Pump(() => false, 250);
        }

        /// <summary>Hazırlık şeridi: "İptal" (gerçek fare) → yarım dosya yok, "Yeniden dene" → tamamlanır. Uzun (90 sn) video: iptal edilecek zaman olsun.</summary>
        private static void G68CancelBar()
        {
            Media longVideo = MakeMedia("g68_uzun", "testsrc2=size=1280x720:rate=30:duration=90", false);
            var form = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Task open = form.OpenVideoAsync(longVideo.Path);
            Pump(() => open.IsCompleted, 60000);
            Pump(() => false, 500);
            EditorSession s = form.Session;
            TimelineView tl = form.Timeline;
            string id = s.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            Execute(form, "setClip", new JObject { ["id"] = id, ["reverse"] = true });
            ReverseProxyBar bar = tl.ReverseBar;
            bool working = Pump(() => bar.State == ReverseProxyBar.BarState.Working && bar.Progress > 0, 20000);
            Check("uzun ters klipte hazırlık şeridi görünür: yazı, ilerleme > 0, düğme 'İptal'", working && bar.Visible && bar.StatusText.Contains("hazırlanıyor") && bar.Button.Text == "İptal");
            int ticks = 0;
            var timer = new System.Windows.Forms.Timer { Interval = 20 };
            timer.Tick += (a, b) => ticks++;
            timer.Start();
            Pump(() => false, 300);
            timer.Stop();
            Check("hazırlık sürerken arayüz donmuyor (300 ms'de " + ticks + " zamanlayıcı tıkı)", ticks >= 5);
            G68Shots(form, "progress");
            bool stillWorking = bar.State == ReverseProxyBar.BarState.Working;
            MessageClick(bar.Button);
            bool cancelled = Pump(() => bar.State == ReverseProxyBar.BarState.Cancelled, 10000);
            if (!cancelled && stillWorking) Console.WriteLine("   BİLGİ: İptal tıklaması işlemedi (ekran kilitli olabilir); BM kilitsiz koşsun.");
            ReverseSource source = ReverseSources.Describe(s.Document, s.Document.FindClip(id));
            Pump(() => false, 500);
            string[] left = Directory.GetFileSystemEntries(Path.GetDirectoryName(longVideo.Path)).Where(p => p.Contains(".parts_") || p.Contains(".part.")).ToArray();
            Check("'İptal' gerçek tık → şerit 'iptal' + 'Yeniden dene'; kopya yok, yarım dosya yok", stillWorking && cancelled && bar.Button.Text == "Yeniden dene" && !source.IsReady && left.Length == 0);
            Execute(form, "addMarker", new JObject { ["atMs"] = 1000 });   // başka bir belge değişikliği
            Pump(() => false, 300);
            Check("bilerek-boz: iptalden sonra belge değişince hazırlık kendiliğinden yeniden BAŞLAMAZ", bar.State == ReverseProxyBar.BarState.Cancelled);
            MessageClick(bar.Button);
            bool done = Pump(() => source.IsReady && bar.State == ReverseProxyBar.BarState.Idle, 120000);
            Check("'Yeniden dene' gerçek tık → kopya hazırlandı, şerit kayboldu", done && !bar.Visible);
            Execute(form, "setClip", new JObject { ["id"] = id, ["reverse"] = false });
            form.Close();
            Application.DoEvents();
        }
    }
}
