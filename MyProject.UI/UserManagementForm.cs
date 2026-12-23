using System;
using System.Collections.Generic;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.Helpers;

namespace MyProject.UI
{
    public partial class UserManagementForm : Form
    {
        private readonly UserService _userService;

        public UserManagementForm()
        {
            InitializeComponent();
            ApplyTexts();
            _userService = new UserService();
            LoadUsers();
            UiTheme.ApplyColorsOnly(this);
        }

        /// <summary>Test/önizleme: verilen listeyi gösterir, veritabanına gitmez (ThemeUiSandbox iki temada ekran görüntüsü alır).</summary>
        internal UserManagementForm(List<User> users)
        {
            InitializeComponent();
            ApplyTexts();
            BindUsers(users);
            UiTheme.ApplyColorsOnly(this);
        }

        private void LoadUsers()
        {
            try
            {
                BindUsers(_userService.GetAllUsers());
            }
            catch (Exception ex)
            {
                MessageHelper.Error(UiText.F("users.loadFailed", ex.Message));
            }
        }

        private void BindUsers(List<User> users)
        {
            dgvUsers.DataSource = null;
            dgvUsers.DataSource = users;

            // Gizlenecek kolonlar
            if (dgvUsers.Columns["PasswordHash"] != null) dgvUsers.Columns["PasswordHash"].Visible = false;
            if (dgvUsers.Columns["PasswordSalt"] != null) dgvUsers.Columns["PasswordSalt"].Visible = false;
            if (dgvUsers.Columns["PasswordIterations"] != null) dgvUsers.Columns["PasswordIterations"].Visible = false;
            if (dgvUsers.Columns["CreatedBy"] != null) dgvUsers.Columns["CreatedBy"].Visible = false;

            // Başlıklar
            if (dgvUsers.Columns["UserId"] != null) dgvUsers.Columns["UserId"].HeaderText = "ID";
            if (dgvUsers.Columns["Email"] != null) dgvUsers.Columns["Email"].HeaderText = UiText.T("users.colEmail");
            if (dgvUsers.Columns["FullName"] != null) dgvUsers.Columns["FullName"].HeaderText = UiText.T("users.colFullName");
            if (dgvUsers.Columns["BirthDate"] != null) dgvUsers.Columns["BirthDate"].HeaderText = UiText.T("users.colBirthDate");
            if (dgvUsers.Columns["RoleName"] != null) dgvUsers.Columns["RoleName"].HeaderText = UiText.T("users.colRole");
            if (dgvUsers.Columns["IsActive"] != null) dgvUsers.Columns["IsActive"].HeaderText = UiText.T("users.colActive");
            if (dgvUsers.Columns["MustChangePassword"] != null) dgvUsers.Columns["MustChangePassword"].HeaderText = UiText.T("users.colFirstLogin");
            if (dgvUsers.Columns["CreatedAt"] != null) dgvUsers.Columns["CreatedAt"].HeaderText = UiText.T("users.colCreatedAt");
        }

        private User GetSelectedUser()
        {
            if (dgvUsers.SelectedRows.Count == 0)
            {
                MessageHelper.Warning(UiText.T("users.pickOne"));
                return null;
            }

            return dgvUsers.SelectedRows[0].DataBoundItem as User;
        }

        private void btnAddUser_Click(object sender, EventArgs e)
        {
            using (var createForm = new CreateUserForm())
            {
                if (createForm.ShowDialog(this) == DialogResult.OK)
                {
                    LoadUsers();
                }
            }
        }

        private void btnToggleActive_Click(object sender, EventArgs e)
        {
            var user = GetSelectedUser();
            if (user == null) return;

            bool newStatus = !user.IsActive;
            string question = newStatus ? UiText.F("users.confirmActivate", user.FullName, user.Email) : UiText.F("users.confirmDeactivate", user.FullName, user.Email);

            if (MessageHelper.Confirm(question))
            {
                var result = _userService.SetUserActive(user.UserId, newStatus);
                if (result.Success)
                {
                    MessageHelper.Info(result.Message);
                    LoadUsers();
                }
                else
                {
                    MessageHelper.Warning(result.Message);
                }
            }
        }

        private void btnChangeRole_Click(object sender, EventArgs e)
        {
            var user = GetSelectedUser();
            if (user == null) return;

            int newRoleId = user.RoleId == 1 ? 2 : 1;
            string newRoleName = newRoleId == 1 ? "Admin" : "User";

            if (MessageHelper.Confirm(UiText.F("users.confirmRole", user.FullName, newRoleName)))
            {
                var result = _userService.UpdateUserRole(user.UserId, newRoleId);
                if (result.Success)
                {
                    MessageHelper.Info(result.Message);
                    LoadUsers();
                }
                else
                {
                    MessageHelper.Warning(result.Message);
                }
            }
        }

        private void btnRefresh_Click(object sender, EventArgs e)
        {
            LoadUsers();
        }

        private void btnClose_Click(object sender, EventArgs e)
        {
            this.Close();
        }

        // Tasarımcıdaki metinler arayüz dilinde yeniden yazılır (Türkçesi birebir aynı)
        private void ApplyTexts()
        {
            Text = UiText.T("users.title");
            btnAddUser.Text = UiText.T("users.add");
            btnToggleActive.Text = UiText.T("users.toggleActive");
            btnChangeRole.Text = UiText.T("users.changeRole");
            btnRefresh.Text = UiText.T("users.refresh");
            btnClose.Text = UiText.T("users.close");
        }
    }
}
