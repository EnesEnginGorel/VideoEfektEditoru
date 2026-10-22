using System;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Effects;
using MyProject.Entities;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// Preset ekleme/düzenleme diyaloğu. Doğrulama, sahiplik ve normalleştirme EffectPresetService'te; form yalnız değerleri
    /// toplar, servisi çağırır ve sonucu gösterir.
    /// </summary>
    public class PresetEditForm : Form
    {
        private sealed class EffectItem
        {
            public EffectDefinition Definition;
            public override string ToString() { return Definition.Name + " (" + Definition.Code + ")"; }
        }

        private readonly EffectPresetService _presets = new EffectPresetService();
        private readonly EffectLibraryService _library = new EffectLibraryService();
        private readonly TextBox _nameBox = new TextBox();
        private readonly ComboBox _effectBox = new ComboBox();
        private readonly ParamPanel _panel = new ParamPanel();
        private readonly Label _statusLabel = new Label();
        private readonly int _presetId;
        private readonly bool _isExisting;
        private bool _loading;

        /// <summary>Başarılı kayıttan sonra veritabanındaki hâli.</summary>
        public EffectPreset SavedPreset { get; private set; }

        /// <summary>
        /// preset null ya da EffectPresetId = 0 ise yeni kayıt (Name/EffectDefinitionId/ParamValuesJson doluysa "kopya" olarak
        /// önceden doldurulur); EffectPresetId doluysa düzenleme: efekt değiştirilemez.
        /// </summary>
        public PresetEditForm(EffectPreset preset = null)
        {
            _presetId = preset != null ? preset.EffectPresetId : 0;
            _isExisting = _presetId != 0;

            Text = _isExisting ? "Preset düzenle" : "Yeni preset";
            UiTheme.Apply(this);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 2, UiTheme.SidePanelWidth * 2);

            BuildLayout();

            _effectBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _loading = true;
            foreach (var e in _library.GetEffects()) _effectBox.Items.Add(new EffectItem { Definition = e });
            _loading = false;

            if (preset != null)
            {
                _nameBox.Text = preset.Name;
                SelectEffectById(preset.EffectDefinitionId);
                BindSelectedEffect(preset.ParamValuesJson);
            }
            else if (_effectBox.Items.Count > 0)
            {
                _effectBox.SelectedIndex = 0;
                BindSelectedEffect(null);
            }
            _effectBox.Enabled = !_isExisting;
            _effectBox.SelectedIndexChanged += (s, e) => { if (!_loading) BindSelectedEffect(null); };
        }

        // ---------- test ve dış kullanım için ----------

        public string PresetName { get { return _nameBox.Text; } set { _nameBox.Text = value; } }
        public ComboBox EffectBox { get { return _effectBox; } }
        public ParamPanel Panel { get { return _panel; } }

        /// <summary>Verilen kodlu efekti seçer (ParamPanel o efektin varsayılanlarıyla kurulur). Bulunamazsa false.</summary>
        public bool SelectEffectByCode(string code)
        {
            for (int i = 0; i < _effectBox.Items.Count; i++)
            {
                if (((EffectItem)_effectBox.Items[i]).Definition.Code == code)
                {
                    _effectBox.SelectedIndex = i;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Diyaloğu kapatmadan kaydeder. Başarısızsa message servisin hata metnidir.</summary>
        public bool TrySave(out string message)
        {
            var item = _effectBox.SelectedItem as EffectItem;
            if (item == null)
            {
                message = "Bir efekt seçin.";
                return false;
            }

            var preset = new EffectPreset
            {
                EffectPresetId = _presetId,
                EffectDefinitionId = item.Definition.EffectDefinitionId,
                Name = _nameBox.Text,
                ParamValuesJson = _panel.GetValues().ToString()
            };
            var result = _presets.SavePreset(preset);
            message = result.Message;
            if (result.Success) SavedPreset = result.Data;
            return result.Success;
        }

        // ---------- yerleşim ----------

        private void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(UiTheme.Gap) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.LabelWidth));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ButtonHeight + UiTheme.Gap));

            root.Controls.Add(new Label { Text = "Ad", Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft }, 0, 0);
            _nameBox.Dock = DockStyle.Fill;
            _nameBox.MaxLength = 100;
            root.Controls.Add(_nameBox, 1, 0);

            root.Controls.Add(new Label { Text = "Efekt", Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft }, 0, 1);
            _effectBox.Dock = DockStyle.Fill;
            root.Controls.Add(_effectBox, 1, 1);

            _panel.Dock = DockStyle.Fill;
            root.Controls.Add(_panel, 0, 2);
            root.SetColumnSpan(_panel, 2);

            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.ForeColor = UiTheme.MutedText;
            _statusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            root.Controls.Add(_statusLabel, 0, 3);
            root.SetColumnSpan(_statusLabel, 2);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            var cancel = MakeButton("Vazgeç");
            cancel.DialogResult = DialogResult.Cancel;
            var save = MakeButton("Kaydet");
            save.Click += (s, e) => OnSaveClicked();
            var reset = MakeButton("Varsayılanlara Dön");
            reset.Width = UiTheme.ButtonWidth + UiTheme.LabelWidth / 2;
            reset.Click += (s, e) => _panel.ResetToDefaults();
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);
            buttons.Controls.Add(reset);
            root.Controls.Add(buttons, 0, 4);
            root.SetColumnSpan(buttons, 2);

            Controls.Add(root);
            CancelButton = cancel;
        }

        private static Button MakeButton(string text)
        {
            return new Button { Text = text, Width = UiTheme.ButtonWidth, Height = UiTheme.ButtonHeight };
        }

        private void SelectEffectById(int id)
        {
            _loading = true;
            for (int i = 0; i < _effectBox.Items.Count; i++)
                if (((EffectItem)_effectBox.Items[i]).Definition.EffectDefinitionId == id) { _effectBox.SelectedIndex = i; break; }
            _loading = false;
        }

        /// <summary>Seçili efektin şemasıyla paneli kurar; valuesJson null ise efektin varsayılanlarıyla.</summary>
        private void BindSelectedEffect(string valuesJson)
        {
            var item = _effectBox.SelectedItem as EffectItem;
            if (item == null) return;

            var parsed = EffectDescriptor.Parse(item.Definition.SkslCode);
            if (!parsed.Success)
            {
                _statusLabel.Text = "Efekt dosyası okunamadı: " + string.Join(" ", parsed.Errors);
                return;
            }
            JObject values = null;
            if (!string.IsNullOrWhiteSpace(valuesJson))
            {
                try { values = JObject.Parse(valuesJson); }
                catch (Newtonsoft.Json.JsonException) { values = null; }
            }
            _statusLabel.Text = item.Definition.Description;
            _panel.Bind(parsed.Descriptor, values);
        }

        private void OnSaveClicked()
        {
            string message;
            if (!TrySave(out message))
            {
                MessageBox.Show(this, message, "Preset kaydedilemedi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            // Uyarı varsa (sıkıştırılan değer vb.) kullanıcıya bilgi olarak göster
            if (message.IndexOf("Uyarılar", StringComparison.Ordinal) >= 0)
                MessageBox.Show(this, message, "Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
        }
    }
}
