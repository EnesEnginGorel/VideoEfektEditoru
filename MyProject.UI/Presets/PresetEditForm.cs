using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Effects;
using MyProject.Engine.Render;
using MyProject.Entities;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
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
        private readonly RoundTextBox _nameBox = new RoundTextBox();
        private readonly RoundSelect _effectBox = new RoundSelect();
        private readonly ParamPanel _panel = new ParamPanel();
        private readonly Label _statusLabel = new Label();
        private readonly Label _descLabel = new Label();
        private readonly EnvelopeGraph _sideGraph = new EnvelopeGraph();
        private readonly int _presetId;
        private readonly bool _isExisting;
        private bool _loading;

        // Canlı önizleme: kendi ThumbnailRenderer'ı (kendi iş parçacığı); kaydırıcı değişince 200 ms sonra yeni döngü istenir
        private const int PreviewDebounceMs = 200;
        private const string PreviewKey = "preview";
        private readonly PreviewFrame _previewBox = new PreviewFrame();
        private readonly Label _previewNote = new Label();
        private readonly Timer _debounceTimer = new Timer { Interval = PreviewDebounceMs };
        private readonly Timer _frameTimer = new Timer();
        private readonly ThumbnailRenderer _thumbs;
        private readonly object _latestLock = new object();
        private ThumbnailResult _latest;                 // render iş parçacığından gelen son sonuç (UI boşaltır)
        private List<Bitmap> _frames = new List<Bitmap>();
        private int _frameIndex;
        private int _previewRequests;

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
            ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 3, UiTheme.SidePanelWidth * 2);

            BuildLayout();

            _thumbs = new ThumbnailRenderer(EditorEffectSource.Create());
            _thumbs.Ready += OnPreviewReady;   // render iş parçacığında tetiklenir
            HandleCreated += (s, e) => DrainLatest();
            _debounceTimer.Tick += (s, e) => { _debounceTimer.Stop(); RequestPreview(); };
            _frameTimer.Tick += (s, e) => ShowNextFrame();
            _panel.ValuesChanged += (s, e) => { UpdateSideGraph(); SchedulePreview(); };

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
        public RoundSelect EffectBox { get { return _effectBox; } }
        public ParamPanel Panel { get { return _panel; } }

        /// <summary>Önizlemede oynayan kare var mı.</summary>
        public bool PreviewHasFrames { get { return _frames.Count > 0; } }

        /// <summary>Şimdiye kadar çizim iş parçacığına verilen önizleme isteği sayısı (debounce sonrası).</summary>
        public int PreviewRequestCount { get { return _previewRequests; } }

        /// <summary>Önizlemede şu an gösterilen döngü karesinin sırası (test için).</summary>
        public int PreviewFrameIndex { get { return _frameIndex; } }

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
            // Sol: ad, efekt seçimi, parametre paneli (kaydırılır). Sağ: canlı önizleme, efekt açıklaması, zarf grafiği.
            // Altta: durum satırı + Kaydet (birincil) · Vazgeç · Varsayılanlara dön.
            var main = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(UiTheme.Space3) };
            main.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space3));

            var columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.PreviewThumbWidth + UiTheme.Space3));
            columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // ---- sol sütun
            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(0, 0, UiTheme.Space3, 0) };
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ValueBoxWidth));
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space2));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space2));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            left.Controls.Add(MakeFieldLabel("Ad"), 0, 0);
            _nameBox.Dock = DockStyle.Fill;
            _nameBox.MaxLength = 100;
            _nameBox.AccessibleName = "Preset adı";
            _nameBox.Margin = new Padding(0, 0, 0, UiTheme.Space2);
            left.Controls.Add(_nameBox, 1, 0);

            left.Controls.Add(MakeFieldLabel("Efekt"), 0, 1);
            _effectBox.Dock = DockStyle.Fill;
            _effectBox.AccessibleName = "Efekt";
            _effectBox.Margin = new Padding(0, 0, 0, UiTheme.Space2);
            left.Controls.Add(_effectBox, 1, 1);

            _panel.Dock = DockStyle.Fill;
            left.Controls.Add(_panel, 0, 2);
            left.SetColumnSpan(_panel, 2);
            columns.Controls.Add(left, 0, 0);

            // ---- sağ sütun
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.PreviewThumbHeight + UiTheme.Space2));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.EnvelopeGraphHeight + UiTheme.Space2 + UiTheme.ControlHeight + UiTheme.Space3 + UiTheme.Space1 + UiTheme.Space2));

            var caption = new Label { Text = "Önizleme", Font = UiTheme.BoldFont, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            right.Controls.Add(caption, 0, 0);

            _previewBox.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            _previewBox.Margin = new Padding(0, 0, 0, UiTheme.Space2);
            right.Controls.Add(_previewBox, 0, 1);

            _previewNote.AutoSize = false;
            _previewNote.Dock = DockStyle.Fill;
            _previewNote.ForeColor = UiTheme.MutedText;
            _previewNote.AutoEllipsis = true;
            right.Controls.Add(_previewNote, 0, 2);

            var descCard = new CardPanel { HeaderText = "Efekt hakkında", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, UiTheme.Space2) };
            _descLabel.Dock = DockStyle.Fill;
            _descLabel.ForeColor = UiTheme.MutedText;
            _descLabel.AutoSize = false;
            descCard.Controls.Add(_descLabel);
            right.Controls.Add(descCard, 0, 3);

            var graphCard = new CardPanel { HeaderText = "Zarf (zamana göre güç)", Dock = DockStyle.Fill };
            _sideGraph.Dock = DockStyle.Top;
            graphCard.Controls.Add(_sideGraph);
            right.Controls.Add(graphCard, 0, 4);
            columns.Controls.Add(right, 1, 0);

            main.Controls.Add(columns, 0, 0);

            // ---- alt şerit
            var bottom = new Panel { Dock = DockStyle.Fill };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, AutoSize = true };
            var save = MakeButton("Kaydet", ButtonKind.Primary);
            save.Click += (s, e) => OnSaveClicked();
            var cancel = MakeButton("Vazgeç", ButtonKind.Secondary);
            cancel.DialogResult = DialogResult.Cancel;
            var reset = MakeButton("Varsayılanlara dön", ButtonKind.Ghost);
            reset.Width = UiTheme.ButtonWidth + UiTheme.LabelWidth / 2;
            reset.Click += (s, e) => _panel.ResetToDefaults();
            buttons.Controls.Add(save);      // RightToLeft: ilk eklenen en sağda
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(reset);

            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.ForeColor = UiTheme.MutedText;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.AutoEllipsis = true;
            bottom.Controls.Add(_statusLabel);   // Fill önce, Right sonra
            bottom.Controls.Add(buttons);
            main.Controls.Add(bottom, 0, 1);

            Controls.Add(main);
            CancelButton = cancel;
            AcceptButton = save;
        }

        private static Label MakeFieldLabel(string text)
        {
            return new Label { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, 0, UiTheme.Space2) };
        }

        private static RoundButton MakeButton(string text, ButtonKind kind)
        {
            return new RoundButton { Text = text, Kind = kind, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Margin = new Padding(UiTheme.Space2, 0, 0, 0) };
        }

        /// <summary>Sağdaki zarf grafiği, soldaki paneldeki zarf değerlerini yansıtır.</summary>
        private void UpdateSideGraph()
        {
            JObject env = _panel.GetValues()["envelope"] as JObject;
            if (env == null || env["attackMs"] == null) return;
            _sideGraph.SetEnvelope((int)env["attackMs"], (int)env["holdMs"], (int)env["decayMs"], (string)env["curve"]);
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
            _descLabel.Text = item.Definition.Description;
            _panel.Bind(parsed.Descriptor, values);
            UpdateSideGraph();
            SchedulePreview();
        }

        // ---------- canlı önizleme ----------

        private void SchedulePreview()
        {
            // Her değişiklik sayacı yeniden başlatır: kaydırıcı sürüklenirken tek istek (200 ms durgunluktan sonra) gider
            _debounceTimer.Stop();
            _debounceTimer.Start();
        }

        private void RequestPreview()
        {
            var item = _effectBox.SelectedItem as EffectItem;
            if (item == null) return;
            _previewRequests++;
            _thumbs.Request(new ThumbnailRequest
            {
                Key = PreviewKey,
                // Yerleşik "shake", kullanıcının efekti "user/<code>" (EditorLibraryBridge ile aynı kural)
                EffectRef = item.Definition.UserId == null ? item.Definition.Code : "user/" + item.Definition.Code,
                Values = _panel.GetValues(),
                Loop = true,
                Width = UiTheme.PreviewThumbWidth,
                Height = UiTheme.PreviewThumbHeight
            });
        }

        /// <summary>RENDER iş parçacığında çağrılır: sonucu bırakır, UI iş parçacığına BeginInvoke ile haber verir.</summary>
        private void OnPreviewReady(object sender, ThumbnailResult r)
        {
            lock (_latestLock) _latest = r;
            try
            {
                if (IsDisposed || !IsHandleCreated) return;   // tutamaç oluşunca HandleCreated boşaltır
                BeginInvoke(new Action(DrainLatest));
            }
            catch (InvalidOperationException) { /* form kapanıyor ya da kapanmış (ObjectDisposedException da buradan geçer) */ }
        }

        private void DrainLatest()
        {
            if (IsDisposed) return;
            ThumbnailResult r;
            lock (_latestLock) { r = _latest; _latest = null; }
            if (r == null || r.Key != PreviewKey) return;

            if (r.Error != null)
            {
                // Eski döngü oynamaya devam eder; hata altta yazar
                _previewNote.Text = r.Error;
                return;
            }
            _previewNote.Text = string.Empty;

            // Yeni döngü hazır olunca değiştirilir: titreme/boş kare yok
            var fresh = new List<Bitmap>(r.Frames.Count);
            foreach (byte[] f in r.Frames) fresh.Add(ThumbBitmap.FromBgra(f, r.Width, r.Height));
            List<Bitmap> old = _frames;
            _frames = fresh;
            _frameIndex = 0;
            _previewBox.Image = _frames[0];
            DisposeFrames(old);
            _frameTimer.Interval = Math.Max(15, r.FrameIntervalMs);
            _frameTimer.Start();
        }

        private void ShowNextFrame()
        {
            if (_frames.Count == 0) return;
            _frameIndex = (_frameIndex + 1) % _frames.Count;
            _previewBox.Image = _frames[_frameIndex];
        }

        private static void DisposeFrames(List<Bitmap> frames)
        {
            foreach (Bitmap b in frames) b.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _debounceTimer.Stop();
                _frameTimer.Stop();
                _debounceTimer.Dispose();
                _frameTimer.Dispose();
                _thumbs.Ready -= OnPreviewReady;
                _thumbs.Dispose();   // render iş parçacığı ≤ 1 sn'de durur
                _previewBox.Image = null;
                DisposeFrames(_frames);
                _frames = new List<Bitmap>();
            }
            base.Dispose(disposing);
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
