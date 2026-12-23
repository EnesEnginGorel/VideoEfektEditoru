using System;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Helpers;

namespace MyProject.UI
{
    public partial class ForgotPasswordForm : Form
    {
        private readonly PasswordResetService _resetService;
        private string _lastGeneratedToken = string.Empty;

        public ForgotPasswordForm(string initialEmail = "")
        {
            InitializeComponent();
            ApplyTexts();
            _resetService = new PasswordResetService();

            if (!string.IsNullOrWhiteSpace(initialEmail))
            {
                txtEmail.Text = initialEmail;
            }

            UiTheme.ApplyColorsOnly(this);
        }

        private async void btnSend_Click(object sender, EventArgs e)
        {
            string email = txtEmail.Text.Trim();

            if (string.IsNullOrWhiteSpace(email) || !EmailValidator.IsValid(email))
            {
                MessageHelper.Warning(UiText.T("forgot.invalidEmail"));
                txtEmail.Focus();
                return;
            }

            btnSend.Enabled = false;

            try
            {
                var result = await _resetService.RequestPasswordResetAsync(email);

                _lastGeneratedToken = result.Data;

                MessageHelper.Info(result.Message);

                // Eğitim ve laboratuvar ortamında hocaya tokenı gösterebilmek için:
                if (!string.IsNullOrEmpty(_lastGeneratedToken))
                {
                    MessageBox.Show(
                        UiText.F("forgot.demoBody", _lastGeneratedToken, EmailService.LogFolder),
                        UiText.T("forgot.demoTitle"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );
                }

                btnSend.Enabled = true;
            }
            catch (Exception ex)
            {
                MessageHelper.Error(UiText.F("account.error", ex.Message));
                btnSend.Enabled = true;
            }
        }

        private void btnOpenReset_Click(object sender, EventArgs e)
        {
            using (var resetForm = new ResetPasswordForm(_lastGeneratedToken))
            {
                if (resetForm.ShowDialog(this) == DialogResult.OK)
                {
                    this.Close();
                }
            }
        }

        // Tasarımcıdaki metinler arayüz dilinde yeniden yazılır (Türkçesi birebir aynı)
        private void ApplyTexts()
        {
            Text = UiText.T("forgot.title");
            lblEmail.Text = UiText.T("forgot.email");
            btnSend.Text = UiText.T("forgot.send");
            btnOpenReset.Text = UiText.T("forgot.openReset");
        }
    }
}
