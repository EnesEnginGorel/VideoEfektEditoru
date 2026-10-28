using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Settings;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace ThemeUiSandbox
{
    /// <summary>
    /// Tema sistemi (UiTheme, UserSettings, ThemeApplier) ve kontrol kiti (RoundButton, CardPanel, ModernSlider, NumberBox,
    /// SegmentedTabs, ToggleSwitch, ColorSwatch) testi. Argümansız çalışır; DB gerekmez. Gerçek bir Application.Run mesaj döngüsü
    /// içinde çalışır; fare/klavye Win32 mesajlarıyla (SendMessage) gönderilir. Kullanıcının gerçek settings.json'una DOKUNMAZ.
    /// </summary>
    internal static partial class Program
    {
        private static int _failed;
        private static int _total;
        private static string _dir;

        private static void Check(string name, bool ok, string detail = null)
        {
            _total++;
            if (!ok) _failed++;
            Console.WriteLine((ok ? "GEÇTİ  " : "KALDI  ") + name + (!ok && detail != null ? "\n         -> " + detail : ""));
        }

        [STAThread]
        private static int Main()
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess();
            Console.OutputEncoding = new UTF8Encoding(false);
            // İşlenmemiş istisna modal pencere açıp check.ps1'i kilitlemesin: konsola yaz, çıkış kodu 1
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Console.WriteLine("KALDI  işlenmemiş istisna: " + e.ExceptionObject); Environment.Exit(1); };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            _dir = Path.Combine(Path.GetTempPath(), "ThemeUiSandbox");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            Directory.CreateDirectory(_dir);
            // Gerçek kullanıcı ayarına dokunma
            UserSettings.PathOverride = Path.Combine(_dir, "settings.json");

            // Gerçek mesaj döngüsü: testler döngü başlayınca bir zamanlayıcıdan UI iş parçacığında koşar
            var ctx = new ApplicationContext();
            var starter = new Timer { Interval = 50 };
            starter.Tick += (s, e) =>
            {
                starter.Stop();
                try { RunAll(); }
                catch (Exception ex) { _failed++; Console.WriteLine("KALDI  Beklenmeyen istisna: " + ex); }
                ctx.ExitThread();
            };
            starter.Start();
            Application.Run(ctx);

            Console.WriteLine();
            if (_failed == 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ (" + _total + ")"); return 0; }
            Console.WriteLine(_failed + " kontrol KALDI (" + _total + " içinden)");
            return 1;
        }

        private static void RunAll()
        {
            Console.WriteLine("== 1) Kontrast kapısı ==");
            TestContrast();
            Console.WriteLine("== 2) Tema saklama ==");
            TestSettings();
            Console.WriteLine("== 3) Özyinelemeli Apply ==");
            TestApply();
            Console.WriteLine("== 4) ModernSlider ==");
            TestSlider();
            Console.WriteLine("== 5) NumberBox ==");
            TestNumberBox();
            Console.WriteLine("== 6) RoundButton / SegmentedTabs / ToggleSwitch ==");
            TestSimpleControls();
            Console.WriteLine("== 6b) CardPanel kenarı / RoundProgressBar (G24) ==");
            TestCardBorder();
            TestProgressBar();
            Console.WriteLine("== 6c) Yerli kaydırma çubuğu: gerçek ekran ölçümü (bilgi amaçlı) ==");
            TestNativeScrollProbe();
            Console.WriteLine("== 6d) ThinScrollBar / devre dışı düğme / kategori / metin kutusu / combo (G25) ==");
            TestThinScrollBar();
            TestDisabledButtonText();
            TestCategoryColors();
            TestRoundInputBox();
            TestRoundComboBox();
            Console.WriteLine("== 7) Galeri PNG ==");
            TestGallery();
            Console.WriteLine("== 8) Hocanın formları koyu/açık temada (G36) ==");
            TestClassicForms();
            Console.WriteLine("== 9) Şifremi hatırla: DPAPI kaydı ve giriş formu (G36) ==");
            TestRememberedCredentials();
            TestLoginRemember();
            UiTheme.SetTheme(ThemeKind.Dark);
        }

        // ================================================================ Win32 yardımcıları

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_LBUTTONDBLCLK = 0x203;

        private static IntPtr Pt(int x, int y) { return (IntPtr)((y << 16) | (x & 0xFFFF)); }

        private static void Down(Control c, int x, int y) { SendMessage(c.Handle, WM_MOUSEMOVE, IntPtr.Zero, Pt(x, y)); SendMessage(c.Handle, WM_LBUTTONDOWN, (IntPtr)1, Pt(x, y)); }
        private static void Up(Control c, int x, int y) { SendMessage(c.Handle, WM_LBUTTONUP, IntPtr.Zero, Pt(x, y)); }
        private static void Click(Control c, int x, int y) { Down(c, x, y); Up(c, x, y); }
        private static void DoubleClick(Control c, int x, int y)
        {
            Click(c, x, y);
            SendMessage(c.Handle, WM_LBUTTONDBLCLK, (IntPtr)1, Pt(x, y));
            Up(c, x, y);
        }
        private static void Key(Control c, Keys k)
        {
            SendMessage(c.Handle, WM_KEYDOWN, (IntPtr)(int)k, IntPtr.Zero);
            SendMessage(c.Handle, WM_KEYUP, (IntPtr)(int)k, IntPtr.Zero);
        }

        /// <summary>Korumalı OnClick'i çağırır (CheckBox'ta PerformClick yok; fare yolu pencere sırasına bağlı).</summary>
        private static void InvokeClick(Control c)
        {
            typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(c, new object[] { EventArgs.Empty });
        }

        private static Form NewShownForm(int w, int h)
        {
            var f = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ClientSize = new Size(w, h), ShowInTaskbar = false, TopMost = true };   // TopMost: WinForms Click, ekran noktasındaki pencereye bakar
            UiTheme.Apply(f);
            f.Show();
            Application.DoEvents();
            return f;
        }

        private static bool Same(Color a, Color b) { return a.ToArgb() == b.ToArgb(); }
        private static string Hex(Color c) { return "#" + (c.ToArgb() & 0xFFFFFF).ToString("X6"); }

        // ================================================================ 1) Kontrast

        private static void TestContrast()
        {
            foreach (ThemeKind kind in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                ThemePalette p = UiTheme.PaletteOf(kind);
                string n = kind.ToString();
                GateContrast(n + " Text/Background", p.Text, p.Background, 7.0);
                GateContrast(n + " Text/SurfaceRaised", p.Text, p.SurfaceRaised, 7.0);
                GateContrast(n + " MutedText/Background", p.MutedText, p.Background, 4.5);
                GateContrast(n + " MutedText/SurfaceRaised", p.MutedText, p.SurfaceRaised, 4.5);
                GateContrast(n + " AccentText/Accent", p.AccentText, p.Accent, 4.5);
                GateContrast(n + " DangerText/Danger", p.DangerText, p.Danger, 4.5);   // Danger düğmesinin yazısı (G24)
                GateContrast(n + " Danger/Surface", p.Danger, p.Surface, 4.5);
                GateContrast(n + " Accent/Surface", p.Accent, p.Surface, 3.0);
            }
        }

        private static void GateContrast(string name, Color fg, Color bg, double min)
        {
            double ratio = UiTheme.Contrast(fg, bg);
            Check("Kontrast " + name + " = " + ratio.ToString("0.0", CultureInfo.InvariantCulture) + " (≥ " + min.ToString("0.0", CultureInfo.InvariantCulture) + ")", ratio >= min,
                Hex(fg) + " / " + Hex(bg));
        }

        // ================================================================ 2) Ayar saklama

        private static void TestSettings()
        {
            string path = UserSettings.FilePath;
            UiTheme.SetTheme(ThemeKind.Light);
            Check("SetTheme(Light) → Background #F3F4F6", Hex(UiTheme.Background) == "#F3F4F6", Hex(UiTheme.Background));
            Check("settings.json yazıldı", File.Exists(path));
            string theme = null; int version = 0;
            try { var o = JObject.Parse(File.ReadAllText(path)); theme = (string)o["theme"]; version = (int)o["schemaVersion"]; } catch (Exception ex) { theme = "okunamadı: " + ex.Message; }
            Check("settings.json theme = light, schemaVersion = 1", theme == "light" && version == 1, theme + " v" + version);
            Check("Atomik yazım: .tmp artığı kalmadı", !File.Exists(path + ".tmp"));

            UiTheme.SetTheme(ThemeKind.Dark);
            UserSettings.SaveTheme(ThemeKind.Light);          // dosya Light, bellekteki tema Dark
            UiTheme.LoadSaved();
            Check("LoadSaved → Light", UiTheme.Current == ThemeKind.Light);

            File.WriteAllText(path, "{{{ bozuk json");
            bool threw = false;
            try { UiTheme.LoadSaved(); } catch (Exception) { threw = true; }
            Check("Bozuk settings.json → Dark, istisna yok", !threw && UiTheme.Current == ThemeKind.Dark);

            File.Delete(path);
            UiTheme.SetTheme(ThemeKind.Light);
            File.Delete(path);
            UiTheme.LoadSaved();
            Check("settings.json yok → Dark", UiTheme.Current == ThemeKind.Dark);
        }

        // ================================================================ 3) Apply

        /// <summary>"Kendim boyarım" işaretli kontrol: Apply ona dokunmaz, yalnız ApplyTheme çağırır.</summary>
        private sealed class AwareProbe : Panel, IThemeAware
        {
            public int ApplyCount;
            public readonly TextBox Child = new TextBox();
            public AwareProbe() { BackColor = Color.HotPink; Controls.Add(Child); }
            public void ApplyTheme() { ApplyCount++; }
        }

        private static void TestApply()
        {
            UiTheme.SetTheme(ThemeKind.Dark);
            var f = new Form { ClientSize = new Size(500, 400) };
            var tb = new TextBox();
            var cb = new ComboBox();
            var grid = new DataGridView();
            grid.Columns.Add("a", "A");
            grid.Rows.Add("1");
            var btn = new Button { Text = "Tamam" };
            var lbl = new Label { Text = "Etiket" };
            var nud = new NumericUpDown();
            var panel = new Panel { BackColor = UiTheme.Surface };
            var muted = new Label { Text = "Soluk", ForeColor = UiTheme.MutedText };
            panel.Controls.Add(muted);
            var aware = new AwareProbe();
            f.Controls.AddRange(new Control[] { tb, cb, grid, btn, lbl, nud, panel, aware });

            UiTheme.Apply(f);
            Check("Apply (Koyu): TextBox.BackColor == InputBackground", Same(tb.BackColor, UiTheme.InputBackground), Hex(tb.BackColor));
            Check("Apply (Koyu): ComboBox InputBackground + Flat", Same(cb.BackColor, UiTheme.InputBackground) && cb.FlatStyle == FlatStyle.Flat);
            Check("Apply (Koyu): DataGridView.BackgroundColor == Surface", Same(grid.BackgroundColor, UiTheme.Surface), Hex(grid.BackgroundColor));
            Check("Apply (Koyu): DataGridView seçim = Accent/AccentText, başlık stili özel",
                Same(grid.DefaultCellStyle.SelectionBackColor, UiTheme.Accent) && Same(grid.DefaultCellStyle.SelectionForeColor, UiTheme.AccentText) && !grid.EnableHeadersVisualStyles);
            Check("Apply (Koyu): Button FlatStyle.Flat + SurfaceRaised", btn.FlatStyle == FlatStyle.Flat && Same(btn.BackColor, UiTheme.SurfaceRaised));
            Check("Apply (Koyu): Label.ForeColor == Text", Same(lbl.ForeColor, UiTheme.Text), Hex(lbl.ForeColor));
            Check("Apply (Koyu): NumericUpDown InputBackground", Same(nud.BackColor, UiTheme.InputBackground));
            Check("Apply (Koyu): form zemini Background", Same(f.BackColor, UiTheme.Background));
            Check("Apply (Koyu): Surface zeminli panel Surface kaldı, soluk etiket MutedText kaldı",
                Same(panel.BackColor, UiTheme.Surface) && Same(muted.ForeColor, UiTheme.MutedText));
            Check("IThemeAware işaretli kontrol atlandı (rengi ve çocuğu değişmedi, ApplyTheme çağrıldı)",
                Same(aware.BackColor, Color.HotPink) && Same(aware.Child.BackColor, SystemColors.Window) && aware.ApplyCount >= 1,
                Hex(aware.BackColor) + " / " + Hex(aware.Child.BackColor) + " / " + aware.ApplyCount);

            // Apply çağırmayan form (hocanın formu benzetimi)
            var teacher = new Form();
            var teacherBox = new TextBox();
            var teacherBtn = new Button();
            teacher.Controls.Add(teacherBox);
            teacher.Controls.Add(teacherBtn);
            Color teacherBack = teacher.BackColor, boxBack = teacherBox.BackColor;
            FlatStyle teacherFlat = teacherBtn.FlatStyle;

            int applyBefore = aware.ApplyCount;
            UiTheme.SetTheme(ThemeKind.Light);
            Check("SetTheme(Light): TextBox yeniden boyandı (#FFFFFF)", Hex(tb.BackColor) == "#FFFFFF" && Same(tb.BackColor, UiTheme.InputBackground), Hex(tb.BackColor));
            Check("SetTheme(Light): form zemini #F3F4F6", Hex(f.BackColor) == "#F3F4F6", Hex(f.BackColor));
            Check("SetTheme(Light): Label metni #1F2328", Hex(lbl.ForeColor) == "#1F2328", Hex(lbl.ForeColor));
            Check("SetTheme(Light): DataGridView Surface (#FFFFFF), seçim #2F5BD8", Hex(grid.BackgroundColor) == "#FFFFFF" && Hex(grid.DefaultCellStyle.SelectionBackColor) == "#2F5BD8");
            Check("SetTheme(Light): soluk etiket yeni MutedText (#5F6672) kaldı", Hex(muted.ForeColor) == "#5F6672", Hex(muted.ForeColor));
            Check("SetTheme(Light): IThemeAware kontrole yine ApplyTheme çağrıldı, rengi bozulmadı", aware.ApplyCount > applyBefore && Same(aware.BackColor, Color.HotPink));
            Check("Apply çağırmayan form SetTheme sonrası DEĞİŞMEDİ",
                Same(teacher.BackColor, teacherBack) && Same(teacherBox.BackColor, boxBack) && teacherBtn.FlatStyle == teacherFlat);

            UiTheme.SetTheme(ThemeKind.Dark);
            Check("Açık → Koyu: Surface rolü korundu (panel Surface, TextBox Input — açıkta ikisi de beyazdı)",
                Same(panel.BackColor, UiTheme.Surface) && Same(tb.BackColor, UiTheme.InputBackground) && Same(muted.ForeColor, UiTheme.MutedText),
                Hex(panel.BackColor) + " / " + Hex(tb.BackColor));

            var late = new TextBox();
            panel.Controls.Add(late);
            Check("Sonradan eklenen çocuk da boyanır", Same(late.BackColor, UiTheme.InputBackground), Hex(late.BackColor));

            f.Dispose();
            teacher.Dispose();
        }

        // ================================================================ 4) ModernSlider

        private static void TestSlider()
        {
            UiTheme.SetTheme(ThemeKind.Dark);
            var f = NewShownForm(400, 120);
            var s = new ModernSlider { Left = 20, Top = 20, Width = 300, Minimum = 0, Maximum = 80, SmallStep = 1, LargeStep = 10, DefaultValue = 12 };
            f.Controls.Add(s);
            Application.DoEvents();
            s.Value = 12;
            int changed = 0, committed = 0;
            s.ValueChanged += (a, b) => changed++;
            s.ValueCommitted += (a, b) => committed++;
            s.Focus();

            Key(s, Keys.Right);
            Check("Slider: → tuşu +SmallStep (12 → 13)", Math.Abs(s.Value - 13) < 1e-9, s.Value.ToString(CultureInfo.InvariantCulture));
            Key(s, Keys.PageUp);
            Check("Slider: PageUp +LargeStep (13 → 23)", Math.Abs(s.Value - 23) < 1e-9, s.Value.ToString(CultureInfo.InvariantCulture));
            Key(s, Keys.Home);
            Check("Slider: Home = Minimum", s.Value == 0, s.Value.ToString(CultureInfo.InvariantCulture));
            Key(s, Keys.End);
            Check("Slider: End = Maximum", s.Value == 80, s.Value.ToString(CultureInfo.InvariantCulture));
            Key(s, Keys.Right);
            Check("Slider: Maximum'u aşmaz", s.Value == 80);
            Check("Slider: her tuş ValueCommitted verdi (5 tuş)", committed == 5, committed.ToString());

            DoubleClick(s, 150, s.Height / 2);
            Check("Slider: çift tık → DefaultValue (12)", Math.Abs(s.Value - 12) < 1e-9, s.Value.ToString(CultureInfo.InvariantCulture));

            committed = 0;
            s.Value = 0;
            changed = 0;
            // İz 12..288 (Height/2 = 12 kenar payı): %50 → x = 150
            Click(s, 150, s.Height / 2);
            Check("Slider: fare ile %50'ye tıklama → 40 (±1)", Math.Abs(s.Value - 40) <= 1.0, s.Value.ToString(CultureInfo.InvariantCulture));
            Check("Slider: tıklamada ValueCommitted tam bir kez", committed == 1, committed.ToString());
            Check("Slider: ValueChanged tetiklendi", changed >= 1);

            // Sürükleme: bırakana kadar commit yok
            committed = 0;
            Down(s, 150, s.Height / 2);
            SendMessage(s.Handle, WM_MOUSEMOVE, (IntPtr)1, Pt(250, s.Height / 2));
            Check("Slider: sürüklerken ValueCommitted yok, değer ilerledi", committed == 0 && s.Value > 60, s.Value.ToString(CultureInfo.InvariantCulture));
            Up(s, 250, s.Height / 2);
            Check("Slider: bırakınca ValueCommitted bir kez", committed == 1, committed.ToString());

            f.Dispose();
        }

        // ================================================================ 5) NumberBox

        private static void TestNumberBox()
        {
            var f = NewShownForm(400, 120);
            var n = new NumberBox { Left = 20, Top = 20, Width = 160, Minimum = 0, Maximum = 100, DecimalPlaces = 1, Increment = 0.5m, Unit = "px" };
            f.Controls.Add(n);
            Application.DoEvents();
            int changed = 0;
            n.ValueChanged += (a, b) => changed++;

            n.EditText = "12,5"; n.CommitText();
            Check("NumberBox: \"12,5\" → 12.5", n.Value == 12.5m, n.Value.ToString(CultureInfo.InvariantCulture));
            n.Value = 0;
            n.EditText = "12.5"; n.CommitText();
            Check("NumberBox: \"12.5\" → 12.5", n.Value == 12.5m, n.Value.ToString(CultureInfo.InvariantCulture));
            Check("NumberBox: ValueChanged tetiklendi", changed >= 2, changed.ToString());

            n.EditText = "abc"; n.CommitText();
            Check("NumberBox: \"abc\" → eski değer (12.5) + hata durumu", n.Value == 12.5m && n.HasError, n.Value + " / hata=" + n.HasError);
            Check("NumberBox: hata sonrası kutu eski değeri gösteriyor", NumberBox.TryParse(n.EditText, out decimal shown) && shown == 12.5m, n.EditText);

            n.EditText = "999"; n.CommitText();
            Check("NumberBox: Maximum aşımı → Maximum (100)", n.Value == 100m, n.Value.ToString(CultureInfo.InvariantCulture));
            n.EditText = "-5"; n.CommitText();
            Check("NumberBox: Minimum altı → Minimum (0)", n.Value == 0m, n.Value.ToString(CultureInfo.InvariantCulture));

            n.Value = 10;
            Key(n.InnerTextBox, Keys.Up);
            Check("NumberBox: ↑ tuşu +Increment (10 → 10.5)", n.Value == 10.5m, n.Value.ToString(CultureInfo.InvariantCulture));
            Key(n.InnerTextBox, Keys.Down);
            Check("NumberBox: ↓ tuşu −Increment (→ 10)", n.Value == 10m, n.Value.ToString(CultureInfo.InvariantCulture));

            n.Value = 20;
            Click(n, n.Width - UiTheme.SpinnerWidth, 4);   // ▲ bölgesi
            Check("NumberBox: ▲ düğmesi +Increment", n.Value == 20.5m, n.Value.ToString(CultureInfo.InvariantCulture));
            f.Dispose();
        }

        // ================================================================ 6) Basit kontroller

        private static void TestSimpleControls()
        {
            var f = NewShownForm(500, 200);
            var b = new RoundButton { Text = "Düğme", Left = 20, Top = 20 };
            var off = new RoundButton { Text = "Pasif", Left = 160, Top = 20, Enabled = false };
            var tabs = new SegmentedTabs { Left = 20, Top = 70, Width = 320 };
            tabs.Items.Add("Bir"); tabs.Items.Add("İki"); tabs.Items.Add("Üç");
            var toggle = new ToggleSwitch { Text = "Ses", Left = 20, Top = 120, Width = 140 };
            f.Controls.AddRange(new Control[] { b, off, tabs, toggle });
            Application.DoEvents();

            int clicks = 0, offClicks = 0;
            b.Click += (a, e) => clicks++;
            off.Click += (a, e) => offClicks++;
            // WinForms Click'i ekran noktasındaki pencereye de bakar (WindowFromPoint); başka uygulama üstteyse ham fare mesajı Click üretmez.
            // Bu yüzden Click yolu PerformClick ile, fare mesajı yolu (OnMouseDown) kaydırıcı/sekmelerde sınanır.
            b.PerformClick();
            Check("RoundButton: tıklama Click olayını verir", clicks == 1, clicks.ToString());
            off.PerformClick();
            InvokeClick(off);
            Check("RoundButton: Enabled=false iken tıklama yok (PerformClick ve doğrudan OnClick)", offClicks == 0, offClicks.ToString());
            Check("RoundButton: yükseklik = ControlHeight", b.Height == UiTheme.ControlHeight, b.Height.ToString());

            var picked = new List<int>();
            tabs.SelectedIndexChanged += (a, e) => picked.Add(tabs.SelectedIndex);
            Check("SegmentedTabs: ilk öğe eklenince 0 seçili", tabs.SelectedIndex == 0);
            Rectangle third = tabs.PillRect(2);
            Click(tabs, third.Left + third.Width / 2, third.Top + third.Height / 2);
            Check("SegmentedTabs: tık → SelectedIndexChanged dizin 2", picked.Count == 1 && picked[0] == 2 && tabs.SelectedIndex == 2, string.Join(",", picked));
            Key(tabs, Keys.Left);
            Check("SegmentedTabs: ← tuşu dizin 1", tabs.SelectedIndex == 1, tabs.SelectedIndex.ToString());

            bool before = toggle.Checked;
            InvokeClick(toggle);
            Check("ToggleSwitch: tık → Checked değişti", toggle.Checked != before);

            var sw = new ColorSwatch { Left = 300, Top = 120, Width = 130 };
            f.Controls.Add(sw);
            sw.Color = Color.FromArgb(255, 60, 120);
            Check("ColorSwatch: Color atanınca hex metni", sw.Hex == "#FF3C78", sw.Hex);

            // Köşelerde "kare leke" yok: kartın en dış köşe pikseli ebeveyn rengi
            var card = new CardPanel { Left = 20, Top = 100, Width = 120, Height = 80, HeaderText = "Kart" };
            f.Controls.Add(card);
            Application.DoEvents();
            using (var bmp = new Bitmap(card.Width, card.Height))
            {
                card.DrawToBitmap(bmp, new Rectangle(0, 0, card.Width, card.Height));
                Color corner = bmp.GetPixel(0, 0), center = bmp.GetPixel(card.Width / 2, card.Height - 6);
                Check("CardPanel: köşe pikseli ebeveyn rengi (yuvarlak), orta kart rengi",
                    Same(corner, f.BackColor) && Same(center, UiTheme.SurfaceRaised), Hex(corner) + " / " + Hex(center));
            }
            card.Collapsible = true;
            int expanded = card.Height;
            Click(card, 20, 10);
            bool collapsedOk = card.Collapsed && card.Height < expanded;
            Click(card, 20, 10);
            Check("CardPanel: başlığa tıklayınca daralır, tekrar tıklayınca açılır", collapsedOk && !card.Collapsed && card.Height == expanded, card.Height + " / " + expanded);
            f.Dispose();
        }

        // ================================================================ 6b) CardPanel kenarı ve RoundProgressBar (G24)

        /// <summary>Kartı Surface zeminli bir panelin üstüne koyup bitmap'e çizer; (x, y) pikselini döner.</summary>
        private static Color CardPixel(ThemeKind kind, int x, int y, out Color parentBack)
        {
            UiTheme.SetTheme(kind);
            var f = NewShownForm(300, 200);
            var panel = new Panel { Left = 10, Top = 10, Width = 200, Height = 150, BackColor = UiTheme.Surface };
            var card = new CardPanel { Left = 20, Top = 20, Width = 120, Height = 80, HeaderText = "Kart" };
            panel.Controls.Add(card);
            f.Controls.Add(panel);
            UiTheme.Apply(f);
            Application.DoEvents();
            parentBack = panel.BackColor;
            using (var bmp = new Bitmap(card.Width, card.Height))
            {
                card.DrawToBitmap(bmp, new Rectangle(0, 0, card.Width, card.Height));
                Color c = bmp.GetPixel(x < 0 ? card.Width / 2 : x, y);
                f.Dispose();
                return c;
            }
        }

        private static void TestCardBorder()
        {
            Color parent;
            // Açık tema: kartın üst kenarındaki piksel Border (kart beyaz, sayfa yüzeyi de beyaz: kenar kartı ayırır)
            Color lightEdge = CardPixel(ThemeKind.Light, -1, 0, out parent);
            Check("CardPanel (açık): üst kenar pikseli ≈ Border, sayfa yüzeyinden ayrı (" + Hex(lightEdge) + " / Border " + Hex(UiTheme.Border) + ")",
                Near(lightEdge, UiTheme.Border, 12) && !Same(lightEdge, parent), Hex(lightEdge));
            Color lightCorner = CardPixel(ThemeKind.Light, 0, 0, out parent);
            Check("CardPanel (açık): köşe pikseli ebeveyn rengi (yuvarlak)", Same(lightCorner, parent), Hex(lightCorner) + " / " + Hex(parent));

            // Koyu tema: kenar çizgisi yok, üst kenar pikseli kart rengi
            Color darkEdge = CardPixel(ThemeKind.Dark, -1, 0, out parent);
            Check("CardPanel (koyu): kenar çizgisi yok, üst kenar pikseli SurfaceRaised (" + Hex(darkEdge) + ")", Same(darkEdge, UiTheme.SurfaceRaised), Hex(darkEdge));
            UiTheme.SetTheme(ThemeKind.Dark);
        }

        private static bool Near(Color a, Color b, int tolerance)
        {
            return Math.Abs(a.R - b.R) <= tolerance && Math.Abs(a.G - b.G) <= tolerance && Math.Abs(a.B - b.B) <= tolerance;
        }

        private static void TestProgressBar()
        {
            UiTheme.SetTheme(ThemeKind.Dark);
            var f = NewShownForm(400, 100);
            var bar = new RoundProgressBar { Left = 20, Top = 20, Width = 300 };
            f.Controls.Add(bar);
            Application.DoEvents();
            Check("RoundProgressBar: yükseklik = ProgressHeight (8)", bar.Height == UiTheme.ProgressHeight, bar.Height.ToString());

            bar.Value = 50;
            Application.DoEvents();
            Check("RoundProgressBar: Value 50 → dolgu genişliği izin %50'si (±2 px): " + bar.FillWidth, Math.Abs(bar.FillWidth - bar.Width / 2) <= 2);
            using (var bmp = new Bitmap(bar.Width, bar.Height))
            {
                bar.DrawToBitmap(bmp, new Rectangle(0, 0, bar.Width, bar.Height));
                Color filled = bmp.GetPixel(bar.Width / 4, bar.Height / 2), empty = bmp.GetPixel(bar.Width * 3 / 4, bar.Height / 2);
                Color cornerPx = bmp.GetPixel(0, 0);
                Check("RoundProgressBar: %25'te dolgu (Accent), %75'te iz (Border), köşe ebeveyn rengi",
                    Same(filled, UiTheme.Accent) && Same(empty, UiTheme.Border) && Same(cornerPx, f.BackColor),
                    Hex(filled) + " / " + Hex(empty) + " / " + Hex(cornerPx));
            }
            bar.Value = 140;
            Check("RoundProgressBar: Value 0..100'e kırpılır (140 → 100)", bar.Value == 100);
            bar.Value = -5;
            Check("RoundProgressBar: Value 0..100'e kırpılır (-5 → 0)", bar.Value == 0);

            Check("RoundProgressBar: belirsiz değilken zamanlayıcı kapalı", !bar.IsAnimating);
            bar.Indeterminate = true;
            Application.DoEvents();
            Check("RoundProgressBar: Indeterminate + görünür → zamanlayıcı çalışır", bar.IsAnimating);
            f.Hide();
            Application.DoEvents();
            System.Threading.Thread.Sleep(UiTheme.ProgressIndeterminateMs * 3);   // bir zamanlayıcı adımı: gizliyse kendini durdurur
            Application.DoEvents();
            Check("RoundProgressBar: gizlenince zamanlayıcı durur (görünmezken CPU yemez)", !bar.IsAnimating);
            f.Show();
            Application.DoEvents();
            Check("RoundProgressBar: tekrar görünür → zamanlayıcı yeniden çalışır", bar.IsAnimating);
            bar.Indeterminate = false;
            Check("RoundProgressBar: Indeterminate kapanınca zamanlayıcı durur", !bar.IsAnimating);
            f.Dispose();
        }

        // ================================================================ 6c) Yerli kaydırma çubuğu ölçümü

        /// <summary>
        /// Koyu temada Windows'un kendi çizdiği kaydırma çubuklarının GERÇEKTEN koyu olup olmadığını ekrandan ölçer.
        /// DrawToBitmap yerli çubuğu temaya uygun çizmeyebilir; bu yüzden formu ekranda gösterip Graphics.CopyFromScreen ile piksel okuruz.
        /// Sonuç bilgi amaçlıdır (pencere başka pencerenin altında kalırsa ölçüm yanıltır): KALDI sayılmaz, satırlar rapora yazılır.
        /// </summary>
        private static void TestNativeScrollProbe()
        {
            UiTheme.SetTheme(ThemeKind.Dark);
            var f = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ClientSize = new Size(900, 480), ShowInTaskbar = false, TopMost = true };
            var longText = string.Join("\r\n", Enumerable.Range(1, 80).Select(i => "satır " + i + " ........................................"));
            var hbar = new HScrollBar { Left = 10, Top = 10, Width = 300, Height = 17, Maximum = 100 };
            var vbar = new VScrollBar { Left = 330, Top = 10, Width = 17, Height = 200, Maximum = 100 };
            var rtb = new RichTextBox { Left = 360, Top = 10, Width = 250, Height = 200, Text = longText, ScrollBars = RichTextBoxScrollBars.Both, WordWrap = false };
            var tb = new TextBox { Left = 630, Top = 10, Width = 250, Height = 200, Multiline = true, Text = longText, ScrollBars = ScrollBars.Both, WordWrap = false };
            var panel = new Panel { Left = 10, Top = 240, Width = 300, Height = 200, AutoScroll = true };
            panel.Controls.Add(new Label { Left = 0, Top = 0, Width = 700, Height = 700, Text = "büyük içerik" });
            var list = new ListBox { Left = 360, Top = 240, Width = 250, Height = 200 };
            for (int i = 0; i < 60; i++) list.Items.Add("öğe " + i);
            f.Controls.AddRange(new Control[] { hbar, vbar, rtb, tb, panel, list });
            UiTheme.Apply(f);
            f.Show();
            string shotPath = Path.Combine(_dir, "screen_scroll_probe.png");
            string how = SandboxShared.ScreenCapture.Capture(f, shotPath, Application.DoEvents);
            Console.WriteLine("   ekran görüntüsü yöntemi: " + how);

            using (var shot = new Bitmap(shotPath))
            {
                Point origin = f.PointToScreen(Point.Empty);
                int ox = origin.X - f.Left, oy = origin.Y - f.Top;   // istemci alanının pencere içindeki kayması
                Action<string, Control, bool, bool> probe = (name, c, vertical, horizontal) =>
                {
                    if (vertical) Console.WriteLine("   ölçüm: " + name + " dikey çubuk " + DescribeStrip(shot, ox + c.Right - 15, oy + c.Top + 22, 12, Math.Max(4, c.Height - 60)));
                    if (horizontal) Console.WriteLine("   ölçüm: " + name + " yatay çubuk " + DescribeStrip(shot, ox + c.Left + 22, oy + c.Bottom - 15, Math.Max(4, c.Width - 60), 12));
                };
                // dikey çubuk için iz bölgesi: ok düğmeleri atlanır (üstten 22 px)
                Console.WriteLine("   ölçüm: HScrollBar (yerli) " + DescribeStrip(shot, ox + hbar.Left + 22, oy + hbar.Top + 3, hbar.Width - 60, 11));
                Console.WriteLine("   ölçüm: VScrollBar (yerli) " + DescribeStrip(shot, ox + vbar.Left + 3, oy + vbar.Top + 22, 11, vbar.Height - 60));
                probe("RichTextBox", rtb, true, true);
                probe("TextBox (çok satır)", tb, true, true);
                probe("Panel AutoScroll", panel, true, true);
                probe("ListBox", list, true, false);
            }

            // Tema değişince yerli çubuklar da yeni temaya dönmeli (SetWindowTheme tema değişiminde yeniden yapılır): açık → koyu gidiş-dönüş
            UiTheme.SetTheme(ThemeKind.Light);
            string lightPath = Path.Combine(_dir, "screen_scroll_probe_light.png");
            string howLight = SandboxShared.ScreenCapture.Capture(f, lightPath, Application.DoEvents);
            using (var lightShot = new Bitmap(lightPath))
            {
                Point o2 = f.PointToScreen(Point.Empty);
                int lx = o2.X - f.Left, ly = o2.Y - f.Top;
                Console.WriteLine("   açık temaya geçince (" + howLight + "): Panel AutoScroll dikey " + DescribeStrip(lightShot, lx + panel.Right - 15, ly + panel.Top + 22, 12, panel.Height - 60)
                    + "; RichTextBox dikey " + DescribeStrip(lightShot, lx + rtb.Right - 15, ly + rtb.Top + 22, 12, rtb.Height - 60));
            }
            UiTheme.SetTheme(ThemeKind.Dark);
            string backPath = Path.Combine(_dir, "screen_scroll_probe_back.png");
            string howBack = SandboxShared.ScreenCapture.Capture(f, backPath, Application.DoEvents);
            using (var backShot = new Bitmap(backPath))
            {
                Point o3 = f.PointToScreen(Point.Empty);
                int bx = o3.X - f.Left, by = o3.Y - f.Top;
                Console.WriteLine("   koyuya dönünce (" + howBack + "): Panel AutoScroll dikey " + DescribeStrip(backShot, bx + panel.Right - 15, by + panel.Top + 22, 12, panel.Height - 60)
                    + "; RichTextBox dikey " + DescribeStrip(backShot, bx + rtb.Right - 15, by + rtb.Top + 22, 12, rtb.Height - 60));
            }

            // Aynı form DrawToBitmap ile: yerli çubuklar farklı çıkıyor mu? (DrawToBitmap'in neden gerçek görünümü vermediğinin kanıtı)
            string dtbPath = Path.Combine(_dir, "scroll_probe_drawtobitmap.png");
            using (var dtb = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(dtb, new Rectangle(0, 0, f.Width, f.Height));
                dtb.Save(dtbPath, ImageFormat.Png);
                Point origin = f.PointToScreen(Point.Empty);
                int ox = origin.X - f.Left, oy = origin.Y - f.Top;
                Console.WriteLine("   DrawToBitmap ile: HScrollBar " + DescribeStrip(dtb, ox + hbar.Left + 22, oy + hbar.Top + 3, hbar.Width - 60, 11)
                    + "; VScrollBar " + DescribeStrip(dtb, ox + vbar.Left + 3, oy + vbar.Top + 22, 11, vbar.Height - 60)
                    + "; Panel AutoScroll dikey " + DescribeStrip(dtb, ox + panel.Right - 15, oy + panel.Top + 22, 12, panel.Height - 60));
            }
            f.Dispose();
        }

        /// <summary>Bölgenin ortalama parlaklığı (0–255) ve "koyu/açık" yargısı.</summary>
        private static string DescribeStrip(Bitmap bmp, int x, int y, int w, int h)
        {
            double sum = 0; int n = 0;
            for (int yy = Math.Max(0, y); yy < Math.Min(bmp.Height, y + h); yy++)
                for (int xx = Math.Max(0, x); xx < Math.Min(bmp.Width, x + w); xx++)
                {
                    Color c = bmp.GetPixel(xx, yy);
                    sum += 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
                    n++;
                }
            double mean = n == 0 ? 255 : sum / n;
            return "ortalama parlaklık " + mean.ToString("0", CultureInfo.InvariantCulture) + " → " + (mean < 110 ? "KOYU" : "AÇIK GRİ");
        }

        // ================================================================ 6d) G25 kit küçükleri

        private const int WM_MOUSEWHEEL = 0x20A;

        private static void Move(Control c, int x, int y, bool leftDown) { SendMessage(c.Handle, WM_MOUSEMOVE, leftDown ? (IntPtr)1 : IntPtr.Zero, Pt(x, y)); }

        private static void Wheel(Control c, int delta, int x, int y)
        {
            // WM_MOUSEWHEEL: wParam üst kelime = delta; lParam = EKRAN koordinatı
            Point screen = c.PointToScreen(new Point(x, y));
            SendMessage(c.Handle, WM_MOUSEWHEEL, (IntPtr)(delta << 16), Pt(screen.X, screen.Y));
        }

        private static void TestThinScrollBar()
        {
            UiTheme.SetTheme(ThemeKind.Dark);
            var f = NewShownForm(400, 120);
            var h = new ThinScrollBar { Orientation = Orientation.Horizontal, Left = 20, Top = 20, Width = 300, Minimum = 0, Maximum = 999, LargeChange = 100, SmallChange = 10 };
            var v = new ThinScrollBar { Orientation = Orientation.Vertical, Left = 340, Top = 10, Height = 100, Minimum = 0, Maximum = 199, LargeChange = 50, SmallChange = 5 };
            f.Controls.AddRange(new Control[] { h, v });
            Application.DoEvents();

            Check("ThinScrollBar: kalınlık ekseni = ScrollBarSize (yatay " + h.Height + ", dikey " + v.Width + ")", h.Height == UiTheme.ScrollBarSize && v.Width == UiTheme.ScrollBarSize);
            int scrolls = 0, changes = 0;
            h.Scroll += (s, e) => scrolls++;
            h.ValueChanged += (s, e) => changes++;

            h.Value = 5000;
            Check("Value üst sınır: 5000 → Maximum - LargeChange + 1 = " + h.Value, h.Value == 900 && h.MaxValue == 900);
            h.Value = -30;
            Check("Value alt sınır: -30 → Minimum = " + h.Value, h.Value == 0);
            Check("kodla Value atama: ValueChanged var, Scroll (kullanıcı) yok", changes == 2 && scrolls == 0, changes + "/" + scrolls);
            h.LargeChange = 1000;
            Check("LargeChange pencereyi aşınca kaydırılacak yer kalmaz: Value = 0, CanScroll = false", h.Value == 0 && !h.CanScroll);
            h.LargeChange = 100;
            h.Value = 5000;
            h.Maximum = 499;
            Check("Maximum küçülünce Value yeniden kırpılır (" + h.Value + " ≤ " + h.MaxValue + ")", h.Value == h.MaxValue && h.MaxValue == 400);
            h.Maximum = 999;

            // tutamak boyu = görünür / toplam oranı (±1 px)
            double expected = h.TrackLength * 100.0 / 1000.0;
            Check("tutamak boyu = iz × LargeChange / toplam (" + h.ThumbLength + " ≈ " + expected.ToString("0.0", CultureInfo.InvariantCulture) + " ± 1)", Math.Abs(h.ThumbLength - expected) <= 1.0);
            h.Value = 0;
            Rectangle t0 = h.ThumbRectangle;
            h.Value = h.MaxValue;
            Rectangle t1 = h.ThumbRectangle;
            Check("tutamak Value = 0'da iz başında, Value = Max'ta iz sonunda", t0.Left == UiTheme.ScrollBarEndPad && Math.Abs(t1.Right - (h.Width - UiTheme.ScrollBarEndPad)) <= 1, t0 + " / " + t1);
            Check("tutamak kalınlığı = ScrollBarThickness (" + t0.Height + ") ve kontrolde ortalı", t0.Height == UiTheme.ScrollBarThickness && t0.Top == (h.Height - t0.Height) / 2);
            h.Value = 0;
            double expectedV = v.TrackLength * 50.0 / 200.0;
            Check("dikey: tutamak boyu oranı (" + v.ThumbLength + " ≈ " + expectedV.ToString("0.0", CultureInfo.InvariantCulture) + " ± 1), genişlik = Thickness",
                Math.Abs(v.ThumbLength - expectedV) <= 1.0 && v.ThumbRectangle.Width == UiTheme.ScrollBarThickness);

            // tekerlek: bir adım = ScrollBarWheelLines × SmallChange; aşağı döndürmek değeri artırır
            h.Value = 100;
            scrolls = 0;
            Wheel(h, -120, 100, 6);
            Check("tekerlek aşağı: 100 → " + h.Value + " (+" + UiTheme.ScrollBarWheelLines + " × SmallChange)", h.Value == 100 + UiTheme.ScrollBarWheelLines * 10 && scrolls == 1);
            Wheel(h, 120, 100, 6);
            Check("tekerlek yukarı: geri 100", h.Value == 100);

            // iz tıklaması: tutamağın sağına → bir sayfa (LargeChange) ileri; soluna → geri
            h.Value = 0;
            Click(h, h.Width - 10, 6);
            Check("izde tutamağın sağına tıkla → Value += LargeChange (" + h.Value + ")", h.Value == 100);
            Click(h, h.Width - 10, 6);
            Click(h, 3, 6);
            Check("izde tutamağın soluna tıkla → Value -= LargeChange (" + h.Value + ")", h.Value == 100);

            // sürükleme: tutamağı tutup iz boyunca götür
            h.Value = 0;
            Rectangle th = h.ThumbRectangle;
            int grabX = th.Left + th.Width / 2;
            Down(h, grabX, 6);
            Move(h, grabX + 100, 6, true);
            int dragged = h.Value;
            double want = 100.0 / (h.TrackLength - h.ThumbLength) * (h.MaxValue - h.Minimum);
            Check("sürükleme: 100 px → Value ≈ " + want.ToString("0", CultureInfo.InvariantCulture) + " (" + dragged + ")", Math.Abs(dragged - want) <= 12 && dragged > 0);
            Move(h, grabX + 5000, 6, true);
            Check("sürükleme izin ötesine taşınca Value = Max", h.Value == h.MaxValue);
            Up(h, grabX + 5000, 6);
            int after = h.Value;
            Move(h, grabX, 6, true);
            Check("fare bırakılınca sürükleme biter", h.Value == after);

            // çizim: tutamak ortası Border; ThemeUiSandbox'ta yüzey = formun Background'ı
            h.Value = 0;
            Application.DoEvents();
            using (var bmp = new Bitmap(h.Width, h.Height))
            {
                h.DrawToBitmap(bmp, new Rectangle(0, 0, h.Width, h.Height));
                Rectangle t = h.ThumbRectangle;
                Color mid = bmp.GetPixel(t.Left + t.Width / 2, t.Top + t.Height / 2), outside = bmp.GetPixel(h.Width - 6, 1);
                Check("çizim: tutamak ortası Border (" + Hex(mid) + "), dışı ebeveyn zemini (" + Hex(outside) + "), iz çizilmez",
                    Same(mid, UiTheme.Border) && Same(outside, f.BackColor));
            }
            f.Dispose();
        }

        private static void TestDisabledButtonText()
        {
            foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(theme);
                var f = NewShownForm(420, 200);
                var ghost = new RoundButton { Text = "Geri Al", Kind = ButtonKind.Ghost, Left = 10, Top = 10, Enabled = false };
                var secondary = new RoundButton { Text = "Pasif", Kind = ButtonKind.Secondary, Left = 130, Top = 10, Enabled = false };
                var primary = new RoundButton { Text = "Pasif", Kind = ButtonKind.Primary, Left = 250, Top = 10, Enabled = false };
                var danger = new RoundButton { Text = "Sil", Kind = ButtonKind.Danger, Left = 10, Top = 60, Enabled = false };
                var enabledGhost = new RoundButton { Text = "Geri Al", Kind = ButtonKind.Ghost, Left = 130, Top = 60 };
                f.Controls.AddRange(new Control[] { ghost, secondary, primary, danger, enabledGhost });
                Application.DoEvents();
                string n = theme.ToString();
                foreach (var pair in new[] { Tuple.Create("Ghost", ghost), Tuple.Create("Secondary", secondary) })
                {
                    Color text, back;
                    pair.Item2.DisabledColors(out text, out back);
                    double c = UiTheme.Contrast(text, back);
                    Check(n + " devre dışı " + pair.Item1 + ": metin/zemin kontrastı " + c.ToString("0.00", CultureInfo.InvariantCulture) + " (1.8–3.0 arası: soluk ama ayırt edilir)", c >= 1.8 && c <= 3.0, Hex(text) + " / " + Hex(back));
                }
                foreach (var pair in new[] { Tuple.Create("Primary", primary), Tuple.Create("Danger", danger) })
                {
                    Color text, back;
                    pair.Item2.DisabledColors(out text, out back);
                    double c = UiTheme.Contrast(text, back);
                    Check(n + " devre dışı " + pair.Item1 + ": metin yine okunur (kontrast " + c.ToString("0.00", CultureInfo.InvariantCulture) + " ≥ 1.8)", c >= 1.8, Hex(text) + " / " + Hex(back));
                }
                // çizilen pikseller: devre dışı Ghost'un yazısı, etkin olanınkinden belirgin soluk (GDI alfayı yok sayar: opak renk gerekir)
                double off = ExtremeLuma(ghost, theme == ThemeKind.Dark), on = ExtremeLuma(enabledGhost, theme == ThemeKind.Dark);
                bool fainter = theme == ThemeKind.Dark ? off < on - 40 : off > on + 40;
                Check(n + " devre dışı Ghost yazısı çizimde etkinden soluk (uç parlaklık " + off.ToString("0") + " / etkin " + on.ToString("0") + ")", fainter);
                f.Dispose();
            }
            UiTheme.SetTheme(ThemeKind.Dark);
        }

        /// <summary>Düğme çiziminde yazının uç parlaklığı: koyu temada en parlak, açık temada en koyu piksel.</summary>
        private static double ExtremeLuma(Control c, bool brightest)
        {
            using (var bmp = new Bitmap(c.Width, c.Height))
            {
                c.DrawToBitmap(bmp, new Rectangle(0, 0, c.Width, c.Height));
                double best = brightest ? 0 : 255;
                for (int y = 6; y < c.Height - 6; y++)
                    for (int x = 8; x < c.Width - 8; x++)
                    {
                        Color p = bmp.GetPixel(x, y);
                        double l = 0.2126 * p.R + 0.7152 * p.G + 0.0722 * p.B;
                        best = brightest ? Math.Max(best, l) : Math.Min(best, l);
                    }
                return best;
            }
        }

        private static void TestCategoryColors()
        {
            foreach (string name in MyProject.Effects.EffectCategories.All)
            {
                Color c = UiTheme.CategoryColor(name);
                double ratio = UiTheme.Contrast(Color.White, c);
                Check("kategori rengi " + name + " " + Hex(c) + ": beyaz çubuk metniyle kontrast " + ratio.ToString("0.00", CultureInfo.InvariantCulture) + " ≥ 3.0", ratio >= 3.0);
            }
            Check("mevcut 5 kategori rengi değişmedi (Darbe/Renk/Bozulma/Doku/Çerçeve)",
                Same(UiTheme.CategoryColor("Darbe"), Color.FromArgb(190, 70, 60)) && Same(UiTheme.CategoryColor("Renk"), Color.FromArgb(40, 140, 90))
                && Same(UiTheme.CategoryColor("Bozulma"), Color.FromArgb(130, 80, 180)) && Same(UiTheme.CategoryColor("Doku"), Color.FromArgb(160, 120, 40))
                && Same(UiTheme.CategoryColor("Çerçeve"), Color.FromArgb(40, 120, 170)));
            Check("Işık = #B9832A, Genel = gri", Hex(UiTheme.CategoryColor("Işık")) == "#B9832A" && Same(UiTheme.CategoryColor("Genel"), Color.FromArgb(110, 110, 120)));
            Check("bilinmeyen / boş / null kategori → Genel rengi; büyük-küçük harf ve Türkçe karakter duyarsız",
                Same(UiTheme.CategoryColor("xyz"), UiTheme.CategoryColor("Genel")) && Same(UiTheme.CategoryColor(null), UiTheme.CategoryColor("Genel"))
                && Same(UiTheme.CategoryColor(""), UiTheme.CategoryColor("Genel")) && Same(UiTheme.CategoryColor("darbe"), UiTheme.CategoryColor("Darbe")) && Same(UiTheme.CategoryColor("isik"), UiTheme.CategoryColor("Işık")));
            Check("iki temada kategori rengi aynı",
                CategoryColorIn(ThemeKind.Light, "Darbe") == CategoryColorIn(ThemeKind.Dark, "Darbe"));
        }

        private static int CategoryColorIn(ThemeKind kind, string name)
        {
            UiTheme.SetTheme(kind);
            int argb = UiTheme.CategoryColor(name).ToArgb();
            UiTheme.SetTheme(ThemeKind.Dark);
            return argb;
        }

        private static void TestRoundInputBox()
        {
            UiTheme.SetTheme(ThemeKind.Dark);
            var f = NewShownForm(400, 220);
            var box = new RoundInputBox { Left = 10, Top = 10, Width = 300, PlaceholderText = "Ara…" };
            var multi = new RoundInputBox { Left = 10, Top = 60, Width = 300, Height = 90, Multiline = true, MaxLength = 20 };
            var ro = new RoundInputBox { Left = 10, Top = 160, Width = 300, ReadOnly = true, Text = "salt okunur" };
            f.Controls.AddRange(new Control[] { box, multi, ro });
            Application.DoEvents();

            int changed = 0, keys = 0;
            box.TextChanged += (s, e) => changed++;
            box.KeyDown += (s, e) => keys++;
            Check("RoundInputBox: boşken ipucu görünür, yükseklik = ControlHeight", box.PlaceholderVisible && box.Height == UiTheme.ControlHeight);
            box.Text = "abc";
            Check("yazınca ipucu gizlenir, TextChanged bir kez, Text okunur", !box.PlaceholderVisible && changed == 1 && box.Text == "abc", changed.ToString());
            box.Text = "";
            Check("silince ipucu geri gelir", box.PlaceholderVisible);
            SendMessage(box.InnerTextBox.Handle, WM_KEYDOWN, (IntPtr)(int)Keys.A, IntPtr.Zero);
            Check("KeyDown olayı iç kutudan yukarı iletilir", keys >= 1, keys.ToString());
            box.Focus();
            Application.DoEvents();
            Check("Focus() iç kutuya odaklar", box.InnerTextBox.Focused);
            Check("ReadOnly: iç kutu salt okunur, zemin yine InputBackground", ro.ReadOnly && ro.InnerTextBox.ReadOnly && Same(ro.InnerTextBox.BackColor, UiTheme.InputBackground), Hex(ro.InnerTextBox.BackColor));
            Check("Multiline: iç kutu çok satırlı ve kutuyu doldurur (" + multi.InnerTextBox.Height + " px)", multi.InnerTextBox.Multiline && multi.InnerTextBox.Height > 50 && multi.MaxLength == 20);
            Check("Multiline: ipucu yok (PlaceholderText boş) → görünmez", !multi.PlaceholderVisible);
            UiTheme.SetTheme(ThemeKind.Light);
            Check("açık temaya geçince iç kutu yeni InputBackground'u alır", Same(box.InnerTextBox.BackColor, UiTheme.InputBackground));
            UiTheme.SetTheme(ThemeKind.Dark);
            f.Dispose();
        }

        private static void TestRoundComboBox()
        {
            UiTheme.SetTheme(ThemeKind.Dark);
            var f = NewShownForm(400, 80);
            var combo = new RoundComboBox { Left = 10, Top = 10, Width = 200 };
            combo.Items.Add("Sarsıntı"); combo.Items.Add("Parıltı"); combo.Items.Add("Dalga");
            f.Controls.Add(combo);
            Application.DoEvents();

            int changes = 0;
            combo.SelectedIndexChanged += (s, e) => changes++;
            Check("RoundComboBox: başta seçim yok (-1)", combo.SelectedIndex == -1 && combo.SelectedItem == null);
            combo.SelectedIndex = 1;
            Check("SelectedIndex = 1 → SelectedItem 'Parıltı', olay bir kez", (string)combo.SelectedItem == "Parıltı" && changes == 1);
            Key(combo, Keys.Down);
            Check("↓ → sonraki öğe (Dalga)", combo.SelectedIndex == 2 && changes == 2);
            Key(combo, Keys.Down);
            Check("↓ son öğede kırpılır, olay yok", combo.SelectedIndex == 2 && changes == 2);
            Key(combo, Keys.Up);
            Check("↑ → önceki öğe", combo.SelectedIndex == 1);
            combo.Enabled = false;
            Key(combo, Keys.Down);
            Check("Enabled = false iken tuş seçimi değiştirmez", combo.SelectedIndex == 1);
            combo.Enabled = true;
            Check("yükseklik = ControlHeight, kit denetimi MyProject.UI.Controls'ta", combo.Height == UiTheme.ControlHeight && typeof(RoundComboBox).Namespace == "MyProject.UI.Controls");
            f.Dispose();
        }

        // ================================================================ 7) Galeri

        private static Form BuildGallery()
        {
            var f = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ClientSize = new Size(960, 640), ShowInTaskbar = false, Text = "Tema galerisi" };
            int m = UiTheme.Space4;

            var title = new Label { Text = "Tema galerisi", Font = UiTheme.TitleFont, AutoSize = true, Left = m, Top = m };
            var caption = new Label { Text = "Yumuşak modern kontrol kiti: yuvarlak köşe, düz yüzey, tek vurgu rengi.", Font = UiTheme.CaptionFont, ForeColor = UiTheme.MutedText, AutoSize = true, Left = m, Top = m + 34 };

            int x = m, y = 84;
            var primary = new RoundButton { Text = "Birincil", Kind = ButtonKind.Primary, Left = x, Top = y };
            var secondary = new RoundButton { Text = "İkincil", Kind = ButtonKind.Secondary, Left = x + 120, Top = y };
            var ghost = new RoundButton { Text = "Hayalet", Kind = ButtonKind.Ghost, Left = x + 240, Top = y };
            var danger = new RoundButton { Text = "Sil", Kind = ButtonKind.Danger, Left = x + 360, Top = y };
            var disabled = new RoundButton { Text = "Devre dışı", Kind = ButtonKind.Primary, Left = x + 480, Top = y, Enabled = false };
            var focused = new RoundButton { Text = "Odaklı", Kind = ButtonKind.Secondary, Left = x + 600, Top = y, ForceFocusRing = true };
            var disabledGhost = new RoundButton { Text = "Geri Al", Kind = ButtonKind.Ghost, Left = x + 720, Top = y, Enabled = false };   // G25: devre dışı metin de soluk

            var tabs = new SegmentedTabs { Left = x, Top = y + 48, Width = 340 };
            tabs.Items.Add("Genel"); tabs.Items.Add("Efekt"); tabs.Items.Add("Çıktı");
            tabs.Width = tabs.PreferredWidth;

            var card = new CardPanel { Left = x, Top = y + 100, Width = 380, Height = 250, HeaderText = "Parametreler", Collapsible = true };
            card.Controls.Add(new Label { Text = "Genlik", Left = 12, Top = 52, AutoSize = true });
            card.Controls.Add(new NumberBox { Left = 120, Top = 46, Width = 130, Minimum = 0, Maximum = 200, DecimalPlaces = 1, Increment = 0.5m, Unit = "px", Value = 12.5m });
            card.Controls.Add(new Label { Text = "Yoğunluk", Left = 12, Top = 100, AutoSize = true });
            card.Controls.Add(new ModernSlider { Left = 120, Top = 96, Width = 240, Minimum = 0, Maximum = 100, Value = 35, DefaultValue = 50 });
            card.Controls.Add(new Label { Text = "Renk", Left = 12, Top = 148, AutoSize = true });
            card.Controls.Add(new ColorSwatch { Left = 120, Top = 142, Width = 140, Color = Color.FromArgb(255, 60, 120) });
            card.Controls.Add(new ToggleSwitch { Text = "Ses", Left = 8, Top = 190, Width = 140, Checked = true });
            card.Controls.Add(new ToggleSwitch { Text = "Döngü", Left = 160, Top = 190, Width = 140 });

            int rx = 430, ry = y + 100;
            var box = new TextBox { Text = "Metin kutusu", Left = rx, Top = ry, Width = 360 };
            var combo = new ComboBox { Left = rx, Top = ry + 36, Width = 360, DropDownStyle = ComboBoxStyle.DropDownList };
            combo.Items.AddRange(new object[] { "Sarsıntı", "Renk kayması", "Parıltı" });
            combo.SelectedIndex = 0;
            var grid = new DataGridView { Left = rx, Top = ry + 76, Width = 360, Height = 122, AllowUserToAddRows = false, RowHeadersVisible = false, ReadOnly = true, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
            grid.Columns.Add("ad", "Ad"); grid.Columns.Add("tur", "Tür"); grid.Columns.Add("sure", "Süre");
            grid.Columns[0].Width = 150; grid.Columns[1].Width = 110; grid.Columns[2].Width = 98;
            grid.Rows.Add("Sarsıntı", "Darbe", "400 ms");
            grid.Rows.Add("Renk kayması", "Renk", "1200 ms");
            grid.Rows.Add("Parıltı", "Doku", "800 ms");
            grid.Rows[1].Selected = true;
            var note = new Label { Text = "MutedText: ikincil açıklama satırı — tema değişince de soluk kalır.", ForeColor = UiTheme.MutedText, Left = rx, Top = ry + 210, AutoSize = true };

            var offSlider = new ModernSlider { Left = rx, Top = ry + 236, Width = 170, Value = 60, Enabled = false };
            var offToggle = new ToggleSwitch { Text = "Pasif", Left = rx + 200, Top = ry + 232, Width = 130, Checked = true, Enabled = false };

            // G24: ilerleme çubukları + Surface zeminli panelin üstünde kart (açık temada kart kenarı görünsün)
            var progress = new RoundProgressBar { Left = rx, Top = ry + 276, Width = 360, Value = 60 };
            var waiting = new RoundProgressBar { Left = rx, Top = ry + 296, Width = 360, Indeterminate = true };
            // G25: tek yuvarlak metin kutusu (ipucu), kit açılır kutusu, ince kaydırma çubukları
            var input = new RoundInputBox { Left = rx, Top = ry + 322, Width = 170, PlaceholderText = "Ara…" };
            var roundCombo = new RoundComboBox { Left = rx + 190, Top = ry + 322, Width = 170 };
            roundCombo.Items.Add("Sarsıntı"); roundCombo.Items.Add("Parıltı");
            roundCombo.SelectedIndex = 0;
            var thinH = new ThinScrollBar { Orientation = Orientation.Horizontal, Left = rx, Top = ry + 370, Width = 360, Minimum = 0, Maximum = 999, LargeChange = 300, Value = 250 };
            var thinV = new ThinScrollBar { Orientation = Orientation.Vertical, Left = rx + 380, Top = ry + 322, Height = 90, Minimum = 0, Maximum = 199, LargeChange = 60, Value = 40 };
            var surface = new Panel { Left = x, Top = y + 360, Width = 380, Height = 92, BackColor = UiTheme.Surface };
            surface.Controls.Add(new CardPanel { Left = 10, Top = 10, Width = 360, Height = 72, HeaderText = "Yüzeyin üstünde kart" });

            f.Controls.AddRange(new Control[] { title, caption, primary, secondary, ghost, danger, disabled, focused, disabledGhost, tabs, card, box, combo, grid, note, offSlider, offToggle, progress, waiting, input, roundCombo, thinH, thinV, surface });
            return f;
        }

        private static void TestGallery()
        {
            UiTheme.SetTheme(ThemeKind.Dark);
            var f = BuildGallery();
            UiTheme.Apply(f);
            f.Show();
            Application.DoEvents();
            string dark = SaveForm(f, "theme_gallery_dark.png");
            Check("Galeri koyu PNG üretildi: " + dark, File.Exists(dark) && new FileInfo(dark).Length > 5000);

            UiTheme.SetTheme(ThemeKind.Light);      // aynı form kendiliğinden yeniden boyanır
            Application.DoEvents();
            string light = SaveForm(f, "theme_gallery_light.png");
            Check("Galeri açık PNG üretildi: " + light, File.Exists(light) && new FileInfo(light).Length > 5000);
            f.Dispose();
        }

        private static string SaveForm(Form f, string name)
        {
            Application.DoEvents();
            string path = Path.Combine(_dir, name);
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(path, ImageFormat.Png);
            }
            return path;
        }
    }
}
