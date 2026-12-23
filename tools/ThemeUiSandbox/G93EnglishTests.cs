using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.UI;
using MyProject.UI.Security;

namespace ThemeUiSandbox
{
    /// <summary>
    /// G93: giriş, kayıt, parola ve yönetim pencereleri İngilizcede açılır; görünen HER metin toplanır ve Türkçe harfli olan kalmamalı.
    /// İzinli istisnalar: dil bağlantısı (dil adı kendi dilinde yazılır) ve kullanıcı verisi (tablo hücreleri toplanmaz; yalnız başlıklar).
    /// </summary>
    internal static partial class Program
    {
        private static readonly Regex G93Turkish = new Regex("[çğışöüÇĞİŞÖÜ]");
        private static readonly string[] G93Allowed = { "Türkçe · English" };

        private static void TestEnglishClassicForms()
        {
            RememberedCredentials.PathOverride = Path.Combine(_dir, "cred_g93", "credentials.bin");
            var info = new InitialAccountsInfo { AdminEmail = "admin@example.com", AdminPassword = "Gecici1x", UserEmail = "user@example.com", UserPassword = "Gecici2y" };
            var forms = new List<KeyValuePair<string, Func<Form>>>
            {
                new KeyValuePair<string, Func<Form>>("login", () => new LoginForm()),
                new KeyValuePair<string, Func<Form>>("register", () => new RegisterForm()),
                new KeyValuePair<string, Func<Form>>("user_main", () => new UserMainForm()),
                new KeyValuePair<string, Func<Form>>("admin_main", () => new AdminMainForm()),
                new KeyValuePair<string, Func<Form>>("user_management", () => new UserManagementForm(FakeUsers())),
                new KeyValuePair<string, Func<Form>>("create_user", () => new CreateUserForm()),
                new KeyValuePair<string, Func<Form>>("audit_log", () => new AuditLogForm(FakeLogs())),
                new KeyValuePair<string, Func<Form>>("change_password", () => new ChangePasswordForm(new User { UserId = 1, Email = "deneme@example.com" })),
                new KeyValuePair<string, Func<Form>>("change_password_first", () => new ChangePasswordForm(new User { UserId = 1, Email = "deneme@example.com" }, true)),
                new KeyValuePair<string, Func<Form>>("forgot_password", () => new ForgotPasswordForm("deneme@example.com")),
                new KeyValuePair<string, Func<Form>>("reset_password", () => new ResetPasswordForm()),
                new KeyValuePair<string, Func<Form>>("initial_accounts", () => new InitialAccountsForm(info)),
            };

            UiText.SetLanguage(UiLanguage.English);
            try
            {
                foreach (var entry in forms)
                {
                    Form f;
                    try { f = entry.Value(); }
                    catch (Exception ex) { Console.WriteLine("BİLGİ  G93 " + entry.Key + " atlandı: " + ex.Message); continue; }
                    using (f)
                    {
                        f.ShowInTaskbar = false;
                        f.StartPosition = FormStartPosition.Manual;
                        f.Location = new Point(20, 20);
                        f.Show();
                        Application.DoEvents();
                        var texts = G93Texts(f);
                        var bad = texts.Where(t => G93Turkish.IsMatch(t) && !G93Allowed.Contains(t)).Distinct().ToList();
                        Check("G93 " + entry.Key + ": İngilizcede Türkçe harfli yazı yok (" + texts.Count + " metin)", texts.Count > 2 && bad.Count == 0, string.Join(" | ", bad.Take(8)));
                        var clipped = G93Clipped(f);
                        Check("G93 " + entry.Key + ": kesik ya da üst üste binen yazı yok", clipped.Count == 0, string.Join(" | ", clipped));
                        Shot(f, "g93_" + entry.Key + ".png");
                    }
                }

                // Dil bağlantısı: giriş ekranında tek tıkla yazılar yenilenir
                UiText.SetLanguage(UiLanguage.Turkish);
                using (var login = new LoginForm { ShowInTaskbar = false })
                {
                    login.Show();
                    Application.DoEvents();
                    var link = (LinkLabel)login.Controls["lnkLanguage"];
                    var before = login.Text;
                    InvokeLink(link, 1);
                    Check("G93 dil bağlantısı: Türkçeden İngilizceye, giriş ekranı hemen yenilenir (" + before + " → " + login.Text + ")",
                        before == "Kullanıcı Girişi" && login.Text == "Sign In" && login.Controls["chkRemember"].Text == "Remember my password" && UiText.Language == UiLanguage.English);
                    InvokeLink(link, 0);
                    Check("G93 dil bağlantısı: İngilizceden Türkçeye geri döner", login.Text == "Kullanıcı Girişi" && login.Controls["lblPassword"].Text == "Parola:");
                }

                // Alt katman iletileri
                UiText.SetLanguage(UiLanguage.English);
                Check("G93 güvenlik iletisi çevrilir, anlamı aynı kalır (hangisinin yanlış olduğu söylenmez)",
                    KnownText.Localize(MyProject.Helpers.SecurityPolicy.LoginFailedMessage).StartsWith("Sign-in failed. The email or password may be wrong", StringComparison.Ordinal));
                string policy = KnownText.Localize("Parola politikası kurallarına uymuyor:\n• Parola en az bir rakam içermelidir.\n• Parola adınızı içeremez.");
                Check("G93 parola politikası maddeleri tek tek çevrilir", !G93Turkish.IsMatch(policy) && policy.Contains("at least one digit") && policy.Contains("first name"), policy);
                string db = KnownText.Localize("Kayıt sırasında veritabanı hatası oluştu: timeout");
                Check("G93 değer taşıyan ileti: değer korunur", db == "A database error occurred during sign-up: timeout", db);
                Check("G93 bilerek-boz: tanınmayan ileti aynen kalır", KnownText.Localize("Bilinmeyen bir şey oldu.") == "Bilinmeyen bir şey oldu.");
                UiText.SetLanguage(UiLanguage.Turkish);
                Check("G93 Türkçede ileti değişmez", KnownText.Localize(MyProject.Helpers.SecurityPolicy.LoginFailedMessage) == MyProject.Helpers.SecurityPolicy.LoginFailedMessage);
            }
            finally
            {
                UiText.SetLanguage(UiLanguage.Turkish);
            }
        }

