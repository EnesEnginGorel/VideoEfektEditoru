using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Controls;
using MyProject.Video;

namespace MyProject.UI.Export
{
    /// <summary>
    /// Dışa aktarma diyaloğu (Movie Maker tarzı). İş mantığı yok: form seçenekleri toplar, RenderService.Export'u ARKA PLAN
    /// iş parçacığında çağırır (Task.Run), ilerlemeyi Progress&lt;double&gt; ile UI iş parçacığında gösterir.
    /// İlerleme çubuğu ile yüzde yazısı TEK kaynaktan (aynı yuvarlanmış yüzde) beslenir; bkz. UpdateProgress.
    /// </summary>
    public class ExportDialog : Form
    {
        private static readonly CultureInfo Tr = new CultureInfo("tr-TR");   // yalnız ekranda gösterilen sayılar (ondalık virgül)
        private static readonly int[] HeightSteps = { 480, 720, 1080 };       // sekmelerde küçükten büyüğe; kaynaktan büyük olanlar çıkarılır
        private static readonly int[] CrfSteps = { 18, 23, 28 };
        /// <summary>G67: "Hazır ayar" sekmeleri: görünen ad (PlatformTable.Title) → ExportPresets adı. YouTube Shorts değerleri Reels/TikTok ile aynıdır (CRF 20, ≤ 1920) ama ExportPresets'te ayrı "shorts" satırı vardır (G67-b).</summary>
        private static readonly string[] PresetPlatforms = { "reels", "tiktok", "shorts", "youtube" };
        private static readonly string[] PresetExportNames = { "reels", "tiktok", "shorts", "youtube" };   // G67-b: shorts artık kendi satırı
        public const string CustomPresetTitle = "Özel";
        private static readonly string[] QualityNames = { "Yüksek (CRF 18)", "Orta (CRF 23)", "Küçük dosya (CRF 28)" };

        private readonly ProjectDocument _doc;
        private readonly IEffectSource _effects;
        private readonly bool _hasAudio;
        private readonly bool _canExport;       // ana video var ya da (G59) videosuz proje: kare tuvalden, süre proje sonundan
        private readonly long _durationMs;
        private readonly long _totalFrames;
        private readonly List<int?> _resolutionHeights = new List<int?>();   // sekme sırasıyla aynı; null = kaynak boyutu
        private readonly ExportEta _eta = new ExportEta();

        private readonly RoundInputBox _pathBox = new RoundInputBox { AccessibleName = "Çıktı dosyası" };
        private readonly RoundButton _browseButton = new RoundButton { Text = "Gözat…", Kind = ButtonKind.Secondary };
        // G67: platform hazır ayarı (Özel = bugünkü elle seçim). Değerler Engine'deki ExportPresets tablosundan gelir; formda sayı tutulmaz.
        private readonly SegmentedTabs _presetTabs = new SegmentedTabs { AccessibleName = "Hazır ayar" };
        private readonly Label _presetNote = new Label { AutoSize = false };
        private readonly SegmentedTabs _resolutionTabs = new SegmentedTabs { AccessibleName = "Çözünürlük" };
        private readonly SegmentedTabs _qualityTabs = new SegmentedTabs { AccessibleName = "Kalite" };
        private readonly ToggleSwitch _audioToggle = new ToggleSwitch { Text = "Sesi dahil et", AccessibleName = "Sesi dahil et" };
        private readonly Label _audioNote = new Label { AutoSize = true };
        // G67-b: hazır ayar seçiliyken çözünürlük/kalite sekmeleri hazır ayarın DEĞERİNİ gösterir ve kilitlenir; "Özel"e dönünce eski seçim geri gelir.
        private readonly Label _resolutionHint = new Label { AutoSize = false, Text = "Hazır ayardan", Visible = false };
        private readonly Label _qualityHint = new Label { AutoSize = false, Text = "Hazır ayardan", Visible = false };
        private bool _presetShown;                               // sekmelerde şu an hazır ayar değeri mi var?
        private List<string> _savedResolutionItems, _savedQualityItems;
        private int _savedResolutionIndex, _savedQualityIndex;   // kullanıcının son ÖZEL seçimi
        private readonly ToggleSwitch _openFolderToggle = new ToggleSwitch { Text = "Klasörü aç", AccessibleName = "Bitince klasörü aç" };
        // G54: varsayılan GPU (yoksa CPU); işaretlenirse bayt bayt kanonik CPU çizimi (daha yavaş)
        private readonly ToggleSwitch _exactCpuToggle = new ToggleSwitch { Text = "Tam doğru (CPU) — daha yavaş, bayt bayt kanonik", AccessibleName = "Tam doğru CPU çizimi" };
        private readonly Label _backendLabel = new Label { AutoSize = false };
        private readonly Label _summaryLabel = new Label { AutoSize = true };
        private readonly RoundProgressBar _progressBar = new RoundProgressBar { AccessibleName = "Dışa aktarma ilerlemesi" };
        private readonly Label _progressLabel = new Label { AutoSize = true };
        private readonly TextBox _statusBox = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None };
        private readonly RoundButton _exportButton = new RoundButton { Text = "Başlat", Kind = ButtonKind.Primary };
        private readonly RoundButton _cancelButton = new RoundButton { Text = "İptal", Kind = ButtonKind.Secondary, Enabled = false };
        private readonly RoundButton _showButton = new RoundButton { Text = "Klasörde göster", Kind = ButtonKind.Secondary, Enabled = false };
        private readonly RoundButton _closeButton = new RoundButton { Text = "Kapat", Kind = ButtonKind.Ghost };

