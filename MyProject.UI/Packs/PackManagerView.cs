using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.UI.Controls;
using MyProject.UI.Presets;

namespace MyProject.UI.Packs
{
    /// <summary>
    /// Kullanıcının kombolarını (veritabanında "paket") listeler/arar; ekle, düzenle, kopyala, sil. Tüm kural ve doğrulama PackService'te;
    /// form yalnız çağırır ve sonucu durum satırında gösterir. Altta seçili paketin öğeleri salt okunur görünür.
    /// </summary>
    public class PackManagerView : UserControl
    {
        private const int SearchDelayMs = 300;
        private const int DescriptionPreviewChars = 60;

        private readonly PackService _service = new PackService();
        private readonly PackExchangeService _exchange = new PackExchangeService();
        private readonly RoundInputBox _searchBox = new RoundInputBox();
        private readonly Label _searchLabel = new Label();
        private RoundButton _exportButton;
        private RoundButton _importButton;
        private readonly DataGridView _grid = new DataGridView();
        private readonly DataGridView _detailGrid = new DataGridView();
        private readonly Label _emptyLabel = new Label();
        private readonly Label _statusLabel = new Label();
        private readonly Timer _searchTimer = new Timer { Interval = SearchDelayMs };
        private List<Pack> _items = new List<Pack>();
        private bool _settingSearch;
        private bool _reloading;

        /// <summary>Silme onayı sorusu. Varsayılan MessageBox; testte değiştirilebilir.</summary>
        public Func<string, bool> Confirm { get; set; }

        /// <summary>Dışa aktarma dosya yolu (önerilen ad verilir; iptal = null). Varsayılan SaveFileDialog; testte değiştirilebilir.</summary>
        public Func<string, string> ChooseExportPath { get; set; }

        /// <summary>İçe aktarılacak dosya (iptal = null). Varsayılan OpenFileDialog; testte değiştirilebilir.</summary>
        public Func<string> ChooseImportPath { get; set; }

        /// <summary>Başarılı içe aktarma raporunu gösterir. Varsayılan PackImportReportForm; testte değiştirilebilir.</summary>
        public Action<PackImportReport> ShowImportReport { get; set; }

