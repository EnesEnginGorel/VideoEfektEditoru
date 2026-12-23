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
using MyProject.Engine.Gizmo;
using MyProject.Engine.Keying;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI.Controls;
using MyProject.UI.Editor.Beats;
using MyProject.UI.Editor.Project;
using MyProject.UI.Editor.Shell;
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
    /// form yalnız komut gönderir ve belgeyi çizer. Yerleşim EditorForm.Shell.cs'te ve Shell\EditorShell'dedir (G98): üstte proje, solda eklenecekler,
    /// ortada önizleme, sağda seçilinin ayarları, altta zaman çizgisi.
    /// </summary>
    public partial class EditorForm : Form
    {
        private static string TitleBase { get { return UiText.T("project.appTitle"); } }
        private const int MaxStatusLength = 300;
        private const int ThumbnailMaxHeight = 240;   // Projelerim kartının küçük resmi (en çok bu yükseklik)
        private const int ThumbTickMs = 250;   // oynatma kafasının durup durmadığını yoklama aralığı

        private readonly IEffectSource _effects;
        private readonly EditorTopBar _toolbar = new EditorTopBar();
        private readonly RoundButton _projectButton = new RoundButton { Kind = ButtonKind.Ghost };   // proje adı ⌄: proje menüsü
        private readonly ContextMenuStrip _projectMenu = new ContextMenuStrip();
        private readonly RoundButton _saveButton = new RoundButton { Kind = ButtonKind.Ghost };
        private readonly IconButton _undoButton = new IconButton { Glyph = IconGlyphs.Undo, ToolTipText = UiText.T("editor.undoTip") };
        private readonly IconButton _redoButton = new IconButton { Glyph = IconGlyphs.Redo, ToolTipText = UiText.T("editor.redoTip") };
        private readonly AudioMixerPanel _mixerPanel = new AudioMixerPanel();
        // G98: ekleme düğmeleri sol panelde (Medya, Yazı), düzenleme araçları zaman çizgisinin araç satırında (TimelineToolbar)
        private readonly EditStripButton _addMediaButton = new EditStripButton { Glyph = "\uE710", Label = UiText.T("shell.addMedia"), AccessibleName = UiText.T("editor.addMedia"), Dashed = true, Kind = ButtonKind.Ghost };
        private readonly EditStripButton _addTextButton = new EditStripButton { Glyph = "\uE710", Label = UiText.T("shell.addText"), AccessibleName = UiText.T("editor.addText"), Dashed = true, Kind = ButtonKind.Ghost };   // G44
        private readonly EditStripButton _splitButton = new EditStripButton { Glyph = "\uE8C6", Label = UiText.T("menu.split"), AccessibleName = UiText.T("menu.split") };
        private readonly EditStripButton _deleteButton = new EditStripButton { Glyph = "\uE74D", Label = UiText.T("common.delete"), AccessibleName = UiText.T("common.delete") };
        private readonly EditStripButton _keyframeButton = new EditStripButton { Glyph = "◇", GlyphIsText = true, Label = UiText.T("editor.keyframe"), AccessibleName = UiText.T("editor.keyframeToggle") };
        private readonly EditStripButton _prevKeyButton = new EditStripButton { Glyph = "‹", GlyphIsText = true, Label = "", AccessibleName = UiText.T("editor.prevKeyframe") };
        private readonly EditStripButton _nextKeyButton = new EditStripButton { Glyph = "›", GlyphIsText = true, Label = "", AccessibleName = UiText.T("editor.nextKeyframe") };
        private readonly EditStripButton _curveButton = new EditStripButton { Glyph = "∫", GlyphIsText = true, Label = CurveLabel, AccessibleName = UiText.T("editor.keyframeCurve"), HideGlyphWithText = true };   // G79
        private static string CurveLabel { get { return UiText.T("timeline.curve"); } }
        private static string CurveMixedLabel { get { return UiText.T("editor.curveMixed"); } }
        private bool _curveTipShown;
        private bool _keyTipShown;
        // G59: üretici katman (videosuz, formülle çizilen): G98'de sol paneldeki "Hazır arka planlar" kartları; boş projede "Arka planla başla" menüsü
        private readonly ContextMenuStrip _generatorMenu = new ContextMenuStrip();
        private readonly Panel _generatorBackHost = new Panel();
        private readonly RoundButton _generatorBack = new RoundButton { Text = UiText.T("editor.backToClip"), Kind = ButtonKind.Secondary };
        private readonly ContextMenuStrip _splitMenu = new ContextMenuStrip();
        private readonly ContextMenuStrip _deleteMenu = new ContextMenuStrip();
        private readonly System.Windows.Forms.Timer _toolStateTimer = new System.Windows.Forms.Timer { Interval = 120 };
        private readonly ShortcutMap _shortcuts;
        private Sfx.SfxController _sfx;   // T2b: Ses paneli → "Ses efekti ekle…"
        private Music.MusicController _music;   // T5-2: Ses paneli → "Müzik üret…"
        private BeatsToolbar _beats;   // G46: "♪ Vuruşlar ▾" ve "Platform ▾" (araç şeridi, yazılı düğmeler)
        private readonly RoundButton _exportButton = new RoundButton { Text = UiText.T("shell.export"), Kind = ButtonKind.Primary };
        private readonly ToolTip _toolTip = new ToolTip();
        private readonly System.Windows.Forms.Timer _statsTimer = new System.Windows.Forms.Timer();

        private readonly PreviewView _preview = new PreviewView();
        private readonly TransportBar _transport = new TransportBar();
        private readonly TimelineView _timeline = new TimelineView();
        private readonly EffectListView _effectList = new EffectListView();
        private readonly ItemInspector _inspector = new ItemInspector();
        // T5-2: gizli denetçiler (yazı, katman, geçiş) açılışta kurulmaz; İLK GEREKTİĞİNDE kendi taşıyıcısına kurulur (Ensure… yöntemleri).
        // Açılışta görünmeyen dört denetçi "Yeni proje → editör" süresinin ~110 ms'sini alıyordu.
        private TextInspector _textInspector;   // G44: seçili öğe yazı (tx_) ise ItemInspector'ın yerine görünür
        private readonly Panel _textHost = new Panel(), _layerHost = new Panel(), _transitionHost = new Panel();
        // G57-B: katman denetçisi (klip/foto/kamera) ve yazının eksik bölümleri; tuvalde tut-sürükle denetleyicisi; önizlemenin üstündeki tuval araçları şeridi
        private LayerInspector _layerInspector;
        private TransitionInspector _transitionInspector;   // G53: seçili öğe geçiş (tr_) ise görünür
        private LayerInspector _textLayerInspector;
        private readonly GizmoController _gizmo = new GizmoController();
        private readonly EditStripButton _cameraButton = new EditStripButton { Glyph = "\uE714", Label = UiText.T("timeline.camera"), AccessibleName = UiText.T("editor.editCamera") };
        private readonly EditStripButton _autoKeyButton = new EditStripButton { Glyph = "◆", GlyphIsText = true, Label = UiText.T("editor.autoKeyframe"), AccessibleName = UiText.T("editor.autoKeyframe") };
        // G64: önce/sonra perdesi düğmesi (yazılı) ve sağ paneldeki Geçmiş sekmesi
        private readonly EditStripButton _compareButton = new EditStripButton { Label = UiText.T("editor.compare"), AccessibleName = UiText.T("editor.compareName") };
        private readonly HistoryPanel _historyPanel = new HistoryPanel();
        private readonly LibraryPanel _libraryPanel = new LibraryPanel();
        private readonly EmptyStateView _emptyView = new EmptyStateView();
        private readonly IEditorLibrary _library;
        private TabControl _tabs;
        private Panel _pageHeader;   // "Projedeki efektler" / "Geçmiş" sayfasının başlığı ve kapatma düğmesi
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
            effects = GeneratorEffectSource.Wrap(effects);   // G59: denetçi, tutamak ve zaman çizgisi üretici tanımlarını da çözer (efekt listeleri değişmez)
            _effects = effects;
            _library = library;
            Session = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), effects);
            Project = new ProjectController(Session, this, ImportWithProgressAsync, ShowStatus, null);
            Project.StateChanged += (s, e) => UpdateTitle();
            if (library != null) Project.Catalog = new ProjectService();   // oturum yoksa kullanılmaz (ProjectController.CatalogUsable)
            Project.ThumbnailRenderer = (doc, ms, png) => RenderService.RenderFrameToPng(doc, _effects, ms, png, ThumbnailMaxHeight).Ok;
            Project.PlayheadMs = () => _transport.PlayheadMs;
            Project.RestorePlayhead = ms => { if (Session.Document.Media != null && ms > 0) SeekToMs(Math.Max(0, Math.Min(ms, RenderService.ProjectLengthMs(Session.Document) - 1))); };
            AskNewProject = () => NewProjectDialog.Ask(this, Project.Catalog);
            AskName = (title, label, initial) => ProjectPrompts.AskText(this, title, label, initial, ProjectService.MaxNameLength);
            Player = new PreviewPlayer(effects, PreviewPlayer.DefaultAudioOutput, PreviewBackend);   // GPU varsa GPU (G54), yoksa/hatada CPU
            _thumbs = new ThumbnailRenderer(effects);   // kütüphane kartlarının küçük resimleri; form kapanınca bırakılır

            _shortcuts = ShortcutMap.Load();   // kullanıcının shortcuts.json'u (yoksa varsayılanlar; bozuksa varsayılan + uyarı)
            _timeline.Shortcuts = _shortcuts;
            _shortcuts.Changed += (s, e) => UpdateShortcutTips();
            _beats = new BeatsToolbar(this, () => Session, _timeline, _preview, _effects, ShowStatus, SetBeatsProgress);
            _beats.PlayheadMs = () => _transport.PlayheadMs;   // G69: "Darbe karesi (kafada)"
            _beats.SeekMs = SeekToMs;   // T5-2: kesim raporunda satıra tık
            BuildShell();
            UpdateShortcutTips();
            if (_shortcuts.LoadWarning != null) ShowStatus(_shortcuts.LoadWarning, true);
            UiTheme.Apply(this);

            _preview.Attach(Player);
            _transport.Attach(Player);
            _effectList.Attach(Session, effects, () => _transport.PlayheadMs, SeekToMs, library);
            _effectList.StatusChanged += (text, isError) => ShowStatus(text, isError);
            _inspector.Attach(Session, effects, library, ShowStatus);
            _mixerPanel.Attach(Session, Player, (text, isError) => ShowStatus(text, isError));
            _sfx = new Sfx.SfxController(this, () => Session, () => Player, () => _transport.PlayheadMs, ShowStatus);
            _mixerPanel.SfxRequested += (s, e) => _sfx.Open();
            _music = new Music.MusicController(this, () => Session, () => Player, ShowStatus);
            _mixerPanel.MusicRequested += (s, e) => _music.Open();
            _inspector.AttachPreview(Player, () => _transport.PlayheadMs, SeekToMs);   // "Göster" süpürmesi yalnız önizlemeye yazar
            // G81: öteki denetçiler aynı süpürmeyi paylaşır (ekranda aynı anda tek "Göster")
            _transport.BeforePlay += (s, e) => _inspector.StopSweep();   // oynatma başlamadan değer ve kafa eski hâline döner
            _timeline.SelectedItemChanged += (s, e) => _inspector.StopSweep();
            _inspector.PresetSaved += (s, e) => { _effectList.ReloadPresets(); _libraryPanel.Reload(); };
            _libraryPanel.Attach(effects, library, _thumbs);
            _inspector.ThumbOf = code => _libraryPanel.EffectStill(code);
            _mediaPanel.Attach(Session, effects, _thumbs, _timeline.MediaThumb);
            _libraryPanel.Activated += (s, e) => PlaceFromLibrary(e.Data, _transport.PlayheadMs, null);
            _libraryPanel.NewEffectRequested += (s, e) => OpenShaderEditor(EffectTemplates.NewEffectText(UserCodes()), null);
            _libraryPanel.EditEffectRequested += (s, effectRef) => EditEffectCode(effectRef);
            _libraryPanel.CopyEffectRequested += (s, effectRef) => CopyEffectCode(effectRef);
            _effectList.SelectedItemChanged += (s, e) => _inspector.SetSelection(_effectList.SelectedItemId);
            // Zaman çizgisi ↔ liste seçim senkronu: olaylar yalnız kimlik gerçekten değişince tetiklendiği için döngü olmaz
            _timeline.Attach(Session, effects, () => _transport.PlayheadMs, SeekToMs);
            _timeline.StatusChanged += (text, isError) => ShowStatus(text, isError);
            _timeline.StripsLoaded += (s, e) => UpdateThumbnailDarkness();
            // Zaman çizgisi ↔ liste: yalnız KULLANICININ yaptığı değişiklik öteki tarafa geçer. (Eskiden efekt seçiliyken bir klibe tıklayınca
            // liste seçimi temizleniyor, o da zaman çizgisine "seçimi bırak" gönderip klip seçimini siliyordu.)
            _timeline.SelectedItemChanged += (s, e) =>
            {
                _syncingSelection = true;
                try { _effectList.SelectById(_timeline.SelectedItemId); }
                finally { _syncingSelection = false; }
            };
            _effectList.SelectedItemChanged += (s, e) => { if (!_syncingSelection) _timeline.SelectById(_effectList.SelectedItemId); };
            _timeline.DropRequested += (s, e) => PlaceFromLibrary(e.Data, e.AtMs, e);
            WireCombos();   // G89
            // G70 "Seçili klibe ekle": liste seçili klibi bilir; eklenen / "ayarla" denen klip efekti denetçide açılır
            _effectList.SelectedClipId = () => { IReadOnlyList<string> ids = _timeline.SelectedIds; return ids.Count == 1 ? ids[0] : null; };
            _effectList.ClipEffectRequested += (id, openTab) => { FocusClipEffect(id); if (openTab) _tabs.SelectedIndex = 0; _inspector.ScrollToTop(); };
            _timeline.SelectedItemChanged += (s, e) => _effectList.RefreshClipSection();
            // G70: "Liste" sekmesi açıkken gizli sayfanın denetimleri Visible = false döner; sekmeye dönünce görünürlükler yeniden kurulur
            // (yoksa eski denetçi öndeki denetim olarak kalır ve yenisini örter)
            _tabs.SelectedIndexChanged += (s, e) => { if (_tabs.SelectedIndex == 0) UpdateInspectorKind(); };
            _timeline.AddRequested += async (s, e) => await OnTimelineAddAsync(e);   // G96: katmandaki "+"
            _timeline.FilesDropped += async (s, e) => await OnTimelineFilesDroppedAsync(e);
            _addMediaButton.Click += (s, e) => AddMediaFromUi();
            _timeline.ReplaceRequested += async id => await ReplaceClipAsync(id);   // G97 §B
            // G57-B: tuvalde tut-sürükle + katman denetçileri
            _gizmo.Attach(Session, effects, () => _transport.PlayheadMs, () => Player.IsPlaying, () => { IReadOnlyList<string> ids = _timeline.SelectedIds; return GeneratorGizmoTarget(ids.Count == 1 ? ids[0] : null); },
                id => { if (id == null) _timeline.ClearSelection(); else _timeline.SelectById(id); }, ShowStatus);
            _preview.AttachGizmo(_gizmo);
            _preview.SetCanvasProvider(() => Session.Document.Canvas);
            _inspector.DescribeReach = _timeline.DescribeReach;   // G96: "Altındakileri etkiler: …"
            _inspector.AutoKeyframe = () => _gizmo.AutoKeyframe;
            _gizmo.StateChanged += (s, e) => { _autoKeyButton.Checked = _gizmo.AutoKeyframe; _cameraButton.Checked = _gizmo.CameraMode; };
            _cameraButton.Click += (s, e) => { _gizmo.CameraMode = !_gizmo.CameraMode; UpdateInspectorKind(); };
            _autoKeyButton.Click += (s, e) => _gizmo.AutoKeyframe = !_gizmo.AutoKeyframe;
            _compareButton.Click += (s, e) => { _preview.CompareVisible = !_preview.CompareVisible; _compareButton.Checked = _preview.CompareVisible; };
            _historyPanel.Attach(Session);
            _addTextButton.Click += (s, e) => AddTextFromUi();
            _timeline.SelectedItemChanged += (s, e) => { if (_gizmo.CameraMode && _timeline.SelectedIds.Count > 0) _gizmo.CameraMode = false; };   // başka öğe seçilince kamera kipi kapanır
            _timeline.SelectedItemChanged += (s, e) => { _clipEffectFocus = null; UpdateInspectorKind(); };   // G63: başka öğe seçilince klip efekti odağı kalkar
            WireColorKey();
            WireGenerators();   // G59
            _splitButton.Click += (s, e) => _timeline.SplitSelectedAtPlayhead();
            _deleteButton.Click += (s, e) => DeleteFromUi();
            _keyframeButton.Click += (s, e) => _timeline.ToggleKeyframeAtPlayhead();
            _prevKeyButton.Click += (s, e) => _timeline.SeekToAdjacentKeyframe(false);
            _nextKeyButton.Click += (s, e) => _timeline.SeekToAdjacentKeyframe(true);
            _curveButton.Click += (s, e) => _timeline.OpenPlayheadCurveGallery(_curveButton);
            _tools.MouseMove += (s, e) => ShowDisabledCurveTip(e.Location);
            _tools.MouseLeave += (s, e) => ShowDisabledCurveTip(System.Drawing.Point.Empty);
            _timeline.ShortcutsRequested += (s, e) => OpenShortcutsDialog();
            _toolStateTimer.Tick += (s, e) => { UpdateKeyframeButton(); _gizmo.Tick(); _layerInspector?.OnPlayheadChanged(); _textLayerInspector?.OnPlayheadChanged(); };
            _toolStateTimer.Start();

            Session.Changed += OnSessionChanged;
            Player.Error += OnPlayerError;
            Player.AudioNotice += OnPlayerAudioNotice;
            _transport.FullscreenRequested += (s, e) => ToggleFullscreen();
            _preview.SurfaceDoubleClick += (s, e) => ToggleFullscreen();
            _userEffectsSignature = UserEffectsSignature();
            Player.SetDocument(Session.Snapshot());

            _projectMenu.Opening += (s, e) => RebuildProjectMenu();
            _projectButton.Click += (s, e) => _projectMenu.Show(_projectButton, new System.Drawing.Point(0, _projectButton.Height));
            _emptyView.OpenRequested += async (s, e) => await PickAndAppendMediaAsync();   // boş projede ilk video tuvali belirler
            _emptyView.BackgroundRequested += (s, e) => ShowGeneratorMenu();
            _emptyView.ProjectRequested += (s, e) => OpenProjectFromUi();
            _undoButton.Click += (s, e) => { if (!Session.Undo()) ShowStatus(UiText.T("editor.nothingToUndo"), false); };
            _redoButton.Click += (s, e) => { if (!Session.Redo()) ShowStatus(UiText.T("editor.nothingToRedo"), false); };
            _exportButton.Click += (s, e) => OpenExportDialog();
            _saveButton.Click += (s, e) => Project.Save();
            _status.CancelRequested += (s, e) => { if (_importCts != null) _importCts.Cancel(); else _beats.CancelRunning(); };
            _thumbTimer.Tick += (s, e) => UpdateThumbnailSource();
            _thumbTimer.Start();

            _statsTimer.Interval = 250;
            _statsTimer.Tick += (s, e) => _transport.Stats = Player.FramesRendered > 0
                ? UiText.F("editor.lastFrameMs", Player.LastRenderMs.ToString("0.0", CultureInfo.InvariantCulture))
                : "";
            _statsTimer.Start();

            UpdateButtons();
            UpdateInspectorKind();
            UpdateTitle();
        }

        public EditorSession Session { get; private set; }
        /// <summary>Proje dosyası iş akışı (kaydet/aç, kirli durum, otomatik kayıt, dış değişiklik).</summary>
        public ProjectController Project { get; private set; }
        /// <summary>Üst çubuktaki proje adı düğmesi ve açılır menüsü (test/tanı için).</summary>
        public Button ProjectButton { get { return _projectButton; } }
        public ContextMenuStrip ProjectMenu { get { return _projectMenu; } }
        /// <summary>Durum çubuğunda gösterilen kurtarma önerisi (yoksa null).</summary>
        public RecoveryCandidate RecoveryOffer { get { return _recoveryOffer; } }
        public PreviewPlayer Player { get; private set; }

        public EffectListView EffectList { get { return _effectList; } }
        public ItemInspector Inspector { get { return _inspector; } }
        /// <summary>G57-B: klip/foto/kamera denetçisi (seçime göre görünür).</summary>
        public LayerInspector LayerInspector { get { return EnsureLayerInspector(); } }
        /// <summary>T5-2 (test): tembel denetçilerden kaç tanesi kuruldu (okumak kurmaz).</summary>
        public int LazyInspectorCount
        {
            get { return (_textInspector != null ? 1 : 0) + (_layerInspector != null ? 1 : 0) + (_transitionInspector != null ? 1 : 0) + (_textLayerInspector != null ? 1 : 0); }
        }
        /// <summary>G53: geçiş denetçisi (test); görünüyorsa bağlı geçişin kimliği, değilse null.</summary>
        public TransitionInspector TransitionInspectorForTest { get { return EnsureTransitionInspector(); } }
        public string TransitionInspectorBound { get { return _transitionInspector != null && _transitionInspector.Visible ? _transitionInspector.ItemId : null; } }
        /// <summary>G57-B: yazı seçiliyken TextInspector'ın altında görünen katman ayarları (opaklık, karışım modu, animasyon).</summary>
        public LayerInspector TextLayerInspector { get { return EnsureTextLayerInspector(); } }
        public bool TextLayerVisible { get { return _textLayerInspector != null && _textLayerInspector.Visible; } }
        /// <summary>G57-B: tuvalde tut-sürükle denetleyicisi.</summary>
        public GizmoController Gizmo { get { return _gizmo; } }
        public EditStripButton CameraButton { get { return _cameraButton; } }
        public EditStripButton AutoKeyButton { get { return _autoKeyButton; } }
        /// <summary>G64: önizleme üstündeki "Önce/Sonra" düğmesi (perdeyi açar/kapatır).</summary>
        public EditStripButton CompareButton { get { return _compareButton; } }
        /// <summary>G64: sağ paneldeki Geçmiş sekmesi (geçmiş listesi + komut kutusu).</summary>
        public HistoryPanel HistoryPanel { get { return _historyPanel; } }
        /// <summary>Sağ kartın sayfaları (başlıksız): 0 = seçilinin ayarları / Proje (varsayılan), 1 = Projedeki efektler, 2 = Geçmiş.</summary>
        public TabControl Tabs { get { return _tabs; } }
        public LibraryPanel Library { get { return _libraryPanel; } }
        /// <summary>Editörün efekt kaynağı (kullanıcı efektleri kaydedilince kendiliğinden güncellenir).</summary>
        public IEffectSource EffectSource { get { return _effects; } }
        /// <summary>En son açılan shader editörü penceresi (yoksa null).</summary>
        public ShaderEditorForm LastShaderEditor { get { return _shaderEditors.LastOrDefault(); } }
        /// <summary>Önizleme boşken görünen yönlendirme metni (görünmüyorsa null).</summary>
        public string EmptyPreviewText { get { return _emptyView.Visible ? _emptyView.Title : null; } }
        public PreviewView Preview { get { return _preview; } }
        /// <summary>G46: ♪ Vuruşlar ve Platform düğmeleri/menüleri (test/tanı için).</summary>
        public BeatsToolbar Beats { get { return _beats; } }
        public TransportBar Transport { get { return _transport; } }
        public TimelineView Timeline { get { return _timeline; } }
        public IconButton UndoButton { get { return _undoButton; } }
        /// <summary>Ses karıştırıcı paneli (G42; sol panelin "Ses" bölümünde).</summary>
        public AudioMixerPanel MixerPanel { get { return _mixerPanel; } }
        /// <summary>T2b: ses efekti ekleme akışı (test kancası için).</summary>
        public Sfx.SfxController SoundEffects { get { return _sfx; } }
        public Music.MusicController MusicMaker { get { return _music; } }
        public IconButton RedoButton { get { return _redoButton; } }
        /// <summary>Üst araç şeridi ve düğmeleri (test/tanı için).</summary>
        public Control Toolbar { get { return _toolbar; } }
        /// <summary>Üst çubuktaki Kaydet düğmesi: kaydedilmemiş değişiklik varken "Kaydet", yokken "Kaydedildi".</summary>
        public RoundButton SaveButton { get { return _saveButton; } }
        public Button ExportButton { get { return _exportButton; } }
        /// <summary>Küçük resim çizicisi (tek örnek; form kapanınca bırakılır). Test/tanı için.</summary>
        public ThumbnailRenderer Thumbnails { get { return _thumbs; } }
        public bool IsImporting { get { return _importing; } }

        private void RebuildToolMenus()
        {
            _splitMenu.Items.Clear();
            AddToolItem(_splitMenu, UiText.T("menu.split"), ShortcutMap.Split, () => _timeline.SplitSelectedAtPlayhead());
            AddToolItem(_splitMenu, UiText.T("menu.deleteLeft"), ShortcutMap.TrimStart, () => _timeline.TrimToPlayhead(true));
            AddToolItem(_splitMenu, UiText.T("menu.deleteRight"), ShortcutMap.TrimEnd, () => _timeline.TrimToPlayhead(false));
            AddToolItem(_splitMenu, UiText.T("editor.splitAll"), ShortcutMap.SplitAll, () => _timeline.SplitAllTracksAtPlayhead());
            _deleteMenu.Items.Clear();
            AddToolItem(_deleteMenu, UiText.T("common.delete"), ShortcutMap.Delete, () => DeleteFromUi());
            AddToolItem(_deleteMenu, UiText.T("editor.rippleDeleteLong"), ShortcutMap.RippleDelete, () => _timeline.RippleDeleteSelection());
            AddToolItem(_deleteMenu, UiText.T("menu.closeGap"), ShortcutMap.CloseGap, () => _timeline.CloseGapAtPlayhead());
        }

        private void AddToolItem(ContextMenuStrip menu, string text, string action, Action run)
        {
            ToolStripItem item = menu.Items.Add(text, null, (s, e) => run());
            var mi = item as ToolStripMenuItem;
            string keys = _shortcuts.Describe(action);
            if (mi != null && keys != "—") mi.ShortcutKeyDisplayString = keys;
        }

        private void DeleteFromUi()
        {
            if (!_timeline.DeleteSelection()) ShowStatus(UiText.T("editor.selectToDelete"), true);
        }

        /// <summary>◆ düğmesinin durumu: kafada anahtar varsa dolu ◆ + vurgu, yoksa boş ◇; kapalıysa gri ve ipucu nedenini söyler.</summary>
        private void UpdateKeyframeButton()
        {
            if (IsDisposed) return;
            string reason;
            KeyframeButtonState st = _timeline.GetKeyframeState(out reason);
            _keyframeButton.Glyph = st == KeyframeButtonState.Filled ? "◆" : "◇";
            _keyframeButton.Checked = st == KeyframeButtonState.Filled;
            bool idle = !_importing;
            _keyframeButton.Enabled = idle && st != KeyframeButtonState.Disabled;
            string how = UiText.T("editor.keyHow");
            string tip = st == KeyframeButtonState.Disabled ? UiText.F("editor.kfDisabled", reason)
                : st == KeyframeButtonState.Filled ? _shortcuts.TipFor(ShortcutMap.ToggleKeyframe, UiText.T("editor.kfRemoveTip")) + "\n" + how
                : _shortcuts.TipFor(ShortcutMap.ToggleKeyframe, UiText.T("editor.kfAddTip")) + "\n" + how;
            if (tip != _lastKeyframeTip) { _lastKeyframeTip = tip; _toolTip.SetToolTip(_keyframeButton, tip); }
            bool hasKeys = _timeline.SelectedIds.Count == 1;
            _prevKeyButton.Enabled = idle && hasKeys;
            _nextKeyButton.Enabled = idle && hasKeys;
            UpdateCurveButton(idle);
        }

        /// <summary>
        /// G79 "Eğri": yalnız kafa tek seçili öğenin bir anahtarının üstündeyken açık. Alanların eğrileri farklıysa "Eğri: karışık";
        /// ortak eğrinin adı ve ne yaptığı ipucunda (eğri adlarının Türkçesi yok: galeride de İngilizce adlar).
        /// </summary>
        private void UpdateCurveButton(bool idle)
        {
            string ownerId, ease, reason;
            long tMs;
            bool onKey = _timeline.TryGetPlayheadKeyframe(out ownerId, out tMs, out ease, out reason);
            _curveButton.Enabled = idle && onKey;
            if ((_curveButton.Enabled && _curveTipShown) || (_keyframeButton.Enabled && _keyTipShown))
                ShowDisabledCurveTip(System.Drawing.Point.Empty);   // açıldıysa zorla gösterilen ipucu kalmasın
            string tip = !onKey ? UiText.F("editor.curveDisabled", reason)
                : UiText.F("editor.curveTip", (ease == null ? UiText.T("editor.curveMixedTip") : ease + " — " + EngineText.Of(MyProject.Effects.Easing.DescribeText(ease))));
            if (_toolTip.GetToolTip(_curveButton) != tip) _toolTip.SetToolTip(_curveButton, tip);
            string label = onKey && ease == null ? CurveMixedLabel : CurveLabel;
            if (_curveButton.Label != label) { _curveButton.Label = label; _tools.Arrange(); }
        }

        /// <summary>
        /// Kapalı düğme fare almaz, kendi ipucunu da gösteremez: "Eğri" ve ◇ kapalıyken nedeni, altındaki yuvanın fare hareketinden gösterilir.
        /// </summary>
        private void ShowDisabledCurveTip(System.Drawing.Point at)
        {
            bool curve = !_curveButton.Enabled && _curveButton.Visible && _curveButton.Bounds.Contains(at);
            bool key = !_keyframeButton.Enabled && _keyframeButton.Visible && _keyframeButton.Bounds.Contains(at);
            if (curve == _curveTipShown && key == _keyTipShown) return;
            if ((_curveTipShown && !curve) || (_keyTipShown && !key)) _toolTip.Hide(_tools);
            _curveTipShown = curve;
            _keyTipShown = key;
            EditStripButton b = curve ? _curveButton : (key ? _keyframeButton : null);
            if (b != null) _toolTip.Show(_toolTip.GetToolTip(b), _tools, b.Left, b.Bottom + UiTheme.Space1);
        }
        private string _lastKeyframeTip;
        private bool _syncingSelection;

        /// <summary>Düğme ipuçları kısayol tablosundan (kullanıcı kısayolu değiştirince yenilenir).</summary>
        private void UpdateShortcutTips()
        {
            _toolTip.SetToolTip(_addMediaButton, _shortcuts.TipFor(ShortcutMap.AddMedia, UiText.T("editor.addMediaTip")));
            _toolTip.SetToolTip(_addTextButton, UiText.T("editor.addTextTip"));
            _toolTip.SetToolTip(_splitButton, _shortcuts.TipFor(ShortcutMap.Split, UiText.T("editor.splitTip")) + UiText.T("editor.splitTipMore"));
            _toolTip.SetToolTip(_deleteButton, UiText.F("editor.deleteTipMore", _shortcuts.TipFor(ShortcutMap.Delete, UiText.T("editor.deleteTip")), _shortcuts.Describe(ShortcutMap.RippleDelete)));
            _toolTip.SetToolTip(_prevKeyButton, _shortcuts.TipFor(ShortcutMap.PrevKeyframe, UiText.T("editor.prevKeyTip")));
            _toolTip.SetToolTip(_nextKeyButton, _shortcuts.TipFor(ShortcutMap.NextKeyframe, UiText.T("editor.nextKeyTip")));
            _lastKeyframeTip = null;
        }

        /// <summary>"Kısayollar…": kısayol listesi penceresi (her değişiklik anında shortcuts.json'a yazılır).</summary>
        public void OpenShortcutsDialog()
        {
            using (var dlg = new ShortcutsDialog(_shortcuts))
                dlg.ShowDialog(this);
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
            _sourceSetFrame = Player.TargetFrame;
            _stillFrame = _sourceSetFrame;
            _stillWatch.Restart();
            _libraryPanel.SetThumbnailSource(ThumbnailSourceFor(atMs));
            UpdateThumbnailDarkness();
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

        // ---------------------------------------------------------------- T5-2: tembel denetçiler

        /// <summary>Denetçiyi taşıyıcısına ekler ve geçerli temayla boyar (açılıştakilerle aynı görünür).</summary>
        private static T Host<T>(Panel host, T inspector) where T : Control
        {
            inspector.Dock = DockStyle.Fill;
            inspector.Visible = true;   // geçiş denetçisi kurucuda kendini gizler; görünürlüğü artık taşıyıcı belirler
            host.Controls.Add(inspector);
            UiTheme.Apply(inspector);
            return inspector;
        }

        private TextInspector EnsureTextInspector()
        {
            if (_textInspector != null) return _textInspector;
            var x = new TextInspector();
            x.AttachSweep(_inspector.Sweep, _effects);
            x.Attach(Session, ShowStatus);
            return _textInspector = Host(_textHost, x);
        }

        private TransitionInspector EnsureTransitionInspector()
        {
            if (_transitionInspector != null) return _transitionInspector;
            var x = new TransitionInspector();
            x.AttachSweep(_inspector.Sweep);
            x.Attach(Session, ShowStatus);
            return _transitionInspector = Host(_transitionHost, x);
        }

        /// <summary>Klibin denetçi başlığındaki küçük resmi: zaman çizgisindeki karesi; üreticide kart resmi.</summary>
        private System.Drawing.Bitmap ClipThumb(ClipItem clip)
        {
            MediaRef m = Session.Document.FindMedia(clip.Media);
            return m == null || m.Kind == MediaRef.AudioKind ? null : _timeline.MediaThumb(m);
        }

        private LayerInspector NewLayerInspector()
        {
            var x = new LayerInspector { ThumbOf = ClipThumb };
            x.AttachSweep(_inspector.Sweep);
            x.Attach(Session, _effects, _gizmo, () => _transport.PlayheadMs, SeekToMs, ShowStatus);
            return x;
        }

        private LayerInspector EnsureLayerInspector()
        {
            if (_layerInspector != null) return _layerInspector;
            LayerInspector x = NewLayerInspector();
            x.GeneratorSettingsRequested += id => { FocusClipEffect(id); ShowStatus(UiText.T("editor.generatorSettings"), false); };
            x.RemoveBackgroundRequested += id => RemoveBackgroundFromUi(id);
            x.ClipEffects.OpenRequested += id => { FocusClipEffect(id); _inspector.ScrollToTop(); };
            x.ClipEffects.DeleteRequested += (id, name) => Report(Session.Execute("removeItem", new JObject { ["id"] = id }), UiText.F("timeline.deleted", name));
            x.ClipEffects.AddRequested += button => _effectList.ShowAddToClipMenu(button);
            return _layerInspector = Host(_layerHost, x);
        }

        private LayerInspector EnsureTextLayerInspector()
        {
            if (_textLayerInspector != null) return _textLayerInspector;
            LayerInspector x = NewLayerInspector();
            UiTheme.Apply(x);
            EnsureTextInspector().EmbedLayer(x);
            return _textLayerInspector = x;
        }

        // ---------------------------------------------------------------- Belge değişimi

        private void OnSessionChanged(object sender, DocumentChangedEventArgs e)
        {
            SyncPlayerMedia();
            Player.SetDocument(Session.Snapshot());
            _effectList.RefreshList();
            string beatGroup = _beatGroupId;
            _timeline.RefreshFromDocument();
            KeepBeatGroup(beatGroup);
            _inspector.OnDocumentChanged();
            _textInspector?.OnDocumentChanged();
            _transitionInspector?.OnDocumentChanged();
            _layerInspector?.OnDocumentChanged();
            _textLayerInspector?.OnDocumentChanged();
            UpdateInspectorKind();
            UpdateButtons();
            FollowContent();
            _beats.Refresh();   // G46: vuruş çizgileri (klip taşınınca kayar) ve güvenli alan
        }

        /// <summary>G46: vuruş analizi ilerlemesi (durum çubuğu): 0–100 göster, eksi = gizle. İptal bağlantısı aynı.</summary>
        private void SetBeatsProgress(int percent)
        {
            if (IsDisposed) return;
            _status.Percent = percent;
        }

        // ---------------------------------------------------------------- Yazı (G44)

        /// <summary>
        /// Tek seçili öğeye göre sağ paneldeki denetçi: yazı (tx_) → TextInspector + altında katman ayarları (opaklık, karışım, animasyon);
        /// klip / foto (cl_) ya da kamera kipi → LayerInspector; efekt (fx_) → ItemInspector. Hangisinin görüneceğini yalnız form seçer.
        /// </summary>
        private void UpdateInspectorKind()
        {
            if (IsDisposed) return;
            IReadOnlyList<string> ids = _timeline.SelectedIds;
            string single = ids.Count == 1 ? ids[0] : null;
            bool camera = _gizmo.CameraMode;
            string textId = !camera && single != null && Session.Document.FindText(single) != null ? single : null;
            ClipItem clip = !camera && single != null ? Session.Document.FindClip(single) : null;
            string layerId = camera ? CameraData.Id : (clip != null ? single : null);   // G71: yalnız-ses klibi de katman denetçisinde
            // G63: klip efekti odağı (Arka planı kaldır → renk anahtarı ayarı): seçili klip aynı kaldıkça ItemInspector o efekti gösterir
            // G59: odak klibin üretici öğesi de olabilir
            if (_clipEffectFocus != null && (camera || clip == null || !(clip.Generator != null && clip.Generator.Id == _clipEffectFocus || clip.Effects != null && clip.Effects.Any(x => x.Id == _clipEffectFocus)))) _clipEffectFocus = null;
            if (_clipEffectFocus != null) layerId = null;
            if (_preview.EyedropperMode && _eyedropperTarget != _clipEffectFocus) _preview.EyedropperMode = false;   // odak değişti: damlalık kapanır

            if (textId != null) { EnsureTextInspector(); EnsureTextLayerInspector(); }
            if (layerId != null) EnsureLayerInspector();
            if (_textInspector != null && textId != _textInspector.ItemId) _textInspector.Bind(textId);
            if (_textLayerInspector != null && textId != _textLayerInspector.ItemId) _textLayerInspector.Bind(textId);
            if (_layerInspector != null && layerId != _layerInspector.ItemId) _layerInspector.Bind(layerId);
            string transitionId = !camera && single != null ? _timeline.SelectedTransitionId : null;   // G53
            if (transitionId != null) EnsureTransitionInspector();
            if (_transitionInspector != null && transitionId != _transitionInspector.ItemId) _transitionInspector.Bind(transitionId);
            bool showTransition = transitionId != null;
            if (_transitionHost.Visible != showTransition) _transitionHost.Visible = showTransition;
            bool showText = textId != null, showLayer = layerId != null;
            if (_textHost.Visible != showText) _textHost.Visible = showText;
            if (_layerHost.Visible != showLayer) _layerHost.Visible = showLayer;
            // G97 §C: seçim bir vuruş grubunun tamamıysa tek öğenin ayarı yerine grubun sonucu (tek parçalı grupta yalnız panelden açılınca)
            ItemGroup beatGroup = camera || showTransition ? null : BeatRecipe.Selected(Session.Document, ids);
            _beatGroupId = beatGroup != null && (ids.Count > 1 || _beatGroupId == beatGroup.Id) ? beatGroup.Id : null;
            bool showGroup = _beatGroupId != null;
            _beatGroup.Bind(_beatGroupId);
            if (_beatGroup.Visible != showGroup) _beatGroup.Visible = showGroup;
            UpdateBeatPlaces();
            bool showEffect = !showText && !showLayer && !showTransition && !showGroup;
            if (_clipEffectFocus != null && _inspector.ItemId != _clipEffectFocus) _inspector.SetSelection(_clipEffectFocus);
            // G98: hiçbir şey seçili değilken ayar yerine proje paneli
            bool showProject = showEffect && ids.Count == 0 && _clipEffectFocus == null && _inspector.ItemId == null;
            if (_projectPanel.Visible != showProject) _projectPanel.Visible = showProject;
            showEffect &= !showProject;
            if (_inspector.Visible != showEffect) _inspector.Visible = showEffect;
            bool showBack = _clipEffectFocus != null && Session.Document.FindGeneratorClip(_clipEffectFocus) != null;   // G59
            if (_generatorBackHost.Visible != showBack) _generatorBackHost.Visible = showBack;
        }

        // ---------------------------------------------------------------- Üretici katman (G59)

        public static string GeneratorTip { get { return UiText.T("editor.generatorTip"); } }

        /// <summary>Üretici menüsü (düğmeye basınca kurulur ve açılır; test/tanı).</summary>
        public ContextMenuStrip GeneratorMenu { get { return _generatorMenu; } }
        /// <summary>Üretici ayarları açıkken görünen "← Klip ayarlarına dön" (test/tanı).</summary>
        public RoundButton GeneratorBackButton { get { return _generatorBack; } }
        public bool GeneratorBackShown { get { return _generatorBackHost.Visible; } }

        private void WireGenerators()
        {
            ThemeToolStripRenderer.Style(_generatorMenu);
            ThemeToolStripRenderer.Style(_addMenu);
            _generatorBack.Click += (s, e) => { _clipEffectFocus = null; _inspector.SetSelection(_effectList.SelectedItemId); UpdateInspectorKind(); };
        }

        private void ShowGeneratorMenu()
        {
            foreach (ToolStripItem old in _generatorMenu.Items.Cast<ToolStripItem>().ToList()) old.Dispose();
            _generatorMenu.Items.Clear();
            foreach (string code in GeneratorLibrary.AllCodes(_effects))
            {
                string generator = code;
                var d = GeneratorLibrary.Resolve(_effects, generator);
                ToolStripItem item = _generatorMenu.Items.Add(EffectText.Name(d), null, (s, e) => AddGeneratorFromUi(generator));
                item.ToolTipText = EffectText.Description(d);
                item.Tag = generator;
            }
            _generatorMenu.Show(_emptyView.BackgroundButton, new System.Drawing.Point(0, _emptyView.BackgroundButton.Height));
        }

        /// <summary>Oynatma kafasına 5 sn'lik üretici klip ekler (tek Geri Al adımı), klibi seçer; denetçi sağda açılır.</summary>
        private void AddGeneratorFromUi(string code, string trackId = null, long? atMs = null)
        {
            var args = new JObject { ["generator"] = code, ["startMs"] = Math.Max(0, atMs ?? _transport.PlayheadMs), ["durationMs"] = 5000 };
            CommandResult r = trackId == null ? Session.Execute("addGenerator", args)
                : Session.ExecuteBatch(LayerCommands.AddTimed(Session.Document, "addGenerator", args, ProjectDocument.VideoKind, (long)args["startMs"], 5000, trackId));
            if (!r.Ok) { ShowStatus(EffectListView.ErrorText(r), true); return; }
            string added = r.CreatedIds.FirstOrDefault(id => Session.Document.FindClip(id) != null);
            if (added == null) return;
            _timeline.SelectById(added);
            UpdateInspectorKind();
            var d = GeneratorLibrary.Resolve(_effects, code);
            ShowStatus(UiText.F("editor.addedUseInspector", (d != null ? EffectText.Name(d) : code)), false);
        }

        /// <summary>
        /// Tuvaldeki sürükleme hedefi: üretici ayarları açıkken ve üreticinin tutamağı varsa (merkez, ışık kaynağı) üretici öğesi, yoksa seçili öğe.
        /// </summary>
        private string GeneratorGizmoTarget(string selected)
        {
            if (selected == null || _clipEffectFocus == null) return selected;
            ClipItem clip = Session.Document.FindClip(selected);
            if (clip == null || clip.Generator == null || clip.Generator.Id != _clipEffectFocus) return selected;
            var d = GeneratorLibrary.Resolve(_effects, clip.Generator.Effect);
            return d != null && d.Handles.Count > 0 ? _clipEffectFocus : selected;
        }

        /// <summary>Önizlemede gösterilecek bir şey var mı: ana video ya da (videosuz projede) üretici klip.</summary>
        private bool HasPreviewContent
        {
            get { return Session.Document.Media != null || Session.Document.Tracks.Any(t => t.Clips.Any(c => c.Generator != null || c.IsImage)); }   // G98: yalnız görsel eklenen projede de önizleme görünür
        }

        /// <summary>"Boş yazı ekle" (ve stil kartları): oynatma kafasına 2000 ms'lik "Yazı" öğesi koyar (boş yazı katmanına; hepsi doluysa en üsttekinin üstüne yeni katman), seçer, denetçiyi açar.</summary>
        private void AddTextFromUi(string trackId = null, long? atMs = null, string style = null)
        {
            long at = atMs ?? _transport.PlayheadMs;
            var args = new Newtonsoft.Json.Linq.JObject { ["text"] = UiText.T("editor.text"), ["startMs"] = at, ["durationMs"] = 2000 };
            JArray cmds = LayerCommands.AddTimed(Session.Document, "addText", args, ProjectDocument.TextKind, at, 2000, trackId);
            if (style != null)   // stil kartı: ekle + stili uygula, TEK geri al adımı
            {
                cmds.Last["as"] = "yazi";
                cmds.Add(new JObject { ["command"] = "applyTextStyle", ["args"] = new JObject { ["id"] = "$yazi", ["style"] = style } });
            }
            CommandResult r = Session.ExecuteBatch(cmds);
            if (!r.Ok) { ShowStatus(EffectListView.ErrorText(r), true); return; }
            string added = r.CreatedIds.FirstOrDefault(id => Session.Document.FindText(id) != null);
            if (added != null)
            {
                _timeline.SelectById(added);
                UpdateInspectorKind();
                ShowStatus(UiText.T("editor.textAdded"), false);
            }
        }

        /// <summary>Bir klibin görüntü dosyası kayıpsa ne yapılacağını söyleyen ileti (yoksa null): oynatıcının teknik dosya yolu hatası onu ezmesin.</summary>
        private string MissingVideoText()
        {
            MediaRef lost = Session.Document.MediaPool.FirstOrDefault(m => m.Kind != MediaRef.AudioKind && ClipReplacer.IsMissing(m) && Session.Document.Tracks.Any(t => t.Clips.Any(c => c.Media == m.Id)));
            return lost == null ? null : UiText.F("project.videoMissing", Path.GetFileName(lost.SourcePath ?? lost.Path));
        }

        private void OnPlayerError(object sender, PreviewErrorEventArgs e)
        {
            try
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => ShowStatus(MissingVideoText() ?? e.Message, true)));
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
            if (!HasPreviewContent || _importing) return;   // G59-b: videosuz üretici projesi de tam ekranda izlenir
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
            _saveButton.Enabled = idle;
            _undoButton.Enabled = idle && Session.CanUndo;
            _redoButton.Enabled = idle && Session.CanRedo;
            _exportButton.Enabled = idle && HasPreviewContent;   // G59-b: videosuz üretici projesi de dışa aktarılır
            _effectList.Enabled = idle;
            _inspector.Enabled = idle;
            _transport.Enabled = idle;
            _timeline.Enabled = idle;
            _addMediaButton.Enabled = idle;
            _addTextButton.Enabled = idle;
            _mediaPanel.Enabled = idle;
            _textPanel.Enabled = idle;
            _textHost.Enabled = idle;
            _splitButton.Enabled = idle;
            _deleteButton.Enabled = idle;
            _beats.SetEnabled(idle);
            _beatsPanel.RefreshState(idle);
            _mediaPanel.RefreshMedia();
            _projectPanel.Sync(Session.Document, _beats.FitMode);
            UpdateKeyframeButton();
            // Üst üste bindirmek yerine biri gösterilir (SKControl'ün üstüne çizilen etiket yazdırma/ekran görüntüsünde kayboluyordu)
            bool noVideo = !HasPreviewContent;   // G59: üretici klibi olan videosuz projede önizleme görünür
            _emptyView.Visible = noVideo;
            _preview.Visible = !noVideo;
            foreach (EditStripButton b in new[] { _compareButton, _cameraButton, _cropButton, _safeAreaButton }) b.Enabled = idle && !noVideo;
        }

        /// <summary>
        /// Kütüphane öğesini belgeye koyar (çift tık: oynatma kafasına; bırakma: bırakılan ana/katmana; yer belli değilse boş katmana). Hepsi tek EditorSession komutu:
        /// efekt/preset → addEffect, paket → placePack (hepsi ya da hiçbiri → tek Geri Al).
        /// </summary>
        private void PlaceFromLibrary(TimelineDropData data, long atMs, TimelineDropEventArgs drop, bool offerClip = true)
        {
            if (data == null) return;
            if (!HasPreviewContent) { ShowStatus(UiText.T("editor.openVideoFirst"), true); return; }   // G59: üretici projesine de efekt konabilir

            string command;
            JObject args;
            string okText;
            switch (data.Kind)
            {
                case TimelineDropKind.Effect:
                    command = "addEffect";
                    args = new JObject { ["effect"] = data.EffectRef, ["startMs"] = atMs };
                    okText = UiText.F("editor.addedAt", data.Title, Seconds(atMs));
                    break;

                case TimelineDropKind.Preset:
                    PresetChoice preset = FindPreset(data.PresetId);
                    if (preset == null) return;
                    command = "addEffect";
                    args = EffectListView.PresetArgs(preset, atMs);   // Liste sekmesindeki Uygula ile aynı kod yolu
                    okText = UiText.F("editor.presetAddedAt", preset.Name, Seconds(atMs));
                    break;

                case TimelineDropKind.Pack:
                    if (_library == null) { ShowStatus(UiTerms.LibraryClosedNoCombo, true); return; }
                    DataResult<JObject> placement;
                    try { placement = _library.GetPackPlacement(data.PackId); }
                    catch (Exception ex) { ShowStatus(UiTerms.ComboReadFailed + ex.Message, true); return; }
                    if (!placement.Success) { ShowStatus(UiTerms.Localize(placement.Message), true); return; }
                    if (placement.Data["content"] != null)   // G89: zaman çizgisinden kaydedilen kombo
                    {
                        var comboArgs = (JObject)placement.Data.DeepClone();
                        comboArgs["atMs"] = atMs;
                        PlaceComboContent(comboArgs, data.Title, atMs);
                        return;
                    }
                    command = "placePack";
                    args = (JObject)placement.Data.DeepClone();
                    args["atMs"] = atMs;
                    int count = args["items"] is JArray ? ((JArray)args["items"]).Count : 0;
                    okText = UiTerms.ComboPlaced(data.Title, Seconds(atMs), count);
                    break;

                default:
                    return;
            }

            // G70: seçili klibin süresine bırakılan efekt / preset: "Seçili klibe ekle" / "Efekt izine ekle" menüsü
            if (offerClip && drop != null && command == "addEffect" && _effectList.OfferClipDrop(args, data.Title, atMs, () => PlaceFromLibrary(data, atMs, drop, false))) return;

            CommandResult result = command == "addEffect" && drop != null && (drop.TrackId != null || drop.NewTrackAt >= 0)
                ? Session.ExecuteBatch(LayerCommands.AddEffectTo(Session.Document, args, drop.TrackId, drop.NewTrackAt))
                : Session.Execute(command, new JObject(args) { ["layer"] = "free" });
            if (!result.Ok) { ShowStatus(EffectListView.ErrorText(result), true); return; }
            string added = result.CreatedIds.FirstOrDefault(id => Session.Document.FindItem(id) != null);
            if (added != null) _effectList.SelectById(added);
            ShowStatus(okText, false);
        }

        /// <summary>
        /// G47: Kütüphanem penceresindeki "Editörde kullan": öğeyi oynatma kafasına ekler. Çift tıkla AYNI yol (PlaceFromLibrary),
        /// yani tek komut ve tek Geri Al. Belge değiştiyse true; sebep (video yok, öğe silinmiş…) durum çubuğuna yazılır (StatusText).
        /// </summary>
        public bool UseLibraryItem(TimelineDropData data)
        {
            long before = Session.Revision;
            PlaceFromLibrary(data, _transport.PlayheadMs, null);
            return Session.Revision != before;
        }

        private PresetChoice FindPreset(int presetId)
        {
            if (_library == null) { ShowStatus(UiText.T("editor.libraryOff"), true); return null; }
            try
            {
                foreach (PresetChoice p in _library.GetPresets()) if (p.PresetId == presetId) return p;
            }
            catch (Exception ex)
            {
                ShowStatus(UiText.F("editor.presetsUnreadable", ex.Message), true);
                return null;
            }
            ShowStatus(UiText.T("editor.presetGone"), true);
            _libraryPanel.Reload();
            return null;
        }

        private static string Seconds(long ms)
        {
            return (ms / 1000.0).ToString("0.000", CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------------- Video dosyası sürükle-bırak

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
            await AppendMediaFilesAsync(files);   // G97: pencereye bırakmak da "Medya" düğmesi gibi EKLER; var olan videoyu değiştirmez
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
            if (def.IsBuiltIn) { ShowStatus(UiText.T("editor.builtInReadOnly"), true); return; }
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
            catch (Exception ex) { ShowStatus(UiText.F("editor.effectUnreadable", ex.Message), true); return null; }
            if (def == null) ShowStatus(UiText.F("editor.effectGone", effectRef), true);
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
                ShowStatus(UiText.F("editor.effectSaved", e.EffectRef), false);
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

        private void RenameProjectFromUi()
        {
            if (Project.Record == null)
            {
                ShowStatus(UiText.T("editor.renameNotInCatalog"), false);
                return;
            }
            string name = AskName(UiText.T("editor.rename"), UiText.T("editor.projectName"), Project.ProjectName);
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

        // ---------------------------------------------------------------- G63: arka planı kaldır (renk anahtarı)

        private string _clipEffectFocus;     // ItemInspector'da gösterilen KLİP efekti (klip seçili kalır; zaman çizgisi klip efektini seçemez)
        private string _eyedropperTarget;    // damlalığın rengini yazacağı colorkey öğesi

        private void WireColorKey()
        {
            _inspector.EyedropperRequested += id => ToggleEyedropper(id);
            _inspector.AutoKeyColorRequested += id => AutoKeyColorFromUi(id);
            _inspector.BackToClipRequested += id => { _clipEffectFocus = null; _inspector.SetSelection(_effectList.SelectedItemId); UpdateInspectorKind(); };
            _preview.EyedropperModeChanged += (s, e) => _inspector.SetEyedropperActive(_preview.EyedropperMode);
            _preview.ColorPicked += (x, y) => PickKeyColorFromUi(x, y);
        }

        /// <summary>Klip efektini denetçide gösterir (klip seçili kalır; "← Klip ayarlarına dön" geri getirir).</summary>
        private void FocusClipEffect(string effectId)
        {
            _clipEffectFocus = effectId;
            UpdateInspectorKind();
        }

        /// <summary>Efekt öğesinin ait olduğu klip (efekt izindeyse null).</summary>
        private ClipItem OwnerClipOf(string effectId)
        {
            return Session.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.Effects != null && c.Effects.Any(x => x.Id == effectId));
        }

        /// <summary>
        /// "Arka planı kaldır": klibe ZATEN renk anahtarı konmuşsa onu denetçide açar; değilse zemin rengini oynatma çizgisindeki kareden
        /// ARKA PLANDA tahmin eder (KeyColorService; arayüz donmaz), sonra TEK Batch (= tek Geri Al adımı): colorkey efekti ekle + keyColor yaz; yeni efekt seçilir.
        /// Güven düşükse efekt yine eklenir, uyarı durum çubuğunda ve denetçide görünür.
        /// </summary>
        private async void RemoveBackgroundFromUi(string clipId)
        {
            ClipItem clip = Session.Document.FindClip(clipId);
            if (clip == null || clip.Effects == null) return;
            EffectItem existing = clip.Effects.FirstOrDefault(e => e.Effect == "colorkey");
            if (existing != null) { FocusClipEffect(existing.Id); return; }

            ProjectDocument snap = Session.Snapshot();
            long at = _transport.PlayheadMs;
            ShowStatus(UiText.T("editor.searchingKey"), false);
            KeyColorResult est;
            try { est = await Task.Run(() => KeyColorService.EstimateForClip(snap, clipId, at)); }
            catch (Exception ex) { ShowStatus(UiText.F("editor.keyNotFound", ex.Message), true); return; }
            if (IsDisposed) return;
            if (!est.Ok) { ShowStatus(EngineText.Line(est.Errors[0]), true); return; }

            clip = Session.Document.FindClip(clipId);   // beklerken silinmiş olabilir; her zaman güncel belgeyi oku
            if (clip == null) return;
            var cmds = new JArray
            {
                // untilEnd: anahtar klip sonuna kadar sürer; klip sonradan uzatılsa ya da kırpılsa da (G63-b)
                new JObject { ["command"] = "addEffect", ["as"] = "ck", ["args"] = new JObject { ["effect"] = "colorkey", ["clip"] = clipId, ["startMs"] = 0, ["untilEnd"] = true } },
                new JObject { ["command"] = "setParam", ["args"] = new JObject { ["id"] = "$ck", ["name"] = "keyColor", ["value"] = est.Estimate.Color } }
            };
            CommandResult r = Session.ExecuteBatch(cmds);
            if (!r.Ok) { ShowStatus(EffectListView.ErrorText(r), true); return; }
            string fxId = r.CreatedIds.Count > 0 ? r.CreatedIds[0] : null;
            string note = est.Estimate.Warning;
            EnsureLayerInspector().SetBackgroundNote(note);
            if (fxId != null) FocusClipEffect(fxId);
            if (fxId != null && note != null) _inspector.SetEyedropperActive(_preview.EyedropperMode, note);
            ShowStatus(note ?? (UiText.F("editor.backgroundRemoved", est.Estimate.Color, (int)Math.Round(est.Estimate.Coverage * 100))), note != null);
        }

        /// <summary>"Otomatik renk": kenardan rengi yeniden bulur (arka planda) ve keyColor'u yazar (tek Geri Al adımı).</summary>
        private async void AutoKeyColorFromUi(string effectId)
        {
            ClipItem clip = OwnerClipOf(effectId);
            if (clip == null) { ShowStatus(UiText.T("editor.keyNeedsClip"), true); return; }
            string clipId = clip.Id;
            ProjectDocument snap = Session.Snapshot();
            long at = _transport.PlayheadMs;
            ShowStatus(UiText.T("editor.searchingKey"), false);
            KeyColorResult est;
            try { est = await Task.Run(() => KeyColorService.EstimateForClip(snap, clipId, at)); }
            catch (Exception ex) { ShowStatus(UiText.F("editor.keyNotFound", ex.Message), true); return; }
            if (IsDisposed) return;
            if (!est.Ok) { ShowStatus(EngineText.Line(est.Errors[0]), true); return; }
            CommandResult r = Session.Execute("setParam", new JObject { ["id"] = effectId, ["name"] = "keyColor", ["value"] = est.Estimate.Color });
            if (!r.Ok) { ShowStatus(EffectListView.ErrorText(r), true); return; }
            _inspector.SetEyedropperActive(_preview.EyedropperMode, est.Estimate.Warning);
            ShowStatus(est.Estimate.Warning ?? (UiText.F("editor.backgroundColor", est.Estimate.Color, (int)Math.Round(est.Estimate.Coverage * 100))), est.Estimate.Warning != null);
        }

        /// <summary>Damlalığı açar/kapatır (aynı düğmeye ikinci basış kapatır).</summary>
        private void ToggleEyedropper(string effectId)
        {
            if (_preview.EyedropperMode) { _preview.EyedropperMode = false; return; }
            _eyedropperTarget = effectId;
            _preview.EyedropperMode = true;
            _inspector.SetEyedropperActive(true);
            ShowStatus(UiText.F("editor.cancelWithEsc", ItemInspector.EyedropperHintText), false);
        }

        /// <summary>
        /// Damlalık tıklaması: tıklanan noktanın EFEKTSİZ karedeki rengi anahtar rengi olur. KARARIM: tuval pikseli, efektler kapalı çizilir
        /// (Compositor.SkipEffects; klibin renk anahtarı da kapalı → zemin görünür); klip en üstteyse bu onun rengidir.
        /// </summary>
        private async void PickKeyColorFromUi(double x01, double y01)
        {
            string target = _eyedropperTarget;
            if (target == null || Session.Document.FindItem(target) == null) return;
            ProjectDocument snap = Session.Snapshot();
            long at = _transport.PlayheadMs;
            KeyColorService.SampleResult res;
            try { res = await Task.Run(() => KeyColorService.SampleCanvasColor(snap, _effects, at, x01, y01)); }
            catch (Exception ex) { ShowStatus(UiText.F("editor.colorUnreadable", ex.Message), true); return; }
            if (IsDisposed) return;
            if (!res.Ok) { ShowStatus(EngineText.Message(res.Errors[0]), true); return; }
            if (Session.Document.FindItem(target) == null) return;
            CommandResult r = Session.Execute("setParam", new JObject { ["id"] = target, ["name"] = "keyColor", ["value"] = res.Color });
            if (!r.Ok) { ShowStatus(EffectListView.ErrorText(r), true); return; }
            ShowStatus(UiText.F("editor.keyColorChosen", res.Color), false);
        }

        private string _statusFull = "";
        /// <summary>Durum çubuğundaki mesajın TAMAMI (satıra sığmayınca ekranda kısaltılır; ipucunda tamamı).</summary>
        public string StatusFullText { get { return _statusFull; } }
        /// <summary>Son ileti hata mı (kırmızı mı) yazıldı? Test/tanı için.</summary>
        public bool StatusIsError { get { return _statusIsError; } }

        private void SeekToMs(long ms)
        {
            Player.Seek(TimeMap.FrameAtMs(_transport.Fps, ms));
        }

        // ---------------------------------------------------------------- Medya ekle (G43): video, ses, görsel

        public EditStripButton AddMediaButton { get { return _addMediaButton; } }
        /// <summary>"T Yazı" düğmesi (G44).</summary>
        public EditStripButton AddTextButton { get { return _addTextButton; } }
        /// <summary>Yazı denetçisi (G44; seçili öğe yazı iken görünür).</summary>
        public TextInspector TextInspector { get { return EnsureTextInspector(); } }
        public EditStripButton SplitButton { get { return _splitButton; } }
        public EditStripButton DeleteButton { get { return _deleteButton; } }
        public EditStripButton KeyframeButton { get { return _keyframeButton; } }
        /// <summary>G79: kafadaki anahtarın eğrisini seçtiren "Eğri" düğmesi.</summary>
        public EditStripButton EaseButton { get { return _curveButton; } }
        public EditStripButton PrevKeyframeButton { get { return _prevKeyButton; } }
        public EditStripButton NextKeyframeButton { get { return _nextKeyButton; } }
        /// <summary>Zaman çizgisinin yakınlaştırma çubuğundaki Sığdır / Kısayollar düğmeleri.</summary>
        public EditStripButton FitButton { get { return _timeline.FitButton; } }
        public EditStripButton ShortcutsButton { get { return _timeline.ShortcutsButton; } }
        public ContextMenuStrip SplitMenu { get { return _splitMenu; } }
        public ContextMenuStrip DeleteMenu { get { return _deleteMenu; } }
        /// <summary>Araçların metinleri gizli mi (dar pencere).</summary>
        public bool ToolsCompact { get { return _tools.Compact; } }
        /// <summary>Kısayol tablosu (kullanıcı dosyasından yüklenmiş; zaman çizgisiyle paylaşılır).</summary>
        public ShortcutMap Shortcuts { get { return _shortcuts; } }

        /// <summary>"Medya" düğmesi: dosya seçtirir; video ve görsel ana videonun sonuna, ses oynatma kafasına eklenir (G97).</summary>
        private async Task PickAndAppendMediaAsync()
        {
            string[] files = PickMediaFiles(null, UiText.T("editor.addMedia"), true);
            if (files != null) await AppendMediaFilesAsync(files);
        }

        /// <summary>Test kancası: dolu ise dosya seçme penceresi yerine bu dosyalar kullanılır (parametre: süzgeç metni).</summary>
        internal Func<string, string[]> PickFilesOverride;

        /// <summary>Dosya seçtirip ekler. "+" ile gelen katmanda yalnız o katmana giren türler süzgeçte görünür.</summary>
        private async Task PickAndAddMediaAsync(Track layer, long atMs, string kind = null)
        {
            string[] files = PickMediaFiles(layer != null ? layer.Kind : kind, UiText.T("editor.addMedia"), true);
            if (files != null) await AddMediaFilesAsync(files, atMs, layer == null ? null : layer.Id);
        }

        /// <summary>Dosya seçme penceresi; kind (katman türü) verilirse yalnız o türün dosyaları görünür. Vazgeçince null.</summary>
        private string[] PickMediaFiles(string kind, string title, bool multiselect)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = title;
                dlg.Multiselect = multiselect;
                string video = string.Join(";", MediaFileKinds.VideoExtensions.Select(x => "*" + x));
                string audio = string.Join(";", MediaFileKinds.AudioExtensions.Select(x => "*" + x));
                string image = string.Join(";", MediaFileKinds.ImageExtensions.Select(x => "*" + x));
                dlg.Filter = kind == null ? UiText.F("editor.mediaFilter", video, audio, image)
                    : kind == ProjectDocument.AudioKind ? UiText.T("timeline.audioFiles") + "|" + audio : UiText.T("timeline.videoFiles") + "|" + video + ";" + image;
                return PickFilesOverride != null ? PickFilesOverride(dlg.Filter) : dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileNames : null;
            }
        }

        /// <summary>
        /// G96: katmandaki "+", boş katman daveti ya da "+ Ekle". Ekleme yolları bugünkülerle aynı; fark yalnız hedefin O katman olması
        /// (yer doluysa hemen üstüne yeni katman). Yazı doğrudan eklenir; ses dosya sorar; video ve efekt önce menü açar.
        /// </summary>
        private async Task OnTimelineAddAsync(TimelineAddEventArgs e)
        {
            if (e.TrackId == null)   // boş projenin "+ … ekle" yeri: katman yok, eklenen kendi katmanını açar
            {
                if (_importing) return;
                if (e.Kind == ProjectDocument.TextKind) AddTextFromUi(null, e.AtMs);
                else await PickAndAddMediaAsync(null, e.AtMs, e.Kind);
                return;
            }
            Track layer = Session.Document.FindTrack(e.TrackId);
            if (layer == null || _importing) return;
            if (e.Kind == ProjectDocument.TextKind) { AddTextFromUi(e.TrackId, e.AtMs); return; }
            if (e.Kind == ProjectDocument.AudioKind) { await PickAndAddMediaAsync(layer, e.AtMs); return; }
            foreach (ToolStripItem old in _addMenu.Items.Cast<ToolStripItem>().ToList()) old.Dispose();
            _addMenu.Items.Clear();
            if (e.Kind == ProjectDocument.VideoKind)
            {
                _addMenu.Items.Add(UiText.T("timeline.pickVideoFile"), null, async (s, a) => await PickAndAddMediaAsync(layer, e.AtMs));
                _addMenu.Items.Add(new ToolStripSeparator());
                foreach (string code in GeneratorLibrary.AllCodes(_effects))
                {
                    string generator = code;
                    var d = GeneratorLibrary.Resolve(_effects, generator);
                    _addMenu.Items.Add(EffectText.Name(d), null, (s, a) => AddGeneratorFromUi(generator, e.TrackId, e.AtMs)).ToolTipText = EffectText.Description(d);
                }
            }
            else
            {
                var byCategory = _effects.Codes.Select(c => _effects.Resolve(c)).Where(d => d != null && !d.IsGenerator).ToLookup(d => MyProject.Effects.EffectCategories.Normalize(d.Meta.Category));
                foreach (string category in MyProject.Effects.EffectCategories.All.Where(c => byCategory[c].Any()))
                {
                    var group = new ToolStripMenuItem(EffectText.Category(category));
                    foreach (var d in byCategory[category].OrderBy(d => EffectText.Name(d), StringComparer.CurrentCulture))
                    {
                        var data = new TimelineDropData { Kind = TimelineDropKind.Effect, EffectRef = d.Meta.Code, Title = EffectText.Name(d) };
                        group.DropDownItems.Add(data.Title, null, (s, a) => PlaceFromLibrary(data, e.AtMs, new TimelineDropEventArgs { Data = data, AtMs = e.AtMs, TrackId = e.TrackId }, false)).ToolTipText = EffectText.Description(d);
                    }
                    _addMenu.Items.Add(group);
                }
            }
            _addMenu.Show(_timeline, e.Anchor);
        }

        private readonly ContextMenuStrip _addMenu = new ContextMenuStrip();
        /// <summary>Katmandaki "+" menüsü (basınca kurulur; test/tanı).</summary>
        public ContextMenuStrip LayerAddMenu { get { return _addMenu; } }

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
            await AddMediaFilesAsync(e.Files, e.AtMs, e.TrackId, e.NewTrackAt);
        }

        /// <summary>
        /// Medya dosyalarını sırayla zaman çizgisine koyar: ilki 'atMs'te, her biri öncekinin bittiği yerde (ardışık).
        /// Her dosya TEK Batch = tek geri al adımı. Video: bugünkü içe aktarma yolu (çalışma kopyası, ilerleme + İptal); projede hiç video yoksa
        /// ilk video "Video aç" gibi davranır. Görsel/ses kopyalanmaz. Hata fırlatmaz: durum çubuğuna yazar.
        /// </summary>
        public Task AddMediaFilesAsync(IList<string> files, long atMs, string trackHint, int newTrackAt = -1)
        {
            return AddFilesAsync(files, atMs, trackHint, newTrackAt, false);
        }

        /// <summary>
        /// G97 §A: video ve görseller ANA VİDEONUN (en alttaki video katmanı) sonuna, seçildikleri sırayla dizilir; yeni katman açılmaz, var olan görüntünün
        /// üstü kapanmaz. Ses oynatma kafasına gelir. Boş projede ilk video "tuvali belirleyen video" olur.
        /// </summary>
        public Task AppendMediaFilesAsync(IList<string> files)
        {
            return AddFilesAsync(files, _transport.PlayheadMs, null, -1, true);
        }

        private async Task AddFilesAsync(IList<string> files, long atMs, string trackHint, int newTrackAt, bool append)
        {
            if (_importing || files == null) return;
            long cursor = Math.Max(0, atMs);
            int appended = 0;
            bool blocked = false;   // ana video katmanı kilitli: görüntüler eklenmedi
            // G83: PNG dizisi sorusu dizi başına BİR KEZ sorulur (çoklu seçimde 120 kare için 120 pencere açılmaz)
            var sequenceAnswers = new Dictionary<string, SequenceChoice>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in files)
            {
                if (IsDisposed) return;
                string name = Path.GetFileName(path);
                string kind = MediaFileKinds.KindOf(path);
                if (kind == null)
                {
                    ShowStatus(UiText.F("media.unknownTypeDot", name, MediaFileKinds.SupportedText()), true);
                    continue;
                }
                if (!File.Exists(path)) { ShowStatus(UiText.F("media.notFound", name), true); continue; }

                bool toEnd = append && kind != MediaRef.AudioKind;
                if (toEnd && MediaAdder.MainVideoTrack(Session.Document)?.Locked == true) { blocked = true; continue; }

                ProbedMedia media;
                string note = "";
                PngSequenceInfo sequence = kind == MediaRef.ImageKind ? PngSequence.Detect(path) : null;
                SequenceChoice choice = null;
                if (sequence != null)
                {
                    string group = sequence.Files[0];
                    if (!sequenceAnswers.TryGetValue(group, out choice))
                    {
                        choice = AskSequence(sequence);
                        sequenceAnswers[group] = choice;
                    }
                    else if (choice != null && choice.AsSequence) continue;   // aynı dizinin başka karesi: dizi zaten eklendi
                    if (choice == null) continue;                             // İptal
                }

                if (choice != null && choice.AsSequence)
                {
                    ImportResult frames = await ImportSequenceWithProgressAsync(sequence.Files[0], choice.Fps);
                    if (frames == null || IsDisposed) return;
                    if (Session.Document.Media == null && !(append && MediaAdder.StartsWithImages(Session.Document)))
                    {
                        ApplyMainMedia(frames, sequence.Files[0], choice.Fps.ToString());   // ilk "video": tuval dizinin boyutu
                        cursor = Math.Max(cursor, MyProject.Engine.Timeline.ProjectDurationMs(Session.Document));
                        continue;
                    }
                    media = MediaAdder.FromSequence(frames, sequence.Files[0], choice.Fps);
                    if (frames.Warnings.Count > 0) note = UiText.F("beats.warning", KnownText.Localize(frames.Warnings[0]));
                }
                else if (kind == MediaRef.VideoKind)
                {
                    if (Session.Document.Media == null && !(append && MediaAdder.StartsWithImages(Session.Document)))
                    {
                        await OpenVideoAsync(path);   // ilk video: tuval videonun boyutu olur
                        if (!append) cursor = Math.Max(cursor, MyProject.Engine.Timeline.ProjectDurationMs(Session.Document));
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
                long at = cursor;
                Track main = toEnd ? MediaAdder.MainVideoTrack(Session.Document) : null;
                if (toEnd) at = main == null ? 0 : MediaAdder.EndOf(main);
                JArray commands = MediaAdder.BuildAdd(Session.Document, media, at, main != null ? main.Id : trackHint, newTrackAt, out length, out trackId);
                CommandResult result = Session.ExecuteBatch(commands);
                if (!result.Ok) { ShowStatus(EffectListView.ErrorText(result), true); return; }
                string clipId = result.CreatedIds.LastOrDefault();
                if (clipId != null) _timeline.SelectById(clipId);
                if (main != null)
                {
                    appended++;
                    ShowAppended(clipId, appended, media.DisplayName, note);
                    continue;   // oynatma kafasındaki yer ses dosyalarına kalır
                }
                ShowStatus(UiText.F("editor.mediaAdded", media.DisplayName, Seconds(at), note), note.Length > 0);
                if (toEnd) continue;
                cursor += length;
                newTrackAt = -1;
                trackHint = null;   // sonraki dosya ilk dosyanın bittiği yerde, uygun boş iz aranır
            }
            if (blocked) ShowStatus(UiText.T("editor.mainLocked"), true);
        }

        /// <summary>Ana videonun sonuna ekleneni görünür kılar (çizgi ona kayar) ve ne olduğunu, üst üste koymanın yolunu söyler.</summary>
        private void ShowAppended(string clipId, int count, string fileName, string note)
        {
            ClipItem clip = clipId == null ? null : Session.Document.FindClip(clipId);
            if (clip != null) _timeline.ScrollToSpan(clip.StartMs, MyProject.Engine.Timeline.ClipEndMs(clip));
            ShowStatus(count > 1 ? UiText.F("editor.appendedMany", count, note) : UiText.F("editor.appended", Path.GetFileNameWithoutExtension(fileName), note), note.Length > 0);
        }

        // ---------------------------------------------------------------- Klibin dosyasını değiştir, ana video

        /// <summary>
        /// Klipte sağ tık → "Değiştir…" (G97 §B): dosya sorar, klip yeni dosyaya geçer; yeri, efektleri ve ayarları kalır. Bölünmüş klipte yalnız o parça
        /// değişir. Klibin dosyası kayıpsa bu bir yeniden bağlamadır: aynı kayıp dosyayı kullanan bütün klipler yenisine geçer. Hata fırlatmaz.
        /// </summary>
        public async Task ReplaceClipAsync(string clipId)
        {
            Track track;
            ClipItem clip = Session.Document.FindClip(clipId, out track);
            if (_importing || clip == null || clip.Generator != null) return;
            MediaRef old = Session.Document.FindMedia(clip.Media);
            string title = ClipReplacer.IsMissing(old) ? UiText.F("project.locateVideo", Path.GetFileName(old.SourcePath ?? old.Path)) : UiText.T("editor.replaceTitle");
            string[] files = PickMediaFiles(track.Kind, title, false);
            if (files == null || files.Length == 0) return;
            string path = files[0], name = Path.GetFileName(path), kind = MediaFileKinds.KindOf(path);
            if (kind == null || (kind == MediaRef.AudioKind) != (track.Kind == ProjectDocument.AudioKind))
            {
                ShowStatus(track.Kind == ProjectDocument.AudioKind ? UiText.F("editor.replaceNeedsAudio", name) : UiText.F("editor.replaceNeedsVideo", name), true);
                return;
            }
            if (!File.Exists(path)) { ShowStatus(UiText.F("media.notFound", name), true); return; }

            ProbedMedia media;
            ImportResult imported = null;
            string sequenceFps = null;
            PngSequenceInfo sequence = kind == MediaRef.ImageKind ? PngSequence.Detect(path) : null;
            SequenceChoice choice = sequence == null ? null : AskSequence(sequence);
            if (sequence != null && choice == null) return;
            if (choice != null && choice.AsSequence)
            {
                path = sequence.Files[0];
                imported = await ImportSequenceWithProgressAsync(path, choice.Fps);
                if (imported == null || IsDisposed) return;
                sequenceFps = choice.Fps.ToString();
                media = MediaAdder.FromSequence(imported, path, choice.Fps);
            }
            else if (kind == MediaRef.VideoKind)
            {
                imported = await ImportWithProgressAsync(path);
                if (imported == null || IsDisposed) return;   // iptal ya da hata: içe aktarıcı durum yazısını gösterdi
                media = MediaAdder.FromImport(imported, path);
            }
            else
            {
                string error = MediaAdder.Probe(path, out media);
                if (error != null) { ShowStatus(error, true); return; }
            }

            ProjectDocument doc = Session.Document;   // beklerken değişmiş olabilir
            clip = doc.FindClip(clipId);
            if (clip == null) return;
            old = doc.FindMedia(clip.Media);
            bool relink = ClipReplacer.IsMissing(old);
            List<string> targets = relink ? doc.Tracks.SelectMany(t => t.Clips).Where(c => c.Media == old.Id).Select(c => c.Id).ToList() : new List<string> { clipId };
            // Kayıp ana video: aynı medya yeni dosyayı gösterir (oynatıcı ve proje süresi ona bağlı); ötekilerde klibin medyası değişir
            bool main = relink && imported != null && ReferenceEquals(old, doc.Media);
            ClipReplacer swap = main ? ClipReplacer.Relink(doc, ProjectController.MediaArgs(imported, path, sequenceFps)) : ClipReplacer.Swap(doc, targets, media, relink);
            CommandResult r = swap.Run(Session);
            if (!r.Ok) { ShowStatus(EffectListView.ErrorText(r), true); return; }
            _timeline.SelectById(clipId);
            string text = relink ? UiText.F("editor.relinked", name, targets.Count) : UiText.F("editor.replaced", name);
            if (swap.Shortened == 1) text += " " + UiText.F("editor.replaceShortened", ShortSeconds(swap.OldLengthMs), ShortSeconds(swap.NewLengthMs));
            else if (swap.Shortened > 1) text += " " + UiText.F("editor.replaceShortenedMany", swap.Shortened);
            ShowStatus(text, false);
        }

        /// <summary>Kullanıcıya gösterilen süre: "2,5 sn".</summary>
        private static string ShortSeconds(long ms) { return UiText.F("common.seconds", UiText.Number(ms / 1000.0, "0.##")); }

        /// <summary>Boş projenin ilk videosu: çalışma kopyasına çevirir (arka planda, iptal edilebilir) ve ana video yapar (tuval onun boyutu olur). Hata fırlatmaz: durum çubuğuna yazar.</summary>
        public async Task OpenVideoAsync(string path)
        {
            ImportResult imported = await ImportWithProgressAsync(path);
            if (imported == null || IsDisposed) return;
            ApplyMainMedia(imported, path, null);
        }

        // Hazır çalışma kopyasını ana video yapar (video ya da G83 PNG dizisi)
        private void ApplyMainMedia(ImportResult imported, string path, string sequenceFps)
        {
            // setMedia: çalışma kopyası + orijinal video (proje dosyası ikisini de hatırlar). Oynatıcıyı OnSessionChanged açar.
            CommandResult result = Session.Execute("setMedia", ProjectController.MediaArgs(imported, path, sequenceFps));
            if (!result.Ok)
            {
                ShowStatus(EffectListView.ErrorText(result), true);
                return;
            }
            VideoInfo info = imported.WorkingInfo;
            string warn = result.Warnings.Count > 0 ? UiText.F("beats.warning", EngineText.Warnings(result)[0]) : imported.Warnings.Count > 0 ? UiText.F("beats.warning", KnownText.Localize(imported.Warnings[0])) : "";
            ShowStatus(UiText.F("editor.videoOpened", Path.GetFileName(path), info.DisplayWidth, info.DisplayHeight, info.Fps.Value.ToString("0.##", CultureInfo.CurrentCulture), warn), warn.Length > 0);
        }

        /// <summary>
        /// Videoyu çalışma kopyasına çevirir: arka planda, ilerleme çubuğu + İptal ile. Belgeye dokunmaz. Hata fırlatmaz:
        /// iptal/hatada durum çubuğuna yazar ve null döner. (Proje açılırken kayıp video da bu yoldan yeniden hazırlanır.)
        /// </summary>
        private Task<ImportResult> ImportWithProgressAsync(string path)
        {
            return RunImportAsync(path, (progress, ct) => MediaImporter.Import(path, progress, ct));
        }

        // G83: PNG dizisi de aynı ilerleme çubuğu + İptal ile hazırlanır
        private Task<ImportResult> ImportSequenceWithProgressAsync(string firstFrame, FrameRate fps)
        {
            return RunImportAsync(firstFrame, (progress, ct) => MediaImporter.ImportSequence(firstFrame, fps, progress, ct));
        }

        private async Task<ImportResult> RunImportAsync(string path, Func<IProgress<double>, CancellationToken, ImportResult> import)
        {
            if (_importing) return null;
            _importing = true;
            _importCts = new CancellationTokenSource();
            CancellationToken ct = _importCts.Token;
            _status.Percent = 0;
            UpdateButtons();
            ShowStatus(UiText.F("editor.preparingVideo", Path.GetFileName(path)), false);

            var progress = new Progress<double>(v => { if (_importing && !IsDisposed) _status.Percent = (int)Math.Max(0, Math.Min(100, Math.Round(v * 100))); });
            try
            {
                ImportResult imported = await Task.Run(() => import(progress, ct), ct);
                return IsDisposed ? null : imported;
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) ShowStatus(UiText.T("editor.openCancelled"), false);
                return null;
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    ShowStatus(UiText.F("editor.openFailedStatus", ex.Message), true);
                    ShowBlockingError(UiText.F("editor.openFailedDialog", ex.Message));
                }
                return null;
            }
            finally
            {
                _importing = false;
                if (_importCts != null) { _importCts.Dispose(); _importCts = null; }
                if (!IsDisposed)
                {
                    _status.Percent = -1;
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
            FrameRate docFps;   // G59: videosuz projede oynatma çubuğu ve tam ekran belgenin kare hızını kullanır (yol değişmese de: null → null)
            if (m == null && HasPreviewContent && FrameRate.TryParse(Session.Document.Fps, out docFps) && docFps.IsValid
                && (docFps.Num != _transport.Fps.Num || docFps.Den != _transport.Fps.Den)) _transport.Fps = docFps;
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

        /// <summary>G83: seçilen PNG bir dizinin parçası: dizi mi, tek resim mi? null = İptal. (Testte değiştirilebilir.)</summary>
        internal virtual SequenceChoice AskSequence(PngSequenceInfo sequence)
        {
            return SequenceImportDialog.Ask(this, sequence);
        }

        /// <summary>Gerçekten engelleyici hata (video hiç açılamadı). Test alt sınıfları susturabilir.</summary>
        protected virtual void ShowBlockingError(string message)
        {
            MessageBox.Show(this, message, TitleBase, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        // ---------------------------------------------------------------- Proje menüsü ve kurtarma önerisi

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
                if (!IsDisposed) ShowStatus(UiText.F("editor.projectOpFailed", ex.Message), true);
            }
        }

        /// <summary>Kurtarma önerisine verilen yanıt.</summary>
        public enum RecoveryAnswer
        {
            Open,
            Delete,
            Later
        }

        /// <summary>Kalmış otomatik kayıt varsa üst çubuğun altındaki bildirim satırında "Kurtarılmış proje bulundu: ad, tarih. Aç / Sil / Sonra" (pencere açmaz).</summary>
        public void ShowRecoveryOffer()
        {
            if (IsDisposed) return;
            _recoveryOffer = Project.FindRecovery();
            bool show = _recoveryOffer != null;
            if (show)
                _shell.Notice.Message = UiText.F("editor.recoveryFound", _recoveryOffer.Name, _recoveryOffer.SavedAt.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture));
            SetRecoveryVisible(show);
        }

        private void SetRecoveryVisible(bool visible)
        {
            _shell.Notice.Visible = visible;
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
                ShowStatus(UiText.F("editor.recoveryDeleted", offer.Name), false);
                ShowRecoveryOffer();   // daha eski bir kayıt varsa onu öner
            }
        }

        // ---------------------------------------------------------------- Kareyi PNG kaydet

        private async Task PickAndSavePngAsync()
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = UiText.T("editor.saveFrameTitle");
                dlg.Filter = UiText.T("editor.pngFilter");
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
            if (!HasPreviewContent)
            {
                ShowStatus(UiText.T("editor.openVideoFirst"), true);
                return null;
            }
            long length = RenderService.ProjectLengthMs(doc);   // tek videoda videonun süresi, ötekilerde zaman çizgisinin sonu (G94)
            long ms = Math.Max(0, Math.Min(_transport.PlayheadMs, length - 1));
            ShowStatus(UiText.T("editor.savingFrame"), false);
            // Kendi Renderer'ını kurup bırakan self-contained çağrı: arka planda çalışır, UI'yı kilitlemez
            RenderFrameResult r = await Task.Run(() => RenderService.RenderFrameToPng(doc, _effects, ms, pngPath));
            if (IsDisposed) return r;
            if (r.Ok) ShowStatus(UiText.F("editor.frameSaved", pngPath, r.Width, r.Height), false);
            else ShowStatus(EngineText.Line(r.Errors[0]), true);
            return r;
        }

        // ---------------------------------------------------------------- Dışa aktar

        private void OpenExportDialog()
        {
            if (!HasPreviewContent) return;
            if (Player.IsPlaying) Player.Pause();
            using (var dlg = new Export.ExportDialog(Session.Snapshot(), _effects, _videoName ?? Project.ProjectName))   // videosuz: dosya adı projeden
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
                if (keyData == (Keys.Control | Keys.E)) { if (_exportButton.Enabled) OpenExportDialog(); return true; }
                if (keyData == (Keys.Control | Keys.K) && _shortcuts.Resolve(keyData) == null) { _search.Open(); return true; }   // G98: arama
                if (keyData == Keys.Escape && _preview.CancelEyedropper()) { ShowStatus(UiText.T("editor.eyedropperCancelled"), false); return true; }   // G63
                if (keyData == Keys.Escape && _inspector.StopSweep()) return true;   // süren "Göster"i durdur
                if (keyData == Keys.Escape && (_gizmo.CameraMode || _gizmo.Mode != GizmoMode.Transform) && !IsTypingFocused())
                {
                    // G57-B: Esc önce kamera/kırp/maske kipinden çıkar (ikinci Esc seçimi bırakır)
                    if (_gizmo.Mode != GizmoMode.Transform) _gizmo.Mode = GizmoMode.Transform; else { _gizmo.CameraMode = false; UpdateInspectorKind(); }
                    return true;
                }
                // G57-B: önizleme odaktayken oklar seçili klibi/yazıyı 1 px (Shift 10 px) kaydırır; başka yerde oklar kare/oynatma kısayolu olarak kalır
                if (_preview.ContainsFocus && (keyData & Keys.KeyCode) >= Keys.Left && (keyData & Keys.KeyCode) <= Keys.Down && _gizmo.Nudge(keyData)) return true;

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
                case ShortcutMap.AddMedia: AddMediaFromUi(); return true;   // düğmesi kapalı bir panelde olabilir: PerformClick işlemezdi
                case ShortcutMap.CropMode: return ToggleCropMode();
            }
            return false;
        }

        /// <summary>C: seçili klip/fotoda kırp kipini açar/kapatır (önizlemede kenar tutamakları). Klip seçili değilse tuş tüketilmez.</summary>
        private bool ToggleCropMode()
        {
            IReadOnlyList<string> ids = _timeline.SelectedIds;
            ClipItem clip = ids.Count == 1 ? Session.Document.FindClip(ids[0]) : null;
            if (clip == null || clip.Transform == null) { ShowStatus(UiText.T("editor.cropNeedsItem"), true); return true; }
            _gizmo.CameraMode = false;
            _gizmo.Mode = _gizmo.Mode == GizmoMode.Crop ? GizmoMode.Transform : GizmoMode.Crop;
            ShowStatus(_gizmo.Mode == GizmoMode.Crop ? UiText.T("editor.cropOn") : UiText.T("editor.cropOff"), false);
            return true;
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
