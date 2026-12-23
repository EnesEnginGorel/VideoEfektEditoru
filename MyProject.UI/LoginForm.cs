using System;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI.Security;

namespace MyProject.UI
{
    public partial class LoginForm : Form
    {
        private readonly AuthService _authService;
        private readonly ToolTip _capsTip = new ToolTip();

        /// <summary>"Şifremi hatırla" (G36): tasarımcıya dokunmadan kodla, "Şifreyi Göster"in yanına eklenir.</summary>
        internal readonly CheckBox chkRemember;

        public LoginForm()
        {
            InitializeComponent();
            ApplyTexts();
            _authService = new AuthService();

            txtPassword.KeyUp += (s, e) => CheckCapsLock();
            txtPassword.GotFocus += (s, e) => CheckCapsLock();

            chkRemember = new CheckBox
            {
                Name = "chkRemember",
                Text = UiText.T("login.remember"),
                AutoSize = true,
                Font = chkShowPassword.Font,
                Left = chkShowPassword.Right + UiTheme.Space5,
                Top = chkShowPassword.Top,
                TabIndex = chkShowPassword.TabIndex,
                UseVisualStyleBackColor = true
            };
            // İşaret kaldırılınca kayıt hemen silinir (kullanıcı "hatırlama" dedi)
            chkRemember.CheckedChanged += (s, e) => { if (!chkRemember.Checked) RememberedCredentials.Clear(); };
            Controls.Add(chkRemember);

            AddLanguageLink();
            FillRemembered();
            btnLogin.BackColor = UiTheme.Accent;   // ekranın tek birincil düğmesi; Apply rolü Accent olarak korur
            UiTheme.ApplyColorsOnly(this);
        }

        // İlk açılışta dil giriş ekranından da seçilebilsin: sağ üstte küçük bir bağlantı; yazılar hemen yenilenir
        private void AddLanguageLink()
        {
            var link = new LinkLabel
            {
                Name = "lnkLanguage",
                Text = "Türkçe · English",   // dil adları her dilde aynı yazılır
                AutoSize = true,
                Font = chkShowPassword.Font,
                Top = lblEmail.Top,
                TabIndex = 100
            };
            link.Links.Clear();
            link.Links.Add(0, "Türkçe".Length, UiLanguage.Turkish);
            link.Links.Add(link.Text.Length - "English".Length, "English".Length, UiLanguage.English);
            link.LinkClicked += (s, e) =>
            {
                UiText.SetLanguage((UiLanguage)e.Link.LinkData);
                ApplyTexts();
            };
            Controls.Add(link);
            link.Left = txtEmail.Right - link.PreferredWidth;
        }

        /// <summary>Kayıtlı giriş varsa kutuları doldurur ve onayı işaretler. Otomatik giriş YOK: kullanıcı "Giriş Yap"a basar.</summary>
        internal void FillRemembered()
        {
            SavedLogin saved = RememberedCredentials.Load();
            if (saved == null) return;
            txtEmail.Text = saved.Email;
            txtPassword.Text = saved.Password;
            chkRemember.Checked = true;
        }

        /// <summary>
        /// Giriş denemesinin sonucuna göre hatırlanan bilgiyi günceller. Başarılı + işaretli → şifreli kaydet; başarılı + işaretsiz → sil;
        /// başarısız ve denenen bilgiler kayıttakilerse (parola başka yerden değişmiş) → sil.
        /// </summary>
        internal void UpdateRemembered(bool loginSucceeded, string email, string password)
        {
            if (loginSucceeded)
            {
                if (chkRemember.Checked) RememberedCredentials.Save(email, password);
                else RememberedCredentials.Clear();
                return;
            }

            SavedLogin saved = RememberedCredentials.Load();
            if (saved != null && string.Equals(saved.Email, email, StringComparison.OrdinalIgnoreCase) && saved.Password == password)
                RememberedCredentials.Clear();
        }

