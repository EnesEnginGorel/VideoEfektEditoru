using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using MyProject.Entities;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Security;
using MyProject.UI.Theme;

namespace ThemeUiSandbox
{
    /// <summary>
    /// G36: hocanın formları (giriş, kayıt, ana ekranlar, kullanıcı yönetimi, olay kayıtları) koyu/açık temada; yerleşim aynı;
    /// "Şifremi hatırla" DPAPI kaydı. DB gerekmez: tablolu formlar sahte listeyle kurulur. Kayıt dosyası test klasöründedir.
    /// </summary>
    internal static partial class Program
    {
        // ================================================================ 8) Hocanın formları

        private static void TestClassicForms()
        {
            // Gerçek kayıt dosyasına dokunma (LoginForm kurucusu Load çağırır)
            RememberedCredentials.PathOverride = Path.Combine(_dir, "cred_forms", "credentials.bin");

            var forms = new List<KeyValuePair<string, Func<Form>>>
            {
                new KeyValuePair<string, Func<Form>>("login", () => new LoginForm()),
                new KeyValuePair<string, Func<Form>>("register", () => new RegisterForm()),
                new KeyValuePair<string, Func<Form>>("user_main", () => new UserMainForm()),
                new KeyValuePair<string, Func<Form>>("admin_main", () => new AdminMainForm()),
                new KeyValuePair<string, Func<Form>>("user_management", () => new UserManagementForm(FakeUsers())),
                new KeyValuePair<string, Func<Form>>("audit_log", () => new AuditLogForm(FakeLogs())),
                new KeyValuePair<string, Func<Form>>("change_password", () => new ChangePasswordForm(new User { UserId = 1, Email = "deneme@example.com" })),
                new KeyValuePair<string, Func<Form>>("forgot_password", () => new ForgotPasswordForm("deneme@example.com")),
                new KeyValuePair<string, Func<Form>>("reset_password", () => new ResetPasswordForm()),
            };

            foreach (var entry in forms) TestClassicForm(entry.Key, entry.Value);
            TestMainMenuThemeToggle();
            TestMainMenuProjectsButton();   // G49
            TestEnglishClassicForms();   // G93
            UiTheme.SetTheme(ThemeKind.Dark);
        }

        private static void TestClassicForm(string name, Func<Form> create)
        {
            // Referans: aynı form temasız (ApplyColorsOnly kapalı) → kontrol konumları
            UiTheme.SetTheme(ThemeKind.Dark);
            ThemeApplier.ColorsOnlyEnabled = false;
            Dictionary<string, Rectangle> reference;
            Size refClient;
            Form refForm = create();
            try
            {
                refForm.ShowInTaskbar = false;
                refForm.Show();
                Application.DoEvents();
                reference = CollectBounds(refForm);
                refClient = refForm.ClientSize;
            }
            finally
            {
                refForm.Dispose();
                ThemeApplier.ColorsOnlyEnabled = true;
            }

            Form f = create();
            try
            {
                f.ShowInTaskbar = false;
                f.Show();
                Application.DoEvents();

                CheckClassicTheme(name, f, "koyu", reference, refClient);
                Shot(f, "screen_" + name + "_dark.png");

                UiTheme.SetTheme(ThemeKind.Light);   // AÇIK formun kendiliğinden yeniden boyanması beklenir
                Application.DoEvents();
                CheckClassicTheme(name, f, "açık", reference, refClient);
                Shot(f, "screen_" + name + "_light.png");

                UiTheme.SetTheme(ThemeKind.Dark);
                Application.DoEvents();
                Check(name + ": açık → koyu dönüşte form yeniden koyu (" + Hex(f.BackColor) + ")", Same(f.BackColor, UiTheme.Background), Hex(f.BackColor));
            }
            finally
            {
                f.Dispose();
            }
        }

