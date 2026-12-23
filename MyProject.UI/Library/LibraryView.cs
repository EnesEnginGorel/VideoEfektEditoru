using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Entities;
using MyProject.UI.Combos;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Effects;
using MyProject.UI.Packs;
using MyProject.UI.Presets;

namespace MyProject.UI.Library
{
    /// <summary>
    /// Kütüphanem'in içeriği (G47; G88'de pencereden ayrıldı: KutuphanemForm ve ana ekran aynı görünümü gösterir).
    /// Efektlerim · Presetlerim ("Ayarlar") · Kombolarım · Geçişler bir arada, üstte sekmeler ve ortak arama kutusu.
    /// Hiçbir sekmenin iş mantığı burada değil: her sekme eski yönetici formunun İÇERİĞİ olan UserControl'dür
    /// (EffectManagerView, PresetManagerView) ya da kart ızgarası (ComboLibraryView, G89); CRUD, içe/dışa aktarma ve paylaşım aynen onlarda çalışır.
    /// Geçişler sekmesi editördeki TransitionsView'ı (salt okunur kartlar) aynen kullanır; kartı editörün zaman çizgisine sürüklersiniz.
    /// "Editörde kullan": seçili öğe açık editörün oynatma kafasına, çift tıkla aynı yolla eklenir (EditorForm.UseLibraryItem).
    /// Sekmeler İLK açılışta kurulur (pencere hızlı açılsın), pencere göründükten sonra boşta kalan sürede diğerleri de hazırlanır.
    /// </summary>
    public class LibraryView : UserControl
    {
        public const string KeyEffects = "efektler";
        public const string KeyPresets = "ayarlar";
        public const string KeyCombos = "kombolar";
        public const string KeyTransitions = "gecisler";

        private const int SearchDelayMs = 300;

        private readonly SegmentedTabs _tabs = new SegmentedTabs();
        private readonly RoundInputBox _search = new RoundInputBox { PlaceholderText = UiText.T("library.searchPlaceholder"), AccessibleName = UiText.T("library.searchName") };
        private readonly Panel _host = new Panel { Dock = DockStyle.Fill };
        private readonly RoundButton _useButton = new RoundButton { Text = UiText.T("library.useInEditor"), Kind = ButtonKind.Secondary, AccessibleName = UiText.T("library.useInEditor") };
        private readonly Label _hint = new Label();
        private readonly Label _status = new Label();
        private readonly Timer _searchTimer = new Timer { Interval = SearchDelayMs };
        private readonly List<string> _keys = new List<string>();
        private readonly Dictionary<string, Control> _views = new Dictionary<string, Control>();
        private readonly Dictionary<string, string> _appliedSearch = new Dictionary<string, string>();
        private bool _warming;
        private bool _loadedOnce;

        /// <summary>Açık editörü bulur (video açık olanı tercih eder). Testte değiştirilir.</summary>
        public Func<EditorForm> FindEditor { get; set; }

        /// <summary>Açık editör yokken "yeni proje açılsın mı?" sorusu. Varsayılan MessageBox; testte değiştirilir.</summary>
        public Func<string, bool> AskOpenEditor { get; set; }

        /// <summary>Editör penceresini kurar (yeni proje için). Testte değiştirilir.</summary>
        public Func<EditorForm> EditorFactory { get; set; }

