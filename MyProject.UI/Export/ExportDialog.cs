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
using MyProject.Video;

namespace MyProject.UI.Export
{
    /// <summary>
    /// Dışa aktarma diyaloğu (Movie Maker tarzı). İş mantığı yok: form seçenekleri toplar, RenderService.Export'u ARKA PLAN
    /// iş parçacığında çağırır (Task.Run), ilerlemeyi Progress&lt;double&gt; ile UI iş parçacığında gösterir.
    /// </summary>
    public class ExportDialog : Form
    {
        private static readonly CultureInfo Tr = new CultureInfo("tr-TR");   // yalnız ekranda gösterilen sayılar (ondalık virgül)
        private static readonly int?[] HeightSteps = { 1080, 720, 480 };
        private static readonly int[] CrfSteps = { 18, 23, 28 };
        private static readonly string[] QualityNames = { "Yüksek (CRF 18)", "Orta (CRF 23)", "Küçük dosya (CRF 28)" };

        private readonly ProjectDocument _doc;
        private readonly IEffectSource _effects;
        private readonly bool _hasAudio;
        private readonly long _totalFrames;
        private readonly List<int?> _resolutionHeights = new List<int?>();
        private readonly ExportEta _eta = new ExportEta();

        private readonly TextBox _pathBox = new TextBox();
        private readonly Button _browseButton = new Button { Text = "Gözat…" };
        private readonly ComboBox _resolutionBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ComboBox _qualityBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly CheckBox _audioCheck = new CheckBox { Text = "Sesi dahil et", AutoSize = true };
        private readonly Label _audioNote = new Label { AutoSize = true };
        private readonly Label _summaryLabel = new Label { AutoSize = true };
        private readonly ProgressBar _progressBar = new ProgressBar { Minimum = 0, Maximum = 1000 };
        private readonly Label _progressLabel = new Label { AutoSize = true };
        private readonly TextBox _statusBox = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None };
        private readonly Button _exportButton = new Button { Text = "Dışa Aktar" };
        private readonly Button _cancelButton = new Button { Text = "İptal", Enabled = false };
        private readonly Button _showButton = new Button { Text = "Klasörde göster", Enabled = false };
        private readonly Button _closeButton = new Button { Text = "Kapat" };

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
            _totalFrames = hasMedia && fpsOk ? Math.Max(1, TimeMap.FrameAtMs(fps, snapshot.Media.DurationMs)) : 0;
            _hasAudio = hasMedia && ProbeHasAudio(snapshot.Media.Path);