        private static void CheckClassicTheme(string name, Form f, string theme, Dictionary<string, Rectangle> reference, Size refClient)
        {
            Check(name + " (" + theme + "): form zemini Background " + Hex(UiTheme.Background), Same(f.BackColor, UiTheme.Background), Hex(f.BackColor));

            int pairs;
            double worst;
            List<string> bad = MeasureContrast(f, out pairs, out worst);
            Check(name + " (" + theme + "): " + pairs + " metin/zemin çifti, en düşük kontrast " + worst.ToString("0.0", CultureInfo.InvariantCulture)
                  + " (metin ≥ 7, soluk/vurgu ≥ 4.5)", bad.Count == 0 && pairs > 0, string.Join("; ", bad));

            // GroupBox başlığı: renk formdan miras kalırsa Windows siyah çizer (G36'da ekran görüntüsünde yakalandı)
            MethodInfo shouldSerialize = typeof(Control).GetMethod("ShouldSerializeForeColor", BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (GroupBox g in All(f).OfType<GroupBox>())
                Check(name + " (" + theme + "): grup kutusu \"" + g.Text + "\" başlık rengi açıkça atanmış (" + Hex(g.ForeColor) + ")",
                      (bool)shouldSerialize.Invoke(g, null) && Same(g.ForeColor, UiTheme.Text), Hex(g.ForeColor));

            foreach (DataGridView g in All(f).OfType<DataGridView>())
            {
                bool ok = Same(g.BackgroundColor, UiTheme.Surface)
                          && UiTheme.Contrast(g.DefaultCellStyle.ForeColor, g.DefaultCellStyle.BackColor) >= 7
                          && UiTheme.Contrast(g.DefaultCellStyle.SelectionForeColor, g.DefaultCellStyle.SelectionBackColor) >= 4.5
                          && UiTheme.Contrast(g.ColumnHeadersDefaultCellStyle.ForeColor, g.ColumnHeadersDefaultCellStyle.BackColor) >= 7
                          && Same(g.DefaultCellStyle.SelectionBackColor, UiTheme.Accent) && Same(g.ColumnHeadersDefaultCellStyle.BackColor, UiTheme.SurfaceRaised)
                          && !g.EnableHeadersVisualStyles;
                Check(name + " (" + theme + "): tablo " + g.Name + " " + g.Rows.Count + " satır; zemin Surface, başlık SurfaceRaised, seçim Accent, kontrastlar geçti", ok && g.Rows.Count > 0,
                      "zemin " + Hex(g.BackgroundColor) + ", hücre " + Hex(g.DefaultCellStyle.ForeColor) + "/" + Hex(g.DefaultCellStyle.BackColor)
                      + ", başlık " + Hex(g.ColumnHeadersDefaultCellStyle.ForeColor) + "/" + Hex(g.ColumnHeadersDefaultCellStyle.BackColor));
            }

            Dictionary<string, Rectangle> now = CollectBounds(f);
            var moved = reference.Where(kv => !now.ContainsKey(kv.Key) || now[kv.Key] != kv.Value)
                                 .Select(kv => kv.Key + " " + kv.Value + " → " + (now.ContainsKey(kv.Key) ? now[kv.Key].ToString() : "yok")).ToList();
            Check(name + " (" + theme + "): " + reference.Count + " kontrolün konumu/boyutu temasız formla aynı, form " + f.ClientSize.Width + "×" + f.ClientSize.Height,
                  moved.Count == 0 && now.Count == reference.Count && f.ClientSize == refClient,
                  string.Join("; ", moved.Take(5)) + (f.ClientSize != refClient ? " form " + refClient + " → " + f.ClientSize : ""));
        }

        /// <summary>Her görünen metin kontrolünün yazı/zemin kontrastı. Sınır: soluk metin ve vurgu (bağlantı, birincil düğme) 4.5, gerisi 7.</summary>
        private static List<string> MeasureContrast(Form f, out int pairs, out double worst)
        {
            var bad = new List<string>();
            pairs = 0;
            worst = 21;
            foreach (Control c in All(f))
            {
                if (!c.Visible || c is DateTimePicker || c is DataGridView) continue;   // tarih seçiciyi Windows çizer; tablo ayrı ölçülür
                if (string.IsNullOrEmpty(c.Text) && !(c is TextBoxBase) && !(c is ComboBox)) continue;
                if (!(c is Label || c is ButtonBase || c is GroupBox || c is TextBoxBase || c is ComboBox)) continue;

                Color fg, bg;
                double min = 7.0;
                if (c is RoundButton)
                {
                    // Kit düğmesi kendi çizer: Secondary = Text / SurfaceRaised
                    fg = UiTheme.Text; bg = UiTheme.SurfaceRaised;
                }
                else if (c is LinkLabel)
                {
                    fg = ((LinkLabel)c).LinkColor; bg = EffectiveBack(c); min = 4.5;
                }
                else
                {
                    fg = c.ForeColor; bg = EffectiveBack(c);
                    if (Same(fg, UiTheme.MutedText) || (c is Button && Same(bg, UiTheme.Accent))) min = 4.5;
                }

                double ratio = UiTheme.Contrast(fg, bg);
                pairs++;
                worst = Math.Min(worst, ratio);
                if (ratio < min)
                    bad.Add(c.Name + " \"" + c.Text + "\" " + Hex(fg) + "/" + Hex(bg) + " = " + ratio.ToString("0.0", CultureInfo.InvariantCulture) + " < " + min.ToString("0.0", CultureInfo.InvariantCulture));
            }
            return bad;
        }

        private static Color EffectiveBack(Control c)
        {
            for (Control p = c; p != null; p = p.Parent)
                if (p.BackColor.A == 255) return p.BackColor;
            return UiTheme.Background;
        }

        private static IEnumerable<Control> All(Control root)
        {
            foreach (Control c in root.Controls)
            {
                yield return c;
                foreach (Control d in All(c)) yield return d;
            }
        }

        private static Dictionary<string, Rectangle> CollectBounds(Control root)
        {
            var map = new Dictionary<string, Rectangle>();
            Collect(root, "", map);
            return map;
        }

        private static void Collect(Control parent, string prefix, Dictionary<string, Rectangle> map)
        {
            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control c = parent.Controls[i];
                string key = prefix + "/" + (string.IsNullOrEmpty(c.Name) ? c.GetType().Name + "#" + i : c.Name);
                map[key] = c.Bounds;
                if (!(c is DataGridView) && !(c is UpDownBase)) Collect(c, key, map);   // iç parçalar (kaydırma çubukları) tema dışı
            }
        }

