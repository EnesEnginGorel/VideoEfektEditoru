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
                MessageHelper.Warning("Lütfen geçerli bir e-posta adresi giriniz.");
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
                        $"Öğrenci / Hoca Sunum Demosu:\n\nÜretilen 32-Byte Reset Token (15 Dk Geçerli):\n{_lastGeneratedToken}\n\n(Bu token veritabanında SHA-256 hash'i olarak saklanmaktadır ve {EmailService.LogFolder} klasörüne e-posta olarak da yazılmıştır.)",
                        "Güvenlik Tokenı Oluşturuldu",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );
                }

                btnSend.Enabled = true;
            }
            catch (Exception ex)
            {
                MessageHelper.Error("Hata: " + ex.Message);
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
    }
}
