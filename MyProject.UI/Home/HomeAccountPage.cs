using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Helpers;
using MyProject.UI.Controls;

namespace MyProject.UI.Home
{
    /// <summary>Hesabım sayfası: kim olduğun (ad, e-posta, yetki), parola değiştirme ve çıkış. Eylemleri ana ekran yapar; sayfa yalnız olay verir.</summary>
    public class HomeAccountPage : UserControl
    {
        private readonly Label _title = new Label { AutoSize = true, Font = UiTheme.PageTitleFont };
        private readonly HomeCard _card = new HomeCard();
        private readonly HomeBadge _avatar = new HomeBadge();
        private readonly Label _name = new Label { AutoSize = false, AutoEllipsis = true, Font = UiTheme.TitleFont, UseMnemonic = false };
        private readonly Label _email = new Label { AutoSize = false, AutoEllipsis = true, UseMnemonic = false };
        private readonly Label _role = new Label { AutoSize = false, AutoEllipsis = true };

        public RoundButton PasswordButton { get; private set; }
        public RoundButton LogoutButton { get; private set; }
        public string NameText { get { return _name.Text; } }
        public string EmailText { get { return _email.Text; } }
        public string RoleText { get { return _role.Text; } }

        public HomeAccountPage()
        {
            Dock = DockStyle.Fill;
            _title.Text = UiText.T("home.account");
            _name.Text = CurrentSession.FullName;
            _email.Text = CurrentSession.Email;
            _role.Text = UiText.F("home.role", CurrentSession.IsAdmin ? UiText.T("home.roleAdmin") : UiText.T("home.roleUser"));
            _email.ForeColor = UiTheme.MutedText;
            _role.ForeColor = UiTheme.MutedText;
            _avatar.Text = string.Concat(CurrentSession.FullName.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Where((part, i) => i == 0 || i == CurrentSession.FullName.Count(ch => ch == ' ')).Select(part => part.Substring(0, 1).ToUpper(UiText.Culture)));
            PasswordButton = new RoundButton { Text = UiText.T("home.changePassword"), AccessibleName = UiText.T("home.changePassword"), TabIndex = 0 };
            LogoutButton = new RoundButton { Text = UiText.T("home.logout"), AccessibleName = UiText.T("home.logout"), TabIndex = 1 };
            _card.Controls.AddRange(new Control[] { _avatar, _name, _email, _role, PasswordButton, LogoutButton });
            Controls.AddRange(new Control[] { _title, _card });
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (LogoutButton == null) return;
            int pad = UiTheme.HomePagePadding, w = Math.Min(UiTheme.HomeFormWidth, ClientSize.Width - 2 * pad), inner = UiTheme.Space5;
            _title.Location = new Point(pad - UiTheme.LabelInset, UiTheme.Space5);
            _avatar.Location = new Point(inner, inner);
            int x = _avatar.Right + UiTheme.Space4, tw = w - x - inner, nameH = UiTheme.TitleFont.Height, line = UiTheme.CardTextLineHeight;
            _name.SetBounds(x - UiTheme.LabelInset + 1, inner, tw, nameH);
            _email.SetBounds(x, _name.Bottom, tw, line);
            _role.SetBounds(x, _email.Bottom, tw, line);
            int y = Math.Max(_avatar.Bottom, _role.Bottom) + UiTheme.Space5;
            Place(PasswordButton, inner, y);
            Place(LogoutButton, PasswordButton.Right + UiTheme.Space2, y);
            _card.SetBounds(pad, UiTheme.Space5 + UiTheme.HomeActionHeight + UiTheme.Space3, w, PasswordButton.Bottom + inner);
        }

        private static void Place(RoundButton b, int x, int y)
        {
            int need = TextRenderer.MeasureText(b.Text, b.Font).Width + 2 * UiTheme.Space5;
            b.SetBounds(x, y, Math.Max(UiTheme.LabelWidth, need), UiTheme.HomeActionHeight);
        }
    }
}
