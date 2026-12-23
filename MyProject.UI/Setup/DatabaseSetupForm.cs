using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.UI.Controls;

namespace MyProject.UI.Setup
{
    /// <summary>
    /// G108: açılışta SQL sunucusu ya da veritabanı hazır değilse görünen tek pencere. Ne eksik olduğunu söyler ve
    /// "Kur" / "Yeniden dene" / "Kapat" sunar. İş mantığı yok: DatabaseSetupService'in sonucunu çizer.
    /// </summary>
    internal sealed class DatabaseSetupForm : Form
    {
        private const int ContentWidth = UiTheme.SidePanelWidth * 3 / 2;

        private readonly DatabaseSetupService _service;
        private Task<DatabaseStatus> _search;
        private bool _installing;

        private readonly Label _heading = new Label { AutoSize = true, Font = UiTheme.HeaderFont, Margin = new Padding(0, 0, 0, UiTheme.Space2) };
        private readonly Label _body = MakeText(UiTheme.BodyFont);
        private readonly Label _detail = MakeText(UiTheme.CaptionFont);
        private readonly RoundProgressBar _progress = new RoundProgressBar { Width = ContentWidth, Indeterminate = true, Margin = new Padding(0, 0, 0, UiTheme.Space4) };
        private readonly RoundButton _install = new RoundButton { Text = UiText.T("dbsetup.install"), Kind = ButtonKind.Primary, AutoSize = true };
        private readonly RoundButton _retry = new RoundButton { Text = UiText.T("dbsetup.retry"), AutoSize = true };
        private readonly RoundButton _other = new RoundButton { Text = UiText.T("dbsetup.searchOther"), Width = UiTheme.SidePanelWidth / 2 };
        private readonly RoundButton _close = new RoundButton { Text = UiText.T("dbsetup.close"), AutoSize = true };

        /// <summary>Son bilinen durum; pencere OK ile kapandıysa Ready.</summary>
        public DatabaseStatus Status { get; private set; }

        /// <param name="search">Açılışta başlatılmış arama; pencere sonucunu bekler (yeniden aramaz).</param>
        public DatabaseSetupForm(DatabaseSetupService service, Task<DatabaseStatus> search)
        {
            _service = service;
            _search = search;

            Text = UiText.T("dbsetup.title");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(UiTheme.Space5);

            var buttons = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty
            };
            buttons.Controls.AddRange(new Control[] { _install, _retry, _other, _close });

            var layout = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Dock = DockStyle.Fill };
            layout.Controls.Add(_heading);
            layout.Controls.Add(_body);
            layout.Controls.Add(_detail);
            layout.Controls.Add(_progress);
            layout.Controls.Add(buttons);
            Controls.Add(layout);

            _retry.Click += async (s, e) => await SearchAsync(Task.Run(() => _service.Find(StartupDatabase.Load())));
            _other.Click += async (s, e) => await SearchAsync(Task.Run(() => _service.Find()));   // hatırlanan sunucu olmadan
            _install.Click += async (s, e) => await InstallAsync();
            _close.Click += (s, e) => Close();
            CancelButton = _close;
            Shown += async (s, e) => await SearchAsync(_search);

            UiTheme.Apply(this);
            ShowBusy(UiText.T("dbsetup.searching"), UiText.T("dbsetup.searchingNote"));
        }

        private static Label MakeText(System.Drawing.Font font)
        {
            return new Label { AutoSize = true, Font = font, MaximumSize = new System.Drawing.Size(ContentWidth, 0), MinimumSize = new System.Drawing.Size(ContentWidth, 0), Margin = new Padding(0, 0, 0, UiTheme.Space4), UseMnemonic = false };
        }

        private async Task SearchAsync(Task<DatabaseStatus> search)
        {
            ShowBusy(UiText.T("dbsetup.searching"), UiText.T("dbsetup.searchingNote"));
            DatabaseStatus status = await search;
            if (IsDisposed) return;
            ShowStatus(status);
        }

        private async Task InstallAsync()
        {
            _installing = true;
            ShowBusy(UiText.T("dbsetup.installing"), UiText.F("dbsetup.installingNote", Status.DatabaseName, Status.Server));
            var result = await Task.Run(() => _service.Install(Status));
            _installing = false;
            if (IsDisposed) return;
            if (result.Success) { ShowStatus(result.Data); return; }
            ShowStatus(Status);   // düğmeler geri gelsin
            SetDetail(KnownText.Localize(result.Message), true);
        }

        private void ShowBusy(string heading, string body)
        {
            _heading.Text = heading;
            _body.Text = body;
            SetDetail(null, false);
            _progress.Visible = true;
            _install.Visible = _retry.Visible = _other.Visible = false;
            _close.Enabled = !_installing;
        }

        private void ShowStatus(DatabaseStatus status)
        {
            Status = status;
            if (status.State == DatabaseState.Ready) { DialogResult = DialogResult.OK; return; }

            bool canInstall = status.State == DatabaseState.DatabaseMissing || status.State == DatabaseState.TablesMissing;
            _progress.Visible = false;
            _install.Visible = canInstall;
            _retry.Visible = true;
            _retry.Kind = canInstall ? ButtonKind.Secondary : ButtonKind.Primary;
            _other.Visible = status.WasRemembered && status.State == DatabaseState.ServerUnreachable;
            _close.Enabled = true;
            AcceptButton = canInstall ? _install : _retry;
            SetDetail(canInstall ? null : status.Detail, false);

            switch (status.State)
            {
                case DatabaseState.DatabaseMissing:
                    _heading.Text = UiText.T("dbsetup.missingHeading");
                    _body.Text = UiText.F("dbsetup.missingBody", status.DatabaseName, status.Server);
                    break;
                case DatabaseState.TablesMissing:
                    _heading.Text = UiText.T("dbsetup.tablesHeading");
                    _body.Text = UiText.F("dbsetup.tablesBody", status.DatabaseName, status.Server, string.Join(", ", status.Missing));
                    break;
                case DatabaseState.AccessDenied:
                    _heading.Text = UiText.T("dbsetup.deniedHeading");
                    _body.Text = UiText.F("dbsetup.deniedBody", status.Server, status.DatabaseName, Environment.UserDomainName + "\\" + Environment.UserName);
                    break;
                default:
                    if (status.WasRemembered)
                    {
                        _heading.Text = UiText.T("dbsetup.downHeading");
                        _body.Text = UiText.F("dbsetup.downBody", status.Server);
                    }
                    else
                    {
                        _heading.Text = UiText.T("dbsetup.noServerHeading");
                        _body.Text = UiText.F("dbsetup.noServerBody", string.Join(", ", status.Tried.ToArray()));
                        SetDetail(null, false);   // sunucunun ham hata metni burada yalnız kafa karıştırır
                    }
                    break;
            }
        }

        private void SetDetail(string text, bool error)
        {
            _detail.Text = text ?? string.Empty;
            _detail.Visible = !string.IsNullOrEmpty(text);
            _detail.ForeColor = error ? UiTheme.Danger : UiTheme.MutedText;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_installing && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;   // yarıda bırakma
            base.OnFormClosing(e);
        }
    }
}