        /// <summary>Gerçek ekran görüntüsü; ekran kilitliyse/kapalıysa yöntem metni BİLGİ olarak yazılır, KALDI sayılmaz.</summary>
        private static void Shot(Form f, string file)
        {
            string path = Path.Combine(_dir, file);
            try
            {
                string how = SandboxShared.ScreenCapture.Capture(f, path, Application.DoEvents);
                Console.WriteLine("   BİLGİ " + path + " (" + how + ")");
            }
            catch (Exception ex)
            {
                Console.WriteLine("   BİLGİ " + file + " alınamadı: " + ex.Message);
            }
        }

        private static List<User> FakeUsers()
        {
            return new List<User>
            {
                new User { UserId = 1, Email = "admin@example.com", FirstName = "Ayşe", LastName = "Yönetici", RoleId = 1, RoleName = "Admin", MustChangePassword = false, CreatedAt = new DateTime(2026, 9, 1) },
                new User { UserId = 2, Email = "ogrenci@example.com", FirstName = "Ali", LastName = "Öğrenci", RoleId = 2, RoleName = "User", MustChangePassword = false, CreatedAt = new DateTime(2026, 9, 2) },
                new User { UserId = 3, Email = "yeni@example.com", FirstName = "Işıl", LastName = "Çalışkan", RoleId = 2, RoleName = "User", IsActive = false, CreatedAt = new DateTime(2026, 9, 3) },
            };
        }