        public PackManagerView()
        {
            Dock = DockStyle.Fill;
            Confirm = text => MessageBox.Show(this, text, "Onay", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            ChooseExportPath = AskExportPath;
            ChooseImportPath = AskImportPath;
            ShowImportReport = report => { using (var dlg = new PackImportReportForm(report)) dlg.ShowDialog(this); };
            ShowImportError = text => MessageBox.Show(this, UiTerms.Localize(text), "İçe aktarılamadı", MessageBoxButtons.OK, MessageBoxIcon.Warning);

            BuildLayout();
            // .pkt.json dosyasını forma sürükleyip bırakmak = içe aktar
            AllowDrop = true;
            DragEnter += (s, e) => e.Effect = DroppedPackFile(e.Data) != null ? DragDropEffects.Copy : DragDropEffects.None;
            DragDrop += (s, e) =>
            {
                string path = DroppedPackFile(e.Data);
                if (path != null) BeginInvoke(new Action(() => ImportFile(path)));   // bırakma olayı bitsin, sonra rapor penceresi
            };
            _searchTimer.Tick += (s, e) => { _searchTimer.Stop(); ReloadList(); };
            _searchBox.TextChanged += (s, e) =>
            {
                if (_settingSearch) return;
                _searchTimer.Stop();
                _searchTimer.Start();
            };
            _grid.SelectionChanged += (s, e) => { if (!_reloading) ShowDetails(); };
            Load += (s, e) => ReloadList();
        }

        /// <summary>Kütüphanem penceresi kendi arama kutusunu kullanır: bu görünümün arama satırı gizlenir (ReloadList(metin) yine süzer).</summary>
        public void UseExternalSearch() { _searchBox.Visible = false; _searchLabel.Visible = false; }

        /// <summary>Seçili kombonun adı (yoksa null).</summary>
        public string SelectedPackName { get { var p = SelectedPack(); return p == null ? null : p.Name; } }

        /// <summary>Kombo listesindeki satır sayısı.</summary>
        public int RowCount { get { return _grid.Rows.Count; } }

        /// <summary>Seçili paketin öğe tablosundaki satır sayısı.</summary>
        public int DetailRowCount { get { return _detailGrid.Rows.Count; } }

        public RoundButton ExportButton { get { return _exportButton; } }
        public RoundButton ImportButton { get { return _importButton; } }

        /// <summary>Durum satırındaki son mesaj.</summary>
        public string StatusText { get { return _statusLabel.Text; } }

        /// <summary>Seçili paket (yoksa 0).</summary>
        public int SelectedPackId { get { return SelectedId(); } }

        /// <summary>Seçili paketi dosyaya dışa aktarır (yol ChooseExportPath'ten). Sonuç durum satırına yazılır.</summary>
        public Result ExportSelected()
        {
            var p = SelectedPack();
            if (p == null) return Done(Result.Fail(UiTerms.PickComboToExport));
            string path = ChooseExportPath(PackExchangeService.SuggestedFileName(p.Name));
            if (string.IsNullOrEmpty(path)) return Result.Fail("Dışa aktarma iptal edildi.");
            return Done(_exchange.ExportPackToFile(p.PackId, path));
        }

        /// <summary>ChooseImportPath ile dosya seçtirip içe aktarır (iptalde null).</summary>
        public DataResult<PackImportReport> ImportWithDialog()
        {
            string path = ChooseImportPath();
            return string.IsNullOrEmpty(path) ? null : ImportFile(path);
        }

        /// <summary>
        /// Dosyayı içe aktarır. Başarılıysa liste yenilenir, yeni paket seçilir ve rapor gösterilir;
        /// başarısızsa hata durum satırına yazılır (ilk satır) ve tamamı bir kutuda gösterilir.
        /// </summary>
        public DataResult<PackImportReport> ImportFile(string path)
        {
            var r = _exchange.ImportPackFromFile(path);
            if (r.Success)
            {
                ReloadList("");
                SelectById(r.Data.PackId);   // seçim değişince ayrıntı tablosu ve Dışa aktar düğmesi güncellenir
                SetStatus("'" + r.Data.PackName + "' içe aktarıldı (" + r.Data.ItemCount + " öğe" +
                          (r.Data.Renames.Count > 0 ? ", " + r.Data.Renames.Count + " yeniden adlandırma" : "") + ").");
                ShowImportReport(r.Data);
            }
            else
            {
                SetStatus(r.Message);
                ShowImportError(r.Message);
            }
            return r;
        }

        /// <summary>İçe aktarma hatasının tam metnini gösterir. Varsayılan MessageBox; testte değiştirilebilir.</summary>
        public Action<string> ShowImportError { get; set; }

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
            _items = _service.GetPacks(_searchBox.Text);

            _reloading = true;   // satırlar eklenirken Tag henüz yok; ayrıntı tablosu en sonda bir kez yenilenir
            _grid.Rows.Clear();
            foreach (var p in _items)
            {
                var when = p.UpdatedAt ?? p.CreatedAt;
                int row = _grid.Rows.Add(p.Name, p.ItemCount, Preview(p.Description), when.ToString("g"));
                _grid.Rows[row].Tag = p.PackId;
            }
            _reloading = false;
            _emptyLabel.Visible = _items.Count == 0 && string.IsNullOrWhiteSpace(_searchBox.Text);
            if (keepId != 0) SelectById(keepId);
            ShowDetails();
        }

        public void SelectById(int packId)
        {
            foreach (DataGridViewRow r in _grid.Rows)
            {
                if ((int)r.Tag == packId)
                {
                    _grid.ClearSelection();
                    r.Selected = true;
                    if (r.Cells.Count > 0) _grid.CurrentCell = r.Cells[0];
                    return;
                }
            }
        }

        /// <summary>Kopya paket taslağı: öğeleriyle birlikte, ad "&lt;ad&gt; (kopya)"; tohumlar KOPYALANIR (aynı desen). Kayıt edit diyaloğunda olur.</summary>
        public static Pack BuildCopy(Pack source)
        {
            var copy = new Pack { PackId = 0, Name = source.Name + " (kopya)", Description = source.Description };
            foreach (var it in source.Items)
            {
                copy.Items.Add(new PackItem
                {
                    EffectPresetId = it.EffectPresetId,
                    OffsetMs = it.OffsetMs,
                    Intensity = it.Intensity,
                    Mix = it.Mix,
                    Seed = it.Seed
                });
            }
            return copy;
        }

