using System;
using System.Windows.Forms;
using MyProject.Helpers;

namespace MyProject.UI
{
    public partial class UserMainForm : Form
    {
        public UserMainForm()
        {
            InitializeComponent();
            ApplyTexts();
            lblWelcome.Text = UiText.F("oldMenu.welcome", CurrentSession.FullName);
            lblEmail.Text = UiText.F("oldMenu.email", CurrentSession.Email);
            lblRole.Text = UiText.F("oldMenu.role", CurrentSession.RoleName);
            MainMenuExtras.AddButton(this, UiText.T("menu.presets"), (s, e) => new MyProject.UI.Presets.PresetManagerForm().Show());
            MainMenuExtras.AddButton(this, UiText.T("menu.effects"), (s, e) => new MyProject.UI.Effects.EffectManagerForm().Show());
            MainMenuExtras.AddButton(this, UiText.T("menu.editor"),(s, e) => new MyProject.UI.Editor.EditorForm().Show());
            MainMenuExtras.AddButton(this, UiTerms.MyCombos, (s, e) => new MyProject.UI.Packs.PackManagerForm().Show());
            MainMenuExtras.AddThemeToggle(this);
            UiTheme.ApplyColorsOnly(this);   // koyu/açık tema: yalnız renkler, yerleşim tasarımcıdaki gibi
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
            Text = UiText.T("oldMenu.userTitle");
            grpInfo.Text = UiText.T("oldMenu.userInfo");
            btnChangePassword.Text = UiText.T("oldMenu.changePassword");
            btnLogout.Text = UiText.T("oldMenu.logout");
        }
    }
}
