using System;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.Helpers;

namespace MyProject.UI
{
    public partial class LoginForm : Form
    {
        private readonly AuthService _authService;
        private readonly ToolTip _capsTip = new ToolTip();

        public LoginForm()
        {
            InitializeComponent();
            _authService = new AuthService();

            txtPassword.KeyUp += (s, e) => CheckCapsLock();
            txtPassword.GotFocus += (s, e) => CheckCapsLock();
        }

        private void CheckCapsLock()
        {
            if (IsKeyLocked(Keys.CapsLock))
            {
                _capsTip.Show("Dikkat: Caps Lock açık!", txtPassword, 0, txtPassword.Height + 2, 2000);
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
                MessageHelper.Warning("Lütfen e-posta adresinizi giriniz.");
                txtEmail.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(password))
            {
                MessageHelper.Warning("Lütfen parolanızı giriniz.");
                txtPassword.Focus();
                return;
            }

            try
            {
                var result = _authService.Login(email, password);

                if (!result.Success)
                {
                    MessageHelper.Warning(result.Message);
                    return;
                }

                User user = result.Data;

                // Kılavuz Madde 8: İlk girişte zorunlu parola değişimi kontrolü
                if (user.MustChangePassword)
                {
                    MessageHelper.Info("İlk girişiniz olduğu için güvenlik gereği parolanızı değiştirmeniz gerekmektedir.");

                    using (var changeForm = new ChangePasswordForm(user, isFirstLogin: true))
                    {
                        var dr = changeForm.ShowDialog(this);
                        if (dr != DialogResult.OK)
                        {
                            MessageHelper.Warning("Parolanızı değiştirmeden sisteme giriş yapamazsınız.");
                            _authService.Logout();
                            return;
                        }
                    }
                }

                // Rolüne göre ilgili ana formu aç
                this.Hide();

                if (user.RoleName == "Admin")
                {
                    using (var adminForm = new AdminMainForm())
                    {
                        adminForm.ShowDialog();
                    }
                }
                else
                {
                    using (var userForm = new UserMainForm())
                    {
                        userForm.ShowDialog();
                    }
                }

                _authService.Logout();
                txtPassword.Clear();
                this.Show();
            }
            catch (Exception ex)
            {
                MessageHelper.Error("Sistem hatası: " + ex.Message);
            }
        }

        private void lnkRegister_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            using (var registerForm = new RegisterForm())
            {
                if (registerForm.ShowDialog(this) == DialogResult.OK)
                {
                    MessageHelper.Info("Hesabınız oluşturuldu, giriş yapabilirsiniz.");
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
    }
}
