using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Katman denetçisi (G57-B): klip / foto / yazı / kamera seçilince sağ panelde görünür. Klipte sekmeler (G98 Aşama 2):
    /// Görüntü (ölçek, konum, dönme, opaklık, sığdır, ayna, karışım, kırp, arka plan, maske) · Hız ve ses · Hareket (giriş/çıkış, Ken Burns, müzik) · Efektler.
    /// Kamera ve ses klibi tek sayfadır. Yazıda bu denetçi TextInspector'ın içine gömülür (EmbedIn): bölümleri yazının Görünüm ve Hareket sekmelerinde çıkar.
    /// İŞ MANTIĞI YOK: her değişiklik bir EditorSession komutu. Değer yazma kuralı Engine'deki PropertyEdit'tir (tuvaldeki sürüklemeyle AYNI):
    /// alanda anahtar varsa kafadaki anahtar güncellenir; yoksa ve yolda başka anahtar varsa kafaya yeni anahtar eklenir; hiç anahtar yoksa
    /// (Otomatik keyframe kapalıyken) düz değer değişir. Her sayı satırında ◀ ◆ ▶: önceki/sonraki anahtara git ve kafadaki anahtarı ekle/sil.
    /// Yazıda yalnız EKSİK bölümler görünür (TextInspector konum/ölçeği zaten gösterir): opaklık, karışım modu, Animasyon.
    /// G71: yalnız-ses klibinde iki kart (Ses: düzey ◆ + yumuşak giriş/çıkış · Hız); Kamera kartında sarsıntı satırları;
    /// Animasyon kartında eğri galerisi ve Ken Burns miktarı/yönü; ◆ düğmesine sağ tık = o alanın tüm anahtarlarını sil.
    /// </summary>
    public class LayerInspector : UserControl, ITabbedInspector
    {
        public static string RemoveBackgroundText { get { return UiText.T("layer.removeBg"); } }
        public static string AdjustBackgroundText { get { return UiText.T("layer.adjustBg"); } }
        public static string NothingBelowText { get { return UiText.T("layer.nothingBelow"); } }
        public static string BackgroundHelpText { get { return UiText.T("layer.bgHelp"); } }

        private static string[] PresetLabels { get { return new[] { UiText.T("layer.animFade"), UiText.T("layer.animSlideLeft"), UiText.T("layer.animSlideRight"), UiText.T("layer.animSlideUp"), UiText.T("layer.animSlideDown"), UiText.T("layer.animZoomIn"), UiText.T("layer.animZoomOut"), UiText.T("layer.animSpin"), UiText.T("layer.animBounce") }; } }
        private static readonly string[] PresetNames = { "fade", "slideLeft", "slideRight", "slideUp", "slideDown", "zoomIn", "zoomOut", "spin", "bounce" };
        // G71: animasyon eğrisi listesi listCurves kataloğunun kendisi (motor yeni eğri eklerse burada da çıkar)
        private static readonly string[] EaseNames = Easing.Names.ToArray();
        private const string DefaultAnimEase = "outCubic";
        private const double DefaultKenBurnsAmount = 1.15;   // motorun varsayılanı: bu değerde 'amount' gönderilmez (çıktı eskisiyle aynı)
        public static string ClearKeysText { get { return UiText.T("layer.clearKeys"); } }

        private readonly Label _emptyLabel = new Label();
        private readonly Panel _content = new Panel();
        private readonly InspectorHeader _title = new InspectorHeader();
        private string _titleText = "";
        private readonly Panel _scroll = new SmoothScrollPanel();   // G98: ince kaydırma tutamağı
        private readonly ToolTip _tips = new ToolTip();

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<Section> _sections = new List<Section>();
        private readonly HashSet<Control> _off = new HashSet<Control>();   // kendi görünürlük bayrağımız (Control.Visible üst gizliyken false döner)
        private readonly Dictionary<Control, int> _fullHeights = new Dictionary<Control, int>();   // G71: gizlenen satırların asıl yüksekliği
        private Section _crop4, _fx, _motionBlur, _anchor, _basic, _speed, _mask, _anim, _cameraSection, _textBasic, _modulation, _background;
        private readonly ModulationSection _modSection = new ModulationSection();   // G60: ölçek/döndürme/opaklık/konum için "Bağla ▾"

        private readonly RoundComboBox _blend = new RoundComboBox(), _textBlend = new RoundComboBox();   // yazınınki kendi bölümünde
        private readonly ToggleSwitch _flipH = new ToggleSwitch { Text = "" };
        private readonly ToggleSwitch _flipV = new ToggleSwitch { Text = "" };
        private readonly RoundButton _fit = new RoundButton { Text = UiText.T("layer.fit"), Kind = ButtonKind.Secondary };
        private readonly RoundButton _fill = new RoundButton { Text = UiText.T("layer.fill"), Kind = ButtonKind.Secondary };
        private readonly RoundButton _crop = new RoundButton { Text = UiText.T("layer.crop"), Kind = ButtonKind.Secondary };
        private readonly ScrubSlider _fadeIn = new ScrubSlider();
        private readonly ScrubSlider _fadeOut = new ScrubSlider();
        // G68 klip zamanı: hız rampası, ters oynatma, kare dondurma (UiText.T("layer.speedAudio") kartında)
        public static string RampButtonText { get { return UiText.T("layer.rampButton"); } }
        public static string RampRemoveText { get { return UiText.T("layer.rampRemove"); } }
        public static string FreezeButtonText { get { return UiText.T("layer.freeze"); } }
        private readonly RoundButton _ramp = new RoundButton { Text = RampButtonText, Kind = ButtonKind.Secondary };
        private readonly RoundButton _rampRemove = new RoundButton { Text = RampRemoveText, Kind = ButtonKind.Secondary };
        private readonly Label _rampInfo = new Label();
        private readonly ToggleSwitch _reverse = new ToggleSwitch { Text = "" };
        private readonly NumberBox _freezeMs = new NumberBox();
        private readonly RoundButton _freeze = new RoundButton { Text = FreezeButtonText, Kind = ButtonKind.Secondary };
        public static string[] RampRangeLabels { get { return new[] { UiText.T("layer.rangeAll"), UiText.T("layer.rangeAfter"), UiText.T("layer.rangeBefore") }; } }
        private readonly RoundComboBox _rampRange = new RoundComboBox();
        private readonly ToggleSwitch _rampRipple = new ToggleSwitch { Text = "", Checked = true };
        private readonly RoundComboBox _maskShape = new RoundComboBox();
        private readonly ToggleSwitch _maskInvert = new ToggleSwitch { Text = "" };
        private readonly RoundButton _maskEdit = new RoundButton { Text = UiText.T("common.maskEdit"), Kind = ButtonKind.Secondary };
        private readonly RoundComboBox _inPreset = new RoundComboBox();
        private readonly RoundComboBox _outPreset = new RoundComboBox();
        private readonly RoundButton _inApply = new RoundButton { Text = UiText.T("layer.inApply"), Kind = ButtonKind.Secondary };
        private readonly RoundButton _outApply = new RoundButton { Text = UiText.T("layer.outApply"), Kind = ButtonKind.Secondary };
        private readonly ScrubSlider _animMs = new ScrubSlider();
        private readonly RoundComboBox _animEase = new RoundComboBox();
        private readonly RoundButton _kenBurns = new RoundButton { Text = UiText.T("layer.kenApply"), Kind = ButtonKind.Secondary };
        private readonly CurveButton _animCurve = new CurveButton { Curve = DefaultAnimEase, Caption = UiText.T("layer.animCurve") };
        private string _animCurveName = DefaultAnimEase;   // galeriden "Özel Bezier" seçilince listede karşılığı olmaz: ad burada tutulur
        private readonly ScrubSlider _kenAmount = new ScrubSlider();
        private readonly SegmentedTabs _kenDirection = new SegmentedTabs();
        private Control _kenAmountLine, _kenDirectionLine;
        // G71: yalnız-ses klibi kartları
        private Section _audioSound, _audioSpeed;
        private readonly ScrubSlider _audioFadeIn = new ScrubSlider();
        private readonly ScrubSlider _audioFadeOut = new ScrubSlider();
        // G71: kamera sarsıntı tohumu (keyframe'lenemez)
        private readonly NumberBox _shakeSeed = new NumberBox();
        private ContextMenuStrip _keyMenu;
        private readonly RoundButton _cameraReset = new RoundButton { Text = UiText.T("layer.cameraReset"), Kind = ButtonKind.Secondary };
        // G63: arka plan kaldırma (renk anahtarı). Düğme olayı EditorForm'a gider (tahmin arka planda, komut orada); burada iş mantığı yok.
        private readonly RoundButton _removeBg = new RoundButton { Text = RemoveBackgroundText, Kind = ButtonKind.Secondary };
        private readonly Label _bgInfo = new Label();
        private string _bgNote;   // EditorForm'un koyduğu geçici not (ör. "Kenarda baskın zemin rengi yok")
        // G59: üretici klip kartı: tür seçimi + "Üretici ayarları →" (parametreler ItemInspector'da açılır; olayı EditorForm karşılar)
        public static string GeneratorSettingsText { get { return UiText.T("layer.generatorSettings"); } }
        private Section _generator;
        private readonly RoundComboBox _generatorBox = new RoundComboBox();
        private readonly RoundButton _generatorSettings = new RoundButton { Text = GeneratorSettingsText, Kind = ButtonKind.Secondary };
        private readonly List<string> _generatorCodes = new List<string>();

        // G98 Aşama 2: sekmeler
        public const string TabPicture = "goruntu", TabSpeed = "hiz", TabMotion = "hareket", TabEffects = "efektler";
        private readonly InspectorTabs _tabs = new InspectorTabs(UiText.T("layer.tabsName"));
        private readonly ClipEffectsSection _clipFx = new ClipEffectsSection();
        // Hareket bulanıklığı ve odak noktası (motorda K1'den beri vardı, denetçide yeri yoktu)
        private readonly ToggleSwitch _blurInherit = new ToggleSwitch { Text = "" };
        private readonly ScrubSlider _blurAmount = new ScrubSlider(), _anchorX = new ScrubSlider(), _anchorY = new ScrubSlider();
        private Panel _outer;          // yazı denetçisinin içindeyken onun kaydırma alanı
        private string _page;          // gömülüyken gösterilecek sekme (yazının sekmesi belirler)

        private EditorSession _session;
        private IEffectSource _effects;
        private Func<long> _playhead = () => 0;
        private Action<long> _seek = ms => { };
        private Action<string, bool> _report = (t, e) => { };
        private GizmoController _gizmo;

        private string _id;
        private Kind _kind = Kind.None;
        private bool _loading;
        private bool _executing;
        private string _gesture;
        private int _gestureCounter;
        private long _lastMs = long.MinValue;

        private enum Kind { None, Clip, Image, Text, Camera, Generator, Audio }

        public LayerInspector()
        {
            BackColor = UiTheme.Surface;   // sağ kartın yüzeyi (G98)
            UiTheme.Apply(this);
            HoverWheel.Register(this);
            Padding = new Padding(UiTheme.Space2, UiTheme.Space1, UiTheme.Space1, 0);

            _emptyLabel.Text = UiText.T("layer.empty");
            _emptyLabel.Dock = DockStyle.Fill;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.Padding = new Padding(UiTheme.Space2);

            _scroll.Dock = DockStyle.Fill;
            _scroll.AutoScroll = true;
            _content.Dock = DockStyle.Fill;
            _content.Controls.Add(_scroll);
            _content.Controls.Add(_tabs.Host);
            _content.Controls.Add(_title);
            Controls.Add(_content);
            Controls.Add(_emptyLabel);

            BuildGenerator();    // G59: üretici klipte UiText.T("layer.generator") kartı en üstte
            BuildBasic();
            BuildBackground();   // G98: önce herkesin aradığı konum/boyut, hemen altında arka plan kaldırma
            BuildSpeed();
            BuildAudio();        // G71: yalnız-ses klibi
            BuildMask();
            BuildTextBasic();
            BuildAnimation();
            BuildCamera();
            BuildMotionBlur();
            BuildModulation();
            BuildClipEffects();
            SetTab(TabPicture, _generator, _basic, _crop4, _background, _mask, _textBasic);
            SetTab(TabSpeed, _speed, _audioSound, _audioSpeed);
            SetTab(TabMotion, _anim, _motionBlur, _anchor, _modulation);
            SetTab(TabEffects, _fx);
            // Tek bölümlü sekmede başlığı sekmenin kendisi söyler
            foreach (Section s in new[] { _basic, _speed, _fx }) { s.Card.ShowHeader = false; s.Card.Collapsible = false; }
            foreach (Section s in new[] { _crop4, _mask }) s.Card.Collapsed = true;   // seyrek kullanılan: tek satır başlık
            _tabs.Changed += (s, e) => { _sweeps.Stop(); _scroll.AutoScrollPosition = Point.Empty; LayoutSections(); };
            // Dock = Top: SON eklenen en üstte → görsel sıranın tersiyle
            for (int i = _sections.Count - 1; i >= 0; i--) _scroll.Controls.Add(_sections[i].Host);
            foreach (Section s in _sections) { Section sec = s; sec.Card.CollapsedChanged += (a, b) => LayoutSections(); }

            WireEvents();
            ShowEmpty();
        }

        // ---------------------------------------------------------------- Dış yüz

        public string ItemId { get { return _id; } }
        /// <summary>Başlıktaki metin: "Foto · 4,00 – 8,50 sn · Sahil.jpg" (iç kimlik yok, G98).</summary>
        public string TitleText { get { return _titleText; } }
        /// <summary>false: başlığı üstteki ortak alan gösterir (yazının sekmeli paneli).</summary>
        public bool ShowTitle { get { return _title.Visible; } set { _title.Visible = value; } }
        public bool IsTextMode { get { return _kind == Kind.Text; } }
        public bool IsCameraMode { get { return _kind == Kind.Camera; } }
        public string EmptyText { get { return _emptyLabel.Visible ? _emptyLabel.Text : null; } }
        /// <summary>Klibin küçük resmini veren işlev (form verir; resim formundur).</summary>
        public Func<ClipItem, Bitmap> ThumbOf { get; set; }
        internal InspectorHeader Header { get { return _title; } }
        public Panel ScrollHost { get { return _outer ?? _scroll; } }
        public RoundComboBox BlendBox { get { return _kind == Kind.Text ? _textBlend : _blend; } }
        public SegmentedTabs TabBar { get { return _tabs.Bar; } }
        public bool SelectTab(string key) { return _tabs.Select(key); }
        /// <summary>Açık sekmenin anahtarı (TabPicture, TabSpeed, TabMotion, TabEffects).</summary>
        public string CurrentTab { get { return _tabs.Current; } }
        public int TabIndexOf(Control c)
        {
            for (; c != null; c = c.Parent)
                foreach (Section s in _sections) if (ReferenceEquals(s.Host, c)) return _tabs.IndexOf(s.Tab);
            return -1;
        }
        /// <summary>Bölüm kartının sekmesi (kart bu denetçinin değilse null).</summary>
        internal string TabOf(CardPanel card)
        {
            Section s = _sections.FirstOrDefault(x => ReferenceEquals(x.Card, card));
            return s == null ? null : s.Tab;
        }
        /// <summary>Klibin efektleri (Efektler sekmesi).</summary>
        public ClipEffectsSection ClipEffects { get { return _clipFx; } }

        /// <summary>Gömülü hâlin yüksekliği değişti.</summary>
        public event EventHandler EmbeddedHeightChanged;

        /// <summary>
        /// Yazı denetçisinin içinde: kendi başlığı, sekmesi ve kaydırması yoktur; yüksekliği içeriği kadardır, hangi bölümlerin görüneceğini
        /// yazının sekmesi (<see cref="Page"/>) söyler. Böylece bir sekmede iki ayrı kaydırma alanı olmaz.
        /// </summary>
        public void EmbedIn(Panel outer)
        {
            _outer = outer;
            _title.Visible = false;
            _scroll.AutoScroll = false;
            Padding = Padding.Empty;
            Dock = DockStyle.Top;
        }

        /// <summary>Gömülüyken gösterilen sekme (null = hiçbiri).</summary>
        public string Page
        {
            get { return _page; }
            set { if (_page == value) return; _page = value; LayoutSections(); }
        }

        /// <summary>Gömülüyken içeriğin yüksekliği.</summary>
        public int EmbeddedHeight { get; private set; }
        public RoundButton FitButton { get { return _fit; } }
        public RoundButton FillButton { get { return _fill; } }
        public RoundButton CropButton { get { return _crop; } }
        public RoundButton MaskEditButton { get { return _maskEdit; } }
        public RoundComboBox MaskShapeBox { get { return _maskShape; } }
        public ToggleSwitch MaskInvertSwitch { get { return _maskInvert; } }
        public ToggleSwitch FlipHSwitch { get { return _flipH; } }
        public ToggleSwitch FlipVSwitch { get { return _flipV; } }
        public ScrubSlider FadeInBox { get { return _fadeIn; } }
        public ScrubSlider FadeOutBox { get { return _fadeOut; } }
        public RoundComboBox InPresetBox { get { return _inPreset; } }
        public RoundComboBox OutPresetBox { get { return _outPreset; } }
        public RoundButton InApplyButton { get { return _inApply; } }
        public RoundButton OutApplyButton { get { return _outApply; } }
        public RoundButton KenBurnsButton { get { return _kenBurns; } }
        public ScrubSlider AnimMsBox { get { return _animMs; } }
        public RoundComboBox AnimEaseBox { get { return _animEase; } }
        public RoundButton CameraResetButton { get { return _cameraReset; } }
        /// <summary>G71: eğri galerisi düğmesi (AnimEaseBox'ın görünen yüzü).</summary>
        public CurveButton AnimCurveButton { get { return _animCurve; } }
        /// <summary>G71: açık eğri galerisi (yoksa null).</summary>
        public EasingPopup OpenCurvePopup { get; private set; }
        /// <summary>G71: Ken Burns yakınlaşma çarpanı (1–2).</summary>
        public ScrubSlider KenBurnsAmountBox { get { return _kenAmount; } }
        /// <summary>G71: Ken Burns yönü sekmesi (0 = içe, 1 = dışa).</summary>
        public SegmentedTabs KenBurnsDirectionTabs { get { return _kenDirection; } }
        /// <summary>G71: ses klibi kartındaki UiText.T("layer.softIn").</summary>
        public ScrubSlider AudioFadeInBox { get { return _audioFadeIn; } }
        /// <summary>G71: ses klibi kartındaki UiText.T("layer.softOut").</summary>
        public ScrubSlider AudioFadeOutBox { get { return _audioFadeOut; } }
        /// <summary>G71: kamera sarsıntı tohumu kutusu.</summary>
        public NumberBox ShakeSeedBox { get { return _shakeSeed; } }
        /// <summary>G71: açık ◆ sağ tık menüsü (kapalıysa null).</summary>
        public ContextMenuStrip OpenKeyMenu { get; private set; }
        /// <summary>G71: yalnız-ses klibi mi gösteriliyor.</summary>
        public bool IsAudioMode { get { return _kind == Kind.Audio; } }
        /// <summary>G63: "Arka planı kaldır" düğmesi (klibe colorkey zaten eklenmişse "Arka plan kaldırıldı — ayarla").</summary>
        public RoundButton RemoveBackgroundButton { get { return _removeBg; } }
        /// <summary>G63: UiText.T("layer.background") kartındaki bilgi/uyarı satırı (görünmüyorsa null).</summary>
        public bool BackgroundSectionShown { get { return _background != null && _background.Shown; } }
        public string BackgroundInfoText { get { return _background != null && _background.Shown ? _bgInfo.Text : null; } }
        /// <summary>G63: düğmeye basıldı (klip kimliği). EditorForm: efekti ekler ya da mevcut renk anahtarını seçer.</summary>
        public event Action<string> RemoveBackgroundRequested;

        /// <summary>G63: EditorForm'un bilgi notu (otomatik renk uyarısı vb.); null = notu kaldır. Bilgi satırında altındaki "katman yok" bilgisinin önünde görünür.</summary>
        public void SetBackgroundNote(string note)
        {
            _bgNote = note;
            UpdateBackgroundCard();
        }

        /// <summary>G59: üretici türü kutusu (görünen adlar; seçmek setGenerator gönderir).</summary>
        public RoundComboBox GeneratorBox { get { return _generatorBox; } }
        /// <summary>G59: "Üretici ayarları →" düğmesi.</summary>
        public RoundButton GeneratorSettingsButton { get { return _generatorSettings; } }
        /// <summary>G59: UiText.T("layer.generator") kartı görünür mü (seçili klip üretici klibi).</summary>
        public bool GeneratorSectionShown { get { return _generator != null && _generator.Shown; } }
        /// <summary>G59: "Üretici ayarları →" basıldı (üretici öğesinin kimliği). EditorForm parametreleri ItemInspector'da açar.</summary>
        public event Action<string> GeneratorSettingsRequested;

        /// <summary>Bölümlerin başlıkları (görünenler, görsel sırayla).</summary>
        public IList<string> VisibleSectionTitles
        {
            get { return _sections.Where(s => s.Shown && s != _modulation && s != _background && s != _crop4 && s != _fx && s != _motionBlur && s != _anchor).Select(s => s.Card.HeaderText).ToList(); }   // G63 UiText.T("layer.background") ve Modülasyon kartı eski bölüm listesini bozmaz: ayrı erişimci
        }

        public CardPanel SectionCard(string title)
        {
            Section s = _sections.FirstOrDefault(x => x.Card.HeaderText == title);
            return s == null ? null : s.Card;
        }

        /// <summary>Bir alanın kaydırıcısı (ör. "transform.x"); o an görünmüyorsa da döner, yoksa null.</summary>
        public ScrubSlider Field(string path)
        {
            Row r = FindRow(path);
            return r == null ? null : r.Scrub;
        }

        /// <summary>Alan satırı şu an görünüyor mu?</summary>
        public bool FieldVisible(string path)
        {
            Row r = FindRow(path);
            return r != null && r.Section.Shown && !_off.Contains(r.Line);
        }

        /// <summary>Satırdaki ◆ düğmesi (anahtar ekle/sil).</summary>
        public EditStripButton KeyButton(string path) { Row r = FindRow(path); return r == null ? null : r.Key; }
        public EditStripButton PrevKeyButton(string path) { Row r = FindRow(path); return r == null ? null : r.Prev; }
        public EditStripButton NextKeyButton(string path) { Row r = FindRow(path); return r == null ? null : r.Next; }

        public void Attach(EditorSession session, IEffectSource effects, GizmoController gizmo, Func<long> playheadMs, Action<long> seekMs, Action<string, bool> report)
        {
            _session = session;
            _effects = effects;
            _gizmo = gizmo;
            _playhead = playheadMs ?? (() => 0);
            _seek = seekMs ?? (ms => { });
            _report = report ?? ((t, e) => { });
            if (_gizmo != null) _gizmo.StateChanged += (s, e) => SyncModeButtons();
        }

        /// <summary>Seçili öğe değişti (klip cl_ / yazı tx_ / "camera"). Desteklenmeyen kimlik: boş durum.</summary>
        public void Bind(string id)
        {
            if (id != _id) { _bgNote = null; _sweeps.Stop(); }   // G63: başka klibe geçince eski klibin uyarı notu kalkar
            _id = id;
            LoadFromDocument(true);
        }

        /// <summary>Belge değişti (Session.Changed). Kendi komutumuzsa yok sayılır.</summary>
        public void OnDocumentChanged()
        {
            if (_executing || _id == null) return;
            LoadFromDocument(false);
        }

        /// <summary>Oynatma kafası oynadı (EditorForm zamanlayıcısı): değerler o andaki keyframe değerine güncellenir.</summary>
        public void OnPlayheadChanged()
        {
            long ms = _playhead();
            if (ms == _lastMs || _id == null || _kind == Kind.None) return;
            RefreshValues();
        }

        // ---------------------------------------------------------------- Kurulum

        private sealed class Section
        {
            public CardPanel Card;
            public Panel Host;
            public readonly List<Control> Items = new List<Control>();   // görsel sırayla
            public bool Shown;
            public string Tab;      // null = her sekmede
        }

        private static void SetTab(string tab, params Section[] sections) { foreach (Section s in sections) s.Tab = tab; }

        private sealed class Row
        {
            public string Path;
            public double Scale = 1.0;       // belge değeri × Scale = ekranda gösterilen
            public KeyLine Line;
            public ScrubSlider Scrub;
            public EditStripButton Prev, Key, Next;
            public Section Section;
        }

        private Section NewSection(string title)
        {
            var s = new Section { Card = new CardPanel(), Host = new Panel() };
            s.Card.HeaderText = title;
            s.Card.Collapsible = true;
            s.Card.Flat = true;
            s.Host.Dock = DockStyle.Top;
            s.Host.Padding = new Padding(0, 0, 0, UiTheme.Space2);
            s.Card.Dock = DockStyle.Fill;
            s.Host.Controls.Add(s.Card);
            _sections.Add(s);
            return s;
        }

        /// <summary>Kartın içeriğini görsel sırayla ekler (Dock = Top: ters sırayla eklenir).</summary>
        private static void Seal(Section s)
        {
            for (int i = s.Items.Count - 1; i >= 0; i--) s.Card.Controls.Add(s.Items[i]);
        }

        private struct SoftRange { public double Min, Max; }

        /// <summary>
        /// Çizginin gösterdiği olağan aralık (gösterim biriminde). Sınırlar değişmez: ölçek yine 2000 %'ye, dönme ±3600°'ye kadar yazılır ya da sürüklenir;
        /// ama çizginin bütünü o aralığı gösterse 100 % en solda, konum hep ortada görünürdü.
        /// </summary>
        private static readonly Dictionary<string, SoftRange> SoftRanges = new Dictionary<string, SoftRange>
        {
            { "transform.scale", new SoftRange { Min = 0, Max = 300 } }, { "zoom", new SoftRange { Min = 0, Max = 300 } },
            { "transform.x", new SoftRange { Min = 0, Max = 100 } }, { "transform.y", new SoftRange { Min = 0, Max = 100 } },
            { "x", new SoftRange { Min = 0, Max = 100 } }, { "y", new SoftRange { Min = 0, Max = 100 } },
            { "mask.x", new SoftRange { Min = 0, Max = 100 } }, { "mask.y", new SoftRange { Min = 0, Max = 100 } },
            { "mask.w", new SoftRange { Min = 0, Max = 100 } }, { "mask.h", new SoftRange { Min = 0, Max = 100 } },
            { "transform.rotationDeg", new SoftRange { Min = -180, Max = 180 } }, { "rotationDeg", new SoftRange { Min = -180, Max = 180 } },
            { "volume", new SoftRange { Min = 0, Max = 200 } }, { "speed", new SoftRange { Min = 0, Max = 4 } }
        };

        private Row AddRow(Section s, string path, string label, string description, double scale, double min, double max, double step, int decimals, string unit, double def)
        {
            var scrub = new ScrubSlider
            {
                Label = label, Description = description, Minimum = min, Maximum = max, Step = step, Decimals = decimals, Unit = unit, DefaultValue = def
            };
            SoftRange range;
            if (SoftRanges.TryGetValue(path, out range)) { scrub.SoftMinimum = range.Min; scrub.SoftMaximum = range.Max; }
            var row = new Row { Path = path, Scale = scale, Scrub = scrub, Section = s };
            row.Prev = new EditStripButton { Glyph = "◀", GlyphIsText = true, AccessibleName = UiText.F("keyframe.prevName", label) };
            row.Key = new EditStripButton { Glyph = "◇", GlyphIsText = true, AccessibleName = UiText.F("keyframe.toggleName", label) };
            row.Next = new EditStripButton { Glyph = "▶", GlyphIsText = true, AccessibleName = UiText.F("keyframe.nextName", label) };
            _tips.SetToolTip(row.Prev, UiText.T("keyframe.prevTip"));
            _tips.SetToolTip(row.Key, UiText.T("layer.keyTip"));
            _tips.SetToolTip(row.Next, UiText.T("keyframe.nextTip"));
            row.Line = new KeyLine(scrub, row.Prev, row.Key, row.Next);
            if (ShowRanges.ContainsKey(path)) row.Line.SetSweep(_sweeps.Add(scrub, () => SweepFor(row)));
            _rows.Add(row);
            s.Items.Add(row.Line);
            return row;
        }

        private ParamRow AddLabeled(Section s, string label, string hint, Control editor, int editorWidth)
        {
            var r = new ParamRow(label, hint, editor, editor is ToggleSwitch ? TextInspector.ToggleWidth() : editorWidth, null);   // anahtar hep sağ kenarda
            s.Items.Add(r);
            return r;
        }

        /// <summary>G59: üretici klip için UiText.T("layer.generator") kartı: tür seçimi + yazılı "Üretici ayarları →" düğmesi.</summary>
        private void BuildGenerator()
        {
            _generator = NewSection(UiText.T("layer.generator"));
            _generatorBox.AccessibleName = UiText.T("layer.generatorType");
            AddLabeled(_generator, UiText.T("layer.type"), UiText.T("layer.generatorTypeTip"), _generatorBox, 0);
            _tips.SetToolTip(_generatorSettings, UiText.T("layer.generatorSettingsTip"));
            _generator.Items.Add(new FlowRow(_generatorSettings));
            Seal(_generator);
        }

        /// <summary>G63: klip/foto için UiText.T("layer.background") kartı: yazılı düğme + bilgi satırı.</summary>
        private void BuildBackground()
        {
            _background = NewSection(UiText.T("layer.background"));
            _bgInfo.Dock = DockStyle.Top;
            _bgInfo.ForeColor = UiTheme.MutedText;
            _bgInfo.Padding = new Padding(0, UiTheme.Space1, 0, 0);
            _bgInfo.Text = BackgroundHelpText;
            // Yükseklik yazıya göre: kısa ipucunun altında boşluk, uzunda kesik satır kalmasın
            EventHandler fit = (s, e) =>
            {
                int h = TextRenderer.MeasureText(_bgInfo.Text, _bgInfo.Font, new Size(Math.Max(40, _bgInfo.Width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height
                        + _bgInfo.Padding.Vertical;
                if (_bgInfo.Height != h) _bgInfo.Height = h;
            };
            _bgInfo.TextChanged += fit;
            _bgInfo.SizeChanged += fit;
            _bgInfo.FontChanged += fit;
            _tips.SetToolTip(_removeBg, UiText.T("layer.removeBgTip"));
            _background.Items.Add(new FlowRow(_removeBg));
            _background.Items.Add(_bgInfo);
            Seal(_background);
        }

        private void BuildBasic()
        {
            _basic = NewSection(UiText.T("layer.basic"));
            AddRow(_basic, "transform.scale", UiText.T("common.scale"), UiText.T("layer.scaleTip"), 100, 1, 2000, 1, 0, "%", 100);
            AddRow(_basic, "transform.x", UiText.T("common.positionX"), UiText.T("layer.positionXTip"), 100, -200, 300, 1, 1, "%", 50);
            AddRow(_basic, "transform.y", UiText.T("common.positionY"), UiText.T("layer.positionYTip"), 100, -200, 300, 1, 1, "%", 50);
            AddRow(_basic, "transform.rotationDeg", UiText.T("layer.rotation"), UiText.T("layer.clockwiseTip"), 1, -3600, 3600, 1, 1, "°", 0);
            AddRow(_basic, "transform.opacity", UiText.T("common.opacity"), UiText.T("layer.opacityTip"), 100, 0, 100, 1, 0, "%", 100);
            // Sığdır / Doldur yan yana
            var fitRow = new FlowRow(_fit, _fill);
            _tips.SetToolTip(_fit, UiText.T("layer.fitTip"));
            _tips.SetToolTip(_fill, UiText.T("layer.fillTip"));
            _basic.Items.Add(fitRow);
            _flipH.AccessibleName = UiText.T("layer.flipHName");
            _flipV.AccessibleName = UiText.T("layer.flipVName");
            AddLabeled(_basic, UiText.T("layer.flipH"), UiText.T("layer.flipHTip"), _flipH, 0);
            AddLabeled(_basic, UiText.T("layer.flipV"), UiText.T("layer.flipVTip"), _flipV, 0);
            foreach (RoundComboBox box in new[] { _blend, _textBlend })
            {
                box.AccessibleName = UiText.T("common.blendMode");
                foreach (string n in BlendModes.Names) box.Items.Add(EffectText.Blend(n));
            }
            AddLabeled(_basic, UiText.T("common.blendMode"), UiText.T("layer.blendTip"), _blend, 0);
            Seal(_basic);

            _crop4 = NewSection(UiText.T("layer.cropSection"));
            AddRow(_crop4, "transform.crop.l", UiText.T("layer.cropL"), UiText.T("layer.cropLTip"), 100, 0, 95, 1, 0, "%", 0);
            AddRow(_crop4, "transform.crop.t", UiText.T("layer.cropT"), UiText.T("layer.cropTTip"), 100, 0, 95, 1, 0, "%", 0);
            AddRow(_crop4, "transform.crop.r", UiText.T("layer.cropR"), UiText.T("layer.cropRTip"), 100, 0, 95, 1, 0, "%", 0);
            AddRow(_crop4, "transform.crop.b", UiText.T("layer.cropB"), UiText.T("layer.cropBTip"), 100, 0, 95, 1, 0, "%", 0);
            _tips.SetToolTip(_crop, UiText.T("layer.cropModeTip"));
            _crop4.Items.Add(new FlowRow(_crop));
            Seal(_crop4);
        }

        private void BuildSpeed()
        {
            _speed = NewSection(UiText.T("layer.speedAudio"));
            AddRow(_speed, "speed", UiText.T("common.speed"), UiText.T("layer.speedTip"), 1, 0.1, 10, 0.1, 2, "×", 1);
            BuildClipTime();   // G68
            AddRow(_speed, "volume", UiText.T("layer.volume"), UiText.T("layer.volumeTip"), 100, 0, 400, 5, 0, "%", 100);
            _fadeIn.Label = UiText.T("layer.audioFadeIn"); _fadeIn.Description = UiText.T("layer.audioFadeInTip"); _fadeIn.Minimum = 0; _fadeIn.Maximum = 60000; _fadeIn.SoftMaximum = 5000; _fadeIn.IsInteger = true; _fadeIn.Step = 50; _fadeIn.Unit = "ms";
            _fadeOut.Label = UiText.T("layer.audioFadeOut"); _fadeOut.Description = UiText.T("layer.audioFadeOutTip"); _fadeOut.Minimum = 0; _fadeOut.Maximum = 60000; _fadeOut.SoftMaximum = 5000; _fadeOut.IsInteger = true; _fadeOut.Step = 50; _fadeOut.Unit = "ms";
            _speed.Items.Add(new ParamPanel.ScrubLine(_fadeIn, null));
            _speed.Items.Add(new ParamPanel.ScrubLine(_fadeOut, null));
            Seal(_speed);
        }

        /// <summary>
        /// G71: yalnız-ses klibi (müzik, konuşma): "Ses" kartı (düzey ◆, yumuşak giriş/çıkış) ve UiText.T("common.speed") kartı. Dönüşüm, maske, animasyon yoktur.
        /// Hız satırında ◀ ◆ ▶ yalnız klipte hız anahtarı varsa görünür: motor hızı değişen klipte sesi çalmaz, tek tıkla müzik susmasın.
        /// </summary>
        private void BuildAudio()
        {
            _audioSound = NewSection(UiText.T("layer.audio"));
            AddRow(_audioSound, "volume", UiText.T("layer.level"), UiText.T("layer.levelTip"), 100, 0, 400, 5, 0, "%", 100);
            SoundFade(_audioFadeIn, UiText.T("layer.softIn"), UiText.T("layer.softInTip"));
            SoundFade(_audioFadeOut, UiText.T("layer.softOut"), UiText.T("layer.softOutTip"));
            _audioSound.Items.Add(new ParamPanel.ScrubLine(_audioFadeIn, null));
            _audioSound.Items.Add(new ParamPanel.ScrubLine(_audioFadeOut, null));
            Seal(_audioSound);

            _audioSpeed = NewSection(UiText.T("common.speed"));
            AddRow(_audioSpeed, "speed", UiText.T("common.speed"), UiText.T("layer.speedRowTip"), 1, 0.1, 10, 0.1, 2, "×", 1);
            Seal(_audioSpeed);
        }

        private static void SoundFade(ScrubSlider s, string label, string description)
        {
            s.Label = label; s.Description = description; s.Minimum = 0; s.Maximum = 60000; s.SoftMaximum = 5000; s.IsInteger = true; s.Step = 50;
        }

        /// <summary>G68: hız rampası (hazır "yavaşla–hızlan" eğrileri), ters oynatma ve kare dondurma satırları.</summary>
        private void BuildClipTime()
        {
            _tips.SetToolTip(_ramp, UiText.T("layer.rampTip"));
            _tips.SetToolTip(_rampRemove, UiText.T("layer.rampRemoveTip"));
            _speed.Items.Add(new FlowRow(_ramp, _rampRemove));
            _rampInfo.Dock = DockStyle.Top;
            _rampInfo.Height = UiTheme.ControlHeight;
            _rampInfo.ForeColor = UiTheme.MutedText;
            _rampInfo.AutoEllipsis = true;
            _speed.Items.Add(_rampInfo);
            foreach (string label in RampRangeLabels) _rampRange.Items.Add(label);
            _rampRange.SelectedIndex = 0;
            _rampRange.AccessibleName = UiText.T("layer.rampRange");
            AddLabeled(_speed, UiText.T("layer.rampRange"), UiText.T("layer.rampRangeTip"), _rampRange, 0);
            _rampRipple.AccessibleName = UiText.T("layer.ripple");
            AddLabeled(_speed, UiText.T("layer.ripple"), UiText.T("layer.rippleTip"), _rampRipple, 0);
            _reverse.AccessibleName = UiText.T("layer.reverse");
            AddLabeled(_speed, UiText.T("layer.reverse"), UiText.T("layer.reverseTip"), _reverse, 0);
            _freezeMs.Minimum = 100;
            _freezeMs.Maximum = 10000;
            _freezeMs.Increment = 100;
            _freezeMs.Unit = "ms";
            _freezeMs.Value = 1000;
            _freezeMs.AccessibleName = UiText.T("layer.freezeTime");
            AddLabeled(_speed, UiText.T("layer.freezeTime"), UiText.T("layer.freezeTimeTip"), _freezeMs, UiTheme.ButtonWidth + UiTheme.Space5);
            _tips.SetToolTip(_freeze, UiText.T("layer.freezeTip"));
            _speed.Items.Add(new FlowRow(_freeze));
        }

        /// <summary>G68: "Hız rampası ▾" düğmesi.</summary>
        public RoundButton RampButton { get { return _ramp; } }
        /// <summary>G68: "Rampayı kaldır" düğmesi (hız anahtarı yoksa pasif).</summary>
        public RoundButton RampRemoveButton { get { return _rampRemove; } }
        /// <summary>G68: rampa durum satırının metni.</summary>
        public string RampInfoText { get { return _rampInfo.Text; } }
        /// <summary>G68: UiText.T("layer.reverse") anahtarı.</summary>
        public ToggleSwitch ReverseSwitch { get { return _reverse; } }
        /// <summary>G68: dondurma süresi kutusu (ms).</summary>
        public NumberBox FreezeMsBox { get { return _freezeMs; } }
        /// <summary>G68: "Kareyi dondur" düğmesi.</summary>
        public RoundButton FreezeButton { get { return _freeze; } }
        /// <summary>G68: UiText.T("layer.rampRange") kutusu (Tüm klip · Kafadan sonrası · Kafaya kadar).</summary>
        public RoundComboBox RampRangeBox { get { return _rampRange; } }
        /// <summary>G68: UiText.T("layer.ripple") anahtarı (varsayılan açık).</summary>
        public ToggleSwitch RampRippleSwitch { get { return _rampRipple; } }
        /// <summary>G68: açık rampa menüsü (test tıklaması için; kapalıysa null).</summary>
        public ContextMenuStrip OpenRampMenu { get; private set; }

        /// <summary>G68: her maddesi küçük eğri resmi + Türkçe ad olan hız rampası menüsü.</summary>
        public ContextMenuStrip BuildRampMenu()
        {
            var menu = new ContextMenuStrip { ImageScalingSize = new Size(UiTheme.ButtonWidth, UiTheme.RowHeight) };
            ThemeToolStripRenderer.Style(menu);
            menu.ShowImageMargin = true;   // temalı menü resim sütununu kapatır; eğri resimleri için açılır
            foreach (SpeedRamp r in SpeedRamps.All)
            {
                SpeedRamp ramp = r;
                var item = new ToolStripMenuItem(EngineText.Of(ramp.NameText) + "   (" + EngineText.Of(ramp.SummaryText) + ")") { Image = RampImage(ramp, menu.ImageScalingSize) };
                item.Click += (s, e) => ApplyRamp(ramp.Code);
                menu.Items.Add(item);
            }
            return menu;
        }

        /// <summary>
        /// Rampanın küçük resmi: yatay eksen klibin süresi, dikey eksen hız (logaritmik: noktalı çizgi 1×, üstü hızlı, altı yavaş).
        /// </summary>
        private static Bitmap RampImage(SpeedRamp ramp, Size size)
        {
            var bmp = new Bitmap(size.Width, size.Height);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float pad = UiTheme.Space1 / 2f, w = size.Width - 1 - pad * 2, h = size.Height - 1 - pad * 2;
                // log10(hız) −0,9..0,7 aralığı (0,125×..5×) resmin altından üstüne
                Func<double, float> yOf = v => (float)(size.Height - 1 - pad - Math.Max(0.0, Math.Min(1.0, (Math.Log10(v) + 0.9) / 1.6)) * h);
                var pts = new PointF[size.Width / 2];
                for (int i = 0; i < pts.Length; i++)
                {
                    double u = i / (double)(pts.Length - 1);
                    pts[i] = new PointF((float)(pad + u * w), yOf(ramp.Sample(u)));
                }
                using (var dash = new Pen(UiTheme.MutedText) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot }) g.DrawLine(dash, pad, yOf(1.0), pad + w, yOf(1.0));
                using (var pen = new Pen(UiTheme.Accent, 2f)) g.DrawLines(pen, pts);
            }
            return bmp;
        }

        private void ShowRampMenu()
        {
            if (_id == null) return;
            ContextMenuStrip menu = BuildRampMenu();
            OpenRampMenu = menu;
            menu.Closed += (s, e) =>
            {
                if (OpenRampMenu == menu) OpenRampMenu = null;
                BeginInvokeSafe(() =>
                {
                    foreach (ToolStripItem i in menu.Items) if (i.Image != null) i.Image.Dispose();
                    menu.Dispose();
                });
            };
            menu.Show(_ramp, new Point(0, _ramp.Height));
        }

        /// <summary>G68: rampayı UiText.T("layer.rampRange") seçimine göre seçili klibe uygular ("none" = kaldır).</summary>
        public void ApplyRamp(string code)
        {
            SpeedRamp ramp = SpeedRamps.Find(code);
            var args = new JObject { ["id"] = _id, ["ramp"] = code };
            if (!_rampRipple.Checked) args["ripple"] = false;
            string where = "";
            if (ramp != null && _rampRange.SelectedIndex > 0)
            {
                ClipItem clip = _id != null ? _session.Document.FindClip(_id) : null;
                if (clip == null) return;
                long at = _playhead(), end = MyProject.Engine.Timeline.ClipEndMs(clip);
                if (at <= clip.StartMs || at >= end)
                {
                    _report(UiText.F("layer.rangeNeedsPlayhead", RampRangeLabels[_rampRange.SelectedIndex], Seconds(clip.StartMs), Seconds(end), Seconds(at)), true);
                    return;
                }
                args[_rampRange.SelectedIndex == 1 ? "fromMs" : "toMs"] = at;
                where = " " + RampRangeLabels[_rampRange.SelectedIndex].ToLower(UiText.Culture) + " (" + UiText.F("common.seconds", Seconds(at)) + ")";
            }
            RunClipTime("applySpeedRamp", args,
                ramp == null ? UiText.T("layer.rampRemoved") : UiText.F("layer.rampApplied", EngineText.Of(ramp.NameText), EngineText.Of(ramp.SummaryText), where));
        }

        private void SendReverse()
        {
            RunClipTime("setClip", new JObject { ["id"] = _id, ["reverse"] = _reverse.Checked }, _reverse.Checked ? UiText.T("layer.reversed") : UiText.T("layer.forward"));
        }

        private void SendFreeze()
        {
            ClipItem clip = _id != null ? _session.Document.FindClip(_id) : null;
            if (clip == null) return;
            long at = _playhead(), end = MyProject.Engine.Timeline.ClipEndMs(clip);
            if (at <= clip.StartMs || at >= end)
            {
                _report(UiText.F("layer.freezeNeedsPlayhead", Seconds(clip.StartMs), Seconds(end), Seconds(at)), true);
                return;
            }
            long duration = (long)_freezeMs.Value;
            RunClipTime("freezeFrame", new JObject { ["id"] = _id, ["atMs"] = at, ["durationMs"] = duration },
                UiText.F("layer.frozen", Seconds(at), Seconds(duration)));
        }

        private static string Seconds(long ms)
        {
            return UiText.Number(ms / 1000.0, "0.0##");
        }

        /// <summary>Komutu çalıştırır; hatayı ya da başarı iletisini (varsa motorun uyarısıyla) durum satırına yazar.</summary>
        private void RunClipTime(string command, JObject args, string okText)
        {
            if (_id == null) return;
            _executing = true;
            CommandResult r;
            try { r = _session.Execute(command, args); }
            finally { _executing = false; }
            if (!r.Ok) { _report(EffectListView.ErrorText(r), true); BeginInvokeSafe(() => LoadFromDocument(false)); return; }
            _report(r.Warnings.Count > 0 ? okText + " " + EngineText.Warnings(r)[r.Warnings.Count - 1] : okText, false);
            LoadFromDocument(false);
        }

        /// <summary>Rampa satırı ve ters anahtarı belgeden.</summary>
        private void LoadClipTime(ClipItem clip)
        {
            _reverse.Checked = clip.Reverse;
            List<Keyframe> keys;
            bool keyed = clip.Animations.TryGetValue("speed", out keys) && keys.Count > 0;
            _rampRemove.Enabled = keyed;
            _rampInfo.Text = keyed
                ? UiText.F("layer.speedVaries", UiText.Number(keys.Min(k => k.V), "0.##"), UiText.Number(keys.Max(k => k.V), "0.##"))
                : UiText.T("layer.speedConstant");
        }

        private void BuildMask()
        {
            _mask = NewSection(UiText.T("common.mask"));
            _maskShape.AccessibleName = UiText.T("common.maskShape");
            _maskShape.Items.Add(UiText.T("common.none"));
            _maskShape.Items.Add(UiText.T("common.rectangle"));
            _maskShape.Items.Add(UiText.T("common.ellipse"));
            AddLabeled(_mask, UiText.T("common.shape"), UiText.T("layer.maskShapeTip"), _maskShape, 0);
            AddRow(_mask, "mask.x", UiText.T("common.maskX"), UiText.T("layer.maskXTip"), 100, -200, 300, 1, 1, "%", 50);
            AddRow(_mask, "mask.y", UiText.T("common.maskY"), UiText.T("common.maskYTip"), 100, -200, 300, 1, 1, "%", 50);
            AddRow(_mask, "mask.w", UiText.T("common.maskWidth"), UiText.T("common.maskWidthTip"), 100, 0, 400, 1, 0, "%", 100);
            AddRow(_mask, "mask.h", UiText.T("common.maskHeight"), UiText.T("common.maskHeightTip"), 100, 0, 400, 1, 0, "%", 100);
            AddRow(_mask, "mask.feather", UiText.T("common.feather"), UiText.T("common.featherTip"), 100, 0, 50, 1, 0, "%", 0);
            _maskInvert.AccessibleName = UiText.T("common.maskInvertName");
            AddLabeled(_mask, UiText.T("common.invert"), UiText.T("layer.maskInvertTip"), _maskInvert, 0);
            _tips.SetToolTip(_maskEdit, UiText.T("layer.maskEditTip"));
            _mask.Items.Add(new FlowRow(_maskEdit));
            Seal(_mask);
        }

        private void BuildAnimation()
        {
            _anim = NewSection(UiText.T("common.animation"));
            foreach (string l in PresetLabels) { _inPreset.Items.Add(l); _outPreset.Items.Add(l); }
            _inPreset.SelectedIndex = 0;
            _outPreset.SelectedIndex = 0;
            _inPreset.AccessibleName = UiText.T("common.introAnimation");
            _outPreset.AccessibleName = UiText.T("common.outroAnimation");
            _animMs.Label = UiText.T("common.duration"); _animMs.Description = UiText.T("layer.animMsTip"); _animMs.Minimum = 50; _animMs.Maximum = 10000; _animMs.SoftMaximum = 3000;
            _animMs.IsInteger = true; _animMs.Step = 50; _animMs.Unit = "ms"; _animMs.DefaultValue = 500; _animMs.Value = 500;
            // G71: seçenekler eğri kataloğunun tamamı; ekranda galeri düğmesi durur, liste (AnimEaseBox) onunla eş tutulan veri yüzüdür
            foreach (string n in EaseNames) _animEase.Items.Add(n);
            _animEase.SelectedIndex = Math.Max(0, Array.IndexOf(EaseNames, DefaultAnimEase));
            _animEase.AccessibleName = UiText.T("layer.animCurveList");
            AddLabeled(_anim, UiText.T("common.intro"), UiText.T("layer.introTip"), _inPreset, 0);
            _anim.Items.Add(new FlowRow(_inApply));
            AddLabeled(_anim, UiText.T("common.outro"), UiText.T("layer.outroTip"), _outPreset, 0);
            _anim.Items.Add(new FlowRow(_outApply));
            _anim.Items.Add(new ParamPanel.ScrubLine(_animMs, null));
            AddLabeled(_anim, UiText.T("layer.curve"), UiText.T("layer.curveTip"), _animCurve, 0);
            _kenAmount.Label = UiText.T("common.amount"); _kenAmount.Description = UiText.T("layer.kenAmountTip");
            _kenAmount.Minimum = 1.0; _kenAmount.Maximum = 2.0; _kenAmount.Step = 0.05; _kenAmount.Decimals = 2; _kenAmount.Unit = "×";
            _kenAmount.DefaultValue = DefaultKenBurnsAmount; _kenAmount.Value = DefaultKenBurnsAmount;
            _kenAmountLine = new ParamPanel.ScrubLine(_kenAmount, null);
            _anim.Items.Add(_kenAmountLine);
            _kenDirection.Items.Add(UiText.T("layer.kenIn"));
            _kenDirection.Items.Add(UiText.T("layer.kenOut"));
            _kenDirection.SelectedIndex = 0;
            _kenDirection.AccessibleName = UiText.T("layer.kenDirectionName");
            _kenDirectionLine = AddLabeled(_anim, UiText.T("layer.direction"), UiText.T("layer.directionTip"), _kenDirection, 0);
            _tips.SetToolTip(_kenBurns, UiText.T("layer.kenTip"));
            _anim.Items.Add(new FlowRow(_kenBurns));
            Seal(_anim);
        }

        /// <summary>
        /// Hareket bulanıklığı: öğe yer değiştirir, büyür ya da dönerken gerçek kameradaki gibi iz bırakır; duran öğede görünmez. "Proje ayarını kullan" açıkken
        /// öğenin kendi değeri yoktur. Odak noktası: ölçek ve dönmenin sabit tuttuğu nokta (klibin kendi içinde; 50 % / 50 % = orta).
        /// </summary>
        private void BuildMotionBlur()
        {
            _motionBlur = NewSection(UiText.T("layer.motionBlur"));
            _blurAmount.Label = UiText.T("common.amount"); _blurAmount.Description = UiText.T("layer.motionBlurTip");
            _blurAmount.Minimum = 0; _blurAmount.Maximum = 100; _blurAmount.IsInteger = true; _blurAmount.Step = 5; _blurAmount.Unit = "%"; _blurAmount.DefaultValue = 0;
            _motionBlur.Items.Add(new ParamPanel.ScrubLine(_blurAmount, null));
            _blurInherit.AccessibleName = UiText.T("layer.motionBlurInherit");
            AddLabeled(_motionBlur, UiText.T("layer.motionBlurInherit"), UiText.T("layer.motionBlurInheritTip"), _blurInherit, 0);
            Seal(_motionBlur);

            _anchor = NewSection(UiText.T("layer.anchor"));
            foreach (ScrubSlider s in new[] { _anchorX, _anchorY })
            {
                s.Label = s == _anchorX ? UiText.T("layer.anchorX") : UiText.T("layer.anchorY"); s.Description = UiText.T("layer.anchorTip");
                s.Minimum = 0; s.Maximum = 100; s.IsInteger = true; s.Step = 5; s.Unit = "%"; s.DefaultValue = 50;
                _anchor.Items.Add(new ParamPanel.ScrubLine(s, null));
            }
            Seal(_anchor);
            _anchor.Card.Collapsed = true;

            _blurAmount.ValueChanged += (s, e) => { if (!_loading) RunSimple("setMotionBlur", new JObject { ["id"] = _id, ["amount"] = _blurAmount.Value / 100.0 }); };
            _blurInherit.CheckedChanged += (s, e) =>
            {
                if (_loading) return;
                if (_blurInherit.Checked) RunSimple("setMotionBlur", new JObject { ["id"] = _id, ["inherit"] = true });
                else RunSimple("setMotionBlur", new JObject { ["id"] = _id, ["amount"] = _blurAmount.Value / 100.0 });   // görünen değer öğenin kendi değeri olur
            };
            _anchorX.ValueChanged += (s, e) => { if (!_loading) RunSimple("setTransform", new JObject { ["id"] = _id, ["anchorX"] = _anchorX.Value / 100.0 }); };
            _anchorY.ValueChanged += (s, e) => { if (!_loading) RunSimple("setTransform", new JObject { ["id"] = _id, ["anchorY"] = _anchorY.Value / 100.0 }); };
        }

        public ScrubSlider MotionBlurBox { get { return _blurAmount; } }
        public ToggleSwitch MotionBlurInheritSwitch { get { return _blurInherit; } }
        public ScrubSlider AnchorXBox { get { return _anchorX; } }
        public ScrubSlider AnchorYBox { get { return _anchorY; } }

        private void BuildCamera()
        {
            _cameraSection = NewSection(UiText.T("common.camera"));
            AddRow(_cameraSection, "x", UiText.T("layer.cameraX"), UiText.T("layer.cameraXTip"), 100, -200, 300, 1, 1, "%", 50);
            AddRow(_cameraSection, "y", UiText.T("layer.cameraY"), UiText.T("layer.cameraYTip"), 100, -200, 300, 1, 1, "%", 50);
            AddRow(_cameraSection, "zoom", UiText.T("common.zoom"), UiText.T("layer.zoomTip"), 100, 10, 2000, 5, 0, "%", 100);
            AddRow(_cameraSection, "rotationDeg", UiText.T("layer.cameraRotation"), UiText.T("layer.clockwiseTip"), 1, -3600, 3600, 1, 1, "°", 0);
            // G71: sarsıntı (deprem/darbe titremesi). Genlik 0 iken görüntü hiç sarsılmaz.
            AddRow(_cameraSection, "shake.amp", UiText.T("layer.shakeAmp"), UiText.T("layer.shakeAmpTip"),
                100, 0, 100, 0.5, 1, "%", 0).Scrub.SoftMaximum = 20;
            AddRow(_cameraSection, "shake.freq", UiText.T("layer.shakeFreq"), UiText.T("layer.shakeFreqTip"),
                1, 0, 60, 0.5, 1, "Hz", 8).Scrub.SoftMaximum = 30;
            _shakeSeed.Minimum = 0; _shakeSeed.Maximum = 16777215; _shakeSeed.Increment = 1; _shakeSeed.AccessibleName = UiText.T("layer.shakeSeed");
            AddLabeled(_cameraSection, UiText.T("layer.shakeSeed"), UiText.T("layer.shakeSeedTip"), _shakeSeed, UiTheme.ButtonWidth + UiTheme.Space5);
            _cameraSection.Items.Add(new FlowRow(_cameraReset));
            Seal(_cameraSection);
        }

        private void BuildModulation()
        {
            _modulation = NewSection(UiText.T("common.modulationMusic"));
            _modulation.Items.Add(_modSection);
            Seal(_modulation);
            _modSection.ContentHeightChanged += (s, e) => LayoutSections();
        }

        private void BuildClipEffects()
        {
            _fx = NewSection(UiText.T("layer.tabEffects"));
            _fx.Items.Add(_clipFx);
            Seal(_fx);
            _clipFx.SizeChanged += (s, e) => { if (_fx.Shown) LayoutSections(); };
        }

        /// <summary>Seçilen öğenin sekmeleri: fotoda ve üreticide hız yok; kamera ve ses klibi tek sayfa.</summary>
        private void SetTabs(Kind kind)
        {
            var tabs = new List<KeyValuePair<string, string>>();
            if (kind == Kind.Clip || kind == Kind.Image || kind == Kind.Generator)
            {
                tabs.Add(InspectorTabs.Tab(TabPicture, UiText.T("layer.tabPicture")));
                if (kind == Kind.Clip) tabs.Add(InspectorTabs.Tab(TabSpeed, UiText.T("layer.speedAudio")));
                tabs.Add(InspectorTabs.Tab(TabMotion, UiText.T("layer.tabMotion")));
                tabs.Add(InspectorTabs.Tab(TabEffects, UiText.T("layer.tabEffects")));
            }
            _tabs.Set(tabs.ToArray());
        }

        /// <summary>Bölüm açık sekmede mi? Sekmesiz seçimde (kamera, ses) hepsi görünür.</summary>
        private bool OnPage(Section s)
        {
            if (_outer != null) return s.Tab == _page;
            return _tabs.Current == null || s.Tab == _tabs.Current;
        }

        /// <summary>G60 "Modülasyon" bölümü (test/tanı).</summary>
        public ModulationSection Modulation { get { return _modSection; } }

        /// <summary>Yazıda yalnız eksik olanlar: opaklık + karışım modu (konum/ölçek/dönme TextInspector'da). Aynı satırlar ayrı bir bölümde.</summary>
        private void BuildTextBasic()
        {
            _textBasic = NewSection(UiText.T("layer.blendOpacity"));
            // Yazıda opaklık için ikinci bir satır; "transform.opacity" yolunu temel bölümdeki satır da kullanır — burada AYRI satır, aynı yol
            Row r = AddRow(_textBasic, "transform.opacity", UiText.T("common.opacity"), UiText.T("layer.opacityTip"), 100, 0, 100, 1, 0, "%", 100);
            r.Section = _textBasic;
            AddLabeled(_textBasic, UiText.T("common.blendMode"), UiText.T("layer.blendTip"), _textBlend, 0);
            Seal(_textBasic);
        }

        // ---------------------------------------------------------------- Olaylar

        private void WireEvents()
        {
            foreach (Row r in _rows)
            {
                Row row = r;
                row.Scrub.InteractionStarted += (s, e) => { _gesture = NewGesture(); };
                row.Scrub.ValueCommitted += (s, e) => { _gesture = null; };
                row.Scrub.ValueChanged += (s, e) => { if (!_loading) SendValue(row); };
                row.Key.Click += (s, e) => ToggleKey(row);
                row.Key.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) ShowKeyMenu(row); };   // G71
                row.Prev.Click += (s, e) => GoToKey(row, false);
                row.Next.Click += (s, e) => GoToKey(row, true);
            }
            // G71: ses klibi sönmeleri (her sürükleme / yazma tek geri al adımı)
            WireAudioFade(_audioFadeIn, "fadeInMs");
            WireAudioFade(_audioFadeOut, "fadeOutMs");
            _shakeSeed.ValueChanged += (s, e) => { if (!_loading) SendShakeSeed(); };
            _animEase.SelectedIndexChanged += (s, e) =>
            {
                if (_animEase.SelectedIndex < 0) return;
                _animCurveName = EaseNames[_animEase.SelectedIndex];
                _animCurve.Curve = _animCurveName;
            };
            _animCurve.Click += (s, e) => ShowCurveGallery();
            foreach (RoundComboBox b in new[] { _blend, _textBlend })
            {
                RoundComboBox box = b;
                box.SelectedIndexChanged += (s, e) => { if (!_loading && box.SelectedIndex >= 0) SendBlend(BlendModes.Names[box.SelectedIndex]); };
            }
            _flipH.CheckedChanged += (s, e) => { if (!_loading) RunSimple("setTransform", new JObject { ["id"] = _id, ["flipH"] = _flipH.Checked }); };
            _flipV.CheckedChanged += (s, e) => { if (!_loading) RunSimple("setTransform", new JObject { ["id"] = _id, ["flipV"] = _flipV.Checked }); };
            _fit.Click += (s, e) => RunSimple("fitClip", new JObject { ["id"] = _id, ["mode"] = "fit" });
            _fill.Click += (s, e) => RunSimple("fitClip", new JObject { ["id"] = _id, ["mode"] = "fill" });
            _crop.Click += (s, e) => { if (_gizmo != null) _gizmo.Mode = _gizmo.Mode == GizmoMode.Crop ? GizmoMode.Transform : GizmoMode.Crop; };
            _maskEdit.Click += (s, e) => { if (_gizmo != null) _gizmo.Mode = _gizmo.Mode == GizmoMode.Mask ? GizmoMode.Transform : GizmoMode.Mask; };
            _fadeIn.ValueChanged += (s, e) => { if (!_loading) RunSimple("setClip", new JObject { ["id"] = _id, ["fadeInMs"] = (long)_fadeIn.Value }); };
            _fadeOut.ValueChanged += (s, e) => { if (!_loading) RunSimple("setClip", new JObject { ["id"] = _id, ["fadeOutMs"] = (long)_fadeOut.Value }); };
            _maskShape.SelectedIndexChanged += (s, e) => { if (!_loading) SendMaskShape(); };
            _maskInvert.CheckedChanged += (s, e) => { if (!_loading) SendMaskInvert(); };
            _inApply.Click += (s, e) => ApplyPreset("in", _inPreset.SelectedIndex);
            _outApply.Click += (s, e) => ApplyPreset("out", _outPreset.SelectedIndex);
            _kenBurns.Click += (s, e) => ApplyKenBurns();
            _ramp.Click += (s, e) => ShowRampMenu();   // G68
            _rampRemove.Click += (s, e) => ApplyRamp(SpeedRamps.None);
            _reverse.CheckedChanged += (s, e) => { if (!_loading) SendReverse(); };
            _freeze.Click += (s, e) => SendFreeze();
            _removeBg.Click += (s, e) => { var h = RemoveBackgroundRequested; if (h != null && _id != null) h(_id); };
            _generatorBox.SelectedIndexChanged += (s, e) => { if (!_loading) SendGenerator(); };   // G59
            _generatorSettings.Click += (s, e) =>
            {
                ClipItem clip = _session != null && _id != null ? _session.Document.FindClip(_id) : null;
                var h = GeneratorSettingsRequested;
                if (h != null && clip != null && clip.Generator != null) h(clip.Generator.Id);
            };
            _cameraReset.Click += (s, e) => ResetCamera();
        }

        private void ResetCamera()
        {
            if (_session == null) return;
            var args = new JObject { ["x"] = 0.5, ["y"] = 0.5, ["zoom"] = 1.0, ["rotationDeg"] = 0.0 };
            // G71: sarsıntı açıksa o da kapanır (anahtarlıysa motor reddederdi: ona dokunulmaz)
            CameraData cam = _session.Document.Camera;
            if (cam.Shake.Amp != 0 && !PropertyEdit.HasKeys(_session.Document, CameraData.Id, "shake.amp")) args["shake"] = new JObject { ["amp"] = 0.0 };
            RunSimple("setCamera", args);
        }

        // ---------------------------------------------------------------- G71: ses sönmesi, sarsıntı tohumu, eğri galerisi, Ken Burns, ◆ menüsü

        private void WireAudioFade(ScrubSlider s, string field)
        {
            s.InteractionStarted += (o, e) => { _gesture = NewGesture(); };
            s.ValueCommitted += (o, e) => { _gesture = null; };
            s.ValueChanged += (o, e) =>
            {
                if (_loading || _id == null) return;
                RunGesture(new JArray { Command("setClip", new JObject { ["id"] = _id, [field] = (long)s.Value }) });
            };
        }

        private void SendShakeSeed()
        {
            _gesture = null;   // her tohum değişikliği kendi geri al adımı
            RunGesture(new JArray { Command("setCamera", new JObject { ["shake"] = new JObject { ["seed"] = (long)_shakeSeed.Value } }) });
        }

        private static JObject Command(string name, JObject args)
        {
            return new JObject { ["command"] = name, ["args"] = args };
        }

        private void ShowCurveGallery()
        {
            EasingPopup popup = EasingPopup.Open(_animCurve, _animCurveName, (s, e) => SetAnimCurve(e.Name));
            OpenCurvePopup = popup;
            popup.FormClosed += (s, e) => { if (OpenCurvePopup == popup) OpenCurvePopup = null; };
        }

        /// <summary>Girişe/çıkışa uygulanacak eğriyi seçer (galeri ve liste aynı değeri gösterir). Belgeyi değiştirmez.</summary>
        private void SetAnimCurve(string name)
        {
            int i = Array.IndexOf(EaseNames, name);
            if (i >= 0) _animEase.SelectedIndex = i;
            _animCurveName = name;
            _animCurve.Curve = name;
        }

        private void ApplyKenBurns()
        {
            var args = new JObject { ["id"] = _id, ["preset"] = "kenBurns" };
            if (Math.Abs(_kenAmount.Value - DefaultKenBurnsAmount) > 1e-9) args["amount"] = _kenAmount.Value;
            if (_kenDirection.SelectedIndex == 1) args["direction"] = "out";
            RunSimple("applyAnimation", args);
        }

        /// <summary>G71: bir satırın ◆ sağ tık menüsü (test de madde listesini okur). Alanda anahtar yoksa madde pasiftir.</summary>
        public ContextMenuStrip BuildKeyMenu(string path)
        {
            var menu = new ContextMenuStrip();
            ThemeToolStripRenderer.Style(menu);
            IAnimatable o = _session == null ? null : Owner;
            List<Keyframe> keys = null;
            int count = o != null && o.Animations.TryGetValue(path, out keys) ? keys.Count : 0;
            var item = new ToolStripMenuItem(ClearKeysText + (count > 0 ? " (" + count + ")" : "")) { Enabled = count > 0 };
            string id = _id;
            item.Click += (s, e) => { if (_id == id) RunSimple("clearKeyframes", new JObject { ["id"] = id, ["path"] = path }); };
            menu.Items.Add(item);
            return menu;
        }

        private void ShowKeyMenu(Row row)
        {
            if (_id == null) return;
            ContextMenuStrip menu = BuildKeyMenu(row.Path);
            _keyMenu = menu;
            OpenKeyMenu = menu;
            menu.Closed += (s, e) =>
            {
                if (OpenKeyMenu == menu) OpenKeyMenu = null;
                BeginInvokeSafe(menu.Dispose);
            };
            menu.Show(row.Key, new Point(0, row.Key.Height));
        }

        private string NewGesture()
        {
            return "ins-" + (++_gestureCounter).ToString(CultureInfo.InvariantCulture);
        }

        private Row FindRow(string path)
        {
            // yazıda opaklık satırı ayrı bölümde: görünür olan öncelikli
            Row first = null;
            foreach (Row r in _rows)
                if (r.Path == path)
                {
                    if (first == null) first = r;
                    if (r.Section.Shown) return r;
                }
            return first;
        }

        /// <summary>Alan değeri → PropertyEdit komutları → tek geri al adımı.</summary>
        private void SendValue(Row row)
        {
            if (_id == null) return;
            bool autoKey = _gizmo != null && _gizmo.AutoKeyframe;
            RunGesture(ValueCommands(_session.Document, _id, row.Path, row.Scrub.Value / row.Scale, _playhead(), autoKey));
        }

        /// <summary>Bir alanı v (belge birimi) yapan komutlar: kaydırıcı da "Göster" de bunu kullanır.</summary>
        private JArray ValueCommands(ProjectDocument doc, string id, string path, double v, long playheadMs, bool autoKey)
        {
            JArray cmds = PropertyEdit.Build(doc, _effects, id, path, v, playheadMs, autoKey);
            // G71: sarsıntının düz (anahtarsız) değeri setCamera'da iç içe "shake" nesnesidir (PropertyEdit yalnız x/y/zoom/dönme için düz yazar)
            if (path.StartsWith("shake.", StringComparison.Ordinal) && !autoKey && !PropertyEdit.HasKeys(doc, id, path))
                cmds = new JArray { Command("setCamera", new JObject { ["shake"] = new JObject { [path.Substring("shake.".Length)] = v } }) };
            return cmds;
        }

        // ---------------------------------------------------------------- G81: "Göster"

        /// <summary>
        /// "Göster" aralıkları (ekrandaki birimle). Kaydırıcının bütün aralığı değil, etkinin görünür kaldığı kısım:
        /// ör. konum −200..300 gezseydi klip çoğu an ekranın dışında kalırdı. Listede olmayan alanda (ses, hız) düğme yok:
        /// biri görüntüde bir şey göstermez, öteki klibin süresini değiştirir.
        /// </summary>
        private static readonly Dictionary<string, double[]> ShowRanges = new Dictionary<string, double[]>(StringComparer.Ordinal)
        {
            { "transform.x", new[] { 30.0, 70.0 } },           // sola ↔ sağa kayar
            { "transform.y", new[] { 30.0, 70.0 } },           // yukarı ↔ aşağı kayar
            { "transform.scale", new[] { 50.0, 150.0 } },      // küçülür ↔ büyür
            { "transform.rotationDeg", new[] { -30.0, 30.0 } },// iki yana yatar
            { "transform.opacity", new[] { 0.0, 100.0 } },     // kaybolur ↔ belirir
            { "transform.crop.l", new[] { 0.0, 40.0 } },       // soldan kesilip açılır
            { "transform.crop.t", new[] { 0.0, 40.0 } },
            { "transform.crop.r", new[] { 0.0, 40.0 } },
            { "transform.crop.b", new[] { 0.0, 40.0 } },
            { "mask.x", new[] { 25.0, 75.0 } },                // görünen pencere kayar
            { "mask.y", new[] { 25.0, 75.0 } },
            { "mask.w", new[] { 20.0, 100.0 } },               // görünen pencere daralıp genişler
            { "mask.h", new[] { 20.0, 100.0 } },
            { "mask.feather", new[] { 0.0, 30.0 } },           // kenar keskin ↔ yumuşak
            { "x", new[] { 35.0, 65.0 } },                     // kamera sağa/sola bakar
            { "y", new[] { 35.0, 65.0 } },
            { "zoom", new[] { 100.0, 200.0 } },                // yaklaşır ↔ uzaklaşır
            { "rotationDeg", new[] { -15.0, 15.0 } },
            { "shake.amp", new[] { 0.0, 8.0 } },               // sarsıntı yok ↔ güçlü
            { "shake.freq", new[] { 1.0, 30.0 } },             // yalpalama ↔ titreme (genlik 0 ise görünmez)
        };

        private readonly SliderSweeps _sweeps = new SliderSweeps();

        /// <summary>"Göster" süpürmesi (EditorForm verir; denetçiler tek örneği paylaşır).</summary>
        public void AttachSweep(ParamSweep sweep) { _sweeps.Attach(sweep); }

        /// <summary>Bir alanın "Göster" düğmesi (yoksa null). Test için.</summary>
        public IconButton SweepButton(string path)
        {
            Row r = FindRow(path);
            return r == null ? null : _sweeps.ButtonFor(r.Scrub);
        }

        private SweepTarget SweepFor(Row row)
        {
            double[] range;
            if (_id == null || _session == null || !ShowRanges.TryGetValue(row.Path, out range)) return null;
            string id = _id;
            return SweepTarget.Commands(_effects, id, row.Path, range[0], range[1],
                (doc, v, head) => ValueCommands(doc, id, row.Path, v / row.Scale, head, false),
                (doc, now) => SweepTarget.MoveIntoItem(doc, id, now));
        }

        private void RunGesture(JArray cmds)
        {
            if (cmds.Count == 0) return;
            _executing = true;
            CommandResult r;
            try { r = _session.ExecuteGesture(_gesture ?? NewGesture(), cmds); }
            finally { _executing = false; }
            if (!r.Ok)
            {
                _report(EffectListView.ErrorText(r), true);
                BeginInvokeSafe(() => LoadFromDocument(false));   // kutu belgedeki değere dönsün
                return;
            }
            RefreshKeyStates();
        }

        private void RunSimple(string command, JObject args)
        {
            if (_id == null && command != "setCamera") return;
            _executing = true;
            CommandResult r;
            try { r = _session.Execute(command, args); }
            finally { _executing = false; }
            if (!r.Ok) { _report(EffectListView.ErrorText(r), true); BeginInvokeSafe(() => LoadFromDocument(false)); return; }
            LoadFromDocument(false);
        }

        private void BeginInvokeSafe(Action a)
        {
            if (IsHandleCreated) BeginInvoke(a); else a();
        }

        /// <summary>G59: tür kutusu → setGenerator (tek Geri Al adımı); uymayan ayarlar durum çubuğunda söylenir.</summary>
        private void SendGenerator()
        {
            int i = _generatorBox.SelectedIndex;
            if (_id == null || i < 0 || i >= _generatorCodes.Count) return;
            _executing = true;
            CommandResult r;
            try { r = _session.Execute("setGenerator", new JObject { ["clip"] = _id, ["generator"] = _generatorCodes[i] }); }
            finally { _executing = false; }
            if (!r.Ok) { _report(EffectListView.ErrorText(r), true); BeginInvokeSafe(() => LoadFromDocument(false)); return; }
            _report(r.Warnings.Count > 0 ? EngineText.Warnings(r)[0] : UiText.F("layer.generatorChanged", _generatorBox.Items[i]), false);
            LoadFromDocument(false);
        }

        /// <summary>Tür kutusunu doldurur (yerleşikler + kullanıcının üreticileri) ve klibin üreticisini seçer.</summary>
        private void LoadGeneratorBox(ClipItem clip)
        {
            bool was = _loading;
            _loading = true;
            try
            {
                List<string> codes = GeneratorLibrary.AllCodes(_effects);
                if (!codes.SequenceEqual(_generatorCodes))
                {
                    _generatorCodes.Clear();
                    _generatorCodes.AddRange(codes);
                    _generatorBox.Items.Clear();
                    foreach (string code in codes) _generatorBox.Items.Add(EffectText.Name(GeneratorLibrary.Resolve(_effects, code)));
                }
                _generatorBox.SelectedIndex = _generatorCodes.IndexOf(clip.Generator.Effect);
            }
            finally { _loading = was; }
        }

        private void SendBlend(string name)
        {
            if (_kind == Kind.Text) RunSimple("setText", new JObject { ["id"] = _id, ["blend"] = name });
            else RunSimple("setClip", new JObject { ["id"] = _id, ["blend"] = name });
        }

        private void SendMaskShape()
        {
            ClipItem clip = _session.Document.FindClip(_id);
            if (clip == null) return;
            int i = _maskShape.SelectedIndex;
            if (i <= 0) { RunSimple("setMask", new JObject { ["id"] = _id, ["mask"] = JValue.CreateNull() }); return; }
            string shape = i == 1 ? "rect" : "ellipse";
            MaskData cur = clip.Mask ?? new MaskData { X = 0.5, Y = 0.5, W = 0.6, H = 0.6 };
            RunSimple("setMask", MaskArgs(cur, shape, cur.Invert));
        }

        private void SendMaskInvert()
        {
            ClipItem clip = _session.Document.FindClip(_id);
            if (clip == null || clip.Mask == null) return;
            RunSimple("setMask", MaskArgs(clip.Mask, clip.Mask.Shape, _maskInvert.Checked));
        }

        private JObject MaskArgs(MaskData m, string shape, bool invert)
        {
            return new JObject
            {
                ["id"] = _id,
                ["mask"] = new JObject
                {
                    ["shape"] = shape, ["x"] = m.X, ["y"] = m.Y, ["w"] = m.W, ["h"] = m.H, ["feather"] = m.Feather, ["invert"] = invert
                }
            };
        }

        private void ApplyPreset(string kind, int index)
        {
            if (index < 0) return;
            var args = new JObject
            {
                ["id"] = _id, ["preset"] = PresetNames[index], ["kind"] = kind, ["durationMs"] = (long)_animMs.Value,
                ["ease"] = _animCurveName
            };
            RunSimple("applyAnimation", args);
        }

        // ---------------------------------------------------------------- Anahtar düğmeleri

        private IAnimatable Owner { get { return _id == null ? null : _session.Document.FindAnimatable(_id); } }

        private long LocalMs()
        {
            IAnimatable o = Owner;
            return o == null ? 0 : Math.Max(0, _playhead() - _session.Document.OriginOf(o));
        }

        private void ToggleKey(Row row)
        {
            IAnimatable o = Owner;
            if (o == null) return;
            long local = LocalMs();
            List<Keyframe> keys;
            bool here = o.Animations.TryGetValue(row.Path, out keys) && keys.Any(k => k.TMs == local);
            _executing = true;
            CommandResult r;
            try
            {
                if (here) r = _session.Execute("removeKeyframe", new JObject { ["id"] = _id, ["path"] = row.Path, ["tMs"] = local });
                else
                {
                    double v = Animatable.ValueAt(o, row.Path, local);   // anahtar o anki değeri sabitler
                    r = _session.Execute("setKeyframe", new JObject { ["id"] = _id, ["path"] = row.Path, ["tMs"] = local, ["v"] = v });
                }
            }
            finally { _executing = false; }
            if (!r.Ok) _report(EffectListView.ErrorText(r), true);
            LoadFromDocument(false);
        }

        private void GoToKey(Row row, bool next)
        {
            IAnimatable o = Owner;
            List<Keyframe> keys;
            if (o == null || !o.Animations.TryGetValue(row.Path, out keys) || keys.Count == 0) { _report(UiText.T("common.noKeyframe"), false); return; }
            long local = LocalMs();
            Keyframe target = next ? keys.FirstOrDefault(k => k.TMs > local) : keys.LastOrDefault(k => k.TMs < local);
            if (target == null) { _report(next ? UiText.T("common.noNextKeyframe") : UiText.T("common.noPrevKeyframe"), false); return; }
            _seek(_session.Document.OriginOf(o) + target.TMs);
        }

        // ---------------------------------------------------------------- Yükleme

        private void SetOn(Control c, bool on)
        {
            // G71: ebeveyn gizliyken "Visible = false" WinForms'ta etkisizdir (satır sonradan görünür, yüksekliği sayılmadığı için alttakiler kesilirdi):
            // gizlenen satırın yüksekliği de sıfırlanır
            Collapse(c, !on);
            c.Visible = on;
            if (on) _off.Remove(c); else _off.Add(c);
        }

        private void Collapse(Control c, bool collapsed)
        {
            int full;
            if (collapsed)
            {
                if (c.Height > 0) _fullHeights[c] = c.Height;
                c.Height = 0;
            }
            else if (c.Height == 0 && _fullHeights.TryGetValue(c, out full)) c.Height = full;
        }

        /// <summary>G71: yalnız yükseklikle gizlenen satır (Visible'a dokunulmaz: dizilme sırası korunur).</summary>
        private void SetRowShown(Control c, bool shown)
        {
            Collapse(c, !shown);
            c.Enabled = shown;
            if (shown) _off.Remove(c); else _off.Add(c);
        }

        private void ShowEmpty()
        {
            _kind = Kind.None;
            _clipFx.Bind(null, null, null);
            _content.Visible = false;
            _emptyLabel.Visible = true;
        }

        private void LoadFromDocument(bool selectionChanged)
        {
            if (_session == null) return;
            ProjectDocument doc = _session.Document;
            Kind kind = Kind.None;
            string name = "", caption = "";
            if (_id == CameraData.Id) { kind = Kind.Camera; name = UiText.T("common.camera"); caption = UiText.T("layer.cameraCaption"); }
            else if (_id != null)
            {
                ClipItem clip = doc.FindClip(_id);
                TextItem text = clip == null ? doc.FindText(_id) : null;
                Func<string, string> range = what => InspectorHeader.Range(what, clip.StartMs, MyProject.Engine.Timeline.ClipEndMs(clip));
                name = InspectorHeader.ClipName(doc, clip);
                if (clip != null && clip.Generator != null)
                {
                    kind = Kind.Generator;   // G59: medya, hız ve ses alanları yok
                    EffectDescriptor d = GeneratorLibrary.Resolve(_effects, clip.Generator.Effect);
                    name = d != null ? EffectText.Name(d) : clip.Generator.Effect;
                    caption = range(UiText.T("layer.generator"));
                    LoadGeneratorBox(clip);
                }
                else if (clip != null && clip.Transform != null)
                {
                    kind = clip.IsImage ? Kind.Image : Kind.Clip;
                    caption = range(clip.FreezeAtMs.HasValue ? UiText.T("layer.whatFrozen") : clip.IsImage ? UiText.T("layer.whatPhoto") : clip.Reverse ? UiText.T("layer.whatReversed") : UiText.T("layer.whatClip"));   // G68
                }
                else if (clip != null)
                {
                    kind = Kind.Audio;   // G71: dönüşümü olmayan klip = yalnız ses
                    caption = range(clip.Reverse ? UiText.T("layer.audioClipReversed") : UiText.T("layer.audioClip"));
                }
                else if (text != null) { kind = Kind.Text; name = text.Text; caption = UiText.T("shell.text"); }
            }
            if (kind == Kind.None) { ShowEmpty(); return; }

            _kind = kind;
            _emptyLabel.Visible = false;
            _content.Visible = true;
            _title.SetContent(name, caption, Color.Empty);
            string thumbClip = kind == Kind.Clip || kind == Kind.Image ? _id : null;
            if (selectionChanged || !_title.HasThumb)
                _title.SetThumb(thumbClip == null || ThumbOf == null ? (Func<Bitmap>)null : () =>
                {
                    ClipItem c = _session == null ? null : _session.Document.FindClip(thumbClip);
                    return c == null ? null : ThumbOf(c);
                });
            _titleText = caption + " · " + name;
            if (selectionChanged)
            {
                _scroll.AutoScrollPosition = new Point(0, 0);
                // Önceki denetçi gizlenirken odak bu panele geçip onu aşağı kaydırabiliyor: yerleşim bitince yeniden başa
                if (IsHandleCreated) BeginInvoke(new Action(() => { if (!IsDisposed) _scroll.AutoScrollPosition = Point.Empty; }));
            }

            // hangi bölümler görünür
            bool clipLike = kind == Kind.Clip || kind == Kind.Image || kind == Kind.Generator;
            _generator.Shown = kind == Kind.Generator;
            _background.Shown = clipLike && kind != Kind.Generator;   // üreticide arka plan kaldırma yok
            _basic.Shown = _crop4.Shown = _fx.Shown = _anchor.Shown = clipLike;
            _motionBlur.Shown = clipLike || kind == Kind.Text;
            _speed.Shown = kind == Kind.Clip;
            _mask.Shown = clipLike;
            _audioSound.Shown = kind == Kind.Audio;
            _audioSpeed.Shown = kind == Kind.Audio;
            _anim.Shown = kind != Kind.Camera && kind != Kind.Audio;
            _cameraSection.Shown = kind == Kind.Camera;
            _textBasic.Shown = kind == Kind.Text;
            _modulation.Shown = kind != Kind.Audio;   // ses düzeyi ve hız motorda modüle edilemez
            if (_modulation.Shown)
            {
                _modSection.Attach(_session, _effects, _playhead, _report);
                if (_modSection.OwnerId == _id) _modSection.Reload(); else _modSection.Bind(_id);
            }
            SetTabs(kind);
            if (_fx.Shown) _clipFx.Bind(_session, _effects, _id);
            SetRowShown(_kenAmountLine, clipLike);
            SetRowShown(_kenDirectionLine, clipLike);

            // satır görünürlüğü
            foreach (Row r in _rows)
            {
                bool v = r.Section.Shown;
                if (r.Section == _basic && kind == Kind.Image) v = true;
                SetOn(r.Line, v);
                r.Line.Enabled = true;
            }
            foreach (Row r in _rows.Where(x => x.Section == _speed)) SetOn(r.Line, kind == Kind.Clip);
            LoadValues();
            LayoutSections();
            SyncModeButtons();
        }

        private void RefreshValues()
        {
            if (_id == null || _kind == Kind.None) return;
            LoadValues();
        }

        private void LoadValues()
        {
            IAnimatable owner = Owner;
            if (owner == null) return;
            ProjectDocument doc = _session.Document;
            long local = LocalMs();
            _lastMs = _playhead();
            ClipItem maskOwner = owner as ClipItem;
            bool hasMask = maskOwner != null && maskOwner.Mask != null;
            foreach (Row r in _rows.Where(x => x.Section == _mask)) SetOn(r.Line, hasMask && _mask.Shown);
            _loading = true;
            try
            {
                foreach (Row r in _rows)
                {
                    if (!r.Section.Shown || _off.Contains(r.Line) || r.Scrub.IsDragging || r.Scrub.IsEditing) continue;
                    double baseValue;
                    if (!AnimPaths.TryGetBase(owner, r.Path, out baseValue)) { SetOn(r.Line, false); continue; }
                    double v = Animatable.ValueAt(owner, r.Path, local) * r.Scale;
                    if (Math.Abs(r.Scrub.Value - v) > 1e-9) r.Scrub.Value = v;
                }
                // G71: sarsıntı tohumu ve ses klibinin sönmeleri
                CameraData cam = owner as CameraData;
                if (cam != null) _shakeSeed.Value = cam.Shake.Seed;
                ClipItem sound = owner as ClipItem;
                if (sound != null && _kind == Kind.Audio)
                {
                    long length = MyProject.Engine.Timeline.ClipLengthMs(sound);   // sönme klipten uzun olamaz
                    LoadFade(_audioFadeIn, sound.FadeInMs, length);
                    LoadFade(_audioFadeOut, sound.FadeOutMs, length);
                    List<Keyframe> speedKeys;
                    bool speedKeyed = sound.Animations.TryGetValue("speed", out speedKeys) && speedKeys.Count > 0;
                    Row speed = _rows.First(r => r.Section == _audioSpeed);
                    speed.Line.ShowButtons = speedKeyed;
                }
                ClipItem clip = owner as ClipItem;
                TextItem text = owner as TextItem;
                string blend = clip != null ? clip.Blend : text != null ? text.Blend : BlendModes.Normal;
                int bi = Array.IndexOf(BlendModes.Names, blend ?? BlendModes.Normal);
                (text != null ? _textBlend : _blend).SelectedIndex = bi < 0 ? 0 : bi;
                if (_motionBlur.Shown)
                {
                    double? own = clip != null ? clip.MotionBlur : text != null ? text.MotionBlur : null;
                    _blurInherit.Checked = !own.HasValue;
                    if (!_blurAmount.IsDragging && !_blurAmount.IsEditing) _blurAmount.Value = (own ?? _session.Document.Canvas.MotionBlur ?? 0) * 100;
                }
                if (clip != null && clip.Transform != null)
                {
                    if (!_anchorX.IsDragging && !_anchorX.IsEditing) _anchorX.Value = clip.Transform.AnchorX * 100;
                    if (!_anchorY.IsDragging && !_anchorY.IsEditing) _anchorY.Value = clip.Transform.AnchorY * 100;
                    _flipH.Checked = clip.Transform.FlipH;
                    _flipV.Checked = clip.Transform.FlipV;
                    if (!_fadeIn.IsDragging) _fadeIn.Value = clip.FadeInMs;
                    if (!_fadeOut.IsDragging) _fadeOut.Value = clip.FadeOutMs;
                    LoadClipTime(clip);   // G68
                    _maskShape.SelectedIndex = clip.Mask == null ? 0 : (clip.Mask.Shape == "ellipse" ? 2 : 1);
                    _maskInvert.Checked = clip.Mask != null && clip.Mask.Invert;
                }
            }
            finally { _loading = false; }
            RefreshKeyStates();
            UpdateAnimButtons();
            SyncModeButtons();
            UpdateBackgroundCard();
        }

        private static void LoadFade(ScrubSlider s, long value, long clipLength)
        {
            if (s.IsDragging || s.IsEditing) return;
            double max = Math.Max(value, Math.Min(60000, clipLength));
            s.Maximum = max;
            s.SoftMaximum = Math.Min(5000, max);
            s.Value = value;
        }

        /// <summary>
        /// G63: UiText.T("layer.background") kartının metinleri belgeden: klipte colorkey varsa düğme "Arka plan kaldırıldı — ayarla"; efektin aktif olduğu
        /// aralıkta klibin ALTINDA başka video/foto yoksa bilgi satırı "Altına video/foto koyun…" der (saydam alan siyah görünür).
        /// </summary>
        private void UpdateBackgroundCard()
        {
            if (_background == null || _session == null) return;
            ClipItem clip = _id != null ? _session.Document.FindClip(_id) : null;
            EffectItem key = clip != null && clip.Effects != null ? clip.Effects.FirstOrDefault(e => e.Effect == "colorkey") : null;
            _removeBg.Text = key != null ? AdjustBackgroundText : RemoveBackgroundText;
            string text;
            if (key != null && !HasVisualBelow(clip))
                text = (_bgNote != null ? _bgNote + " " : "") + NothingBelowText;
            else if (_bgNote != null) text = _bgNote;
            else text = key != null ? UiText.T("layer.keyedBgHint") : BackgroundHelpText;
            if (_bgInfo.Text != text) _bgInfo.Text = text;
        }

        // klibin bulunduğu izin ALTINDAKİ (belgede daha önce gelen) görünür video izlerinde, klibin süresiyle çakışan klip var mı
        private bool HasVisualBelow(ClipItem clip)
        {
            ProjectDocument doc = _session.Document;
            int ti = doc.Tracks.FindIndex(t => t.Clips.Contains(clip));
            if (ti < 0) return true;
            long from = clip.StartMs, to = MyProject.Engine.Timeline.ClipEndMs(clip);
            for (int i = 0; i < ti; i++)
            {
                Track b = doc.Tracks[i];
                if (b.Hidden || b.Kind != ProjectDocument.VideoKind) continue;
                foreach (ClipItem c in b.Clips)
                    if (c.StartMs < to && MyProject.Engine.Timeline.ClipEndMs(c) > from) return true;
            }
            return false;
        }

        private void UpdateAnimButtons()
        {
            _kenBurns.Visible = _kind == Kind.Clip || _kind == Kind.Image || _kind == Kind.Generator;
            _kenBurns.Kind = _kind == Kind.Image ? ButtonKind.Secondary : ButtonKind.Secondary;
        }

        /// <summary>◆ düğmelerinin durumu: kafada anahtar → ◆ dolu (işaretli); başka yerde anahtar var → ◈; yok → ◇.</summary>
        private void RefreshKeyStates()
        {
            IAnimatable owner = Owner;
            if (owner == null) return;
            long local = LocalMs();
            foreach (Row r in _rows)
            {
                if (!r.Section.Shown) continue;
                List<Keyframe> keys;
                bool any = owner.Animations.TryGetValue(r.Path, out keys) && keys.Count > 0;
                bool here = any && keys.Any(k => k.TMs == local);
                r.Key.Glyph = here ? "◆" : (any ? "◈" : "◇");
                r.Key.Checked = here;
                r.Line.Keyed = any;
                r.Prev.Enabled = any && keys.Any(k => k.TMs < local);
                r.Next.Enabled = any && keys.Any(k => k.TMs > local);
            }
        }

        private void SyncModeButtons()
        {
            if (_gizmo == null) return;
            _crop.Text = _gizmo.Mode == GizmoMode.Crop ? UiText.T("layer.cropEnd") : UiText.T("layer.crop");
            _maskEdit.Text = _gizmo.Mode == GizmoMode.Mask ? UiText.T("common.maskEditEnd") : UiText.T("common.maskEdit");
        }

        // ---------------------------------------------------------------- Yerleşim

        private void LayoutSections()
        {
            int total = 0;
            foreach (Section s in _sections)
            {
                if (!s.Shown || !OnPage(s)) { s.Host.Visible = false; continue; }
                s.Host.Visible = true;
                int content = 0;
                foreach (Control c in s.Items) if (!_off.Contains(c)) content += c.Height;
                int h = (s.Card.Collapsed ? s.Card.HeaderHeight : s.Card.Padding.Vertical + content) + s.Host.Padding.Vertical;
                if (s.Host.Height != h) s.Host.Height = h;
                total += h;
                DockOrder.Keep(s.Card, s.Items);   // D9: ilk kez gösterilen gizli satır (ör. maske satırları) sırayı bozmasın
            }
            DockOrder.Keep(_scroll, _sections.ConvertAll(s => (Control)s.Host));   // aynı kusur kartlarda: ses klibinde UiText.T("common.speed") "Ses"in üstüne çıkıyordu
            if (_outer == null) { _scroll.AutoScrollMinSize = new Size(0, total); return; }
            EmbeddedHeight = total;
            var h2 = EmbeddedHeightChanged;
            if (h2 != null) h2(this, EventArgs.Empty);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && _id != null) LayoutSections();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tips.Dispose();
                _animEase.Dispose();   // G71: ekranda değil, kendimiz bırakırız
                if (_keyMenu != null) _keyMenu.Dispose();
            }
            base.Dispose(disposing);
        }

        // ---------------------------------------------------------------- Yardımcı kontroller

        /// <summary>Kaydırma alanı + sağda ◀ ◆ ▶ düğmeleri.</summary>
        internal sealed class KeyLine : Control, IThemeContainer
        {
            private readonly ScrubSlider _scrub;
            private readonly EditStripButton[] _buttons;
            private bool _showButtons = true, _keyed;

            /// <summary>G71: false iken düğmeler gizlenir ve kaydırma alanı satırın tamamını kaplar.</summary>
            public bool ShowButtons
            {
                get { return _showButtons; }
                set
                {
                    if (_showButtons == value) return;
                    _showButtons = value;
                    SyncButtons();
                }
            }

            /// <summary>G98: ‹ › yalnız bu ayarın anahtarı varken görünür (yokken gidecek yer yok): satır sadeleşir.</summary>
            public bool Keyed
            {
                get { return _keyed; }
                set { if (_keyed == value) return; _keyed = value; SyncButtons(); }
            }

            private bool Shown(EditStripButton b) { return _showButtons && (_keyed || b == _buttons[1]); }

            private void SyncButtons()
            {
                foreach (EditStripButton b in _buttons) b.Visible = Shown(b);
                PerformLayout();
                Invalidate();
            }

            /// <param name="buttons">◀, ◆, ▶ (bu sırayla).</param>
            public KeyLine(ScrubSlider scrub, params EditStripButton[] buttons)
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                _scrub = scrub;
                _buttons = buttons;
                Dock = DockStyle.Top;
                scrub.Stacked = true;
                Height = UiTheme.ScrubStackedHeight + UiTheme.Space2;
                AccessibleName = scrub.Label;
                foreach (EditStripButton b in buttons) { ScrubSide.Style(b); Controls.Add(b); }   // önce eklenen üstte: düğmeler kaydırıcının üst satırında durur
                Controls.Add(scrub);
                SyncButtons();
            }

            public void ApplyTheme() { Invalidate(); }

            private Control _sweep;

            /// <summary>G81: kaydırıcı ile ◀ ◆ ▶ arasına "Göster" (▷) düğmesi koyar.</summary>
            public void SetSweep(Control sweep)
            {
                _sweep = sweep;
                if (sweep != null) { Controls.Add(sweep); sweep.BringToFront(); }
                PerformLayout();
            }

            protected override void OnLayout(LayoutEventArgs levent)
            {
                base.OnLayout(levent);
                _scrub.SetBounds(0, 0, Width, UiTheme.ScrubStackedHeight);
                ScrubSide.Arrange(_scrub, _sweep, Shown(_buttons[1]) ? _buttons[1] : null, _buttons[0], _buttons[2], _keyed);
            }

            protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(RoundRect.ParentBack(this)); }
        }

        /// <summary>Düğmeleri soldan sağa dizen satır (eşit genişlik, tam satır).</summary>
        private sealed class FlowRow : Control, IThemeContainer
        {
            private readonly Control[] _items;

            public FlowRow(params Control[] items)
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                _items = items;
                Dock = DockStyle.Top;
                Height = UiTheme.ControlHeight + UiTheme.Space2;
                foreach (Control c in items) { c.Height = UiTheme.ControlHeight; Controls.Add(c); }
            }

            public void ApplyTheme() { Invalidate(); }

            protected override void OnLayout(LayoutEventArgs levent)
            {
                base.OnLayout(levent);
                int gap = UiTheme.Space2;
                int w = Math.Max(0, (Width - gap * (_items.Length - 1)) / _items.Length);
                for (int i = 0; i < _items.Length; i++) _items[i].SetBounds(i * (w + gap), 0, w, UiTheme.ControlHeight);
            }

            protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(RoundRect.ParentBack(this)); }
        }
    }

}