        private CancellationTokenSource _cts;
        private Stopwatch _stopwatch;
        private bool _running;
        private bool _closeRequested;

        /// <param name="snapshot">Çağıranın verdiği DEĞİŞMEZ kopya (Session.Snapshot()).</param>
        /// <param name="displayName">Varsayılan dosya adı için görünen video adı (belgedeki yol çalışma kopyasıdır, anlamsız).</param>
        public ExportDialog(ProjectDocument snapshot, IEffectSource effects, string displayName = null)
        {
            if (snapshot == null) throw new ArgumentNullException("snapshot");
            if (effects == null) throw new ArgumentNullException("effects");
            _doc = snapshot;
            _effects = effects;

            FrameRate fps;
            bool fpsOk = FrameRate.TryParse(snapshot.Fps, out fps) && fps.IsValid;
            bool hasMedia = snapshot.Media != null;
            bool videoless = !hasMedia && RenderService.UsesCompositor(snapshot);
            _canExport = hasMedia || videoless;
            _durationMs = hasMedia ? snapshot.Media.DurationMs : videoless ? MyProject.Engine.Timeline.ProjectDurationMs(snapshot) : 0;
            _totalFrames = _canExport && fpsOk ? Math.Max(1, TimeMap.FrameAtMs(fps, _durationMs)) : 0;
            _hasAudio = hasMedia ? ProbeHasAudio(snapshot.Media.Path) : videoless && HasClipAudio(snapshot);

            Text = "Dışa Aktar";
            UiTheme.Apply(this);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 2, UiTheme.RowHeight * 16 + UiTheme.ControlHeight * 2 + UiTheme.Space2 * 2 + UiTheme.RowHeight);

            BuildLayout();
            FillChoices(displayName);
            UpdateSummary(fpsOk);
            UpdateProgress(0.0);

            if (!_canExport)
            {
                SetStatus("Projede video yok: önce bir video açın.");
                _exportButton.Enabled = false;
            }