        public LibraryView()
        {
            Dock = DockStyle.Fill;

            FindEditor = DefaultFindEditor;
            AskOpenEditor = text => MessageBox.Show(FindForm(), text, UiTerms.LibraryWindow, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            EditorFactory = () => new EditorForm();

            _keys.Add(KeyEffects);
            _keys.Add(KeyPresets);
            _keys.Add(KeyCombos);
            _tabs.Items.Add(UiTerms.TabEffects);
            _tabs.Items.Add(UiTerms.TabPresets);
            _tabs.Items.Add(UiTerms.Combos);
            if (MyProject.Engine.TransitionLibrary.Codes.Count > 0)
            {
                _keys.Add(KeyTransitions);
                _tabs.Items.Add(UiTerms.TabTransitions);
            }
            _tabs.AccessibleName = UiText.T("library.tabsName");
            BuildLayout();

            _tabs.SelectedIndexChanged += (s, e) => ShowSelected();
            _search.TextChanged += (s, e) => { _searchTimer.Stop(); _searchTimer.Start(); };
            _searchTimer.Tick += (s, e) => { _searchTimer.Stop(); ApplySearch(); };
            _useButton.Click += (s, e) => UseSelectedInEditor();

            ShowSelected();
        }

        /// <summary>Kabuk kapanınca çağrılır: görünümlerin render iş parçacıkları hemen durur (Dispose gecikebilir).</summary>
        public void Shutdown()
        {
            foreach (var kv in _views)
            {
                var effects = kv.Value as EffectManagerView; if (effects != null) effects.Shutdown();
                var presets = kv.Value as PresetManagerView; if (presets != null) presets.Shutdown();
                var combos = kv.Value as ComboLibraryView; if (combos != null) combos.Shutdown();
            }
        }

        // ---------------------------------------------------------------- Test ve dış kullanım

        public SegmentedTabs Tabs { get { return _tabs; } }
        public RoundInputBox SearchBox { get { return _search; } }
        public RoundButton UseButton { get { return _useButton; } }
        public string StatusText { get { return _status.Text; } }

        /// <summary>Sekme başlıkları, soldan sağa.</summary>
        public IList<string> TabTitles { get { return _tabs.Items.ToList(); } }

        /// <summary>Seçili sekmenin anahtarı (efektler / ayarlar / kombolar / gecisler).</summary>
        public string CurrentKey { get { return _tabs.SelectedIndex >= 0 ? _keys[_tabs.SelectedIndex] : null; } }

        /// <summary>Geçişler sekmesi var mı (geçiş kataloğu varsa).</summary>
        public bool HasTransitionsTab { get { return _keys.Contains(KeyTransitions); } }

        public EffectManagerView EffectsView { get { return (EffectManagerView)ViewFor(KeyEffects); } }
        public PresetManagerView PresetsView { get { return (PresetManagerView)ViewFor(KeyPresets); } }
        public ComboLibraryView CombosView { get { return (ComboLibraryView)ViewFor(KeyCombos); } }
        public TransitionsView TransitionsView { get { return HasTransitionsTab ? (TransitionsView)ViewFor(KeyTransitions) : null; } }

        /// <summary>Anahtarla sekmeyi seçer (efektler / ayarlar / kombolar / gecisler).</summary>
        public void SelectTab(string key)
        {
            int i = _keys.IndexOf(key);
            if (i < 0) throw new ArgumentException("Bilinmeyen sekme: '" + key + "'. Geçerli: " + string.Join(", ", _keys) + ".");
            _tabs.SelectedIndex = i;
        }

        /// <summary>Arama kutusunu ayarlar ve süzgeci HEMEN uygular (bekleme süresi yok; test ve kod için).</summary>
        public void SetSearch(string text)
        {
            _search.Text = text ?? string.Empty;
            _searchTimer.Stop();
            ApplySearch();
        }

        // ---------------------------------------------------------------- Yerleşim

        private void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(UiTheme.Space3) };
            int tabsHeight = UiTheme.ControlHeight + 2 * (UiTheme.FocusRingWidth + UiTheme.FocusRingGap);
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, tabsHeight + UiTheme.Space2));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space2));

            // Üst şerit: solda sekmeler, sağda ortak arama kutusu
            var head = new Panel { Dock = DockStyle.Fill };
            _tabs.Dock = DockStyle.Left;
            _tabs.Width = _tabs.PreferredWidth;
            // Kendi yüksekliğinde (32) ve sekmelerle ortalı: Dock.Fill yüksekliği kutuyu 44 px'e şişiriyordu
            _search.Size = new Size(UiTheme.LabelWidth * 2, UiTheme.ControlHeight);
            head.Resize += (s, e) => _search.Location = new Point(head.Width - _search.Width, (tabsHeight - _search.Height) / 2);
            head.Controls.Add(_search);
            head.Controls.Add(_tabs);
            root.Controls.Add(head, 0, 0);

            root.Controls.Add(_host, 0, 1);

            // Alt şerit: solda durum / ipucu, sağda "Editörde kullan" (ikincil; birincil düğme sekmenin kendi "Yeni"si)
            var bottom = new Panel { Dock = DockStyle.Fill };
            _useButton.Dock = DockStyle.Right;
            _useButton.Width = UiTheme.ButtonWidth + UiTheme.LabelWidth / 2;
            _useButton.Height = UiTheme.ControlHeight;
            _status.Dock = DockStyle.Fill;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.AutoEllipsis = true;
            _status.ForeColor = UiTheme.MutedText;
            _hint.Dock = DockStyle.Fill;
            _hint.TextAlign = ContentAlignment.MiddleLeft;
            _hint.AutoEllipsis = true;
            _hint.ForeColor = UiTheme.MutedText;
            _hint.Visible = false;
            bottom.Controls.Add(_status);
            bottom.Controls.Add(_hint);
            bottom.Controls.Add(_useButton);
            root.Controls.Add(bottom, 0, 2);

            Controls.Add(root);
        }

        // ---------------------------------------------------------------- Sekmeler

        private Control ViewFor(string key)
        {
            Control view;
            if (_views.TryGetValue(key, out view)) return view;
            switch (key)
            {
                case KeyEffects: { var v = new EffectManagerView(); v.UseExternalSearch(); view = v; break; }
                case KeyPresets: { var v = new PresetManagerView(); v.UseExternalSearch(); view = v; break; }
                case KeyCombos:
                {
                    var v = new ComboLibraryView();   // G89: canlı kart ızgarası (eski tablo PackManagerForm'da durur)
                    v.SourceProvider = () => { EditorForm editor = FindEditor(); return editor == null ? null : editor.Library.ThumbnailSourceNow; };
                    v.StatusChanged += text => { if (CurrentKey == KeyCombos) _status.Text = text; };
                    v.UseRequested += (s, e) => UseSelectedInEditor();
                    v.ListChanged += (s, e) => SyncUseButton();
                    v.SearchCleared += (s, e) => SetSearch(string.Empty);
                    v.OpenEditorRequested += (s, e) => OpenEditor();
                    view = v;
                    break;
                }
                default: view = new TransitionsView(); break;
            }
            view.Dock = DockStyle.Fill;
            view.Visible = false;
            _views[key] = view;
            _host.Controls.Add(view);
            return view;
        }

        private void ShowSelected()
        {
            string key = CurrentKey;
            if (key == null) return;
            foreach (var kv in _views) if (kv.Key != key) kv.Value.Visible = false;
            Control view = ViewFor(key);
            bool firstTime = !_appliedSearch.ContainsKey(key);
            view.Visible = true;                     // ilk gösterimde görünüm Load olayıyla kendi listesini okur
            if (firstTime) _appliedSearch[key] = string.Empty;
            if (SearchTextOf(key) != _appliedSearch[key]) ApplySearchTo(key);

            _status.Text = string.Empty;             // önceki sekmenin sonucu (ör. "eklendi") yeni sekmede kalmasın
            bool transitions = key == KeyTransitions;
            SyncUseButton();
            _hint.Visible = transitions;
            _status.Visible = !transitions;
            if (transitions) _hint.Text = UiText.T("library.transitionHint");
            _loadedOnce = true;
        }

        /// <summary>"Editörde kullan" yalnız kullanılacak bir şey varken görünür (geçişlerde ve boş kombo ızgarasında yok).</summary>
        private void SyncUseButton()
        {
            string key = CurrentKey;
            _useButton.Visible = key != KeyTransitions && (key != KeyCombos || CombosView.RowCount > 0);
        }

        /// <summary>Pencere göründükten sonra boşta kalan sürede öteki sekmelerin görünümlerini kurar (ilk sekme geçişi anında olsun).</summary>
        public void WarmUpOtherTabs()
        {
            if (_warming) return;
            _warming = true;
            var pending = new Queue<string>(_keys.Where(k => !_views.ContainsKey(k)));
            Action step = null;
            step = () =>
            {
                if (IsDisposed || pending.Count == 0) return;
                ViewFor(pending.Dequeue());
                if (pending.Count > 0 && !IsDisposed) BeginInvoke(step);
            };
            if (pending.Count > 0 && IsHandleCreated) BeginInvoke(step);
        }

        private string SearchTextOf(string key) { return (_search.Text ?? string.Empty).Trim(); }

        private void ApplySearch()
        {
            if (!_loadedOnce) return;
            string key = CurrentKey;
            if (key != null) ApplySearchTo(key);
        }

        /// <summary>Ortak arama metnini sekmenin görünümüne uygular (her görünüm kendi süzme kuralını bilir).</summary>
        private void ApplySearchTo(string key)
        {
            string text = SearchTextOf(key);
            _appliedSearch[key] = text;
            Control view = ViewFor(key);
            var effects = view as EffectManagerView;
            if (effects != null) { effects.ReloadList(text); return; }
            var presets = view as PresetManagerView;
            if (presets != null) { presets.ReloadList(text); return; }
            var combos = view as ComboLibraryView;
            if (combos != null) { combos.ReloadList(text); return; }
            var transitions = view as TransitionsView;
            if (transitions != null) transitions.SetSearch(text);
        }

        /// <summary>Listeleri tazeler (başka pencerede yeni preset/efekt kaydedilmiş olabilir): seçili sekme hemen, ötekiler seçilince.</summary>
        public void RefreshLists()
        {
            foreach (string key in _appliedSearch.Keys.ToList()) _appliedSearch[key] = null;
            ApplySearch();
        }

        // ---------------------------------------------------------------- Editörde kullan

        /// <summary>
        /// Seçili efekti/ayarı/komboyu açık editöre ekler (oynatma kafasına). Açık editör yoksa yeni proje açmayı önerir.
        /// Sonuç durum satırına da yazılır.
        /// </summary>
        public Result UseSelectedInEditor()
        {
            TimelineDropData data;
            string problem = SelectedItem(out data);
            if (problem != null) return Done(Result.Fail(problem));

            EditorForm editor = FindEditor();
            if (editor == null)
            {
                bool open = AskOpenEditor(UiText.F("library.askNewProject", data.Title));
                if (open)
                {
                    EditorForm fresh = EditorFactory();
                    if (fresh != null) fresh.Show();
                    return Done(Result.Fail(UiText.T("library.editorOpened")));
                }
                return Done(Result.Fail(UiText.T("library.editorClosed")));
            }

            if (editor.Session.Document.Media == null)
            {
                editor.Activate();
                return Done(Result.Fail(UiText.T("library.openVideoFirst")));
            }

            bool added = editor.UseLibraryItem(data);
            editor.Activate();
            return Done(added
                ? Result.Ok(UiText.F("library.added", data.Title))
                : Result.Fail(UiText.F("library.addFailed", UiTerms.Localize(editor.StatusText))));
        }

        /// <summary>G89: açık editörü öne getirir; yoksa yeni editör açar (boş Kombolar sekmesindeki düğme).</summary>
        private void OpenEditor()
        {
            EditorForm editor = FindEditor();
            if (editor != null) { editor.Activate(); return; }
            editor = EditorFactory();
            if (editor != null) editor.Show();
        }

        /// <summary>Seçili sekmenin seçili öğesi; yoksa anlaşılır uyarı döner (data null).</summary>
        private string SelectedItem(out TimelineDropData data)
        {
            data = null;
            switch (CurrentKey)
            {
                case KeyEffects:
                    string effectRef = EffectsView.SelectedEffectRef;
                    if (effectRef == null) return UiText.T("library.pickEffect");
                    data = new TimelineDropData { Kind = TimelineDropKind.Effect, EffectRef = effectRef, Title = EffectsView.SelectedEffectName };
                    return null;
                case KeyPresets:
                    if (PresetsView.SelectedPresetId == 0) return UiText.T("library.pickPreset");
                    data = new TimelineDropData { Kind = TimelineDropKind.Preset, PresetId = PresetsView.SelectedPresetId, Title = PresetsView.SelectedPresetName };
                    return null;
                case KeyCombos:
                    if (CombosView.SelectedPackId == 0) return UiTerms.PickComboFirst;
                    data = new TimelineDropData { Kind = TimelineDropKind.Pack, PackId = CombosView.SelectedPackId, Title = CombosView.SelectedPackName };
                    return null;
                default:
                    return UiText.T("library.transitionsDrag");
            }
        }

        private Result Done(Result r)
        {
            _status.Text = (r.Message ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
            return r;
        }

        private static EditorForm DefaultFindEditor()
        {
            var editors = Application.OpenForms.OfType<EditorForm>().Where(f => !f.IsDisposed).ToList();
            return editors.FirstOrDefault(f => f.Session.Document.Media != null) ?? editors.FirstOrDefault();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _searchTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
