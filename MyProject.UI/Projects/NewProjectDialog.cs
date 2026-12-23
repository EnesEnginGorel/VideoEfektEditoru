using System;
using System.Drawing;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.UI.Controls;
using MyProject.UI.Settings;

namespace MyProject.UI.Projects
{
    /// <summary>"Yeni proje" penceresinden çıkan seçim.</summary>
    public sealed class NewProjectChoice
    {
        public string Name;
        public string Directory;
        public int CanvasIndex;
    }

    /// <summary>
    /// Küçük "Yeni proje" penceresi: ad (hazır dolu), kayıt klasörü ("Değiştir…"), tuval sekmeleri. "Oluştur" tek birincil düğme (Enter),
    /// "Vazgeç" Esc. Doğrulama pencerede yapılmaz: <see cref="Validator"/> (varsayılan ProjectService.ValidateNewProject) çağrılır;
    /// geçersizse pencere kapanmaz, satır içi Türkçe hata görünür.
    /// </summary>
    public class NewProjectDialog : Form
    {
        private readonly RoundInputBox _name = new RoundInputBox { AccessibleName = UiText.T("projects.name"), MaxLength = 200 };
        private readonly RoundInputBox _dir = new RoundInputBox { AccessibleName = UiText.T("projects.saveFolder"), ReadOnly = true };
        private readonly RoundButton _change = new RoundButton { Text = UiText.T("projects.changeFolder"), Kind = ButtonKind.Secondary };
        private readonly SegmentedTabs _canvas = new SegmentedTabs { AccessibleName = UiText.T("projects.canvas") };
        private readonly Label _error = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
        private readonly RoundButton _create = new RoundButton { Text = UiText.T("projects.create"), Kind = ButtonKind.Primary };
        private readonly RoundButton _cancel = new RoundButton { Text = UiText.T("common.cancel"), Kind = ButtonKind.Secondary };

        /// <summary>(ad, klasör) → sonuç. Testte sahte verilir.</summary>
        public Func<string, string, Result> Validator { get; set; }
        /// <summary>"Değiştir…" klasör seçici: başlangıç klasörü → seçilen ya da null. Testte sahte verilir.</summary>
        public Func<string, string> PickFolder { get; set; }

        public NewProjectDialog(string defaultName, string defaultDirectory, Func<string, string, Result> validator)
        {
            Validator = validator;
            PickFolder = DefaultPick;
            Text = UiText.T("projects.newProject");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Padding = new Padding(UiTheme.Space4);
            UiTheme.Apply(this);

            _name.Text = defaultName ?? string.Empty;
            _dir.Text = defaultDirectory ?? string.Empty;
            foreach (string l in ProjectCreator.CanvasLabels) _canvas.Items.Add(l);
            _canvas.SelectedIndex = 0;

            int row = UiTheme.ControlHeight;
            int tabsHeight = row + 2 * (UiTheme.FocusRingWidth + UiTheme.FocusRingGap);
            ClientSize = new Size(UiTheme.SidePanelWidth * 2, Padding.Vertical + row * 7 + tabsHeight + UiTheme.Space2 * 2);

            _change.Width = UiTheme.ButtonWidth;
            _create.Width = UiTheme.ButtonWidth;
            _cancel.Width = UiTheme.ButtonWidth;
            _create.Dock = DockStyle.Right;
            _cancel.Dock = DockStyle.Right;
            var bar = new Panel { Dock = DockStyle.Bottom, Height = row };
            bar.Controls.Add(_create);
            bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
            bar.Controls.Add(_cancel);

            var dirRow = new Panel { Dock = DockStyle.Top, Height = row };
            _change.Dock = DockStyle.Right;
            _dir.Dock = DockStyle.Fill;
            dirRow.Controls.Add(_dir);
            dirRow.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
            dirRow.Controls.Add(_change);

            _error.Dock = DockStyle.Fill;
            _canvas.Dock = DockStyle.Top;
            _canvas.Height = tabsHeight;
            _name.Dock = DockStyle.Top;

            // Dock sırası: önce eklenen en alta/ortaya, sonra eklenenler üste yerleşir → aşağıdan yukarıya ekle
            Controls.Add(_error);
            Controls.Add(bar);
            Controls.Add(_canvas);
            Controls.Add(Caption(UiText.T("projects.canvasCaption")));
            Controls.Add(dirRow);
            Controls.Add(Caption(UiText.T("projects.saveLocation")));
            Controls.Add(_name);
            Controls.Add(Caption(UiText.T("projects.name")));

            _create.Click += (s, e) => TryCreate();
            _cancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
            _change.Click += (s, e) => ChangeDirectory();
            AcceptButton = _create;
            CancelButton = _cancel;
            UiTheme.Apply(this);
            _error.ForeColor = UiTheme.Danger;
            Shown += (s, e) => _name.Focus();
        }

        private static Label Caption(string text)
        {
            return new Label { Text = text, Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.BottomLeft };
        }

        public string ProjectName { get { return _name.Text; } set { _name.Text = value; } }
        public string Directory { get { return _dir.Text; } }
        public int CanvasIndex { get { return _canvas.SelectedIndex; } set { _canvas.SelectedIndex = value; } }
        public string ErrorText { get { return _error.Text; } }
        public RoundButton CreateButton { get { return _create; } }
        public RoundButton CancelButtonControl { get { return _cancel; } }
        public RoundButton ChangeButton { get { return _change; } }
        public RoundInputBox NameBox { get { return _name; } }
        public SegmentedTabs CanvasTabs { get { return _canvas; } }

        /// <summary>Doğrular; geçerliyse pencereyi kapatır (OK), değilse satır içi hata gösterir ve açık kalır. Dönüş: geçerli mi.</summary>
        public bool TryCreate()
        {
            Result r = Validator(_name.Text, _dir.Text);
            if (!r.Success)
            {
                _error.Text = r.Message;
                return false;
            }
            _error.Text = string.Empty;
            DialogResult = DialogResult.OK;
            return true;
        }

        private void ChangeDirectory()
        {
            string picked = PickFolder(_dir.Text);
            if (!string.IsNullOrEmpty(picked)) { _dir.Text = picked; _error.Text = string.Empty; }
        }

        private string DefaultPick(string start)
        {
            using (var dlg = new FolderBrowserDialog { Description = UiText.T("projects.pickFolder"), SelectedPath = start ?? string.Empty })
                return dlg.ShowDialog(this) == DialogResult.OK ? dlg.SelectedPath : null;
        }

        public NewProjectChoice Choice
        {
            get { return new NewProjectChoice { Name = _name.Text.Trim(), Directory = _dir.Text.Trim(), CanvasIndex = _canvas.SelectedIndex }; }
        }

        /// <summary>Pencereyi açar; Oluştur → seçim (klasör hatırlanır), Vazgeç/Esc → null.</summary>
        public static NewProjectChoice Ask(IWin32Window owner, ProjectService service, int canvasIndex = 0)
        {
            using (var dlg = new NewProjectDialog(service.SuggestFreeName(ProjectCreator.AutoName(DateTime.Now)), ProjectCreator.DefaultDirectory(), service.ValidateNewProject))
            {
                dlg.CanvasIndex = canvasIndex;   // ana ekranda seçilen oran hazır gelir
                if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
                if (string.IsNullOrEmpty(ProjectCreator.DirectoryOverride)) UserSettings.SaveLastProjectDirectory(dlg.Choice.Directory);
                return dlg.Choice;
            }
        }
    }
}
