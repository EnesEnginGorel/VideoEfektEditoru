using System;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Helpers;

namespace MyProject.UI
{
    public partial class RegisterForm : Form
    {
        private readonly UserService _userService;

        /// <summary>Başarılı kayıttan sonra kaydolan (normalize edilmiş) e-posta; LoginForm okur.</summary>
        public string RegisteredEmail { get; private set; }

        public RegisterForm()
        {
            InitializeComponent();
            ApplyTexts();
            _userService = new UserService();
            UiTheme.ApplyColorsOnly(this);
        }

        private void chkShowPassword_CheckedChanged(object sender, EventArgs e)
        {
            char c = chkShowPassword.Checked ? '\0' : '*';
            txtPassword.PasswordChar = c;
            txtPasswordConfirm.PasswordChar = c;
        }

        // "Belirtmek istemiyorum" işaretliyse tarih seçici kapanır ve doğum tarihi NULL gider
        private void chkNoBirthDate_CheckedChanged(object sender, EventArgs e)
        {
            dtpBirthDate.Enabled = !chkNoBirthDate.Checked;
        }

        private void btnSave_Click(object sender, EventArgs e)
        {
            DateTime? birthDate = chkNoBirthDate.Checked ? (DateTime?)null : dtpBirthDate.Value.Date;

            btnSave.Enabled = false;
            try
            {
                var result = _userService.Register(
                    txtEmail.Text,
                    txtFirstName.Text,
                    txtLastName.Text,
                    birthDate,
                    txtPassword.Text,
                    txtPasswordConfirm.Text);

                if (!result.Success)
                {
                    MessageHelper.Warning(result.Message);
                    btnSave.Enabled = true;
                    return;
                }

                RegisteredEmail = txtEmail.Text.Trim().ToLowerInvariant();
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            catch (Exception ex)
            {
                MessageHelper.Error(UiText.F("account.error", ex.Message));
                btnSave.Enabled = true;
            }
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }

        // Tasarımcıdaki metinler arayüz dilinde yeniden yazılır (Türkçesi birebir aynı)
        private void ApplyTexts()
        {
            Text = UiText.T("register.title");
            lblFirstName.Text = UiText.T("account.firstName");
            lblLastName.Text = UiText.T("account.lastName");
            lblEmail.Text = UiText.T("account.email");
            lblBirthDate.Text = UiText.T("account.birthDate");
            chkNoBirthDate.Text = UiText.T("account.noBirthDate");
            lblPassword.Text = UiText.T("account.password");
            lblPasswordConfirm.Text = UiText.T("account.passwordAgain");
            chkShowPassword.Text = UiText.T("account.showPassword");
            btnSave.Text = UiText.T("account.save");
            btnCancel.Text = UiText.T("account.cancel");
        }
    }
}
