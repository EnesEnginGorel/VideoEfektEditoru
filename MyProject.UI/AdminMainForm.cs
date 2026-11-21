using System;
using System.Windows.Forms;
using MyProject.Helpers;

namespace MyProject.UI
{
    public partial class AdminMainForm : Form
    {
        public AdminMainForm()
        {
            InitializeComponent();
            lblWelcome.Text = $"Hoş Geldiniz, {CurrentSession.FullName}";
            lblEmail.Text = $"E-Posta: {CurrentSession.Email} (Rol: {CurrentSession.RoleName})";
            MainMenuExtras.AddButton(this, "Presetlerim", (s, e) => new MyProject.UI.Presets.PresetManagerForm().Show());
            MainMenuExtras.AddButton(this, "Efektlerim", (s, e) => new MyProject.UI.Effects.EffectManagerForm().Show());
            MainMenuExtras.AddButton(this, "Video Editörü",(s, e) => new MyProject.UI.Editor.EditorForm().Show());
            MainMenuExtras.AddButton(this, UiTerms.MyCombos, (s, e) => new MyProject.UI.Packs.PackManagerForm().Show());
            MainMenuExtras.AddThemeToggle(this);
            UiTheme.ApplyColorsOnly(this);   // koyu/açık tema: yalnız renkler, yerleşim tasarımcıdaki gibi
        }

        private void btnUserManagement_Click(object sender, EventArgs e)
        {
            using (var userMgmt = new UserManagementForm())
            {
                userMgmt.ShowDialog(this);
            }
        }

        private void btnAuditLogs_Click(object sender, EventArgs e)
        {
            using (var auditForm = new AuditLogForm())
            {
                auditForm.ShowDialog(this);
            }
        }

        private void btnChangePassword_Click(object sender, EventArgs e)
        {
            if (CurrentSession.UserId.HasValue)
            {
                var dummyUser = new Entities.User
                {
                    UserId = CurrentSession.UserId.Value,
                    Email = CurrentSession.Email,
                    FirstName = CurrentSession.FirstName,
                    LastName = CurrentSession.LastName
                };

                using (var changeForm = new ChangePasswordForm(dummyUser, isFirstLogin: false))
                {
                    changeForm.ShowDialog(this);
                }
            }
        }

        private void btnLogout_Click(object sender, EventArgs e)
        {
            if (MessageHelper.Confirm("Oturumu kapatmak istediğinize emin misiniz?"))
            {
                this.Close();
            }
        }
    }
}
