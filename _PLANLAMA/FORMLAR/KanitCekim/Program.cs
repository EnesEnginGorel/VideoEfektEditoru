using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI;

namespace KanitCekim
{
    /// <summary>
    /// F03 "Ekran görüntüsü / kanıt dosyası" için GERÇEK formlardan, GERÇEK veritabanıyla ekran görüntüsü çeker.
    /// Kurgusal hesaplar: kanit_*@vfx.test (başta ve sonda silinir). Öğrencinin tema ayarı ve hatırlanan girişi
    /// PathOverride ile geçici klasöre yönlendirilir (gerçek dosyalara dokunulmaz).
    /// Kullanım: KanitCekim.exe &lt;çıktı klasörü&gt; [SecuritySandbox çıktı .txt]
    /// </summary>
    internal static class Program
    {
        private const string Domain = "@vfx.test";
        private static string _out;
        private static readonly StringBuilder Log = new StringBuilder();
        private static readonly UserRepository Users = new UserRepository();
        private static readonly RoleRepository Roles = new RoleRepository();
        private static int _failed;

        [STAThread]
        private static int Main(string[] args)
        {
            _out = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "KanitCekim");
            Directory.CreateDirectory(_out);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string tmp = Path.Combine(Path.GetTempPath(), "KanitCekim_ayar");
            Directory.CreateDirectory(tmp);
            try
            {
                Assembly ui = typeof(LoginForm).Assembly;
                SetStatic(ui, "MyProject.UI.Settings.UserSettings", "PathOverride", Path.Combine(tmp, "settings.json"));
                SetStatic(ui, "MyProject.UI.Security.RememberedCredentials", "PathOverride", Path.Combine(tmp, "credentials.bin"));
                // UiTheme internal: yansımayla açık temaya geç (kayıt geçici klasöre gider)
                Type theme = ui.GetType("MyProject.UI.UiTheme", true);
                Type kind = ui.GetType("MyProject.UI.ThemeKind", true);
                theme.GetMethod("SetTheme", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Invoke(null, new[] { Enum.Parse(kind, "Light") });

                Cleanup();
                if (!(args.Length > 2 && args[2] == "--yalniz-metin")) RunAll();
                if (args.Length > 1) RenderTextPng(args[1], Path.Combine(_out, "Sekil8_SecuritySandbox_77_77.png"));
            }
            catch (Exception ex) { Note("KALDI beklenmeyen: " + ex); _failed++; }
            finally
            {
                try { CurrentSession.Clear(); } catch { }
                try { Cleanup(); Note("temizlik: kanit_* hesapları silindi, kalan = " + Count()); } catch (Exception ex) { Note("temizlik hatası: " + ex.Message); _failed++; }
                File.WriteAllText(Path.Combine(_out, "cekim_gunlugu.txt"), Log.ToString(), new UTF8Encoding(false));
            }
            return _failed == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------ senaryolar

        private static void RunAll()
        {
            string pwAdmin = NewPw(), pwUser = NewPw(), pwKilit = NewPw(), pwIlk = NewPw(), pwSifirla = NewPw();
            User admin = MakeUser("kanit_admin", "Kanıt", "Yönetici", "Admin", pwAdmin, false);
            User user = MakeUser("kanit_user", "Kanıt", "Kullanıcı", "User", pwUser, false);
            User kilit = MakeUser("kanit_kilit", "Kanıt", "Kilit", "User", pwKilit, false);
            User ilk = MakeUser("kanit_ilk", "Kanıt", "İlkGiriş", "User", pwIlk, true);
            User sifirla = MakeUser("kanit_sifirla", "Kanıt", "Sıfırlama", "User", pwSifirla, false);

            // (a) Giriş ekranı
            using (var login = new LoginForm())
            {
                Ctl<TextBox>(login, "txtEmail").Text = user.Email;
                Ctl<TextBox>(login, "txtPassword").Text = pwUser;
                ShowForm(login);
                Grab(login, IntPtr.Zero, "Sekil1_Giris_Ekrani.png");

                // (b) Kilit: 5 hatalı parola, 6. denemede DOĞRU parola → tek tip mesaj
                Ctl<TextBox>(login, "txtEmail").Text = kilit.Email;
                Button btn = Ctl<Button>(login, "btnLogin");
                for (int i = 1; i <= 5; i++)
                {
                    Ctl<TextBox>(login, "txtPassword").Text = "Yanlis" + i + "!Aa9";
                    string msg = ClickWithDialog(btn.PerformClick, login, null);
                    Check("hatalı deneme " + i + " → tek tip mesaj", msg == SecurityPolicy.LoginFailedMessage, msg);
                }
                User k = Users.GetById(kilit.UserId);
                bool locked = k.IsLockedNow || (k.LockoutEndAt.HasValue && k.LockoutEndAt.Value > DateTime.Now);
                Check("5 hatadan sonra hesap kilitli (LockoutEndAt " + k.LockoutEndAt + ")", locked, null);
                if (!locked) throw new InvalidOperationException("kilit oluşmadı; doğru parolayla deneme yapılmaz (ana menü açılırdı)");
                Ctl<TextBox>(login, "txtPassword").Text = pwKilit;   // DOĞRU parola
                string m6 = ClickWithDialog(btn.PerformClick, login, "Sekil2_Kilit_Dogru_Parola_Reddedildi.png");
                Check("6. deneme (doğru parola) kilitli → aynı mesaj", m6 == SecurityPolicy.LoginFailedMessage, m6);
                login.Hide();
            }

            int userRoleId = Roles.GetRoles().First(r => r.RoleName == "User").RoleId;

            // (c) User ana menüsü (AUTH-01: yönetici düğmeleri yok)
            CurrentSession.Start(user.UserId, user.Email, user.FirstName, user.LastName, "User");
            using (var f = new UserMainForm())
            {
                ShowForm(f);
                Check("UserMainForm'da 'Kullanıcı Yönetimi' düğmesi yok", !AllControls(f).Any(c => c.Text.Contains("Kullanıcı Yönetimi") || c.Text.Contains("Denetim")), null);
                Grab(f, IntPtr.Zero, "Sekil3_User_Ana_Menu.png");
                f.Hide();
            }
            CurrentSession.Clear();

            // (d) Admin ana menüsü + (e) AUTH-02 kendi rolünü değiştirme
            CurrentSession.Start(admin.UserId, admin.Email, admin.FirstName, admin.LastName, "Admin");
            using (var f = new AdminMainForm())
            {
                ShowForm(f);
                Grab(f, IntPtr.Zero, "Sekil4_Admin_Ana_Menu.png");
                var r = new UserService().UpdateUserRole(admin.UserId, userRoleId);   // UserManagementForm'daki çağrının aynısı
                Check("AUTH-02 reddedildi", !r.Success && r.Message == "Kendi yönetici rolünüzü değiştiremezsiniz.", r.Message);
                string m = ClickWithDialog(() => { if (r.Success) MessageHelper.Info(r.Message); else MessageHelper.Warning(r.Message); }, f, "Sekil5_AUTH02_Kendi_Rolunu_Degistiremez.png");
                Check("AUTH-02 rol hâlâ Admin", Users.GetById(admin.UserId).RoleName == "Admin", m);
                f.Hide();
            }
            CurrentSession.Clear();

            // (f) AUTH-03 ilk giriş: geçici parolayla giriş bayrak taşır → zorunlu parola değiştirme penceresi
            var auth = new AuthService();
            var lr = auth.Login(ilk.Email, pwIlk);
            Check("AUTH-03 giriş MustChangePassword = true", lr.Success && lr.Data.MustChangePassword, lr.Message);
            using (var f = new ChangePasswordForm(lr.Data, isFirstLogin: true))
            {
                ShowForm(f);
                Grab(f, IntPtr.Zero, "Sekil6_AUTH03_Ilk_Giris_Parola_Degistir.png");
                f.Hide();
            }
            auth.Logout();

            // (g) AUTH-04 süresi dolmuş sıfırlama kodu
            string raw = TokenGenerator.GenerateToken();
            DbConnectionFactory.ExecuteNonQuery(
                "INSERT INTO PasswordResetTokens (UserId, TokenHash, ExpiresAt, UsedAt, CreatedAt) VALUES (@u,@h,DATEADD(MINUTE,-1,SYSDATETIME()),NULL,DATEADD(MINUTE,-16,SYSDATETIME()))",
                new[] { new SqlParameter("@u", sifirla.UserId), new SqlParameter("@h", SqlDbType.Char, 64) { Value = TokenGenerator.HashToken(raw) } });
            string hashBefore = Users.GetById(sifirla.UserId).PasswordHash;
            using (var f = new ResetPasswordForm(raw))
            {
                string np = NewPw();
                Ctl<TextBox>(f, "txtNewPassword").Text = np;
                Ctl<TextBox>(f, "txtNewPasswordConfirm").Text = np;
                ShowForm(f);
                string m = ClickWithDialog(Ctl<Button>(f, "btnReset").PerformClick, f, "Sekil7_AUTH04_Suresi_Dolmus_Kod.png");
                Check("AUTH-04 'süresi dolmuş' mesajı", m != null && m.Contains("süresi dolmuş"), m);
                Check("AUTH-04 parola değişmedi", Users.GetById(sifirla.UserId).PasswordHash == hashBefore, null);
                f.Hide();
            }
        }

        // ------------------------------------------------------------------ pencere ve görüntü

        private static void ShowForm(Form f)
        {
            f.StartPosition = FormStartPosition.Manual;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            f.TopMost = true;
            f.Show();
            f.Location = new Point(wa.Left + (wa.Width - f.Width) / 2, wa.Top + (wa.Height - f.Height) / 2);
            f.Activate();
            Pump(600);
        }

        private static void Pump(int ms)
        {
            DateTime end = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < end) { Application.DoEvents(); System.Threading.Thread.Sleep(15); }
        }

