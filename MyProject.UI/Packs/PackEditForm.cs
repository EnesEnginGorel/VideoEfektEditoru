using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using MyProject.BLL;
using System.Drawing;
using MyProject.Effects;
using MyProject.Entities;
using MyProject.UI.Controls;
using MyProject.UI.Presets;

namespace MyProject.UI.Packs
{
    /// <summary>
    /// Paket ekleme/düzenleme/kopya diyaloğu. Doğrulama, sahiplik, tohum atama ve kayıt PackService'te;
    /// form yalnız tabloyu toplar, servisi çağırır ve sonucu gösterir.
    /// </summary>
    public class PackEditForm : Form
    {
        private sealed class PresetChoice
        {
            public int Id { get; set; }
            public string Display { get; set; }
        }

        // Tablo sütun sırası
        private const int ColOrder = 0, ColPreset = 1, ColOffset = 2, ColIntensity = 3, ColMix = 4, ColSeed = 5, ColEnd = 6;

        // Hücreye elle yazılabilecek aralıklar (BLL daha geniş gecikmeye izin verir; ekran makul sınırda tutar)
        private const int MaxOffsetMs = 60000;
        private const double MaxIntensity = 4;
        private const int MaxSeed = 16777215;

        private readonly PackService _packs = new PackService();
        private readonly RoundInputBox _nameBox = new RoundInputBox();
        private readonly RoundInputBox _descBox = new RoundInputBox();
        private readonly DataGridView _grid = new DataGridView();
        private readonly Label _totalLabel = new Label();
        private readonly Label _statusLabel = new Label();
        private readonly RoundButton _addButton = new RoundButton();
        private readonly RoundButton _saveButton = new RoundButton();
        private readonly Dictionary<int, string> _presetJson = new Dictionary<int, string>();
        private readonly Dictionary<int, string> _presetCategory = new Dictionary<int, string>();   // presetId → efekt kategorisi (şerit rengi)
        private readonly PackTimeStrip _strip = new PackTimeStrip();

        // Seçili öğenin alanları (tabloyla iki yönlü eşlenir)
        private readonly NumberBox _offsetBox = new NumberBox();
        private readonly NumberBox _intensityBox = new NumberBox();
        private readonly NumberBox _mixBox = new NumberBox();
        private readonly NumberBox _seedBox = new NumberBox();
        private bool _syncingItem;
        private readonly int _packId;
        private readonly bool _isPublic;
        private bool _updating;

        /// <summary>Başarılı kayıttan sonra veritabanındaki hâli.</summary>
        public Pack SavedPack { get; private set; }

        /// <summary>Düzenlenecek paket yüklenemediyse (yok / başkasının) anlaşılır hata; yoksa null.</summary>
        public string LoadError { get; private set; }

        /// <summary>
        /// pack null ya da PackId = 0 ise yeni kayıt (Name/Description/Items doluysa "kopya" olarak önceden doldurulur, tohumlar
        /// da kopyalanır); PackId doluysa düzenleme: paket servisten okunur (sahiplik orada denetlenir).
        /// </summary>
        public PackEditForm(Pack pack = null)
        {
            _packId = pack != null ? pack.PackId : 0;

            Text = _packId != 0 ? UiTerms.EditCombo : UiTerms.NewCombo;
            UiTheme.Apply(this);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 3, UiTheme.SidePanelWidth * 2);

            BuildLayout();
            LoadPresets();

            if (_packId != 0)
            {
                var loaded = _packs.GetPack(_packId);
                if (!loaded.Success)
                {
                    LoadError = loaded.Message;
                    SetStatus(loaded.Message);
                    _addButton.Enabled = false;
                    _saveButton.Enabled = false;
                }
                else
                {
                    pack = loaded.Data;
                    _isPublic = pack.IsPublic;
                }
            }