            Text = "Dışa Aktar";
            UiTheme.Apply(this);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 2, UiTheme.RowHeight * 14);

            BuildLayout();
            FillChoices(displayName);
            UpdateSummary(hasMedia, fpsOk);

            if (!hasMedia)
            {
                SetStatus("Projede video yok: önce bir video açın.");
                _exportButton.Enabled = false;
            }

            _browseButton.Click += (s, e) => Browse();
            _exportButton.Click += async (s, e) => await StartAsync();
            _cancelButton.Click += (s, e) => Cancel();
            _showButton.Click += (s, e) => ShowInFolder();
            _closeButton.Click += (s, e) => Close();
        }

        // ---------------------------------------------------------------- Test ve dış kullanım

        /// <summary>Çıktı dosyasının tam yolu.</summary>
        public string OutputPath { get { return _pathBox.Text; } set { _pathBox.Text = value; } }

        /// <summary>Durum kutusundaki metin ("Bitti: …", hata listesi, "İptal edildi…").</summary>
        public string StatusText { get { return _statusBox.Text; } }

        /// <summary>"%37 · 01:12 kaldı · 14,2 kare/sn" satırı.</summary>
        public string ProgressText { get { return _progressLabel.Text; } }

        /// <summary>Son gösterilen ilerleme (0–1).</summary>
        public double ProgressFraction { get; private set; }

        public bool IsRunning { get { return _running; } }
        public bool WasCancelled { get; private set; }
        public ComboBox ResolutionBox { get { return _resolutionBox; } }
        public ComboBox QualityBox { get { return _qualityBox; } }
        public CheckBox AudioCheck { get { return _audioCheck; } }
        public Button ExportButton { get { return _exportButton; } }
        public Button CancelExportButton { get { return _cancelButton; } }

        /// <summary>Çözünürlük seçenekleri (görünen metinler); kaynaktan büyük olanlar yoktur.</summary>
        public IList<string> ResolutionChoices
        {
            get
            {
                var list = new List<string>();
                foreach (object o in _resolutionBox.Items) list.Add((string)o);
                return list;
            }
        }

        /// <summary>Formdaki seçimlerden dışa aktarma ayarlarını kurar.</summary>
        public ExportOptions BuildOptions()
        {
            int resIndex = Math.Max(0, _resolutionBox.SelectedIndex);
            int qualityIndex = Math.Max(0, _qualityBox.SelectedIndex);
            return new ExportOptions
            {
                OutputPath = _pathBox.Text.Trim(),
                MaxHeight = _resolutionHeights[resIndex],
                Crf = CrfSteps[qualityIndex],
                IncludeAudio = _hasAudio && _audioCheck.Checked
            };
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

            if (_doc.Media == null)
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

            if (WasCancelled)
            {
                TryDelete(path);
                SetStatus("İptal edildi, yarım dosya silindi.");
            }
            else if (result.Ok)
            {
                UpdateProgress(1.0);
                SetStatus("Bitti: " + path + " (" + FormatSize(path) + ", " + ExportEta.Format(_stopwatch.Elapsed) + ")");
            }
            else
            {
                TryDelete(path);
                SetStatus(DescribeErrors(result));
            }

            if (_cts != null) { _cts.Dispose(); _cts = null; }
            SetRunning(false);
            _showButton.Enabled = result.Ok && File.Exists(path);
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
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(UiTheme.Gap) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.LabelWidth));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            // Dosya satırı: kutu + Gözat
            var fileRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ButtonWidth));
            _pathBox.Dock = DockStyle.Fill;
            _browseButton.Dock = DockStyle.Fill;
            fileRow.Controls.Add(_pathBox, 0, 0);
            fileRow.Controls.Add(_browseButton, 1, 0);

            AddRow(root, "Dosya:", fileRow, UiTheme.RowHeight);
            _resolutionBox.Dock = DockStyle.Fill;
            AddRow(root, "Çözünürlük:", _resolutionBox, UiTheme.RowHeight);
            _qualityBox.Dock = DockStyle.Fill;
            AddRow(root, "Kalite:", _qualityBox, UiTheme.RowHeight);

            var audioRow = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0), WrapContents = false };
            audioRow.Controls.Add(_audioCheck);
            audioRow.Controls.Add(_audioNote);
            AddRow(root, "Ses:", audioRow, UiTheme.RowHeight);

            _summaryLabel.AutoSize = false;
            _summaryLabel.Dock = DockStyle.Fill;
            _progressLabel.AutoSize = false;
            _progressLabel.Dock = DockStyle.Fill;
            AddSpanRow(root, _summaryLabel, UiTheme.RowHeight);
            _progressBar.Dock = DockStyle.Fill;
            AddSpanRow(root, _progressBar, UiTheme.RowHeight);
            AddSpanRow(root, _progressLabel, UiTheme.RowHeight);

            _statusBox.Dock = DockStyle.Fill;
            _statusBox.BackColor = UiTheme.Background;
            root.Controls.Add(_statusBox, 0, root.RowCount);
            root.SetColumnSpan(_statusBox, 2);
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowCount++;

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0) };
            foreach (Button b in new[] { _closeButton, _showButton, _cancelButton, _exportButton })
            {
                b.Size = new System.Drawing.Size(UiTheme.ButtonWidth + UiTheme.Gap, UiTheme.ButtonHeight);
                buttons.Controls.Add(b);
            }
            AddSpanRow(root, buttons, UiTheme.ButtonHeight + UiTheme.Gap);

            Controls.Add(root);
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
            int sourceHeight = media != null ? media.Height : 0;

            // Orijinal + kaynaktan büyük olmayan basamaklar (büyütme yok)
            _resolutionBox.Items.Add("Orijinal (" + (media != null ? media.Width + "x" + media.Height : "-") + ")");
            _resolutionHeights.Add(null);
            foreach (int? h in HeightSteps)
            {
                if (media != null && h.Value <= sourceHeight)
                {
                    _resolutionBox.Items.Add(h.Value + "p");
                    _resolutionHeights.Add(h);
                }
            }
            _resolutionBox.SelectedIndex = 0;

            foreach (string q in QualityNames) _qualityBox.Items.Add(q);
            _qualityBox.SelectedIndex = 0;

            _audioCheck.Checked = _hasAudio;
            _audioCheck.Enabled = _hasAudio;
            _audioNote.Text = _hasAudio || media == null ? "" : "Videoda ses yok";
            _audioNote.ForeColor = UiTheme.MutedText;

            string folder = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (string.IsNullOrEmpty(folder)) folder = Path.GetTempPath();
            _pathBox.Text = ChooseOutputPath(folder, displayName);
        }

        private void UpdateSummary(bool hasMedia, bool fpsOk)
        {
            if (!hasMedia) { _summaryLabel.Text = ""; return; }
            int effectCount = _doc.EffectsTrack != null ? _doc.EffectsTrack.Items.Count : 0;
            string seconds = (_doc.Media.DurationMs / 1000.0).ToString("0.0", Tr);
            _summaryLabel.Text = seconds + " sn · " + (fpsOk ? _totalFrames.ToString(Tr) : "?") + " kare · " + effectCount + " efekt";
        }

        // ---------------------------------------------------------------- Durum

        private void SetRunning(bool running)
        {
            _running = running;
            _pathBox.Enabled = !running;
            _browseButton.Enabled = !running;
            _resolutionBox.Enabled = !running;
            _qualityBox.Enabled = !running;
            _audioCheck.Enabled = !running && _hasAudio;
            _exportButton.Enabled = !running && _doc.Media != null;
            _cancelButton.Enabled = running;
            if (running) _showButton.Enabled = false;
        }

        private void SetStatus(string text)
        {
            _statusBox.Text = text;
        }

        private void UpdateProgress(double p)
        {
            if (p < 0) p = 0;
            if (p > 1) p = 1;
            ProgressFraction = p;
            _progressBar.Value = (int)Math.Round(p * _progressBar.Maximum);

            TimeSpan elapsed = _stopwatch != null ? _stopwatch.Elapsed : TimeSpan.Zero;
            _eta.Update(p, elapsed);
            string rate = "";
            if (p > 0 && elapsed.TotalSeconds > 0 && _totalFrames > 0)
                rate = " · " + (p * _totalFrames / elapsed.TotalSeconds).ToString("0.0", Tr) + " kare/sn";
            _progressLabel.Text = "%" + Math.Round(p * 100).ToString("0", Tr) + " · " + _eta.Text + rate;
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