        private void CheckCapsLock()
        {
            if (IsKeyLocked(Keys.CapsLock))
            {
                _capsTip.Show(UiText.T("login.capsLock"), txtPassword, 0, txtPassword.Height + 2, 2000);
            }
            else
            {
                _capsTip.Hide(txtPassword);
            }
        }

        private void chkShowPassword_CheckedChanged(object sender, EventArgs e)
        {
            txtPassword.PasswordChar = chkShowPassword.Checked ? '\0' : '*';
        }

        private void btnLogin_Click(object sender, EventArgs e)
        {
            string email = txtEmail.Text.Trim();
            string password = txtPassword.Text;

            if (string.IsNullOrWhiteSpace(email))
            {
                MessageHelper.Warning(UiText.T("login.enterEmail"));
                txtEmail.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(password))
            {
                MessageHelper.Warning(UiText.T("login.enterPassword"));
                txtPassword.Focus();
                return;
            }

            try
            {
                var result = _authService.Login(email, password);

                if (!result.Success)
                {
                    UpdateRemembered(false, email, password);
                    MessageHelper.Warning(result.Message);
                    return;
                }

                User user = result.Data;
                bool mustChange = user.MustChangePassword;

                // Kılavuz Madde 8: İlk girişte zorunlu parola değişimi kontrolü
                if (user.MustChangePassword)
                {
                    MessageHelper.Info(UiText.T("login.firstLoginChange"));

                    using (var changeForm = new ChangePasswordForm(user, isFirstLogin: true))
                    {
                        var dr = changeForm.ShowDialog(this);
                        if (dr != DialogResult.OK)
                        {
                            MessageHelper.Warning(UiText.T("login.mustChange"));
                            _authService.Logout();
                            return;
                        }
                    }
                }

                // Geçici parola değiştirildiyse eski parolayı hatırlamanın anlamı yok (ChangePasswordForm kaydı zaten siler)
                if (!mustChange) UpdateRemembered(true, email, password);

                // Rolüne göre ilgili ana formu aç
                this.Hide();

                if (user.RoleName == "Admin")
                {
                    using (Form adminForm = MyProject.UI.Home.HomeForm.CreateMain())
                    {
                        adminForm.ShowDialog();
                    }
                }
                else
                {
                    using (Form userForm = MyProject.UI.Home.HomeForm.CreateMain())
                    {
                        userForm.ShowDialog();
                    }
                }

                _authService.Logout();
                txtPassword.Clear();
                FillRemembered();
                this.Show();
            }
            catch (Exception ex)
            {
                MessageHelper.Error(UiText.F("login.systemError", ex.Message));
            }
        }

        private void lnkRegister_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            using (var registerForm = new RegisterForm())
            {
                if (registerForm.ShowDialog(this) == DialogResult.OK)
                {
                    MessageHelper.Info(UiText.T("login.accountCreated"));
                    txtEmail.Text = registerForm.RegisteredEmail;
                    txtPassword.Clear();
                    txtPassword.Focus();
                }
            }
        }

        private void lnkForgotPassword_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            using (var forgotForm = new ForgotPasswordForm(txtEmail.Text.Trim()))
            {
                forgotForm.ShowDialog(this);
            }
        }

        // Tasarımcıdaki metinler arayüz dilinde yeniden yazılır (Türkçesi birebir aynı)
        private void ApplyTexts()
        {
            Text = UiText.T("login.title");
            lblEmail.Text = UiText.T("login.email");
            lblPassword.Text = UiText.T("login.password");
            chkShowPassword.Text = UiText.T("login.showPassword");
            btnLogin.Text = UiText.T("login.signIn");
            lnkForgotPassword.Text = UiText.T("login.forgot");
            lnkRegister.Text = UiText.T("login.createAccount");
            if (chkRemember == null) return;   // kurucudaki ilk çağrı: kutu henüz eklenmedi
            chkRemember.Text = UiText.T("login.remember");
            chkRemember.Left = chkShowPassword.Right + UiTheme.Space5;
        }
    }
}
