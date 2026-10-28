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
                MessageHelper.Error("Roller yüklenirken hata: " + ex.Message);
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
                MessageHelper.Warning("Lütfen ad ve soyad alanlarını doldurunuz.");
                return;
            }

            if (string.IsNullOrWhiteSpace(email))
            {
                MessageHelper.Warning("Lütfen e-posta adresini giriniz.");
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
                    $"Kullanıcı başarıyla oluşturuldu!\n\nGeçici Parola: {tempPassword}\n\n(Parola kullanıcıya e-posta ile iletilmiştir. İlk girişte şifre değiştirmesi zorunludur.)",
                    "Kullanıcı Oluşturuldu",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );

                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            catch (Exception ex)
            {
                MessageHelper.Error("Hata: " + ex.Message);
                btnSave.Enabled = true;
            }
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }
    }
}
