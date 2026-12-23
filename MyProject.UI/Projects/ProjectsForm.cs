using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Entities;
using MyProject.UI.Controls;
using MyProject.UI.Editor;

namespace MyProject.UI.Projects
{
    /// <summary>
    /// Projelerim penceresi (klasik menüden açılır). İçeriği ProjectsView'dır; ana ekranın Projelerim sayfası da aynı görünümden türer (G88).
    /// Buradaki üyeler yalnız içeriğe iletir: pencereyi kullanan kod ve testler değişmeden çalışır.
    /// </summary>
    public class ProjectsForm : Form
    {
        private readonly ProjectsView _view = new ProjectsView();

        public ProjectsForm()
        {
            Text = UiText.T("menu.projects");
            UiTheme.Apply(this);
            StartPosition = FormStartPosition.CenterScreen;
            int columns = 4;
            ClientSize = new Size(columns * (UiTheme.ProjectCardWidth + 2 * UiTheme.SmallGap) + 2 * UiTheme.Space3 + UiTheme.ScrollBarAllowance,
                UiTheme.SidePanelWidth * 2);
            MinimumSize = new Size(UiTheme.ProjectCardWidth + 2 * UiTheme.SmallGap + 2 * UiTheme.Space3 + UiTheme.ScrollBarAllowance + 2 * UiTheme.Space4, UiTheme.SidePanelWidth * 2 / 3 * 2);
            Controls.Add(_view);
        }

        public ProjectsView View { get { return _view; } }

        public Func<UserProject, bool, DeleteChoice> AskDelete { get { return _view.AskDelete; } set { _view.AskDelete = value; } }
        public Func<string, string, string, string> AskName { get { return _view.AskName; } set { _view.AskName = value; } }
        public Func<NewProjectChoice> AskNewProject { get { return _view.AskNewProject; } set { _view.AskNewProject = value; } }
        public Func<EditorForm> EditorFactory { get { return _view.EditorFactory; } set { _view.EditorFactory = value; } }
        public Action<string> RevealInExplorer { get { return _view.RevealInExplorer; } set { _view.RevealInExplorer = value; } }

        public EditorForm LastEditor { get { return _view.LastEditor; } }
        public RoundInputBox SearchBox { get { return _view.SearchBox; } }
        public RoundButton NewButton { get { return _view.NewButton; } }
        public new ContextMenuStrip Menu { get { return _view.CardMenu; } }
        public int RowCount { get { return _view.RowCount; } }
        public string StatusText { get { return _view.StatusText; } }
        public string EmptyText { get { return _view.EmptyText; } }
        public IList<ProjectCard> Cards { get { return _view.Cards; } }
        public bool ThumbnailsLoaded { get { return _view.ThumbnailsLoaded; } }

        public void ReloadList(string search = null) { _view.ReloadList(search); }
        public Task<EditorForm> NewProjectAsync() { return _view.NewProjectAsync(); }
        public Task<EditorForm> OpenProjectAsync(UserProject project) { return _view.OpenProjectAsync(project); }
        public Result RenameSelected() { return _view.RenameSelected(); }
        public Result Rename(UserProject p) { return _view.Rename(p); }
        public Result ApplyRename(UserProject p, string name) { return _view.ApplyRename(p, name); }
        public DataResult<UserProject> Duplicate(UserProject p) { return _view.Duplicate(p); }
        public Result DeleteSelected() { return _view.DeleteSelected(); }
        public Result Delete(UserProject p) { return _view.Delete(p); }
        public void Reveal(UserProject p) { _view.Reveal(p); }
        public void ShowMenu(ProjectCard card, Point screen) { _view.ShowMenu(card, screen); }
        public void BuildMenu(ProjectCard card) { _view.BuildMenu(card); }
    }
}