        private static List<AuditLog> FakeLogs()
        {
            return new List<AuditLog>
            {
                new AuditLog { AuditLogId = 1, UserId = 1, UserEmail = "admin@example.com", EventType = "LOGIN_SUCCESS", Description = "Giriş başarılı.", CreatedAt = new DateTime(2026, 10, 28, 9, 0, 0) },
                new AuditLog { AuditLogId = 2, UserId = 2, UserEmail = "ogrenci@example.com", EventType = "LOGIN_FAILED", Description = "Hatalı parola.", CreatedAt = new DateTime(2026, 10, 28, 9, 5, 0) },
                new AuditLog { AuditLogId = 3, UserId = 2, UserEmail = "ogrenci@example.com", EventType = "PRESET_SAVED", Description = "Preset kaydedildi.", CreatedAt = new DateTime(2026, 10, 28, 9, 10, 0) },
            };
        }

        /// <summary>Ana ekrandaki "Görünüm" düğmesi temayı değiştirir ve açık formu (kendisi dahil) anında yeniden boyar.</summary>
        private static void TestMainMenuThemeToggle()
        {
            UiTheme.SetTheme(ThemeKind.Dark);
            var main = new UserMainForm { ShowInTaskbar = false };
            var other = new LoginForm { ShowInTaskbar = false };
            try
            {
                main.Show();
                other.Show();
                Application.DoEvents();
                RoundButton toggle = All(main).OfType<RoundButton>().FirstOrDefault(b => b.Text.StartsWith("Görünüm", StringComparison.Ordinal));
                Check("Ana ekran: \"Görünüm\" düğmesi kit RoundButton", toggle != null);
                if (toggle == null) return;

                InvokeClick(toggle);
                Application.DoEvents();
                Check("Görünüm düğmesi → açık tema; ana ekran ve açık giriş formu anında açık (" + Hex(main.BackColor) + ", " + Hex(other.BackColor) + ")",
                      UiTheme.Current == ThemeKind.Light && Same(main.BackColor, UiTheme.Background) && Same(other.BackColor, UiTheme.Background)
                      && toggle.Text.StartsWith("Görünüm: Açık", StringComparison.Ordinal), toggle.Text);
                InvokeClick(toggle);
                Application.DoEvents();
                Check("Görünüm düğmesi tekrar → koyu tema, formlar koyu", UiTheme.Current == ThemeKind.Dark && Same(main.BackColor, UiTheme.Background) && Same(other.BackColor, UiTheme.Background));
            }
            finally
            {
                main.Dispose();
                other.Dispose();
            }
        }

        /// <summary>G49: kullanıcı ve admin ana ekranında "Projelerim" düğmesi (MainMenuExtras ile): kit düğmesi, öteki satırlarla hizalı, tema düğmesinden önce.</summary>
        private static void TestMainMenuProjectsButton()
        {
            foreach (var entry in new[] { new KeyValuePair<string, Func<Form>>("kullanıcı", () => new UserMainForm()), new KeyValuePair<string, Func<Form>>("admin", () => new AdminMainForm()) })
            {
                foreach (ThemeKind kind in new[] { ThemeKind.Dark, ThemeKind.Light })
                {
                    UiTheme.SetTheme(kind);
                    Form f = entry.Value();
                    try
                    {
                        f.ShowInTaskbar = false;
                        f.Show();
                        Application.DoEvents();
                        List<RoundButton> buttons = All(f).OfType<RoundButton>().OrderBy(b => b.Top).ToList();
                        RoundButton projects = buttons.FirstOrDefault(b => b.Text == "Projelerim");
                        RoundButton presets = buttons.FirstOrDefault(b => b.Text == "Presetlerim");
                        RoundButton theme = buttons.FirstOrDefault(b => b.Text.StartsWith("Görünüm", StringComparison.Ordinal));
                        string label = entry.Key + " ana ekranı (" + (kind == ThemeKind.Dark ? "koyu" : "açık") + ")";
                        Check(label + ": \"Projelerim\" düğmesi kit RoundButton, görünür", projects != null && projects.Visible);
                        if (projects == null || presets == null || theme == null) continue;
                        Check(label + ": Projelerim, Presetlerim ile aynı sol kenar/genişlik; Görünüm düğmesinin üstünde",
                              projects.Left == presets.Left && projects.Width == presets.Width && projects.Bottom <= theme.Top && projects.Top > presets.Top);
                        Check(label + ": ana ekranda birincil düğme yok (Projelerim ikincil)", projects.Kind == ButtonKind.Secondary && !buttons.Any(b => b.Kind == ButtonKind.Primary));
                        Check(label + ": düğme formun içinde (form " + f.ClientSize.Height + " px, düğme alt " + theme.Bottom + ")", theme.Bottom < f.ClientSize.Height);
                        Check("bilerek-boz: 5 px kaymış düğme hizalama kontrolünden DÜŞER", !(projects.Left + 5 == presets.Left && projects.Width == presets.Width));
                        if (kind == ThemeKind.Dark) Shot(f, "screen_g49_" + (entry.Key == "admin" ? "admin" : "user") + "_main_dark.png");
                        else Shot(f, "screen_g49_" + (entry.Key == "admin" ? "admin" : "user") + "_main_light.png");
                    }
                    finally
                    {
                        f.Dispose();
                    }
                }
            }
            UiTheme.SetTheme(ThemeKind.Dark);
        }

