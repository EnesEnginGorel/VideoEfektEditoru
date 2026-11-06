using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Engine;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI.Controls;
using MyProject.UI.Editor.Project;
using MyProject.UI.Effects;
using MyProject.UI.Projects;
using MyProject.UI.Theme;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Video efekt editörü ekranı (sade, tam çalışır). İş mantığı yok: her kullanıcı eylemi bir EditorSession komutu,
    /// form yalnız komut gönderir ve belgeyi çizer. Düzen (CapCut/Resolve/Premiere ortak 4 bölgesi): solda kütüphane (LibraryPanel),
    /// ortada önizleme + oynatma çubuğu, sağda "Parametreler" (ItemInspector) ve "Liste" sekmeleri, altta zaman çizgisi.
    /// </summary>
    public class EditorForm : Form
    {
        private const string TitleBase = "Video Efekt Editörü";
        private const int MaxStatusLength = 300;
        private const int ThumbnailMaxHeight = 240;   // Projelerim kartının küçük resmi (en çok bu yükseklik)
        private const int ThumbTickMs = 250;   // oynatma kafasının durup durmadığını yoklama aralığı

        private readonly IEffectSource _effects;
        private readonly Panel _toolbar = new Panel();
        private readonly RoundButton _projectButton = new RoundButton { Text = "Proje ▾", Kind = ButtonKind.Secondary };
        private readonly ContextMenuStrip _projectMenu = new ContextMenuStrip();
        private readonly RoundButton _nameButton = new RoundButton { Kind = ButtonKind.Ghost };   // proje adı: tıkla = yeniden adlandır
        private readonly RoundButton _openButton = new RoundButton { Text = "Video Aç…", Kind = ButtonKind.Secondary };
        private readonly IconButton _saveButton = new IconButton { Glyph = IconGlyphs.Save, ToolTipText = "Kaydet (Ctrl+S) — projeyi kaydeder, video oluşturmaz" };
        private readonly IconButton _undoButton = new IconButton { Glyph = IconGlyphs.Undo, ToolTipText = "Geri al (Ctrl+Z)" };
        private readonly IconButton _redoButton = new IconButton { Glyph = IconGlyphs.Redo, ToolTipText = "Yinele (Ctrl+Y)" };
        private readonly RoundButton _pngButton = new RoundButton { Text = "Kareyi PNG Kaydet…", Kind = ButtonKind.Ghost };
        // G43-b: düzenleme şeridi oynatıcının ALTINDA, yazılı düğmeler (üst çubukta artık simge-düğme yok). İpuçları kısayolu yazar (ShortcutMap).
        private readonly EditStripButton _audioButton = new EditStripButton { Text = "Ses" };
        private readonly AudioMixerPanel _mixerPanel = new AudioMixerPanel { Dock = DockStyle.Right, Visible = false };
        // G43: zaman çizgisi araçları (birincil değil: ekranda tek birincil düğme Dışa Aktar)
        private readonly EditStripButton _addMediaButton = new EditStripButton { Text = "Medya ekle" };
        private readonly EditStripButton _splitButton = new EditStripButton { Text = "Böl" };
        private readonly EditStripButton _deleteButton = new EditStripButton { Text = "Sil" };
        private readonly EditStripButton _fitButton = new EditStripButton { Text = "Sığdır" };
        private readonly EditStripButton _shortcutsButton = new EditStripButton { Text = "Kısayollar…" };
        private readonly FlowLayoutPanel _editStrip = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        private readonly ShortcutMap _shortcuts;
        private readonly RoundButton _themeButton = new RoundButton { Kind = ButtonKind.Ghost };
        private readonly RoundButton _exportButton = new RoundButton { Text = "Video olarak dışa aktar…", Kind = ButtonKind.Primary };
        private readonly ToolTip _toolTip = new ToolTip();
        private readonly List<Splitter> _splitters = new List<Splitter>();
        private readonly StatusStrip _statusStrip = new StatusStrip();
        private readonly ToolStripStatusLabel _statusLabel = new ToolStripStatusLabel { Spring = true, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        private readonly ToolStripProgressBar _progress = new ToolStripProgressBar { Visible = false, Minimum = 0, Maximum = 100 };
        private readonly ToolStripStatusLabel _cancelLabel = new ToolStripStatusLabel("İptal") { IsLink = true, Visible = false };
        private readonly ToolStripStatusLabel _renderLabel = new ToolStripStatusLabel();
        // Kurtarma önerisi (otomatik kayıt kalmışsa): durum çubuğunda, pencere açmadan — kullanıcı sormadan açılmaz
        private readonly ToolStripStatusLabel _recoveryLabel = new ToolStripStatusLabel { Visible = false };
        private readonly ToolStripStatusLabel _recoveryOpen = new ToolStripStatusLabel("Aç") { IsLink = true, Visible = false };
        private readonly ToolStripStatusLabel _recoveryDelete = new ToolStripStatusLabel("Sil") { IsLink = true, Visible = false };
        private readonly ToolStripStatusLabel _recoveryLater = new ToolStripStatusLabel("Sonra") { IsLink = true, Visible = false };
        private readonly System.Windows.Forms.Timer _statsTimer = new System.Windows.Forms.Timer();

        private readonly PreviewView _preview = new PreviewView();
        private readonly TransportBar _transport = new TransportBar();
        private readonly TimelineView _timeline = new TimelineView();
        private readonly EffectListView _effectList = new EffectListView();
        private readonly ItemInspector _inspector = new ItemInspector();
        private readonly LibraryPanel _libraryPanel = new LibraryPanel();
        private readonly EmptyStateView _emptyView = new EmptyStateView();
        private readonly IEditorLibrary _library;
        private TabControl _tabs;
        private SegmentedTabs _rightTabs;
        private readonly List<ShaderEditorForm> _shaderEditors = new List<ShaderEditorForm>();
        private FullscreenPreviewForm _fullscreen;

        private CancellationTokenSource _importCts;
        private bool _importing;
        private string _videoName;
        private bool _statusIsError;
        private string _userEffectsSignature;   // son hazırlanan kullanıcı efektleri (OnActivated değişiklik denetimi)
        private string _openedMediaPath;        // oynatıcıda açık çalışma kopyası (belgedeki media.path değişince yeniden açılır)
        private bool _userCloseRequested;       // pencere kullanıcı tarafından kapatılıyor (X / Alt+F4): kaydedilmemiş değişiklik sorulur
        private RecoveryCandidate _recoveryOffer;
        private bool _autoNewProject;           // ana menüdeki "Video Editörü": açılınca ad sormadan yeni proje oluştur (CapCut gibi)

        // Küçük resimler: tek ThumbnailRenderer'ın sahibi form; kaynak = açık videonun bir karesi (LibraryPanel'e verilir)
        private readonly ThumbnailRenderer _thumbs;
        private readonly System.Windows.Forms.Timer _thumbTimer = new System.Windows.Forms.Timer { Interval = ThumbTickMs };
        private readonly System.Diagnostics.Stopwatch _stillWatch = new System.Diagnostics.Stopwatch();
        private long _stillFrame = -1;
        private long _sourceSetFrame = -1;   // kaynak ayarlandığında oynatma kafasının karesi: kafa buradan oynamadıkça kaynak değişmez

        /// <summary>Üretim: yerleşik + kullanıcı efektleri (BLL'den).</summary>
        /// <summary>
        /// Önizleme çizim arka ucu (varsayılan Auto: GPU varsa GPU). Test kancası: sandbox'lar CPU'ya çevirir (GL yüzeyi DrawToBitmap'te siyah çıkar,
        /// altın kareler ve ekran görüntüleri CPU'da kalır). Uygulama başında bir kez atanır.
        /// </summary>
        public static RenderBackend PreviewBackend = RenderBackend.Auto;

        public EditorForm() : this(EditorEffectSource.Create(), new BllEditorLibrary())
        {
            _autoNewProject = true;   // oturum açıksa pencere görününce yeni proje oluşturulur ("Video aç…" boş durumuyla)
        }

        /// <summary>Projelerim'den açılış: aynı editör, ama kendiliğinden yeni proje AÇMAZ (proje dosyası hemen ardından yüklenir).</summary>
        public static EditorForm CreateForProject()
        {
            return new EditorForm(EditorEffectSource.Create(), new BllEditorLibrary());
        }

        /// <summary>Projelerim servisi açık mı: oturum var ve kütüphane (veritabanı) bağlı.</summary>
        private bool CatalogUsable { get { return _library != null && CurrentSession.UserId.HasValue; } }

        /// <summary>"Yeni proje" penceresi (menüdeki Yeni); iptal → null. Testte değiştirilir.</summary>
        public Func<NewProjectChoice> AskNewProject { get; set; }

        /// <summary>Ad sorusu (başlık, etiket, ilk metin → yeni metin ya da iptal=null). Testte değiştirilir.</summary>
        public Func<string, string, string, string> AskName { get; set; }

        /// <summary>Test/sandbox: efekt kaynağı dışarıdan verilir. library null ise preset özellikleri gizlenir (veritabanı gerekmez).</summary>
        public EditorForm(IEffectSource effects, IEditorLibrary library = null)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            _effects = effects;
            _library = library;
            Session = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), effects);
            Project = new ProjectController(Session, this, ImportWithProgressAsync, ShowStatus, null);
            Project.StateChanged += (s, e) => UpdateTitle();
            if (library != null) Project.Catalog = new ProjectService();   // oturum yoksa kullanılmaz (ProjectController.CatalogUsable)
            Project.ThumbnailRenderer = (doc, ms, png) => RenderService.RenderFrameToPng(doc, _effects, ms, png, ThumbnailMaxHeight).Ok;
            Project.PlayheadMs = () => _transport.PlayheadMs;
            Project.RestorePlayhead = ms => { if (Session.Document.Media != null && ms > 0) SeekToMs(Math.Min(ms, Session.Document.Media.DurationMs - 1)); };
            AskNewProject = () => NewProjectDialog.Ask(this, Project.Catalog);
            AskName = (title, label, initial) => ProjectPrompts.AskText(this, title, label, initial, ProjectService.MaxNameLength);
            Player = new PreviewPlayer(effects, PreviewPlayer.DefaultAudioOutput, PreviewBackend);   // GPU varsa GPU (G54), yoksa/hatada CPU
            _thumbs = new ThumbnailRenderer(effects);   // kütüphane kartlarının küçük resimleri; form kapanınca bırakılır

            _shortcuts = ShortcutMap.Load();   // kullanıcının shortcuts.json'u (yoksa varsayılanlar; bozuksa varsayılan + uyarı)
            _timeline.Shortcuts = _shortcuts;
            _shortcuts.Changed += (s, e) => UpdateShortcutTips();
            BuildLayout();
            UpdateShortcutTips();
            if (_shortcuts.LoadWarning != null) ShowStatus(_shortcuts.LoadWarning, true);
            ApplyShellTheme();
            UiTheme.Apply(this);
            UiTheme.ThemeChanged += OnThemeChanged;

            _preview.Attach(Player);
            _transport.Attach(Player);
            _effectList.Attach(Session, effects, () => _transport.PlayheadMs, SeekToMs, library);
            _effectList.StatusChanged += (text, isError) => ShowStatus(text, isError);
            _inspector.Attach(Session, effects, library, ShowStatus);
            _mixerPanel.Attach(Session, Player, (text, isError) => ShowStatus(text, isError));
            _audioButton.Click += (s, e) => ToggleMixerPanel();
            _inspector.AttachPreview(Player, () => _transport.PlayheadMs, SeekToMs);   // "Göster" süpürmesi yalnız önizlemeye yazar
            _inspector.PresetSaved += (s, e) => { _effectList.ReloadPresets(); _libraryPanel.Reload(); };
            _libraryPanel.Attach(effects, library, _thumbs);
            _libraryPanel.Activated += (s, e) => PlaceFromLibrary(e.Data, _transport.PlayheadMs, null);
            _libraryPanel.NewEffectRequested += (s, e) => OpenShaderEditor(EffectTemplates.NewEffectText(UserCodes()), null);
            _libraryPanel.EditEffectRequested += (s, effectRef) => EditEffectCode(effectRef);
            _libraryPanel.CopyEffectRequested += (s, effectRef) => CopyEffectCode(effectRef);
            _effectList.SelectedItemChanged += (s, e) => _inspector.SetSelection(_effectList.SelectedItemId);
            // Zaman çizgisi ↔ liste seçim senkronu: olaylar yalnız kimlik gerçekten değişince tetiklendiği için döngü olmaz
            _timeline.Attach(Session, effects, () => _transport.PlayheadMs, SeekToMs);
            _timeline.StatusChanged += (text, isError) => ShowStatus(text, isError);
            _timeline.SelectedItemChanged += (s, e) => _effectList.SelectById(_timeline.SelectedItemId);
            _effectList.SelectedItemChanged += (s, e) => _timeline.SelectById(_effectList.SelectedItemId);
            _timeline.DropRequested += (s, e) => PlaceFromLibrary(e.Data, e.AtMs, e.Lane);
            _timeline.FilesDropped += async (s, e) => await OnTimelineFilesDroppedAsync(e);
            _addMediaButton.Click += async (s, e) => await PickAndAddMediaAsync();
            _splitButton.Click += (s, e) => _timeline.SplitSelectedAtPlayhead();
            _deleteButton.Click += (s, e) => { if (!_timeline.DeleteSelection()) ShowStatus("Silmek için zaman çizgisinde bir öğe (ya da keyframe) seçin.", true); };
            _fitButton.Click += (s, e) => _timeline.FitToProject();
            _shortcutsButton.Click += (s, e) => OpenShortcutsDialog();

            Session.Changed += OnSessionChanged;
            Player.Error += OnPlayerError;
            Player.AudioNotice += OnPlayerAudioNotice;
            _transport.FullscreenRequested += (s, e) => ToggleFullscreen();
            _preview.SurfaceDoubleClick += (s, e) => ToggleFullscreen();
            _userEffectsSignature = UserEffectsSignature();
            Player.SetDocument(Session.Snapshot());

            _projectMenu.Opening += (s, e) => RebuildProjectMenu();
            _projectButton.Click += (s, e) => _projectMenu.Show(_projectButton, new System.Drawing.Point(0, _projectButton.Height));
            _recoveryOpen.Click += async (s, e) => await AnswerRecoveryAsync(RecoveryAnswer.Open);
            _recoveryDelete.Click += async (s, e) => await AnswerRecoveryAsync(RecoveryAnswer.Delete);
            _recoveryLater.Click += async (s, e) => await AnswerRecoveryAsync(RecoveryAnswer.Later);
            _openButton.Click += async (s, e) => await PickAndOpenAsync();
            _emptyView.OpenRequested += async (s, e) => await PickAndOpenAsync();
            _undoButton.Click += (s, e) => { if (!Session.Undo()) ShowStatus("Geri alınacak bir şey yok.", false); };
            _redoButton.Click += (s, e) => { if (!Session.Redo()) ShowStatus("Yinelenecek bir şey yok.", false); };
            _pngButton.Click += async (s, e) => await PickAndSavePngAsync();
            _exportButton.Click += (s, e) => OpenExportDialog();
            _saveButton.Click += (s, e) => Project.Save();
            _nameButton.Click += (s, e) => RenameProjectFromUi();
            _themeButton.Click += (s, e) => UiTheme.SetTheme(UiTheme.Current == ThemeKind.Dark ? ThemeKind.Light : ThemeKind.Dark);
            _cancelLabel.Click += (s, e) => { if (_importCts != null) _importCts.Cancel(); };
            _thumbTimer.Tick += (s, e) => UpdateThumbnailSource();
            _thumbTimer.Start();

            _statsTimer.Interval = 250;
            _statsTimer.Tick += (s, e) => _renderLabel.Text = Player.FramesRendered > 0
                ? "son kare " + Player.LastRenderMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms"
                : "";
            _statsTimer.Start();

            UpdateButtons();
            UpdateTitle();
        }

        public EditorSession Session { get; private set; }
        /// <summary>Proje dosyası iş akışı (kaydet/aç, kirli durum, otomatik kayıt, dış değişiklik).</summary>
        public ProjectController Project { get; private set; }
        /// <summary>Araç şeridindeki "Proje" düğmesi ve açılır menüsü (test/tanı için).</summary>
        public Button ProjectButton { get { return _projectButton; } }
        public ContextMenuStrip ProjectMenu { get { return _projectMenu; } }
        /// <summary>Durum çubuğunda gösterilen kurtarma önerisi (yoksa null).</summary>
        public RecoveryCandidate RecoveryOffer { get { return _recoveryOffer; } }
        public PreviewPlayer Player { get; private set; }

        public EffectListView EffectList { get { return _effectList; } }
        public ItemInspector Inspector { get { return _inspector; } }
        /// <summary>Sağ paneldeki sekmeler: 0 = Parametreler (varsayılan), 1 = Liste.</summary>
        public TabControl Tabs { get { return _tabs; } }
        public LibraryPanel Library { get { return _libraryPanel; } }
        /// <summary>Editörün efekt kaynağı (kullanıcı efektleri kaydedilince kendiliğinden güncellenir).</summary>
        public IEffectSource EffectSource { get { return _effects; } }
        /// <summary>En son açılan shader editörü penceresi (yoksa null).</summary>
        public ShaderEditorForm LastShaderEditor { get { return _shaderEditors.LastOrDefault(); } }
        /// <summary>Önizleme boşken görünen yönlendirme metni (görünmüyorsa null).</summary>
        public string EmptyPreviewText { get { return _emptyView.Visible ? _emptyView.Title : null; } }
        public PreviewView Preview { get { return _preview; } }
        public TransportBar Transport { get { return _transport; } }
        public TimelineView Timeline { get { return _timeline; } }
        public IconButton UndoButton { get { return _undoButton; } }
        /// <summary>Araç şeridindeki Ses düğmesi (G42): ses karıştırıcı panelini açar/kapatır.</summary>
        public EditStripButton AudioButton { get { return _audioButton; } }
        /// <summary>Ses karıştırıcı paneli (G42; başta kapalı).</summary>
        public AudioMixerPanel MixerPanel { get { return _mixerPanel; } }
        /// <summary>Ses panelini aç/kapat (düğmenin Checked durumu panelle birlikte gider).</summary>
        public void ToggleMixerPanel()
        {
            _mixerPanel.Visible = !_mixerPanel.Visible;
            _audioButton.Checked = _mixerPanel.Visible;
        }
        public IconButton RedoButton { get { return _redoButton; } }
        /// <summary>Üst araç şeridindeki tema düğmesi (metin: şimdiki temanın adı).</summary>
        public Button ThemeButton { get { return _themeButton; } }
        public string StatusText { get { return _statusLabel.Text; } }
        /// <summary>Üst araç şeridi ve düğmeleri (test/tanı için).</summary>
        public Control Toolbar { get { return _toolbar; } }
        public Button OpenButton { get { return _openButton; } }
        /// <summary>Araç şeridindeki görünür Kaydet düğmesi (projeyi kaydeder, video oluşturmaz).</summary>
        public IconButton SaveButton { get { return _saveButton; } }
        /// <summary>Araç şeridindeki proje adı (tıkla = yeniden adlandır).</summary>
        public Button NameButton { get { return _nameButton; } }
        public Button ExportButton { get { return _exportButton; } }
        /// <summary>Küçük resim çizicisi (tek örnek; form kapanınca bırakılır). Test/tanı için.</summary>
        public ThumbnailRenderer Thumbnails { get { return _thumbs; } }
        public bool IsImporting { get { return _importing; } }

        private void BuildLayout()
        {
            Text = TitleBase;
            KeyPreview = true;
            StartPosition = FormStartPosition.CenterScreen;
            // Başlangıç 1280x800, en küçük 960x600: UiTheme katları (K-028: formda sihirli piksel yok)
            ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 4, UiTheme.Gap * 100);
            MinimumSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 3, UiTheme.Gap * 75);

            BuildToolbar();

            _statusStrip.Items.AddRange(new ToolStripItem[] { _statusLabel, _recoveryLabel, _recoveryOpen, _recoveryDelete, _recoveryLater, _progress, _cancelLabel, _renderLabel });
            ThemeToolStripRenderer.Style(_statusStrip);
            ThemeToolStripRenderer.Style(_projectMenu);
            RebuildProjectMenu();

            // Sağ panel: parametreler (varsayılan) + belgedeki efektlerin sıralı listesi. Sekme başlıkları Windows'un değil
            // SegmentedTabs'ın; asıl TabControl (testler TabPages kullanıyor) başlıksızdır ve SelectedIndex iki yönlü eşlenir.
            var tabs = new HeaderlessTabControl { Dock = DockStyle.Fill };
            var paramsTab = new TabPage("Parametreler");
            _inspector.Dock = DockStyle.Fill;
            paramsTab.Controls.Add(_inspector);
            var listTab = new TabPage("Liste");
            _effectList.Dock = DockStyle.Fill;
            listTab.Controls.Add(_effectList);
            tabs.TabPages.Add(paramsTab);
            tabs.TabPages.Add(listTab);
            _tabs = tabs;

            _rightTabs = new SegmentedTabs { Dock = DockStyle.Fill, AccessibleName = "Sağ panel sekmeleri" };
            _rightTabs.Items.Add("Parametreler");
            _rightTabs.Items.Add("Liste");
            tabs.SelectedIndex = 0;          // TabControl tutamak oluşmadan -1 verebilir: iki yanı açıkça 0'a eşitle
            _rightTabs.SelectedIndex = 0;
            _rightTabs.SelectedIndexChanged += (s, e) => { if (_tabs.SelectedIndex != _rightTabs.SelectedIndex) _tabs.SelectedIndex = _rightTabs.SelectedIndex; };
            tabs.SelectedIndexChanged += (s, e) => { if (_rightTabs.SelectedIndex != _tabs.SelectedIndex) _rightTabs.SelectedIndex = _tabs.SelectedIndex; };
            int tabBarHeight = UiTheme.ControlHeight + 2 * (UiTheme.FocusRingWidth + UiTheme.FocusRingGap);
            var tabBar = new Panel { Dock = DockStyle.Top, Height = tabBarHeight + UiTheme.Space2 * 2, Padding = new Padding(UiTheme.Space2) };
            tabBar.Controls.Add(_rightTabs);
            var rightPanel = new Panel { Dock = DockStyle.Right, Width = UiTheme.SidePanelWidth, BackColor = UiTheme.Surface };
            rightPanel.Controls.Add(tabs);
            rightPanel.Controls.Add(tabBar);

            // Orta: önizleme (video yokken boş durum) + oynatma çubuğu
            _emptyView.Dock = DockStyle.Fill;
            _preview.Dock = DockStyle.Fill;
            var previewHost = new Panel { Dock = DockStyle.Fill };
            previewHost.Controls.Add(_preview);
            previewHost.Controls.Add(_emptyView);
            _transport.Dock = DockStyle.Bottom;
            var center = new Panel { Dock = DockStyle.Fill };
            center.Controls.Add(previewHost);
            center.Controls.Add(_transport);
            BuildEditStrip();
            center.Controls.Add(_editStrip);   // sonradan eklenen kenar en dışta: oynatma çubuğunun HEMEN ALTINDA

            // Üst bölge: sol kütüphane | orta | sağ sekmeler. Dock sırası: Fill ilk eklenir, sonradan eklenen kenar önce yer alır;
            // her Splitter, boyutlandırdığı panelin hemen içinde durur.
            _libraryPanel.Dock = DockStyle.Left;
            _libraryPanel.Width = UiTheme.SidePanelWidth;
            var leftSplitter = NewSplitter(DockStyle.Left, UiTheme.SidePanelWidth / 2);
            var rightSplitter = NewSplitter(DockStyle.Right, UiTheme.SidePanelWidth / 2);
            var upper = new Panel { Dock = DockStyle.Fill };
            upper.Controls.Add(center);
            upper.Controls.Add(_mixerPanel);   // sağ panelin hemen solunda; başta gizli, Ses düğmesi açar
            upper.Controls.Add(rightSplitter);
            upper.Controls.Add(rightPanel);
            upper.Controls.Add(leftSplitter);
            upper.Controls.Add(_libraryPanel);

            // Alt: zaman çizgisi tam genişlik; Splitter ile yüksekliği ayarlanır
            _timeline.Dock = DockStyle.Bottom;
            _timeline.Height = UiTheme.RowHeight * 11;   // çok izli: birkaç iz görünür, fazlası dikey kayar
            var timelineSplitter = NewSplitter(DockStyle.Bottom, UiTheme.RowHeight * 4);

            Controls.Add(upper);
            Controls.Add(timelineSplitter);
            Controls.Add(_timeline);
            Controls.Add(_statusStrip);
            Controls.Add(_toolbar);

            // Video dosyası forma / önizlemeye sürüklenebilir: bırakmayı kabul eden her kontrol aynı yola gider
            AllowDrop = true;
            foreach (Control c in new Control[] { center, previewHost, _preview, _preview.Surface, _emptyView, _emptyView.OpenButton })
            {
                c.AllowDrop = true;
                c.DragEnter += (s, e) => AcceptVideoFile(e);
                c.DragOver += (s, e) => AcceptVideoFile(e);
                c.DragDrop += (s, e) => DropVideoFile(e);
            }
        }

        /// <summary>Üst araç şeridi: Surface zeminli, solda Video Aç / Geri Al / Yinele / PNG / tema, sağda birincil Dışa Aktar.</summary>
        private void BuildToolbar()
        {
            _toolbar.Dock = DockStyle.Top;
            _toolbar.Height = UiTheme.ToolbarHeight;
            _toolbar.BackColor = UiTheme.Surface;
            _toolbar.Padding = new Padding(UiTheme.Space3, UiTheme.Space2, UiTheme.Space3, UiTheme.Space2);

            _projectButton.AccessibleName = "Proje menüsü";
            _openButton.AccessibleName = "Video aç";
            _pngButton.AccessibleName = "Kareyi PNG kaydet";
            _themeButton.AccessibleName = "Temayı değiştir";
            _exportButton.AccessibleName = "Video olarak dışa aktar";
            _nameButton.AccessibleName = "Proje adı";
            _toolTip.SetToolTip(_nameButton, "Projeyi yeniden adlandır");
            _toolTip.SetToolTip(_projectButton, "Yeni, Aç (Ctrl+O), Kaydet (Ctrl+S), Farklı Kaydet (Ctrl+Shift+S), Son projeler");
            _toolTip.SetToolTip(_exportButton, "MP4 video dosyası oluşturur; projeyi kaydetmez (Ctrl+E)");
            _themeButton.Text = ThemeButtonText(ThemeKind.Dark);   // en uzun metne göre genişlik; ApplyShellTheme gerçeğini yazar
            int themeW = ButtonWidthFor(ThemeButtonText(ThemeKind.Dark));
            themeW = Math.Max(themeW, ButtonWidthFor(ThemeButtonText(ThemeKind.Light)));

            UpdateNameButton();
            foreach (RoundButton b in new[] { _projectButton, _openButton, _pngButton, _exportButton })
                b.Size = new System.Drawing.Size(ButtonWidthFor(b.Text), UiTheme.ControlHeight);   // Geri al / Yinele: kare simge (IconButton)
            _themeButton.Size = new System.Drawing.Size(themeW, UiTheme.ControlHeight);

            var left = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            var right = new FlowLayoutPanel
            {
                Dock = DockStyle.Right, FlowDirection = FlowDirection.LeftToRight, WrapContents = false,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            foreach (RoundButton b in new[] { _projectButton, _nameButton, _openButton, _saveButton, _undoButton, _redoButton, _pngButton })
            {
                b.Margin = new Padding(0, 0, UiTheme.Space1, 0);
                left.Controls.Add(b);
            }
            _projectButton.Margin = new Padding(0, 0, UiTheme.Space1, 0);
            _saveButton.Margin = new Padding(0, 0, UiTheme.Space1, 0);
            _openButton.Margin = new Padding(0, 0, UiTheme.Space4, 0);   // "Video Aç…" ile düzenleme düğmeleri arasında ayrım
            _undoButton.Margin = new Padding(0, 0, 0, 0);
            _redoButton.Margin = new Padding(0, 0, UiTheme.Space4, 0);
            _themeButton.Margin = new Padding(0, 0, UiTheme.Space2, 0);
            _exportButton.Margin = new Padding(0);
            right.Controls.Add(_themeButton);
            right.Controls.Add(_exportButton);
            _toolbar.Controls.Add(left);
            _toolbar.Controls.Add(right);
        }

        /// <summary>Düzenleme şeridi: Medya ekle · Böl · Sil · Sığdır · Ses · Kısayollar… (hepsi ikincil; birincil düğme sayısı artmaz).</summary>
        private void BuildEditStrip()
        {
            _editStrip.Height = UiTheme.ControlHeight + UiTheme.Space2 * 2;
            _editStrip.BackColor = UiTheme.Surface;
            _editStrip.Padding = new Padding(UiTheme.Space2, UiTheme.Space2, UiTheme.Space2, UiTheme.Space2);
            var names = new[]
            {
                new KeyValuePair<EditStripButton, string>(_addMediaButton, "Medya ekle"),
                new KeyValuePair<EditStripButton, string>(_splitButton, "Böl"),
                new KeyValuePair<EditStripButton, string>(_deleteButton, "Sil"),
                new KeyValuePair<EditStripButton, string>(_fitButton, "Sığdır"),
                new KeyValuePair<EditStripButton, string>(_audioButton, "Ses"),
                new KeyValuePair<EditStripButton, string>(_shortcutsButton, "Kısayollar…")
            };
            foreach (var kv in names)
            {
                EditStripButton b = kv.Key;
                b.AccessibleName = kv.Value;
                b.Size = new System.Drawing.Size(ButtonWidthFor(kv.Value), UiTheme.ControlHeight);
                b.Margin = new Padding(0, 0, UiTheme.Space1, 0);
                _editStrip.Controls.Add(b);
            }
            _audioButton.Margin = new Padding(UiTheme.Space4, 0, UiTheme.Space1, 0);   // zaman çizgisi düğmeleri ile panel düğmeleri arasında ayrım
        }

        /// <summary>Düğme ipuçları kısayol tablosundan (kullanıcı kısayolu değiştirince yenilenir).</summary>
        private void UpdateShortcutTips()
        {
            _toolTip.SetToolTip(_addMediaButton, _shortcuts.TipFor(ShortcutMap.AddMedia, "Medya ekle: video, ses ya da görsel oynatma kafasına eklenir"));
            _toolTip.SetToolTip(_splitButton, _shortcuts.TipFor(ShortcutMap.Split, "Böl: seçili klibi (seçim yoksa kafa altındakini) oynatma kafasında ikiye böler"));
            _toolTip.SetToolTip(_deleteButton, _shortcuts.TipFor(ShortcutMap.Delete, "Sil: seçili öğe(ler)i siler") + "; dalgalı sil " + _shortcuts.Describe(ShortcutMap.RippleDelete) + " (sağdakiler boşluk kadar sola kayar)");
            _toolTip.SetToolTip(_fitButton, _shortcuts.TipFor(ShortcutMap.Fit, "Sığdır: tüm projeyi zaman çizgisine sığdırır"));
            _toolTip.SetToolTip(_audioButton, "Ses karıştırıcı: iz düzeyi, sessiz, solo");
            _toolTip.SetToolTip(_shortcutsButton, "Kısayol listesi; istediğiniz tuşu değiştirebilirsiniz");
        }

        /// <summary>"Kısayollar…": kısayol listesi penceresi (her değişiklik anında shortcuts.json'a yazılır).</summary>
        public void OpenShortcutsDialog()
        {
            using (var dlg = new ShortcutsDialog(_shortcuts))
                dlg.ShowDialog(this);
        }

        private static int ButtonWidthFor(string text)
        {
            return Math.Max(UiTheme.ButtonWidth * 3 / 4,
                System.Windows.Forms.TextRenderer.MeasureText(text, UiTheme.BodyFont).Width + 2 * UiTheme.Space4);
        }

        private static string ThemeButtonText(ThemeKind kind)
        {
            return kind == ThemeKind.Dark ? "Koyu tema" : "Açık tema";
        }

        private Splitter NewSplitter(DockStyle dock, int minSize)
        {
            var sp = new Splitter { Dock = dock, MinSize = minSize, BackColor = UiTheme.Border };
            if (dock == DockStyle.Bottom || dock == DockStyle.Top) sp.Height = UiTheme.SplitterThickness;
            else sp.Width = UiTheme.SplitterThickness;
            _splitters.Add(sp);
            return sp;
        }

        /// <summary>Tema değişince yeniden boyanması gereken, UiTheme.Apply'ın rolünü bilmediği parçalar (bölücüler, durum çubuğu, tema düğmesi).</summary>
        private void ApplyShellTheme()
        {
            foreach (Splitter sp in _splitters) sp.BackColor = UiTheme.Border;
            _toolbar.BackColor = UiTheme.Surface;
            _cancelLabel.LinkColor = UiTheme.Accent;
            _cancelLabel.ActiveLinkColor = UiTheme.AccentHover;
            foreach (ToolStripStatusLabel link in new[] { _recoveryOpen, _recoveryDelete, _recoveryLater })
            {
                link.LinkColor = UiTheme.Accent;
                link.ActiveLinkColor = UiTheme.AccentHover;
            }
            _recoveryLabel.ForeColor = UiTheme.Warning;
            _statusLabel.ForeColor = _statusIsError ? UiTheme.Danger : UiTheme.Text;
            _themeButton.Text = ThemeButtonText(UiTheme.Current);
            _toolTip.SetToolTip(_themeButton, UiTheme.Current == ThemeKind.Dark ? "Açık temaya geç" : "Koyu temaya geç");
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            ApplyShellTheme();
            _statusStrip.Invalidate();
        }

        // ---------------------------------------------------------------- Küçük resim kaynağı (açık videonun karesi)

        /// <summary>Kütüphane kartlarındaki küçük resimlerin üzerinde çizildiği an (ms); video yoksa -1. Test/tanı için.</summary>
        public long ThumbnailSourceAtMs
        {
            get { ThumbnailSource s = _libraryPanel.ThumbnailSourceNow; return s == null ? -1 : s.AtMs; }
        }

        private void SetThumbnailSourceAt(long atMs)
        {
            MediaRef media = Session.Document.Media;
            if (media == null) return;
            // Son kareye yakın bir an istenirse ffmpeg kare bulamayabilir: iki kare payı bırak
            long lastSafe = Math.Max(0, media.DurationMs - 2000L * _transport.Fps.Den / Math.Max(1, _transport.Fps.Num));
            _sourceSetFrame = Player.TargetFrame;
            _stillFrame = _sourceSetFrame;
            _stillWatch.Restart();
            _libraryPanel.SetThumbnailSource(new ThumbnailSource
            {
                VideoPath = media.Path,
                Fps = _transport.Fps,
                AtMs = Math.Max(0, Math.Min(atMs, lastSafe)),
                MediaWidth = media.Width,
                MediaHeight = media.Height
            });
        }

        /// <summary>
        /// Video açılınca kaynak an = min(1000 ms, süre/3). Sonra oynatma kafası DURURKEN ≥ 1 sn aynı yerde kalırsa ve önceki
        /// kaynaktan ≥ 500 ms uzaktaysa kaynak o an olur. Oynarken kaynak DEĞİŞMEZ (kartlar oynatma sırasında titremesin).
        /// </summary>
        private void UpdateThumbnailSource()
        {
            if (IsDisposed || Session.Document.Media == null || _libraryPanel.ThumbnailSourceNow == null) return;
            long frame = Player.TargetFrame;
            if (Player.IsPlaying || frame != _stillFrame)
            {
                _stillFrame = frame;
                _stillWatch.Restart();   // hareket var: bekleme sayacı baştan
                return;
            }
            if (frame == _sourceSetFrame) return;   // kafa kaynak ayarlandığı yerden kıpırdamadı (ör. video yeni açıldı)
            if (_stillWatch.ElapsedMilliseconds < UiTheme.ThumbStillSeconds * 1000L) return;
            long ms = _transport.PlayheadMs;
            if (Math.Abs(ms - _libraryPanel.ThumbnailSourceNow.AtMs) < UiTheme.ThumbSourceMinDistanceMs) return;
            SetThumbnailSourceAt(ms);
        }

        // ---------------------------------------------------------------- Belge değişimi

        private void OnSessionChanged(object sender, DocumentChangedEventArgs e)
        {
            SyncPlayerMedia();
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

        /// <summary>Ses aygıtı yok: bilgi (hata değil), görüntü sessiz oynar.</summary>
        private void OnPlayerAudioNotice(object sender, PreviewErrorEventArgs e)
        {
            try
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => ShowStatus(e.Message, false)));
            }
            catch (InvalidOperationException) { }
        }

        // ---------------------------------------------------------------- Tam ekran önizleme

        /// <summary>Açık tam ekran penceresi (yoksa null). Test/tanı için.</summary>
        public FullscreenPreviewForm Fullscreen { get { return _fullscreen; } }

        /// <summary>F, önizlemeye çift tık ya da "Tam ekran": video açıksa formun bulunduğu ekranda tam ekran önizleme açar/kapatır.</summary>
        public void ToggleFullscreen()
        {
            if (_fullscreen != null) { _fullscreen.Close(); return; }
            if (Session.Document.Media == null || _importing) return;
            var fs = new FullscreenPreviewForm(Player, _transport.Fps, Screen.FromControl(this));
            fs.FormClosed += (s, e) =>
            {
                _fullscreen = null;
                if (!IsDisposed) Activate();   // klavye kısayolları yeniden editöre gelsin
            };
            _fullscreen = fs;
            fs.Show(this);
            fs.Activate();
        }

        private void UpdateButtons()
        {
            bool idle = !_importing;
            _projectButton.Enabled = idle;
            _openButton.Enabled = idle;
            _saveButton.Enabled = idle;
            _undoButton.Enabled = idle && Session.CanUndo;
            _redoButton.Enabled = idle && Session.CanRedo;
            _pngButton.Enabled = idle && Session.Document.Media != null;
            _exportButton.Enabled = idle && Session.Document.Media != null;
            _effectList.Enabled = idle;
            _inspector.Enabled = idle;
            _transport.Enabled = idle;
            _timeline.Enabled = idle;
            _addMediaButton.Enabled = idle;
            _splitButton.Enabled = idle;
            _deleteButton.Enabled = idle;
            _fitButton.Enabled = idle;
            _shortcutsButton.Enabled = idle;
            _audioButton.Enabled = idle;
            // Üst üste bindirmek yerine biri gösterilir (SKControl'ün üstüne çizilen etiket yazdırma/ekran görüntüsünde kayboluyordu)
            bool noVideo = Session.Document.Media == null;
            _emptyView.Visible = noVideo;
            _preview.Visible = !noVideo;
        }

        /// <summary>
        /// Kütüphane öğesini belgeye koyar (çift tık: oynatma kafasına; bırakma: bırakılan ana/satıra). Hepsi tek EditorSession komutu:
        /// efekt/preset → addEffect, paket → placePack (hepsi ya da hiçbiri → tek Geri Al).
        /// </summary>
        private void PlaceFromLibrary(TimelineDropData data, long atMs, int? lane)
        {
            if (data == null) return;
            if (Session.Document.Media == null) { ShowStatus("Önce bir video açın.", true); return; }

            string command;
            JObject args;
            string okText;
            switch (data.Kind)
            {
                case TimelineDropKind.Effect:
                    command = "addEffect";
                    args = new JObject { ["effect"] = data.EffectRef, ["startMs"] = atMs };
                    okText = "'" + data.Title + "' " + Seconds(atMs) + " sn'ye eklendi.";
                    break;

                case TimelineDropKind.Preset:
                    PresetChoice preset = FindPreset(data.PresetId);
                    if (preset == null) return;
                    command = "addEffect";
                    args = EffectListView.PresetArgs(preset, atMs);   // Liste sekmesindeki Uygula ile aynı kod yolu
                    okText = "'" + preset.Name + "' preseti " + Seconds(atMs) + " sn'ye eklendi.";
                    break;

                case TimelineDropKind.Pack:
                    if (_library == null) { ShowStatus("Kütüphane bu modda kapalı: paket yerleştirilemez.", true); return; }
                    DataResult<JObject> placement;
                    try { placement = _library.GetPackPlacement(data.PackId); }
                    catch (Exception ex) { ShowStatus("Paket okunamadı: " + ex.Message, true); return; }
                    if (!placement.Success) { ShowStatus(placement.Message, true); return; }
                    command = "placePack";
                    args = (JObject)placement.Data.DeepClone();
                    args["atMs"] = atMs;   // paket öğeleri belgenin SONUNA eklenir; satır (lane) yok sayılır
                    lane = null;
                    int count = args["items"] is JArray ? ((JArray)args["items"]).Count : 0;
                    okText = data.Title + " paketi " + Seconds(atMs) + " sn'ye yerleştirildi (" + count + " efekt)";
                    break;

                default:
                    return;
            }

            // Bırakılan satır zincirde varsa öğe o sıraya girer (yoksa sona)
            if (lane.HasValue && lane.Value < Session.Document.EffectsTrack.Items.Count) args["index"] = lane.Value;
            CommandResult result = Session.Execute(command, args);
            if (!result.Ok) { ShowStatus(EffectListView.ErrorText(result), true); return; }
            if (result.CreatedIds.Count > 0) _effectList.SelectById(result.CreatedIds[0]);
            ShowStatus(okText, false);
        }

        private PresetChoice FindPreset(int presetId)
        {
            if (_library == null) { ShowStatus("Kütüphane bu modda kapalı: preset eklenemedi.", true); return null; }
            try
            {
                foreach (PresetChoice p in _library.GetPresets()) if (p.PresetId == presetId) return p;
            }
            catch (Exception ex)
            {
                ShowStatus("Presetler okunamadı: " + ex.Message, true);
                return null;
            }
            ShowStatus("Preset bulunamadı (silinmiş olabilir); kütüphane listesi yenilendi.", true);
            _libraryPanel.Reload();
            return null;
        }

        private static string Seconds(long ms)
        {
            return (ms / 1000.0).ToString("0.000", CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------------- Video dosyası sürükle-bırak

        private static readonly string[] VideoExtensions = { ".mp4", ".mov", ".mkv", ".avi" };

        private static string[] FilesOf(DragEventArgs e)
        {
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            return e.Data.GetData(DataFormats.FileDrop) as string[];
        }

        private static void AcceptVideoFile(DragEventArgs e)
        {
            e.Effect = FilesOf(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private async void DropVideoFile(DragEventArgs e)
        {
            string[] files = FilesOf(e);
            if (files == null || files.Length == 0) return;
            string path = files[0];
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (ext == ProjectController.Extension)
            {
                await RunProjectActionAsync(() => Project.OpenPathAsync(path));   // .vfxproj bırakmak = Aç
                return;
            }
            if (Array.IndexOf(VideoExtensions, ext) < 0)
            {
                ShowStatus("'" + Path.GetFileName(path) + "' açılamadı: desteklenen video türleri " + string.Join(", ", VideoExtensions) + ", proje dosyası " + ProjectController.Extension + ".", true);
                return;
            }
            await OpenVideoAsync(path);   // hata fırlatmaz: durum çubuğuna yazar
        }

        protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); AcceptVideoFile(e); }
        protected override void OnDragOver(DragEventArgs e) { base.OnDragOver(e); AcceptVideoFile(e); }
        protected override void OnDragDrop(DragEventArgs e) { base.OnDragDrop(e); DropVideoFile(e); }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            // Presetlerim/Paketlerim/Efektlerim ekranlarında değişiklik olmuş olabilir: editöre dönünce kütüphane yenilenir
            if (!_importing)
            {
                SyncUserEffects();
                _libraryPanel.Reload();
            }
        }

        /// <summary>
        /// Kullanıcı efektlerini yeniden okur; efektler GERÇEKTEN değiştiyse (kodlar ya da SkSL metinleri) önizlemeyi yeni
        /// kodla yeniden hazırlatır. Değişmediyse hiçbir şey yapmaz: her pencere etkinleşmesinde yeniden hazırlama olmasın.
        /// Dönüş: yeniden hazırlama istendi mi.
        /// </summary>
        public bool SyncUserEffects()
        {
            if (_library != null) EditorEffectSource.ReloadUserEffects();
            string signature = UserEffectsSignature();
            if (signature == _userEffectsSignature) return false;
            _userEffectsSignature = signature;
            Player.SetDocument(Session.Snapshot());
            return true;
        }

        /// <summary>Kullanıcı efektlerinin imzası: "user/" kodları (sıralı) + her birinin SkSL metni.</summary>
        private string UserEffectsSignature()
        {
            var sb = new System.Text.StringBuilder();
            foreach (string code in _effects.Codes.Where(c => c.StartsWith("user/", StringComparison.Ordinal)).OrderBy(c => c, StringComparer.Ordinal))
            {
                var d = _effects.Resolve(code);
                sb.Append(code).Append('\u0001').Append(d == null ? "" : d.Sksl).Append('\u0002');
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- Shader editörü (kendi efektini yaz)

        /// <summary>Kullanıcının efekt kodları ("user/" öneksiz): yeni şablonun çakışmayan kodu için.</summary>
        private IEnumerable<string> UserCodes()
        {
            return _effects.Codes.Where(c => c.StartsWith("user/", StringComparison.Ordinal)).Select(c => c.Substring("user/".Length)).ToList();
        }

        private void EditEffectCode(string effectRef)
        {
            EffectDefinition def = FindEffectRow(effectRef);
            if (def == null) return;
            if (def.IsBuiltIn) { ShowStatus("Yerleşik efektler değiştirilemez; 'Kopyasını düzenle…' ile kendi sürümünüzü yazın.", true); return; }
            OpenShaderEditor(def.SkslCode, def.EffectDefinitionId);
        }

        private void CopyEffectCode(string effectRef)
        {
            EffectDefinition def = FindEffectRow(effectRef);
            if (def == null) return;
            OpenShaderEditor(EffectTemplates.CopyText(def.SkslCode, UserCodes()), null);
        }

        private EffectDefinition FindEffectRow(string effectRef)
        {
            if (_library == null) return null;
            EffectDefinition def;
            try { def = _library.FindEffect(effectRef); }
            catch (Exception ex) { ShowStatus("Efekt okunamadı: " + ex.Message, true); return null; }
            if (def == null) ShowStatus("'" + effectRef + "' efekti kütüphanede bulunamadı (silinmiş olabilir).", true);
            return def;
        }

        private void OpenShaderEditor(string code, int? effectId)
        {
            var editor = new ShaderEditorForm(code, effectId);
            editor.Saved += (s, e) =>
            {
                // Kullanıcı efektlerini yeniden yükle (kilitsiz anlık görüntü değişimi), kütüphaneyi tazele,
                // belgede bu efekti kullanan öğeler varsa önizlemeyi yeni kodla yeniden hazırla (EffectCache SkSL özetine bakar)
                EditorEffectSource.ReloadUserEffects();
                _libraryPanel.Reload();
                _userEffectsSignature = UserEffectsSignature();   // pencere etkinleşince aynı değişiklik için tekrar hazırlanmasın
                Player.SetDocument(Session.Snapshot());
                ShowStatus("Efekt kaydedildi: " + e.EffectRef, false);
            };
            editor.FormClosed += (s, e) => _shaderEditors.Remove(editor);
            _shaderEditors.Add(editor);
            editor.Show(this);
        }

        private void UpdateTitle()
        {
            Text = Project.Title;   // "<proje adı>* — Video Efekt Editörü"
            UpdateNameButton();
        }

        /// <summary>Araç şeridindeki ad düğmesi: proje adı, en çok UiTheme.ProjectNameMaxWidth genişliğinde (uzunsa ... ile kısalır).</summary>
        private void UpdateNameButton()
        {
            string name = Project.ProjectName;
            _nameButton.Text = name;
            _nameButton.Size = new System.Drawing.Size(
                Math.Min(UiTheme.ProjectNameMaxWidth, ButtonWidthFor(name)), UiTheme.ControlHeight);
        }

        private void RenameProjectFromUi()
        {
            if (Project.Record == null)
            {
                ShowStatus("Bu proje Projelerim'de değil; Kaydet ile proje dosyası oluşturunca adı değiştirilebilir.", false);
                return;
            }
            string name = AskName("Yeniden adlandır", "Proje adı", Project.ProjectName);
            if (name == null) return;
            Result r = Project.Rename(name);
            ShowStatus(r.Message, !r.Success);
        }

        /// <summary>Ana menüdeki "Video Editörü": pencere sormadan, otomatik ad + varsayılan klasörle yeni proje.</summary>
        private async Task<bool> AutoNewProjectAsync()
        {
            DataResult<UserProject> created = ProjectCreator.CreateNew(Project.Catalog, DateTime.Now);
            if (!created.Success) { ShowStatus(created.Message, true); return false; }
            return await Project.OpenPathAsync(created.Data.FilePath);
        }

        /// <summary>Yeni projeyi Projelerim'e ekleyip açar (ad sorulmaz). Katalog kapalıysa eski "Yeni" davranışı.</summary>
        public async Task<bool> NewProjectAsync()
        {
            if (!CatalogUsable) return Project.New();
            NewProjectChoice choice = AskNewProject();
            if (choice == null) return false;
            DataResult<UserProject> created = ProjectCreator.CreateNew(Project.Catalog, choice.Name, choice.Directory, choice.CanvasIndex);
            if (!created.Success) { ShowStatus(created.Message, true); return false; }
            return await Project.OpenPathAsync(created.Data.FilePath);
        }

        private void ShowStatus(string text, bool isError)
        {
            if (text != null && text.Length > MaxStatusLength) text = text.Substring(0, MaxStatusLength) + "…";
            _statusLabel.Text = text;
            _statusIsError = isError;
            _statusLabel.ForeColor = isError ? UiTheme.Danger : UiTheme.Text;
        }

        private void SeekToMs(long ms)
        {
            Player.Seek(TimeMap.FrameAtMs(_transport.Fps, ms));
        }

        // ---------------------------------------------------------------- Medya ekle (G43): video, ses, görsel

        public EditStripButton AddMediaButton { get { return _addMediaButton; } }
        public EditStripButton SplitButton { get { return _splitButton; } }
        public EditStripButton DeleteButton { get { return _deleteButton; } }
        public EditStripButton FitButton { get { return _fitButton; } }
        public EditStripButton ShortcutsButton { get { return _shortcutsButton; } }
        /// <summary>Oynatıcının altındaki düzenleme şeridi (test/tanı için).</summary>
        public Control EditStrip { get { return _editStrip; } }
        /// <summary>Kısayol tablosu (kullanıcı dosyasından yüklenmiş; zaman çizgisiyle paylaşılır).</summary>
        public ShortcutMap Shortcuts { get { return _shortcuts; } }

        private async Task PickAndAddMediaAsync()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Medya ekle";
                dlg.Multiselect = true;
                string video = string.Join(";", MediaFileKinds.VideoExtensions.Select(x => "*" + x));
                string audio = string.Join(";", MediaFileKinds.AudioExtensions.Select(x => "*" + x));
                string image = string.Join(";", MediaFileKinds.ImageExtensions.Select(x => "*" + x));
                dlg.Filter = "Medya dosyaları|" + video + ";" + audio + ";" + image + "|Video|" + video + "|Ses|" + audio + "|Görsel|" + image + "|Tüm dosyalar|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                await AddMediaFilesAsync(dlg.FileNames, _transport.PlayheadMs, null);
            }
        }

        /// <summary>Zaman çizgisine Explorer'dan bırakma: proje dosyası = Aç; öteki dosyalar bırakılan ana/satıra eklenir.</summary>
        private async Task OnTimelineFilesDroppedAsync(TimelineFilesDropEventArgs e)
        {
            if (e.Files == null || e.Files.Length == 0) return;
            if (e.Files.Length == 1 && string.Equals(Path.GetExtension(e.Files[0]), ProjectController.Extension, StringComparison.OrdinalIgnoreCase))
            {
                string project = e.Files[0];
                await RunProjectActionAsync(() => Project.OpenPathAsync(project));
                return;
            }
            await AddMediaFilesAsync(e.Files, e.AtMs, e.TrackId);
        }

        /// <summary>
        /// Medya dosyalarını sırayla zaman çizgisine koyar: ilki 'atMs'te, her biri öncekinin bittiği yerde (ardışık).
        /// Her dosya TEK Batch = tek geri al adımı. Video: bugünkü içe aktarma yolu (çalışma kopyası, ilerleme + İptal); projede hiç video yoksa
        /// ilk video "Video aç" gibi davranır. Görsel/ses kopyalanmaz. Hata fırlatmaz: durum çubuğuna yazar.
        /// </summary>
        public async Task AddMediaFilesAsync(IList<string> files, long atMs, string trackHint)
        {
            if (_importing || files == null) return;
            long cursor = Math.Max(0, atMs);
            foreach (string path in files)
            {
                if (IsDisposed) return;
                string name = Path.GetFileName(path);
                string kind = MediaFileKinds.KindOf(path);
                if (kind == null)
                {
                    ShowStatus("'" + name + "' eklenemedi: dosya türü tanınmadı. Desteklenenler — " + MediaFileKinds.SupportedText() + ".", true);
                    continue;
                }
                if (!File.Exists(path)) { ShowStatus("'" + name + "' bulunamadı.", true); continue; }

                ProbedMedia media;
                if (kind == MediaRef.VideoKind)
                {
                    if (Session.Document.Media == null)
                    {
                        await OpenVideoAsync(path);   // ilk video: bugünkü "Video aç" (tuval videonun boyutu)
                        cursor = Math.Max(cursor, MyProject.Engine.Timeline.ProjectDurationMs(Session.Document));
                        continue;
                    }
                    ImportResult imported = await ImportWithProgressAsync(path);
                    if (imported == null || IsDisposed) return;   // iptal ya da hata: içe aktarıcı durum çubuğuna yazdı
                    media = MediaAdder.FromImport(imported, path);
                }
                else
                {
                    string error = MediaAdder.Probe(path, out media);
                    if (error != null) { ShowStatus(error, true); continue; }
                }

                long length;
                string trackId;
                JArray commands = MediaAdder.BuildAdd(Session.Document, media, cursor, trackHint, out length, out trackId);
                CommandResult result = Session.ExecuteBatch(commands);
                if (!result.Ok) { ShowStatus(EffectListView.ErrorText(result), true); return; }
                string clipId = result.CreatedIds.LastOrDefault();
                if (clipId != null) _timeline.SelectById(clipId);
                ShowStatus(media.DisplayName + " eklendi (" + clipId + ", " + Seconds(cursor) + " sn'de" + (trackId == null ? ", yeni iz" : ", " + trackId) + ").", false);
                cursor += length;
                trackHint = null;   // sonraki dosya ilk dosyanın bittiği yerde, uygun boş iz aranır
            }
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
            ImportResult imported = await ImportWithProgressAsync(path);
            if (imported == null || IsDisposed) return;

            // setMedia: çalışma kopyası + orijinal video (proje dosyası ikisini de hatırlar). Oynatıcıyı OnSessionChanged açar.
            CommandResult result = Session.Execute("setMedia", ProjectController.MediaArgs(imported, path));
            if (!result.Ok)
            {
                ShowStatus(EffectListView.ErrorText(result), true);
                return;
            }
            VideoInfo info = imported.WorkingInfo;
            string warn = result.Warnings.Count > 0 ? " Uyarı: " + result.Warnings[0] : "";
            ShowStatus("Video açıldı: " + Path.GetFileName(path) + " (" + info.DisplayWidth + "x" + info.DisplayHeight + ", " + info.Fps + " fps)." + warn, result.Warnings.Count > 0);
        }

        /// <summary>
        /// Videoyu çalışma kopyasına çevirir: arka planda, ilerleme çubuğu + İptal ile. Belgeye dokunmaz. Hata fırlatmaz:
        /// iptal/hatada durum çubuğuna yazar ve null döner. (Proje açılırken kayıp video da bu yoldan yeniden hazırlanır.)
        /// </summary>
        private async Task<ImportResult> ImportWithProgressAsync(string path)
        {
            if (_importing) return null;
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
                return IsDisposed ? null : imported;
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) ShowStatus("Video açma iptal edildi.", false);
                return null;
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    ShowStatus("Video açılamadı: " + ex.Message, true);
                    ShowBlockingError("Video açılamadı:\n" + ex.Message);
                }
                return null;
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

        /// <summary>
        /// Belgedeki video (media.path) oynatıcıda açık olandan farklıysa oynatıcıyı yeniden açar: video açma, proje açma,
        /// kayıp videonun yeniden bağlanması, dış değişiklik ve Geri Al hepsi aynı yoldan geçer. Dosya diskte yoksa açmaz
        /// (ProjectController bağlamayı dener; olmayan dosyayla oynatıcı hata vermesin).
        /// </summary>
        private void SyncPlayerMedia()
        {
            MediaRef m = Session.Document.Media;
            string path = m == null ? null : m.Path;
            if (string.Equals(path, _openedMediaPath, StringComparison.OrdinalIgnoreCase)) return;
            if (m == null)
            {
                _openedMediaPath = null;
                _videoName = null;
                _timeline.MediaDisplayName = null;
                return;
            }
            if (!File.Exists(m.Path)) return;
            FrameRate fps;
            if (!FrameRate.TryParse(Session.Document.Fps, out fps) || !fps.IsValid) fps = new FrameRate(30, 1);
            _openedMediaPath = m.Path;
            _transport.Fps = fps;
            Player.Open(m.Path, fps, m.Width, m.Height, m.DurationMs);
            _videoName = Path.GetFileName(m.SourcePath ?? m.Path);
            _timeline.MediaDisplayName = _videoName;
            _timeline.FitToMedia();
            SetThumbnailSourceAt(Math.Min(UiTheme.ThumbSourceFirstMs, m.DurationMs / 3));
        }

        /// <summary>Gerçekten engelleyici hata (video hiç açılamadı). Test alt sınıfları susturabilir.</summary>
        protected virtual void ShowBlockingError(string message)
        {
            MessageBox.Show(this, message, TitleBase, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        // ---------------------------------------------------------------- Proje menüsü ve kurtarma önerisi

        /// <summary>Proje menüsü her açılışta yeniden kurulur (son projeler listesi ve dosyaların varlığı güncel olsun).</summary>
        private void RebuildProjectMenu()
        {
            _projectMenu.Items.Clear();
            _projectMenu.Items.Add(MenuItem("Yeni", null, async () => await RunProjectActionAsync(() => NewProjectAsync())));
            _projectMenu.Items.Add(MenuItem("Aç…", "Ctrl+O", OpenProjectFromUi));
            _projectMenu.Items.Add(MenuItem("Kaydet", "Ctrl+S", () => Project.Save()));
            _projectMenu.Items.Add(MenuItem("Farklı Kaydet…", "Ctrl+Shift+S", () => Project.SaveAs()));
            _projectMenu.Items.Add(new ToolStripSeparator());

            var recent = new ToolStripMenuItem("Son projeler");
            ThemeToolStripRenderer.Style(recent.DropDown);
            foreach (string path in Project.RecentProjects)
            {
                string p = path;
                bool exists = File.Exists(p);
                var item = new ToolStripMenuItem(Path.GetFileNameWithoutExtension(p))
                {
                    ToolTipText = exists ? p : "Bulunamadı: " + p + " — tıklayınca listeden çıkarılır"
                };
                if (!exists) item.ForeColor = UiTheme.MutedText;   // gri ama tıklanabilir (devre dışı öğe tıklanamaz)
                item.Click += async (s, e) => await RunProjectActionAsync(() => Project.OpenRecentAsync(p));
                recent.DropDownItems.Add(item);
            }
            if (recent.DropDownItems.Count == 0) recent.DropDownItems.Add(new ToolStripMenuItem("(henüz yok)") { Enabled = false });
            _projectMenu.Items.Add(recent);
        }

        private static ToolStripMenuItem MenuItem(string text, string shortcut, Action action)
        {
            var item = new ToolStripMenuItem(text);
            if (shortcut != null) item.ShortcutKeyDisplayString = shortcut;   // kısayolu ProcessCmdKey yakalar; burada yalnız gösterilir
            item.Click += (s, e) => action();
            return item;
        }

        private async void OpenProjectFromUi()
        {
            await RunProjectActionAsync(() => Project.OpenAsync());
        }

        /// <summary>Proje eylemini çalıştırır; beklenmeyen hata durum çubuğuna yazılır (async void zincirinde kaybolmasın).</summary>
        private async Task RunProjectActionAsync(Func<Task<bool>> action)
        {
            if (_importing) return;
            try { await action(); }
            catch (Exception ex)
            {
                if (!IsDisposed) ShowStatus("Proje işlemi başarısız: " + ex.Message, true);
            }
        }

        /// <summary>Kurtarma önerisine verilen yanıt.</summary>
        public enum RecoveryAnswer
        {
            Open,
            Delete,
            Later
        }

        /// <summary>Kalmış otomatik kayıt varsa durum çubuğunda "Kurtarılmış proje bulundu: ad, tarih. Aç / Sil / Sonra" (pencere açmaz).</summary>
        public void ShowRecoveryOffer()
        {
            if (IsDisposed) return;
            _recoveryOffer = Project.FindRecovery();
            bool show = _recoveryOffer != null;
            if (show)
                _recoveryLabel.Text = "Kurtarılmış proje bulundu: " + _recoveryOffer.Name + ", "
                    + _recoveryOffer.SavedAt.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + ".";
            SetRecoveryVisible(show);
        }

        private void SetRecoveryVisible(bool visible)
        {
            foreach (ToolStripItem item in new ToolStripItem[] { _recoveryLabel, _recoveryOpen, _recoveryDelete, _recoveryLater }) item.Visible = visible;
        }

        /// <summary>Kurtarma önerisinin yanıtı (durum çubuğu bağlantıları bunu çağırır; testler de doğrudan).</summary>
        public async Task AnswerRecoveryAsync(RecoveryAnswer answer)
        {
            RecoveryCandidate offer = _recoveryOffer;
            if (offer == null) return;
            SetRecoveryVisible(false);
            _recoveryOffer = null;
            if (answer == RecoveryAnswer.Open) await RunProjectActionAsync(() => Project.RecoverAsync(offer));
            else if (answer == RecoveryAnswer.Delete)
            {
                Project.DiscardRecovery(offer);
                ShowStatus("Kurtarılmış proje silindi: " + offer.Name + ".", false);
                ShowRecoveryOffer();   // daha eski bir kayıt varsa onu öner
            }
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
                if (keyData == (Keys.Control | Keys.O)) { OpenProjectFromUi(); return true; }
                if (keyData == (Keys.Control | Keys.S)) { Project.Save(); return true; }
                if (keyData == (Keys.Control | Keys.Shift | Keys.S)) { Project.SaveAs(); return true; }
                if (keyData == (Keys.Control | Keys.E)) { _exportButton.PerformClick(); return true; }
                if (keyData == Keys.Escape && _inspector.StopSweep()) return true;   // süren "Göster"i durdur

                // Düzenleme kısayolları TEK tablodan (ShortcutMap; kullanıcı değiştirebilir). Geri al/yinele yazı kutusundayken de çalışır
                // (eski davranış); öteki hepsi yazı kutusunda DEĞİLKEN (tek harf yazıya gitsin).
                string action = _shortcuts.Resolve(keyData);
                if (action != null)
                {
                    bool typing = IsTypingFocused();
                    if (action == ShortcutMap.Undo) { _undoButton.PerformClick(); return true; }
                    if (action == ShortcutMap.Redo) { _redoButton.PerformClick(); return true; }
                    if (!typing && RunShortcut(action)) return true;
                }
                // J/K/L/F: oynatıcının sabit tuşları (tabloda yok)
                Keys code = keyData & Keys.KeyCode;
                if ((keyData & Keys.Modifiers) == 0 && (code == Keys.J || code == Keys.K || code == Keys.L || code == Keys.F) && _transport.HandleKey(keyData)) return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>Kısayol eylemini çalıştırır; işlendiyse true (tuş tüketilir).</summary>
        private bool RunShortcut(string action)
        {
            ShortcutAction def = ShortcutMap.Find(action);
            if (def != null && def.TimelineScoped) return _timeline.RunShortcutAction(action);
            int oneSecond = (int)Math.Round(_transport.Fps.Value);
            switch (action)
            {
                case ShortcutMap.PlayPause: return _transport.HandleKey(Keys.Space);
                case ShortcutMap.StepBack: return _transport.HandleKey(Keys.Left);
                case ShortcutMap.StepForward: return _transport.HandleKey(Keys.Right);
                case ShortcutMap.StepSecondBack: Player.StepFrames(-oneSecond); return true;
                case ShortcutMap.StepSecondForward: Player.StepFrames(oneSecond); return true;
                case ShortcutMap.GoStart: return _transport.HandleKey(Keys.Home);
                case ShortcutMap.GoEnd: return _transport.HandleKey(Keys.End);
                case ShortcutMap.AddMedia: _addMediaButton.PerformClick(); return true;
            }
            return false;
        }

        /// <summary>Yazı kutusunda mı (kısayol tuşları yazıya gitsin)?</summary>
        private bool IsTypingFocused()
        {
            Control active = ActiveControl;
            while (active is ContainerControl && ((ContainerControl)active).ActiveControl != null) active = ((ContainerControl)active).ActiveControl;
            return active is TextBoxBase || active is ComboBox || active is NumericUpDown || active is NumberBox || active is RoundInputBox || active is ScrubSlider;
        }

        private const int WM_SYSCOMMAND = 0x0112;
        private const int SC_CLOSE = 0xF060;

        /// <summary>X düğmesi, Alt+F4, görev çubuğundan kapat: hepsi SC_CLOSE. Kodla Close() (testler) soru sormaz.</summary>
        protected override void WndProc(ref Message m)
        {
            bool userClose = m.Msg == WM_SYSCOMMAND && ((int)m.WParam & 0xFFF0) == SC_CLOSE;
            if (userClose) _userCloseRequested = true;
            try { base.WndProc(ref m); }
            finally { if (userClose) _userCloseRequested = false; }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // Kalmış otomatik kayıt varsa öner (sormadan açma): pencere çizildikten sonra
            BeginInvoke(new Action(ShowRecoveryOffer));
            if (_autoNewProject && CatalogUsable && Project.FilePath == null && Session.Document.Media == null)
            {
                _autoNewProject = false;
                BeginInvoke(new Action(async () => await RunProjectActionAsync(() => AutoNewProjectAsync())));
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Project.Dispose();
                _projectMenu.Dispose();
                UiTheme.ThemeChanged -= OnThemeChanged;
                _thumbTimer.Dispose();
                _toolTip.Dispose();
                _statsTimer.Dispose();
                Player.Dispose(); // iki kez çağrılması zararsız
                _thumbs.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Kullanıcı kapatıyorsa (ya da uygulama/sahip pencere kapanıyorsa) kaydedilmemiş değişikliği sor; İptal → açık kalır
            bool ask = _userCloseRequested || e.CloseReason == CloseReason.ApplicationExitCall || e.CloseReason == CloseReason.FormOwnerClosing;
            bool clean = true;
            // Dosyalı proje: CapCut gibi sormadan kaydedilir (başarısız olursa eski soruya düşer)
            if (!e.Cancel && Project.IsDirty && !_importing && Project.CanSaveSilently) Project.SaveSilently();
            if (ask && !e.Cancel && Project.IsDirty)
            {
                if (_importing || !Project.ConfirmDiscard()) { e.Cancel = true; return; }
            }
            else if (Project.IsDirty) clean = false;   // sormadan kapandı: otomatik kayıt kurtarma için kalır
            base.OnFormClosing(e);
            if (e.Cancel) return;
            Project.OnClosing(clean);
            if (_importCts != null) _importCts.Cancel();
            _statsTimer.Stop();
            _thumbTimer.Stop();
            if (_fullscreen != null) _fullscreen.Close();
            _thumbs.Dispose();
            Player.Dispose();
        }
    }
}
