using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Presets;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// "Parametreler" sekmesi: seçili efekt öğesinin ortak ayarları + ParamPanel (parametreler ve zarf).
    /// İş mantığı yok: her değişiklik bir EditorSession komutu (setParam / setItem).
    ///
    /// GERİ BESLEME DÖNGÜSÜ: kendi komutumuz Session.Changed'i tetikler; o da paneli yeniden kurarsa sürüklenen kaydırıcı
    /// elimizden kayar. Bu yüzden komut çalışırken (_executing) belge değişimi YOK sayılır; panel yalnız seçim değişince,
    /// geri al/yinele ya da öğe başka yoldan değişince (değerler panelinkinden farklıysa) yeniden kurulur.
    /// </summary>
    public class ItemInspector : UserControl
    {
        private const double ValueTolerance = 0.0001;

        private readonly Label _emptyLabel = new Label();
        private readonly Panel _content = new Panel();
        private readonly Label _title = new Label();
        private readonly Label _warning = new Label();
        private readonly ParamPanel _panel = new ParamPanel();
        private readonly NumericUpDown _start = new NumericUpDown();
        private readonly NumericUpDown _intensity = new NumericUpDown();
        private readonly NumericUpDown _mix = new NumericUpDown();
        private readonly Label _mixHint = new Label();
        private readonly NumericUpDown _seed = new NumericUpDown();
        private readonly Button _newSeed = new Button();
        private readonly TextBox _label = new TextBox();
        private readonly Button _savePreset = new Button();
        private readonly Button _defaults = new Button();
        private readonly ToolTip _tips = new ToolTip();

        private EditorSession _session;
        private IEffectSource _effects;
        private IEditorLibrary _library;
        private Action<string, bool> _report;
        private string _itemId;
        private JObject _lastValues;   // panelin bildiği son değerler (hangi parametrenin değiştiğini bulmak için)
        private bool _executing;
        private bool _loading;
        private int _rebinds;

        public ItemInspector()
        {
            UiTheme.Apply(this);

            _emptyLabel.Text = "Bir efekt seçin";
            _emptyLabel.Dock = DockStyle.Fill;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.Padding = new Padding(UiTheme.Gap);

            _title.Dock = DockStyle.Top;
            _title.Font = UiTheme.HeaderFont;
            _title.Height = UiTheme.RowHeight;
            _title.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;

            _warning.Dock = DockStyle.Top;
            _warning.ForeColor = UiTheme.Danger;
            _warning.Height = UiTheme.RowHeight * 2;
            _warning.Visible = false;

            _start.Minimum = 0;
            _start.Maximum = int.MaxValue;
            _intensity.DecimalPlaces = 2;
            _intensity.Increment = 0.05m;
            _intensity.Minimum = 0;
            _intensity.Maximum = 4;
            _mix.DecimalPlaces = 2;
            _mix.Increment = 0.05m;
            _mix.Minimum = 0;
            _mix.Maximum = 1;
            _seed.Minimum = 1;
            _seed.Maximum = 16777215;
            _newSeed.Text = "Yeni tohum";
            _savePreset.Text = "Preset olarak kaydet…";
            _defaults.Text = "Varsayılanlara dön";
            _tips.SetToolTip(_start, "Efektin başladığı an (ms).");
            _tips.SetToolTip(_intensity, "Genel şiddet çarpanı: 0 = etkisiz, 1 = normal, 4 = en güçlü.");
            _tips.SetToolTip(_mix, "Orijinal görüntüyle karışım: 0 = efekt yok, 1 = tam efekt.");
            _tips.SetToolTip(_seed, "Rastgelelik tohumu: aynı tohum her seferinde aynı sonucu verir.");
            _tips.SetToolTip(_savePreset, "Preset = efekt + parametreler + zarf. Şiddet, karışım, tohum ve başlangıç presete GİRMEZ: onlar paket öğesinin alanıdır.");
            _tips.SetToolTip(_defaults, "Parametreleri ve zarfı efektin varsayılanlarına çeker (tek Geri Al adımı).");

            var common = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            // Dar panel: etiket sütunu küçük, giriş kutuları kalan genişliği doldurur (sayı kutuları ≥ ~80 px)
            common.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.LabelWidth * 3 / 4));
            common.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            common.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ButtonWidth * 3 / 4));
            AddHeaderRow(common, "Ortak ayarlar");
            AddRow(common, "Başlangıç ms", _start, null);
            AddRow(common, "Şiddet", _intensity, null);
            AddRow(common, "Karışım", _mix, null);
            AddHintRow(common, _mixHint);
            AddRow(common, "Tohum", _seed, _newSeed);
            AddRow(common, "Etiket", _label, null);

            var buttons = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 2, RowCount = 1, Height = UiTheme.ButtonHeight + UiTheme.Gap };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _savePreset.Dock = DockStyle.Fill;
            _defaults.Dock = DockStyle.Fill;
            buttons.Controls.Add(_savePreset, 0, 0);
            buttons.Controls.Add(_defaults, 1, 0);

            _panel.Dock = DockStyle.Fill;

            // Dock sırası: Fill önce, kenarlar sonra (son eklenen en üstte)
            _content.Dock = DockStyle.Fill;
            _content.Controls.Add(_panel);
            _content.Controls.Add(buttons);
            _content.Controls.Add(common);
            _content.Controls.Add(_warning);
            _content.Controls.Add(_title);
            Controls.Add(_content);
            Controls.Add(_emptyLabel);
            Padding = new Padding(UiTheme.SmallGap);

            _panel.ValuesChanged += OnPanelValuesChanged;
            _start.ValueChanged += (s, e) => SendCommon("startMs", (long)_start.Value);
            _intensity.ValueChanged += (s, e) => SendCommon("intensity", (double)_intensity.Value);
            _mix.ValueChanged += (s, e) => SendCommon("mix", (double)_mix.Value);
            _seed.ValueChanged += (s, e) => SendCommon("seed", (int)_seed.Value);
            _newSeed.Click += (s, e) => _seed.Value = NewSeed();
            _label.Validated += (s, e) => SendLabel();
            _label.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SendLabel(); } };
            _defaults.Click += (s, e) => ResetDefaults();
            _savePreset.Click += (s, e) => SavePreset();

            ShowEmpty();
        }

        // ---------------------------------------------------------------- Dış yüz (form + sandbox)

        /// <summary>Sağ üstte gösterilen başlık: "fx_2 · Flaş".</summary>
        public string TitleText { get { return _title.Text; } }
        public string WarningText { get { return _warning.Visible ? _warning.Text : null; } }
        public string EmptyText { get { return _emptyLabel.Visible ? _emptyLabel.Text : null; } }
        public ParamPanel ParamPanel { get { return _panel; } }
        public string ItemId { get { return _itemId; } }
        /// <summary>Panelin baştan kurulma sayısı (geri besleme döngüsü testi için).</summary>
        public int RebindCount { get { return _rebinds; } }
        public NumericUpDown StartBox { get { return _start; } }
        public NumericUpDown IntensityBox { get { return _intensity; } }
        public NumericUpDown MixBox { get { return _mix; } }
        public NumericUpDown SeedBox { get { return _seed; } }
        public TextBox LabelBox { get { return _label; } }
        public Button DefaultsButton { get { return _defaults; } }
        public Button SavePresetButton { get { return _savePreset; } }

        /// <summary>Preset kaydedilince (ad, başarılı mı): form preset listesini yeniler.</summary>
        public event EventHandler PresetSaved;

        /// <summary>Ad sorusu; null dönerse vazgeçildi. Varsayılan: küçük diyalog (sandbox değiştirir).</summary>
        public Func<string, string> AskName;

        public void Attach(EditorSession session, IEffectSource effects, IEditorLibrary library, Action<string, bool> report)
        {
            _session = session;
            _effects = effects;
            _library = library;
            _report = report;
            _savePreset.Visible = library != null;
            if (AskName == null) AskName = AskNameDialog;
        }

        /// <summary>Seçili öğe değişti (EffectListView.SelectedItemChanged).</summary>
        public void SetSelection(string itemId)
        {
            _itemId = itemId;
            LoadFromDocument();
        }

        /// <summary>Belge değişti (Session.Changed). Kendi komutumuzsa yok sayılır; değilse yalnız farklıysa yeniden kurulur.</summary>
        public void OnDocumentChanged()
        {
            if (_executing || _itemId == null) return;
            EffectItem item = _session.Document.FindItem(_itemId);
            if (item == null) { _itemId = null; ShowEmpty(); return; }
            if (!MatchesDocument(item)) LoadFromDocument();
        }

        // ---------------------------------------------------------------- Yükleme

        private void ShowEmpty()
        {
            _content.Visible = false;
            _emptyLabel.Visible = true;
        }

        private void LoadFromDocument()
        {
            EffectItem item = _itemId != null && _session != null ? _session.Document.FindItem(_itemId) : null;
            if (item == null) { ShowEmpty(); return; }

            _emptyLabel.Visible = false;
            _content.Visible = true;
            EffectDescriptor desc = _effects.Resolve(item.Effect);
            _title.Text = item.Id + " · " + (desc != null ? desc.Meta.Name : item.Effect);

            _loading = true;
            try
            {
                MediaRef media = _session.Document.Media;
                _start.Maximum = media != null ? Math.Max(0, media.DurationMs - 1) : int.MaxValue;
                _start.Value = Clamp(item.StartMs, _start);
                _intensity.Value = Clamp(item.Intensity, _intensity);
                _mix.Value = Clamp(item.Mix, _mix);
                _seed.Value = Clamp(item.Seed, _seed);
                _label.Text = item.Label ?? "";
            }
            finally
            {
                _loading = false;
            }

            if (desc == null)
            {
                _warning.Text = "Bu öğenin efekti ('" + item.Effect + "') kaynakta yok (silinmiş kullanıcı efekti olabilir). Parametreler salt okunur; öğeyi silebilir ya da başka efekt ekleyebilirsiniz.";
                _warning.Visible = true;
                _panel.Visible = false;
                _defaults.Enabled = false;
                _savePreset.Enabled = false;
                _lastValues = null;
                return;
            }

            _warning.Visible = false;
            _panel.Visible = true;
            _defaults.Enabled = true;
            _savePreset.Enabled = true;
            BindPanel(desc, item);
        }

        private void BindPanel(EffectDescriptor desc, EffectItem item)
        {
            var values = new JObject { ["schemaVersion"] = 1, ["params"] = item.Params.DeepClone(), ["envelope"] = EnvelopeToJson(item.Envelope) };
            _loading = true;
            try { _panel.Bind(desc, values); }
            finally { _loading = false; }
            _rebinds++;
            _lastValues = _panel.GetValues();
        }

        private static JObject EnvelopeToJson(EnvelopeData e)
        {
            return new JObject { ["attackMs"] = e.AttackMs, ["holdMs"] = e.HoldMs, ["decayMs"] = e.DecayMs, ["curve"] = e.Curve };
        }

        private static decimal Clamp(double v, NumericUpDown n)
        {
            decimal d = (decimal)v;
            return d < n.Minimum ? n.Minimum : (d > n.Maximum ? n.Maximum : d);
        }

        private static decimal Clamp(long v, NumericUpDown n)
        {
            decimal d = v;
            return d < n.Minimum ? n.Minimum : (d > n.Maximum ? n.Maximum : d);
        }

        /// <summary>Paneldeki/kutulardaki değerler belgedekiyle aynı mı?</summary>
        private bool MatchesDocument(EffectItem item)
        {
            if (_start.Value != item.StartMs || _seed.Value != item.Seed) return false;
            if (Math.Abs((double)_intensity.Value - item.Intensity) > ValueTolerance) return false;
            if (Math.Abs((double)_mix.Value - item.Mix) > ValueTolerance) return false;
            if (_label.Text != (item.Label ?? "")) return false;
            if (!_panel.Visible) return true;

            JObject now = _panel.GetValues();
            var nowParams = (JObject)now["params"];
            foreach (JProperty p in item.Params.Properties())
            {
                JToken mine = nowParams[p.Name];
                if (mine == null || !SameValue(mine, p.Value)) return false;
            }
            return SameEnvelope((JObject)now["envelope"], item.Envelope);
        }

        private static bool SameValue(JToken a, JToken b)
        {
            if (a.Type == JTokenType.String || b.Type == JTokenType.String)
                return string.Equals((string)a, (string)b, StringComparison.OrdinalIgnoreCase);
            return Math.Abs((double)a - (double)b) <= ValueTolerance;
        }

        private static bool SameEnvelope(JObject a, EnvelopeData b)
        {
            return (int)a["attackMs"] == b.AttackMs && (int)a["holdMs"] == b.HoldMs && (int)a["decayMs"] == b.DecayMs
                && (string)a["curve"] == b.Curve;
        }

        // ---------------------------------------------------------------- Komutlar

        private void OnPanelValuesChanged(object sender, EventArgs e)
        {
            if (_loading || _itemId == null || _lastValues == null) return;
            JObject now = _panel.GetValues();

            // Yalnız değişenler için komut: her kaydırıcı tikinde TEK komut (birleştirme bunu tek Geri Al adımı yapar)
            var commands = new JArray();
            var nowParams = (JObject)now["params"];
            var oldParams = (JObject)_lastValues["params"];
            foreach (JProperty p in nowParams.Properties())
            {
                JToken old = oldParams[p.Name];
                if (old != null && SameValue(old, p.Value)) continue;
                commands.Add(Command("setParam", new JObject { ["id"] = _itemId, ["name"] = p.Name, ["value"] = p.Value.DeepClone() }));
            }
            if (!JToken.DeepEquals(now["envelope"], _lastValues["envelope"]))
                commands.Add(Command("setItem", new JObject { ["id"] = _itemId, ["envelope"] = now["envelope"].DeepClone() }));
            if (commands.Count == 0) return;

            CommandResult result = Run(commands);
            if (result.Ok) { _lastValues = now; return; }

            Report(EffectListView.ErrorText(result), true);
            ResyncLater();
        }

        /// <summary>Panel belgedeki değere dönsün. Komut kaydırıcının olay işleyicisinin içinde çalıştığından yeniden kurma olay bitince yapılır.</summary>
        private void ResyncLater()
        {
            string id = _itemId;
            Action resync = () => { if (_itemId == id) LoadFromDocument(); };
            if (IsHandleCreated) BeginInvoke(resync); else resync();
        }

        private static JObject Command(string name, JObject args)
        {
            return new JObject { ["command"] = name, ["args"] = args };
        }

        /// <summary>Tek komutsa doğrudan (birleştirme anahtarı çalışsın), birden çoksa atomik Batch (tek Geri Al).</summary>
        private CommandResult Run(JArray commands)
        {
            _executing = true;
            try
            {
                if (commands.Count == 1)
                    return _session.Execute((string)commands[0]["command"], (JObject)commands[0]["args"]);
                return _session.ExecuteBatch(commands);
            }
            finally
            {
                _executing = false;
            }
        }

        private void SendCommon(string field, object value)
        {
            if (_loading || _itemId == null) return;
            var args = new JObject { ["id"] = _itemId, [field] = JToken.FromObject(value) };
            CommandResult result = Run(new JArray(Command("setItem", args)));
            if (result.Ok) return;
            Report(EffectListView.ErrorText(result), true);
            ResyncLater();
        }

        private void SendLabel()
        {
            if (_loading || _itemId == null) return;
            EffectItem item = _session.Document.FindItem(_itemId);
            if (item == null || _label.Text == (item.Label ?? "")) return;
            SendCommon("label", _label.Text);
        }

        private static readonly Random SeedRandom = new Random();

        /// <summary>Kullanıcının "Yeni tohum" düğmesi: yalnız arayüz seçimi; değer belgeye yazılır (render yolunda rastgelelik yok).</summary>
        private static decimal NewSeed()
        {
            return SeedRandom.Next(1, 16777216);
        }

        private void ResetDefaults()
        {
            if (_itemId == null) return;
            EffectItem item = _session.Document.FindItem(_itemId);
            EffectDescriptor desc = item != null ? _effects.Resolve(item.Effect) : null;
            if (desc == null) return;

            PresetValues defaults = PresetValues.FromDefaults(desc);
            var commands = new JArray();
            foreach (EffectParam p in desc.Params)
            {
                JToken value = p.Type == "color" ? (JToken)defaults.Colors[p.Name] : (JToken)defaults.Floats[p.Name];
                commands.Add(Command("setParam", new JObject { ["id"] = _itemId, ["name"] = p.Name, ["value"] = value }));
            }
            commands.Add(Command("setItem", new JObject
            {
                ["id"] = _itemId,
                ["envelope"] = new JObject
                {
                    ["attackMs"] = defaults.Envelope.AttackMs,
                    ["holdMs"] = defaults.Envelope.HoldMs,
                    ["decayMs"] = defaults.Envelope.DecayMs,
                    ["curve"] = defaults.Envelope.Curve
                }
            }));

            // Tek Batch = tek Geri Al. Tek komutluysa (parametresiz efekt) ExecuteBatch yine tek adımdır.
            _executing = true;
            CommandResult result;
            try { result = _session.ExecuteBatch(commands); }
            finally { _executing = false; }

            if (!result.Ok) { Report(EffectListView.ErrorText(result), true); return; }
            LoadFromDocument();
            Report("Varsayılanlara dönüldü.", false);
        }

        // ---------------------------------------------------------------- Preset olarak kaydet

        private void SavePreset()
        {
            if (_itemId == null || _library == null) return;
            EffectItem item = _session.Document.FindItem(_itemId);
            if (item == null) return;
            EffectDescriptor desc = _effects.Resolve(item.Effect);
            string suggestion = !string.IsNullOrEmpty(item.Label) ? item.Label : (desc != null ? desc.Meta.Name : item.Effect);

            string name = AskName(suggestion);
            if (name == null) return;

            try
            {
                var result = _library.SaveItemAsPreset(item, name);
                string message = (result.Message ?? "").Replace("\r", "").Replace("\n", " ");
                Report(result.Success ? (message.Length > 0 ? message : "Preset kaydedildi.") : message, !result.Success);
                if (result.Success)
                {
                    var handler = PresetSaved;
                    if (handler != null) handler(this, EventArgs.Empty);
                }
            }
            catch (Exception ex)
            {
                Report("Preset kaydedilemedi: " + ex.Message, true);
            }
        }

        /// <summary>Küçük ad diyaloğu (InputBox yerine kodla kurulmuş; yalnız UiTheme değerleri).</summary>
        private string AskNameDialog(string suggestion)
        {
            using (var dlg = new Form())
            {
                UiTheme.Apply(dlg);
                dlg.Text = "Preset olarak kaydet";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MinimizeBox = false;
                dlg.MaximizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth, UiTheme.ButtonHeight * 3 + UiTheme.Gap * 2);

                var prompt = new Label { Text = "Preset adı:", Dock = DockStyle.Top, Height = UiTheme.RowHeight, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
                var box = new TextBox { Text = suggestion, Dock = DockStyle.Top };
                var ok = new Button { Text = "Kaydet", DialogResult = DialogResult.OK, Width = UiTheme.ButtonWidth, Height = UiTheme.ButtonHeight, Left = dlg.ClientSize.Width - UiTheme.ButtonWidth * 2 - UiTheme.Gap * 2, Top = dlg.ClientSize.Height - UiTheme.ButtonHeight - UiTheme.Gap };
                var cancel = new Button { Text = "Vazgeç", DialogResult = DialogResult.Cancel, Width = UiTheme.ButtonWidth, Height = UiTheme.ButtonHeight, Left = dlg.ClientSize.Width - UiTheme.ButtonWidth - UiTheme.Gap, Top = ok.Top };
                dlg.Padding = new Padding(UiTheme.Gap);
                dlg.Controls.Add(box);
                dlg.Controls.Add(prompt);
                dlg.Controls.Add(ok);
                dlg.Controls.Add(cancel);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                box.SelectAll();
                return dlg.ShowDialog(this) == DialogResult.OK ? box.Text : null;
            }
        }

        private void Report(string text, bool isError)
        {
            if (_report != null) _report(text, isError);
        }

        // ---------------------------------------------------------------- Yerleşim yardımcıları

        private void AddHeaderRow(TableLayoutPanel t, string text)
        {
            int row = t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));
            var l = new Label { Text = text, Font = UiTheme.HeaderFont, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
            t.Controls.Add(l, 0, row);
            t.SetColumnSpan(l, 3);
        }

        /// <summary>Karışım 0 iken görünen ipucu satırı: kullanıcı "efekt neden görünmüyor" diye şaşırmasın.</summary>
        private void AddHintRow(TableLayoutPanel t, Label hint)
        {
            int row = t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            hint.Text = "Karışım 0 = efekt görünmez";
            hint.ForeColor = UiTheme.Danger;
            hint.Dock = DockStyle.Fill;
            hint.AutoSize = true;
            hint.Visible = false;
            t.Controls.Add(hint, 0, row);
            t.SetColumnSpan(hint, 3);
            _mix.ValueChanged += (s, e) => hint.Visible = _mix.Value == 0;
        }

        /// <summary>Karışım ipucu görünüyor mu (test).</summary>
        public bool MixHintVisible { get { return _mixHint.Visible; } }

        private void AddRow(TableLayoutPanel t, string text, Control input, Control extra)
        {
            int row = t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));
            t.Controls.Add(new Label { Text = text, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft, AutoEllipsis = true }, 0, row);
            input.Dock = DockStyle.Fill;
            t.Controls.Add(input, 1, row);
            if (extra != null)
            {
                extra.Dock = DockStyle.Fill;
                t.Controls.Add(extra, 2, row);
            }
            else
            {
                t.SetColumnSpan(input, 2); // ekstra düğme yoksa satırın kalanını doldurur
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tips.Dispose();
            base.Dispose(disposing);
        }
    }
}
