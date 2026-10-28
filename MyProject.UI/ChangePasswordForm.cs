using System;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI.Security;

namespace MyProject.UI
{
    public partial class ChangePasswordForm : Form
    {
        private readonly User _user;
        private readonly bool _isFirstLogin;
        private readonly PasswordService _passwordService;

        public ChangePasswordForm(User user, bool isFirstLogin = false)
        {
            InitializeComponent();
            _user = user;
            _isFirstLogin = isFirstLogin;
            _passwordService = new PasswordService();

            if (_isFirstLogin)
            {
                this.Text = "İlk Giriş - Zorunlu Parola Değiştirme";
                lblOldPassword.Text = "Geçici Parolanız:";
                btnCancel.Text = "Vazgeç (Çıkış)";
            }

            lblPolicy.ForeColor = UiTheme.MutedText;   // tasarımcının DarkSlateGray'i koyu temada okunmaz: soluk metin rolü
            UiTheme.ApplyColorsOnly(this);
        }

        private void chkShowPasswords_CheckedChanged(object sender, EventArgs e)
        {
            char p = chkShowPasswords.Checked ? '\0' : '*';
            txtOldPassword.PasswordChar = p;
            txtNewPassword.PasswordChar = p;
            txtNewPasswordConfirm.PasswordChar = p;
        }

        private void btnSave_Click(object sender, EventArgs e)
        {
            string oldPass = txtOldPassword.Text;
            string newPass = txtNewPassword.Text;
            string newPassConfirm = txtNewPasswordConfirm.Text;

            var result = _passwordService.ChangePassword(
                _user.UserId,
                oldPass,
                newPass,
                newPassConfirm,
                _isFirstLogin
            );

            if (!result.Success)
            {
                MessageHelper.Warning(result.Message);
                return;
            }

            RememberedCredentials.Clear();   // "Şifremi hatırla" kaydı artık eski parolayı tutuyor
            MessageHelper.Info("Parolanız başarıyla güncellendi.");
            _user.MustChangePassword = false;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            if (_isFirstLogin)
            {
                if (MessageHelper.Confirm("Parolanızı değiştirmeden sisteme giriş yapamazsınız. Çıkmak istiyor musunuz?"))
                {
                    this.DialogResult = DialogResult.Cancel;
                    this.Close();
                }
            }
            else
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            }
        }
    }
}