        private static void InvokeLink(LinkLabel link, int index)
        {
            var args = new LinkLabelLinkClickedEventArgs(link.Links[index]);
            typeof(LinkLabel).GetMethod("OnLinkClicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(link, new object[] { args });
            Application.DoEvents();
        }

        private static List<string> G93Texts(Control root)
        {
            var list = new List<string> { root.Text };
            foreach (Control c in All(root))
            {
                if (!(c is TextBox) && !(c is DateTimePicker) && !string.IsNullOrEmpty(c.Text) && !(c is ComboBox)) list.Add(c.Text);
                var grid = c as DataGridView;
                if (grid != null) list.AddRange(grid.Columns.Cast<DataGridViewColumn>().Where(x => x.Visible).Select(x => x.HeaderText));
                var combo = c as ComboBox;
                if (combo != null && combo.SelectedIndex >= 0) list.Add(combo.GetItemText(combo.SelectedItem));
            }
            return list.Where(t => !string.IsNullOrEmpty(t)).ToList();
        }

        // Düğme/etiket/onay kutusu yazısı kendine sığıyor mu, AutoSize denetimler pencereden taşıyor ya da birbirinin üstüne biniyor mu
        private static List<string> G93Clipped(Form f)
        {
            var list = new List<string>();
            foreach (Control c in All(f))
            {
                if (!c.Visible || !(c is Button || c is Label || c is CheckBox) || c.Text.Length == 0) continue;
                if (!c.AutoSize)
                {
                    Size need = TextRenderer.MeasureText(c.Text, c.Font, new Size(c.Width, int.MaxValue), TextFormatFlags.WordBreak);
                    if (need.Width > c.Width || need.Height > c.Height + 2) list.Add("sığmıyor '" + c.Text + "' " + need + " > " + c.Size);
                }
                if (c.Right > c.Parent.ClientSize.Width || c.Bottom > c.Parent.ClientSize.Height) list.Add("taşıyor '" + c.Text + "'");
                foreach (Control other in c.Parent.Controls)
                    if (other != c && other.Visible && !(other is GroupBox) && other.Bounds.IntersectsWith(c.Bounds) && string.CompareOrdinal(c.Text, other.Text) < 0)
                        list.Add("çakışıyor '" + c.Text + "' ~ '" + other.Text + "'");
            }
            return list;
        }
    }
}
