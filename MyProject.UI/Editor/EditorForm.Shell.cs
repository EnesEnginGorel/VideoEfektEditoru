using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
using MyProject.UI.Controls;
using MyProject.UI.Editor.Beats;
using MyProject.UI.Editor.Shell;
using MyProject.UI.Effects;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G98 "Sakin" kabuk: hangi parça nerede durur. Var olan parçalar (kütüphane, denetçiler, karıştırıcı, oynatma, zaman çizgisi) yeniden yazılmadı,
    // yalnız yeni yerlerine kondu. Düzenin kendisi Shell\EditorShell'de; burada içerik verilir ve düğmeler var olan eylemlere bağlanır.
    public partial class EditorForm
    {
        // Sol şeridin bölümleri (ShowSection anahtarı)
        public const string SectionMedia = "medya", SectionEffects = "efekt", SectionTransitions = "gecis", SectionCombos = "kombo",
            SectionText = "yazi", SectionSound = "ses", SectionBeats = "vurus";

        private EditorShell _shell;
        private readonly StatusView _status = new StatusView();
        private readonly TimelineToolbar _tools = new TimelineToolbar { Dock = DockStyle.Top };
        private readonly EditorSearch _search = new EditorSearch();
        private readonly IconButton _backButton = new IconButton { Glyph = IconGlyphs.Back, ToolTipText = UiText.T("shell.back") };
        private readonly IconButton _historyButton = new IconButton { Glyph = IconGlyphs.ChevronDown, ToolTipText = UiText.T("shell.historyTip") };
        private readonly EditStripButton _cropButton = new EditStripButton { Glyph = IconGlyphs.Crop, Label = UiText.T("shell.crop"), AccessibleName = UiText.T("shell.crop") };
        private readonly EditStripButton _safeAreaButton = new EditStripButton { Glyph = IconGlyphs.SafeArea, Label = UiText.T("shell.safeArea"), AccessibleName = UiText.T("shell.safeArea") };
        private readonly EditStripButton _duplicateButton = new EditStripButton { Glyph = IconGlyphs.Copy, Label = UiText.T("shell.duplicate"), AccessibleName = UiText.T("shell.duplicate") };
        private readonly EditStripButton _markerButton = new EditStripButton { Glyph = IconGlyphs.Flag, Label = UiText.T("shell.marker"), AccessibleName = UiText.T("shell.marker") };
        private readonly ProjectPanel _projectPanel = new ProjectPanel { Visible = false };
        private MediaPanel _mediaPanel;
        private TextPanel _textPanel;
        private BeatsPanel _beatsPanel;
        private BeatGroupPanel _beatGroup;
        private string _beatGroupId;   // sağda sonucu gösterilen vuruş grubu; seçim değişince kalkar
        private readonly Label _pageTitle = new Label { Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
        private readonly Dictionary<string, RailButton> _rail = new Dictionary<string, RailButton>(StringComparer.Ordinal);
        private string _section = SectionMedia;
        private bool _sectionChosen;      // kullanıcı şeritten bir bölüm seçti: içerik gelince kendiliğinden değiştirme
        private bool _hadContent;

        // ---------------------------------------------------------------- Test/tanı

        public EditorShell Shell { get { return _shell; } }
        public EditorSearch Search { get { return _search; } }
        public MediaPanel MediaPanel { get { return _mediaPanel; } }
        public TextPanel TextPanel { get { return _textPanel; } }
        public BeatsPanel BeatsPanel { get { return _beatsPanel; } }
        public BeatGroupPanel BeatGroupPanel { get { return _beatGroup; } }
        /// <summary>Seçili yazının sekmeleri: Metin, Görünüm, Hareket, Kelime.</summary>
        public SegmentedTabs TextTabs { get { return EnsureTextInspector().TabBar; } }
        public ProjectPanel ProjectPanel { get { return _projectPanel; } }
        public StatusView StatusArea { get { return _status; } }
        /// <summary>Zaman çizgisinin araç satırı.</summary>
        public TimelineToolbar Tools { get { return _tools; } }
        public EditStripButton CropButton { get { return _cropButton; } }
        public EditStripButton SafeAreaButton { get { return _safeAreaButton; } }
        public EditStripButton DuplicateButton { get { return _duplicateButton; } }
        public EditStripButton MarkerButton { get { return _markerButton; } }
        public IconButton BackButton { get { return _backButton; } }
        public IconButton HistoryButton { get { return _historyButton; } }
        public EmptyStateView EmptyView { get { return _emptyView; } }
        public RailButton RailButtonFor(string section) { return _rail[section]; }
        /// <summary>Açık bölüm; sol panel kapalıysa null.</summary>
        public string CurrentSection { get { return _shell.LeftOpen ? _section : null; } }
        /// <summary>Durum iletisi, TEK satır (pencereye sığmazsa "…"). Ekranda araç satırının ortasında en çok iki satıra sarılır.</summary>
        public string StatusText { get { return _statusLine; } }
        private string _statusLine = "";

        // ---------------------------------------------------------------- Kurulum

        private void BuildShell()
        {
            Text = TitleBase;
            KeyPreview = true;
            StartPosition = FormStartPosition.CenterScreen;
            // Başlangıç 1280x800, en küçük 960x600: UiTheme katları (K-028: formda sihirli piksel yok)
            ClientSize = new Size(UiTheme.SidePanelWidth * 4, UiTheme.Gap * 100);
            MinimumSize = new Size(UiTheme.SidePanelWidth * 3, UiTheme.Gap * 75);

            _shell = new EditorShell(_toolbar);
            BuildTopBar();
            BuildLeft();
            BuildCenter();
            BuildRight();
            BuildTimeline();
            _shell.Notice.AddButton(UiText.T("editor.open"), async () => await AnswerRecoveryAsync(RecoveryAnswer.Open));
            _shell.Notice.AddButton(UiText.T("common.delete"), async () => await AnswerRecoveryAsync(RecoveryAnswer.Delete));
            _shell.Notice.AddButton(UiText.T("editor.later"), async () => await AnswerRecoveryAsync(RecoveryAnswer.Later));
            Controls.Add(_shell);
            ShowSection(SectionMedia);

            // Dosya forma / önizlemeye sürüklenebilir: bırakmayı kabul eden her kontrol aynı yola gider
            AllowDrop = true;
            foreach (Control c in new Control[] { _shell.Center, _preview, _preview.Surface, _emptyView, _emptyView.OpenButton, _mediaPanel, _addMediaButton })
            {
                c.AllowDrop = true;
                c.DragEnter += (s, e) => AcceptVideoFile(e);
                c.DragOver += (s, e) => AcceptVideoFile(e);
                c.DragDrop += (s, e) => DropVideoFile(e);
            }
        }

        private void BuildTopBar()
        {
            ThemeToolStripRenderer.Style(_projectMenu);
            RebuildProjectMenu();
            _projectButton.Font = UiTheme.BoldFont;
            _projectButton.AccessibleName = UiText.T("editor.projectMenu");
            _toolTip.SetToolTip(_projectButton, UiText.T("editor.projectButtonTip"));
            _exportButton.AccessibleName = UiText.T("editor.exportName");
            _exportButton.Size = new Size(ButtonWidthFor(_exportButton.Text), UiTheme.ControlHeight + UiTheme.Space1);
            _toolTip.SetToolTip(_exportButton, UiText.T("editor.exportTip"));
            _saveButton.Size = new Size(Math.Max(ButtonWidthFor(UiText.T("common.save")), ButtonWidthFor(UiText.T("shell.saved"))) + UiTheme.Space3, UiTheme.ControlHeight);
            _beats.PlatformButton.Size = new Size(UiTheme.ButtonWidth - UiTheme.Space3, UiTheme.ControlHeight);
            _toolTip.SetToolTip(_beats.PlatformButton, UiText.T("shell.ratioTip"));
            _historyButton.Click += (s, e) => ShowPage(_tabs.SelectedIndex == 2 ? 0 : 2);
            _backButton.Click += (s, e) => CloseFromUi();
            _search.Provider = SearchEntries;
            UpdateNameButton();
            _toolbar.Place(new Control[] { _backButton, _projectButton, _saveButton }, _search,
                new Control[] { _undoButton, _redoButton, _historyButton, _beats.PlatformButton, _exportButton });
        }

        /// <summary>‹ düğmesi: X'e basmakla aynı (kaydedilmemiş değişiklik sorulur), editör kapanınca Projelerim görünür.</summary>
        private void CloseFromUi()
        {
            _userCloseRequested = true;
            try { Close(); }
            finally { if (!IsDisposed) _userCloseRequested = false; }
        }

        private void BuildLeft()
        {
            _mediaPanel = new MediaPanel(_addMediaButton);
            _textPanel = new TextPanel(_addTextButton);
            _beatsPanel = new BeatsPanel(_beats, () => Session, _effects, _library);
            _beatsPanel.GroupChosen += ShowBeatGroup;
            _beatsPanel.PlacesChanged += (s, e) => UpdateBeatPlaces();
            _mediaPanel.MediaChosen += AddProjectMedia;
            _mediaPanel.BackgroundChosen += code => AddGeneratorFromUi(code);
            _textPanel.StyleChosen += style => AddTextFromUi(null, null, style);
            _textPanel.SrtRequested += (s, e) => EnsureTextInspector().ImportSrt();
            _textPanel.SrtWordsToggle.CheckedChanged += (s, e) => EnsureTextInspector().SrtSplitWords = _textPanel.SrtWordsToggle.Checked;
            _libraryPanel.ProjectEffectsRequested += (s, e) => ShowPage(1);
            _libraryPanel.SelectedTabChanged += (s, e) => ShowSection(SectionOfTab(_libraryPanel.SelectedTabKey));
            foreach (Control c in new Control[] { _libraryPanel, _mediaPanel, _textPanel, _mixerPanel, _beatsPanel })
            {
                c.Dock = DockStyle.Fill;
                c.Visible = false;
                _shell.LeftCard.Controls.Add(c);
            }

            AddRail(SectionMedia, RailIcon.Media, UiText.T("shell.media"), UiText.T("shell.mediaTip"));
            AddRail(SectionEffects, RailIcon.Effect, UiText.T("shell.effect"), UiText.T("shell.effectTip"));
            AddRail(SectionTransitions, RailIcon.Transition, UiText.T("shell.transition"), UiText.T("shell.transitionTip"));
            AddRail(SectionCombos, RailIcon.Combo, UiText.T("shell.combo"), UiText.T("shell.comboTip"));
            AddRail(SectionText, RailIcon.Text, UiText.T("shell.text"), UiText.T("shell.textTip"));
            AddRail(SectionSound, RailIcon.Sound, UiText.T("shell.sound"), UiText.T("editor.mixerTip"));
            AddRail(SectionBeats, RailIcon.Beat, UiText.T("shell.beat"), UiText.T("shell.beatTip"));
        }

        private void AddRail(string section, RailIcon icon, string text, string tip)
        {
            RailButton b = _shell.Rail.Add(icon, text, tip);
            b.Click += (s, e) =>
            {
                _sectionChosen = true;
                if (_shell.LeftOpen && _section == section) CloseSection(); else ShowSection(section);
            };
            _rail[section] = b;
        }

        private static string SectionOfTab(string tab)
        {
            return tab == LibraryPanel.TabTransitions ? SectionTransitions : tab == LibraryPanel.TabPacks ? SectionCombos : SectionEffects;
        }

        /// <summary>Sol panelde bir bölümü açar.</summary>
        public void ShowSection(string section)
        {
            _section = section;
            Control page = section == SectionMedia ? _mediaPanel : section == SectionText ? _textPanel : section == SectionSound ? _mixerPanel
                : section == SectionBeats ? (Control)_beatsPanel : _libraryPanel;
            if (page == _libraryPanel && SectionOfTab(_libraryPanel.SelectedTabKey) != section)
                _libraryPanel.SelectTab(section == SectionTransitions ? LibraryPanel.TabTransitions : section == SectionCombos ? LibraryPanel.TabPacks : LibraryPanel.TabEffects);
            _shell.LeftCard.SuspendLayout();
            page.Visible = true;
            page.BringToFront();
            foreach (Control c in _shell.LeftCard.Controls) if (c != page) c.Visible = false;
            _shell.LeftCard.ResumeLayout(true);
            _shell.LeftOpen = true;
            foreach (var pair in _rail) pair.Value.Checked = pair.Key == section;
            if (page == _beatsPanel) _beatsPanel.RefreshState(!_importing);
        }

        /// <summary>Sol paneli kapatır; önizleme genişler. Şeritteki herhangi bir bölüm yeniden açar.</summary>
        public void CloseSection()
        {
            foreach (Control c in _shell.LeftCard.Controls) c.Visible = false;
            _shell.LeftOpen = false;
            foreach (RailButton b in _rail.Values) b.Checked = false;
        }

        private void BuildCenter()
        {
            _emptyView.Dock = DockStyle.Fill;
            _preview.Dock = DockStyle.Fill;
            _compareButton.Glyph = IconGlyphs.Compare;
            _toolTip.SetToolTip(_cameraButton, UiText.T("editor.cameraTip"));
            _toolTip.SetToolTip(_compareButton, UiText.T("editor.compareTip"));
            _toolTip.SetToolTip(_safeAreaButton, UiText.T("beats.safeAreaTip"));
            _cropButton.Click += (s, e) => ToggleCropMode();
            _safeAreaButton.Click += (s, e) => _beats.ToggleSafeArea();
            _beats.SafeAreaChanged += (s, e) => _safeAreaButton.Checked = _beats.SafeAreaVisible;
            _gizmo.StateChanged += (s, e) => _cropButton.Checked = _gizmo.Mode == GizmoMode.Crop;
            _transport.Dock = DockStyle.Bottom;
            _transport.UseEditorLayout(_compareButton, _cameraButton, _cropButton, _safeAreaButton);
            _shell.Center.Controls.Add(_preview);
            _shell.Center.Controls.Add(_emptyView);
            _shell.Center.Controls.Add(_transport);
        }

        private void BuildRight()
        {
            // Asıl TabControl (testler TabPages kullanıyor) başlıksızdır; 1. ve 2. sayfa bağlantıdan açılır, başlığındaki × ile kapanır
            var tabs = new HeaderlessTabControl { Dock = DockStyle.Fill };
            var settings = new ShellPage(UiText.T("editor.parameters"));
            _inspector.Dock = DockStyle.Fill;
            _projectPanel.Dock = DockStyle.Fill;
            _projectPanel.Padding = new Padding(UiTheme.Space2);
            foreach (Panel host in new[] { _textHost, _layerHost, _transitionHost }) { host.Dock = DockStyle.Fill; host.Visible = false; }
            settings.Controls.Add(_inspector);
            settings.Controls.Add(_layerHost);
            settings.Controls.Add(_textHost);
            settings.Controls.Add(_transitionHost);
            settings.Controls.Add(_projectPanel);
            _beatGroup = new BeatGroupPanel(_beats, () => Session, _effects) { Dock = DockStyle.Fill, Visible = false };
            _beatGroup.PlayFromStart += (s, e) => { SeekToMs(0); if (!Player.IsPlaying) _transport.HandleKey(Keys.Space); };
            settings.Controls.Add(_beatGroup);
            // G59: üretici ayarları açıkken denetçinin üstünde "← Klip ayarlarına dön"
            _generatorBack.Dock = DockStyle.Fill;
            _generatorBackHost.Dock = DockStyle.Top;
            _generatorBackHost.Height = UiTheme.ControlHeight + UiTheme.Space2;
            _generatorBackHost.Padding = new Padding(UiTheme.Space1);
            _generatorBackHost.Visible = false;
            _generatorBackHost.Controls.Add(_generatorBack);
            settings.Controls.Add(_generatorBackHost);
            var list = new ShellPage(UiText.T("shell.projectEffects"));
            _effectList.Dock = DockStyle.Fill;
            list.Controls.Add(_effectList);
            var history = new ShellPage(UiText.T("editor.history"));
            _historyPanel.Dock = DockStyle.Fill;
            history.Controls.Add(_historyPanel);
            tabs.TabPages.AddRange(new[] { settings, list, history });
            tabs.SelectedIndex = 0;          // TabControl tutamak oluşmadan -1 verebilir
            _tabs = tabs;

            _pageTitle.Font = UiTheme.BoldFont;
            _pageHeader = new Panel { Dock = DockStyle.Top, Height = UiTheme.ControlHeight + UiTheme.Space1, Padding = new Padding(UiTheme.Space2, UiTheme.Space1, 0, 0), Visible = false };
            var close = new IconButton { Dock = DockStyle.Right, Glyph = IconGlyphs.Close, ToolTipText = UiText.T("shell.closePage") };
            close.Click += (s, e) => ShowPage(0);
            _pageHeader.Controls.Add(_pageTitle);
            _pageHeader.Controls.Add(close);
            tabs.SelectedIndexChanged += (s, e) =>
            {
                _pageHeader.Visible = tabs.SelectedIndex > 0;
                if (tabs.SelectedIndex > 0) _pageTitle.Text = tabs.SelectedTab.Text;
                _historyButton.Checked = tabs.SelectedIndex == 2;
            };
            _shell.RightCard.Controls.Add(tabs);
            _shell.RightCard.Controls.Add(_pageHeader);

            _projectPanel.StepChosen += step =>
            {
                _sectionChosen = true;
                if (step == 0) { ShowSection(SectionMedia); AddMediaFromUi(); }
                else ShowSection(step == 1 ? SectionSound : SectionEffects);
            };
            _projectPanel.BackgroundChosen += color => Report(Session.Execute("setCanvas", new JObject { ["background"] = color }), UiText.F("shell.canvasColorSet", color));
            _projectPanel.MotionBlurChanged += amount =>
            {
                CommandResult r = Session.Execute("setMotionBlur", new JObject { ["amount"] = amount });   // id yok = projenin varsayılanı; art arda gelenler tek geri al adımı
                if (!r.Ok) ShowStatus(EffectListView.ErrorText(r), true);
            };
            _projectPanel.FitChosen += mode => _beats.SetFitMode(mode);
            _beats.FitModeChanged += (s, e) => _projectPanel.Sync(Session.Document, _beats.FitMode);
        }

        /// <summary>Vuruş grubunu seçer, sonucunu sağda gösterir ve kafayı ilk yerine götürür.</summary>
        public void ShowBeatGroup(string groupId)
        {
            ItemGroup g = Session.Document.FindGroup(groupId);
            if (g == null) return;
            ShowPage(0);
            _beatGroupId = groupId;
            _timeline.SelectByIds(g.Items);
            _beatGroupId = groupId;
            List<long> places = BeatRecipe.PlacesOf(Session.Document, g);
            if (places.Count > 0) { SeekToMs(places[0]); _timeline.ScrollToSpan(places[0], places[places.Count - 1]); }
            UpdateInspectorKind();
        }

        /// <summary>Yeniden dizilen (ya da geri alınan) grubun parçaları yeni kimlik alır: seçim aynı grupta kalsın.</summary>
        private void KeepBeatGroup(string groupId)
        {
            ItemGroup g = groupId == null ? null : Session.Document.FindGroup(groupId);
            if (g == null || g.Recipe == null) return;
            if (BeatRecipe.Selected(Session.Document, _timeline.SelectedIds) != g) _timeline.SelectByIds(g.Items);
            _beatGroupId = groupId;
        }

        private void UpdateBeatPlaces()
        {
            if (IsDisposed || _beatGroup == null) return;
            _timeline.BeatPlaces = _beatsPanel.PreviewPlaces ?? (_beatGroupId != null ? _beatGroup.Places : null);
        }

        private void Report(CommandResult r, string ok)
        {
            if (r.Ok) ShowStatus(ok, false); else ShowStatus(EffectListView.ErrorText(r), true);
        }

        /// <summary>Sağ kartın sayfası: 0 = seçilinin ayarları / Proje, 1 = Projedeki efektler, 2 = Geçmiş.</summary>
        public void ShowPage(int index) { _tabs.SelectedIndex = index; }

        /// <summary>
        /// Zaman çizgisi kartı: araç satırı + çizgi. Böl ▾ ve Sil ▾ bölünmüş düğmedir (gövde = ana eylem, ok = menü); ◇ Keyframe kafadaki anda
        /// ekler/kaldırır. Hiçbiri birincil değildir.
        /// </summary>
        private void BuildTimeline()
        {
            _splitButton.SplitMenu = _splitMenu;
            _deleteButton.SplitMenu = _deleteMenu;
            ThemeToolStripRenderer.Style(_splitMenu);
            ThemeToolStripRenderer.Style(_deleteMenu);
            _splitMenu.Opening += (s, e) => RebuildToolMenus();
            _deleteMenu.Opening += (s, e) => RebuildToolMenus();
            RebuildToolMenus();
            _autoKeyButton.Label = UiText.T("shell.autoKey");
            _toolTip.SetToolTip(_autoKeyButton, UiText.T("editor.autoKeyTip"));
            _duplicateButton.Click += (s, e) => _timeline.RunShortcutAction(ShortcutMap.Duplicate);
            _markerButton.Click += (s, e) => _timeline.RunShortcutAction(ShortcutMap.AddMarker);
            // Yer daralınca yazısı ilk kaybolan: Otomatik … en son Böl
            _tools.Place(new[] { _splitButton, _deleteButton, _duplicateButton, _markerButton, null, _prevKeyButton, _keyframeButton, _nextKeyButton, _curveButton, _autoKeyButton },
                new[] { _markerButton, _duplicateButton, _autoKeyButton, _curveButton, _keyframeButton, _deleteButton, _splitButton }, _status, _timeline.DetachZoomPanel());
            _timeline.Dock = DockStyle.Fill;
            _shell.TimelineCard.Controls.Add(_timeline);
            _shell.TimelineCard.Controls.Add(_tools);
        }

        private static int ButtonWidthFor(string text)
        {
            return Math.Max(UiTheme.ButtonWidth * 3 / 4, TextRenderer.MeasureText(text, UiTheme.BodyFont).Width + 2 * UiTheme.Space4);
        }

        // ---------------------------------------------------------------- Üst çubuk: proje adı, kayıt durumu, menü

        /// <summary>Üst çubuktaki proje adı (uzunsa "…" ile kısalır; tamamı pencere başlığında) ve Kaydet / Kaydedildi.</summary>
        private void UpdateNameButton()
        {
            string name = Project.ProjectName;
            _projectButton.Text = ShortenTo(name, UiTheme.ProjectNameMaxWidth, UiTheme.BoldFont) + "  ▾";
            _projectButton.Size = new Size(TextRenderer.MeasureText(_projectButton.Text, UiTheme.BoldFont).Width + 2 * UiTheme.Space3, UiTheme.ControlHeight);
            bool saved = !Project.IsDirty;
            // İki hâl bir bakışta ayrılsın: kaydedilecek bir şey varsa çerçeveli "Kaydet" düğmesi; yoksa yalnız soluk "Kaydedildi" yazısı
            _saveButton.Text = saved ? UiText.T("shell.saved") : UiText.T("common.save");
            _saveButton.LeadingGlyph = saved ? "" : IconGlyphs.Save;
            _saveButton.Kind = !saved ? ButtonKind.Secondary : ButtonKind.Ghost;
            _saveButton.Quiet = saved;
            _toolTip.SetToolTip(_saveButton, saved ? UiText.T("shell.savedTip") : UiText.T("editor.saveTip"));
            _saveButton.AccessibleName = _saveButton.Text;
        }

        private static string ShortenTo(string text, int width, Font font)
        {
            if (TextRenderer.MeasureText(text, font).Width <= width) return text;
            while (text.Length > 1 && TextRenderer.MeasureText(text + "…", font).Width > width) text = text.Substring(0, text.Length - 1);
            return text.TrimEnd() + "…";
        }

        /// <summary>Proje menüsü her açılışta yeniden kurulur (son projeler listesi, dosyaların varlığı ve açık/kapalı maddeler güncel olsun).</summary>
        private void RebuildProjectMenu()
        {
            _projectMenu.Items.Clear();
            _projectMenu.Items.Add(MenuItem(UiText.T("shell.rename"), null, RenameProjectFromUi));
            _projectMenu.Items.Add(new ToolStripSeparator());
            _projectMenu.Items.Add(MenuItem(UiText.T("editor.new"), null, async () => await RunProjectActionAsync(() => NewProjectAsync())));
            _projectMenu.Items.Add(MenuItem(UiText.T("editor.openEllipsis"), "Ctrl+O", OpenProjectFromUi));
            _projectMenu.Items.Add(MenuItem(UiText.T("common.save"), "Ctrl+S", () => Project.Save()));
            _projectMenu.Items.Add(MenuItem(UiText.T("editor.saveAs"), "Ctrl+Shift+S", () => Project.SaveAs()));
            _projectMenu.Items.Add(RecentMenu());
            _projectMenu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem png = MenuItem(UiText.T("editor.saveFrame"), null, async () => await PickAndSavePngAsync());
            png.Enabled = HasPreviewContent;   // G59: videosuz üretici projesinde de kare kaydedilir
            _projectMenu.Items.Add(png);
            _projectMenu.Items.Add(new ToolStripSeparator());
            _projectMenu.Items.Add(MenuItem(UiTheme.Current == ThemeKind.Dark ? UiText.T("editor.toLight") : UiText.T("editor.toDark"), null, ToggleTheme));
            _projectMenu.Items.Add(MenuItem(UiText.T("shell.shortcuts"), null, OpenShortcutsDialog));
        }

        /// <summary>Koyu ↔ açık tema (proje menüsünde; seçim kalıcıdır).</summary>
        public void ToggleTheme() { UiTheme.SetTheme(UiTheme.Current == ThemeKind.Dark ? ThemeKind.Light : ThemeKind.Dark); }

        private ToolStripMenuItem RecentMenu()
        {
            var recent = new ToolStripMenuItem(UiText.T("editor.recent"));
            ThemeToolStripRenderer.Style(recent.DropDown);
            foreach (string path in Project.RecentProjects)
            {
                string p = path;
                bool exists = File.Exists(p);
                var item = new ToolStripMenuItem(Path.GetFileNameWithoutExtension(p)) { ToolTipText = exists ? p : UiText.F("editor.recentMissing", p) };
                if (!exists) item.ForeColor = UiTheme.MutedText;   // gri ama tıklanabilir (devre dışı öğe tıklanamaz)
                item.Click += async (s, e) => await RunProjectActionAsync(() => Project.OpenRecentAsync(p));
                recent.DropDownItems.Add(item);
            }
            if (recent.DropDownItems.Count == 0) recent.DropDownItems.Add(new ToolStripMenuItem(UiText.T("editor.none")) { Enabled = false });
            return recent;
        }

        // ---------------------------------------------------------------- Durum iletisi

        private void ShowStatus(string text, bool isError)
        {
            text = _timeline.WithoutTrackIds(text);   // iç kimlik kullanıcıya görünmez
            if (text != null && text.Length > MaxStatusLength) text = text.Substring(0, MaxStatusLength) + "…";
            _statusFull = text ?? "";
            string one = _statusFull.Replace("\r", " ").Replace("\n", " ");
            int avail = Math.Max(UiTheme.SidePanelWidth * 2, ClientSize.Width - UiTheme.Space4 * 3);
            _statusLine = ShortenTo(one, avail, UiTheme.BodyFont);
            _statusIsError = isError;
            _status.Show(one, isError);
        }

        // ---------------------------------------------------------------- Sol panelden ekleme

        private async void AddMediaFromUi()
        {
            if (!_importing) await PickAndAppendMediaAsync();
        }

        /// <summary>"Bu projede" kartı: dosyayı yeniden içe aktarmadan bir klip daha koyar (tek geri al adımı). Yer kuralı "Medya" düğmesiyle aynıdır (G97 §A).</summary>
        private void AddProjectMedia(string mediaId)
        {
            MediaRef m = Session.Document.FindMedia(mediaId);
            if (m == null) return;
            long at = _transport.PlayheadMs, length = m.Kind == MediaRef.ImageKind ? 3000 : m.DurationMs;
            var args = new JObject { ["media"] = mediaId, ["startMs"] = at };
            if (m.Kind == MediaRef.ImageKind) args["durationMs"] = length;
            string kind = m.Kind == MediaRef.AudioKind ? ProjectDocument.AudioKind : ProjectDocument.VideoKind;
            Track main = kind == ProjectDocument.VideoKind ? MediaAdder.MainVideoTrack(Session.Document) : null;
            if (main != null && main.Locked) { ShowStatus(UiText.T("editor.mainLocked"), true); return; }
            if (main != null) args["startMs"] = at = MediaAdder.EndOf(main);
            CommandResult r = Session.ExecuteBatch(LayerCommands.AddTimed(Session.Document, "addClip", args, kind, at, length, main == null ? null : main.Id));
            if (!r.Ok) { ShowStatus(EffectListView.ErrorText(r), true); return; }
            string clip = r.CreatedIds.LastOrDefault(id => Session.Document.FindClip(id) != null);
            if (clip != null) _timeline.SelectById(clip);
            if (main != null) ShowAppended(clip, 1, m.SourcePath ?? m.Path, "");
            else ShowStatus(UiText.F("editor.addedAt", Path.GetFileName(m.SourcePath ?? m.Path), Seconds(at)), false);
        }

        /// <summary>Projeye ilk içerik gelince (video eklendi ya da dolu proje açıldı) sıradaki iş efekttir: kullanıcı başka bölüm seçmediyse Efekt açılır.</summary>
        private void FollowContent()
        {
            bool has = HasPreviewContent;
            if (has && !_hadContent && !_sectionChosen && _shell.LeftOpen && _section == SectionMedia) ShowSection(SectionEffects);
            _hadContent = has;
        }

        // ---------------------------------------------------------------- Arama (Ctrl+K)

        /// <summary>Aranabilir her şey: kısayollu eylemler, bölümler, vuruş araçları, proje menüsü, efekt/preset/kombo, arka planlar ve geçişler.</summary>
        private IEnumerable<SearchEntry> SearchEntries()
        {
            string tool = UiText.T("shell.groupTool"), media = UiText.T("shell.media"), effect = UiText.T("shell.effect"), transition = UiText.T("shell.transition"), combo = UiText.T("shell.combo"),
                text = UiText.T("shell.text"), sound = UiText.T("shell.sound"), beat = UiText.T("shell.beat"), clip = UiText.T("search.groupClip"), effectSettings = UiText.T("search.groupEffect"), line = UiText.T("search.groupTimeline");
            // Kutu boşken ilk görünenler: ne eklenebilir, hangi bölümde
            yield return Action(ShortcutMap.Find(ShortcutMap.AddMedia), media, UiText.T("search.addMediaWords"));
            yield return Entry(UiText.T("search.png"), UiText.T("search.pngWords"), media, () => { OpenSection(SectionMedia); AddMediaFromUi(); });
            yield return Entry(UiText.T("search.background"), UiText.T("search.backgroundWords"), media, () => OpenSection(SectionMedia));
            yield return Entry(UiText.T("search.effect"), "fx", effect, () => { OpenSection(SectionEffects); _libraryPanel.ShowEffects(false); });
            yield return Entry(UiText.T("search.favorites"), UiText.T("search.favoritesWords"), effect, () => { OpenSection(SectionEffects); _libraryPanel.ShowEffects(true); });
            yield return Entry(UiText.T("search.presets"), "preset", effect, () => { OpenSection(SectionEffects); _libraryPanel.SelectTab(LibraryPanel.TabPresets); });
            if (_library != null) yield return Entry(UiText.T("search.newEffect"), "sksl shader", effect, () => OpenShaderEditor(EffectTemplates.NewEffectText(UserCodes()), null));
            yield return Entry(UiText.T("search.effectOnClip"), "fx", effect, () => OpenClipTab(LayerInspector.TabEffects));
            yield return Entry(UiText.T("search.transition"), "transition fade", transition, () => OpenSection(SectionTransitions));
            yield return Entry(UiText.T("search.transitionAll"), UiText.T("search.transitionAllWords"), transition, () =>
            {
                if (_timeline.SelectedTransitionId != null) _timeline.ApplyTransitionToAllCuts(_timeline.SelectedTransitionId);
                else { OpenSection(SectionTransitions); ShowStatus(UiText.T("search.selectTransition"), true); }
            });
            yield return Entry(UiText.T("search.combo"), UiText.T("search.comboWords"), combo, () => OpenSection(SectionCombos));
            yield return Entry(UiText.T("search.text"), UiText.T("search.textWords"), text, () => AddTextFromUi());
            yield return Entry(UiText.T("search.textStyles"), "neon", text, () => OpenSection(SectionText));
            yield return Entry(UiText.T("search.srt"), UiText.T("search.srtWords"), text, () => EnsureTextInspector().ImportSrt());
            yield return Entry(UiText.T("search.music"), UiText.T("search.musicWords"), sound, () => OpenSection(SectionSound));
            yield return Entry(UiText.T("beats.placeCard"), UiText.T("search.beatsWords"), beat, () => { OpenSection(SectionBeats); _beatsPanel.ShowSetup(true); });
            yield return Entry(UiText.T("search.tempo"), UiText.T("search.tempoWords"), beat, () => { OpenSection(SectionBeats); _beatsPanel.ShowSetup(false); });
            // Seçili klibin ve efektin ayarları: arama, ayarın durduğu sekmeyi açar
            yield return Entry(TimelineView.ReplaceText, UiText.T("search.replaceWords"), clip, async () => { string id = SelectedClipOrTell(); if (id != null) await ReplaceClipAsync(id); });
            yield return Entry(UiText.T("menu.reverse"), "reverse", clip, () => { string id = SelectedClipOrTell(); if (id != null) _timeline.ToggleReverseSelection(id); });
            yield return Entry(UiText.T("search.speed"), UiText.T("search.speedWords"), clip, () => OpenClipTab(LayerInspector.TabSpeed));
            yield return Entry(UiText.T("search.position"), UiText.T("search.positionWords"), clip, () => OpenClipTab(LayerInspector.TabPicture));
            yield return Entry(UiText.T("search.motion"), UiText.T("search.motionWords"), clip, () => OpenClipTab(LayerInspector.TabMotion));
            yield return Entry(UiText.T("search.strength"), UiText.T("search.strengthWords"), effectSettings, () => OpenEffectTab(ItemInspector.TabSettings));
            yield return Entry(UiText.T("search.music2effect"), UiText.T("search.music2effectWords"), effectSettings, () => OpenEffectTab(ItemInspector.TabMusic));
            yield return Entry(UiText.T("search.mask"), UiText.T("search.maskWords"), effectSettings, () => OpenEffectTab(ItemInspector.TabRegion));
            yield return Entry(UiText.T("search.platform"), "9:16 16:9 reels tiktok youtube shorts", UiText.T("shell.project"), () => _beats.PlatformButton.PerformClick());
            foreach (ShortcutAction a in ShortcutMap.Actions.Where(x => x.Id != ShortcutMap.AddMedia))
                yield return Action(a, a.TimelineScoped ? line : tool, a.Id == ShortcutMap.ToggleKeyframe ? UiText.T("search.keyframeWords") : a.Id == ShortcutMap.Split ? UiText.T("search.splitWords") : null);
            foreach (var pair in _rail)
            {
                string section = pair.Key;
                yield return new SearchEntry { Title = pair.Value.Text, Group = UiText.T("shell.groupPanel"), Run = () => { _sectionChosen = true; ShowSection(section); } };
            }
            yield return new SearchEntry { Title = UiText.T("shell.projectEffects"), Group = UiText.T("shell.groupPanel"), Run = () => ShowPage(1) };
            yield return new SearchEntry { Title = UiText.T("editor.history"), Group = UiText.T("shell.groupPanel"), Run = () => ShowPage(2) };
            foreach (EditStripButton b in new[] { _compareButton, _cameraButton, _safeAreaButton, _autoKeyButton })
            {
                EditStripButton button = b;
                if (b.Enabled) yield return new SearchEntry { Title = b.AccessibleName, Extra = b.Label, Group = tool, Run = button.PerformClick };
            }
            yield return new SearchEntry { Title = UiText.T("transport.fullscreen"), Group = tool, Run = ToggleFullscreen };
            yield return new SearchEntry { Title = UiText.T("editor.exportName"), Group = UiText.T("shell.project"), Keys = "Ctrl+E", Run = OpenExportDialog };
            RebuildProjectMenu();
            foreach (ToolStripMenuItem item in _projectMenu.Items.OfType<ToolStripMenuItem>().Where(i => i.Enabled && !i.HasDropDownItems).ToList())
            {
                ToolStripMenuItem menuItem = item;
                yield return new SearchEntry { Title = item.Text, Group = UiText.T("shell.project"), Keys = item.ShortcutKeyDisplayString, Run = menuItem.PerformClick };
            }
            foreach (ToolStripMenuItem item in _beats.BeatsMenu.Items.OfType<ToolStripMenuItem>().Where(i => i.Enabled))
            {
                ToolStripMenuItem menuItem = item;
                yield return new SearchEntry { Title = item.Text, Group = UiText.T("shell.beat"), Run = menuItem.PerformClick };
            }
            foreach (LibraryPanel.SearchItem item in _libraryPanel.SearchItems())
            {
                LibraryPanel.SearchItem x = item;
                yield return new SearchEntry
                {
                    OnlyWhenTyped = true,
                    Title = x.Title, Extra = x.Extra, Group = x.Data.Kind == TimelineDropKind.Effect ? UiText.T("shell.effect") : x.Data.Kind == TimelineDropKind.Preset ? UiText.T("shell.groupPreset") : UiText.T("shell.combo"),
                    Run = () => PlaceFromLibrary(x.Data, _transport.PlayheadMs, null)
                };
            }
            foreach (LibraryCard card in _mediaPanel.BackgroundCards)
            {
                string code = card.Subtitle;
                yield return new SearchEntry { OnlyWhenTyped = true, Title = card.Title, Group = UiText.T("shell.groupBackground"), Run = () => AddGeneratorFromUi(code) };
            }
            foreach (string name in _libraryPanel.Transitions.Titles)
            {
                string title = name;
                yield return new SearchEntry { OnlyWhenTyped = true, Title = title, Group = transition, Run = () => { _sectionChosen = true; ShowSection(SectionTransitions); _libraryPanel.Transitions.SetSearch(title); } };
            }
        }

        private static SearchEntry Entry(string title, string words, string group, Action run) { return new SearchEntry { Title = title, Extra = words, Group = group, Run = run }; }

        private SearchEntry Action(ShortcutAction a, string group, string words)
        {
            string id = a.Id, keys = _shortcuts.Describe(id);
            return new SearchEntry { Title = a.Label, Extra = words, Group = group, Keys = keys == "—" ? null : keys, Run = () => RunFromSearch(id) };
        }

        private void OpenSection(string section) { _sectionChosen = true; ShowSection(section); }

        /// <summary>Seçili klip; yoksa ne yapılacağını yazar ve null döner.</summary>
        private string SelectedClipOrTell()
        {
            string id = _timeline.SelectedIds.Count == 1 ? _timeline.SelectedIds[0] : null;
            if (id != null && Session.Document.FindClip(id) != null) return id;
            ShowStatus(UiText.T("search.selectClip"), true);
            return null;
        }

        private void OpenClipTab(string tab)
        {
            if (SelectedClipOrTell() == null) return;
            ShowPage(0);
            if (!EnsureLayerInspector().SelectTab(tab)) ShowStatus(UiText.T("search.notHere"), true);
        }

        private void OpenEffectTab(string tab)
        {
            if (_timeline.SelectedItemId == null) { ShowStatus(UiText.T("search.selectEffect"), true); return; }
            ShowPage(0);
            if (!_inspector.SelectTab(tab)) ShowStatus(UiText.T("search.notHere"), true);
        }

        private void RunFromSearch(string action)
        {
            if (_importing) return;
            if (action == ShortcutMap.Undo) _undoButton.PerformClick();
            else if (action == ShortcutMap.Redo) _redoButton.PerformClick();
            else RunShortcut(action);
        }
    }
}