        /// <summary>Seçili paketin silme akışı (onay → servis). Sonuç durum satırına yazılır.</summary>
        public Result DeleteSelected()
        {
            var p = SelectedPack();
            if (p == null) return Result.Fail(UiTerms.PickComboFirst);

            if (!Confirm(UiTerms.ConfirmDeleteCombo(p.Name)))
                return Result.Fail("Silme iptal edildi.");

            var result = _service.DeletePack(p.PackId);
            SetStatus(result.Message);
            ReloadList();
            return result;
        }

        // ---------- yerleşim ----------

        private void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(UiTheme.Space3) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space3));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 60f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 40f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));

            // Üst şerit: arama kutusu + Yeni (tek birincil) · Düzenle · Kopyala · Sil (tehlike) · Yenile
            var top = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            _searchBox.Width = UiTheme.LabelWidth * 2;
            _searchBox.Margin = new Padding(0, 0, UiTheme.Space3, 0);
            _searchBox.AccessibleName = UiTerms.SearchCombo;
            _searchLabel.Text = "Ara:"; _searchLabel.AutoSize = false; _searchLabel.Width = UiTheme.ButtonWidth / 2; _searchLabel.Height = UiTheme.ControlHeight;
            _searchLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft; _searchLabel.ForeColor = UiTheme.MutedText;
            top.Controls.Add(_searchLabel);
            top.Controls.Add(_searchBox);
            top.Controls.Add(MakeButton("Yeni", ButtonKind.Primary, (s, e) => AddNew()));
            top.Controls.Add(MakeButton("Düzenle", ButtonKind.Secondary, (s, e) => EditSelected()));
            top.Controls.Add(MakeButton("Kopyala", ButtonKind.Secondary, (s, e) => CopySelected()));
            top.Controls.Add(MakeButton("Sil", ButtonKind.Danger, (s, e) => DeleteSelected()));
            top.Controls.Add(MakeButton("Yenile", ButtonKind.Ghost, (s, e) => ReloadList()));
            root.Controls.Add(top, 0, 0);

            // Paket listesi bir kartın içinde (tablo temada kalır); boş durum metni tablonun üstünde
            ConfigureReadOnlyGrid(_grid);
            _grid.Columns.Add("name", "Ad");
            _grid.Columns.Add("count", "Öğe sayısı");
            _grid.Columns.Add("desc", "Açıklama");
            _grid.Columns.Add("when", "Güncellenme");
            _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) EditSelected(); };

            _emptyLabel.Text = UiTerms.NoComboYet;
            _emptyLabel.Dock = DockStyle.Top;
            _emptyLabel.Height = _grid.ColumnHeadersHeight + UiTheme.RowHeight;
            _emptyLabel.Padding = new Padding(0, _grid.ColumnHeadersHeight, 0, 0);   // sütun başlıklarının altında dursun
            _emptyLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.BackColor = UiTheme.Surface;
            _emptyLabel.Visible = false;
            _grid.Controls.Add(_emptyLabel);
            var listCard = new CardPanel { HeaderText = UiTerms.MyCombos, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, UiTheme.Space2) };
            listCard.Controls.Add(_grid);
            // Kart başlığının sağında (sağdan sola): İçe aktar… · Dışa aktar… (üst şeritte yer yok; tek birincil kuralı)
            _importButton = MakeButton("İçe aktar…", ButtonKind.Ghost, (s, e) => ImportWithDialog());
            _exportButton = MakeButton("Dışa aktar…", ButtonKind.Secondary, (s, e) => ExportSelected());
            _importButton.Margin = _exportButton.Margin = Padding.Empty;
            _exportButton.Enabled = false;
            listCard.AddHeaderAction(_importButton);
            listCard.AddHeaderAction(_exportButton);
            root.Controls.Add(listCard, 0, 1);

            ConfigureReadOnlyGrid(_detailGrid);
            _detailGrid.Columns.Add("preset", "Preset");
            _detailGrid.Columns.Add("offset", "Gecikme (ms)");
            _detailGrid.Columns.Add("intensity", "Şiddet");
            _detailGrid.Columns.Add("mix", "Karışım");
            var detailCard = new CardPanel { HeaderText = UiTerms.SelectedComboItems, Dock = DockStyle.Fill };
            detailCard.Controls.Add(_detailGrid);
            root.Controls.Add(detailCard, 0, 2);

            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.ForeColor = UiTheme.MutedText;
            _statusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            _statusLabel.AutoEllipsis = true;
            root.Controls.Add(_statusLabel, 0, 3);

            Controls.Add(root);
        }

        private static void ConfigureReadOnlyGrid(DataGridView grid)
        {
            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.MultiSelect = false;
            grid.RowHeadersVisible = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.BackgroundColor = UiTheme.Surface;
        }

        private static RoundButton MakeButton(string text, ButtonKind kind, EventHandler onClick)
        {
            var b = new RoundButton { Text = text, Kind = kind, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Margin = new Padding(0, 0, UiTheme.Space2, 0) };
            b.Click += onClick;
            return b;
        }

        // ---------- eylemler ----------

        private static string Preview(string description)
        {
            string text = (description ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
            return text.Length <= DescriptionPreviewChars ? text : text.Substring(0, DescriptionPreviewChars) + "…";
        }

        private int SelectedId()
        {
            if (_grid.SelectedRows.Count == 0 || !(_grid.SelectedRows[0].Tag is int)) return 0;
            return (int)_grid.SelectedRows[0].Tag;
        }

        private Pack SelectedPack()
        {
            int id = SelectedId();
            foreach (var p in _items) if (p.PackId == id) return p;
            return null;
        }

        /// <summary>Seçili paketin öğelerini alttaki tabloya yazar (seçim yoksa tablo boşalır).</summary>
        private void ShowDetails()
        {
            _detailGrid.Rows.Clear();
            int id = SelectedId();
            _exportButton.Enabled = id != 0;
            if (id == 0) return;
            var r = _service.GetPack(id);
            if (!r.Success) { SetStatus(r.Message); return; }
            foreach (var it in r.Data.Items)
            {
                _detailGrid.Rows.Add(it.PresetName, it.OffsetMs,
                    it.Intensity.ToString("0.##", CultureInfo.CurrentCulture), it.Mix.ToString("0.##", CultureInfo.CurrentCulture));
            }
        }

        private void SetStatus(string text)
        {
            // Hizmet (BLL) iletilerindeki "paket" sözcüğü kullanıcıya "kombo" olarak görünür (UiTerms.Localize)
            _statusLabel.Text = UiTerms.Localize(text ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        }

        private Result Done(Result r)
        {
            SetStatus(r.Message);
            return r;
        }

        private string AskExportPath(string suggestedName)
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = UiTerms.ExportComboTitle;
                dlg.Filter = UiTerms.ComboFileFilter + " (*" + PackExchangeService.FileExtension + ")|*" + PackExchangeService.FileExtension + "|Tüm dosyalar (*.*)|*.*";
                dlg.FileName = suggestedName;
                dlg.OverwritePrompt = true;
                return dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileName : null;
            }
        }

        private string AskImportPath()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = UiTerms.ImportComboTitle;
                dlg.Filter = UiTerms.ComboFileFilter + " (*" + PackExchangeService.FileExtension + ")|*" + PackExchangeService.FileExtension + "|JSON (*.json)|*.json|Tüm dosyalar (*.*)|*.*";
                return dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileName : null;
            }
        }

        /// <summary>Sürüklenen veride tek bir .json dosyası varsa yolu; yoksa null.</summary>
        private static string DroppedPackFile(IDataObject data)
        {
            var files = data == null ? null : data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length != 1) return null;
            return files[0].EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? files[0] : null;
        }

        private void AddNew()
        {
            using (var dlg = new PackEditForm())
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SavedPack != null)
                {
                    SetStatus(UiTerms.ComboSaved);
                    ReloadList();
                    SelectById(dlg.SavedPack.PackId);
                }
            }
        }

        private void EditSelected()
        {
            var p = SelectedPack();
            if (p == null) { SetStatus(UiTerms.PickComboFirst); return; }
            using (var dlg = new PackEditForm(p))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    SetStatus(UiTerms.ComboSaved);
                    ReloadList();
                    SelectById(p.PackId);
                }
            }
        }

        private void CopySelected()
        {
            var p = SelectedPack();
            if (p == null) { SetStatus(UiTerms.PickComboFirst); return; }
            var full = _service.GetPack(p.PackId);
            if (!full.Success) { SetStatus(full.Message); return; }

            using (var dlg = new PackEditForm(BuildCopy(full.Data)))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SavedPack != null)
                {
                    SetStatus("Kopya kaydedildi.");
                    ReloadList();
                    SelectById(dlg.SavedPack.PackId);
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
