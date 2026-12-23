using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
using MyProject.Engine.Render;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Project;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace EditorUiSandbox
{
    /// <summary>
    /// G70 efekt denetçisi eşliği, GERÇEK fare mesajlarıyla (WM_LBUTTONDOWN / MOUSEMOVE / UP): A) Güç üst sınırı, B) parametre ◀ ◆ ▶,
    /// C) efekt maskesi (tuvalde sürükleme dahil), D) "Sona kadar" + Süre, E) "Seçili klibe ekle", F) modülatör ayrıntıları.
    /// Her kullanıcı eylemi = tek geri al adımı. Ekran görüntüleri: screen_g70_*_{dark,light}.png (%TEMP%\G70_png).
    /// Ekran kilitli ya da masaüstü kullanımdaysa aynı testler özel bir masaüstündeki çocuk süreçte koşar (G59 yöntemi).
    /// </summary>
    internal static partial class Program
    {
        private const string G70ChildArg = "--g70-child";

        private static void RunG70Tests(Media unused)
        {
            Section("G70) Efekt denetçisi: Güç sınırı, parametre ◆, efekt maskesi, sona kadar, klibe efekt, modülatör ayrıntıları (gerçek fare mesajları)");
            if (G59UserIdle() && G59RealClicksPossible()) { G70Body(); return; }

            Console.WriteLine("   BİLGİ: masaüstü kullanımda, kilitli ya da üstte başka pencere: testler ÖZEL bir masaüstündeki çocuk süreçte koşuyor (BM boş ve kilitsiz makinede koşsun).");
            string outFile = Path.Combine(_dir, "g70_child.txt");
            string error;
            int code = PrivateDesktop.Run(System.Reflection.Assembly.GetExecutingAssembly().Location, G70ChildArg + " \"" + outFile + "\"", 300000, out error);
            if (code == int.MinValue) { Console.WriteLine("   BİLGİ: özel masaüstü kurulamadı (" + error + "); G70 tık testleri atlandı, BM kilitsiz koşsun."); return; }
            bool finished = false;
            if (File.Exists(outFile))
                foreach (string line in File.ReadAllLines(outFile, Encoding.UTF8))
                {
                    if (line == "G70-BİTTİ") { finished = true; continue; }
                    Console.WriteLine(line);
                    if (line.StartsWith("  GEÇTİ", StringComparison.Ordinal)) _passed++;
                    else if (line.StartsWith("  KALDI", StringComparison.Ordinal)) _failed++;
                }
            Check("özel masaüstündeki G70 çocuk süreci sonuna kadar koştu (çıkış " + code + (error != null ? ", " + error : "") + ")", finished && code == 0);
        }

        /// <summary>"--g70-child &lt;dosya&gt;": özel masaüstündeki çocuk süreç. "--g70-child --only": yalnız G70'i koşar (geliştirme kolaylığı).</summary>
        private static int RunG70Child(string[] args)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            bool only = args[1] == "--only";
            _dir = only ? Path.Combine(Path.GetTempPath(), "EditorUiSandbox_g70") : Path.Combine(Path.GetDirectoryName(args[1]), "g70c");
            Directory.CreateDirectory(_dir);
            MediaImporter.CacheDirectory = Path.Combine(_dir, "cache");
            MyProject.UI.Settings.UserSettings.PathOverride = Path.Combine(_dir, "settings_g70.json");
            ShortcutMap.SettingsPathOverride = Path.Combine(_dir, "shortcuts_g70.json");
            ProjectController.AutosaveDirectoryOverride = Path.Combine(_dir, "autosave_g70");
            PreviewPlayer.DefaultAudioOutput = NewFakeOutput;
            EditorForm.PreviewBackend = RenderBackend.Cpu;
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            if (only)
            {
                Console.OutputEncoding = new UTF8Encoding(false);
                G70InMessageLoop(() => RunG70Tests(null));
                Console.WriteLine(_failed == 0 ? "TÜM KONTROLLER GEÇTİ (" + _passed + ")" : _failed + " KONTROL KALDI (" + _passed + " geçti)");
                return _failed == 0 ? 0 : 1;
            }
            using (var writer = new StreamWriter(args[1], false, new UTF8Encoding(false)) { AutoFlush = true })
            {
                Console.SetOut(writer);
                if (!G70InMessageLoop(G70Body)) return 1;
                writer.WriteLine("G70-BİTTİ");
                return 0;
            }
        }

        /// <summary>
        /// Testi gerçek bir ileti döngüsünde koşar (döngü yoksa her DoEvents sonrası eşitleme bağlamı kalkar, async devamlar arka iş
        /// parçacığında çalışıp zaman çizgisini boyama sırasında değiştirir). Beklenmeyen hata → KALDI ve false.
        /// </summary>
        private static bool G70InMessageLoop(Action body)
        {
            bool ok = false;
            using (var host = new Form { Opacity = 0, ShowInTaskbar = false })
            {
                host.Shown += (s, e) => host.BeginInvoke(new Action(() =>
                {
                    try { body(); ok = true; }
                    catch (Exception ex) { Check("G70 testleri beklenmeyen hata: " + ex, false); }
                    host.Close();
                }));
                Application.Run(host);
            }
            return ok;
        }

        // ---------------------------------------------------------------- yardımcılar

        private static string G70Num(double v) { return v.ToString("0.###", CultureInfo.CurrentCulture); }

        private static void G70Select(EditorForm form, string fxId)
        {
            form.Tabs.SelectedIndex = 0;
            form.Timeline.SelectById(fxId);
            Pump(() => form.Inspector.Visible && form.Inspector.ItemId == fxId, 3000);
            Pump(() => false, 150);
            form.Inspector.ScrollToTop();
        }

        private static void G70Seek(EditorForm form, int frame)
        {
            long ms = frame * 1000L / 30;
            form.Player.Seek(frame);
            Pump(() => Math.Abs(form.Transport.PlayheadMs - ms) <= 1, 5000);
            Pump(() => false, 250);   // denetçinin zamanlayıcısı satırları tazelesin
        }

        /// <summary>Denetçideki bir denetimi görünür yapıp ortasına gerçek tık gönderir.</summary>
        private static void G70Click(Panel scroll, Control c)
        {
            if (scroll != null) BringIntoView(scroll, c);
            Pump(() => false, 60);
            G64Click(c, c.Width / 2, c.Height / 2);
            Pump(() => false, 150);
        }

        /// <summary>Kaydırma alanında gerçek sürükleme: toplam dx piksel, birkaç ara hareketle (imleç geri sarılsa da fark doğru sayılır).</summary>
        private static void G70Scrub(Panel scroll, ScrubSlider s, int totalDx, int steps = 4)
        {
            if (scroll != null) BringIntoView(scroll, s);
            Pump(() => false, 60);
            int x0 = s.Width / 2, y = s.Height / 2, last = x0, sent = 0;
            MouseMsg(s, 0x0201, MK_LBUTTON_, x0, y);
            for (int i = 1; i <= steps; i++)
            {
                int delta = totalDx * i / steps - sent, warps = s.WarpCount, x = last + delta;
                MouseMsg(s, 0x0200, MK_LBUTTON_, x, y);
                sent += delta;
                last = s.WarpCount > warps ? x0 : x;
                Application.DoEvents();
            }
            MouseMsg(s, 0x0202, 0, last, y);
            Pump(() => false, 200);
        }

        /// <summary>Kaydırma alanına gerçek tıkla yazma kipini açar, değeri yazar, Enter'a basar.</summary>
        private static bool G70Type(Panel scroll, ScrubSlider s, double value)
        {
            if (scroll != null) BringIntoView(scroll, s);
            Pump(() => false, 60);
            G64Click(s, s.Width / 3, s.Height / 2);
            if (!s.IsEditing) return false;
            s.EditBoxControl.Text = value.ToString(CultureInfo.CurrentCulture);
            SendMessage(s.EditBoxControl.Handle, 0x0100, (IntPtr)VK_RETURN_, IntPtr.Zero);
            Pump(() => false, 200);
            return true;
        }

        private static string G70Keys(EditorSession s, string id, string path)
        {
            List<Keyframe> keys;
            EffectItem item = s.Document.FindItem(id);
            return item == null || !item.Animations.TryGetValue(path, out keys) ? "" : string.Join(" ", keys.Select(k => k.TMs + ":" + k.V.ToString("0.###", CultureInfo.InvariantCulture)));
        }

        private static double G70Key(EditorSession s, string id, string path, long tMs)
        {
            List<Keyframe> keys;
            if (!s.Document.FindItem(id).Animations.TryGetValue(path, out keys)) return double.NaN;
            Keyframe k = keys.FirstOrDefault(x => x.TMs == tMs);
            return k == null ? double.NaN : k.V;
        }

        private static void G70Undo(EditorForm form) { InvokeCmdKey(form, Keys.Control | Keys.Z); Pump(() => false, 200); }
        private static void G70Redo(EditorForm form) { InvokeCmdKey(form, Keys.Control | Keys.Y); Pump(() => false, 200); }

        private static SKBitmap G70Render(ProjectDocument doc, long atMs, string name)
        {
            string png = Path.Combine(_dir, "g70_" + name + ".png");
            RenderFrameResult r = RenderService.RenderFrameToPng(doc, Effects, atMs, png);
            if (!r.Ok) throw new InvalidOperationException("render " + name + ": " + string.Join("; ", r.Errors.Select(e => e.Message)));
            return SKBitmap.Decode(png);
        }

        private static byte[] G70RenderBytes(ProjectDocument doc, long atMs, string name)
        {
            using (SKBitmap b = G70Render(doc, atMs, name)) return b.Bytes;
        }

        /// <summary>Belgenin kopyasında verilen komut uygulanmış hâli (karşılaştırma karesi için; açık projeye dokunmaz).</summary>
        private static ProjectDocument G70Variant(EditorSession s, params JObject[] commands)
        {
            var copy = new EditorSession(ProjectDocument.Parse(s.Document.ToJson()).Document, Effects, null, 1);
            CommandResult r = copy.ExecuteBatch(new JArray(commands.Cast<object>().ToArray()));
            if (!r.Ok) throw new InvalidOperationException(string.Join("; ", r.Errors));
            return copy.Document;
        }

        private static JObject G70Cmd(string command, JObject args) { return new JObject { ["command"] = command, ["args"] = args }; }

        private static void G70Shots(EditorForm form, string name)
        {
            string dir = Path.Combine(Path.GetTempPath(), "G70_png");
            Directory.CreateDirectory(dir);
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Pump(() => false, 450);
                string file = "screen_g70_" + name + "_" + (theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light") + ".png";
                string png = Path.Combine(dir, file);
                string how;
                try { how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents); }
                catch (System.ComponentModel.Win32Exception)
                {
                    // özel masaüstünde ekrandan okuma yok: formun kendi çizimi kaydedilir
                    using (var bmp = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(png, ImageFormat.Png);
                    }
                    how = "DrawToBitmap";
                }
                Console.WriteLine("   PNG: " + png + " — " + how);
                Check("ekran görüntüsü " + file + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 150);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowPos")]
        private static extern bool G70SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);

        /// <summary>Pencereyi ekrandan uzun yapar (yalnız görüntü için): Windows'un ekran boyu sınırı SWP_NOSENDCHANGING ile atlanır.</summary>
        private static void G70Tall(Form form, int height)
        {
            G70SetWindowPos(form.Handle, IntPtr.Zero, form.Left, form.Top, form.Width, height, 0x0400 | 0x0004);
            Pump(() => form.Height == height, 1000);
        }

        /// <summary>Aynı kapsayıcıdaki satırlar verilen sırayla alt alta mı (Dock sırası bozulmamış)?</summary>
        private static bool G70TopDown(params Control[] rows)
        {
            for (int i = 1; i < rows.Length; i++)
                if (rows[i].Parent != rows[0].Parent || rows[i].Top < rows[i - 1].Bottom) return false;
            return true;
        }

        private static bool G70InsideCard(MaskCard mask, Control c)
        {
            return c.Visible && mask.Card.RectangleToScreen(mask.Card.ClientRectangle).Contains(c.RectangleToScreen(c.ClientRectangle));
        }

        /// <summary>Maske yokken: sayı satırları ve "Ters" ekranda yok, "tuvalde düzenle" düğmesi kartın içinde.</summary>
        private static bool G70RowsHidden(MaskCard mask)
        {
            return new[] { "mask.x", "mask.y", "mask.w", "mask.h", "mask.feather" }.All(p => !mask.Scrub(p).Visible) && !mask.InvertSwitch.Visible
                && G70InsideCard(mask, mask.EditButton);
        }

        /// <summary>Denetçide görünen her kaydırma alanı en az 200 px mi (dar panelde ◆ düğmeleri satırı ezmesin)?</summary>
        private static void G70Widths(EditorForm form, string when)
        {
            var tracks = new List<ScrubSlider>();
            CollectControls(form.Inspector, tracks);
            var shown = tracks.Where(t => t.Visible && t.Height > 0).ToList();
            int min = shown.Count == 0 ? 0 : shown.Min(t => t.Width);
            Check("denetçide görünen " + shown.Count + " kaydırma alanının hepsi ≥ 200 px (" + when + "; en dar " + min + ")", shown.Count > 0 && min >= 200);
        }

        // ---------------------------------------------------------------- senaryo

        private static void G70Body()
        {
            Media video = MakeMedia("g70", "testsrc2=size=640x360:rate=30:duration=8", false);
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
            form.Transport.CloseVolumePopup();

            G70DropBeforeListOpened(form);   // İLK sırada kalmalı: "Liste" sekmesi henüz hiç açılmamış olmalı
            G70IntensityCeiling(form);
            G70ParamKeys(form);
            G70EffectMask(form);
            G70UntilEnd(form);
            G70ClipEffects(form);
            G70ModulatorDetails(form);

            form.Close();
            Application.DoEvents();
            form.Dispose();
        }

        /// <summary>
        /// Öğrencinin bulduğu hata (2026-12-22): "Liste" sekmesi hiç açılmadan seçili klibin üstüne efekt bırakınca çıkan menü, tık bitmeden
        /// yok ediliyordu (ObjectDisposedException 'ContextMenuStrip') ve efekt eklenmiyordu. Öteki bırakma testi (G70-E) sekmeyi önce açtığı için görmüyordu.
        /// </summary>
        private static void G70DropBeforeListOpened(EditorForm form)
        {
            Section("G70-0) 'Liste' sekmesi hiç açılmadan seçili klibe efekt bırakma");
            EditorSession s = form.Session;
            EffectListView list = form.EffectList;
            string clip = s.Document.Tracks.SelectMany(t => t.Clips).First(x => x.Transform != null).Id;
            form.Timeline.SelectById(clip);
            Pump(() => false, 200);
            Check("ön koşul: 'Liste' paneli henüz oluşmadı (oluştuysa bu test hatayı göremez)", !list.IsHandleCreated);
            var data = new TimelineDropData { Kind = TimelineDropKind.Effect, EffectRef = "vignette", Title = "Vinyet" };

            string error = G70DropAndPick(form, data, "Seçili klibe ekle");
            Check("menüden 'Seçili klibe ekle' → hata yok, efekt klibe eklendi", error == null && s.Document.FindClip(clip).Effects.Count == 1, error);
            foreach (string id in s.Document.FindClip(clip).Effects.Select(x => x.Id).ToList()) G70Remove(form, id);

            form.Timeline.SelectById(clip);
            Pump(() => false, 200);
            int before = s.Document.AllItems().Count();
            error = G70DropAndPick(form, data, "Efekt izine ekle (altındaki her şeye)");
            Check("menüden 'Efekt izine ekle' → hata yok, efekt ize eklendi", error == null && s.Document.AllItems().Count() == before + 1, error);
            foreach (string id in s.Document.AllItems().Select(x => x.Id).ToList()) G70Remove(form, id);
            Check("test boyunca 'Liste' paneli oluşmadı", !list.IsHandleCreated);
        }

        /// <summary>Kartı 1,5. saniyeye bırakır, açılan menüde maddeye tıklar. Hata yoksa null; menü sonunda yok edilmediyse o da hatadır.</summary>
        private static string G70DropAndPick(EditorForm form, TimelineDropData data, string itemText)
        {
            string error = null;
            System.Threading.ThreadExceptionEventHandler onError = (o, e) => { if (error == null) error = e.Exception.Message; };
            Application.ThreadException += onError;
            try
            {
                DropOnTimeline(form.Timeline, data, 1500, 0);
                if (!Pump(() => form.EffectList.ClipDropMenu != null && form.EffectList.ClipDropMenu.Visible, 2000)) return "menü açılmadı";
                ContextMenuStrip menu = form.EffectList.ClipDropMenu;
                if (!G59ClickMenuItem(menu, itemText)) return "menüde '" + itemText + "' yok";
                Pump(() => menu.IsDisposed, 2000);
                if (error == null && !menu.IsDisposed) error = "menü kapandı ama yok edilmedi (bellek sızıntısı)";
            }
            catch (ObjectDisposedException ex) { error = ex.Message; }
            finally { Application.ThreadException -= onError; }
            return error;
        }

        private static string G70Add(EditorForm form, string effect, JObject extra = null)
        {
            var args = new JObject { ["effect"] = effect, ["startMs"] = 0, ["durationMs"] = 8000, ["seed"] = 5 };
            if (extra != null) foreach (JProperty p in extra.Properties()) args[p.Name] = p.Value;
            CommandResult r = form.Session.Execute("addEffect", args);
            if (!r.Ok) throw new InvalidOperationException(string.Join("; ", r.Errors));
            Application.DoEvents();
            return r.CreatedIds[0];
        }

        private static void G70Remove(EditorForm form, string id)
        {
            form.Timeline.ClearSelection();
            form.Session.Execute("removeItem", new JObject { ["id"] = id });
            Pump(() => false, 100);
        }

        // ---------------------------------------------------------------- A

        private static void G70IntensityCeiling(EditorForm form)
        {
            Section("G70-A) Güç üst sınırı");
            EditorSession s = form.Session;
            ItemInspector ii = form.Inspector;
            Panel scroll = ii.ScrollHost;
            G70Seek(form, 30);
            string mono = G70Add(form, "mono");
            G70Select(form, mono);
            Check("mono (intensityMax 1): Güç kaydırıcısının üst sınırı 1", ii.IntensityBox.Maximum == 1 && ii.IntensityBox.Enabled);
            Check("yazılı ipucu: 'Bu efektte Güç en çok %100. Daha güçlü etki için parametreleri artır.'",
                ii.IntensityHintText == "Bu efektte Güç en çok %100. Daha güçlü etki için parametreleri artır.", ii.IntensityHintText);
            int h = s.HistoryPosition;
            G70Scrub(scroll, ii.IntensityBox, -ii.IntensityBox.Width / 2);
            double low = s.Document.FindItem(mono).Intensity;
            Check("gerçek sürükleme sola: Güç " + G70Num(low) + " (< 1), TEK geri al adımı", low < 0.9 && s.HistoryPosition == h + 1);
            G70Scrub(scroll, ii.IntensityBox, ii.IntensityBox.Width * 3);
            Check("gerçek sürükleme çok sağa: Güç 1'de durur (belge " + G70Num(s.Document.FindItem(mono).Intensity) + ")", s.Document.FindItem(mono).Intensity == 1 && ii.IntensityBox.Value == 1);
            G70Shots(form, "a_guc");

            // eski proje / vfxcli: sınırın üstü belgede kalır
            s.Execute("setItem", new JObject { ["id"] = mono, ["intensity"] = 2.5 });
            long rev = s.Revision;
            Pump(() => false, 500);
            Check("eski projede Güç 2,5: kaydırıcı sınırda (1) görünür, belge DEĞİŞMEZ", ii.IntensityBox.Value == 1 && s.Document.FindItem(mono).Intensity == 2.5 && s.Revision == rev, G70Num(ii.IntensityBox.Value) + " / rev " + (s.Revision - rev));

            string shake = G70Add(form, "shake");
            G70Select(form, shake);
            Check("bilerek-boz: sınırsız efektte (shake) üst sınır 4 ve ipucu YOK", ii.IntensityBox.Maximum == 4 && ii.IntensityHintText == null);

            // Güç'ü hiç okumayan üretici
            G70Remove(form, shake);
            G70Remove(form, mono);
            string clip = s.Execute("addGenerator", new JObject { ["generator"] = "gradient", ["startMs"] = 0, ["durationMs"] = 2000 }).CreatedIds[0];
            form.Timeline.SelectById(clip);
            LayerInspector li = form.LayerInspector;
            Pump(() => li.Visible && li.ItemId == clip, 3000);
            G70Click(li.ScrollHost, li.GeneratorSettingsButton);
            string genFx = s.Document.FindClip(clip).Generator.Id;
            Pump(() => ii.Visible && ii.ItemId == genFx, 3000);
            Check("üretici (gradient) Güç'ü okumuyor: kaydırıcı pasif + 'Güç etkisi yok' ipucu", !ii.IntensityBox.Enabled && ii.IntensityHintText != null && ii.IntensityHintText.StartsWith("Bu üreticide Güç etkisi yok"), ii.IntensityHintText);
            Check("üreticide Süre / Sona kadar / Maske kartı gösterilmez (klibin alanları)", !ii.DurationBox.Visible && !ii.UntilEndSwitch.Visible && !ii.MaskCardShown);
            form.Timeline.ClearSelection();
            s.Execute("removeItem", new JObject { ["id"] = clip });
            Pump(() => false, 150);
        }

        // ---------------------------------------------------------------- B

        private static void G70ParamKeys(EditorForm form)
        {
            Section("G70-B) Parametre ◆: tunnel 'Derinlik' 2000 ms = 0,5 · 5000 ms = 1,4");
            EditorSession s = form.Session;
            ItemInspector ii = form.Inspector;
            Panel scroll = ii.ScrollHost;
            string fx = G70Add(form, "tunnel");
            G70Select(form, fx);
            G70Seek(form, 60);
            var panel = ii.ParamPanel;
            ScrubSlider depth = panel.GetNumeric("depth");
            EditStripButton key = panel.GetKeyButton("depth");
            Check("her sayı satırında ◆ var; anahtarsızken ◇ ve ◀ ▶ gizli; Otomatik keyframe KAPALI",
                panel.FloatParamNames.All(n => panel.GetKeyButton(n) != null) && key.Glyph == "◇" && !panel.GetPrevKeyButton("depth").Visible && !form.Gizmo.AutoKeyframe);
            G70Widths(form, "anahtarsız");

            int h = s.HistoryPosition;
            G70Click(scroll, key);
            Check("gerçek tık ◆ (2000 ms): params.depth anahtarı eklendi, TEK adım (" + G70Keys(s, fx, "params.depth") + ")",
                G70Key(s, fx, "params.depth", 2000) == 0.35 && s.HistoryPosition == h + 1);
            Check("anahtarlı satır işaretli: ◆ dolu + vurgu (Checked), ◀ ▶ görünür, yazı 'Buradaki anahtar 1/1'",
                key.Glyph == "◆" && key.Checked && panel.GetPrevKeyButton("depth").Visible && panel.GetKeyStatus("depth").Contains("1/1"), panel.GetKeyStatus("depth"));
            Check("değeri yazarak 0,5 yap → kafadaki anahtar güncellendi", G70Type(scroll, depth, 0.5) && G70Key(s, fx, "params.depth", 2000) == 0.5, G70Keys(s, fx, "params.depth"));

            G70Seek(form, 150);
            Check("5000 ms'de satır o andaki değeri gösterir (0,5), ◆ yerine ◈ (anahtar başka anda)", Math.Abs(depth.Value - 0.5) < 0.001 && key.Glyph == "◈" && !key.Checked, G70Num(depth.Value) + " " + key.Glyph);
            h = s.HistoryPosition;
            BringIntoView(scroll, depth);
            int dx = (int)Math.Round((1.4 - depth.Value) / (depth.Maximum - depth.Minimum) * depth.Width);
            G70Scrub(scroll, depth, dx);
            double at5 = G70Key(s, fx, "params.depth", 5000);
            Check("gerçek sürükleme 1,4'e: belgede anahtarlar {2000: 0,5 · 5000: " + G70Num(at5) + "} (Otomatik keyframe kapalıyken)",
                G70Key(s, fx, "params.depth", 2000) == 0.5 && Math.Abs(at5 - 1.4) <= 0.012, G70Keys(s, fx, "params.depth"));
            Check("sürüklemenin tamamı TEK geri al adımı", s.HistoryPosition == h + 1, (s.HistoryPosition - h).ToString());
            G70Undo(form);
            Check("Ctrl+Z son anahtar değişikliğini tek adımda geri aldı: yalnız 2000 kaldı, satır 0,5 gösteriyor", G70Keys(s, fx, "params.depth") == "2000:0.5" && Math.Abs(depth.Value - 0.5) < 0.001, G70Keys(s, fx, "params.depth"));
            G70Redo(form);
            Check("Ctrl+Y geri getirdi", Math.Abs(G70Key(s, fx, "params.depth", 5000) - at5) < 1e-9);

            // 3500 ms render'ı iki sabit değerden de farklı
            Func<double, ProjectDocument> constant = v => G70Variant(s,
                G70Cmd("clearKeyframes", new JObject { ["id"] = fx, ["path"] = "params.depth" }),
                G70Cmd("setParam", new JObject { ["id"] = fx, ["name"] = "depth", ["value"] = v }));
            byte[] keyed = G70RenderBytes(s.Snapshot(), 3500, "tunnel_anahtarli");
            Check("3500 ms render'ı sabit 0,5 ve sabit 1,4 render'larından FARKLI",
                !keyed.SequenceEqual(G70RenderBytes(constant(0.5), 3500, "tunnel_05")) && !keyed.SequenceEqual(G70RenderBytes(constant(at5), 3500, "tunnel_14")));

            G70Seek(form, 105);
            Check("3500 ms'de satır ara değeri gösterir (" + G70Num(depth.Value) + ") ve 'Anahtarlı: 2 anahtar'", depth.Value > 0.6 && depth.Value < 1.3 && panel.GetKeyStatus("depth") == "Anahtarlı: 2 anahtar", panel.GetKeyStatus("depth"));
            G70Click(scroll, panel.GetNextKeyButton("depth"));
            Pump(() => form.Transport.PlayheadMs == 5000, 3000);
            Pump(() => false, 250);
            Check("gerçek tık ▶ → kafa 5000 ms'ye; ◆ dolu", form.Transport.PlayheadMs == 5000 && key.Checked, form.Transport.PlayheadMs.ToString());
            G70Click(scroll, panel.GetPrevKeyButton("depth"));
            Pump(() => form.Transport.PlayheadMs == 2000, 3000);
            Pump(() => false, 250);
            Check("gerçek tık ◀ → kafa 2000 ms'ye", form.Transport.PlayheadMs == 2000 && key.Checked && !panel.GetPrevKeyButton("depth").Enabled, form.Transport.PlayheadMs.ToString());
            h = s.HistoryPosition;
            G70Click(scroll, key);
            Check("anahtarın üstünde ◆ tıkı o anahtarı KALDIRIR (tek adım)", double.IsNaN(G70Key(s, fx, "params.depth", 2000)) && s.HistoryPosition == h + 1, G70Keys(s, fx, "params.depth"));
            G70Undo(form);

            // Güç sınırlı efektte de Güç / Görünürlük satırı ◆
            G70Seek(form, 60);
            h = s.HistoryPosition;
            G70Click(scroll, ii.MixKeyButton);
            G70Seek(form, 150);
            G70Type(scroll, ii.MixBox, 40);
            Check("Görünürlük ◆ (2000) + 5000'de değer %40 → mix anahtarları {2000: 1 · 5000: 0,4}", G70Keys(s, fx, "mix") == "2000:1 5000:0.4" && s.HistoryPosition == h + 2, G70Keys(s, fx, "mix"));
            G70Click(scroll, ii.IntensityKeyButton);
            Check("Güç ◆ → intensity anahtarı 5000'de; satır 'Buradaki anahtar 1/1'", G70Key(s, fx, "intensity", 5000) == 1 && ii.IntensityKeyStatus.Contains("1/1"), G70Keys(s, fx, "intensity"));
            G70Widths(form, "anahtarlı satırlar");
            BringIntoView(scroll, depth);
            G70Shots(form, "b_keyframe");

            // K (G79): intensity + mix + efektin BÜTÜN sayı parametreleri (seçim parametresi hariç)
            var keyable = new[] { "intensity", "mix" }.Concat(Effects.Resolve("tunnel").Params.Where(p => p.Type == "float" && p.Choices == null).Select(p => "params." + p.Name));
            G70Seek(form, 195);
            form.Timeline.SelectById(fx);
            h = s.HistoryPosition;
            InvokeCmdKey(form, Keys.K);
            Pump(() => false, 200);
            EffectItem item = s.Document.FindItem(fx);
            string paths = string.Join(",", item.Animations.Where(k => k.Value.Any(x => x.TMs == 6500)).Select(k => k.Key).OrderBy(x => x, StringComparer.Ordinal));
            Check("K: 6500 ms'ye intensity + mix + bütün sayı parametreleri (G79), tek adım (" + paths + ")",
                paths == string.Join(",", keyable.OrderBy(x => x, StringComparer.Ordinal)) && paths.Contains("params.sides") && s.HistoryPosition == h + 1);
            InvokeCmdKey(form, Keys.K);
            Pump(() => false, 200);
            Check("ikinci K aynı andaki anahtarları kaldırdı", !s.Document.FindItem(fx).Animations.Values.Any(k => k.Any(x => x.TMs == 6500)));
            G70Remove(form, fx);
        }

        // ---------------------------------------------------------------- C

        private static void G70EffectMask(EditorForm form)
        {
            Section("G70-C) Efekt maskesi");
            EditorSession s = form.Session;
            ItemInspector ii = form.Inspector;
            Panel scroll = ii.ScrollHost;
            G70Seek(form, 30);
            string fx = G70Add(form, "vignette", new JObject { ["params"] = new JObject { ["strength"] = 2.0, ["radius"] = 0.4, ["softness"] = 0.2 } });
            G70Select(form, fx);
            MaskCard mask = ii.Mask;
            G98Reveal(mask);
            Check("efekt denetçisinde 'Maske' kartı; maske yokken sayı satırları gizli, 'tuvalde düzenle' pasif",
                ii.MaskCardShown && mask.Visible && mask.Card.HeaderText == "Maske" && !mask.RowsShown && !mask.EditButton.Enabled && mask.EditButton.Text == "Maskeyi tuvalde düzenle");
            int h = s.HistoryPosition;
            BringIntoView(scroll, mask.ShapeBox);
            mask.ShapeBox.SelectedIndex = 1;
            Pump(() => false, 200);
            MaskData m = s.Document.FindItem(fx).Mask;
            Check("Şekil = Dikdörtgen → setMask (tek adım), satırlar açıldı", m != null && m.Shape == "rect" && m.W == 0.6 && mask.RowsShown && mask.EditButton.Enabled && s.HistoryPosition == h + 1);
            bool typed = G70Type(scroll, mask.Scrub("mask.w"), 50) && G70Type(scroll, mask.Scrub("mask.h"), 50);
            m = s.Document.FindItem(fx).Mask;
            Check("genişlik / yükseklik %50 yazıldı → belgede 0,5 × 0,5", typed && m.W == 0.5 && m.H == 0.5);
            Check("maske kartı yukarıdan aşağıya: Şekil, X, Y, genişlik, yükseklik, Yumuşaklık, Ters, 'tuvalde düzenle'", G70TopDown(
                mask.ShapeBox.Parent, mask.Scrub("mask.x").Parent, mask.Scrub("mask.y").Parent, mask.Scrub("mask.w").Parent, mask.Scrub("mask.h").Parent,
                mask.Scrub("mask.feather").Parent, mask.InvertSwitch.Parent, mask.EditButton.Parent));
            // G98 Aşama 2: süre "Zaman", karışım modu Ayarlar'ın altındaki "Gelişmiş" bölümünde
            Check("Ayarlar: Güç, Görünürlük; altlarında karışım modu", G70TopDown(ii.IntensityBox.Parent, ii.MixBox.Parent) && ii.TabIndexOf(ii.BlendRow) == 0 && ii.AdvancedCard.Contains(ii.BlendRow));
            G98Reveal(ii.StartRow);
            Check("Zaman yukarıdan aşağıya: Başlangıç, Süre, Sona kadar", G70TopDown(ii.StartRow, ii.DurationBox.Parent, ii.UntilEndSwitch.Parent));

            ProjectDocument noFx = G70Variant(s, G70Cmd("removeItem", new JObject { ["id"] = fx }));
            using (SKBitmap plain = G70Render(noFx, 1000, "maske_efektsiz"))
            {
                int inX = (int)(plain.Width * 0.27), inY = (int)(plain.Height * 0.29), outX = (int)(plain.Width * 0.05), outY = (int)(plain.Height * 0.08);
                using (SKBitmap b = G70Render(s.Snapshot(), 1000, "maske_dikdortgen"))
                    Check("render: maskenin DIŞI efektsiz kareyle aynı, İÇİ farklı", b.GetPixel(outX, outY) == plain.GetPixel(outX, outY) && b.GetPixel(inX, inY) != plain.GetPixel(inX, inY));
                h = s.HistoryPosition;
                G70Click(scroll, mask.InvertSwitch);
                using (SKBitmap b = G70Render(s.Snapshot(), 1000, "maske_ters"))
                    Check("gerçek tık 'Ters' → invert (tek adım); render: DIŞI farklı, İÇİ efektsiz",
                        s.Document.FindItem(fx).Mask.Invert && s.HistoryPosition == h + 1 && b.GetPixel(outX, outY) != plain.GetPixel(outX, outY) && b.GetPixel(inX, inY) == plain.GetPixel(inX, inY));
                G70Click(scroll, mask.InvertSwitch);
            }

            G70Click(scroll, mask.EditButton);
            Check("gerçek tık 'Maskeyi tuvalde düzenle' → tuval maske kipinde, hedef BU efekt; düğme 'Maske düzenlemeyi bitir'",
                form.Gizmo.Mode == GizmoMode.Mask && form.Gizmo.MaskTargetId == fx && form.Gizmo.TargetId == fx && mask.EditButton.Text == "Maske düzenlemeyi bitir");
            Pump(() => false, 400);
            h = s.HistoryPosition;
            G59bDrag(form, new PointD(320, 180), new PointD(384, 180));
            m = s.Document.FindItem(fx).Mask;
            Check("tuvalde maskeyi sağa sürükle → efekt maskesinin x'i ≈ 0,6 (" + G70Num(m.X) + "), tek adım, denetçi aynı efektte",
                Math.Abs(m.X - 0.6) < 0.03 && Math.Abs(m.Y - 0.5) < 0.01 && s.HistoryPosition == h + 1 && ii.ItemId == fx);
            Check("maske satırı tuval sürüklemesini gösteriyor (" + G70Num(mask.Scrub("mask.x").Value) + " %)", Math.Abs(mask.Scrub("mask.x").Value - m.X * 100) < 0.2);
            G70Shots(form, "c_maske_tuval");
            InvokeCmdKey(form, Keys.Escape);
            Pump(() => false, 300);
            Check("Esc maske düzenlemeyi kapatır", form.Gizmo.Mode == GizmoMode.Transform && form.Gizmo.MaskTargetId == null && mask.EditButton.Text == "Maskeyi tuvalde düzenle");

            h = s.HistoryPosition;
            G70Click(scroll, mask.KeyButton("mask.x"));
            G70Seek(form, 90);
            G70Type(scroll, mask.Scrub("mask.x"), 30);
            Check("Maske X ◆ (1000) + 3000'de %30 → mask.x anahtarları (" + G70Keys(s, fx, "mask.x") + ")",
                Math.Abs(G70Key(s, fx, "mask.x", 3000) - 0.3) < 1e-9 && !double.IsNaN(G70Key(s, fx, "mask.x", 1000)) && s.HistoryPosition == h + 2);
            string before = G70Keys(s, fx, "mask.x");
            G70Click(scroll, mask.InvertSwitch);
            Check("maske anahtarlıyken 'Ters' anahtarları SİLMEZ", s.Document.FindItem(fx).Mask.Invert && G70Keys(s, fx, "mask.x") == before, G70Keys(s, fx, "mask.x"));
            G70Click(scroll, mask.InvertSwitch);

            // dikey düzen (uzun pencere). G98 Aşama 2: maske kendi sekmesinde, ortak ayarlar ile parametreler Ayarlar sekmesinde
            Size normal = form.Size;
            G70Tall(form, 1900);   // G98: zaman çizgisi pencerenin %45'i; sağ karta aynı boy kalsın diye pencere daha uzun
            ii.ScrollToTop();
            Pump(() => false, 300);
            G70Widths(form, "maske anahtarlı");
            Rectangle view = ii.ScrollHost.RectangleToScreen(ii.ScrollHost.ClientRectangle);
            Func<Control, bool> inView = c => c.Visible && view.Contains(c.RectangleToScreen(c.ClientRectangle));
            Check("uzun pencerede maskenin tamamı görünür alanda", inView(ii.Mask), view + " / " + ii.Mask.RectangleToScreen(ii.Mask.ClientRectangle));
            G98Tab(ii.TabBar, 0);
            Check("Ayarlar sekmesinde Ortak ayarlar + Parametreler görünür alanda", inView(ii.CommonCard) && inView(ii.ParametersCard));
            G70Shots(form, "c_denetci_uzun");
            form.Size = normal;
            Pump(() => false, 300);

            G98Reveal(mask);
            mask.ShapeBox.SelectedIndex = 0;
            Pump(() => false, 200);
            Check("Şekil = Yok → maske kalktı, anahtarları da; satırlar gizli", s.Document.FindItem(fx).Mask == null && G70Keys(s, fx, "mask.x") == "" && !mask.RowsShown && G70RowsHidden(mask));

            // Denetçi gizliyken ("Liste" sekmesi) maske eklenir / kalkar: dönünce satırlar belgeyle uyumlu olmalı
            mask.ShapeBox.SelectedIndex = 1;
            Pump(() => false, 200);
            form.Tabs.SelectedIndex = 1;
            Pump(() => false, 150);
            s.Execute("setMask", new JObject { ["id"] = fx, ["mask"] = null });
            Pump(() => false, 200);
            form.Tabs.SelectedIndex = 0;
            Pump(() => false, 300);
            Check("denetçi gizliyken maske kalkarsa dönünce satırlar GERÇEKTEN gizli, 'tuvalde düzenle' kartın içinde", G70RowsHidden(mask));
            form.Tabs.SelectedIndex = 1;
            Pump(() => false, 150);
            s.Execute("setMask", new JObject { ["id"] = fx, ["mask"] = new JObject { ["shape"] = "rect", ["x"] = 0.5, ["y"] = 0.5, ["w"] = 0.5, ["h"] = 0.5 } });
            Pump(() => false, 200);
            form.Tabs.SelectedIndex = 0;
            Pump(() => false, 300);
            Check("denetçi gizliyken maske eklenirse dönünce satırlar görünür ve sırada", mask.Scrub("mask.x").Visible && mask.InvertSwitch.Visible && G70TopDown(
                mask.ShapeBox.Parent, mask.Scrub("mask.x").Parent, mask.Scrub("mask.y").Parent, mask.Scrub("mask.w").Parent, mask.Scrub("mask.h").Parent,
                mask.Scrub("mask.feather").Parent, mask.InvertSwitch.Parent, mask.EditButton.Parent) && G70InsideCard(mask, mask.EditButton));
            G70Remove(form, fx);
        }

        // ---------------------------------------------------------------- D

        private static void G70UntilEnd(EditorForm form)
        {
            Section("G70-D) 'Sona kadar' + Süre");
            EditorSession s = form.Session;
            ItemInspector ii = form.Inspector;
            Panel scroll = ii.ScrollHost;
            G70Seek(form, 30);
            string fx = s.Execute("addEffect", new JObject { ["effect"] = "vignette", ["startMs"] = 0 }).CreatedIds[0];
            G70Select(form, fx);
            long total = s.Document.FindItem(fx).Envelope.TotalMs;
            Check("'Süre' kutusu zarf toplamını gösterir (" + ii.DurationBox.Value + " ms), 'Sona kadar' kapalı", ii.DurationBox.Value == total && !ii.UntilEndSwitch.Checked && ii.DurationBox.Enabled);
            ProjectDocument noFx = G70Variant(s, G70Cmd("removeItem", new JObject { ["id"] = fx }));
            byte[] plain = G70RenderBytes(noFx, 7900, "sona_efektsiz");
            Check("bilerek-boz: kapalıyken son karede efekt yok", G70RenderBytes(s.Snapshot(), 7900, "sona_kapali").SequenceEqual(plain));
            int h = s.HistoryPosition;
            G70Click(scroll, ii.UntilEndSwitch);
            EffectItem item = s.Document.FindItem(fx);
            Check("gerçek tık 'Sona kadar' → untilEnd:true, süre 8000, Süre kutusu pasif, TEK adım",
                item.UntilEnd && item.Envelope.TotalMs == 8000 && !ii.DurationBox.Enabled && ii.DurationBox.Value == 8000 && s.HistoryPosition == h + 1, item.Envelope.TotalMs + " / " + ii.DurationBox.Value);
            Check("efekt projenin son karesinde de aktif (render farklı)", !G70RenderBytes(s.Snapshot(), 7900, "sona_acik").SequenceEqual(plain));
            G70Shots(form, "d_sonakadar");
            G70Undo(form);
            Check("Ctrl+Z → kapalı, anahtar da kapalı göründü", !s.Document.FindItem(fx).UntilEnd && !ii.UntilEndSwitch.Checked && ii.DurationBox.Enabled);
            h = s.HistoryPosition;
            Check("Süre'ye 1500 yaz → belgede toplam 1500, TEK adım", G70Type(scroll, ii.DurationBox, 1500) && s.Document.FindItem(fx).Envelope.TotalMs == 1500 && s.HistoryPosition == h + 1,
                s.Document.FindItem(fx).Envelope.TotalMs + " / " + (s.HistoryPosition - h));
            Check("zarf kartındaki 'Tutma' da güncellendi", ii.ParamPanel.HoldBox.Value == s.Document.FindItem(fx).Envelope.HoldMs);
            h = s.HistoryPosition;
            G70Scrub(scroll, ii.DurationBox, 40);
            Check("Süre'yi sürükle → tek adım (" + s.Document.FindItem(fx).Envelope.TotalMs + " ms)", s.Document.FindItem(fx).Envelope.TotalMs > 1500 && s.HistoryPosition == h + 1, (s.HistoryPosition - h).ToString());
            G70Remove(form, fx);
        }

        // ---------------------------------------------------------------- E

        private static void G70ClipEffects(EditorForm form)
        {
            Section("G70-E) Seçili klibe efekt ekle");
            EditorSession s = form.Session;
            ItemInspector ii = form.Inspector;
            EffectListView list = form.EffectList;
            TimelineView tl = form.Timeline;
            G70Seek(form, 30);
            string clip = s.Document.Tracks.SelectMany(t => t.Clips).First(x => x.Transform != null).Id;
            tl.ClearSelection();
            form.Tabs.SelectedIndex = 1;
            Pump(() => false, 200);
            Check("bilerek-boz: klip seçili değilken 'Seçili klibe ekle' bölümü YOK", !list.ClipSectionShown && !list.AddToClipButton.Visible);
            tl.SelectById(clip);
            Pump(() => list.ClipSectionShown, 2000);
            Pump(() => false, 200);
            Check("klip seçiliyken yazılı 'Seçili klibe ekle' düğmesi ve 'henüz efekt yok' satırı",
                list.AddToClipButton.Visible && list.AddToClipButton.Text == "Seçili klibe ekle" && list.ClipCaption.Contains("henüz efekt yok"), list.AddToClipButton.Text);
            list.SelectEffect("vignette");
            int trackItems = s.Document.AllItems().Count(), h = s.HistoryPosition;
            G70Click(null, list.AddToClipButton);
            ClipItem c = s.Document.FindClip(clip);
            Check("gerçek tık → vinyet KLİBE bağlı (effects izi değişmedi), tek adım", c.Effects.Count == 1 && c.Effects[0].Effect == "vignette" && s.Document.AllItems().Count() == trackItems && s.HistoryPosition == h + 1);
            string fx = c.Effects.Count > 0 ? c.Effects[0].Id : null;
            if (fx == null) return;
            Check("listede klibin efekt satırı: 'Vinyet — ayarla' (iç kimlik yok) + 'Sil'", list.ClipEffectButtons.Count == 1 && list.ClipEffectButtons[0].Text.EndsWith(" — ayarla") && !list.ClipEffectButtons[0].Text.Contains(fx) && list.ClipEffectDeleteButtons.Count == 1);
            G70Shots(form, "e_klibe_liste");
            G70Click(null, list.ClipEffectButtons[0]);
            Pump(() => ii.Visible && ii.ItemId == fx, 2000);
            Check("gerçek tık 'ayarla' → Parametreler sekmesi, denetçide klip efekti, '← Klip ayarlarına dön'", form.Tabs.SelectedIndex == 0 && ii.Visible && !form.LayerInspector.Visible && ii.ItemId == fx && ii.ClipBackShown && ii.BackToClipButton.Visible);
            Check("denetçi baştan açılır: dönüş düğmesi görünür alanda", ii.ScrollHost.RectangleToScreen(ii.ScrollHost.ClientRectangle).Contains(ii.BackToClipButton.RectangleToScreen(ii.BackToClipButton.ClientRectangle)));
            G70Shots(form, "e_klip_efekti_denetci");

            // klip efektinde maske tuvalden: klip değil efekt maskesi değişir
            ii.Mask.ShapeBox.SelectedIndex = 2;
            Pump(() => false, 200);
            G70Click(ii.ScrollHost, ii.Mask.EditButton);
            Pump(() => false, 400);
            double clipX = s.Document.FindClip(clip).Transform.X;
            G59bDrag(form, new PointD(320, 180), new PointD(256, 180));
            EffectItem item = s.Document.FindItem(fx);
            Check("klip efektinde 'tuvalde düzenle': sürükleme EFEKT maskesini taşır (x ≈ 0,4: " + G70Num(item.Mask.X) + "), klip yerinde",
                form.Gizmo.TargetId == fx && Math.Abs(item.Mask.X - 0.4) < 0.03 && s.Document.FindClip(clip).Transform.X == clipX && s.Document.FindClip(clip).Mask == null);
            // maske kipinde boşa tıklamak seçimi bozmaz
            G59bDrag(form, new PointD(10, 10), new PointD(60, 40));
            Check("maske kipinde maskenin dışına sürüklemek klibi taşımaz", s.Document.FindClip(clip).Transform.X == clipX && form.Gizmo.MaskTargetId == fx);
            G70Click(ii.ScrollHost, ii.Mask.EditButton);
            Check("ikinci tık 'Maske düzenlemeyi bitir' → kip kapandı", form.Gizmo.MaskTargetId == null && form.Gizmo.Mode == GizmoMode.Transform);

            ii.ScrollToTop();
            G70Click(ii.ScrollHost, ii.BackToClipButton);
            Pump(() => form.LayerInspector.Visible, 2000);
            Check("gerçek tık '← Klip ayarlarına dön' → katman denetçisi, aynı klip", form.LayerInspector.Visible && form.LayerInspector.ItemId == clip);

            long origin = s.Document.OriginOf(s.Document.FindItem(fx));
            s.Execute("moveClip", new JObject { ["id"] = clip, ["startMs"] = 1000 });
            Pump(() => false, 200);
            Check("klip taşınınca efekt de taşınır (" + origin + " → " + s.Document.OriginOf(s.Document.FindItem(fx)) + ")", s.Document.OriginOf(s.Document.FindItem(fx)) == origin + 1000);
            G70Undo(form);

            tl.SelectById(clip);
            form.Tabs.SelectedIndex = 1;
            Pump(() => list.ClipSectionShown && list.ClipEffectDeleteButtons.Count == 1, 2000);
            Pump(() => false, 200);
            h = s.HistoryPosition;
            G70Click(null, list.ClipEffectDeleteButtons[0]);
            Pump(() => s.Document.FindClip(clip).Effects.Count == 0, 2000);
            Check("gerçek tık 'Sil' → klip efekti silindi (tek adım)", s.Document.FindClip(clip).Effects.Count == 0 && s.HistoryPosition == h + 1 && list.ClipEffectButtons.Count == 0);
            G70Undo(form);
            Check("Ctrl+Z geri getirdi, satır yeniden listede", s.Document.FindClip(clip).Effects.Count == 1 && list.ClipEffectButtons.Count == 1);
            G70Undo(form);   // maske sürüklemesi vb. gerekmez; klip efekti temizlensin
            if (s.Document.FindItem(fx) != null) s.Execute("removeItem", new JObject { ["id"] = fx });
            Pump(() => false, 200);

            // "Liste" sekmesindeyken seçim değişirse Parametreler'e dönünce doğru denetçi görünür (eskisi örtmez)
            string other = G70Add(form, "mono");
            G70Select(form, other);
            form.Tabs.SelectedIndex = 1;
            Pump(() => false, 150);
            tl.SelectById(clip);
            Pump(() => false, 150);
            form.Tabs.SelectedIndex = 0;
            Pump(() => false, 250);
            Check("Liste sekmesinde klip seçip Parametreler'e dönünce YALNIZ katman denetçisi görünür", form.LayerInspector.Visible && !ii.Visible, "katman " + form.LayerInspector.Visible + " / efekt " + ii.Visible);
            G70Remove(form, other);

            // kütüphaneden bırakma
            tl.ClearSelection();
            tl.SelectById(clip);
            Pump(() => list.ClipSectionShown, 2000);
            var data = new TimelineDropData { Kind = TimelineDropKind.Effect, EffectRef = "vignette", Title = "Vinyet" };
            string json = s.Document.ToJson();
            DropOnTimeline(tl, data, 1500, 0);
            bool menu = Pump(() => list.ClipDropMenu != null && list.ClipDropMenu.Visible, 2000);
            Check("kütüphaneden seçili klibin süresine bırak → menü: 'Seçili klibe ekle' / 'Efekt izine ekle'; belge henüz değişmedi",
                menu && list.ClipDropMenu.Items.Count == 2 && list.ClipDropMenu.Items[0].Text == "Seçili klibe ekle" && s.Document.ToJson() == json);
            if (menu)
            {
                G59ClickMenuItem(list.ClipDropMenu, "Seçili klibe ekle");
                Pump(() => s.Document.FindClip(clip).Effects.Count == 1, 2000);
                EffectItem dropped = s.Document.FindClip(clip).Effects.FirstOrDefault();
                Check("menüden 'Seçili klibe ekle' → klip efekti, başlangıcı bırakılan an (klibe göre " + (dropped == null ? -1 : dropped.StartMs) + " ms)",
                    dropped != null && Math.Abs(dropped.StartMs - 1500) <= 40 && s.Document.AllItems().Count() == trackItems);
            }
            tl.ClearSelection();
            tl.SelectById(clip);
            Pump(() => list.ClipSectionShown, 2000);
            DropOnTimeline(tl, data, 2000, 0);
            if (Pump(() => list.ClipDropMenu != null && list.ClipDropMenu.Visible, 2000))
            {
                G59ClickMenuItem(list.ClipDropMenu, "Efekt izine ekle (altındaki her şeye)");
                Pump(() => s.Document.AllItems().Count() == trackItems + 1, 2000);
                Check("menüden 'Efekt izine ekle' → eskisi gibi effects izine", s.Document.AllItems().Count() == trackItems + 1 && s.Document.FindClip(clip).Effects.Count == 1);
            }
            else Check("ikinci bırakmada menü açıldı", false);
            tl.ClearSelection();
            Pump(() => false, 200);
            int now = s.Document.AllItems().Count();
            DropOnTimeline(tl, data, 2500, 0);
            Pump(() => false, 200);
            Check("bilerek-boz: klip seçili değilken bırakma menü açmaz, doğrudan effects izine ekler", list.ClipDropMenu == null && s.Document.AllItems().Count() == now + 1);

            foreach (string id in s.Document.AllItems().Select(x => x.Id).Concat(s.Document.FindClip(clip).Effects.Select(x => x.Id)).ToList())
                G70Remove(form, id);
        }

        // ---------------------------------------------------------------- F

        private static void G70ModulatorDetails(EditorForm form)
        {
            Section("G70-F) Modülatör ayrıntıları");
            EditorSession s = form.Session;
            ItemInspector ii = form.Inspector;
            Panel scroll = ii.ScrollHost;
            string fx = G70Add(form, "shake");
            G70Select(form, fx);
            ModulationSection mod = ii.Modulation;
            Func<string, ModulatorSpecView> spec = target => G70Spec(s, fx, target);
            Check("bilerek-boz: bağlantı yokken 'Hepsini kaldır' yok", mod.ClearAllButton == null);

            mod.Choose("intensity", "lfo");
            Pump(() => false, 200);
            int h = s.HistoryPosition;
            ComboOf(scroll, mod.ShapeBox("intensity"), 2);
            Check("'Dalga şekli' = Kare → lfo.shape square (tek adım)", spec("intensity").Shape == "square" && s.HistoryPosition == h + 1);
            Check("'Evre' 0,25 → lfo.phase 0,25 (tek adım); şekil korunur", G70Type(scroll, mod.PhaseSlider("intensity"), 0.25) && spec("intensity").Phase == 0.25 && spec("intensity").Shape == "square" && s.HistoryPosition == h + 2,
                spec("intensity").Phase + " / " + (s.HistoryPosition - h));
            h = s.HistoryPosition;
            G70Scrub(scroll, mod.AmountSlider("intensity"), 30);
            Check("miktar sürüklemesi tek adım; şekil / evre korunur", s.HistoryPosition == h + 1 && spec("intensity").Phase == 0.25 && spec("intensity").Shape == "square", (s.HistoryPosition - h).ToString());
            Check("'Hepsini kaldır' yazılı düğmesi göründü", mod.ClearAllButton != null && mod.ClearAllButton.Text == "Hepsini kaldır");

            mod.Choose("mix", "beat");
            Pump(() => false, 200);
            h = s.HistoryPosition;
            G70Click(scroll, mod.AccentsSwitch("mix"));
            G70Click(scroll, mod.StrengthSwitch("mix"));
            ComboOf(scroll, mod.EveryBox("mix"), 2);
            Check("vuruş: 'Yalnız vurgular' + 'Şiddete göre' gerçek tık, 'Her 4. vuruş' → belgede; her biri ayrı adım",
                spec("mix").Accents && spec("mix").Strength && spec("mix").Every == 4 && s.HistoryPosition == h + 3, (s.HistoryPosition - h).ToString());
            G70Click(scroll, mod.CurvePicker("mix"));
            bool popup = mod.Popup != null;
            Check("'Sönüm eğrisi' düğmesine gerçek tık → eğri galerisi açıldı", popup);
            if (popup) { mod.Popup.Close(); Pump(() => false, 150); }

            string wav = Path.Combine(_dir, "g70_ses.wav");
            Ffmpeg("-f lavfi -i \"sine=frequency=220:duration=3\" -ar 48000 -ac 2 \"" + wav + "\"");
            string md = s.Execute("addMedia", new JObject { ["path"] = wav, ["durationMs"] = 3000 }).CreatedIds[0];
            Pump(() => false, 300);
            RoundComboBox media = mod.MediaBox("mix");
            // listede ses dosyası ve sesi olabilecek videolar (belgede 'sesi yok' yazmayanlar) durur
            List<string> names = media == null ? new List<string>() : media.Items.Cast<object>().Select(Convert.ToString).ToList();
            int at = names.FindIndex(n => n.StartsWith(md + " · ", StringComparison.Ordinal));
            Check("'Ses kaynağı' listesi: önce Otomatik, projeye eklenen ses dosyası listede (" + string.Join(" | ", names) + ")", names.Count >= 2 && names[0] == "Otomatik (ilk ses)" && at > 0);
            ComboOf(scroll, media, Math.Max(0, at));
            Check("ses kaynağı seç → beat.media = " + md, spec("mix").Media == md, spec("mix").Media);
            ComboOf(scroll, mod.MediaBox("mix"), 0);
            Check("'Otomatik' → media alanı belgeden kalktı; öteki ayarlar korundu", spec("mix").Media == null && spec("mix").Every == 4 && spec("mix").Accents);

            mod.Choose("params.amplitude", "noise");
            Pump(() => false, 200);
            Check("gürültü: 'Tohum' 77 → noise.seed", G70Type(scroll, mod.SeedSlider("params.amplitude"), 77) && spec("params.amplitude").Seed == 77);
            mod.Choose("params.frequency", "level");
            Pump(() => false, 200);
            Check("ses düzeyi: 'Yumuşatma' 200 ms → level.smoothMs", G70Type(scroll, mod.SmoothSlider("params.frequency"), 200) && spec("params.frequency").Smooth == 200);

            BringIntoView(scroll, mod.ShapeBox("intensity"));
            G70Shots(form, "f_modulator");
            Size normal = form.Size;
            G70Tall(form, 1500);
            Pump(() => false, 300);
            BringIntoView(scroll, mod.ShapeBox("intensity"));
            G70Shots(form, "f_modulator_uzun");
            form.Size = normal;
            Pump(() => false, 300);

            h = s.HistoryPosition;
            G70Click(scroll, mod.ClearAllButton);
            Check("gerçek tık 'Hepsini kaldır' → 0 modülatör, TEK adım", s.Document.FindItem(fx).Modulators.Count == 0 && s.HistoryPosition == h + 1 && mod.ClearAllButton == null);
            G70Undo(form);
            Check("tek Ctrl+Z dördünü de geri getirdi (kare, 0,25)", s.Document.FindItem(fx).Modulators.Count == 4 && spec("intensity").Shape == "square" && spec("intensity").Phase == 0.25);
            G70Remove(form, fx);
        }

        /// <summary>Açılır kutu: görünür yapıp kullanıcının seçtiği sırayı verir (açılır listenin kendisi kit testlerinde sınanır).</summary>
        private static void ComboOf(Panel scroll, RoundComboBox box, int index)
        {
            BringIntoView(scroll, box);
            box.SelectedIndex = index;
            Pump(() => false, 200);
        }

        private sealed class ModulatorSpecView
        {
            public string Shape, Media;
            public double Phase;
            public bool Accents, Strength;
            public int Every, Seed, Smooth;
        }

        private static ModulatorSpecView G70Spec(EditorSession s, string id, string target)
        {
            var m = s.Document.FindItem(id).Modulators.First(x => x.Target == target);
            return new ModulatorSpecView
            {
                Shape = m.LfoShape, Phase = m.LfoPhase, Media = m.Media, Accents = m.AccentsOnly, Strength = m.UseStrength, Every = m.Every, Seed = m.NoiseSeed, Smooth = m.SmoothMs
            };
        }
    }
}