        // ================================================================ 9) Şifremi hatırla

        private const string TestEmail = "ogrenci@example.com";
        private const string TestPassword = "Gizli-Parola_123!ğş";

        private static void TestRememberedCredentials()
        {
            string dir = Path.Combine(_dir, "cred");
            Directory.CreateDirectory(dir);
            RememberedCredentials.PathOverride = Path.Combine(dir, "credentials.bin");
            string path = RememberedCredentials.FilePath;
            string realPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoEfektEditoru", "credentials.bin");
            Check("Kayıt yolu test klasöründe (gerçek %LOCALAPPDATA% dosyasına dokunulmaz)", !string.Equals(path, realPath, StringComparison.OrdinalIgnoreCase), path);

            bool saved = RememberedCredentials.Save(TestEmail, TestPassword);
            SavedLogin back = RememberedCredentials.Load();
            Check("Save → Load aynı e-posta ve parola", saved && back != null && back.Email == TestEmail && back.Password == TestPassword);
            Check("Atomik yazım: .tmp artığı yok", File.Exists(path) && !File.Exists(path + ".tmp"));

            byte[] file = File.ReadAllBytes(path);
            bool plainUtf8 = Contains(file, Encoding.UTF8.GetBytes(TestPassword)) || Contains(file, Encoding.UTF8.GetBytes("Gizli-Parola"));
            bool plainUtf16 = Contains(file, Encoding.Unicode.GetBytes(TestPassword)) || Contains(file, Encoding.Unicode.GetBytes("Gizli-Parola"));
            bool emailPlain = Contains(file, Encoding.UTF8.GetBytes(TestEmail)) || Contains(file, Encoding.Unicode.GetBytes(TestEmail));
            Check("Dosya düz parolayı İÇERMİYOR (UTF-8 ve UTF-16 bayt araması; " + file.Length + " bayt)", !plainUtf8 && !plainUtf16);
            Check("Dosya düz e-postayı da içermiyor", !emailPlain);

            Check("Başka entropiyle çözülemiyor", !Decrypts(file, Encoding.UTF8.GetBytes("başka-uygulama")));
            Check("Entropisiz çözülemiyor", !Decrypts(file, null));
            Check("Doğru entropiyle (uygulama sabiti + SID) çözülüyor", Decrypts(file, RememberedCredentials.Entropy()));

            // Üzerine yazma (File.Replace yolu)
            bool resaved = RememberedCredentials.Save("ikinci@example.com", "Baska-Parola_9");
            back = RememberedCredentials.Load();
            Check("İkinci Save var olan dosyanın yerine geçer", resaved && back != null && back.Email == "ikinci@example.com" && !File.Exists(path + ".tmp"));

            File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 });
            bool threw = false;
            try { back = RememberedCredentials.Load(); } catch (Exception) { threw = true; }
            Check("Bozuk dosya → Load null, istisna yok, dosya silindi", !threw && back == null && !File.Exists(path));

