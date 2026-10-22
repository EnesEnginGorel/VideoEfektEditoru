using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI.Editor;

namespace MyProject.UI.Effects
{
    /// <summary>
    /// Efektlerim: kullanıcının kendi yazdığı efektler (liste, ara, yeni, düzenle, yerleşikten kopyala, sil). Kural ve doğrulama
    /// EffectLibraryService'te; form yalnız çağırır ve sonucu durum satırında gösterir. Kod yazma ekranı ShaderEditorForm'dur.
    /// </summary>
    public class EffectManagerForm : Form
    {
        private const int SearchDelayMs = 300;

        private readonly EffectLibraryService _service = new EffectLibraryService();
        private readonly TextBox _searchBox = new TextBox();
        private readonly DataGridView _grid = new DataGridView();
        private readonly Label _emptyLabel = new Label();
        private readonly Label _statusLabel = new Label();
        private readonly Timer _searchTimer = new Timer { Interval = SearchDelayMs };
        private List<EffectDefinition> _all = new List<EffectDefinition>();
        private List<EffectDefinition> _items = new List<EffectDefinition>();
        private bool _settingSearch;

        /// <summary>Silme onayı sorusu. Varsayılan MessageBox; testte değiştirilebilir.</summary>
        public Func<string, bool> Confirm { get; set; }

        /// <summary>"Yerleşikten kopyala…" için yerleşik efekt kodunu seçtiren pencere. Varsayılan liste penceresi; testte değiştirilebilir.</summary>
        public Func<IList<EffectDefinition>, string> PickBuiltIn { get; set; }

        public EffectManagerForm()
        {
            Text = "Efektlerim";
            UiTheme.Apply(this);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 3 + UiTheme.LabelWidth, UiTheme.SidePanelWidth * 2);
            Confirm = text => MessageBox.Show(this, text, "Onay", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            PickBuiltIn = ShowBuiltInPicker;

            BuildLayout();
            _searchTimer.Tick += (s, e) => { _searchTimer.Stop(); ReloadList(); };
            _searchBox.TextChanged += (s, e) =>
            {
                if (_settingSearch) return;
                _searchTimer.Stop();
                _searchTimer.Start();
            };
            Load += (s, e) => ReloadList();
        }

        /// <summary>Listedeki satır sayısı.</summary>
        public int RowCount { get { return _grid.Rows.Count; } }

        public string StatusText { get { return _statusLabel.Text; } }

        /// <summary>Listeyi yeniden okur. search verilirse arama kutusu da o metne ayarlanır.</summary>
        public void ReloadList(string search = null)
        {
            if (search != null)
            {
                _settingSearch = true;
                _searchBox.Text = search;
                _settingSearch = false;
            }
            int keepId = SelectedId();

            int? me = CurrentSession.UserId;
            _all = _service.GetEffects().Where(e => e.UserId.HasValue && e.UserId == me).ToList();
            string needle = LibraryPanel.Normalize(_searchBox.Text.Trim());
            _items = _all.Where(e => needle.Length == 0
                || LibraryPanel.Normalize(e.Name).Contains(needle)
                || LibraryPanel.Normalize("user/" + e.Code).Contains(needle)
                || LibraryPanel.Normalize(e.Category).Contains(needle)).ToList();

            _grid.Rows.Clear();
            foreach (var e in _items)
            {
                var when = e.UpdatedAt ?? e.CreatedAt;
                int row = _grid.Rows.Add(e.Name, "user/" + e.Code, e.Category, when.ToString("g"));
                _grid.Rows[row].Tag = e.EffectDefinitionId;
            }
            _emptyLabel.Visible = _all.Count == 0;
            if (keepId != 0) SelectById(keepId);
        }

        public void SelectById(int effectId)
        {
            foreach (DataGridViewRow r in _grid.Rows)
            {
                if ((int)r.Tag == effectId)
                {
                    _grid.ClearSelection();
                    r.Selected = true;
                    if (r.Cells.Count > 0) _grid.CurrentCell = r.Cells[0];
                    return;
                }
            }
        }