            if (pack != null && LoadError == null)
            {
                _nameBox.Text = pack.Name;
                _descBox.Text = pack.Description ?? string.Empty;
                foreach (var it in pack.Items) AddItem(it.EffectPresetId, it.OffsetMs, it.Intensity, it.Mix, it.Seed);
            }
            UpdateTotal();
        }

        // ---------- test ve dış kullanım için ----------

        public string PackName { get { return _nameBox.Text; } set { _nameBox.Text = value; } }
        public string Description { get { return _descBox.Text; } set { _descBox.Text = value; } }
        public DataGridView ItemsGrid { get { return _grid; } }
        public string TotalText { get { return _totalLabel.Text; } }
        public string StatusText { get { return _statusLabel.Text; } }
        public bool AddItemEnabled { get { return _addButton.Enabled; } }

        /// <summary>Zaman şeridindeki çubuk sayısı (öğe sayısına eşit olmalı).</summary>
        public int TimeStripBarCount { get { return _strip.BarCount; } }

        /// <summary>Zaman şeridinin gösterdiği toplam süre (ms); TotalText ile aynı hesap.</summary>
        public int TimeStripTotalMs { get { return _strip.TotalMs; } }

        /// <summary>Seçili öğenin alan kutuları (test).</summary>
        public NumberBox OffsetBox { get { return _offsetBox; } }
        public NumberBox IntensityBox { get { return _intensityBox; } }
        public NumberBox MixBox { get { return _mixBox; } }
        public NumberBox SeedBox { get { return _seedBox; } }

        /// <summary>Tabloya bir öğe ekler (aralık denetimi yapılmaz; kayıtta servis denetler).</summary>
        public void AddItem(int presetId, int offsetMs, double intensity, double mix, int seed)
        {
            if (!_presetJson.ContainsKey(presetId))
            {
                SetStatus(UiText.F("packEdit.presetNotFound", presetId));
                return;
            }
            _updating = true;
            int row = _grid.Rows.Add();
            var cells = _grid.Rows[row].Cells;
            cells[ColPreset].Value = presetId;
            cells[ColOffset].Value = offsetMs;
            cells[ColIntensity].Value = intensity;
            cells[ColMix].Value = mix;
            cells[ColSeed].Value = seed;
            _updating = false;
            Renumber();
            RecalcEnds();
        }

        /// <summary>Satırı delta kadar kaydırır (-1 yukarı, +1 aşağı). Sınırdaysa false.</summary>
        public bool MoveItem(int row, int delta)
        {
            int target = row + delta;
            if (row < 0 || row >= _grid.Rows.Count || target < 0 || target >= _grid.Rows.Count) return false;
            _grid.EndEdit();

            var source = _grid.Rows[row].Cells;
            var values = new object[_grid.Columns.Count];
            for (int i = 0; i < values.Length; i++) values[i] = source[i].Value;

            _updating = true;
            _grid.Rows.RemoveAt(row);
            _grid.Rows.Insert(target, values);
            _updating = false;
            Renumber();
            RecalcEnds();
            SelectRow(target);
            return true;
        }

        public void SelectRow(int row)
        {
            if (row < 0 || row >= _grid.Rows.Count) return;
            _grid.ClearSelection();
            _grid.Rows[row].Selected = true;
            _grid.CurrentCell = _grid.Rows[row].Cells[ColPreset];
        }

        /// <summary>Diyaloğu kapatmadan kaydeder. Başarısızsa message servisin hata metnidir.</summary>
        public bool TrySave(out string message)
        {
            if (LoadError != null) { message = LoadError; return false; }
            _grid.EndEdit();

            var items = new List<PackItem>();
            foreach (DataGridViewRow r in _grid.Rows)
            {
                items.Add(new PackItem
                {
                    EffectPresetId = Convert.ToInt32(r.Cells[ColPreset].Value, CultureInfo.InvariantCulture),
                    OffsetMs = Convert.ToInt32(r.Cells[ColOffset].Value, CultureInfo.InvariantCulture),
                    Intensity = Convert.ToDouble(r.Cells[ColIntensity].Value, CultureInfo.InvariantCulture),
                    Mix = Convert.ToDouble(r.Cells[ColMix].Value, CultureInfo.InvariantCulture),
                    Seed = Convert.ToInt32(r.Cells[ColSeed].Value, CultureInfo.InvariantCulture)
                });
            }

            var pack = new Pack { PackId = _packId, Name = _nameBox.Text, Description = _descBox.Text, IsPublic = _isPublic };
            var result = _packs.SavePack(pack, items);
            message = result.Message;
            if (result.Success) SavedPack = result.Data;
            return result.Success;
        }

