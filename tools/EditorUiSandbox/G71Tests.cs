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
using MyProject.Engine.Render;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Beats;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G71 klip / yazı / kamera denetçisi eşliği, GERÇEK fare ve tuş yoluyla (WM_ mesajları): A ses klibi, B kamera sarsıntısı, C yazı "Gelişmiş",
    /// D yazı ◆, E Ken Burns + eğri galerisi, F elmas eğri menüsü + Shift sürükleme, G "Darbe karesi…" penceresi.
    /// Her adımda belge (session.Document) denetlenir; görsel olanlarda kare Compositor ile çizilip karşılaştırılır; tek eylem = tek geri al.
    /// Ekran görüntüleri koyu + açık: screen_g71_*.png (%TEMP%\G71_png'ye de kopyalanır). Kilitli ekranda ÖZEL masaüstündeki çocuk süreçte koşar.
    /// </summary>
    internal static partial class Program
    {
        private const string G71Arg = "--g71";             // yalnız G71 (hızlı yineleme)
        private const string G71ChildArg = "--g71-child";

        private static int RunG71Entry(string[] args)
        {
            if (args[0] == G71ChildArg) return RunG71Child(args);
            Console.OutputEncoding = new UTF8Encoding(false);
            int exit = 1;
            using (var host = new Form { Opacity = 0, ShowInTaskbar = false })
            {
                host.Shown += (s, e) => host.BeginInvoke(new Action(() =>
                {
                    _dir = Path.Combine(Path.GetTempPath(), "EditorUiSandbox_g71");
                    if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
                    Directory.CreateDirectory(_dir);
                    G71Isolate();
                    try { RunG71Tests(MakeMedia("yatay", "testsrc2=size=1280x720:rate=30:duration=4", true)); }
                    catch (Exception ex) { Check("G71 beklenmeyen hata: " + ex, false); }
                    Console.WriteLine(_failed == 0 ? "TÜM KONTROLLER GEÇTİ (" + _passed + ")" : _failed + " KONTROL KALDI (" + _passed + " geçti)");
                    exit = _failed == 0 ? 0 : 1;
                    host.Close();
                }));
                Application.Run(host);
            }
            return exit;
        }

        /// <summary>Gerçek kullanıcı ayarlarına dokunma.</summary>
        private static void G71Isolate()
        {
            MediaImporter.CacheDirectory = Path.Combine(_dir, "cache");
            MyProject.UI.Settings.UserSettings.PathOverride = Path.Combine(_dir, "settings_g71.json");
            ShortcutMap.SettingsPathOverride = Path.Combine(_dir, "shortcuts_g71.json");
            MyProject.UI.Editor.Project.ProjectController.AutosaveDirectoryOverride = Path.Combine(_dir, "autosave_g71");
            PreviewPlayer.DefaultAudioOutput = NewFakeOutput;
            EditorForm.PreviewBackend = RenderBackend.Cpu;
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
        }

        private static void RunG71Tests(Media m)
        {
            Section("G71) klip / yazı / kamera denetçisi eşliği (gerçek fare mesajları)");
            if (G59UserIdle() && G59RealClicksPossible()) { G71Body(m); return; }

            Console.WriteLine("   BİLGİ: masaüstü kullanımda, kilitli ya da üstte başka pencere: G71 testleri ÖZEL bir masaüstündeki çocuk süreçte koşuyor (BM boş ve kilitsiz makinede de koşsun).");
            string outFile = Path.Combine(_dir, "g71_child.txt");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string args = G71ChildArg + " \"" + outFile + "\" \"" + m.Path + "\" " + m.Fps + " " + m.Width.ToString(inv) + " " + m.Height.ToString(inv) + " " + m.DurationMs.ToString(inv)
                + " \"" + MediaImporter.CacheDirectory + "\"";
            string error;
            int code = PrivateDesktop.Run(System.Reflection.Assembly.GetExecutingAssembly().Location, args, 360000, out error);
            if (code == int.MinValue) { Console.WriteLine("   BİLGİ: özel masaüstü kurulamadı (" + error + "); G71 tık testleri atlandı, BM kilitsiz koşsun."); return; }
            bool finished = false;
            if (File.Exists(outFile))
                foreach (string line in File.ReadAllLines(outFile, Encoding.UTF8))
                {
                    if (line == "G71-BİTTİ") { finished = true; continue; }
                    Console.WriteLine(line);
                    if (line.StartsWith("  GEÇTİ", StringComparison.Ordinal)) _passed++;
                    else if (line.StartsWith("  KALDI", StringComparison.Ordinal)) _failed++;
                }
            Check("özel masaüstündeki G71 çocuk süreci sonuna kadar koştu (çıkış " + code + (error != null ? ", " + error : "") + ")", finished && code == 0);
        }

        private static int RunG71Child(string[] args)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            using (var writer = new StreamWriter(args[1], false, new UTF8Encoding(false)) { AutoFlush = true })
            {
                Console.SetOut(writer);
                _dir = Path.GetDirectoryName(args[1]);
                G71Isolate();
                MediaImporter.CacheDirectory = args[7];
                var media = new Media
                {
                    Path = args[2], Fps = FrameRate.Parse(args[3]), Width = int.Parse(args[4], inv), Height = int.Parse(args[5], inv), DurationMs = long.Parse(args[6], inv)
                };
                int exit = 1;
                using (var host = new Form { Opacity = 0, ShowInTaskbar = false })
                {
                    host.Shown += (s, e) => host.BeginInvoke(new Action(() =>
                    {
                        try { G71Body(media); exit = 0; writer.WriteLine("G71-BİTTİ"); }
                        catch (Exception ex) { Check("G71 çocuk süreci beklenmeyen hata: " + ex, false); }
                        host.Close();
                    }));
                    Application.Run(host);
                }
                return exit;
            }
        }

        // ---------------------------------------------------------------- yardımcılar

        private static void G71Png(string name, Action<string> save)
        {
            string png = Path.Combine(_dir, "screen_g71_" + name + ".png");
            save(png);
            string copy = Path.Combine(Path.GetTempPath(), "G71_png");
            Directory.CreateDirectory(copy);
            try { File.Copy(png, Path.Combine(copy, Path.GetFileName(png)), true); } catch (IOException) { }
            Console.WriteLine("   PNG: " + Path.Combine(copy, Path.GetFileName(png)));
            Check("ekran görüntüsü " + Path.GetFileName(png) + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 1500);
        }

        private static void G71Capture(Form form, string png)
        {
            try { SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents); }
            catch (System.ComponentModel.Win32Exception)
            {
                // özel masaüstünde ekrandan okuma yok: formun kendi çizimi kaydedilir
                using (var bmp = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                    bmp.Save(png, ImageFormat.Png);
                }
            }
        }

        private static void G71Shots(Form form, string name, Action prepare = null)
        {
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Pump(() => false, 350);
                if (prepare != null) { prepare(); Pump(() => false, 150); }
                G71Png(name + (theme == MyProject.UI.ThemeKind.Dark ? "_dark" : "_light"), png => G71Capture(form, png));
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 150);
        }

        /// <summary>Açılan menünün iki temada resmi (menü kendi çizimiyle).</summary>
        private static void G71MenuShots(Func<ContextMenuStrip> build, Form form, string name)
        {
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Pump(() => false, 200);
                using (ContextMenuStrip menu = build())
                {
                    menu.Show(form, new Point(60, 60));
                    var curve = menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.HasDropDownItems);
                    Bitmap sub = null;
                    if (curve != null)
                    {
                        curve.ShowDropDown();
                        Pump(() => false, 200);
                        sub = new Bitmap(curve.DropDown.Width, curve.DropDown.Height);
                        curve.DropDown.DrawToBitmap(sub, new Rectangle(0, 0, sub.Width, sub.Height));
                    }
                    Pump(() => false, 100);
                    G71Png(name + (theme == MyProject.UI.ThemeKind.Dark ? "_dark" : "_light"), png =>
                    {
                        using (var main = new Bitmap(menu.Width, menu.Height))
                        {
                            menu.DrawToBitmap(main, new Rectangle(0, 0, main.Width, main.Height));
                            using (var all = new Bitmap(main.Width + (sub != null ? sub.Width + 8 : 0), Math.Max(main.Height, sub != null ? sub.Height : 0)))
                            using (Graphics g = Graphics.FromImage(all))
                            {
                                g.Clear(MyProject.UI.UiTheme.Background);
                                g.DrawImageUnscaled(main, 0, 0);
                                if (sub != null) g.DrawImageUnscaled(sub, main.Width + 8, 0);
                                all.Save(png, ImageFormat.Png);
                            }
                        }
                    });
                    if (sub != null) sub.Dispose();
                    menu.Close();
                }
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 150);
        }

        private static Panel G71ScrollOf(Control c)
        {
            for (Control p = c.Parent; p != null; p = p.Parent)
            {
                var panel = p as Panel;
                if (panel != null && panel.AutoScroll) return panel;
            }
            return null;
        }

        private static void G71Show(Control c)
        {
            Panel scroll = G71ScrollOf(c);
            if (scroll != null) BringIntoView(scroll, c);
            Pump(() => false, 60);
        }

        /// <summary>Kontrole gerçek tık (görünür yere kaydırıp).</summary>
        private static void G71Click(Control c)
        {
            G71Show(c);
            MessageClick(c);
            Application.DoEvents();
            Pump(() => false, 60);
        }

        /// <summary>Sağ tık (WM_RBUTTONDOWN/UP).</summary>
        private static void G71RightClick(Control c, int x, int y)
        {
            MouseMsg(c, WM_RBUTTONDOWN_, 0x0002, x, y);
            MouseMsg(c, WM_RBUTTONUP_, 0, x, y);
            Application.DoEvents();
        }

        /// <summary>Kaydırıcıya gerçek tıkla yazma kipine girip değeri yazar ve Enter'a basar.</summary>
        private static bool G71Type(ScrubSlider s, string text)
        {
            G71Show(s);
            MouseMsg(s, 0x0201, MK_LBUTTON_, s.Width / 4, s.Height / 2);
            MouseMsg(s, 0x0202, 0, s.Width / 4, s.Height / 2);
            Application.DoEvents();
            if (!s.IsEditing) return false;
            s.EditBoxControl.Text = text;
            G64Key(s.EditBoxControl, 0x0D);
            Pump(() => false, 60);
            return true;
        }

        /// <summary>Açık açılır menüde (alt menü de olur) yazısı verilenle başlayan maddeye gerçek tık.</summary>
        private static bool G71Item(ToolStripDropDown menu, string startsWith)
        {
            ToolStripItem item = menu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Enabled && i.Text.StartsWith(startsWith, StringComparison.Ordinal));
            if (item == null) return false;
            Rectangle r = item.Bounds;
            int x = r.Left + r.Width / 2, y = r.Top + r.Height / 2;
            MouseMsg(menu, 0x0200, 0, x, y);
            MouseMsg(menu, 0x0201, MK_LBUTTON_, x, y);
            MouseMsg(menu, 0x0202, 0, x, y);
            Application.DoEvents();
            return true;
        }

        /// <summary>Belgenin verilen andaki karesi (CPU, 640×360).</summary>
        private static byte[] G71Frame(EditorSession s, long ms)
        {
            var buffer = new byte[640 * 360 * 4];
            using (var c = new Compositor(Effects))
            {
                c.Prepare(s.Snapshot(), 640, 360);
                c.RenderFrame(buffer, ms * 30 / 1000);
            }
            return buffer;
        }

        private static int G71Diff(byte[] a, byte[] b)
        {
            int n = 0;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) n++;
            return n;
        }

        private static void G71Undo(EditorForm form)
        {
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 80);
        }

        private static string G71Keys(IAnimatable o, string path)
        {
            List<Keyframe> keys;
            return o.Animations.TryGetValue(path, out keys)
                ? string.Join(" ", keys.Select(k => k.TMs + ":" + k.V.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ":" + k.Ease)) : "";
        }

        private static void G71Gallery(EasingPopup popup, string curve)
        {
            EasingGallery g = popup.Gallery;
            Rectangle r = g.CellRect(g.IndexOf(curve));
            G64Click(g, r.Left + r.Width / 2, r.Top + r.Height / 2);
            Pump(() => popup.IsDisposed, 1500);
        }

        private static void G71Body(Media m)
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
            Pump(() => false, 300);

            string music = Path.Combine(_dir, "g71_muzik.wav");
            Ffmpeg("-f lavfi -i \"sine=frequency=330:duration=4\" -ar 48000 -ac 2 \"" + music + "\"");
            string audio = G46AddAudio(form, music, 4000);
            string video = form.Session.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.First().Id;
            form.Timeline.FitToProject();
            Pump(() => false, 300);

            G71Audio(form, audio, video);
            G71Camera(form);
            G71Text(form);
            G71TextKeys(form);
            G71Animation(form, video);
            G71Diamonds(form, video);
            G71Hit(form, video);

            form.Close();
            Application.DoEvents();

            G71RowOrder(m);   // D9 rötuş: yeni formda (satırların penceresi henüz hiç oluşmamışken)
        }

        // ---------------------------------------------------------------- H) katman denetçisinde kart ve satır sırası (D9 rötuş)

        /// <summary>
        /// Satırlar ekranda verilen sırayla yukarıdan aşağıya mı: hepsi görünür, aynı kartta, her biri öncekinin ALTINDAN başlıyor ve kartın içinde.
        /// Sıra bozuksa ekrandaki Y değerleri <paramref name="seen"/> içinde okunur.
        /// </summary>
        private static bool G71ScreenOrder(out string seen, params Control[] rows)
        {
            var tops = rows.Select(r => r.RectangleToScreen(r.ClientRectangle)).ToArray();
            seen = "ekran Y: " + string.Join(" ", tops.Select(t => t.Top.ToString()));
            Control card = rows[0].Parent;
            Rectangle area = card.RectangleToScreen(card.ClientRectangle);
            for (int i = 0; i < rows.Length; i++)
            {
                if (!rows[i].Visible || rows[i].Height <= 0 || rows[i].Parent != card || !area.Contains(tops[i])) return false;
                if (i > 0 && tops[i].Top < tops[i - 1].Bottom) return false;
            }
            return true;
        }

        private static void G71Order(string name, params Control[] rows)
        {
            string seen;
            bool ok = G71ScreenOrder(out seen, rows);
            Check(name, ok, seen);
        }

        /// <summary>Görünen bütün kartlar ekranda katman denetçisinin kendi bölüm sırasında mı.</summary>
        private static void G71CardOrder(LayerInspector li, string name, params string[] titles)
        {
            var tops = titles.Select(t => li.SectionCard(t)).Select(c => c.RectangleToScreen(c.ClientRectangle)).ToArray();
            bool ok = true;
            for (int i = 1; i < tops.Length; i++) ok &= tops[i].Top >= tops[i - 1].Bottom;
            Check(name, ok, "ekran Y: " + string.Join(" ", tops.Select(t => t.Top.ToString())));
        }

        private static void G71RowOrder(Media m)
        {
            Section("G71-H) katman denetçisi: kartlar ve satırlar ekranda doğru sırada (maske ekleme gerçek fareyle)");
            var form = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1400, 860);
            ForceForeground(form);
            Pump(() => false, 300);
            Task open = form.OpenVideoAsync(m.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 300);

            EditorSession s = form.Session;
            LayerInspector li = form.LayerInspector;
            TimelineView tl = form.Timeline;
            string video = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.First().Id;
            tl.FitToProject();
            Pump(() => false, 300);
            Rectangle bar = tl.GetItemBounds(video);
            G64Click(tl, bar.Left + 60, bar.Top + bar.Height / 2);
            Pump(() => li.Visible && li.ItemId == video, 2000);
            Func<ClipItem> clip = () => s.Document.FindClip(video);
            Func<string, Control> row = path => li.Field(path).Parent;
            Func<Control[]> maskRows = () => new[]
            {
                li.MaskShapeBox.Parent, row("mask.x"), row("mask.y"), row("mask.w"), row("mask.h"), row("mask.feather"), li.MaskInvertSwitch.Parent, li.MaskEditButton.Parent
            };
            Check("klibe zaman çizgisinde tık → katman denetçisi; maske yok", li.Visible && li.ItemId == video && clip().Mask == null);

            // şekil: gerçek fare ile açılır listeden
            Func<string, bool> pickShape = text =>
            {
                G71Click(li.MaskShapeBox);
                Pump(() => G59OpenMenu() != null, 1500);
                bool clicked = G59ClickMenuItem(G59OpenMenu(), text);
                Pump(() => false, 200);
                return clicked;
            };
            bool picked = pickShape("Dikdörtgen");
            Check("'Şekil' kutusuna tık → listeden 'Dikdörtgen' tık → klipte maske", picked && clip().Mask != null && clip().Mask.Shape == "rect");
            G71Show(li.MaskEditButton);
            G71Show(li.MaskShapeBox);
            const string maskOrder = "maske kartı yukarıdan aşağıya: Şekil, Maske X, Maske Y, genişlik, yükseklik, Yumuşaklık, Ters, 'Maskeyi tuvalde düzenle'";
            G71Order(maskOrder, maskRows());

            // bilerek-boz: iki satırın yeri değişince aynı kontrol düşmeli
            Control xRow = row("mask.x"), yRow = row("mask.y"), host = xRow.Parent;
            int xIndex = host.Controls.GetChildIndex(xRow), yIndex = host.Controls.GetChildIndex(yRow);
            host.Controls.SetChildIndex(xRow, yIndex);
            Pump(() => false, 100);
            string seen;
            Check("bilerek-boz: Maske X ile Maske Y yer değiştirince sıra kontrolü düşer", !G71ScreenOrder(out seen, maskRows()), seen);
            host.Controls.SetChildIndex(xRow, xIndex);
            Pump(() => false, 100);
            G71Order("bilerek-boz geri alındı: sıra yine doğru", maskRows());
            G71Shots(form, "mask_order", () => G71Show(li.MaskShapeBox));
            foreach (string theme in new[] { "dark", "light" })
            {
                string dir = Path.Combine(Path.GetTempPath(), "D9R_png");
                Directory.CreateDirectory(dir);
                try { File.Copy(Path.Combine(_dir, "screen_g71_mask_order_" + theme + ".png"), Path.Combine(dir, "screen_d9r_maske_" + theme + ".png"), true); }
                catch (IOException ex) { Console.WriteLine("   BİLGİ: PNG kopyalanamadı: " + ex.Message); }
            }

            // Yok → yeniden Elips; kart kapat / aç
            pickShape("Yok");
            Check("'Yok' → maske kalktı, sayı satırları gizli", clip().Mask == null && !li.FieldVisible("mask.x"));
            G71Order("maske yokken: Şekil, 'tuvalde düzenle' düğmesinin üstünde", li.MaskShapeBox.Parent, li.MaskEditButton.Parent);
            pickShape("Elips");
            G71Show(li.MaskEditButton);
            G71Order("yeniden 'Elips' → " + maskOrder, maskRows());
            CardPanel maskCard = li.SectionCard("Maske");
            G71Show(maskCard);
            G64Click(maskCard, maskCard.Width / 2, maskCard.HeaderHeight / 2);
            Pump(() => maskCard.Collapsed, 1500);
            G64Click(maskCard, maskCard.Width / 2, maskCard.HeaderHeight / 2);
            Pump(() => !maskCard.Collapsed, 1500);
            Pump(() => false, 200);
            G71Order("kart kapatılıp açıldıktan sonra sıra aynı", maskRows());

            // aynı klibin öteki kartları
            Action clipCards = () =>
            {
                // G98 Aşama 2: bölümler dört sekmede; her sekmenin kendi sırası ölçülür
                G98Reveal(li.SectionCard("Temel"));
                li.SectionCard("Kırp").Collapsed = false;
                G71CardOrder(li, "Görüntü sekmesinde bölümler sırayla: Temel, Kırp, Arka plan, Maske", "Temel", "Kırp", "Arka plan", "Maske");
                G71Order("'Temel' kartının satırları sırayla", row("transform.scale"), row("transform.x"), row("transform.y"), row("transform.rotationDeg"), row("transform.opacity"),
                    li.FitButton.Parent, li.FlipHSwitch.Parent, li.FlipVSwitch.Parent, li.BlendBox.Parent);
                G71Order("'Kırp' kartının satırları sırayla", row("transform.crop.l"), row("transform.crop.t"), row("transform.crop.r"), row("transform.crop.b"), li.CropButton.Parent);
                G98Reveal(li.SectionCard("Hız ve ses"));
                G71Order("'Hız ve ses' kartının satırları sırayla", row("speed"), li.RampButton.Parent, li.RampRangeBox.Parent, li.RampRippleSwitch.Parent, li.ReverseSwitch.Parent,
                    li.FreezeMsBox.Parent, li.FreezeButton.Parent, row("volume"), li.FadeInBox.Parent, li.FadeOutBox.Parent);
                G98Reveal(li.SectionCard("Animasyon"));
                G71Order("'Animasyon' kartının satırları sırayla (Ken Burns dahil)", li.InPresetBox.Parent, li.InApplyButton.Parent, li.OutPresetBox.Parent, li.OutApplyButton.Parent,
                    li.AnimMsBox.Parent, li.AnimCurveButton.Parent, li.KenBurnsAmountBox.Parent, li.KenBurnsDirectionTabs.Parent, li.KenBurnsButton.Parent);
            };
            clipCards();

            // ses klibi (kartları ilk kez gösterilir)
            string music = Path.Combine(_dir, "d9r_muzik.wav");
            Ffmpeg("-f lavfi -i \"sine=frequency=330:duration=4\" -ar 48000 -ac 2 \"" + music + "\"");
            string audio = G46AddAudio(form, music, 4000);
            tl.FitToProject();
            tl.SelectById(audio);
            Pump(() => li.Visible && li.IsAudioMode, 2000);
            Pump(() => false, 200);
            G71CardOrder(li, "ses klibinde kartlar sırayla: Ses, Hız", "Ses", "Hız");
            G71Order("'Ses' kartının satırları sırayla: Düzey, yumuşak giriş, yumuşak çıkış", row("volume"), li.AudioFadeInBox.Parent, li.AudioFadeOutBox.Parent);

            // kamera (sarsıntı satırları)
            tl.ClearSelection();
            G42Click(form.CameraButton);
            Pump(() => li.Visible && li.IsCameraMode, 2000);
            Pump(() => false, 200);
            G71Order("'Kamera' kartının satırları sırayla: X, Y, yakınlaştırma, dönme, sarsıntı genliği, sıklığı, tohumu, sıfırla", row("x"), row("y"), row("zoom"),
                row("rotationDeg"), row("shake.amp"), row("shake.freq"), li.ShakeSeedBox.Parent, li.CameraResetButton.Parent);
            G71CardOrder(li, "kamerada kartlar sırayla: Kamera, Modülasyon", "Kamera", "Modülasyon (müziğe bağla)");
            G42Click(form.CameraButton);
            Pump(() => !form.Gizmo.CameraMode, 1000);

            // klibe dönüş: gizlenip yeniden gösterilen kartlar
            tl.SelectById(video);
            Pump(() => li.Visible && li.ItemId == video, 2000);
            Pump(() => false, 200);
            G98Reveal(li.MaskShapeBox);
            G71Order("ses ve kameradan klibe dönünce maske satırları sırada", maskRows());
            clipCards();

            form.Close();
            Application.DoEvents();
        }

        // ---------------------------------------------------------------- A) ses klibi denetçisi

        private static void G71Audio(TestEditorForm form, string audio, string video)
        {
            Section("G71-A) ses klibi denetçisi");
            EditorSession s = form.Session;
            LayerInspector li = form.LayerInspector;
            TimelineView tl = form.Timeline;
            Func<ClipItem> clip = () => s.Document.FindClip(audio);

            tl.ClearSelection();
            Pump(() => false, 100);
            Rectangle bar = tl.GetItemBounds(audio);
            G64Click(tl, bar.Left + 60, bar.Top + bar.Height / 2);
            Pump(() => li.Visible && li.ItemId == audio, 2000);
            Check("müzik klibine zaman çizgisinde tık → katman denetçisi görünür (efekt denetçisi gizli), başlık 'Ses klibi'",
                li.Visible && li.ItemId == audio && li.IsAudioMode && !form.Inspector.Visible && li.TitleText.Contains("Ses klibi"));
            Check("yalnız 'Ses' ve 'Hız' kartları (≤ 3); dönüşüm / maske / animasyon / kamera gizli",
                li.VisibleSectionTitles.SequenceEqual(new[] { "Ses", "Hız" }) && li.FieldVisible("volume") && li.FieldVisible("speed") && !li.FieldVisible("transform.x") && !li.FieldVisible("zoom"));
            Check("kaydırıcı etiketleri 'Düzey', 'Yumuşak giriş (ms)', 'Yumuşak çıkış (ms)'; hız satırında anahtar yokken ◀◆▶ gizli, düzeyde görünür",
                li.Field("volume").Label == "Düzey" && li.AudioFadeInBox.Label == "Yumuşak giriş (ms)" && li.AudioFadeOutBox.Label == "Yumuşak çıkış (ms)"
                && !li.KeyButton("speed").Visible && li.KeyButton("volume").Visible);   // G98 Aşama 2: düğmeler üst satırda, kaydırıcı hep tam genişlik

            string original = s.Document.ToJson();
            long rev = s.Revision;
            Check("bilerek-boz: yazmadan önce belgede yumuşak giriş 500 DEĞİL", clip().FadeInMs != 500);
            bool typed = G71Type(li.AudioFadeInBox, "500");
            Check("'Yumuşak giriş' kutusuna tık + 500 + Enter → belgede fadeInMs: 500, TEK adım",
                typed && clip().FadeInMs == 500 && s.Revision == rev + 1 && s.Document.ToJson().Contains("\"fadeInMs\": 500"));
            rev = s.Revision;
            G71Type(li.AudioFadeOutBox, "700");
            Check("hemen ardından yumuşak çıkış 700 → ayrı geri al adımı", clip().FadeOutMs == 700 && s.Revision == rev + 1);
            G71Undo(form);
            Check("Ctrl+Z yalnız çıkışı geri alır (giriş 500 kalır)", clip().FadeOutMs == 0 && clip().FadeInMs == 500);
            G71Undo(form);
            Check("ikinci Ctrl+Z → belge BAYT BAYT ilk hâli; kutu da 0", s.Document.ToJson() == original && li.AudioFadeInBox.Value == 0);

            // gerçek sürükleme: bir sürükleme = tek geri al adımı
            rev = s.Revision;
            G71Show(li.AudioFadeInBox);
            DragScrub(li.AudioFadeInBox, 20, li.AudioFadeInBox.Width / 2, 0);
            Pump(() => false, 100);
            long dragged = clip().FadeInMs;
            Check("'Yumuşak giriş' sürükleme (çok sayıda ara değer) → belgede " + dragged + " ms, TEK geri al adımı", dragged > 0 && s.Revision > rev);
            G71Undo(form);
            Check("tek Ctrl+Z sürüklemenin tamamını geri alır", s.Document.ToJson() == original);

            G68Seek(form, 1000);
            rev = s.Revision;
            G71Click(li.KeyButton("volume"));
            Check("1000 ms'de düzey ◆ → volume anahtarı (1000:1), tek adım", G71Keys(clip(), "volume") == "1000:1:linear" && s.Revision == rev + 1, G71Keys(clip(), "volume"));
            G71Type(li.Field("volume"), "40");
            G68Seek(form, 3000);
            G71Click(li.KeyButton("volume"));
            G71Type(li.Field("volume"), "90");
            Check("3000 ms'de ikinci ◆ ve düzey 90 → iki anahtar: 1000:0,4 ve 3000:0,9", G71Keys(clip(), "volume") == "1000:0.4:linear 3000:0.9:linear", G71Keys(clip(), "volume"));
            G68Seek(form, 2000);
            Check("2000 ms'de kaydırıcı ara değeri gösterir (65 %)", Math.Abs(li.Field("volume").Value - 65) < 1.5, Inv(li.Field("volume").Value));
            G71Shots(form, "audio");

            // sağ tık ◆ → tüm anahtarları sil
            G71Show(li.KeyButton("volume"));
            string keyed = s.Document.ToJson();
            rev = s.Revision;
            G71RightClick(li.KeyButton("volume"), 8, 8);
            Pump(() => li.OpenKeyMenu != null && li.OpenKeyMenu.Visible, 1500);
            ContextMenuStrip menu = li.OpenKeyMenu;
            Check("düzey ◆'ya sağ tık → 'Bu alanın tüm anahtarlarını sil (2)'", menu != null && menu.Items.Count == 1 && menu.Items[0].Text == "Bu alanın tüm anahtarlarını sil (2)" && s.Revision == rev);
            if (menu != null) G71Item(menu, "Bu alanın");
            Pump(() => !clip().Animations.ContainsKey("volume"), 1500);
            Check("menü maddesine tık → clearKeyframes: anahtar kalmadı, TEK adım", !clip().Animations.ContainsKey("volume") && s.Revision == rev + 1);
            if (menu != null && menu.Visible) menu.Close();
            G71Undo(form);
            Check("Ctrl+Z → iki anahtar birlikte geri", s.Document.ToJson() == keyed);
            using (ContextMenuStrip empty = li.BuildKeyMenu("speed"))
                Check("bilerek-boz: anahtarsız alanda 'tümünü sil' maddesi pasif", empty.Items.Count == 1 && !empty.Items[0].Enabled);

            rev = s.Revision;
            G71Type(li.Field("speed"), "2");
            Check("hız 2 yaz → setClip speed: 2, klip yarıya iner, tek adım", clip().Speed == 2 && Timeline.ClipLengthMs(clip()) == 2000 && s.Revision == rev + 1);
            G71Undo(form);
            Execute(form, "setKeyframe", new JObject { ["id"] = audio, ["path"] = "speed", ["tMs"] = 0, ["v"] = 1.0 });
            Pump(() => li.KeyButton("speed").Visible, 1000);
            Check("hız anahtarı varsa hız satırında ◀◆▶ görünür (silinebilsin)", li.KeyButton("speed").Visible);
            G71Undo(form);

            // geri: video klibi eski bölümleriyle
            while (s.Document.ToJson() != original && s.Undo()) { }
            tl.SelectById(video);
            Pump(() => li.ItemId == video, 2000);
            G98Reveal(li.KeyButton("speed"));
            Check("video klibine dönünce eski bölümler: Temel · Hız ve ses · Maske · Animasyon",
                li.VisibleSectionTitles.SequenceEqual(new[] { "Temel", "Hız ve ses", "Maske", "Animasyon" }) && li.FieldVisible("transform.x") && li.KeyButton("speed").Visible);
        }

        // ---------------------------------------------------------------- B) kamera sarsıntısı

        private static void G71Camera(TestEditorForm form)
        {
            Section("G71-B) kamera sarsıntısı");
            EditorSession s = form.Session;
            LayerInspector li = form.LayerInspector;
            Func<CameraData> cam = () => s.Document.Camera;
            form.Timeline.ClearSelection();
            G68Seek(form, 1000);
            G42Click(form.CameraButton);
            Pump(() => li.Visible && li.IsCameraMode, 2000);
            Check("Kamera kipi: kartta sarsıntı genliği / sıklığı / tohumu satırları (yazılı)",
                li.IsCameraMode && li.FieldVisible("shake.amp") && li.FieldVisible("shake.freq") && li.Field("shake.amp").Label == "Sarsıntı genliği"
                && li.Field("shake.freq").Label == "Sarsıntı sıklığı (Hz)" && li.ShakeSeedBox.Visible && li.Field("shake.freq").Value == 8 && li.ShakeSeedBox.Value == 1);

            string original = s.Document.ToJson();
            byte[] calm = G71Frame(s, 1000);
            long rev = s.Revision;
            G71Type(li.Field("shake.amp"), "50");
            byte[] shaken = G71Frame(s, 1000);
            Check("genlik 50 % yaz → camera.shake.amp = 0,5, tek adım; 1000 ms karesi sarsıntısızdan FARKLI (" + G71Diff(calm, shaken) + " bayt)",
                Math.Abs(cam().Shake.Amp - 0.5) < 1e-9 && s.Revision == rev + 1 && G71Diff(calm, shaken) > 1000);
            rev = s.Revision;
            G71Show(li.ShakeSeedBox);
            li.ShakeSeedBox.InnerTextBox.Text = "7";
            G64Key(li.ShakeSeedBox.InnerTextBox, 0x0D);
            Pump(() => cam().Shake.Seed == 7, 1000);
            byte[] other = G71Frame(s, 1000);
            Check("tohum 7 yaz + Enter → camera.shake.seed = 7, tek adım; kare yine FARKLI", cam().Shake.Seed == 7 && s.Revision == rev + 1 && G71Diff(shaken, other) > 1000);
            rev = s.Revision;
            G71Type(li.Field("shake.freq"), "20");
            Check("sıklık 20 yaz → camera.shake.freq = 20, tek adım", cam().Shake.Freq == 20 && s.Revision == rev + 1);
            G71Show(li.ShakeSeedBox);
            G71Shots(form, "camera");
            G71Type(li.Field("shake.amp"), "0");
            Check("genlik 0 → kare sarsıntısız ile BAYT BAYT aynı", cam().Shake.Amp == 0 && G71Diff(calm, G71Frame(s, 1000)) == 0);
            Check("bilerek-boz: genliği 0,5 olan kare 'bayt bayt aynı' kontrolünden düşer", G71Diff(calm, shaken) != 0);

            while (s.Document.ToJson() != original && s.Undo()) { }
            Pump(() => false, 100);
            G68Seek(form, 1000);
            rev = s.Revision;
            G71Click(li.KeyButton("shake.amp"));
            G71Type(li.Field("shake.amp"), "10");
            G68Seek(form, 2000);
            G71Type(li.Field("shake.amp"), "30");
            Check("genlik ◆ + iki anda değer → camera.shake.amp iki anahtar (1000:0,1 ve 2000:0,3)", G71Keys(cam(), "shake.amp") == "1000:0.1:linear 2000:0.3:linear", G71Keys(cam(), "shake.amp"));
            G71Click(li.KeyButton("shake.freq"));
            Check("sıklık ◆ → shake.freq anahtarı", G71Keys(cam(), "shake.freq") == "2000:8:linear", G71Keys(cam(), "shake.freq"));
            G71Click(li.PrevKeyButton("shake.amp"));
            Pump(() => Math.Abs(form.Transport.PlayheadMs - 1000) <= 1, 2000);
            Check("◀ → oynatma çizgisi önceki anahtara (1000)", Math.Abs(form.Transport.PlayheadMs - 1000) <= 1);
            while (s.Document.ToJson() != original && s.Undo()) { }

            // sıfırla: anahtarsız sarsıntı da kapanır
            G68Seek(form, 1000);
            G71Type(li.Field("shake.amp"), "20");
            rev = s.Revision;
            G71Click(li.CameraResetButton);
            Check("'Kamerayı sıfırla' anahtarsız sarsıntıyı da kapatır (tek adım)", cam().Shake.Amp == 0 && s.Revision == rev + 1);
            while (s.Document.ToJson() != original && s.Undo()) { }
            G42Click(form.CameraButton);
            Pump(() => !form.Gizmo.CameraMode, 1000);
        }

        // ---------------------------------------------------------------- C) yazı stili "Gelişmiş"

        private static void G71Text(TestEditorForm form)
        {
            Section("G71-C) yazı denetçisi 'Gelişmiş' + çizgi roman");
            EditorSession s = form.Session;
            TextInspector ti = form.TextInspector;
            G68Seek(form, 1000);
            string id = s.Execute("addText", new JObject
            {
                ["text"] = "SARSILAN UZUN BİR YAZI SATIRI", ["startMs"] = 0, ["durationMs"] = 4000,
                ["style"] = new JObject { ["sizePx"] = 90, ["color"] = "#FFD400" }
            }).CreatedIds[0];
            form.Timeline.SelectById(id);
            Pump(() => ti.Visible && ti.ItemId == id, 2000);
            Func<JObject> style = () => s.Document.FindText(id).Style;
            CardPanel card = ti.AdvancedCard;
            G98Reveal(card);
            Check("'Gelişmiş' kartı başta KAPALI (yalnız başlık yüksekliği)", card.HeaderText == "Gelişmiş" && card.Collapsed && card.Height <= card.HeaderHeight + 8, card.Height + "");
            G71Show(card);
            G64Click(card, card.Width / 2, card.HeaderHeight / 2);
            Pump(() => !card.Collapsed && card.Height > 300, 1500);
            Check("başlığa tık → açıldı; çizgi roman satırları bu stilde gizli (ekranda yer tutmuyor)", !card.Collapsed && card.Height > 300 && !ti.ComicRowsShown
                && ti.HaloWidthBox.Parent.Height == 0 && ti.TiltBox.Parent.Height == 0);
            // G98 Aşama 2: vurgu kutusu "Kelime" sekmesine taşındı
            Control lastRow = card.Controls.Cast<Control>().OrderBy(c => c.Bottom).Last(c => c.Height > 0);
            Check("açık kartta son satır kesilmiyor", lastRow.Bottom <= card.Height, lastRow.Bottom + " / " + card.Height);
            G71Show(ti.LineHeightBox);
            G71Shots(form, "text_advanced", () => G71Show(ti.MaxWidthBox));

            byte[] plain = G71Frame(s, 1000);
            long rev = s.Revision;
            G71Type(ti.LetterSpacingBox, "8");
            Check("harf aralığı 8 → style.letterSpacingPx = 8, tek adım; kare FARKLI", (double?)style()["letterSpacingPx"] == 8 && s.Revision == rev + 1 && G71Diff(plain, G71Frame(s, 1000)) > 100);
            G71Type(ti.LetterSpacingBox, "0");
            Check("harf aralığı varsayılana (0) → alan belgeden silindi; kare BAYT BAYT eski", style()["letterSpacingPx"] == null && G71Diff(plain, G71Frame(s, 1000)) == 0);

            rev = s.Revision;
            G71Type(ti.MaxWidthBox, "40");
            Check("en geniş satır 40 % → maxWidth 0,4 (satır kayar, kare farklı)", style()["maxWidth"] != null && Math.Abs((double)style()["maxWidth"] - 0.4) < 1e-9 && s.Revision == rev + 1 && G71Diff(plain, G71Frame(s, 1000)) > 100);
            byte[] wrapped = G71Frame(s, 1000);
            G71Type(ti.LineHeightBox, "2");
            Check("satır aralığı 2 → lineHeight 2 (kare farklı)", (double?)style()["lineHeight"] == 2 && G71Diff(wrapped, G71Frame(s, 1000)) > 100);
            G71Type(ti.LineHeightBox, "1,15");
            G71Type(ti.MaxWidthBox, "90");
            Check("ikisi de varsayılana → alanlar silindi, kare BAYT BAYT eski", style()["lineHeight"] == null && style()["maxWidth"] == null && G71Diff(plain, G71Frame(s, 1000)) == 0);

            string beforeDrag = s.Document.ToJson();
            G71Show(ti.LetterSpacingBox);
            DragScrub(ti.LetterSpacingBox, ti.LetterSpacingBox.Width / 4, ti.LetterSpacingBox.Width * 3 / 4, 0);
            Pump(() => false, 100);
            double? spaced = (double?)style()["letterSpacingPx"];
            G71Undo(form);
            Check("harf aralığı sürükleme → belgede " + spaced + " px; tek Ctrl+Z tamamını geri alır", spaced > 0 && s.Document.ToJson() == beforeDrag);

            // gölge
            rev = s.Revision;
            G71Click(ti.ShadowToggle);
            Check("gölge anahtarı tık → style.shadow var, tek adım", style()["shadow"] is JObject && s.Revision == rev + 1);
            byte[] shadow = G71Frame(s, 1000);
            rev = s.Revision;
            G71Type(ti.ShadowDxBox, "10");
            Check("gölge yatay kayma 10 → shadow.dxPx 10; kare FARKLI; tek adım", (double?)style().SelectToken("shadow.dxPx") == 10 && s.Revision == rev + 1 && G71Diff(shadow, G71Frame(s, 1000)) > 50);
            G71Type(ti.ShadowDxBox, "0");
            Check("kayma varsayılana → dxPx silindi; kare BAYT BAYT önceki gölgeli", style()["shadow"] is JObject && style().SelectToken("shadow.dxPx") == null && G71Diff(shadow, G71Frame(s, 1000)) == 0);
            G71Type(ti.ShadowDyBox, "30");
            G71Type(ti.ShadowOpacityBox, "100");
            ti.ShadowColorBox.Color = Color.FromArgb(255, 0, 80);   // renk penceresi sistem iletişimi: değer koddan verilir (aynı ColorChanged yolu)
            Pump(() => false, 80);
            Check("gölge dy 30, opaklık 100, renk #FF0050 → belgede", (double?)style().SelectToken("shadow.dyPx") == 30 && (double?)style().SelectToken("shadow.opacity") == 1 && (string)style().SelectToken("shadow.color") == "#FF0050", style().ToString(Newtonsoft.Json.Formatting.None));

            // kutu
            G71Click(ti.BoxToggle);
            byte[] boxed = G71Frame(s, 1000);
            G71Type(ti.BoxPaddingBox, "40");
            G71Type(ti.BoxRadiusBox, "30");
            rev = s.Revision;
            G71Click(ti.BoxPerLineToggle);
            ti.BoxColorBox.Color = Color.FromArgb(0, 80, 255);
            Pump(() => false, 80);
            Check("kutu: iç boşluk 40, köşe 30, satır başına KAPALI, renk #0050FF → belgede; kare farklı",
                (double?)style().SelectToken("box.paddingPx") == 40 && (double?)style().SelectToken("box.radiusPx") == 30 && (bool?)style().SelectToken("box.perLine") == false
                && (string)style().SelectToken("box.color") == "#0050FF" && G71Diff(boxed, G71Frame(s, 1000)) > 100, style().ToString(Newtonsoft.Json.Formatting.None));
            G71Show(ti.BoxPaddingBox);
            G71Png("text_advanced_box_dark", png => G71Capture(form, png));

            // eğri: giriş yokken pasif
            Check("giriş/çıkış animasyonu yokken eğri düğmeleri pasif", !ti.InCurveButton.Enabled && !ti.OutCurveButton.Enabled);
            ti.InKindBox.SelectedIndex = 3;   // Aşağıdan kay
            Pump(() => ti.InCurveButton.Enabled, 1500);
            Check("giriş 'Aşağıdan kay' → eğri düğmesi etkin, varsayılan outCubic", ti.InCurveButton.Enabled && ti.InCurveButton.Curve == "outCubic" && !ti.OutCurveButton.Enabled);
            byte[] slide = G71Frame(s, 100);
            rev = s.Revision;
            G71Click(ti.InCurveButton);
            Pump(() => ti.OpenCurvePopup != null, 1500);
            if (ti.OpenCurvePopup != null) G71Gallery(ti.OpenCurvePopup, "inQuint");
            Pump(() => (string)style().SelectToken("in.curve") == "inQuint", 1500);
            Check("eğri düğmesi → galeride 'inQuint' hücresine tık → in.curve = inQuint, tek adım; giriş karesi farklı",
                (string)style().SelectToken("in.curve") == "inQuint" && s.Revision == rev + 1 && G71Diff(slide, G71Frame(s, 100)) > 100, style().ToString(Newtonsoft.Json.Formatting.None));
            ti.OutKindBox.SelectedIndex = 1;
            Pump(() => ti.OutCurveButton.Enabled, 1500);
            G71Click(ti.OutCurveButton);
            Pump(() => ti.OpenCurvePopup != null, 1500);
            if (ti.OpenCurvePopup != null) G71Gallery(ti.OpenCurvePopup, "inOutSine");
            Pump(() => (string)style().SelectToken("out.curve") == "inOutSine", 1500);
            Check("çıkış eğrisi → out.curve = inOutSine", (string)style().SelectToken("out.curve") == "inOutSine");

            // vurgu kutusu
            rev = s.Revision;
            G71Click(ti.HighlightBoxSwitch);
            Check("'Vurgu kutusu' tık → highlight.box var, tek adım", style().SelectToken("highlight.box") is JObject && s.Revision == rev + 1);
            G71Type(ti.HighlightBoxOpacityBox, "50");
            Check("vurgu kutusu koyuluğu 50 → highlight.box.opacity 0,5", (double?)style().SelectToken("highlight.box.opacity") == 0.5);
            G71Click(ti.HighlightBoxSwitch);
            Check("tekrar tık → highlight kalktı", style()["highlight"] == null);

            // boyut aralığı motorla aynı
            G71Type(ti.SizeBox, "600");
            Check("yazı boyutu 600 yazılabiliyor (eski üst sınır 400 değil)", (double?)style()["sizePx"] == 600);
            G71Type(ti.SizeBox, "2000");
            Check("bilerek-boz: 2000 motor sınırına (1000) kırpılır, hata yok", (double?)style()["sizePx"] == 1000);

            // çizgi roman
            Control comic = ti.StyleCards.First(c => c.Text == "Çizgi roman");
            ScrollIntoView(ti, comic);
            G71Click(comic);
            Pump(() => style()["halo"] != null && ti.ComicRowsShown, 2000);
            Check("'Çizgi roman' kartı → hale ve eğim satırları görünür; Giriş 'Pop + titreme'", ti.ComicRowsShown && ti.HaloToggle.Checked && ti.TiltBox.Value == -8
                && ti.HaloWidthBox.Value == 7 && Convert.ToString(ti.InKindBox.Items[ti.InKindBox.SelectedIndex]) == "Pop + titreme");
            Check("çizgi roman satırları kartın üstünde sırayla (hale rengi < hale kalınlığı < eğim < en geniş satır) ve son satır kesilmiyor",
                ti.HaloColorBox.Parent.Top < ti.HaloWidthBox.Parent.Top && ti.HaloWidthBox.Parent.Top < ti.TiltBox.Parent.Top && ti.TiltBox.Parent.Top < ti.MaxWidthBox.Parent.Top
                && ti.HaloWidthBox.Parent.Height > 0 && ti.HighlightBoxOpacityBox.Parent.Bottom <= card.Height);
            byte[] comicFrame = G71Frame(s, 1000);
            rev = s.Revision;
            G71Type(ti.HaloWidthBox, "30");
            Check("hale kalınlığı 30 → halo.widthPx 30, kare farklı, tek adım", (double?)style().SelectToken("halo.widthPx") == 30 && s.Revision == rev + 1 && G71Diff(comicFrame, G71Frame(s, 1000)) > 100);
            G71Type(ti.TiltBox, "0");
            G71Click(ti.HaloToggle);
            Check("eğim 0 ve hale kapalı → alanlar silindi; satırlar elin altından KAYBOLMAZ", style()["tiltDeg"] == null && style()["halo"] == null && ti.ComicRowsShown, style().ToString(Newtonsoft.Json.Formatting.None));
            G71Undo(form);
            G71Undo(form);
            G71Show(ti.TiltBox);
            G71Shots(form, "text_comic", () => G71Show(ti.HaloColorBox));
            Control subtitle = ti.StyleCards.First(c => c.Text == "Altyazı");
            ScrollIntoView(ti, subtitle);
            G71Click(subtitle);
            Pump(() => style()["halo"] == null && !ti.ComicRowsShown, 2000);
            Check("bilerek-boz: 'Altyazı' stilinde çizgi roman satırları gizlenir", !ti.ComicRowsShown);
            G64Click(card, card.Width / 2, card.HeaderHeight / 2);
        }

        // ---------------------------------------------------------------- D) yazı konum ◆

        private static void G71TextKeys(TestEditorForm form)
        {
            Section("G71-D) yazı konum / boyut / döndürme ◆");
            EditorSession s = form.Session;
            TextInspector ti = form.TextInspector;
            string id = s.Execute("addText", new JObject { ["text"] = "KAYAN", ["startMs"] = 0, ["durationMs"] = 4000, ["track"] = s.Execute("addTrack", new JObject { ["kind"] = "text" }).CreatedIds[0] }).CreatedIds[0];
            form.Timeline.SelectById(id);
            Pump(() => ti.Visible && ti.ItemId == id, 2000);
            Func<TextItem> text = () => s.Document.FindText(id);
            Check("'Metin' kartında ◀◆▶'lı Yatay / Dikey konum, Boyut çarpanı ve 'Döndürme (°)'",
                new[] { "transform.x", "transform.y", "transform.scale", "transform.rotationDeg" }.All(p => ti.KeyButton(p) != null && ti.PrevKeyButton(p) != null && ti.NextKeyButton(p) != null)
                && ti.RotationBox.Label == "Döndürme (°)");
            G68Seek(form, 1000);
            string original = s.Document.ToJson();
            long rev = s.Revision;
            G71Click(ti.KeyButton("transform.x"));
            Check("1000 ms'de x ◆ → transform.x anahtarı, tek adım", G71Keys(text(), "transform.x") == "1000:0.5:linear" && s.Revision == rev + 1 && ti.KeyButton("transform.x").Glyph == "◆", G71Keys(text(), "transform.x"));
            rev = s.Revision;
            G71Type(ti.XBox, "30");
            Check("x 30 yaz → kafadaki anahtar güncellendi (hata yok), tek adım", G71Keys(text(), "transform.x") == "1000:0.3:linear" && s.Revision == rev + 1, G71Keys(text(), "transform.x") + " | " + form.StatusText);
            G68Seek(form, 3000);
            G71Type(ti.XBox, "70");
            Check("3000 ms'de x 70 → belgede iki anahtar: 1000:0,3 ve 3000:0,7", G71Keys(text(), "transform.x") == "1000:0.3:linear 3000:0.7:linear", G71Keys(text(), "transform.x"));
            byte[] a = G71Frame(s, 1000), mid = G71Frame(s, 2000), b = G71Frame(s, 3000);
            Check("2000 ms karesi ikisinden de farklı", G71Diff(a, mid) > 100 && G71Diff(b, mid) > 100);
            G68Seek(form, 2000);
            Pump(() => Math.Abs(ti.XBox.Value - 50) < 1.5, 2000);
            Check("2000 ms'de kaydırıcı ara değeri (50) gösterir; ◈", Math.Abs(ti.XBox.Value - 50) < 1.5 && ti.KeyButton("transform.x").Glyph == "◈", Inv(ti.XBox.Value) + " " + ti.KeyButton("transform.x").Glyph);
            G71Click(ti.PrevKeyButton("transform.x"));
            Pump(() => Math.Abs(form.Transport.PlayheadMs - 1000) <= 1, 2000);
            Check("◀ → 1000 ms'ye gider", Math.Abs(form.Transport.PlayheadMs - 1000) <= 1);
            G71Show(ti.XBox);
            G71Shots(form, "text_keys", () => G71Show(ti.XBox));
            Check("yazının katman ayarlarında Ken Burns satırları yer tutmuyor", form.TextLayerInspector.KenBurnsAmountBox.Parent.Height == 0 && form.TextLayerInspector.KenBurnsDirectionTabs.Parent.Height == 0);
            CommandResult direct = s.Execute("setTransform", new JObject { ["id"] = id, ["x"] = 0.1 });
            Check("bilerek-boz: anahtarlı alana doğrudan setTransform motorda hata verir (eski kaydırıcı yolu buydu)", !direct.Ok);

            rev = s.Revision;
            G71Type(ti.RotationBox, "20");
            Check("döndürme 20 → transform.rotationDeg 20 (anahtarsız), tek adım", text().Transform.RotationDeg == 20 && !text().Animations.ContainsKey("transform.rotationDeg") && s.Revision == rev + 1);
            G71Type(ti.ScaleBox, "2");
            G71Type(ti.YBox, "40");
            Check("boyut 2 ve dikey 40 → belgede", text().Transform.Scale == 2 && Math.Abs(text().Transform.Y - 0.4) < 1e-9);

            G71Show(ti.KeyButton("transform.x"));
            rev = s.Revision;
            string keyed = s.Document.ToJson();
            G71RightClick(ti.KeyButton("transform.x"), 8, 8);
            Pump(() => ti.OpenKeyMenu != null && ti.OpenKeyMenu.Visible, 1500);
            ContextMenuStrip menu = ti.OpenKeyMenu;
            if (menu != null) G71Item(menu, "Bu alanın");
            Pump(() => !text().Animations.ContainsKey("transform.x"), 1500);
            Check("x ◆ sağ tık → 'tüm anahtarlarını sil' → anahtar kalmadı, tek adım", menu != null && !text().Animations.ContainsKey("transform.x") && s.Revision == rev + 1);
            if (menu != null && menu.Visible) menu.Close();
            G71Undo(form);
            Check("Ctrl+Z → anahtarlar geri", s.Document.ToJson() == keyed);
            while (s.Document.ToJson() != original && s.Undo()) { }
        }

        // ---------------------------------------------------------------- E) Ken Burns + eğri

        private static void G71Animation(TestEditorForm form, string video)
        {
            Section("G71-E) Ken Burns miktarı / yönü ve animasyon eğrisi galerisi");
            EditorSession s = form.Session;
            LayerInspector li = form.LayerInspector;
            form.Timeline.SelectById(video);
            Pump(() => li.Visible && li.ItemId == video, 2000);
            Func<ClipItem> clip = () => s.Document.FindClip(video);
            G68Seek(form, 0);
            Check("Animasyon kartında 'Miktar' (1–2, varsayılan 1,15), 'Yön' (İçe / Dışa) ve eğri düğmesi (outCubic); eğri listesi = listCurves",
                li.KenBurnsAmountBox.Label == "Miktar" && li.KenBurnsAmountBox.Minimum == 1 && li.KenBurnsAmountBox.Maximum == 2 && li.KenBurnsAmountBox.Value == 1.15
                && li.KenBurnsDirectionTabs.Items.SequenceEqual(new[] { "İçe", "Dışa" }) && li.AnimCurveButton.Curve == "outCubic"
                && li.AnimEaseBox.Items.Count == MyProject.Effects.Easing.Names.Count && MyProject.Effects.Easing.Names.Count == CommandRegistry.ListCurves().Count - 1);
            CardPanel anim = li.SectionCard("Animasyon");
            G98Reveal(anim);
            Check("Animasyon kartında sıra: eğri < Miktar < Yön < düğme; son satır kesilmiyor",
                li.AnimCurveButton.Parent.Top < li.KenBurnsAmountBox.Parent.Top && li.KenBurnsAmountBox.Parent.Top < li.KenBurnsDirectionTabs.Parent.Top
                && li.KenBurnsDirectionTabs.Parent.Top < li.KenBurnsButton.Parent.Top && li.KenBurnsButton.Parent.Bottom <= anim.Height,
                li.AnimCurveButton.Parent.Top + " " + li.KenBurnsAmountBox.Parent.Top + " " + li.KenBurnsDirectionTabs.Parent.Top + " " + li.KenBurnsButton.Parent.Top);
            string original = s.Document.ToJson();
            long rev = s.Revision;
            G71Click(li.KenBurnsButton);
            string defaults = s.Document.ToJson();
            G71Undo(form);
            s.Execute("applyAnimation", new JObject { ["id"] = video, ["preset"] = "kenBurns" });
            Check("varsayılan ayarlarla 'Ken Burns uygula' = argümansız komut (BAYT BAYT)", s.Document.ToJson() == defaults);
            G71Undo(form);

            G71Type(li.KenBurnsAmountBox, "1,5");
            G71Show(li.KenBurnsDirectionTabs);
            Rectangle pill = li.KenBurnsDirectionTabs.PillRect(1);
            G64Click(li.KenBurnsDirectionTabs, pill.Left + pill.Width / 2, pill.Top + pill.Height / 2);
            Check("miktar / yön seçimi belgeyi değiştirmez", s.Document.ToJson() == original && li.KenBurnsDirectionTabs.SelectedIndex == 1);
            rev = s.Revision;
            G71Click(li.KenBurnsButton);
            List<Keyframe> scale;
            bool has = clip().Animations.TryGetValue("transform.scale", out scale);
            Check("Dışa + 1,5 → ölçek 1,5'ten başlar, 1'de biter; tek adım", has && scale.Count == 2 && Math.Abs(scale[0].V - 1.5) < 1e-9 && Math.Abs(scale[1].V - 1.0) < 1e-9 && s.Revision == rev + 1, G71Keys(clip(), "transform.scale"));
            G71Show(li.KenBurnsButton);
            G71Shots(form, "animation", () => G71Show(li.KenBurnsDirectionTabs));
            G71Undo(form);
            Check("Ctrl+Z → Ken Burns tek adımda geri", s.Document.ToJson() == original);

            G71Click(li.AnimCurveButton);
            Pump(() => li.OpenCurvePopup != null, 1500);
            Check("eğri düğmesine tık → galeri açıldı", li.OpenCurvePopup != null);
            if (li.OpenCurvePopup != null) G71Gallery(li.OpenCurvePopup, "inOutElastic");
            Check("galeride 'inOutElastic' tık → düğme ve liste aynı değeri gösterir; belge değişmez",
                li.AnimCurveButton.Curve == "inOutElastic" && MyProject.Effects.Easing.Names[li.AnimEaseBox.SelectedIndex] == "inOutElastic" && s.Document.ToJson() == original);
            rev = s.Revision;
            G71Click(li.InApplyButton);
            Check("'Girişe uygula' → anahtarın eğrisi inOutElastic, tek adım", clip().Animations.ContainsKey("transform.opacity") && clip().Animations["transform.opacity"][0].Ease == "inOutElastic" && s.Revision == rev + 1,
                G71Keys(clip(), "transform.opacity"));
            G71Undo(form);
            li.AnimEaseBox.SelectedIndex = MyProject.Effects.Easing.Names.IndexOf("outCubic");
        }

        // ---------------------------------------------------------------- F) elmas menüsü, Shift sürükleme

        private static void G71Diamonds(TestEditorForm form, string video)
        {
            Section("G71-F) elmas sağ tık 'Eğri ▸' ve Shift+sürükle");
            EditorSession s = form.Session;
            TimelineView tl = form.Timeline;
            Func<ClipItem> clip = () => s.Document.FindClip(video);
            string clean = s.Document.ToJson();
            Execute(form, "setKeyframe", new JObject { ["id"] = video, ["path"] = "transform.scale", ["tMs"] = 0, ["v"] = 1.0 });
            Execute(form, "setKeyframe", new JObject { ["id"] = video, ["path"] = "transform.scale", ["tMs"] = 3000, ["v"] = 2.0 });
            tl.SelectById(video);
            tl.PixelsPerSecond = 120;
            tl.ScrollMs = 0;
            Pump(() => false, 300);
            string before = s.Document.ToJson();
            byte[] linear = G71Frame(s, 1500);
            long rev = s.Revision;
            Point d = tl.GetDiamondCenter(video, 0);
            G71RightClick(tl, d.X, d.Y);
            Pump(() => tl.OpenMenu != null && tl.OpenMenu.Visible, 1500);
            ContextMenuStrip menu = tl.OpenMenu;
            ToolStripMenuItem curve = menu == null ? null : menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text.StartsWith("Eğri", StringComparison.Ordinal));
            Check("elmasa sağ tık → menü: başlık + 'Eğri (linear)'; klip menüsü değil", curve != null && curve.Text == "Eğri (linear)" && !menu.Items.Cast<ToolStripItem>().Any(i => i.Text == "Kes") && s.Revision == rev);
            if (curve != null)
            {
                G71Item(menu, "Eğri");
                if (!curve.DropDown.Visible) curve.ShowDropDown();
                Pump(() => curve.DropDown.Visible, 1000);
                ToolStripMenuItem family = curve.DropDownItems.OfType<ToolStripMenuItem>().First(i => i.Text == "cubic");
                G71Item(curve.DropDown, "cubic");
                if (!family.DropDown.Visible) family.ShowDropDown();
                Pump(() => family.DropDown.Visible, 1000);
                int all = curve.DropDownItems.OfType<ToolStripMenuItem>().Sum(i => i.HasDropDownItems ? i.DropDownItems.Count : (i.Tag != null ? 1 : 0));
                Check("alt menü listCurves'taki bütün eğrileri taşır (" + all + ")", all == MyProject.Effects.Easing.Names.Count);
                G71Item(family.DropDown, "outCubic");
                Pump(() => clip().Animations["transform.scale"][0].Ease == "outCubic", 1500);
                if (menu.Visible) menu.Close();
            }
            Check("'cubic ▸ outCubic' tık → o anahtarın ease alanı outCubic, değerler aynı, öteki anahtar linear; TEK adım",
                G71Keys(clip(), "transform.scale") == "0:1:outCubic 3000:2:linear" && s.Revision == rev + 1, G71Keys(clip(), "transform.scale"));
            Check("1500 ms karesi linear'dan FARKLI", G71Diff(linear, G71Frame(s, 1500)) > 1000);
            G71Undo(form);
            Check("Ctrl+Z → eğri geri; kare BAYT BAYT linear", s.Document.ToJson() == before && G71Diff(linear, G71Frame(s, 1500)) == 0);
            G71MenuShots(() => tl.BuildDiamondMenu(video, 0), form, "diamond_menu");

            // Shift + sürükle: 1000 ms'de iki alanlı elmas
            Execute(form, "setKeyframe", new JObject { ["id"] = video, ["path"] = "transform.opacity", ["tMs"] = 1000, ["v"] = 0.5 });
            Execute(form, "setKeyframe", new JObject { ["id"] = video, ["path"] = "transform.scale", ["tMs"] = 1000, ["v"] = 1.2 });
            Pump(() => false, 200);
            before = s.Document.ToJson();
            Func<string, string> times = path => string.Join(",", clip().Animations[path].Select(k => k.TMs));
            d = tl.GetDiamondCenter(video, 1000);
            rev = s.Revision;
            tl.ModifierOverride = Keys.None;
            G68Drag(tl, d.X, d.Y, d.X + 60, d.Y);
            Check("değiştiricisiz sürükleme eski davranış: o andaki İKİ alan birlikte taşınır, tek adım",
                times("transform.opacity") == "1500" && times("transform.scale") == "0,1500,3000" && s.Revision == rev + 1, times("transform.opacity") + " | " + times("transform.scale"));
            G71Undo(form);
            Pump(() => false, 200);
            d = tl.GetDiamondCenter(video, 1000);
            rev = s.Revision;
            ContextMenuStrip oldMenu = tl.OpenMenu;
            Func<bool> pathMenuOpen = () => tl.OpenMenu != null && tl.OpenMenu != oldMenu && tl.OpenMenu.Visible;
            Func<bool> bothMoved = () => times("transform.opacity") == "1500" && times("transform.scale") == "0,1500,3000";
            tl.ModifierOverride = Keys.Alt;   // Alt = yakalama kapalı: elmasta tek alan anlamı YOK
            G68Drag(tl, d.X, d.Y, d.X + 60, d.Y);
            Check("Alt+sürükle, iki alanlı elmas → menü YOK, İKİ alan birlikte taşınır (eski davranış), tek adım",
                !pathMenuOpen() && bothMoved() && s.Revision == rev + 1, times("transform.opacity") + " | " + times("transform.scale"));
            G71Undo(form);
            Pump(() => false, 200);
            d = tl.GetDiamondCenter(video, 1000);
            rev = s.Revision;
            tl.ModifierOverride = Keys.Alt | Keys.Shift;
            G68Drag(tl, d.X, d.Y, d.X + 60, d.Y);
            Check("Alt+Shift+sürükle: Alt basılıyken alan menüsü bekler (Alt bırakılınca kapanmasın); belge değişmedi", !pathMenuOpen() && s.Revision == rev);
            tl.ModifierOverride = Keys.Shift;   // Alt bırakıldı
            Pump(pathMenuOpen, 1500);
            menu = tl.OpenMenu;
            Check("Alt bırakılınca 'yalnız hangi alan' menüsü açılır", pathMenuOpen() && menu.Items[0].Text == "Yalnız hangi alan taşınsın?");
            if (pathMenuOpen()) G71Item(menu, "Ölçek");
            Pump(() => s.Revision > rev, 1500);
            Check("Alt+Shift: yalnız ölçek anahtarı tam 1500'e taşındı (yakalamasız), opaklık 1000'de; tek adım",
                times("transform.scale") == "0,1500,3000" && times("transform.opacity") == "1000" && s.Revision == rev + 1, times("transform.opacity") + " | " + times("transform.scale"));
            if (menu != null && menu.Visible) menu.Close();
            G71Undo(form);
            Pump(() => false, 200);
            d = tl.GetDiamondCenter(video, 1000);
            rev = s.Revision;
            oldMenu = tl.OpenMenu;
            tl.ModifierOverride = Keys.Shift;
            G68Drag(tl, d.X, d.Y, d.X + 60, d.Y);
            bool atOnce = pathMenuOpen();   // sürükleme biter bitmez, bekleme olmadan
            menu = tl.OpenMenu;
            Check("Shift+sürükle, iki alanlı elmas → 'Yalnız hangi alan taşınsın?' menüsü HEMEN; belge henüz değişmedi",
                atOnce && menu.Items[0].Text == "Yalnız hangi alan taşınsın?" && menu.Items.Count == 3 && s.Revision == rev);
            if (menu != null) G71Item(menu, "Ölçek");
            Pump(() => s.Revision > rev, 1500);
            Check("'Ölçek' tık → yalnız ölçek anahtarı taşındı (moveKeyframe path), opaklık 1000'de; tek adım",
                times("transform.scale") == "0,1500,3000" && times("transform.opacity") == "1000" && s.Revision == rev + 1, times("transform.opacity") + " | " + times("transform.scale"));
            Check("bilerek-boz: tek alan taşıması Alt'ın 'İKİ alan birlikte' ölçütünden DÜŞER (Shift ile Alt gerçekten ayrışıyor)", !bothMoved());
            if (menu != null && menu.Visible) menu.Close();
            G71Undo(form);
            Check("Ctrl+Z → anahtar geri", s.Document.ToJson() == before);
            Pump(() => false, 200);
            d = tl.GetDiamondCenter(video, 3000);
            rev = s.Revision;
            G68Drag(tl, d.X, d.Y, d.X - 60, d.Y);
            Check("Shift+sürükle, tek alanlı elmas → menüsüz doğrudan taşınır", times("transform.scale") == "0,1000,2500" && s.Revision == rev + 1, times("transform.scale"));
            tl.ModifierOverride = null;
            while (s.Document.ToJson() != clean && s.Undo()) { }
        }

        // ---------------------------------------------------------------- G) Darbe karesi penceresi

        private static void G71Hit(TestEditorForm form, string video)
        {
            Section("G71-G) '♪ Vuruşlar ▾ → Darbe karesi…' penceresi");
            EditorSession s = form.Session;
            BeatsToolbar beats = form.Beats;
            form.Timeline.SelectById(video);
            G68Seek(form, 2000);
            string before = s.Document.ToJson();
            long duration = Timeline.ProjectDurationMs(s.Document);
            Check("menüde hem 'Darbe karesi (kafada)' hem 'Darbe karesi…'", new[] { BeatsToolbar.HitText, BeatsToolbar.HitSettingsText }.All(t => beats.BeatsMenu.Items.Cast<ToolStripItem>().Any(i => i.Text == t)));

            Action<Action<Form>> openDialog = act =>
            {
                G46DialogClicker("Darbe karesi", dlg =>
                {
                    try { act(dlg); }
                    finally { if (dlg.DialogResult == DialogResult.None) dlg.DialogResult = DialogResult.Cancel; }
                });
                if (!G46Menu(beats, BeatsToolbar.HitSettingsText))
                {
                    Console.WriteLine("  BİLGİ  menü gerçek fareyle açılmadı; doğrudan çağrılıyor");
                    beats.HitFrameWithSettings();
                }
                Pump(() => false, 200);
            };
            Action<Form> pressOk = dlg =>
            {
                var ok = (RoundButton)G64Find(dlg, "Darbe karesini uygula");
                G64Click(ok, ok.Width / 2, ok.Height / 2);
                Application.DoEvents();
                Check("'Uygula' gerçek tık pencereyi kapattı", dlg.DialogResult == DialogResult.OK);
            };

            long rev = s.Revision;
            bool seen = false;
            openDialog(dlg =>
            {
                seen = true;
                var ms = (NumberBox)G64Find(dlg, "Donma süresi");
                var look = (SegmentedTabs)G64Find(dlg, "Görünüm");
                var keep = (ToggleSwitch)G64Find(dlg, "Müziği kaydırma");
                Check("pencere: süre 400 (100–10000), görünüm 2 seçenek, 'Müziği kaydırma' İŞARETLİ",
                    ms.Value == 400 && ms.Minimum == 100 && ms.Maximum == 10000 && look.Items.SequenceEqual(new[] { "Renk bantları", "Gazete noktaları" }) && keep.Checked && keep.Text == "Müziği kaydırma");
                G71Png("hit_dialog_dark", png => G71Capture(dlg, png));
                MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Light);
                Pump(() => false, 300);
                G71Png("hit_dialog_light", png => G71Capture(dlg, png));
                MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
                Pump(() => false, 200);
                ms.InnerTextBox.Text = "600";
                G64Key(ms.InnerTextBox, 0x0D);
                Rectangle pill = look.PillRect(1);
                G64Click(look, pill.Left + pill.Width / 2, pill.Top + pill.Height / 2);
                pressOk(dlg);
            });
            Pump(() => s.Revision > rev, 3000);
            List<ClipItem> clips = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.OrderBy(c => c.StartMs).ToList();
            ClipItem frozen = clips.FirstOrDefault(c => c.FreezeAtMs.HasValue);
            Check("kaydırmadan: 600 ms donmuş parça, halftone, proje süresi DEĞİŞMEDİ (" + duration + "), tek adım",
                seen && frozen != null && frozen.DurationMs == 600 && frozen.Effects.Any(e => e.Effect == "halftone") && Timeline.ProjectDurationMs(s.Document) == duration && s.Revision == rev + 1,
                form.StatusFullText);
            G71Undo(form);
            Check("Ctrl+Z → darbe karesi tek adımda geri", s.Document.ToJson() == before);

            G68Seek(form, 2000);
            rev = s.Revision;
            long endBefore = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.Max(c => Timeline.ClipEndMs(c));
            openDialog(dlg =>
            {
                var keep = (ToggleSwitch)G64Find(dlg, "Müziği kaydırma");
                MessageClick(keep);
                Application.DoEvents();
                Check("anahtara tık → işaret kalktı, açıklama 'Video donma süresi kadar uzar'", !keep.Checked && G64Find(dlg, "Kaydırma açıklaması").Text.StartsWith("Video donma süresi kadar uzar"));
                pressOk(dlg);
            });
            Pump(() => s.Revision > rev, 3000);
            long videoEnd = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.Max(c => Timeline.ClipEndMs(c));
            Check("işaretsiz: video 400 ms uzar (ripple:true: " + endBefore + " → " + videoEnd + "), tek adım", videoEnd == endBefore + 400 && s.Revision == rev + 1, videoEnd + "");
            Check("bilerek-boz: uzayan proje 'süre değişmez' kontrolünden düşer", Timeline.ProjectDurationMs(s.Document) != duration);
            G71Undo(form);
            rev = s.Revision;
            openDialog(dlg => dlg.DialogResult = DialogResult.Cancel);
            Check("Vazgeç → hiçbir komut gönderilmez", s.Revision == rev && s.Document.ToJson() == before);
        }
    }
}