        /// <summary>Silme onay metni: efekte bağlı preset varsa adları sayılır ve onlar da silinir.</summary>
        public static string BuildDeleteConfirmText(string effectName, IList<string> presetNames)
        {
            string text = "'" + effectName + "' silinsin mi?";
            if (presetNames != null && presetNames.Count > 0)
                text += " Bağlı " + presetNames.Count + " preset de silinecek: " + string.Join(", ", presetNames);
            return text;
        }

        /// <summary>Seçili efektin silme akışı (onay → servis). Sonuç durum satırına yazılır.</summary>
        public Result DeleteSelected()
        {
            var e = SelectedEffect();
            if (e == null) return Result.Fail("Önce listeden bir efekt seçin.");

            var usage = _service.GetEffectUsage(e.EffectDefinitionId);
            if (!usage.Success) { SetStatus(usage.Message); return Result.Fail(usage.Message); }

            if (!Confirm(BuildDeleteConfirmText(e.Name, usage.Data)))
                return Result.Fail("Silme iptal edildi.");

            var result = _service.DeleteUserEffect(e.EffectDefinitionId, usage.Data.Count > 0);
            SetStatus(result.Message);
            ReloadList();
            return result;
        }

        // ---------------------------------------------------------------- Shader editörünü açan eylemler

        /// <summary>Boş şablonla yeni efekt editörü (kod "benim_efektim", varsa _2, _3…).</summary>
        public ShaderEditorForm OpenNewEditor()
        {
            IEnumerable<string> taken = _all.Select(x => x.Code);
            return ShowEditor(new ShaderEditorForm(EffectTemplates.NewEffectText(taken), null));
        }

        /// <summary>Seçili efektin kodunu düzenler; seçim yoksa null.</summary>
        public ShaderEditorForm OpenEditEditor()
        {
            var e = SelectedEffect();
            if (e == null) { SetStatus("Önce listeden bir efekt seçin."); return null; }
            var fresh = _service.GetEffect(e.EffectDefinitionId);
            if (!fresh.Success) { SetStatus(fresh.Message); return null; }
            return ShowEditor(new ShaderEditorForm(fresh.Data.SkslCode, fresh.Data.EffectDefinitionId));
        }

        /// <summary>Yerleşik efektin kopyasını yeni efekt olarak açar: yalnız code ("&lt;kod&gt;_kopya") ve name ("&lt;ad&gt; (kopya)") değişir.</summary>
        public ShaderEditorForm OpenCopyEditor(string builtInCode)
        {
            var source = _service.GetEffects().FirstOrDefault(x => x.IsBuiltIn && x.Code == builtInCode);
            if (source == null) { SetStatus("'" + builtInCode + "' adlı yerleşik efekt bulunamadı."); return null; }
            string text = EffectTemplates.CopyText(source.SkslCode, _all.Select(x => x.Code));
            return ShowEditor(new ShaderEditorForm(text, null));
        }

        private ShaderEditorForm ShowEditor(ShaderEditorForm editor)
        {
            editor.Saved += (s, e) =>
            {
                SetStatus("Efekt kaydedildi: " + e.EffectRef);
                ReloadList();
                SelectById(e.EffectId);
            };
            editor.Show(this);
            return editor;
        }

        private void CopyFromBuiltIn()
        {
            var builtIns = _service.GetEffects().Where(x => x.IsBuiltIn).ToList();
            string code = PickBuiltIn(builtIns);
            if (code != null) OpenCopyEditor(code);
        }

        private string ShowBuiltInPicker(IList<EffectDefinition> builtIns)
        {
            using (var dlg = new Form())
            {
                dlg.Text = "Yerleşik efekt seç";
                UiTheme.Apply(dlg);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth, UiTheme.SidePanelWidth + UiTheme.ButtonHeight * 2);

                var list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
                foreach (var b in builtIns) list.Items.Add(new BuiltInItem { Definition = b });
                if (list.Items.Count > 0) list.SelectedIndex = 0;
                list.DoubleClick += (s, e) => { if (list.SelectedItem != null) dlg.DialogResult = DialogResult.OK; };

                var ok = new Button { Text = "Kopyala", DialogResult = DialogResult.OK, Width = UiTheme.ButtonWidth, Height = UiTheme.ButtonHeight };
                var cancel = new Button { Text = "Vazgeç", DialogResult = DialogResult.Cancel, Width = UiTheme.ButtonWidth, Height = UiTheme.ButtonHeight };
                var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = UiTheme.ButtonHeight + UiTheme.Gap * 2, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(UiTheme.Gap) };
                bottom.Controls.Add(cancel);
                bottom.Controls.Add(ok);
                dlg.Controls.Add(list);
                dlg.Controls.Add(bottom);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;

