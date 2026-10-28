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
            _userService = new UserService();
            LoadUsers();
            UiTheme.ApplyColorsOnly(this);
        }

        /// <summary>Test/önizleme: verilen listeyi gösterir, veritabanına gitmez (ThemeUiSandbox iki temada ekran görüntüsü alır).</summary>
        internal UserManagementForm(List<User> users)
        {
            InitializeComponent();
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
                MessageHelper.Error("Kullanıcılar yüklenirken hata oluştu: " + ex.Message);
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
            if (dgvUsers.Columns["Email"] != null) dgvUsers.Columns["Email"].HeaderText = "E-Posta";
            if (dgvUsers.Columns["FullName"] != null) dgvUsers.Columns["FullName"].HeaderText = "Ad Soyad";
            if (dgvUsers.Columns["BirthDate"] != null) dgvUsers.Columns["BirthDate"].HeaderText = "Doğum Tarihi";
            if (dgvUsers.Columns["RoleName"] != null) dgvUsers.Columns["RoleName"].HeaderText = "Rol";
            if (dgvUsers.Columns["IsActive"] != null) dgvUsers.Columns["IsActive"].HeaderText = "Aktif Mi?";
            if (dgvUsers.Columns["MustChangePassword"] != null) dgvUsers.Columns["MustChangePassword"].HeaderText = "İlk Giriş?";
            if (dgvUsers.Columns["CreatedAt"] != null) dgvUsers.Columns["CreatedAt"].HeaderText = "Kayıt Tarihi";
        }

        private User GetSelectedUser()
        {
            if (dgvUsers.SelectedRows.Count == 0)
            {
                MessageHelper.Warning("Lütfen tablodan bir kullanıcı seçiniz.");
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
            string statusStr = newStatus ? "aktif" : "pasif";

            if (MessageHelper.Confirm($"'{user.FullName}' ({user.Email}) kullanıcısını {statusStr} yapmak istediğinize emin misiniz?"))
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

            if (MessageHelper.Confirm($"'{user.FullName}' kullanıcısının rolünü '{newRoleName}' olarak değiştirmek istiyor musunuz?"))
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
    }
}
