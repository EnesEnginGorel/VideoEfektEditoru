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
            lblWelcome.Text = $"Hoş Geldiniz, {CurrentSession.FullName}";
            lblEmail.Text = $"E-Posta: {CurrentSession.Email}";
            lblRole.Text = $"Yetki: {CurrentSession.RoleName}";
            MainMenuExtras.AddButton(this, "Presetlerim", (s, e) => new MyProject.UI.Presets.PresetManagerForm().Show());
            MainMenuExtras.AddButton(this, "Efektlerim", (s, e) => new MyProject.UI.Effects.EffectManagerForm().Show());
            MainMenuExtras.AddButton(this, "Video Editörü",(s, e) => new MyProject.UI.Editor.EditorForm().Show());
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
            if (MessageHelper.Confirm("Oturumu kapatmak istediğinize emin misiniz?"))
            {
                this.Close();
            }
        }
    }
}
