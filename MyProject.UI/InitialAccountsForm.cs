using System;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.UI.Controls;

namespace MyProject.UI
{
    /// <summary>
    /// İlk kurulumda oluşturulan Admin ve User hesaplarının geçici parolalarını BİR KEZ gösterir (yönerge §3.1, §4.5).
    /// Parolalar yalnız bu pencerenin belleğinde durur; kapanınca bırakılır. İş mantığı yok: SetupService sonucunu çizer.
    /// </summary>
    public sealed class InitialAccountsForm : Form
    {
        private readonly string _copyText;

        public InitialAccountsForm(InitialAccountsInfo info)
        {
            Text = UiText.T("initial.title");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(UiTheme.Space5);

            var layout = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Dock = DockStyle.Fill
            };

            var title = new Label { Text = UiText.T("initial.heading"), AutoSize = true, Font = UiTheme.HeaderFont, Margin = new Padding(0, 0, 0, UiTheme.Space2) };
            layout.Controls.Add(title);

            var note = new Label
            {
                Text = UiText.T("initial.note"),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, UiTheme.Space4),
                Tag = "muted"
            };
            layout.Controls.Add(note);

            _copyText = AddAccount(layout, UiText.T("initial.admin"), info.AdminEmail, info.AdminPassword);
            if (!string.IsNullOrEmpty(info.UserEmail))
                _copyText += Environment.NewLine + AddAccount(layout, UiText.T("initial.user"), info.UserEmail, info.UserPassword);

            var buttons = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, UiTheme.Space3, 0, 0)
            };
            var ok = new RoundButton { Text = UiText.T("initial.ok"), Kind = ButtonKind.Primary, DialogResult = DialogResult.OK, AutoSize = true };
            var copy = new RoundButton { Text = UiText.T("initial.copy"), Kind = ButtonKind.Secondary, AutoSize = true };
            copy.Click += (s, e) =>
            {
                try { Clipboard.SetText(_copyText); copy.Text = UiText.T("initial.copied"); }
                catch (Exception ex) { copy.Text = UiText.T("initial.copyFailed"); Console.Error.WriteLine(ex.Message); }
            };
            buttons.Controls.Add(ok);
            buttons.Controls.Add(copy);
            layout.Controls.Add(buttons);

            Controls.Add(layout);
            AcceptButton = ok;
            UiTheme.Apply(this);
            // Soluk not rengi (Apply sonrası: metin rolü)
            note.ForeColor = UiTheme.MutedText;
        }

        private static string AddAccount(TableLayoutPanel layout, string role, string email, string password)
        {
            var head = new Label { Text = role, AutoSize = true, Font = UiTheme.BoldFont, Margin = new Padding(0, 0, 0, UiTheme.SmallGap) };
            var mail = new Label { Text = UiText.F("initial.email", email), AutoSize = true, Margin = new Padding(0, 0, 0, UiTheme.SmallGap) };
            var pass = new Label { Text = UiText.F("initial.tempPassword", password), AutoSize = true, Font = UiTheme.MonoFont, Margin = new Padding(0, 0, 0, UiTheme.Space4) };
            layout.Controls.Add(head);
            layout.Controls.Add(mail);
            layout.Controls.Add(pass);
            return role + Environment.NewLine + UiText.F("initial.email", email) + Environment.NewLine + UiText.F("initial.tempPassword", password) + Environment.NewLine;
        }
    }
}
