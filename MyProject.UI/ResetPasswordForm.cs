using System;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.Helpers;

namespace MyProject.UI
{
    public partial class ResetPasswordForm : Form
    {
        private readonly PasswordResetService _resetService;

        public ResetPasswordForm(string initialToken = "")
        {
            InitializeComponent();
            ApplyTexts();
            _resetService = new PasswordResetService();

            if (!string.IsNullOrWhiteSpace(initialToken))
            {
                txtToken.Text = initialToken.Trim();
            }

            lblPolicy.ForeColor = UiTheme.MutedText;   // tasarımcının DarkSlateGray'i koyu temada okunmaz: soluk metin rolü
            UiTheme.ApplyColorsOnly(this);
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
                MessageHelper.Warning(UiText.T("reset.enterToken"));
                txtToken.Focus();
                return;
            }

            Result result;
            try
            {
                result = _resetService.ResetPasswordWithToken(token, newPass, newPassConfirm);
            }
            catch (Exception ex)
            {
                MessageHelper.Error(UiText.F("reset.unexpected", ex.Message));
                return;
            }

            if (!result.Success)
            {
                MessageHelper.Warning(result.Message);
                return;
            }

            MessageHelper.Info(UiText.T("reset.done"));
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }

        // Tasarımcıdaki metinler arayüz dilinde yeniden yazılır (Türkçesi birebir aynı)
        private void ApplyTexts()
        {
            Text = UiText.T("reset.title");
            lblToken.Text = UiText.T("reset.token");
            lblNewPass.Text = UiText.T("account.newPassword");
            lblNewConfirm.Text = UiText.T("account.newPasswordAgain");
            chkShowPasswords.Text = UiText.T("account.showPasswords");
            lblPolicy.Text = UiText.T("account.policy");
            btnReset.Text = UiText.T("reset.save");
            btnCancel.Text = UiText.T("account.cancel");
        }
    }
}
