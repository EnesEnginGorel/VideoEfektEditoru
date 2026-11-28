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
    /// Katman denetçisi (G57-B): klip / foto / yazı / kamera seçilince sağ panelde görünür. Bölümler (kart):
    /// Temel (konum, ölçek, dönme, opaklık, ayna, kırp, karışım modu, Sığdır / Doldur) · Hız ve ses · Maske · Animasyon (hazır giriş/çıkış, Ken Burns) · Kamera.
    /// İŞ MANTIĞI YOK: her değişiklik bir EditorSession komutu. Değer yazma kuralı Engine'deki PropertyEdit'tir (tuvaldeki sürüklemeyle AYNI):
    /// alanda anahtar varsa kafadaki anahtar güncellenir; yoksa ve yolda başka anahtar varsa kafaya yeni anahtar eklenir; hiç anahtar yoksa
    /// (Otomatik keyframe kapalıyken) düz değer değişir. Her sayı satırında ◀ ◆ ▶: önceki/sonraki anahtara git ve kafadaki anahtarı ekle/sil.
    /// Yazıda yalnız EKSİK bölümler görünür (TextInspector konum/ölçeği zaten gösterir): opaklık, karışım modu, Animasyon.
    /// G71: yalnız-ses klibinde iki kart (Ses: düzey ◆ + yumuşak giriş/çıkış · Hız); Kamera kartında sarsıntı satırları;
    /// Animasyon kartında eğri galerisi ve Ken Burns miktarı/yönü; ◆ düğmesine sağ tık = o alanın tüm anahtarlarını sil.
    /// </summary>
    public class LayerInspector : UserControl
    {
        private const int GlyphButtonWidth = 24;
        public const string RemoveBackgroundText = "Arka planı kaldır";
        public const string AdjustBackgroundText = "Arka plan kaldırıldı — ayarla";
        public const string NothingBelowText = "Altına video/foto koyun (Medya ekle) — saydam alan şu an siyah görünür.";
        public const string BackgroundHelpText = "Yeşil/mavi perde, siyah ya da beyaz zemini saydam yapar (renk anahtarı).";

        private static readonly string[] PresetLabels = { "Belir", "Kay ←", "Kay →", "Kay ↑", "Kay ↓", "Yakınlaş", "Uzaklaş", "Dön", "Zıpla" };
        private static readonly string[] PresetNames = { "fade", "slideLeft", "slideRight", "slideUp", "slideDown", "zoomIn", "zoomOut", "spin", "bounce" };
        // G71: animasyon eğrisi listesi listCurves kataloğunun kendisi (motor yeni eğri eklerse burada da çıkar)
        private static readonly string[] EaseNames = Easing.Names.ToArray();
        private const string DefaultAnimEase = "outCubic";
        private const double DefaultKenBurnsAmount = 1.15;   // motorun varsayılanı: bu değerde 'amount' gönderilmez (çıktı eskisiyle aynı)
        public const string ClearKeysText = "Bu alanın tüm anahtarlarını sil";

        private readonly Label _emptyLabel = new Label();
        private readonly Panel _content = new Panel();
        private readonly Label _title = new Label();
        private readonly Panel _scroll = new Panel();
        private readonly ToolTip _tips = new ToolTip();

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<Section> _sections = new List<Section>();
        private readonly HashSet<Control> _off = new HashSet<Control>();   // kendi görünürlük bayrağımız (Control.Visible üst gizliyken false döner)
        private readonly Dictionary<Control, int> _fullHeights = new Dictionary<Control, int>();   // G71: gizlenen satırların asıl yüksekliği
        private Section _basic, _speed, _mask, _anim, _cameraSection, _textBasic, _modulation, _background;
        private readonly ModulationSection _modSection = new ModulationSection();   // G60: ölçek/döndürme/opaklık/konum için "Bağla ▾"

        private readonly RoundComboBox _blend = new RoundComboBox();
        private readonly ToggleSwitch _flipH = new ToggleSwitch { Text = "" };
        private readonly ToggleSwitch _flipV = new ToggleSwitch { Text = "" };
        private readonly RoundButton _fit = new RoundButton { Text = "Sığdır", Kind = ButtonKind.Secondary };
        private readonly RoundButton _fill = new RoundButton { Text = "Doldur", Kind = ButtonKind.Secondary };
        private readonly RoundButton _crop = new RoundButton { Text = "Kırp (C)", Kind = ButtonKind.Secondary };
        private readonly ScrubSlider _fadeIn = new ScrubSlider();
        private readonly ScrubSlider _fadeOut = new ScrubSlider();
        // G68 klip zamanı: hız rampası, ters oynatma, kare dondurma ("Hız ve ses" kartında)
        public const string RampButtonText = "Hız rampası ▾";
        public const string RampRemoveText = "Rampayı kaldır";
        public const string FreezeButtonText = "Kareyi dondur";
        private readonly RoundButton _ramp = new RoundButton { Text = RampButtonText, Kind = ButtonKind.Secondary };
        private readonly RoundButton _rampRemove = new RoundButton { Text = RampRemoveText, Kind = ButtonKind.Secondary };
        private readonly Label _rampInfo = new Label();
        private readonly ToggleSwitch _reverse = new ToggleSwitch { Text = "" };
        private readonly NumberBox _freezeMs = new NumberBox();
        private readonly RoundButton _freeze = new RoundButton { Text = FreezeButtonText, Kind = ButtonKind.Secondary };
        public static readonly string[] RampRangeLabels = { "Tüm klip", "Kafadan sonrası", "Kafaya kadar" };
        private readonly RoundComboBox _rampRange = new RoundComboBox();
        private readonly ToggleSwitch _rampRipple = new ToggleSwitch { Text = "", Checked = true };
        private readonly RoundComboBox _maskShape = new RoundComboBox();
        private readonly ToggleSwitch _maskInvert = new ToggleSwitch { Text = "" };
        private readonly RoundButton _maskEdit = new RoundButton { Text = "Maskeyi tuvalde düzenle", Kind = ButtonKind.Secondary };
        private readonly RoundComboBox _inPreset = new RoundComboBox();
        private readonly RoundComboBox _outPreset = new RoundComboBox();
        private readonly RoundButton _inApply = new RoundButton { Text = "Girişe uygula", Kind = ButtonKind.Secondary };
        private readonly RoundButton _outApply = new RoundButton { Text = "Çıkışa uygula", Kind = ButtonKind.Secondary };
        private readonly ScrubSlider _animMs = new ScrubSlider();
        private readonly RoundComboBox _animEase = new RoundComboBox();
        private readonly RoundButton _kenBurns = new RoundButton { Text = "Ken Burns uygula", Kind = ButtonKind.Secondary };
        private readonly CurveButton _animCurve = new CurveButton { Curve = DefaultAnimEase, Caption = "Animasyon eğrisi" };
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
        private readonly RoundButton _cameraReset = new RoundButton { Text = "Kamerayı sıfırla", Kind = ButtonKind.Secondary };
        // G63: arka plan kaldırma (renk anahtarı). Düğme olayı EditorForm'a gider (tahmin arka planda, komut orada); burada iş mantığı yok.
        private readonly RoundButton _removeBg = new RoundButton { Text = RemoveBackgroundText, Kind = ButtonKind.Secondary };
        private readonly Label _bgInfo = new Label();
        private string _bgNote;   // EditorForm'un koyduğu geçici not (ör. "Kenarda baskın zemin rengi yok")
        // G59: üretici klip kartı: tür seçimi + "Üretici ayarları →" (parametreler ItemInspector'da açılır; olayı EditorForm karşılar)
        public const string GeneratorSettingsText = "Üretici ayarları →";
        private Section _generator;
        private readonly RoundComboBox _generatorBox = new RoundComboBox();
        private readonly RoundButton _generatorSettings = new RoundButton { Text = GeneratorSettingsText, Kind = ButtonKind.Secondary };
        private readonly List<string> _generatorCodes = new List<string>();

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
            UiTheme.Apply(this);
            HoverWheel.Register(this);
            Padding = new Padding(UiTheme.Space1);

            _emptyLabel.Text = "Bir klip, foto ya da yazı seçin";
            _emptyLabel.Dock = DockStyle.Fill;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.Padding = new Padding(UiTheme.Space2);

            _title.Dock = DockStyle.Top;
            _title.Height = UiTheme.ControlHeight;
            _title.Font = UiTheme.HeaderFont;
            _title.ForeColor = UiTheme.Text;
            _title.TextAlign = ContentAlignment.MiddleLeft;

            _scroll.Dock = DockStyle.Fill;
            _scroll.AutoScroll = true;
            _content.Dock = DockStyle.Fill;
            _content.Controls.Add(_scroll);
            _content.Controls.Add(_title);
            Controls.Add(_content);
            Controls.Add(_emptyLabel);

            BuildGenerator();    // G59: üretici klipte "Üretici" kartı en üstte
            BuildBackground();   // G63: "Arka plan" kartı en üstte (düğme kaydırmadan görünsün)
            BuildBasic();
            BuildSpeed();
            BuildAudio();        // G71: yalnız-ses klibi
            BuildMask();
            BuildTextBasic();
            BuildAnimation();
            BuildCamera();
            BuildModulation();
            // Dock = Top: SON eklenen en üstte → görsel sıranın tersiyle
            for (int i = _sections.Count - 1; i >= 0; i--) _scroll.Controls.Add(_sections[i].Host);
            foreach (Section s in _sections) { Section sec = s; sec.Card.CollapsedChanged += (a, b) => LayoutSections(); }

            WireEvents();
            ShowEmpty();
        }

        // ---------------------------------------------------------------- Dış yüz

        public string ItemId { get { return _id; } }
        public string TitleText { get { return _title.Text; } }
        public bool IsTextMode { get { return _kind == Kind.Text; } }
        public bool IsCameraMode { get { return _kind == Kind.Camera; } }
        public string EmptyText { get { return _emptyLabel.Visible ? _emptyLabel.Text : null; } }
        public Panel ScrollHost { get { return _scroll; } }
        public RoundComboBox BlendBox { get { return _blend; } }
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
        /// <summary>G71: ses klibi kartındaki "Yumuşak giriş (ms)".</summary>
        public ScrubSlider AudioFadeInBox { get { return _audioFadeIn; } }
        /// <summary>G71: ses klibi kartındaki "Yumuşak çıkış (ms)".</summary>
        public ScrubSlider AudioFadeOutBox { get { return _audioFadeOut; } }
        /// <summary>G71: kamera sarsıntı tohumu kutusu.</summary>
        public NumberBox ShakeSeedBox { get { return _shakeSeed; } }
        /// <summary>G71: açık ◆ sağ tık menüsü (kapalıysa null).</summary>
        public ContextMenuStrip OpenKeyMenu { get; private set; }
        /// <summary>G71: yalnız-ses klibi mi gösteriliyor.</summary>
        public bool IsAudioMode { get { return _kind == Kind.Audio; } }
        /// <summary>G63: "Arka planı kaldır" düğmesi (klibe colorkey zaten eklenmişse "Arka plan kaldırıldı — ayarla").</summary>
        public RoundButton RemoveBackgroundButton { get { return _removeBg; } }
        /// <summary>G63: "Arka plan" kartındaki bilgi/uyarı satırı (görünmüyorsa null).</summary>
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
        /// <summary>G59: "Üretici" kartı görünür mü (seçili klip üretici klibi).</summary>
        public bool GeneratorSectionShown { get { return _generator != null && _generator.Shown; } }
        /// <summary>G59: "Üretici ayarları →" basıldı (üretici öğesinin kimliği). EditorForm parametreleri ItemInspector'da açar.</summary>
        public event Action<string> GeneratorSettingsRequested;

        /// <summary>Bölümlerin başlıkları (görünenler, görsel sırayla).</summary>
        public IList<string> VisibleSectionTitles
        {
            get { return _sections.Where(s => s.Shown && s != _modulation && s != _background).Select(s => s.Card.HeaderText).ToList(); }   // G63 "Arka plan" ve Modülasyon kartı eski bölüm listesini bozmaz: ayrı erişimci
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
            if (id != _id) _bgNote = null;   // G63: başka klibe geçince eski klibin uyarı notu kalkar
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
        }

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

        private Row AddRow(Section s, string path, string label, string description, double scale, double min, double max, double step, int decimals, string unit, double def)
        {
            var scrub = new ScrubSlider
            {
                Label = label, Description = description, Minimum = min, Maximum = max, Step = step, Decimals = decimals, Unit = unit, DefaultValue = def
            };
            var row = new Row { Path = path, Scale = scale, Scrub = scrub, Section = s };
            row.Prev = new EditStripButton { Glyph = "◀", GlyphIsText = true, AccessibleName = label + ": önceki anahtar" };
            row.Key = new EditStripButton { Glyph = "◇", GlyphIsText = true, AccessibleName = label + ": anahtar ekle / sil" };
            row.Next = new EditStripButton { Glyph = "▶", GlyphIsText = true, AccessibleName = label + ": sonraki anahtar" };
            _tips.SetToolTip(row.Prev, "Önceki anahtara git");
            _tips.SetToolTip(row.Key, "Oynatma çizgisinde anahtar ekle / sil (dolu ◆ = burada anahtar var, ◈ = başka yerde var)");
            _tips.SetToolTip(row.Next, "Sonraki anahtara git");
            row.Line = new KeyLine(scrub, row.Prev, row.Key, row.Next);
            _rows.Add(row);
            s.Items.Add(row.Line);
            return row;
        }

        private ParamRow AddLabeled(Section s, string label, string hint, Control editor, int editorWidth)
        {
            var r = new ParamRow(label, hint, editor, editorWidth, null);
            s.Items.Add(r);
            return r;
        }

        /// <summary>G59: üretici klip için "Üretici" kartı: tür seçimi + yazılı "Üretici ayarları →" düğmesi.</summary>
        private void BuildGenerator()
        {
            _generator = NewSection("Üretici");
            _generatorBox.AccessibleName = "Üretici türü";
            AddLabeled(_generator, "Tür", "Katmanı hangi formülün çizeceği. Aynı adlı ayarlar korunur, uymayanlar varsayılana döner.", _generatorBox, 0);
            _tips.SetToolTip(_generatorSettings, "Üreticinin renk, ölçek, hız gibi ayarları sağda açılır; \"← Klip ayarlarına dön\" ile buraya dönersiniz.");
            _generator.Items.Add(new FlowRow(_generatorSettings));
            Seal(_generator);
        }

        /// <summary>G63: klip/foto için "Arka plan" kartı: yazılı düğme + bilgi satırı.</summary>
        private void BuildBackground()
        {
            _background = NewSection("Arka plan");
            _bgInfo.Dock = DockStyle.Top;
            _bgInfo.Height = UiTheme.ControlHeight * 2;
            _bgInfo.ForeColor = UiTheme.MutedText;
            _bgInfo.Padding = new Padding(0, UiTheme.Space1, 0, 0);
            _bgInfo.Text = BackgroundHelpText;
            _tips.SetToolTip(_removeBg, "Zemin rengini otomatik bulup klibe Renk Anahtarı efekti ekler (tek Geri Al adımı). Sonra Damlalık ve Tolerans ile ayarlayın.");
            _background.Items.Add(new FlowRow(_removeBg));
            _background.Items.Add(_bgInfo);
            Seal(_background);
        }

        private void BuildBasic()
        {
            _basic = NewSection("Temel");
            AddRow(_basic, "transform.x", "Konum X", "Klibin merkezinin yatay yeri (tuvale oranla, %).", 100, -200, 300, 1, 1, "%", 50);
            AddRow(_basic, "transform.y", "Konum Y", "Klibin merkezinin dikey yeri (tuvale oranla, %).", 100, -200, 300, 1, 1, "%", 50);
            AddRow(_basic, "transform.scale", "Ölçek", "100 % = tuvale sığacak boy.", 100, 1, 2000, 1, 0, "%", 100);
            AddRow(_basic, "transform.rotationDeg", "Dönme", "Saat yönünde derece.", 1, -3600, 3600, 1, 1, "°", 0);
            AddRow(_basic, "transform.opacity", "Opaklık", "100 % = tam görünür.", 100, 0, 100, 1, 0, "%", 100);
            _flipH.AccessibleName = "Yatay ayna";
            _flipV.AccessibleName = "Dikey ayna";
            AddLabeled(_basic, "Ayna (yatay)", "Soldan sağa çevirir.", _flipH, 0);
            AddLabeled(_basic, "Ayna (dikey)", "Yukarıdan aşağıya çevirir.", _flipV, 0);
            _blend.AccessibleName = "Karışım modu";
            foreach (string n in BlendModes.Names) _blend.Items.Add(BlendModes.Label(n));
            AddLabeled(_basic, "Karışım modu", "Klibin altındaki görüntüyle nasıl birleşeceği: Normal örter; Ekran/Topla aydınlatır; Çarp karartır; Bindir/Yumuşak ışık kontrastı artırır.", _blend, 0);
            // Sığdır / Doldur yan yana
            var fitRow = new FlowRow(_fit, _fill);
            _tips.SetToolTip(_fit, "Tuvale sığdır: tüm klip görünür, kenarlarda boşluk kalabilir (ölçek %100, ortalı)");
            _tips.SetToolTip(_fill, "Tuvali doldur: tuval tamamen kaplanır, taşan kısım kesilir (ortalı)");
            _basic.Items.Add(fitRow);
            AddRow(_basic, "transform.crop.l", "Kırp — sol", "Soldan kesilen oran (%).", 100, 0, 95, 1, 0, "%", 0);
            AddRow(_basic, "transform.crop.t", "Kırp — üst", "Üstten kesilen oran (%).", 100, 0, 95, 1, 0, "%", 0);
            AddRow(_basic, "transform.crop.r", "Kırp — sağ", "Sağdan kesilen oran (%).", 100, 0, 95, 1, 0, "%", 0);
            AddRow(_basic, "transform.crop.b", "Kırp — alt", "Alttan kesilen oran (%).", 100, 0, 95, 1, 0, "%", 0);
            _tips.SetToolTip(_crop, "Kırp kipi: önizlemede kenar tutamaklarını sürükleyin (kısayol C). Tekrar basınca kapanır.");
            _basic.Items.Add(new FlowRow(_crop));
            Seal(_basic);
        }

        private void BuildSpeed()
        {
            _speed = NewSection("Hız ve ses");
            AddRow(_speed, "speed", "Hız", "1 = normal, 2 = iki kat hızlı (0,1–10).", 1, 0.1, 10, 0.1, 2, "×", 1);
            BuildClipTime();   // G68
            AddRow(_speed, "volume", "Ses", "100 % = orijinal ses; 0 = sessiz.", 100, 0, 400, 5, 0, "%", 100);
            _fadeIn.Label = "Ses giriş sönmesi"; _fadeIn.Description = "Sesin sıfırdan yükselme süresi (ms)."; _fadeIn.Minimum = 0; _fadeIn.Maximum = 60000; _fadeIn.SoftMaximum = 5000; _fadeIn.IsInteger = true; _fadeIn.Step = 50; _fadeIn.Unit = "ms";
            _fadeOut.Label = "Ses çıkış sönmesi"; _fadeOut.Description = "Sesin sıfıra inme süresi (ms)."; _fadeOut.Minimum = 0; _fadeOut.Maximum = 60000; _fadeOut.SoftMaximum = 5000; _fadeOut.IsInteger = true; _fadeOut.Step = 50; _fadeOut.Unit = "ms";
            _speed.Items.Add(new ParamPanel.ScrubLine(_fadeIn, null));
            _speed.Items.Add(new ParamPanel.ScrubLine(_fadeOut, null));
            Seal(_speed);
        }

        /// <summary>
        /// G71: yalnız-ses klibi (müzik, konuşma): "Ses" kartı (düzey ◆, yumuşak giriş/çıkış) ve "Hız" kartı. Dönüşüm, maske, animasyon yoktur.
        /// Hız satırında ◀ ◆ ▶ yalnız klipte hız anahtarı varsa görünür: motor hızı değişen klipte sesi çalmaz, tek tıkla müzik susmasın.
        /// </summary>
        private void BuildAudio()
        {
            _audioSound = NewSection("Ses");
            AddRow(_audioSound, "volume", "Düzey", "100 % = orijinal ses; 0 = sessiz. ◆ ile iki ana farklı düzey koyarsanız ses aradaki sürede yavaşça değişir.", 100, 0, 400, 5, 0, "%", 100);
            SoundFade(_audioFadeIn, "Yumuşak giriş (ms)", "Sesin başta sıfırdan yükselme süresi.");
            SoundFade(_audioFadeOut, "Yumuşak çıkış (ms)", "Sesin sonda sıfıra inme süresi.");
            _audioSound.Items.Add(new ParamPanel.ScrubLine(_audioFadeIn, null));
            _audioSound.Items.Add(new ParamPanel.ScrubLine(_audioFadeOut, null));
            Seal(_audioSound);

            _audioSpeed = NewSection("Hız");
            AddRow(_audioSpeed, "speed", "Hız", "1 = normal, 2 = iki kat hızlı (0,1–10). Klibin süresi hıza göre uzar ya da kısalır.", 1, 0.1, 10, 0.1, 2, "×", 1);
            Seal(_audioSpeed);
        }

        private static void SoundFade(ScrubSlider s, string label, string description)
        {
            s.Label = label; s.Description = description; s.Minimum = 0; s.Maximum = 60000; s.SoftMaximum = 5000; s.IsInteger = true; s.Step = 50;
        }

        /// <summary>G68: hız rampası (hazır "yavaşla–hızlan" eğrileri), ters oynatma ve kare dondurma satırları.</summary>
        private void BuildClipTime()
        {
            _tips.SetToolTip(_ramp, "Hazır hız eğrisi seçin (AMV'nin yavaşla–hızlan hareketi). Klibin süresi yeniden hesaplanır, sağındaki klipler kayar. Tek Geri Al adımı.");
            _tips.SetToolTip(_rampRemove, "Hız anahtarlarını siler, klip normal hıza (1×) döner.");
            _speed.Items.Add(new FlowRow(_ramp, _rampRemove));
            _rampInfo.Dock = DockStyle.Top;
            _rampInfo.Height = UiTheme.ControlHeight;
            _rampInfo.ForeColor = UiTheme.MutedText;
            _rampInfo.AutoEllipsis = true;
            _speed.Items.Add(_rampInfo);
            foreach (string label in RampRangeLabels) _rampRange.Items.Add(label);
            _rampRange.SelectedIndex = 0;
            _rampRange.AccessibleName = "Rampa aralığı";
            AddLabeled(_speed, "Rampa aralığı", "Rampanın klibin neresine uygulanacağı. Aralık seçilirse dışı sabit hızda kalır; sınır oynatma çizgisidir.", _rampRange, 0);
            _rampRipple.AccessibleName = "Sağdakiler kaysın";
            AddLabeled(_speed, "Sağdakiler kaysın", "Açık: klibin süresi değişince aynı izde sağdaki her şey o kadar kayar. Kapalı: yerinde kalır (üst üste binecekse işlem yapılmaz).", _rampRipple, 0);
            _reverse.AccessibleName = "Ters oynat";
            AddLabeled(_speed, "Ters oynat", "Klip sondan başa oynar (ses de ters). İlk seferde ters bir kopya arka planda hazırlanır.", _reverse, 0);
            _freezeMs.Minimum = 100;
            _freezeMs.Maximum = 10000;
            _freezeMs.Increment = 100;
            _freezeMs.Unit = "ms";
            _freezeMs.Value = 1000;
            _freezeMs.AccessibleName = "Dondurma süresi";
            AddLabeled(_speed, "Dondurma süresi", "Donmuş karenin ekranda kalacağı süre.", _freezeMs, UiTheme.ButtonWidth + UiTheme.Space5);
            _tips.SetToolTip(_freeze, "Oynatma çizgisindeki kareyi dondurur: klip orada bölünür, araya donmuş parça girer, sağdakiler kayar. Tek Geri Al adımı.");
            _speed.Items.Add(new FlowRow(_freeze));
        }

        /// <summary>G68: "Hız rampası ▾" düğmesi.</summary>
        public RoundButton RampButton { get { return _ramp; } }
        /// <summary>G68: "Rampayı kaldır" düğmesi (hız anahtarı yoksa pasif).</summary>
        public RoundButton RampRemoveButton { get { return _rampRemove; } }
        /// <summary>G68: rampa durum satırının metni.</summary>
        public string RampInfoText { get { return _rampInfo.Text; } }
        /// <summary>G68: "Ters oynat" anahtarı.</summary>
        public ToggleSwitch ReverseSwitch { get { return _reverse; } }
        /// <summary>G68: dondurma süresi kutusu (ms).</summary>
        public NumberBox FreezeMsBox { get { return _freezeMs; } }
        /// <summary>G68: "Kareyi dondur" düğmesi.</summary>
        public RoundButton FreezeButton { get { return _freeze; } }
        /// <summary>G68: "Rampa aralığı" kutusu (Tüm klip · Kafadan sonrası · Kafaya kadar).</summary>
        public RoundComboBox RampRangeBox { get { return _rampRange; } }
        /// <summary>G68: "Sağdakiler kaysın" anahtarı (varsayılan açık).</summary>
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
                var item = new ToolStripMenuItem(ramp.Name + "   (" + ramp.Summary + ")") { Image = RampImage(ramp, menu.ImageScalingSize) };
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

        /// <summary>G68: rampayı "Rampa aralığı" seçimine göre seçili klibe uygular ("none" = kaldır).</summary>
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
                    _report("\"" + RampRangeLabels[_rampRange.SelectedIndex] + "\" için oynatma çizgisini klibin içine getirin (" + Seconds(clip.StartMs) + "–" + Seconds(end) + " sn; şu an " + Seconds(at) + " sn).", true);
                    return;
                }
                args[_rampRange.SelectedIndex == 1 ? "fromMs" : "toMs"] = at;
                where = " " + RampRangeLabels[_rampRange.SelectedIndex].ToLower(CultureInfo.GetCultureInfo("tr-TR")) + " (" + Seconds(at) + " sn)";
            }
            RunClipTime("applySpeedRamp", args,
                ramp == null ? "Hız rampası kaldırıldı (1×)." : "Hız rampası uygulandı: " + ramp.Name + " (" + ramp.Summary + ")" + where + ".");
        }

        private void SendReverse()
        {
            RunClipTime("setClip", new JObject { ["id"] = _id, ["reverse"] = _reverse.Checked }, _reverse.Checked ? "Klip ters oynuyor." : "Klip düz oynuyor.");
        }

        private void SendFreeze()
        {
            ClipItem clip = _id != null ? _session.Document.FindClip(_id) : null;
            if (clip == null) return;
            long at = _playhead(), end = MyProject.Engine.Timeline.ClipEndMs(clip);
            if (at <= clip.StartMs || at >= end)
            {
                _report("Kareyi dondurmak için oynatma çizgisini klibin içine getirin (" + Seconds(clip.StartMs) + "–" + Seconds(end) + " sn; şu an " + Seconds(at) + " sn).", true);
                return;
            }
            long duration = (long)_freezeMs.Value;
            RunClipTime("freezeFrame", new JObject { ["id"] = _id, ["atMs"] = at, ["durationMs"] = duration },
                Seconds(at) + " sn'deki kare " + Seconds(duration) + " sn donduruldu (sağdaki klipler kaydı).");
        }

        private static string Seconds(long ms)
        {
            return (ms / 1000.0).ToString("0.0##", CultureInfo.InvariantCulture).Replace('.', ',');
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
            _report(r.Warnings.Count > 0 ? okText + " " + r.Warnings[r.Warnings.Count - 1] : okText, false);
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
                ? "Hız değişiyor: " + keys.Min(k => k.V).ToString("0.##", CultureInfo.GetCultureInfo("tr-TR")) + "× – " + keys.Max(k => k.V).ToString("0.##", CultureInfo.GetCultureInfo("tr-TR")) + "× (rampada ses çalınmaz)"
                : "Sabit hız (rampa yok).";
        }

        private void BuildMask()
        {
            _mask = NewSection("Maske");
            _maskShape.AccessibleName = "Maske şekli";
            _maskShape.Items.Add("Yok");
            _maskShape.Items.Add("Dikdörtgen");
            _maskShape.Items.Add("Elips");
            AddLabeled(_mask, "Şekil", "Klibi yalnız bu bölgede göstermek için maske.", _maskShape, 0);
            AddRow(_mask, "mask.x", "Maske X", "Maske merkezinin yatay yeri (klibin kutusuna oranla, %).", 100, -200, 300, 1, 1, "%", 50);
            AddRow(_mask, "mask.y", "Maske Y", "Maske merkezinin dikey yeri (%).", 100, -200, 300, 1, 1, "%", 50);
            AddRow(_mask, "mask.w", "Maske genişlik", "Maske genişliği (%).", 100, 0, 400, 1, 0, "%", 100);
            AddRow(_mask, "mask.h", "Maske yükseklik", "Maske yüksekliği (%).", 100, 0, 400, 1, 0, "%", 100);
            AddRow(_mask, "mask.feather", "Yumuşaklık", "Kenarın yumuşaklığı (kutu yüksekliğine oranla, %; en çok 50).", 100, 0, 50, 1, 0, "%", 0);
            _maskInvert.AccessibleName = "Maskeyi ters çevir";
            AddLabeled(_mask, "Ters", "Açık: klip maskenin DIŞINDA görünür.", _maskInvert, 0);
            _tips.SetToolTip(_maskEdit, "Önizlemede maske çerçevesini taşıyın / boyutlandırın, dış topuzla yumuşaklığı ayarlayın. Tekrar basınca kapanır.");
            _mask.Items.Add(new FlowRow(_maskEdit));
            Seal(_mask);
        }

        private void BuildAnimation()
        {
            _anim = NewSection("Animasyon");
            foreach (string l in PresetLabels) { _inPreset.Items.Add(l); _outPreset.Items.Add(l); }
            _inPreset.SelectedIndex = 0;
            _outPreset.SelectedIndex = 0;
            _inPreset.AccessibleName = "Giriş animasyonu";
            _outPreset.AccessibleName = "Çıkış animasyonu";
            _animMs.Label = "Süre"; _animMs.Description = "Giriş / çıkış animasyonunun süresi (ms)."; _animMs.Minimum = 50; _animMs.Maximum = 10000; _animMs.SoftMaximum = 3000;
            _animMs.IsInteger = true; _animMs.Step = 50; _animMs.Unit = "ms"; _animMs.DefaultValue = 500; _animMs.Value = 500;
            // G71: seçenekler eğri kataloğunun tamamı; ekranda galeri düğmesi durur, liste (AnimEaseBox) onunla eş tutulan veri yüzüdür
            foreach (string n in EaseNames) _animEase.Items.Add(n);
            _animEase.SelectedIndex = Math.Max(0, Array.IndexOf(EaseNames, DefaultAnimEase));
            _animEase.AccessibleName = "Animasyon eğrisi listesi";
            AddLabeled(_anim, "Giriş", "Klibin başında oynar.", _inPreset, 0);
            _anim.Items.Add(new FlowRow(_inApply));
            AddLabeled(_anim, "Çıkış", "Klibin sonuna doğru oynar.", _outPreset, 0);
            _anim.Items.Add(new FlowRow(_outApply));
            _anim.Items.Add(new ParamPanel.ScrubLine(_animMs, null));
            AddLabeled(_anim, "Eğri", "Hareketin hızlanma biçimi. Tıklayınca bütün eğriler resimleriyle açılır.", _animCurve, 0);
            _kenAmount.Label = "Miktar"; _kenAmount.Description = "Ken Burns: ne kadar yakınlaşılacağı (1 = hiç, 1,15 = hafif, 2 = iki kat).";
            _kenAmount.Minimum = 1.0; _kenAmount.Maximum = 2.0; _kenAmount.Step = 0.05; _kenAmount.Decimals = 2; _kenAmount.Unit = "×";
            _kenAmount.DefaultValue = DefaultKenBurnsAmount; _kenAmount.Value = DefaultKenBurnsAmount;
            _kenAmountLine = new ParamPanel.ScrubLine(_kenAmount, null);
            _anim.Items.Add(_kenAmountLine);
            _kenDirection.Items.Add("İçe");
            _kenDirection.Items.Add("Dışa");
            _kenDirection.SelectedIndex = 0;
            _kenDirection.AccessibleName = "Ken Burns yönü";
            _kenDirectionLine = AddLabeled(_anim, "Yön", "İçe: giderek yakınlaşır. Dışa: yakından başlar, uzaklaşır.", _kenDirection, 0);
            _tips.SetToolTip(_kenBurns, "Tüm klip boyunca yavaşça yakınlaşır (ya da uzaklaşır) ve hafifçe kayar (foto için). Sıradan keyframe üretir; sonra elle düzenlenebilir.");
            _anim.Items.Add(new FlowRow(_kenBurns));
            Seal(_anim);
        }

        private void BuildCamera()
        {
            _cameraSection = NewSection("Kamera");
            AddRow(_cameraSection, "x", "Kamera X", "Bakılan noktanın yatay yeri (tuvale oranla, %).", 100, -200, 300, 1, 1, "%", 50);
            AddRow(_cameraSection, "y", "Kamera Y", "Bakılan noktanın dikey yeri (%).", 100, -200, 300, 1, 1, "%", 50);
            AddRow(_cameraSection, "zoom", "Yakınlaştırma", "100 % = olduğu gibi.", 100, 10, 2000, 5, 0, "%", 100);
            AddRow(_cameraSection, "rotationDeg", "Kamera dönmesi", "Saat yönünde derece.", 1, -3600, 3600, 1, 1, "°", 0);
            // G71: sarsıntı (deprem/darbe titremesi). Genlik 0 iken görüntü hiç sarsılmaz.
            AddRow(_cameraSection, "shake.amp", "Sarsıntı genliği", "Görüntünün ne kadar uzağa titreyeceği (tuvalin kısa kenarına oran, %). 0 = sarsıntı yok. Kenar açılmasın diye görüntü hafifçe yakınlaşır.",
                100, 0, 100, 0.5, 1, "%", 0).Scrub.SoftMaximum = 20;
            AddRow(_cameraSection, "shake.freq", "Sarsıntı sıklığı (Hz)", "Saniyede kaç kez yön değiştireceği: düşük = yalpalama, yüksek = titreme (0–60).",
                1, 0, 60, 0.5, 1, "Hz", 8).Scrub.SoftMaximum = 30;
            _shakeSeed.Minimum = 0; _shakeSeed.Maximum = 16777215; _shakeSeed.Increment = 1; _shakeSeed.AccessibleName = "Sarsıntı tohumu";
            AddLabeled(_cameraSection, "Sarsıntı tohumu", "Titremenin deseni: aynı tohum hep aynı hareketi verir, başka sayı başka hareket.", _shakeSeed, UiTheme.ButtonWidth + UiTheme.Space5);
            _cameraSection.Items.Add(new FlowRow(_cameraReset));
            Seal(_cameraSection);
        }

        private void BuildModulation()
        {
            _modulation = NewSection("Modülasyon (müziğe bağla)");
            _modulation.Items.Add(_modSection);
            Seal(_modulation);
            _modSection.ContentHeightChanged += (s, e) => LayoutSections();
        }

        /// <summary>G60 "Modülasyon" bölümü (test/tanı).</summary>
        public ModulationSection Modulation { get { return _modSection; } }

        /// <summary>Yazıda yalnız eksik olanlar: opaklık + karışım modu (konum/ölçek/dönme TextInspector'da). Aynı satırlar ayrı bir bölümde.</summary>
        private void BuildTextBasic()
        {
            _textBasic = NewSection("Karışım ve saydamlık");
            // Yazıda opaklık için ikinci bir satır; "transform.opacity" yolunu temel bölümdeki satır da kullanır — burada AYRI satır, aynı yol
            Row r = AddRow(_textBasic, "transform.opacity", "Opaklık", "100 % = tam görünür.", 100, 0, 100, 1, 0, "%", 100);
            r.Section = _textBasic;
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
            _blend.SelectedIndexChanged += (s, e) => { if (!_loading && _blend.SelectedIndex >= 0) SendBlend(BlendModes.Names[_blend.SelectedIndex]); };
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
            double v = row.Scrub.Value / row.Scale;
            bool autoKey = _gizmo != null && _gizmo.AutoKeyframe;
            JArray cmds = PropertyEdit.Build(_session.Document, _effects, _id, row.Path, v, _playhead(), autoKey);
            // G71: sarsıntının düz (anahtarsız) değeri setCamera'da iç içe "shake" nesnesidir (PropertyEdit yalnız x/y/zoom/dönme için düz yazar)
            if (row.Path.StartsWith("shake.", StringComparison.Ordinal) && !autoKey && !PropertyEdit.HasKeys(_session.Document, _id, row.Path))
                cmds = new JArray { Command("setCamera", new JObject { ["shake"] = new JObject { [row.Path.Substring("shake.".Length)] = v } }) };
            RunGesture(cmds);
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
            _report(r.Warnings.Count > 0 ? r.Warnings[0] : "Üretici türü: " + _generatorBox.Items[i] + ".", false);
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
                    foreach (string code in codes) _generatorBox.Items.Add(GeneratorLibrary.Resolve(_effects, code).Meta.Name);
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
            if (o == null || !o.Animations.TryGetValue(row.Path, out keys) || keys.Count == 0) { _report("Bu alanda keyframe yok: ◆ ile ekleyin.", false); return; }
            long local = LocalMs();
            Keyframe target = next ? keys.FirstOrDefault(k => k.TMs > local) : keys.LastOrDefault(k => k.TMs < local);
            if (target == null) { _report(next ? "Sonraki keyframe yok." : "Önceki keyframe yok.", false); return; }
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
            _content.Visible = false;
            _emptyLabel.Visible = true;
        }

        private void LoadFromDocument(bool selectionChanged)
        {
            if (_session == null) return;
            ProjectDocument doc = _session.Document;
            Kind kind = Kind.None;
            string title = "";
            if (_id == CameraData.Id) { kind = Kind.Camera; title = "Kamera"; }
            else if (_id != null)
            {
                ClipItem clip = doc.FindClip(_id);
                TextItem text = clip == null ? doc.FindText(_id) : null;
                if (clip != null && clip.Generator != null)
                {
                    kind = Kind.Generator;   // G59: medya, hız ve ses alanları yok
                    EffectDescriptor d = GeneratorLibrary.Resolve(_effects, clip.Generator.Effect);
                    title = _id + " · Üretici · " + (d != null ? d.Meta.Name : clip.Generator.Effect);
                    LoadGeneratorBox(clip);
                }
                else if (clip != null && clip.Transform != null)
                {
                    MediaRef media = doc.FindMedia(clip.Media);
                    kind = clip.IsImage ? Kind.Image : Kind.Clip;
                    string what = clip.FreezeAtMs.HasValue ? "Donmuş kare" : clip.IsImage ? "Foto" : clip.Reverse ? "Klip (ters)" : "Klip";   // G68
                    title = _id + " · " + what + (media != null ? " · " + System.IO.Path.GetFileName(media.Path) : "");
                }
                else if (clip != null)
                {
                    MediaRef media = doc.FindMedia(clip.Media);
                    kind = Kind.Audio;   // G71: dönüşümü olmayan klip = yalnız ses
                    title = _id + " · Ses klibi" + (clip.Reverse ? " (ters)" : "") + (media != null ? " · " + System.IO.Path.GetFileName(media.Path) : "");
                }
                else if (text != null) { kind = Kind.Text; title = _id + " · Yazı: katman ayarları"; }
            }
            if (kind == Kind.None) { ShowEmpty(); return; }

            _kind = kind;
            _emptyLabel.Visible = false;
            _content.Visible = true;
            _title.Text = title;
            if (selectionChanged) _scroll.AutoScrollPosition = new Point(0, 0);

            // hangi bölümler görünür
            bool clipLike = kind == Kind.Clip || kind == Kind.Image || kind == Kind.Generator;
            _generator.Shown = kind == Kind.Generator;
            _background.Shown = clipLike && kind != Kind.Generator;   // üreticide arka plan kaldırma yok
            _basic.Shown = clipLike;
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
            foreach (Section s in _sections) s.Host.Visible = s.Shown;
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
                _blend.SelectedIndex = bi < 0 ? 0 : bi;
                if (clip != null && clip.Transform != null)
                {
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
        /// G63: "Arka plan" kartının metinleri belgeden: klipte colorkey varsa düğme "Arka plan kaldırıldı — ayarla"; efektin aktif olduğu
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
            else text = key != null ? "Zemin saydam. Damlalık, Tolerans ve Kenar yumuşaklığı renk anahtarının ayarlarındadır." : BackgroundHelpText;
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
                r.Prev.Enabled = any && keys.Any(k => k.TMs < local);
                r.Next.Enabled = any && keys.Any(k => k.TMs > local);
            }
        }

        private void SyncModeButtons()
        {
            if (_gizmo == null) return;
            _crop.Text = _gizmo.Mode == GizmoMode.Crop ? "Kırpmayı bitir (C)" : "Kırp (C)";
            _maskEdit.Text = _gizmo.Mode == GizmoMode.Mask ? "Maske düzenlemeyi bitir" : "Maskeyi tuvalde düzenle";
        }

        // ---------------------------------------------------------------- Yerleşim

        private void LayoutSections()
        {
            int total = 0;
            foreach (Section s in _sections)
            {
                if (!s.Shown) { s.Host.Visible = false; continue; }
                s.Host.Visible = true;
                int content = 0;
                foreach (Control c in s.Items) if (!_off.Contains(c)) content += c.Height;
                int h = (s.Card.Collapsed ? s.Card.HeaderHeight + UiTheme.Space1 : s.Card.Padding.Vertical + content) + s.Host.Padding.Vertical;
                if (s.Host.Height != h) s.Host.Height = h;
                total += h;
                DockOrder.Keep(s.Card, s.Items);   // D9: ilk kez gösterilen gizli satır (ör. maske satırları) sırayı bozmasın
            }
            DockOrder.Keep(_scroll, _sections.ConvertAll(s => (Control)s.Host));   // aynı kusur kartlarda: ses klibinde "Hız" "Ses"in üstüne çıkıyordu
            _scroll.AutoScrollMinSize = new Size(0, total);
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
            private bool _showButtons = true;

            /// <summary>G71: false iken düğmeler gizlenir ve kaydırma alanı satırın tamamını kaplar.</summary>
            public bool ShowButtons
            {
                get { return _showButtons; }
                set
                {
                    if (_showButtons == value) return;
                    _showButtons = value;
                    foreach (EditStripButton b in _buttons) b.Visible = value;
                    PerformLayout();
                    Invalidate();
                }
            }

            public KeyLine(ScrubSlider scrub, params EditStripButton[] buttons)
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                _scrub = scrub;
                _buttons = buttons;
                Dock = DockStyle.Top;
                Height = UiTheme.ScrubHeight + UiTheme.Space2;
                AccessibleName = scrub.Label;
                Controls.Add(scrub);
                foreach (EditStripButton b in buttons) { b.Width = GlyphButtonWidth; b.Height = UiTheme.ControlHeight - UiTheme.Space1 * 2; b.TabStop = false; Controls.Add(b); }
            }

            public void ApplyTheme() { Invalidate(); }

            protected override void OnLayout(LayoutEventArgs levent)
            {
                base.OnLayout(levent);
                int side = _buttons.Length * (GlyphButtonWidth + 1);
                _scrub.SetBounds(0, 0, Math.Max(0, _showButtons ? Width - side - UiTheme.Space1 : Width), UiTheme.ScrubHeight);
                int x = Width - side;
                foreach (EditStripButton b in _buttons) { b.Location = new Point(x, (UiTheme.ScrubHeight - b.Height) / 2); x += GlyphButtonWidth + 1; }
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
