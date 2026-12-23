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
            ApplyTexts();
            lblWelcome.Text = UiText.F("oldMenu.welcome", CurrentSession.FullName);
            lblEmail.Text = UiText.F("oldMenu.emailRole", CurrentSession.Email, CurrentSession.RoleName);
            MainMenuExtras.AddButton(this, UiText.T("menu.presets"), (s, e) => new MyProject.UI.Presets.PresetManagerForm().Show());
            MainMenuExtras.AddButton(this, UiText.T("menu.effects"), (s, e) => new MyProject.UI.Effects.EffectManagerForm().Show());
            MainMenuExtras.AddButton(this, UiText.T("menu.editor"),(s, e) => new MyProject.UI.Editor.EditorForm().Show());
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
            if (MessageHelper.Confirm(UiText.T("oldMenu.confirmLogout")))
            {
                this.Close();
            }
        }

        // Tasarımcıdaki metinler arayüz dilinde yeniden yazılır (Türkçesi birebir aynı)
        private void ApplyTexts()
        {
            Text = UiText.T("oldMenu.adminTitle");
            grpAdmin.Text = UiText.T("oldMenu.adminInfo");
            btnUserManagement.Text = UiText.T("oldMenu.userManagement");
            btnAuditLogs.Text = UiText.T("oldMenu.auditLogs");
            btnChangePassword.Text = UiText.T("oldMenu.changePassword");
            btnLogout.Text = UiText.T("oldMenu.logout");
        }
    }
}
