using System.Drawing;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Sağ panelin "Geçmiş" sekmesi (G64): üstte tek cümlelik açıklama, ortada geçmiş listesi, altta komut kutusu.
    /// Sunumda "her düğme bir komuttur, yapay zekâ da aynı komutları kullanır" fikrini GÖRÜNÜR yapar.
    /// </summary>
    public sealed class HistoryPanel : UserControl
    {
        public const string Explanation = "Her düğme bir komuttur — yapay zekâ da aynı komutları kullanır.";

        private readonly Label _caption = new Label { AutoSize = false, Text = Explanation, AccessibleName = "Geçmiş açıklaması" };
        private readonly HistoryListView _list = new HistoryListView { Dock = DockStyle.Fill };
        private readonly CommandBox _box = new CommandBox { Dock = DockStyle.Bottom };

        public HistoryPanel()
        {
            Padding = new Padding(UiTheme.Space2);
            _caption.Dock = DockStyle.Top;
            _caption.Height = UiTheme.RowHeight * 3 / 2;
            _caption.ForeColor = UiTheme.MutedText;
            _caption.Font = UiTheme.CaptionFont;
            var gap1 = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space2 };
            Controls.Add(_list);
            Controls.Add(gap1);
            Controls.Add(_box);
            Controls.Add(_caption);
        }

        public void Attach(EditorSession session)
        {
            _list.Attach(session);
            _box.Attach(session);
        }

        public HistoryListView List { get { return _list; } }
        public CommandBox Box { get { return _box; } }
        public Label Caption { get { return _caption; } }
    }
}