                if (dlg.ShowDialog(this) != DialogResult.OK) return null;
                var chosen = list.SelectedItem as BuiltInItem;
                return chosen != null ? chosen.Definition.Code : null;
            }
        }

        private sealed class BuiltInItem
        {
            public EffectDefinition Definition;
            public override string ToString() { return Definition.Name + " (" + Definition.Code + ")"; }
        }

        // ---------------------------------------------------------------- Yerleşim

        private void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(UiTheme.Gap) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ButtonHeight + UiTheme.Gap));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));

            var top = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            top.Controls.Add(new Label { Text = "Ara:", AutoSize = false, Width = UiTheme.ButtonWidth / 2, Height = UiTheme.ButtonHeight, TextAlign = System.Drawing.ContentAlignment.MiddleLeft });
            _searchBox.Width = UiTheme.LabelWidth * 2;
            top.Controls.Add(_searchBox);
            top.Controls.Add(MakeButton("Yeni", UiTheme.ButtonWidth, (s, e) => OpenNewEditor()));
            top.Controls.Add(MakeButton("Düzenle", UiTheme.ButtonWidth, (s, e) => OpenEditEditor()));
            top.Controls.Add(MakeButton("Yerleşikten kopyala…", UiTheme.ButtonWidth + UiTheme.LabelWidth / 2, (s, e) => CopyFromBuiltIn()));
            top.Controls.Add(MakeButton("Sil", UiTheme.ButtonWidth, (s, e) => DeleteSelected()));
            top.Controls.Add(MakeButton("Yenile", UiTheme.ButtonWidth, (s, e) => ReloadList()));
            root.Controls.Add(top, 0, 0);

            _grid.Dock = DockStyle.Fill;
            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.MultiSelect = false;
            _grid.RowHeadersVisible = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.BackgroundColor = UiTheme.Surface;
            _grid.Columns.Add("name", "Ad");
            _grid.Columns.Add("code", "Kod");
            _grid.Columns.Add("category", "Kategori");
            _grid.Columns.Add("when", "Güncellenme");
            _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OpenEditEditor(); };

            _emptyLabel.Text = "Henüz kendi efektiniz yok — 'Yeni' ile başlayın ya da 'Yerleşikten kopyala…' ile var olan bir efekti değiştirerek öğrenin.";
            _emptyLabel.Dock = DockStyle.Top;
            _emptyLabel.Height = _grid.ColumnHeadersHeight + UiTheme.RowHeight;
            _emptyLabel.Padding = new Padding(0, _grid.ColumnHeadersHeight, 0, 0);   // sütun başlıklarının altında dursun
            _emptyLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.BackColor = UiTheme.Surface;
            _emptyLabel.Visible = false;
            _grid.Controls.Add(_emptyLabel);
            root.Controls.Add(_grid, 0, 1);

            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            _statusLabel.AutoEllipsis = true;
            root.Controls.Add(_statusLabel, 0, 2);

            Controls.Add(root);
        }

        private static Button MakeButton(string text, int width, EventHandler onClick)
        {
            var b = new Button { Text = text, Width = width, Height = UiTheme.ButtonHeight };
            b.Click += onClick;
            return b;
        }

        // ---------------------------------------------------------------- Yardımcılar

        private int SelectedId()
        {
            if (_grid.SelectedRows.Count == 0) return 0;
            return (int)_grid.SelectedRows[0].Tag;
        }

        private EffectDefinition SelectedEffect()
        {
            int id = SelectedId();
            foreach (var e in _items) if (e.EffectDefinitionId == id) return e;
            return null;
        }

        private void SetStatus(string text)
        {
            _statusLabel.Text = (text ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _searchTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
