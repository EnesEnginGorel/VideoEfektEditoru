using System;
using System.Collections.Generic;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// Kullanıcının presetlerini listeler/arar; ekle, düzenle, kopyala, sil. Tüm kural ve doğrulama EffectPresetService'te;
    /// form yalnız çağırır ve sonucu durum satırında gösterir.
    /// </summary>
    public class PresetManagerForm : Form
    {
        private const int SearchDelayMs = 300;

        private readonly EffectPresetService _service = new EffectPresetService();
        private readonly TextBox _searchBox = new TextBox();
        private readonly DataGridView _grid = new DataGridView();
        private readonly Label _emptyLabel = new Label();
        private readonly Label _statusLabel = new Label();
        private readonly Timer _searchTimer = new Timer { Interval = SearchDelayMs };
        private List<EffectPreset> _items = new List<EffectPreset>();
        private bool _settingSearch;

        /// <summary>Silme onayı sorusu. Varsayılan MessageBox; testte değiştirilebilir.</summary>
        public Func<string, bool> Confirm { get; set; }

        public PresetManagerForm()
        {
            Text = "Presetlerim";
            UiTheme.Apply(this);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 3, UiTheme.SidePanelWidth * 2);
            Confirm = text => MessageBox.Show(this, text, "Onay", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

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
            _items = _service.GetPresets(_searchBox.Text);

            _grid.Rows.Clear();
            foreach (var p in _items)
            {
                var when = p.UpdatedAt ?? p.CreatedAt;
                int row = _grid.Rows.Add(p.Name, p.EffectName, p.EffectCode, when.ToString("g"));
                _grid.Rows[row].Tag = p.EffectPresetId;
            }
            _emptyLabel.Visible = _items.Count == 0 && string.IsNullOrWhiteSpace(_searchBox.Text);
            if (keepId != 0) SelectById(keepId);
        }

        public void SelectById(int presetId)
        {
            foreach (DataGridViewRow r in _grid.Rows)
            {
                if ((int)r.Tag == presetId)
                {
                    _grid.ClearSelection();
                    r.Selected = true;
                    if (r.Cells.Count > 0) _grid.CurrentCell = r.Cells[0];
                    return;
                }
            }
        }

        /// <summary>Silme onay metni: pakette kullanılıyorsa paket adları da sayılır.</summary>
        public static string BuildDeleteConfirmText(string presetName, IList<string> packNames)
        {
            string text = "'" + presetName + "' silinsin mi?";
            if (packNames != null && packNames.Count > 0)
                text += "\n\nŞu paketlerden de çıkarılacak: " + string.Join(", ", packNames);
            return text;
        }

        /// <summary>Seçili presetin silme akışı (onay → servis). Sonuç durum satırına yazılır.</summary>
        public Result DeleteSelected()
        {
            var p = SelectedPreset();
            if (p == null) return Result.Fail("Önce listeden bir preset seçin.");

            var usage = _service.GetPresetUsage(p.EffectPresetId);
            if (!usage.Success) { SetStatus(usage.Message); return Result.Fail(usage.Message); }

            if (!Confirm(BuildDeleteConfirmText(p.Name, usage.Data)))
                return Result.Fail("Silme iptal edildi.");

            var result = _service.DeletePreset(p.EffectPresetId, usage.Data.Count > 0);
            SetStatus(result.Message);
            ReloadList();
            return result;
        }

        // ---------- yerleşim ----------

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
            top.Controls.Add(MakeButton("Yeni", (s, e) => AddNew()));
            top.Controls.Add(MakeButton("Düzenle", (s, e) => EditSelected()));
            top.Controls.Add(MakeButton("Kopyala", (s, e) => CopySelected()));
            top.Controls.Add(MakeButton("Sil", (s, e) => DeleteSelected()));
            top.Controls.Add(MakeButton("Yenile", (s, e) => ReloadList()));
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
            _grid.Columns.Add("effect", "Efekt");
            _grid.Columns.Add("code", "Kod");
            _grid.Columns.Add("when", "Güncellenme");
            _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) EditSelected(); };

            _emptyLabel.Text = "Henüz presetiniz yok — 'Yeni' ile başlayın.";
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

        private static Button MakeButton(string text, EventHandler onClick)
        {
            var b = new Button { Text = text, Width = UiTheme.ButtonWidth, Height = UiTheme.ButtonHeight };
            b.Click += onClick;
            return b;
        }

        // ---------- eylemler ----------

        private int SelectedId()
        {
            if (_grid.SelectedRows.Count == 0) return 0;
            return (int)_grid.SelectedRows[0].Tag;
        }

        private EffectPreset SelectedPreset()
        {
            int id = SelectedId();
            foreach (var p in _items) if (p.EffectPresetId == id) return p;
            return null;
        }

        private void SetStatus(string text)
        {
            _statusLabel.Text = (text ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        }

        private void AddNew()
        {
            using (var dlg = new PresetEditForm())
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SavedPreset != null)
                {
                    SetStatus("Preset kaydedildi.");
                    ReloadList();
                    SelectById(dlg.SavedPreset.EffectPresetId);
                }
            }
        }

        private void EditSelected()
        {
            var p = SelectedPreset();
            if (p == null) { SetStatus("Önce listeden bir preset seçin."); return; }
            using (var dlg = new PresetEditForm(p))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    SetStatus("Preset kaydedildi.");
                    ReloadList();
                    SelectById(p.EffectPresetId);
                }
            }
        }

        private void CopySelected()
        {
            var p = SelectedPreset();
            if (p == null) { SetStatus("Önce listeden bir preset seçin."); return; }
            var copy = new EffectPreset
            {
                EffectPresetId = 0,
                Name = p.Name + " (kopya)",
                EffectDefinitionId = p.EffectDefinitionId,
                ParamValuesJson = p.ParamValuesJson
            };
            using (var dlg = new PresetEditForm(copy))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SavedPreset != null)
                {
                    SetStatus("Kopya kaydedildi.");
                    ReloadList();
                    SelectById(dlg.SavedPreset.EffectPresetId);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _searchTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
