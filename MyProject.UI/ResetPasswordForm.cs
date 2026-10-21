using System;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Helpers;

namespace MyProject.UI
{
    public partial class ResetPasswordForm : Form
    {
        private readonly PasswordResetService _resetService;

        public ResetPasswordForm(string initialToken = "")
        {
            InitializeComponent();
            _resetService = new PasswordResetService();

            if (!string.IsNullOrWhiteSpace(initialToken))
            {
                txtToken.Text = initialToken.Trim();
            }
        }

        private void chkShowPasswords_CheckedChanged(object sender, EventArgs e)
        {
            char p = chkShowPasswords.Checked ? '\0' : '*';
            txtNewPassword.PasswordChar = p;
            txtNewPasswordConfirm.PasswordChar = p;
        }

        private void btnReset_Click(object sender, EventArgs e)
        {
            string token = txtToken.Text.Trim();
            string newPass = txtNewPassword.Text;
            string newPassConfirm = txtNewPasswordConfirm.Text;

            if (string.IsNullOrWhiteSpace(token))
            {
                MessageHelper.Warning("Lütfen sıfırlama güvenlik token'ını giriniz.");
                txtToken.Focus();
                return;
            }

            var result = _resetService.ResetPasswordWithToken(token, newPass, newPassConfirm);

            if (!result.Success)
            {
                MessageHelper.Warning(result.Message);
                return;
            }

            MessageHelper.Info("Parolanız başarıyla sıfırlandı. Yeni parolanızla giriş yapabilirsiniz.");
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }
    }
}
