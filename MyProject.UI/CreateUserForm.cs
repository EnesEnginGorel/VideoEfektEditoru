using System;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.Helpers;

namespace MyProject.UI
{
    public partial class CreateUserForm : Form
    {
        private readonly UserService _userService;

        public CreateUserForm()
        {
            InitializeComponent();
            ApplyTexts();
            _userService = new UserService();
            LoadRoles();
            UiTheme.ApplyColorsOnly(this);
        }

        private void LoadRoles()
        {
            try
            {
                var roles = _userService.GetRoles();
                cmbRole.DataSource = roles;
                cmbRole.DisplayMember = "RoleName";
                cmbRole.ValueMember = "RoleId";
                if (roles.Count > 1) cmbRole.SelectedIndex = 1; // Varsayılan "User"
            }
            catch (Exception ex)
            {
                MessageHelper.Error(UiText.F("createUser.rolesFailed", ex.Message));
            }
        }

        private async void btnSave_Click(object sender, EventArgs e)
        {
            string email = txtEmail.Text.Trim();
            string firstName = txtFirstName.Text.Trim();
            string lastName = txtLastName.Text.Trim();
            DateTime birthDate = dtpBirthDate.Value.Date;
            int roleId = cmbRole.SelectedValue != null ? Convert.ToInt32(cmbRole.SelectedValue) : 2;

            if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
            {
                MessageHelper.Warning(UiText.T("createUser.enterName"));
                return;
            }

            if (string.IsNullOrWhiteSpace(email))
            {
                MessageHelper.Warning(UiText.T("createUser.enterEmail"));
                return;
            }

            btnSave.Enabled = false;

            try
            {
                var result = await _userService.CreateUserAsync(email, firstName, lastName, birthDate, roleId);

                if (!result.Success)
                {
                    MessageHelper.Warning(result.Message);
                    btnSave.Enabled = true;
                    return;
                }

                string tempPassword = result.Data;

                MessageBox.Show(
                    UiText.F("createUser.doneBody", tempPassword),
                    UiText.T("createUser.doneTitle"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );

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
            Text = UiText.T("createUser.title");
            lblFirstName.Text = UiText.T("account.firstName");
            lblLastName.Text = UiText.T("account.lastName");
            lblBirthDate.Text = UiText.T("account.birthDate");
            lblEmail.Text = UiText.T("account.email");
            lblRole.Text = UiText.T("createUser.role");
            btnSave.Text = UiText.T("createUser.save");
            btnCancel.Text = UiText.T("account.cancel");
        }
    }
}