            _presetTabs.SelectedIndexChanged += (s, e) => UpdatePresetState();
            UpdatePresetState();
            _browseButton.Click += (s, e) => Browse();
            _exportButton.Click += async (s, e) => await StartAsync();
            _cancelButton.Click += (s, e) => Cancel();
            _showButton.Click += (s, e) => ShowInFolder();
            _closeButton.Click += (s, e) => Close();
            _exactCpuToggle.CheckedChanged += (s, e) => UpdateBackendText(null);
            UpdateBackendText(null);
        }

        // ---------------------------------------------------------------- Test ve dış kullanım

        /// <summary>Çıktı dosyasının tam yolu.</summary>
        public string OutputPath { get { return _pathBox.Text; } set { _pathBox.Text = value; } }

        /// <summary>Durum kutusundaki metin ("Bitti: …", hata listesi, "İptal edildi…").</summary>
        public string StatusText { get { return _statusBox.Text; } }

        /// <summary>Durum metin kutusu (test/ekran ölçümü için).</summary>
        internal TextBox StatusBox { get { return _statusBox; } }

        /// <summary>"%37 · 12,3 kare/sn · kalan 01:12" satırı.</summary>
        public string ProgressText { get { return _progressLabel.Text; } }

        /// <summary>Son gösterilen ilerleme (0–1).</summary>
        public double ProgressFraction { get; private set; }

        public bool IsRunning { get { return _running; } }
        public bool WasCancelled { get; private set; }

        /// <summary>Çözünürlük sekmeleri (480p · 720p · 1080p · Kaynak; kaynaktan büyükler yok).</summary>
        public SegmentedTabs ResolutionTabs { get { return _resolutionTabs; } }
        public SegmentedTabs QualityTabs { get { return _qualityTabs; } }
        /// <summary>G67: Hazır ayar sekmeleri (Özel · Instagram Reels · TikTok · YouTube Shorts · YouTube).</summary>
        public SegmentedTabs PresetTabs { get { return _presetTabs; } }
        /// <summary>G67: seçili hazır ayarın özet satırı ("en çok 1920 yükseklik · CRF 20 · …"); Özel'de boş.</summary>
        public string PresetNoteText { get { return _presetNote.Text; } }
        /// <summary>G67-b (test): "Hazır ayardan" ipuçları görünüyor mu (çözünürlük ve kalite satırı)?</summary>
        internal bool PresetHintsVisible { get { return _resolutionHint.Visible && _qualityHint.Visible; } }
        /// <summary>G67-b (test): ses satırı notu.</summary>
        internal string AudioNoteText { get { return _audioNote.Text; } }
        public CheckBox AudioCheck { get { return _audioToggle; } }
        public CheckBox OpenFolderCheck { get { return _openFolderToggle; } }
        /// <summary>"Tam doğru (CPU)" onay kutusu (varsayılan işaretsiz = GPU varsa GPU).</summary>
        public CheckBox ExactCpuCheck { get { return _exactCpuToggle; } }
        /// <summary>"Çizim: GPU (Intel UHD …)" / "Çizim: CPU (neden)" satırı.</summary>
        public string BackendText { get { return _backendLabel.Text; } }
        public RoundProgressBar ProgressBar { get { return _progressBar; } }
        public Button ExportButton { get { return _exportButton; } }
        public Button CancelExportButton { get { return _cancelButton; } }

        /// <summary>Çözünürlük seçenekleri (görünen metinler).</summary>
        public IList<string> ResolutionChoices
        {
            get
            {
                var list = new List<string>();
                foreach (string s in _resolutionTabs.Items) list.Add(s);
                return list;
            }
        }

        /// <summary>Formdaki seçimlerden dışa aktarma ayarlarını kurar.</summary>
        public ExportOptions BuildOptions()
        {
            // Hazır ayar görünürken sekmeler tek "hazır ayar" öğesi gösterir; elle seçim saklıdır (hazır ayar zaten üstüne yazar: gönderilen değerler değişmez)
            int resIndex = Math.Max(0, _presetShown ? _savedResolutionIndex : _resolutionTabs.SelectedIndex);
            int qualityIndex = Math.Max(0, _presetShown ? _savedQualityIndex : _qualityTabs.SelectedIndex);
            var opt = new ExportOptions
            {
                OutputPath = _pathBox.Text.Trim(),
                MaxHeight = _resolutionHeights[resIndex],
                Crf = CrfSteps[qualityIndex],
                IncludeAudio = _hasAudio && _audioToggle.Checked,
                Backend = _exactCpuToggle.Checked ? RenderBackend.Cpu : RenderBackend.Auto
            };
            // G67: hazır ayar seçiliyse çözünürlük/CRF/ses kodlaması/sınırlayıcı tablodan gelir (vfxcli --preset ile aynı kod)
            ExportPresets.Preset preset = SelectedPreset();
            if (preset != null)
                ExportPresets.Apply(opt, preset.Name, null, null, null, new List<EngineError>(), new List<string>());
            return opt;
        }

        /// <summary>Seçili hazır ayarın tablo satırı; Özel'de null.</summary>
        private ExportPresets.Preset SelectedPreset()
        {
            int i = _presetTabs.SelectedIndex - 1;   // 0 = Özel
            return i < 0 || i >= PresetExportNames.Length ? null : ExportPresets.Find(PresetExportNames[i]);
        }

        /// <summary>Hazır ayar seçilince elle çözünürlük/kalite kapanır (hazır ayar onları belirler) ve ne olduğu yazılır.</summary>
        private void UpdatePresetState()
        {
            ExportPresets.Preset p = SelectedPreset();
            bool custom = p == null;
            _resolutionTabs.Enabled = custom && !_running;
            _qualityTabs.Enabled = custom && !_running;
            _presetNote.Text = custom ? "" : "En çok " + p.MaxHeight + " yükseklik (büyütmez) · CRF " + p.Crf + " · ses AAC 192k · ses sınırlayıcı açık";
            ShowPresetValues(p);
        }

        /// <summary>
        /// G67-b: hazır ayar seçilince Çözünürlük/Kalite sekmeleri tek öğeye ("≤ 1920p (hazır ayar)", "CRF 20 (hazır ayar)") iner ve soluk kalır;
        /// ses satırı AAC 192k + sınırlayıcıyı yazar. Özel'e dönünce önceki öğeler ve seçim geri yüklenir. Yalnız GÖRÜNTÜ: BuildOptions değişmez.
        /// </summary>
        private void ShowPresetValues(ExportPresets.Preset p)
        {
            if (_presetShown)
            {
                RestoreItems(_resolutionTabs, _savedResolutionItems, _savedResolutionIndex);
                RestoreItems(_qualityTabs, _savedQualityItems, _savedQualityIndex);
                _presetShown = false;
            }
            bool hasPreset = p != null;
            _resolutionHint.Visible = hasPreset;
            _qualityHint.Visible = hasPreset;
            if (!hasPreset)
            {
                _audioNote.Text = NoAudioNote();
                return;
            }
            _savedResolutionItems = new List<string>(_resolutionTabs.Items);
            _savedQualityItems = new List<string>(_qualityTabs.Items);
            _savedResolutionIndex = _resolutionTabs.SelectedIndex;
            _savedQualityIndex = _qualityTabs.SelectedIndex;
            _presetShown = true;
            SetSingleItem(_resolutionTabs, "≤ " + p.MaxHeight + "p (hazır ayar)");
            SetSingleItem(_qualityTabs, "CRF " + p.Crf + " (hazır ayar)");
            if (_hasAudio) _audioNote.Text = "AAC 192k · sınırlayıcı açık (hazır ayardan)";
        }

        private static void SetSingleItem(SegmentedTabs tabs, string text)
        {
            tabs.Items.Clear();
            tabs.Items.Add(text);
            tabs.SelectedIndex = 0;
        }

        private static void RestoreItems(SegmentedTabs tabs, List<string> items, int index)
        {
            tabs.Items.Clear();
            foreach (string s in items) tabs.Items.Add(s);
            tabs.SelectedIndex = index;
        }

        /// <summary>"&lt;dizin&gt;\&lt;ad&gt;_efektli.mp4"; dosya varsa "_2", "_3"… eki (üzerine yazmaz).</summary>
        public static string ChooseOutputPath(string directory, string displayName)
        {
            string name = string.IsNullOrWhiteSpace(displayName) ? "video" : Path.GetFileNameWithoutExtension(displayName.Trim());
            foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
            if (name.Length == 0) name = "video";

            string path = Path.Combine(directory, name + "_efektli.mp4");
            for (int n = 2; File.Exists(path); n++)
                path = Path.Combine(directory, name + "_efektli_" + n.ToString(CultureInfo.InvariantCulture) + ".mp4");
            return path;
        }

        /// <summary>Dışa aktarmayı arka planda başlatır; bitince sonucu döndürür (iptalde Errors[0].Code = CANCELLED). Hata fırlatmaz.</summary>
        public async Task<ExportResult> StartAsync()
        {
            if (_running) return null;
            var failed = new ExportResult();

            if (!_canExport)
            {
                failed.Errors.Add(new EngineError(ErrorCodes.NoMedia, "Projede video yok.", "önce bir video açın", "media"));
                return failed;
            }
            string path = _pathBox.Text.Trim();
            if (path.Length == 0)
            {
                SetStatus("Çıktı dosyası seçilmedi: \"Gözat…\" ile bir .mp4 dosya adı verin.");
                failed.Errors.Add(new EngineError(ErrorCodes.MissingArg, "Çıktı dosyası seçilmedi.", "Gözat… ile bir .mp4 yolu seçin", "outputPath"));
                return failed;
            }
            if (!path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) { path += ".mp4"; _pathBox.Text = path; }
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            }
            catch (Exception ex)
            {
                SetStatus("Çıktı klasörü hazırlanamadı: " + ex.Message);
                failed.Errors.Add(new EngineError(ErrorCodes.InvalidValue, "Çıktı klasörü hazırlanamadı: " + ex.Message, "geçerli ve yazılabilir bir klasör seçin", "outputPath"));
                return failed;
            }
            if (File.Exists(path) && !ConfirmOverwrite(path))
            {
                SetStatus("Dışa aktarma başlatılmadı: dosya zaten var.");
                failed.Errors.Add(new EngineError(ErrorCodes.Cancelled, "Var olan dosyanın üzerine yazılmadı.", "başka bir dosya adı seçin", "outputPath"));
                return failed;
            }

            ExportOptions opt = BuildOptions();
            opt.OutputPath = path;

            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;
            _stopwatch = Stopwatch.StartNew();
            WasCancelled = false;
            SetRunning(true);
            SetStatus("Dışa aktarılıyor…");
            UpdateProgress(0.0);
            _progressBar.Indeterminate = true;   // ffmpeg ve efektler hazırlanırken: ilk gerçek ilerleme gelene kadar kayan parça

            // Progress<T> burada (UI iş parçacığında) kurulur: raporlar UI'ya geri gelir
            var progress = new Progress<double>(UpdateProgress);
            ExportResult result;
            try
            {
                // Ağır iş UI iş parçacığında DEĞİL: Renderer ve ffmpeg süreçleri arka plan iş parçacığında kurulur
                result = await Task.Run(() => RenderService.Export(_doc, _effects, opt, progress, ct));
            }
            catch (OperationCanceledException)
            {
                result = new ExportResult();
                result.Errors.Add(new EngineError(ErrorCodes.Cancelled, "İptal edildi.", null, "outputPath"));
                WasCancelled = true;
            }
            catch (Exception ex)
            {
                result = new ExportResult();
                result.Errors.Add(new EngineError(ErrorCodes.RenderFailed, "Dışa aktarma başarısız: " + ex.Message, "ayrıntı için ffmpeg çıktısına bakın", "outputPath"));
            }
            _stopwatch.Stop();
            if (!WasCancelled && !string.IsNullOrEmpty(result.BackendInfo)) UpdateBackendText(result.BackendInfo);

            if (WasCancelled)
            {
                TryDelete(path);
                SetStatus("İptal edildi, yarım dosya silindi.");
            }
            else if (result.Ok)
            {
                UpdateProgress(1.0);
                SetStatus("Bitti: " + path + " (" + FormatSize(path) + ", " + ExportEta.Format(_stopwatch.Elapsed) + ")" + DescribeWarnings(result));
            }
            else
            {
                TryDelete(path);
                SetStatus(DescribeErrors(result));
            }

            if (_cts != null) { _cts.Dispose(); _cts = null; }
            SetRunning(false);
            _showButton.Enabled = result.Ok && File.Exists(path);
            if (result.Ok && _openFolderToggle.Checked && File.Exists(path)) ShowInFolder();
            if (_closeRequested && !IsDisposed) BeginInvoke(new Action(Close));
            return result;
        }

        /// <summary>Çalışan dışa aktarmayı iptal ister (ffmpeg kapanıp dosya silinince StartAsync biter).</summary>
        public void Cancel()
        {
            CancellationTokenSource cts = _cts;
            if (_running && cts != null)
            {
                try { cts.Cancel(); } catch (ObjectDisposedException) { }
                _cancelButton.Enabled = false;
                _progressLabel.Text = "İptal ediliyor…";
            }
        }

        // ---------------------------------------------------------------- Onaylar (test alt sınıfları susturabilir)

        protected virtual bool ConfirmOverwrite(string path)
        {
            return MessageBox.Show(this, "Bu dosya zaten var:\n" + path + "\n\nÜzerine yazılsın mı?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        protected virtual bool ConfirmCancelOnClose()
        {
            return MessageBox.Show(this, "Dışa aktarma sürüyor. İptal edip kapatılsın mı?\n(Yarım dosya silinir.)", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_running)
            {
                // ffmpeg süreçleri tamamen kapanmadan form kapanmaz: önce iptal, bitince StartAsync formu kendisi kapatır
                e.Cancel = true;
                if (!_closeRequested && ConfirmCancelOnClose())
                {
                    _closeRequested = true;
                    Cancel();
                }
            }
            base.OnFormClosing(e);
        }

        // ---------------------------------------------------------------- Yerleşim

        private void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(UiTheme.Space3) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.LabelWidth));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            // Dosya satırı: yuvarlak kutu + Gözat…
            var fileRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ButtonWidth + UiTheme.Space2));
            _pathBox.Dock = DockStyle.Fill;
            _browseButton.Dock = DockStyle.Right;
            _browseButton.Width = UiTheme.ButtonWidth;
            fileRow.Controls.Add(_pathBox, 0, 0);
            fileRow.Controls.Add(_browseButton, 1, 0);

            int rowHeight = UiTheme.ControlHeight + UiTheme.Space2;
            AddRow(root, "Dosya:", fileRow, rowHeight);
            _presetTabs.Dock = DockStyle.Fill;
            AddRow(root, "Hazır ayar:", _presetTabs, rowHeight);
            _presetNote.Dock = DockStyle.Fill;
            _presetNote.ForeColor = UiTheme.MutedText;
            _presetNote.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            AddSpanRow(root, _presetNote, UiTheme.RowHeight);
            _resolutionTabs.Dock = DockStyle.Fill;
            AddRow(root, "Çözünürlük:", WithHint(_resolutionTabs, _resolutionHint), rowHeight);
            _qualityTabs.Dock = DockStyle.Fill;
            AddRow(root, "Kalite:", WithHint(_qualityTabs, _qualityHint), rowHeight);

            var audioRow = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0), WrapContents = false };
            audioRow.Controls.Add(_audioToggle);
            audioRow.Controls.Add(_audioNote);
            _audioToggle.Width = UiTheme.LabelWidth + UiTheme.Space4;
            _audioNote.Margin = new Padding(0, UiTheme.Space2, 0, 0);
            AddRow(root, "Ses:", audioRow, rowHeight);
            _openFolderToggle.Width = UiTheme.LabelWidth + UiTheme.Space4;
            AddRow(root, "Bitince:", _openFolderToggle, rowHeight);
            _exactCpuToggle.Dock = DockStyle.Fill;
            AddRow(root, "Çizim:", _exactCpuToggle, rowHeight);
            _backendLabel.Dock = DockStyle.Fill;
            _backendLabel.ForeColor = UiTheme.MutedText;
            _backendLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            AddSpanRow(root, _backendLabel, UiTheme.RowHeight);

            _summaryLabel.AutoSize = false;
            _summaryLabel.Dock = DockStyle.Fill;
            _summaryLabel.ForeColor = UiTheme.MutedText;
            _summaryLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            _progressLabel.AutoSize = false;
            _progressLabel.Dock = DockStyle.Fill;
            _progressLabel.ForeColor = UiTheme.MutedText;
            _progressLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            AddSpanRow(root, _summaryLabel, UiTheme.RowHeight);
            _progressBar.Dock = DockStyle.Fill;
            AddSpanRow(root, _progressBar, UiTheme.ProgressHeight + UiTheme.Space2);
            AddSpanRow(root, _progressLabel, UiTheme.RowHeight);

            _statusBox.Dock = DockStyle.Fill;
            _statusBox.BackColor = UiTheme.Background;
            root.Controls.Add(_statusBox, 0, root.RowCount);
            root.SetColumnSpan(_statusBox, 2);
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowCount++;

            // Düğmeler sağdan sola: Başlat (tek birincil) · İptal · Klasörde göster · Kapat (hayalet)
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0) };
            foreach (RoundButton b in new[] { _exportButton, _cancelButton, _showButton, _closeButton })
            {
                b.Size = new System.Drawing.Size(UiTheme.ButtonWidth + UiTheme.Space2, UiTheme.ControlHeight);
                b.AccessibleName = b.Text;
                buttons.Controls.Add(b);
            }
            _showButton.Width = UiTheme.ButtonWidth + UiTheme.LabelWidth / 2;
            AddSpanRow(root, buttons, UiTheme.ControlHeight + UiTheme.Space3);

            Controls.Add(root);
        }

        /// <summary>Sekmelerin sağına soluk "Hazır ayardan" ipucu koyan kap (ipucu yalnız hazır ayar seçiliyken görünür).</summary>
        private static Control WithHint(SegmentedTabs tabs, Label hint)
        {
            var host = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            tabs.Dock = DockStyle.Fill;
            hint.Dock = DockStyle.Right;
            hint.Width = UiTheme.LabelWidth;
            hint.ForeColor = UiTheme.MutedText;
            hint.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            host.Controls.Add(tabs);   // Fill önce eklenir: kenara yaslananlar yerleştikten sonra kalan alanı o doldurur
            host.Controls.Add(hint);
            return host;
        }

        private static void AddRow(TableLayoutPanel table, string label, Control control, int height)
        {
            int row = table.RowCount;
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            table.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft }, 0, row);
            table.Controls.Add(control, 1, row);
            table.RowCount++;
        }

        private static void AddSpanRow(TableLayoutPanel table, Control control, int height)
        {
            int row = table.RowCount;
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            table.Controls.Add(control, 0, row);
            table.SetColumnSpan(control, 2);
            table.RowCount++;
        }

        private void FillChoices(string displayName)
        {
            MediaRef media = _doc.Media;
            int sourceHeight = media != null ? media.Height : _canExport ? _doc.Canvas.Height : 0;   // videosuz: kaynak = tuval

            // Kaynaktan büyük olmayan basamaklar (büyütme yok) küçükten büyüğe, en sonda "Kaynak" (varsayılan)
            foreach (int h in HeightSteps)
            {
                if (h <= sourceHeight)
                {
                    _resolutionTabs.Items.Add(h + "p");
                    _resolutionHeights.Add(h);
                }
            }
            _resolutionTabs.Items.Add("Kaynak");
            _resolutionHeights.Add(null);
            _resolutionTabs.SelectedIndex = _resolutionTabs.Items.Count - 1;

            // G67: hazır ayar sekmeleri; projenin platformu (G46) hazır ayarlardan biriyse varsayılan o, değilse Özel
            _presetTabs.Items.Add(CustomPresetTitle);
            foreach (string platform in PresetPlatforms)
            {
                PlatformPreset pp = PlatformTable.Find(platform);
                _presetTabs.Items.Add(pp != null ? pp.Title : platform);
            }
            int defaultPreset = Array.IndexOf(PresetPlatforms, _doc.Platform);
            _presetTabs.SelectedIndex = defaultPreset + 1;   // bulunamazsa -1 + 1 = 0 = Özel

            foreach (string q in QualityNames) _qualityTabs.Items.Add(q);
            _qualityTabs.SelectedIndex = 0;

            _audioToggle.Checked = _hasAudio;
            _audioToggle.Enabled = _hasAudio;
            _audioNote.Text = NoAudioNote();
            _audioNote.ForeColor = UiTheme.MutedText;

            string folder = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (string.IsNullOrEmpty(folder)) folder = Path.GetTempPath();
            _pathBox.Text = ChooseOutputPath(folder, displayName);
        }

        private void UpdateSummary(bool fpsOk)
        {
            if (!_canExport) { _summaryLabel.Text = ""; return; }
            int effectCount = _doc.EffectsTrack != null ? _doc.EffectsTrack.Items.Count : 0;
            string seconds = (_durationMs / 1000.0).ToString("0.0", Tr);
            _summaryLabel.Text = seconds + " sn · " + (fpsOk ? _totalFrames.ToString(Tr) : "?") + " kare · " + effectCount + " efekt · "
                + (_doc.Media != null ? "kaynak " + _doc.Media.Width + "x" + _doc.Media.Height : "videosuz, tuval " + _doc.Canvas.Width + "x" + _doc.Canvas.Height);
        }

        /// <summary>Ses yoksa ses satırında yazan not; ses varsa (ya da dışa aktarılamıyorsa) boş.</summary>
        private string NoAudioNote()
        {
            if (_hasAudio || !_canExport) return "";
            return _doc.Media != null ? "Videoda ses yok" : "Projede ses yok: çıktı sessiz";
        }

        /// <summary>Videosuz projede herhangi bir klibin kaynağında ses var mı (ör. müzik izi).</summary>
        private static bool HasClipAudio(ProjectDocument doc)
        {
            var source = new MyProject.Engine.Audio.FfmpegAudioSource();
            foreach (Track t in doc.Tracks)
                foreach (ClipItem c in t.Clips)
                {
                    MediaRef m = c.Media == null || c.IsImage ? null : doc.FindMedia(c.Media);
                    if (m == null) continue;
                    try { if (source.HasAudio(m)) return true; }
                    catch (Exception) { }
                }
            return false;
        }

        // ---------------------------------------------------------------- Durum

        private void SetRunning(bool running)
        {
            _running = running;
            _pathBox.Enabled = !running;
            _browseButton.Enabled = !running;
            _presetTabs.Enabled = !running;
            _resolutionTabs.Enabled = !running && SelectedPreset() == null;
            _qualityTabs.Enabled = !running && SelectedPreset() == null;
            _audioToggle.Enabled = !running && _hasAudio;
            _openFolderToggle.Enabled = !running;
            _exactCpuToggle.Enabled = !running;
            _exportButton.Enabled = !running && _canExport;
            _cancelButton.Enabled = running;
            _cancelButton.Kind = running ? ButtonKind.Danger : ButtonKind.Secondary;   // iptal sürerken dikkat çeksin
            if (!running) _progressBar.Indeterminate = false;
            if (running) _showButton.Enabled = false;
        }

        /// <summary>Çizim bilgi satırı: dışa aktarma bitince gerçekte kullanılan arka uç, öncesinde seçimin özeti.</summary>
        private void UpdateBackendText(string actual)
        {
            if (actual != null) _backendLabel.Text = "Çizim: " + actual;
            else if (_exactCpuToggle.Checked) _backendLabel.Text = "Çizim: CPU (Tam doğru seçili)";
            else _backendLabel.Text = "Çizim: otomatik (GPU varsa GPU, yoksa CPU)";
        }

        private void SetStatus(string text)
        {
            _statusBox.Text = text;
        }

        /// <summary>
        /// İlerleme çubuğu ve yazı AYNI sayıdan beslenir: yüzde bir kez yuvarlanır (percent), çubuğa da yazıya da o verilir.
        /// Çubuğa p*100'ü, yazıya yuvarlanmışı verseydik %36,6'da çubuk 36,6'yı, yazı "%37"yi gösterirdi: ikisi uyuşmazdı.
        /// </summary>
        private void UpdateProgress(double p)
        {
            if (p < 0) p = 0;
            if (p > 1) p = 1;
            ProgressFraction = p;
            double percent = Math.Round(p * 100);
            if (p > 0) _progressBar.Indeterminate = false;
            _progressBar.Value = percent;

            TimeSpan elapsed = _stopwatch != null ? _stopwatch.Elapsed : TimeSpan.Zero;
            _eta.Update(p, elapsed);
            string rate = "";
            if (p > 0 && elapsed.TotalSeconds > 0 && _totalFrames > 0)
                rate = " · " + (p * _totalFrames / elapsed.TotalSeconds).ToString("0.0", Tr) + " kare/sn";
            string remaining = _eta.Remaining.HasValue ? "kalan " + ExportEta.Format(_eta.Remaining.Value) : "kalan süre hesaplanıyor…";
            _progressLabel.Text = "%" + percent.ToString("0", Tr) + rate + " · " + remaining;
        }

        private static string DescribeErrors(ExportResult result)
        {
            var sb = new StringBuilder();
            if (result.PrepareErrors.Count > 0)
            {
                sb.AppendLine("Dışa aktarma yapılmadı. Projedeki " + result.PrepareErrors.Count + " efekt hatası:");
                foreach (EngineError e in result.PrepareErrors) sb.AppendLine("• " + ErrorLine(e));
            }
            else
            {
                sb.AppendLine("Dışa aktarma başarısız:");
                foreach (EngineError e in result.Errors) sb.AppendLine("• " + ErrorLine(e));
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>Başarılı dışa aktarmanın uyarıları (ör. keyframe'li hızda klip sessiz, kesik ses kaynağı); yoksa boş. G42.</summary>
        private static string DescribeWarnings(ExportResult result)
        {
            if (result.Warnings.Count == 0) return "";
            var sb = new StringBuilder();
            sb.AppendLine();
            sb.AppendLine("Uyarılar:");
            foreach (EngineError w in result.Warnings) sb.AppendLine("• " + ErrorLine(w));
            return sb.ToString().TrimEnd();
        }

        private static string ErrorLine(EngineError e)
        {
            string line = (string.IsNullOrEmpty(e.Code) ? "" : "[" + e.Code + "] ") + e.Message;
            if (!string.IsNullOrEmpty(e.Hint)) line += " (" + e.Hint + ")";
            if (!string.IsNullOrEmpty(e.Path)) line += " — " + e.Path;
            return line;
        }

        // ---------------------------------------------------------------- Yardımcılar

        private static bool ProbeHasAudio(string path)
        {
            try { return File.Exists(path) && VideoInfo.Probe(path).HasAudio; }
            catch (Exception) { return false; }
        }

        private static string FormatSize(string path)
        {
            try { return (new FileInfo(path).Length / (1024.0 * 1024.0)).ToString("0.0", Tr) + " MB"; }
            catch (Exception) { return "?"; }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void Browse()
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "Dışa aktarılacak dosya";
                dlg.Filter = "MP4 video|*.mp4";
                dlg.DefaultExt = "mp4";
                dlg.OverwritePrompt = false;   // üzerine yazma sorusunu StartAsync soruyor
                try
                {
                    dlg.InitialDirectory = Path.GetDirectoryName(Path.GetFullPath(_pathBox.Text));
                    dlg.FileName = Path.GetFileName(_pathBox.Text);
                }
                catch (ArgumentException) { }
                if (dlg.ShowDialog(this) == DialogResult.OK) _pathBox.Text = dlg.FileName;
            }
        }

        private void ShowInFolder()
        {
            string path = _pathBox.Text.Trim();
            if (File.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"");
        }
    }
}
