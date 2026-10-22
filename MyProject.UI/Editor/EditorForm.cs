using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Video efekt editörü ekranı (sade, tam çalışır). İş mantığı yok: her kullanıcı eylemi bir EditorSession komutu,
    /// form yalnız komut gönderir ve belgeyi çizer. Sağ panelde "Efektler" ve "Parametreler" (ItemInspector) sekmeleri, altta zaman çizgisi
    /// (G10) ve dışa aktarma (G11) için yer bırakıldı.
    /// </summary>
    public class EditorForm : Form
    {
        private const string TitleBase = "Video Efekt Editörü";
        private const int MaxStatusLength = 300;

        private readonly IEffectSource _effects;
        private readonly ToolStrip _toolStrip = new ToolStrip();
        private readonly ToolStripButton _openButton = new ToolStripButton("Video Aç…");
        private readonly ToolStripButton _undoButton = new ToolStripButton("Geri Al");
        private readonly ToolStripButton _redoButton = new ToolStripButton("Yinele");
        private readonly ToolStripButton _pngButton = new ToolStripButton("Kareyi PNG Kaydet…");
        private readonly ToolStripButton _exportButton = new ToolStripButton("Dışa Aktar…") { Alignment = ToolStripItemAlignment.Right, ToolTipText = "Ctrl+E" };
        private readonly StatusStrip _statusStrip = new StatusStrip();
        private readonly ToolStripStatusLabel _statusLabel = new ToolStripStatusLabel { Spring = true, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        private readonly ToolStripProgressBar _progress = new ToolStripProgressBar { Visible = false, Minimum = 0, Maximum = 100 };
        private readonly ToolStripStatusLabel _cancelLabel = new ToolStripStatusLabel("İptal") { IsLink = true, Visible = false };
        private readonly ToolStripStatusLabel _renderLabel = new ToolStripStatusLabel();
        private readonly System.Windows.Forms.Timer _statsTimer = new System.Windows.Forms.Timer();

        private readonly PreviewView _preview = new PreviewView();
        private readonly TransportBar _transport = new TransportBar();
        private readonly TimelineView _timeline = new TimelineView();
        private readonly EffectListView _effectList = new EffectListView();
        private readonly ItemInspector _inspector = new ItemInspector();
        private TabControl _tabs;

        private CancellationTokenSource _importCts;
        private bool _importing;
        private string _videoName;

        /// <summary>Üretim: yerleşik + kullanıcı efektleri (BLL'den).</summary>
        public EditorForm() : this(EditorEffectSource.Create(), new BllEditorLibrary())
        {
        }

        /// <summary>Test/sandbox: efekt kaynağı dışarıdan verilir. library null ise preset özellikleri gizlenir (veritabanı gerekmez).</summary>
        public EditorForm(IEffectSource effects, IEditorLibrary library = null)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            _effects = effects;
            Session = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), effects);
            Player = new PreviewPlayer(effects);

            BuildLayout();
            UiTheme.Apply(this);

            _preview.Attach(Player);
            _transport.Attach(Player);
            _effectList.Attach(Session, effects, () => _transport.PlayheadMs, SeekToMs, library);
            _effectList.StatusChanged += (text, isError) => ShowStatus(text, isError);
            _inspector.Attach(Session, effects, library, ShowStatus);
            _inspector.PresetSaved += (s, e) => _effectList.ReloadPresets();
            _effectList.SelectedItemChanged += (s, e) => _inspector.SetSelection(_effectList.SelectedItemId);
            // Zaman çizgisi ↔ liste seçim senkronu: olaylar yalnız kimlik gerçekten değişince tetiklendiği için döngü olmaz
            _timeline.Attach(Session, effects, () => _transport.PlayheadMs, SeekToMs);
            _timeline.StatusChanged += (text, isError) => ShowStatus(text, isError);
            _timeline.SelectedItemChanged += (s, e) => _effectList.SelectById(_timeline.SelectedItemId);
            _effectList.SelectedItemChanged += (s, e) => _timeline.SelectById(_effectList.SelectedItemId);
            _timeline.DropRequested += OnTimelineDrop;

            Session.Changed += OnSessionChanged;
            Player.Error += OnPlayerError;
            Player.SetDocument(Session.Snapshot());

            _openButton.Click += async (s, e) => await PickAndOpenAsync();
            _undoButton.Click += (s, e) => { if (!Session.Undo()) ShowStatus("Geri alınacak bir şey yok.", false); };
            _redoButton.Click += (s, e) => { if (!Session.Redo()) ShowStatus("Yinelenecek bir şey yok.", false); };
            _pngButton.Click += async (s, e) => await PickAndSavePngAsync();
            _exportButton.Click += (s, e) => OpenExportDialog();
            _cancelLabel.Click += (s, e) => { if (_importCts != null) _importCts.Cancel(); };

            _statsTimer.Interval = 250;
            _statsTimer.Tick += (s, e) => _renderLabel.Text = Player.FramesRendered > 0
                ? "son kare " + Player.LastRenderMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms"
                : "";
            _statsTimer.Start();

            UpdateButtons();
            UpdateTitle();
        }

        public EditorSession Session { get; private set; }
        public PreviewPlayer Player { get; private set; }

        public EffectListView EffectList { get { return _effectList; } }
        public ItemInspector Inspector { get { return _inspector; } }
        /// <summary>Sağ paneldeki sekmeler: 0 = Efektler, 1 = Parametreler.</summary>
        public TabControl Tabs { get { return _tabs; } }
        public PreviewView Preview { get { return _preview; } }
        public TransportBar Transport { get { return _transport; } }
        public TimelineView Timeline { get { return _timeline; } }
        public ToolStripItem UndoButton { get { return _undoButton; } }
        public ToolStripItem RedoButton { get { return _redoButton; } }
        public string StatusText { get { return _statusLabel.Text; } }
        public bool IsImporting { get { return _importing; } }

        private void BuildLayout()
        {
            Text = TitleBase;
            KeyPreview = true;
            StartPosition = FormStartPosition.CenterScreen;
            // Başlangıç 1280x800, en küçük 960x600: UiTheme katları (K-028: formda sihirli piksel yok)
            ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 4, UiTheme.Gap * 100);
            MinimumSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 3, UiTheme.Gap * 75);

            _toolStrip.Items.AddRange(new ToolStripItem[] { _openButton, new ToolStripSeparator(), _undoButton, _redoButton, new ToolStripSeparator(), _pngButton, _exportButton });
            _toolStrip.GripStyle = ToolStripGripStyle.Hidden;
            foreach (ToolStripItem item in _toolStrip.Items) item.DisplayStyle = ToolStripItemDisplayStyle.Text;
            _undoButton.ToolTipText = "Ctrl+Z";
            _redoButton.ToolTipText = "Ctrl+Y";

            _statusStrip.Items.AddRange(new ToolStripItem[] { _statusLabel, _progress, _cancelLabel, _renderLabel });

            // Sağ panel: efektler + G07'nin geleceği "Parametreler" sekmesi
            var tabs = new TabControl { Dock = DockStyle.Right, Width = UiTheme.SidePanelWidth };
            var effectsTab = new TabPage("Efektler");
            _effectList.Dock = DockStyle.Fill;
            effectsTab.Controls.Add(_effectList);
            var paramsTab = new TabPage("Parametreler");
            _inspector.Dock = DockStyle.Fill;
            paramsTab.Controls.Add(_inspector);
            tabs.TabPages.Add(effectsTab);
            tabs.TabPages.Add(paramsTab);
            _tabs = tabs;

            _preview.Dock = DockStyle.Fill;
            var content = new Panel { Dock = DockStyle.Fill };
            content.Controls.Add(_preview);   // Fill önce
            content.Controls.Add(tabs);

            _transport.Dock = DockStyle.Bottom;

            // Zaman çizgisi önizlemenin altında, TransportBar'ın üstünde; Splitter ile büyütülebilir
            _timeline.Dock = DockStyle.Bottom;
            _timeline.Height = UiTheme.RowHeight * 8;
            var timelineSplitter = new Splitter { Dock = DockStyle.Bottom, Height = UiTheme.SmallGap, MinSize = UiTheme.RowHeight * 4 };

            // Dock sırası: Fill ilk eklenir, kenar kontrolleri sonra
            Controls.Add(content);
            Controls.Add(timelineSplitter);
            Controls.Add(_timeline);
            Controls.Add(_transport);
            Controls.Add(_statusStrip);
            Controls.Add(_toolStrip);
        }

        // ---------------------------------------------------------------- Belge değişimi

        private void OnSessionChanged(object sender, DocumentChangedEventArgs e)
        {
            Player.SetDocument(Session.Snapshot());
            _effectList.RefreshList();
            _timeline.RefreshFromDocument();
            _inspector.OnDocumentChanged();
            UpdateButtons();
        }

        private void OnPlayerError(object sender, PreviewErrorEventArgs e)
        {
            try
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => ShowStatus(e.Message, true)));
            }
            catch (InvalidOperationException) { }
        }

        private void UpdateButtons()
        {
            bool idle = !_importing;
            _openButton.Enabled = idle;
            _undoButton.Enabled = idle && Session.CanUndo;
            _redoButton.Enabled = idle && Session.CanRedo;
            _pngButton.Enabled = idle && Session.Document.Media != null;
            _exportButton.Enabled = idle && Session.Document.Media != null;
            _effectList.Enabled = idle;
            _inspector.Enabled = idle;
            _transport.Enabled = idle;
            _timeline.Enabled = idle;
        }

        /// <summary>Kütüphaneden zaman çizgisine bırakılan öğe: efekt → addEffect; preset/paket bağlantısı G10b'de.</summary>
        private void OnTimelineDrop(object sender, TimelineDropEventArgs e)
        {
            if (e.Data.Kind != TimelineDropKind.Effect)
            {
                ShowStatus("Preset ve paket bırakma yakında.", false);
                return;
            }
            if (Session.Document.Media == null) { ShowStatus("Önce bir video açın: efekt videonun üstüne eklenir.", true); return; }
            var args = new JObject { ["effect"] = e.Data.EffectRef, ["startMs"] = e.AtMs };
            if (e.Lane < Session.Document.EffectsTrack.Items.Count) args["index"] = e.Lane;
            CommandResult result = Session.Execute("addEffect", args);
            if (!result.Ok) { ShowStatus(EffectListView.ErrorText(result), true); return; }
            if (result.CreatedIds.Count > 0) _effectList.SelectById(result.CreatedIds[0]);
            ShowStatus("'" + e.Data.EffectRef + "' zaman çizgisine eklendi.", false);
        }

        private void UpdateTitle()
        {
            Text = _videoName == null ? TitleBase : TitleBase + " — " + _videoName;
        }

        private void ShowStatus(string text, bool isError)
        {
            if (text != null && text.Length > MaxStatusLength) text = text.Substring(0, MaxStatusLength) + "…";
            _statusLabel.Text = text;
            _statusLabel.ForeColor = isError ? UiTheme.Danger : UiTheme.Text;
        }

        private void SeekToMs(long ms)
        {
            Player.Seek(TimeMap.FrameAtMs(_transport.Fps, ms));
        }

        // ---------------------------------------------------------------- Video aç

        private async Task PickAndOpenAsync()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Video Aç";
                dlg.Filter = "Video dosyaları|*.mp4;*.mov;*.mkv;*.avi|Tüm dosyalar|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                await OpenVideoAsync(dlg.FileName);
            }
        }

        /// <summary>Videoyu çalışma kopyasına çevirir (arka planda, iptal edilebilir) ve editöre yükler. Hata fırlatmaz: durum çubuğuna yazar.</summary>
        public async Task OpenVideoAsync(string path)
        {
            if (_importing) return;
            _importing = true;
            _importCts = new CancellationTokenSource();
            CancellationToken ct = _importCts.Token;
            _progress.Value = 0;
            _progress.Visible = true;
            _cancelLabel.Visible = true;
            UpdateButtons();
            ShowStatus("Video hazırlanıyor: " + Path.GetFileName(path), false);

            var progress = new Progress<double>(v => _progress.Value = (int)Math.Max(0, Math.Min(100, Math.Round(v * 100))));
            try
            {
                ImportResult imported = await Task.Run(() => MediaImporter.Import(path, progress, ct), ct);
                if (IsDisposed) return;

                VideoInfo info = imported.WorkingInfo;
                long durationMs = (long)Math.Round(info.Duration.TotalMilliseconds);
                _transport.Fps = info.Fps;
                Player.Open(imported.WorkingCopyPath, info.Fps, info.DisplayWidth, info.DisplayHeight, durationMs);

                CommandResult result = Session.Execute("setMedia", new JObject
                {
                    ["path"] = imported.WorkingCopyPath,
                    ["fps"] = info.Fps.ToString(),
                    ["durationMs"] = durationMs,
                    ["width"] = info.DisplayWidth,
                    ["height"] = info.DisplayHeight
                });
                if (!result.Ok)
                {
                    ShowStatus(EffectListView.ErrorText(result), true);
                    return;
                }

                _videoName = Path.GetFileName(path);
                UpdateTitle();
                string warn = result.Warnings.Count > 0 ? " Uyarı: " + result.Warnings[0] : "";
                ShowStatus("Video açıldı: " + _videoName + " (" + info.DisplayWidth + "x" + info.DisplayHeight + ", " + info.Fps + " fps)." + warn, result.Warnings.Count > 0);
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) ShowStatus("Video açma iptal edildi.", false);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    ShowStatus("Video açılamadı: " + ex.Message, true);
                    ShowBlockingError("Video açılamadı:\n" + ex.Message);
                }
            }
            finally
            {
                _importing = false;
                if (_importCts != null) { _importCts.Dispose(); _importCts = null; }
                if (!IsDisposed)
                {
                    _progress.Visible = false;
                    _cancelLabel.Visible = false;
                    UpdateButtons();
                }
            }
        }

        /// <summary>Gerçekten engelleyici hata (video hiç açılamadı). Test alt sınıfları susturabilir.</summary>
        protected virtual void ShowBlockingError(string message)
        {
            MessageBox.Show(this, message, TitleBase, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        // ---------------------------------------------------------------- Kareyi PNG kaydet

        private async Task PickAndSavePngAsync()
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "Kareyi PNG Kaydet";
                dlg.Filter = "PNG görüntü|*.png";
                dlg.DefaultExt = "png";
                dlg.FileName = "kare_" + _transport.PlayheadMs.ToString(CultureInfo.InvariantCulture) + "ms.png";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                await SaveFramePngAsync(dlg.FileName);
            }
        }

        /// <summary>Oynatma kafasındaki kareyi TAM çözünürlükte, efektlerle PNG yazar (önizleme ile aynı Renderer).</summary>
        public async Task<RenderFrameResult> SaveFramePngAsync(string pngPath)
        {
            ProjectDocument doc = Session.Snapshot();
            if (doc.Media == null)
            {
                ShowStatus("Önce bir video açın.", true);
                return null;
            }
            long ms = Math.Min(_transport.PlayheadMs, doc.Media.DurationMs - 1);
            ShowStatus("Kare kaydediliyor…", false);
            // Kendi Renderer'ını kurup bırakan self-contained çağrı: arka planda çalışır, UI'yı kilitlemez
            RenderFrameResult r = await Task.Run(() => RenderService.RenderFrameToPng(doc, _effects, ms, pngPath));
            if (IsDisposed) return r;
            if (r.Ok) ShowStatus("Kare kaydedildi: " + pngPath + " (" + r.Width + "x" + r.Height + ")", false);
            else ShowStatus(r.Errors[0].Message + (r.Errors[0].Hint != null ? " (" + r.Errors[0].Hint + ")" : ""), true);
            return r;
        }

        // ---------------------------------------------------------------- Dışa aktar

        private void OpenExportDialog()
        {
            if (Session.Document.Media == null) return;
            if (Player.IsPlaying) Player.Pause();
            using (var dlg = new Export.ExportDialog(Session.Snapshot(), _effects, _videoName))
                dlg.ShowDialog(this);
        }

        // ---------------------------------------------------------------- Klavye ve kapanış

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!_importing)
            {
                if (keyData == (Keys.Control | Keys.Z)) { _undoButton.PerformClick(); return true; }
                if (keyData == (Keys.Control | Keys.Y)) { _redoButton.PerformClick(); return true; }
                if (keyData == (Keys.Control | Keys.E)) { _exportButton.PerformClick(); return true; }
                if (_transport.HandleKey(keyData)) return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _statsTimer.Dispose();
                Player.Dispose(); // iki kez çağrılması zararsız
            }
            base.Dispose(disposing);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (_importCts != null) _importCts.Cancel();
            _statsTimer.Stop();
            Player.Dispose();
        }
    }
}