        // ---------- yerleşim ----------

        private void BuildLayout()
        {
            // Üstten alta: ad + açıklama, öğeler kartı (tablo + seçili öğe alanları), zaman şeridi kartı, alt şerit
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(UiTheme.Space3) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ButtonWidth));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space2));                       // ad
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight * 2 + UiTheme.Space2));                   // açıklama
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));                                                         // öğeler kartı
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space1 + UiTheme.TimeStripHeight + UiTheme.Space3 * 2 + UiTheme.Space2)); // zaman şeridi kartı
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space3));                      // alt şerit

            root.Controls.Add(MakeFieldLabel(UiText.T("packs.name"), ContentAlignment.MiddleLeft), 0, 0);
            _nameBox.Dock = DockStyle.Fill;
            _nameBox.MaxLength = 100;
            _nameBox.AccessibleName = UiTerms.ComboName;
            _nameBox.Margin = new Padding(0, 0, 0, UiTheme.Space2);
            root.Controls.Add(_nameBox, 1, 0);

            root.Controls.Add(MakeFieldLabel(UiText.T("packs.description"), ContentAlignment.TopLeft), 0, 1);
            _descBox.Dock = DockStyle.Fill;
            _descBox.Multiline = true;
            _descBox.MaxLength = 500;
            _descBox.AccessibleName = UiTerms.ComboDescription;
            _descBox.Margin = new Padding(0, 0, 0, UiTheme.Space2);
            root.Controls.Add(_descBox, 1, 1);

            // Öğeler kartı: başlıkta ekle / sil / yukarı / aşağı, altta seçili öğenin alanları
            BuildGrid();
            var itemsCard = new CardPanel { HeaderText = UiText.T("packEdit.items"), Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, UiTheme.Space2) };
            _addButton.Text = UiText.T("packEdit.addItem");
            _addButton.Kind = ButtonKind.Secondary;
            _addButton.Width = UiTheme.ButtonWidth;
            _addButton.Click += (s, e) => AddDefaultItem();
            var removeButton = MakeButton(UiText.T("packEdit.removeItem"), ButtonKind.Secondary, (s, e) => RemoveSelectedItem());
            var downButton = MakeButton(UiText.T("packEdit.down"), ButtonKind.Ghost, (s, e) => MoveItem(CurrentRow(), 1));
            var upButton = MakeButton(UiText.T("packEdit.up"), ButtonKind.Ghost, (s, e) => MoveItem(CurrentRow(), -1));
            // AddHeaderAction sağdan sola dizer: ilk eklenen en sağda
            itemsCard.AddHeaderAction(downButton);
            itemsCard.AddHeaderAction(upButton);
            itemsCard.AddHeaderAction(removeButton);
            itemsCard.AddHeaderAction(_addButton);

            var fields = BuildItemFields();
            _grid.Dock = DockStyle.Fill;
            itemsCard.Controls.Add(_grid);       // Fill önce, Bottom sonra
            itemsCard.Controls.Add(fields);
            root.Controls.Add(itemsCard, 0, 2);
            root.SetColumnSpan(itemsCard, 2);

            // Zaman şeridi kartı: başlığın sağında toplam süre
            var stripCard = new CardPanel { HeaderText = UiText.T("packEdit.timeStrip"), Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, UiTheme.Space2) };
            _totalLabel.AutoSize = false;
            _totalLabel.Width = UiTheme.ButtonWidth * 2;
            _totalLabel.Height = UiTheme.ControlHeight;
            _totalLabel.TextAlign = ContentAlignment.MiddleRight;
            _totalLabel.ForeColor = UiTheme.MutedText;
            stripCard.AddHeaderAction(_totalLabel);
            _strip.Dock = DockStyle.Top;
            stripCard.Controls.Add(_strip);
            root.Controls.Add(stripCard, 0, 3);
            root.SetColumnSpan(stripCard, 2);

            // Alt şerit: durum satırı + Kaydet (birincil) · Vazgeç
            var bottom = new Panel { Dock = DockStyle.Fill };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, AutoSize = true };
            _saveButton.Text = UiText.T("common.save");
            _saveButton.Kind = ButtonKind.Primary;
            _saveButton.Width = UiTheme.ButtonWidth;
            _saveButton.Height = UiTheme.ControlHeight;
            _saveButton.Margin = new Padding(UiTheme.Space2, 0, 0, 0);
            _saveButton.Click += (s, e) => OnSaveClicked();
            var cancel = MakeButton(UiText.T("common.cancel"), ButtonKind.Secondary, null);
            cancel.Margin = new Padding(UiTheme.Space2, 0, 0, 0);
            cancel.DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(_saveButton);   // RightToLeft: ilk eklenen en sağda
            buttons.Controls.Add(cancel);

            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.ForeColor = UiTheme.MutedText;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.AutoEllipsis = true;
            bottom.Controls.Add(_statusLabel);   // Fill önce, Right sonra
            bottom.Controls.Add(buttons);
            root.Controls.Add(bottom, 0, 4);
            root.SetColumnSpan(bottom, 2);

            Controls.Add(root);
            CancelButton = cancel;
        }

        /// <summary>Seçili öğenin dört alanı yan yana: üstte küçük etiket, altında sayı kutusu.</summary>
        private Control BuildItemFields()
        {
            var table = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 4, RowCount = 1, Height = UiTheme.CardTextLineHeight + UiTheme.ControlHeight + UiTheme.Space2 };
            for (int i = 0; i < 4; i++) table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            _offsetBox.Minimum = 0; _offsetBox.Maximum = MaxOffsetMs; _offsetBox.DecimalPlaces = 0; _offsetBox.Increment = 10; _offsetBox.Unit = "ms";
            _intensityBox.Minimum = 0; _intensityBox.Maximum = (decimal)MaxIntensity; _intensityBox.DecimalPlaces = 2; _intensityBox.Increment = 0.05m;
            _mixBox.Minimum = 0; _mixBox.Maximum = 1; _mixBox.DecimalPlaces = 2; _mixBox.Increment = 0.05m;
            _seedBox.Minimum = 0; _seedBox.Maximum = MaxSeed; _seedBox.DecimalPlaces = 0; _seedBox.Increment = 1;
            _offsetBox.AccessibleName = UiText.T("packs.offset");
            _intensityBox.AccessibleName = UiText.T("packs.intensity");
            _mixBox.AccessibleName = UiText.T("packs.mix");
            _seedBox.AccessibleName = UiText.T("packs.seed");
            _offsetBox.Enabled = _intensityBox.Enabled = _mixBox.Enabled = _seedBox.Enabled = false;   // satır seçilince açılır

            table.Controls.Add(MakeFieldCell(UiText.T("packEdit.offsetCaption"), _offsetBox), 0, 0);
            table.Controls.Add(MakeFieldCell(UiText.T("packEdit.intensityCaption"), _intensityBox), 1, 0);
            table.Controls.Add(MakeFieldCell(UiText.T("packEdit.mixCaption"), _mixBox), 2, 0);
            table.Controls.Add(MakeFieldCell(UiText.T("packEdit.seedCaption"), _seedBox), 3, 0);

            _offsetBox.ValueChanged += (s, e) => WriteCell(ColOffset, (int)_offsetBox.Value);
            _intensityBox.ValueChanged += (s, e) => WriteCell(ColIntensity, (double)_intensityBox.Value);
            _mixBox.ValueChanged += (s, e) => WriteCell(ColMix, (double)_mixBox.Value);
            _seedBox.ValueChanged += (s, e) => WriteCell(ColSeed, (int)_seedBox.Value);
            return table;
        }

        private static Control MakeFieldCell(string caption, NumberBox box)
        {
            var cell = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, UiTheme.Space2, 0) };
            var label = new Label { Text = caption, Dock = DockStyle.Top, Height = UiTheme.CardTextLineHeight, ForeColor = UiTheme.MutedText, Font = UiTheme.CaptionFont, AutoEllipsis = true };
            box.Dock = DockStyle.Top;
            cell.Controls.Add(box);      // Dock = Top: son eklenen en üstte
            cell.Controls.Add(label);
            return cell;
        }

        private static Label MakeFieldLabel(string text, ContentAlignment align)
        {
            return new Label { Text = text, Dock = DockStyle.Fill, TextAlign = align, Margin = new Padding(0, 0, 0, UiTheme.Space2) };
        }

        private void BuildGrid()
        {
            _grid.Dock = DockStyle.Fill;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.MultiSelect = false;
            _grid.RowHeadersVisible = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.BackgroundColor = UiTheme.Surface;

            var order = new DataGridViewTextBoxColumn { HeaderText = UiText.T("packEdit.order"), ReadOnly = true, FillWeight = 40 };
            var preset = new DataGridViewComboBoxColumn
            {
                HeaderText = UiText.T("packs.preset"),
                FillWeight = 200,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing,   // düzenlenmeyen hücre düz metin gibi görünür (beyaz kutu yok)
                DisplayStyleForCurrentCellOnly = true,
                DisplayMember = "Display",
                ValueMember = "Id",
                ValueType = typeof(int)
            };
            var offset = new DataGridViewTextBoxColumn { HeaderText = UiText.T("packs.offset"), ValueType = typeof(int), FillWeight = 80 };
            var intensity = new DataGridViewTextBoxColumn { HeaderText = UiText.T("packs.intensity"), ValueType = typeof(double), FillWeight = 60 };
            var mix = new DataGridViewTextBoxColumn { HeaderText = UiText.T("packs.mix"), ValueType = typeof(double), FillWeight = 60 };
            var seed = new DataGridViewTextBoxColumn { HeaderText = UiText.T("packs.seed"), ValueType = typeof(int), FillWeight = 80 };
            var end = new DataGridViewTextBoxColumn { HeaderText = UiText.T("packEdit.end"), ReadOnly = true, ValueType = typeof(int), FillWeight = 80 };
            _grid.Columns.AddRange(order, preset, offset, intensity, mix, seed, end);

            _grid.CellValidating += OnCellValidating;
            _grid.DataError += OnDataError;
            _grid.CellValueChanged += (s, e) =>
            {
                if (_updating || e.ColumnIndex == ColEnd || e.ColumnIndex == ColOrder) return;
                RecalcEnds();
                if (e.RowIndex == CurrentRow()) LoadSelectedItem();   // tabloya elle yazıldıysa alan kutuları da güncellensin
            };
            _grid.CurrentCellChanged += (s, e) => LoadSelectedItem();
            // Açılır kutu seçimi hemen işlensin ki Bitiş sütunu anında güncellensin
            _grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewComboBoxCell) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
        }

        private static RoundButton MakeButton(string text, ButtonKind kind, EventHandler onClick)
        {
            var b = new RoundButton { Text = text, Kind = kind, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight };
            if (onClick != null) b.Click += onClick;
            return b;
        }

        // ---------- eylemler ----------

        private void LoadPresets()
        {
            var choices = new List<PresetChoice>();
            var categoryByCode = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                foreach (var d in new EffectLibraryService().GetEffects()) categoryByCode[d.Code] = d.Category;
            }
            catch (Exception) { /* kategori okunamadı: çubuklar "diğer" renginde çizilir */ }

            foreach (var p in new EffectPresetService().GetPresets())
            {
                choices.Add(new PresetChoice { Id = p.EffectPresetId, Display = p.Name + " · " + EffectText.NameByCode(p.EffectCode, p.EffectName) });
                _presetJson[p.EffectPresetId] = p.ParamValuesJson;
                string category;
                if (categoryByCode.TryGetValue(p.EffectCode ?? string.Empty, out category)) _presetCategory[p.EffectPresetId] = category;
            }
            ((DataGridViewComboBoxColumn)_grid.Columns[ColPreset]).DataSource = choices;

            if (choices.Count == 0)
            {
                _addButton.Enabled = false;
                SetStatus(UiText.T("packEdit.needPreset"));
            }
        }

        private void AddDefaultItem()
        {
            var combo = (DataGridViewComboBoxColumn)_grid.Columns[ColPreset];
            var list = combo.DataSource as List<PresetChoice>;
            if (list == null || list.Count == 0) return;
            AddItem(list[0].Id, 0, 1, 1, 0);
            SelectRow(_grid.Rows.Count - 1);
        }

        private void RemoveSelectedItem()
        {
            int row = CurrentRow();
            if (row < 0) { SetStatus(UiText.T("packEdit.pickItem")); return; }
            _grid.EndEdit();
            _updating = true;
            _grid.Rows.RemoveAt(row);
            _updating = false;
            Renumber();
            RecalcEnds();
            if (_grid.Rows.Count > 0) SelectRow(Math.Min(row, _grid.Rows.Count - 1));
        }

        private int CurrentRow()
        {
            return _grid.CurrentCell != null ? _grid.CurrentCell.RowIndex : -1;
        }

        private void Renumber()
        {
            for (int i = 0; i < _grid.Rows.Count; i++) _grid.Rows[i].Cells[ColOrder].Value = i + 1;
        }

        /// <summary>Her satırın Bitiş sütununu (gecikme + zarf süresi) ve toplam süre etiketini yeniler.</summary>
        private void RecalcEnds()
        {
            _updating = true;
            var all = new List<KeyValuePair<int, string>>();
            foreach (DataGridViewRow r in _grid.Rows)
            {
                var pair = RowTiming(r);
                int end = PackTiming.EndMs(pair.Key, pair.Value);
                r.Cells[ColEnd].Value = end;
                all.Add(pair);
            }
            _updating = false;
            UpdateTotal(all);
            UpdateStrip();
        }

        private KeyValuePair<int, string> RowTiming(DataGridViewRow r)
        {
            int offset = 0;
            string json;
            object ov = r.Cells[ColOffset].Value;
            if (ov != null) int.TryParse(Convert.ToString(ov, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out offset);
            object pv = r.Cells[ColPreset].Value;
            int presetId;
            if (pv == null || !int.TryParse(Convert.ToString(pv, CultureInfo.InvariantCulture), out presetId) || !_presetJson.TryGetValue(presetId, out json))
                json = null;
            return new KeyValuePair<int, string>(offset, json);
        }

        private void UpdateTotal(List<KeyValuePair<int, string>> all = null)
        {
            if (all == null)
            {
                all = new List<KeyValuePair<int, string>>();
                foreach (DataGridViewRow r in _grid.Rows) all.Add(RowTiming(r));
            }
            _totalLabel.Text = UiTerms.ComboDuration + PackTiming.FormatSeconds(PackTiming.TotalMs(all));
        }

        /// <summary>Zaman şeridini tablodan yeniden kurar: her satır = kategori renginde bir çubuk [gecikme, gecikme + zarf süresi).</summary>
        private void UpdateStrip()
        {
            var bars = new List<PackTimeStrip.Bar>();
            foreach (DataGridViewRow r in _grid.Rows)
            {
                var pair = RowTiming(r);
                string category = null;
                int presetId;
                object pv = r.Cells[ColPreset].Value;
                if (pv != null && int.TryParse(Convert.ToString(pv, CultureInfo.InvariantCulture), out presetId)) _presetCategory.TryGetValue(presetId, out category);
                bars.Add(new PackTimeStrip.Bar { StartMs = pair.Key, EndMs = PackTiming.EndMs(pair.Key, pair.Value), Color = UiTheme.CategoryColor(category) });
            }
            _strip.SetBars(bars);
        }

        /// <summary>Seçili satırın değerlerini alan kutularına yazar (satır yoksa kutular kapanır).</summary>
        private void LoadSelectedItem()
        {
            if (_syncingItem) return;
            int row = CurrentRow();
            bool has = row >= 0 && row < _grid.Rows.Count;
            _offsetBox.Enabled = _intensityBox.Enabled = _mixBox.Enabled = _seedBox.Enabled = has;
            if (!has) return;

            _syncingItem = true;
            try
            {
                var cells = _grid.Rows[row].Cells;
                _offsetBox.Value = ToDecimal(cells[ColOffset].Value);
                _intensityBox.Value = ToDecimal(cells[ColIntensity].Value);
                _mixBox.Value = ToDecimal(cells[ColMix].Value);
                _seedBox.Value = ToDecimal(cells[ColSeed].Value);
            }
            finally { _syncingItem = false; }
        }

        private static decimal ToDecimal(object value)
        {
            decimal d;
            return value != null && decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0m;
        }

        /// <summary>Alan kutusu değişti → seçili satırın hücresine yazılır (CellValueChanged Bitiş sütununu ve şeridi yeniler).</summary>
        private void WriteCell(int column, object value)
        {
            if (_syncingItem) return;
            int row = CurrentRow();
            if (row < 0 || row >= _grid.Rows.Count) return;
            _grid.EndEdit();
            _grid.Rows[row].Cells[column].Value = value;
        }

        private void OnCellValidating(object sender, DataGridViewCellValidatingEventArgs e)
        {
            if (e.ColumnIndex < ColOffset || e.ColumnIndex > ColSeed || !_grid.IsCurrentCellInEditMode) return;

            string text = Convert.ToString(e.FormattedValue, CultureInfo.CurrentCulture) ?? string.Empty;
            string error = null;
            switch (e.ColumnIndex)
            {
                case ColOffset:
                    error = CheckInt(text, 0, MaxOffsetMs) ? null : UiText.F("packEdit.badOffset", MaxOffsetMs);
                    break;
                case ColIntensity:
                    error = CheckDouble(text, 0, MaxIntensity) ? null : UiText.T("packEdit.badIntensity");
                    break;
                case ColMix:
                    error = CheckDouble(text, 0, 1) ? null : UiText.T("packEdit.badMix");
                    break;
                case ColSeed:
                    error = CheckInt(text, 0, MaxSeed) ? null : UiText.F("packEdit.badSeed", MaxSeed);
                    break;
            }
            if (error == null) return;

            SetStatus(error);
            _grid.CancelEdit();   // hücre eski değerine döner
            e.Cancel = false;
        }

        private void OnDataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            e.ThrowException = false;
            SetStatus(UiText.T("packEdit.badValue"));
            if (_grid.IsCurrentCellInEditMode) _grid.CancelEdit();
        }

        private static bool CheckInt(string text, int min, int max)
        {
            int v;
            return int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out v) && v >= min && v <= max;
        }

        private static bool CheckDouble(string text, double min, double max)
        {
            double v;
            return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out v) && !double.IsNaN(v) && v >= min && v <= max;
        }

        private void SetStatus(string text)
        {
            _statusLabel.Text = UiTerms.Localize(text ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        }

        private void OnSaveClicked()
        {
            string message;
            if (!TrySave(out message))
            {
                SetStatus(message);
                MessageBox.Show(this, UiTerms.Localize(message), UiTerms.ComboSaveFailed, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
        }
    }
}