        /// <summary>
        /// trigger() bir MessageBox açar (modal döngü). Timer o döngüde çalışır: bu iş parçacığının #32770 penceresini bulur,
        /// formun ortasına taşır, (png verilmişse) form + diyalog birleşik alanını kaydeder, metni okur ve IDOK ile kapatır.
        /// </summary>
        private static string ClickWithDialog(Action trigger, Form over, string png)
        {
            string text = null;
            int ticks = 0, seenAt = -1;
            bool closing = false;
            var timer = new Timer { Interval = 100 };
            timer.Tick += (s, e) =>
            {
                ticks++;
                IntPtr dlg = FindDialog();
                if (ticks % 10 == 1) Note("tick " + ticks + " dlg=" + dlg);
                if (dlg == IntPtr.Zero) { if (closing || ticks > 100) timer.Stop(); return; }
                if (closing)
                {
                    // MB_OK diyaloğunda tek düğme var; ona BM_CLICK, olmazsa WM_CLOSE
                    IntPtr b = FindWindowEx(dlg, IntPtr.Zero, "Button", null);
                    Note("kapat: düğme=" + b);
                    if (b != IntPtr.Zero) PostMessage(b, 0x00F5, IntPtr.Zero, IntPtr.Zero);
                    else PostMessage(dlg, 0x0010, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                if (seenAt < 0)
                {
                    seenAt = ticks;
                    GetWindowRect(dlg, out RECT r);
                    int w = r.Right - r.Left, h = r.Bottom - r.Top;
                    int x = over.Left + (over.Width - w) / 2, y = over.Top + over.Height * 55 / 100;   // formun üst yarısı (e-posta, kod) görünür kalsın
                    SetWindowPos(dlg, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004);   // SWP_NOSIZE | SWP_NOZORDER
                    return;
                }
                if (ticks - seenAt < 5) return;   // ~0,5 sn: çizim otursun
                timer.Stop();
                text = DialogText(dlg);
                if (png != null) Grab(over, dlg, png);
                closing = true;
                timer.Start();
            };
            timer.Start();
            Note("tetik: " + (png ?? "-"));
            trigger();
            Note("tetik döndü");
            timer.Stop(); timer.Dispose();
            Pump(300);
            Note("diyalog: " + (text ?? "(yok)").Replace("\r", " ").Replace("\n", " "));
            return text;
        }

        private static IntPtr FindDialog()
        {
            IntPtr found = IntPtr.Zero;
            EnumThreadWindows(GetCurrentThreadId(), (h, l) =>
            {
                var sb = new StringBuilder(64);
                GetClassName(h, sb, 64);
                if (sb.ToString() == "#32770" && IsWindowVisible(h)) { found = h; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private static string DialogText(IntPtr dlg)
        {
            IntPtr st = GetDlgItem(dlg, 0xFFFF);   // MessageBox metin denetimi
            if (st == IntPtr.Zero) return null;
            var sb = new StringBuilder(2048);
            GetWindowText(st, sb, sb.Capacity);
            return sb.ToString();
        }

        /// <summary>Form (+ diyalog) dikdörtgenini kaydeder. Önce CopyFromScreen; formun PrintWindow'u ile tutmazsa PrintWindow birleşimi.</summary>
        private static void Grab(Form f, IntPtr dlg, string name)
        {
            Pump(200);
            Rectangle fr = WinRect(f.Handle);
            Rectangle all = fr;
            if (dlg != IntPtr.Zero) all = Rectangle.Union(fr, WinRect(dlg));
            all.Inflate(8, 8);
            string path = Path.Combine(_out, name);
            using (var screen = new Bitmap(all.Width, all.Height))
            using (var printed = new Bitmap(all.Width, all.Height))
            {
                using (var g = Graphics.FromImage(screen)) g.CopyFromScreen(all.Location, Point.Empty, all.Size);
                using (var g = Graphics.FromImage(printed))
                {
                    g.Clear(Color.White);
                    DrawWindow(g, f.Handle, fr, all);
                    if (dlg != IntPtr.Zero) DrawWindow(g, dlg, WinRect(dlg), all);
                    g.DrawRectangle(Pens.Silver, 0, 0, all.Width - 1, all.Height - 1);   // belgede beyaz zeminde sınır belli olsun
                }
                double diff = MeanDiff(screen, printed, new Rectangle(fr.X - all.X, fr.Y - all.Y, fr.Width, fr.Height));
                bool ok = diff < 12;
                (ok ? screen : printed).Save(path, ImageFormat.Png);
                Note(name + ": " + (ok ? "CopyFromScreen" : "PrintWindow birleşimi") + " (fark " + diff.ToString("0.0") + ")");
            }
        }

        private static void DrawWindow(Graphics g, IntPtr h, Rectangle r, Rectangle origin)
        {
            using (var b = new Bitmap(r.Width, r.Height))
            {
                using (var gb = Graphics.FromImage(b))
                {
                    IntPtr hdc = gb.GetHdc();
                    try { PrintWindow(h, hdc, 2); } finally { gb.ReleaseHdc(hdc); }
                }
                // Windows 11'in görünmez boyutlandırma kenarı (≈7 px) PrintWindow'da siyah gelir: kenar şeridindeki saf siyahı saydam yap
                const int band = 12;
                for (int y = 0; y < b.Height; y++)
                    for (int x = 0; x < b.Width; x++)
                    {
                        if (x >= band && x < b.Width - band && y >= band && y < b.Height - band) { x = b.Width - band - 1; continue; }
                        Color c = b.GetPixel(x, y);
                        if (c.R <= 2 && c.G <= 2 && c.B <= 2) b.SetPixel(x, y, Color.Transparent);
                    }
                g.DrawImageUnscaled(b, r.X - origin.X, r.Y - origin.Y);
            }
        }

        private static double MeanDiff(Bitmap a, Bitmap b, Rectangle r)
        {
            long sum = 0, n = 0;
            for (int y = Math.Max(0, r.Top); y < Math.Min(a.Height, r.Bottom); y += 3)
                for (int x = Math.Max(0, r.Left); x < Math.Min(a.Width, r.Right); x += 3)
                {
                    Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                    sum += Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B); n += 3;
                }
            return n == 0 ? 999 : (double)sum / n;
        }

        private static Rectangle WinRect(IntPtr h)
        {
            GetWindowRect(h, out RECT r);
            return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        }

        /// <summary>SecuritySandbox metin çıktısını okunur bir PNG'ye çizer (yalnız son 30 satır + özet; tamamı .txt'de).</summary>
        private static void RenderTextPng(string txt, string png)
        {
            string[] lines = File.ReadAllLines(txt, Encoding.UTF8).Where(l => l.Trim().Length > 0).ToArray();
            var show = new List<string> { "> dotnet run --project tools\\SecuritySandbox   (" + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + ")", "  ..." };
            show.AddRange(lines.Skip(Math.Max(0, lines.Length - 30)));
            using (var font = new Font("Consolas", 13f, GraphicsUnit.Pixel))
            {
                int lh = 19, h = lh * show.Count + 24, w;
                using (var m = new Bitmap(1, 1))
                using (var mg = Graphics.FromImage(m))
                    w = (int)show.Max(l => mg.MeasureString(l, font).Width) + 30;   // metin genişliği kadar: belgede büyük okunur
                using (var bmp = new Bitmap(w, h))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(250, 250, 250));
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                    for (int i = 0; i < show.Count; i++)
                    {
                        string l = show[i];
                        Color c = l.StartsWith("GEÇTİ") ? Color.FromArgb(20, 110, 40) : l.StartsWith("KALDI") ? Color.FromArgb(180, 20, 20)
                                : l.Contains("TÜM KONTROLLER GEÇTİ") || l.Contains("kontrol geçti") ? Color.FromArgb(10, 60, 150) : Color.FromArgb(40, 40, 40);
                        using (var br = new SolidBrush(c)) g.DrawString(l, font, br, 12, 12 + i * lh);
                    }
                    bmp.Save(png, ImageFormat.Png);
                }
            }
            Note(Path.GetFileName(png) + ": " + lines.Length + " satırdan son 30");
        }

        // ------------------------------------------------------------------ veri

        private static User MakeUser(string local, string first, string last, string role, string pw, bool mustChange)
        {
            var h = PasswordHasher.HashPassword(pw, 600000);
            int id = Users.InsertUser(new User
            {
                Email = local + Domain, FirstName = first, LastName = last,
                PasswordHash = h.Hash, PasswordSalt = h.Salt, PasswordIterations = h.Iterations, PasswordAlgorithm = h.Algorithm,
                RoleId = Roles.GetRoles().First(r => r.RoleName == role).RoleId, IsActive = true, MustChangePassword = mustChange
            });
            return Users.GetById(id);
        }

        private static string NewPw() { return TemporaryPasswordGenerator.Generate(14); }

        private static int Count()
        {
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT COUNT(*) FROM Users WHERE Email LIKE @p", new[] { new SqlParameter("@p", "kanit[_]%" + Domain) }));
        }

        private static void Cleanup()
        {
            const string ids = "(SELECT UserId FROM Users WHERE Email LIKE @p)";
            foreach (string t in new[] { "AuditLogs", "PasswordResetTokens", "PasswordHistories" })
                DbConnectionFactory.ExecuteNonQuery("DELETE FROM " + t + " WHERE UserId IN " + ids, new[] { new SqlParameter("@p", "kanit[_]%" + Domain) });
            DbConnectionFactory.ExecuteNonQuery("DELETE FROM Users WHERE Email LIKE @p", new[] { new SqlParameter("@p", "kanit[_]%" + Domain) });
        }

        // ------------------------------------------------------------------ yardımcılar

        private static T Ctl<T>(Control root, string name) where T : Control
        {
            Control c = AllControls(root).FirstOrDefault(x => x.Name == name);
            if (c == null)
            {
                FieldInfo fi = root.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                c = fi?.GetValue(root) as Control;
            }
            if (!(c is T)) throw new InvalidOperationException("kontrol yok: " + name);
            return (T)c;
        }

        private static IEnumerable<Control> AllControls(Control root)
        {
            foreach (Control c in root.Controls)
            {
                yield return c;
                foreach (Control d in AllControls(c)) yield return d;
            }
        }

        private static void SetStatic(Assembly a, string type, string prop, object value)
        {
            Type t = a.GetType(type, true);
            t.GetProperty(prop, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).SetValue(null, value);
        }

        private static void Check(string name, bool ok, string detail)
        {
            if (!ok) _failed++;
            Note((ok ? "GEÇTİ  " : "KALDI  ") + name + (detail != null ? "  [" + detail.Replace("\n", " ") + "]" : ""));
        }

        private static void Note(string s) { Log.AppendLine(s); try { File.AppendAllText(Path.Combine(_out, "debug.txt"), DateTime.Now.ToString("HH:mm:ss.fff ") + s + Environment.NewLine, new UTF8Encoding(false)); } catch { } }

        // ------------------------------------------------------------------ Win32
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
        private delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint tid, EnumProc cb, IntPtr l);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr h, int id);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    }
}