            RememberedCredentials.Save(TestEmail, TestPassword);
            RememberedCredentials.Clear();
            Check("Clear → dosya yok, Load null", !File.Exists(path) && RememberedCredentials.Load() == null);
        }

        private static bool Decrypts(byte[] cipher, byte[] entropy)
        {
            try { ProtectedData.Unprotect(cipher, entropy, DataProtectionScope.CurrentUser); return true; }
            catch (CryptographicException) { return false; }
        }

        private static bool Contains(byte[] hay, byte[] needle)
        {
            for (int i = 0; i + needle.Length <= hay.Length; i++)
            {
                int j = 0;
                while (j < needle.Length && hay[i + j] == needle[j]) j++;
                if (j == needle.Length) return true;
            }
            return false;
        }

        private static T Field<T>(object o, string name) where T : class
        {
            return o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).GetValue(o) as T;
        }

        private static void TestLoginRemember()
        {
            string dir = Path.Combine(_dir, "cred_login");
            Directory.CreateDirectory(dir);
            RememberedCredentials.PathOverride = Path.Combine(dir, "credentials.bin");
            string path = RememberedCredentials.FilePath;
            UiTheme.SetTheme(ThemeKind.Dark);

            // Kayıt yokken: kutular boş, onay işaretsiz
            using (var empty = new LoginForm())
            {
                Check("LoginForm (kayıt yok): kutular boş, \"Şifremi hatırla\" işaretsiz",
                      Field<TextBox>(empty, "txtEmail").Text == "" && Field<TextBox>(empty, "txtPassword").Text == "" && !empty.chkRemember.Checked);
                CheckBox show = Field<CheckBox>(empty, "chkShowPassword");
                Check("\"Şifremi hatırla\" \"Şifreyi Göster\"in yanında, aynı satırda, çakışmıyor, giriş düğmesinin içinde kalıyor",
                      empty.chkRemember.Top == show.Top && empty.chkRemember.Left > show.Right && empty.chkRemember.Right <= Field<Button>(empty, "btnLogin").Right,
                      empty.chkRemember.Bounds + " / " + show.Bounds);
            }

            RememberedCredentials.Save(TestEmail, TestPassword);
            using (var f = new LoginForm())
            {
                f.ShowInTaskbar = false;
                f.Show();
                Application.DoEvents();
                Check("LoginForm (kayıt var): e-posta ve parola dolu, onay işaretli",
                      Field<TextBox>(f, "txtEmail").Text == TestEmail && Field<TextBox>(f, "txtPassword").Text == TestPassword && f.chkRemember.Checked);
                Check("Otomatik giriş YOK: giriş formu açık kaldı", f.Visible && !f.IsDisposed);
                Shot(f, "screen_login_remembered_dark.png");

                // Başarılı giriş + işaretli → kaydedilir (yeni parola)
                f.UpdateRemembered(true, TestEmail, "Yeni-Parola_1");
                SavedLogin s = RememberedCredentials.Load();
                Check("Başarılı giriş + işaretli → şifreli kaydedildi", s != null && s.Password == "Yeni-Parola_1");

                // Başarısız giriş, kayıttakinden FARKLI parola (kullanıcı yanlış yazdı) → kayıt kalır
                f.UpdateRemembered(false, TestEmail, "yanlis");
                Check("Başarısız giriş (elle yazılmış farklı parola) → kayıt kalır", RememberedCredentials.Load() != null);

                // Başarısız giriş, KAYITLI bilgilerle (parola başka yerden değişmiş) → silinir
                f.UpdateRemembered(false, TestEmail.ToUpperInvariant(), "Yeni-Parola_1");
                Check("Kayıtlı bilgilerle giriş başarısız (parola değişmiş) → dosya silindi", !File.Exists(path));

                // İşaret kaldırılınca hemen Clear
                RememberedCredentials.Save(TestEmail, TestPassword);
                f.chkRemember.Checked = false;
                Check("İşaret kaldırılınca kayıt silindi (Clear)", !File.Exists(path));

                // İşaretsiz başarılı giriş → kayıt yok
                RememberedCredentials.Save(TestEmail, TestPassword);
                f.UpdateRemembered(true, TestEmail, TestPassword);
                Check("İşaretsiz başarılı giriş → dosya silindi", !File.Exists(path));
            }
        }
    }
}
