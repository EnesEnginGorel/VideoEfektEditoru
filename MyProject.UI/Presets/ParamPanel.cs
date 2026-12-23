using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Presets
{
    /// <summary>"Göster" düğmesine basıldı: hangi parametre, hangi aralıkta gezdirilecek.</summary>
    public sealed class ParamSweepRequestEventArgs : EventArgs
    {
        public ParamSweepRequestEventArgs(string paramName, double minimum, double maximum)
        {
            ParamName = paramName;
            Minimum = minimum;
            Maximum = maximum;
        }

        public string ParamName { get; private set; }
        public double Minimum { get; private set; }
        public double Maximum { get; private set; }
    }

    /// <summary>G70: bir parametre satırındaki ◀ ◆ ▶'den birine basıldı. Direction: -1 önceki anahtar, 0 ◆ (ekle/sil), 1 sonraki.</summary>
    public sealed class ParamKeyEventArgs : EventArgs
    {
        public ParamKeyEventArgs(string paramName, int direction)
        {
            ParamName = paramName;
            Direction = direction;
        }

        public string ParamName { get; private set; }
        public int Direction { get; private set; }
    }

    /// <summary>
    /// Bir efektin parametre paneli. Satırlar efektin ŞEMASINDAN (EffectDescriptor) otomatik kurulur: efekt dosyasına
    /// yeni parametre yazılınca ekran koduna dokunmak gerekmez. DB ve BLL bilmez; preset ekranı da editör de kullanır.
    /// G38: her sayı parametresi TEK satırdır — ScrubSlider (etiket solda, değer + birim sağda; sürükle / tıkla-yaz) ve
    /// istenirse yanında küçük "Göster" (▷) düğmesi. Renk parametreleri ColorSwatch kalır.
    /// Altta "Zarf" kartı: sürüklenebilir zarf grafiği + yükseliş / tutma / sönüm satırları + minik çizimli eğri seçimi.
    /// G50: yükseliş ve sönüm AYRI eğri düğmeleridir (tıklayınca galeri: 35 hazır eğri + özel Bezier); tutmada isteğe bağlı nabız.
    /// Değer biçimi: {"schemaVersion":1,"params":{ad: sayı | "#RRGGBB"},"envelope":{attackMs,holdMs,decayMs,curve[,attackCurve][,holdPulse]}}
    /// (curve = sönüm eğrisi; attackCurve ve holdPulse yalnız varsayılandan farklıysa yazılır).
    /// </summary>
    public class ParamPanel : UserControl
    {
        private const int MaxEnvelopeMs = 60000;
        private const int EnvelopeSoftMaxMs = 2000;   // satırı uçtan uca sürüklemek 0–2 sn'yi gezer (yazarak 60 sn'ye kadar)
        private const int EnvelopeStepMs = 10;
        private const string EnvelopeUnit = "ms";
        /// <summary>ESKİ API (geri uyum): ilk dört sönüm eğrisi; CurveTabs bu sırayla çalışır. Yeni arayüz eğri düğmeleri + galeridir.</summary>
        private static readonly string[] Curves = { "exp", "linear", "smooth", "bounce" };
        private static string SweepTip => UiText.T("params.sweepTip");
        private static string SweepStopTip => UiText.T("params.sweepStopTip");

        private sealed class FloatRow
        {
            public EffectParam Param;
            public ScrubSlider Scrub;
            public IconButton Sweep;
            public Control Row;
            public KeyframeRow Keys;   // G70 (ShowKeyframes açıkken); G80'de Row sarmalayıcı olabilir
        }

        private sealed class ColorRow
        {
            public EffectParam Param;
            public ColorSwatch Swatch;
            public ParamRow Label;
            public Control Row;
        }

        /// <summary>G57-A: seçim parametresi satırı (≤ 4 seçenekte SegmentedTabs, fazlasında RoundComboBox).</summary>
        private sealed class ChoiceRow
        {
            public EffectParam Param;
            public SegmentedTabs Tabs;
            public RoundComboBox Combo;
            public ParamRow Label;
            public Control Row;
            public int Index { get { return Tabs != null ? Tabs.SelectedIndex : Combo.SelectedIndex; } }
        }

        // "Gelişmiş ▸" bölümünün açık/kapalı tercihi: efekt koduna göre oturum boyunca hatırlanır
        private static readonly Dictionary<string, bool> AdvancedOpenByEffect = new Dictionary<string, bool>();

        private readonly ToolTip _tips = new ToolTip();
        private readonly List<ChoiceRow> _choiceRows = new List<ChoiceRow>();
        private readonly HashSet<Control> _advancedBlocks = new HashSet<Control>();   // UiText.T("params.advanced") bölümündeki bloklar
        private readonly HashSet<Control> _collapsed = new HashSet<Control>();        // bunlardan şu an gizli (kapalı) olanlar: yükseklik hesabına girmez
        private readonly Dictionary<Control, int> _heights = new Dictionary<Control, int>();      // kapatılmadan önceki blok yükseklikleri
        private readonly StyleStrip _strip = new StyleStrip { Visible = false };
        private AdvancedToggle _advancedToggle;
        private bool _showStyles;
        private readonly List<FloatRow> _floatRows = new List<FloatRow>();
        private readonly List<ColorRow> _colorRows = new List<ColorRow>();
        private readonly List<Control> _blocks = new List<Control>();      // şu an panelde olan parametre blokları (görsel sırayla)
        private readonly List<Control> _envelopeRows = new List<Control>();

        // Zarf bölümü kalıcıdır (Bind yalnız değerlerini günceller)
        private readonly CardPanel _envelopeCard = new CardPanel();
        private readonly EnvelopeGraph _graph = new EnvelopeGraph();
        private readonly ScrubSlider _attack = new ScrubSlider();
        private readonly ScrubSlider _hold = new ScrubSlider();
        private readonly ScrubSlider _decay = new ScrubSlider();
        private readonly SegmentedTabs _curve = new SegmentedTabs();   // ESKİ API: kartta görünmez; kısa yol olarak dört klasik sönüm eğrisini ayarlar
        private readonly CurveButton _attackBtn = new CurveButton { Caption = UiText.T("params.attackCurve") };
        private readonly CurveButton _decayBtn = new CurveButton { Caption = UiText.T("params.decayCurve") };
        private readonly ScrubSlider _holdEnd = new ScrubSlider();
        private readonly CurveButton _holdBtn = new CurveButton { Caption = UiText.T("params.holdCurve") };
        private readonly ToggleSwitch _pulseOn = new ToggleSwitch { AccessibleName = UiText.T("params.pulse") };
        private readonly ScrubSlider _pulseHz = new ScrubSlider();
        private readonly ScrubSlider _pulseDepth = new ScrubSlider();
        private readonly SegmentedTabs _pulseShape = new SegmentedTabs();
        private readonly List<Control> _pulseRows = new List<Control>();   // nabız kapalıyken gizlenen satırlar
        private string _attackCurve = EnvelopeSpec.DefaultAttackCurve;
        private string _decayCurve = "exp";
        private string _holdCurve = EnvelopeSpec.DefaultHoldCurve;
        private bool _curveSync;
        private EasingPopup _popup;

        private EffectDescriptor _descriptor;
        private string _signature = string.Empty;
        private bool _binding;
        private bool _envelopeSync;      // grafik sürüklenirken satırlar koddan güncelleniyor
        private bool _envelopeExternal;
        private bool _fitToContent;
        private bool _envelopeShown;     // Bind edildi mi (Control.Visible üst gizliyken false döner; yükseklik hesabı kendi bayrağını kullanır)
        private bool _sweepButtons;
        private bool _showKeyframes;
        private readonly Dictionary<string, ConditionRow> _conditionRows = new Dictionary<string, ConditionRow>();   // G80: "@showIf"li satırlar

        /// <summary>G70: bir sayı satırında ◀ ◆ ▶ düğmesine basıldı (ShowKeyframes açıkken). Panel belgeyi bilmez: komutu kullanan yer gönderir.</summary>
        public event EventHandler<ParamKeyEventArgs> KeyRequested;
        /// <summary>G107: ◆ sağ tık → o ayarın bütün anahtarları silinsin (ayar adı).</summary>
        public event Action<string> ClearKeysRequested;

        /// <summary>G70: bir sayı satırında sürükleme / yazma / tuş başladı; ValueCommitted'e kadarki değişiklikler tek geri al adımıdır.</summary>
        public event EventHandler ValueStarted;

        /// <summary>G70: bir sayı satırında sürükleme / yazma / tuşla değişiklik tamamlandı.</summary>
        public event EventHandler ValueCommitted;

        /// <summary>Kullanıcı herhangi bir değeri değiştirince (kaydırıcı sürüklerken de) tetiklenir.</summary>
        public event EventHandler ValuesChanged;

        /// <summary>İçeriğin yüksekliği değişti (Bind sonrası): FitToContent kullanan kapsayıcı kartı yeniden ölçer.</summary>
        public event EventHandler ContentHeightChanged;

        /// <summary>Bir satırın "Göster" düğmesine basıldı (SweepButtons açıkken).</summary>
        public event EventHandler<ParamSweepRequestEventArgs> SweepRequested;

        /// <summary>Kullanıcı bir satıra dokundu (fare basıldı, yazma kipi, tuş): süren gösterim durmalı.</summary>
        public event EventHandler UserInteraction;

        /// <summary>
        /// G57-A: bir hızlı stil kartına tıklandı (ShowStyles açıkken). Panel stili KENDİ uygulamaz: paneli kullanan yer komut gönderir
        /// (editörde applyStyle) ya da yerel olarak <see cref="ApplyStyle"/> çağırır (preset düzenleyici).
        /// </summary>
        public event EventHandler<StyleRequestedEventArgs> StyleRequested;

        /// <summary>G57-A: 🎲 Zar'a basıldı. Seed her basışta artar (1, 2, 3 …); kullanan yer randomizeParams {seed} gönderir ya da <see cref="RollDice"/> çağırır.</summary>
        public event EventHandler<DiceRequestedEventArgs> DiceRequested;

        public ParamPanel()
        {
            UiTheme.Apply(this);
            AutoScroll = true;
            HoverWheel.Register(this);   // imleç panelin üstündeyken tekerlek, odak başka yerde olsa da panele gelir

            BuildEnvelopeCard();
            Controls.Add(_envelopeCard);

            _strip.StyleRequested += (s, e) => { var h = StyleRequested; if (h != null) h(this, e); };
            _strip.DiceRequested += (s, e) => { var h = DiceRequested; if (h != null) h(this, e); };
            _strip.SizeChanged += (s, e) => { if (_envelopeShown) UpdateContentSize(); };
        }

        // ---------------------------------------------------------------- G70: sayı satırlarında keyframe (yalnız editör)

        /// <summary>
        /// true: her SAYI parametresi satırında ◆ (anahtar varsa altında ◀ durum ▶) görünür. Varsayılan false: preset düzenleyicide
        /// belge/zaman yoktur, panel eskisi gibi kurulur. Bind'dan önce ayarlanmalı.
        /// </summary>
        public bool ShowKeyframes
        {
            get { return _showKeyframes; }
            set
            {
                if (_showKeyframes == value) return;
                _showKeyframes = value;
                _signature = string.Empty;   // sonraki Bind satırları yeniden kursun
            }
        }

        private KeyframeRow KeyRowOf(string paramName)
        {
            foreach (var r in _floatRows) if (r.Param.Name == paramName) return r.Keys;
            return null;
        }

        /// <summary>Satırdaki ◆ düğmesi (ShowKeyframes kapalıysa ya da parametre yoksa null).</summary>
        public EditStripButton GetKeyButton(string paramName) { var r = KeyRowOf(paramName); return r == null ? null : r.KeyButton; }
        /// <summary>Satırdaki ◀ düğmesi (yalnız alan anahtarlıyken görünür).</summary>
        public EditStripButton GetPrevKeyButton(string paramName) { var r = KeyRowOf(paramName); return r == null ? null : r.PrevButton; }
        public EditStripButton GetNextKeyButton(string paramName) { var r = KeyRowOf(paramName); return r == null ? null : r.NextButton; }
        /// <summary>Satırın anahtar durumu, ◆ ipucunda yazar ("Anahtarlı: 2 anahtar"); anahtarsızsa boş, satır yoksa null.</summary>
        public string GetKeyStatus(string paramName) { var r = KeyRowOf(paramName); return r == null ? null : r.StatusText; }

        /// <summary>Satırın keyframe gösterimini günceller.</summary>
        public void SetKeyState(string paramName, KeyframeState state)
        {
            KeyframeRow row = KeyRowOf(paramName);
            if (row == null) return;
            row.SetState(state);
            ApplyConditions();   // G80: anahtar eklenip silinince ◆'nin kilidi değişir
        }

        /// <summary>
        /// Satırların değerini SESSİZCE yazar (ValuesChanged tetiklenmez): oynatma kafası oynayınca anahtarlı parametre o andaki değeri
        /// gösterir. Kullanıcının o an sürüklediği / yazdığı satıra dokunulmaz.
        /// </summary>
        public void ShowValue(string paramName, double value)
        {
            bool was = _binding;
            _binding = true;
            try
            {
                foreach (var r in _floatRows)
                    if (r.Param.Name == paramName && !r.Scrub.IsDragging && !r.Scrub.IsEditing) r.Scrub.Value = value;
                foreach (var r in _choiceRows)
                {
                    if (r.Param.Name != paramName) continue;
                    int idx = ChoiceIndexOf(r.Param, value);
                    if (r.Tabs != null) r.Tabs.SelectedIndex = idx; else r.Combo.SelectedIndex = idx;
                }
            }
            finally { _binding = was; }
            ApplyConditions();   // G80: kontrol eden parametre anahtarlıysa koşul o andaki değere bakar
        }

        private static int NaturalHeightOf(Control block, int fallback)
        {
            var wrapper = block as ConditionRow;
            return wrapper != null ? wrapper.NaturalHeight : fallback;
        }

        // ---------------------------------------------------------------- G80: "@showIf" koşulları

        /// <summary>Kontrol eden parametrenin panelde ŞU AN görünen değeri (seçimde sıra numarası).</summary>
        private double ShownValue(string paramName)
        {
            foreach (var r in _choiceRows) if (r.Param.Name == paramName) return r.Index;
            foreach (var r in _floatRows) if (r.Param.Name == paramName) return r.Param.Quantize(r.Scrub.Value);
            foreach (var p in _descriptor.Params) if (p.Name == paramName) return p.Default;
            return 0;
        }

        /// <summary>Koşulu sağlanmayan satır soluk ve kilitli olur, altında neden yazılır. Yalnız görünüm: değerler aynen kalır.</summary>
        private void ApplyConditions()
        {
            if (_descriptor == null || _conditionRows.Count == 0) return;
            foreach (var r in _floatRows)
            {
                if (r.Param.ShowIf == null) continue;
                bool met = r.Param.ShowIf.IsMet(ShownValue(r.Param.ShowIf.Param));
                bool range = r.Param.Max > r.Param.Min;
                r.Scrub.Enabled = met && range;
                if (r.Sweep != null) r.Sweep.Enabled = met && range;
                // ◆ yalnız anahtarı olmayan kilitli satırda kapanır: var olan anahtar görülebilsin ve silinebilsin
                if (r.Keys != null)
                {
                    r.Keys.KeyButton.Enabled = met || r.Keys.State.Count > 0;
                    r.Keys.DisabledReason = r.Keys.KeyButton.Enabled ? null : UiText.F("params.keyDisabled", _conditionRows[r.Param.Name].Note);
                }
                _conditionRows[r.Param.Name].Locked = !met;
            }
            foreach (var r in _colorRows)
            {
                if (r.Param.ShowIf == null) continue;
                bool met = r.Param.ShowIf.IsMet(ShownValue(r.Param.ShowIf.Param));
                r.Swatch.Enabled = met;
                r.Label.Dimmed = !met;
                _conditionRows[r.Param.Name].Locked = !met;
            }
            foreach (var r in _choiceRows)
            {
                if (r.Param.ShowIf == null) continue;
                bool met = r.Param.ShowIf.IsMet(ShownValue(r.Param.ShowIf.Param));
                if (r.Tabs != null) r.Tabs.Enabled = met; else r.Combo.Enabled = met;
                r.Label.Dimmed = !met;
                _conditionRows[r.Param.Name].Locked = !met;
            }
        }

        /// <summary>Satır koşul yüzünden kilitli mi (G80; test ve dış kullanım)?</summary>
        public bool IsParamLocked(string paramName)
        {
            ConditionRow row;
            return _conditionRows.TryGetValue(paramName, out row) && row.Locked;
        }

        /// <summary>Kilitli satırın altında yazan not (kilitli değilse ya da koşul yoksa boş).</summary>
        public string GetConditionNote(string paramName)
        {
            ConditionRow row;
            return _conditionRows.TryGetValue(paramName, out row) ? row.VisibleNote : string.Empty;
        }

        /// <summary>Parametrenin ◆ satırı (yoksa null) — test ve dış kullanım.</summary>
        internal KeyframeRow GetKeyRow(string paramName)
        {
            var row = _floatRows.Find(r => r.Param.Name == paramName);
            return row == null ? null : row.Keys;
        }

        /// <summary>Koşullu satırın panel içindeki bloğu (yoksa null) — test ve dış kullanım.</summary>
        public Control GetConditionBlock(string paramName)
        {
            ConditionRow row;
            return _conditionRows.TryGetValue(paramName, out row) ? row : null;
        }

        // ---------------------------------------------------------------- G57-A: seçim, gelişmiş grup, hızlı stil, zar

        /// <summary>
        /// true: panelin üstünde "Hızlı stiller" şeridi (efektin stilleri + 🎲 Zar) görünür. Varsayılan false: olayları dinleyen bir kullanıcı
        /// (preset düzenleyici, editör denetçisi) açar; dinleyen yokken tıklanınca hiçbir şey olmayan düğme göstermeyelim. Bind'dan önce ayarlanmalı.
        /// </summary>
        public bool ShowStyles
        {
            get { return _showStyles; }
            set
            {
                if (_showStyles == value) return;
                _showStyles = value;
                _signature = string.Empty;   // sonraki Bind şeridi (kaldırarak ya da ekleyerek) yeniden kursun
            }
        }

        /// <summary>Şeritteki stil kartı sayısı (ShowStyles kapalıysa 0).</summary>
        public int StyleCardCount { get { return _showStyles ? _strip.Cards.Count : 0; } }

        /// <summary>İndeksteki stil kartı (test ve dış kullanım için).</summary>
        internal StyleCard GetStyleCard(int index) { return _strip.Cards[index]; }

        /// <summary>🎲 Zar düğmesi (yoksa ya da gizliyse null).</summary>
        public IconButton DiceButton { get { return _showStyles && _strip.DiceButton.Visible && _strip.HasContent ? _strip.DiceButton : null; } }

        /// <summary>Hızlı stil şeridi panelde görünüyor mu?</summary>
        public bool StyleStripVisible { get { return _showStyles && _strip.HasContent && _strip.Parent == this; } }

        /// <summary>Seçim parametresinin sekmeleri (≤ 4 seçenek; yoksa null).</summary>
        public SegmentedTabs GetChoiceTabs(string paramName)
        {
            foreach (var r in _choiceRows) if (r.Param.Name == paramName) return r.Tabs;
            return null;
        }

        /// <summary>Seçim parametresinin açılır listesi (&gt; 4 seçenek; yoksa null).</summary>
        public RoundComboBox GetChoiceCombo(string paramName)
        {
            foreach (var r in _choiceRows) if (r.Param.Name == paramName) return r.Combo;
            return null;
        }

        /// <summary>Seçim parametresi adları (görsel sırayla).</summary>
        public List<string> ChoiceParamNames
        {
            get
            {
                var names = new List<string>();
                foreach (var r in _choiceRows) names.Add(r.Param.Name);
                return names;
            }
        }

        /// <summary>Bir seçim parametresinin seçili sırası (yoksa -1).</summary>
        public int GetChoiceIndex(string paramName)
        {
            foreach (var r in _choiceRows) if (r.Param.Name == paramName) return r.Index;
            return -1;
        }

        /// <summary>Bir seçim parametresini koddan değiştirir (ValuesChanged tetiklenir, kullanıcı değiştirmiş gibi).</summary>
        public void SetChoiceIndex(string paramName, int index)
        {
            foreach (var r in _choiceRows)
            {
                if (r.Param.Name != paramName) continue;
                if (r.Tabs != null) r.Tabs.SelectedIndex = index; else r.Combo.SelectedIndex = index;
            }
        }

        /// <summary>"Gelişmiş ▸" başlık satırı (efektte gelişmiş parametre yoksa null).</summary>
        public Control AdvancedToggleRow { get { return _advancedToggle; } }

        /// <summary>"Gelişmiş" bölümü açık mı? (Efekt koduna göre oturum boyunca hatırlanır; varsayılan kapalı.)</summary>
        public bool AdvancedOpen
        {
            get { return _descriptor != null && AdvancedOpenByEffect.ContainsKey(_descriptor.Meta.Code) && AdvancedOpenByEffect[_descriptor.Meta.Code]; }
            set
            {
                if (_descriptor == null || _advancedToggle == null) return;
                AdvancedOpenByEffect[_descriptor.Meta.Code] = value;
                ApplyAdvancedVisibility();
            }
        }

        /// <summary>Gelişmiş bölümündeki parametre adları.</summary>
        public List<string> AdvancedParamNames
        {
            get
            {
                var names = new List<string>();
                if (_descriptor != null) foreach (var p in _descriptor.Params) if (p.Group == "advanced") names.Add(p.Name);
                return names;
            }
        }

        /// <summary>Bir parametre satırı şu an ekranda görünüyor mu? (Gelişmiş kapalıyken o parametreler false.)</summary>
        public bool IsParamRowShown(string paramName)
        {
            foreach (var r in _floatRows) if (r.Param.Name == paramName) return !_collapsed.Contains(r.Row);
            foreach (var r in _colorRows) if (r.Param.Name == paramName) return !_collapsed.Contains(r.Row);
            foreach (var r in _choiceRows) if (r.Param.Name == paramName) return !_collapsed.Contains(r.Row);
            return false;
        }

        /// <summary>
        /// Efektin bir hızlı stilini panele YEREL uygular (stilin parametreleri + varsa zarf alanları; diğer ayarlar korunur) ve ValuesChanged tetikler.
        /// Editör denetçisi bunun yerine applyStyle komutunu gönderir. Stil yoksa false.
        /// </summary>
        public bool ApplyStyle(string styleName)
        {
            if (_descriptor == null) return false;
            EffectStyle style = null;
            foreach (var s in _descriptor.Styles) if (string.Equals(s.Name, styleName, StringComparison.OrdinalIgnoreCase)) style = s;
            if (style == null) return false;
            JObject values = GetValues();
            foreach (var kv in style.Floats) values["params"][kv.Key] = kv.Value;
            foreach (var kv in style.Colors) values["params"][kv.Key] = kv.Value;
            if (style.Envelope != null)
                foreach (var prop in style.Envelope.Properties()) values["envelope"][prop.Name] = prop.Value.DeepClone();
            Bind(_descriptor, values);
            OnValuesChanged();
            return true;
        }

        /// <summary>🎲 Zar'ı panele YEREL uygular: @dice'lı parametrelere seed'den üretilen değerler yazılır (ParamDice; aynı tohum aynı değerler). ValuesChanged tetiklenir.</summary>
        public void RollDice(int seed)
        {
            if (_descriptor == null) return;
            JObject values = GetValues();
            foreach (var kv in ParamDice.Roll(_descriptor, seed)) values["params"][kv.Key] = kv.Value;
            Bind(_descriptor, values);
            OnValuesChanged();
        }

        private string StyleValuesJson(EffectStyle s)
        {
            var o = new JObject { ["params"] = s.ParamsJson(_descriptor) };
            if (s.Envelope != null) o["envelope"] = (JObject)s.Envelope.DeepClone();
            return o.ToString(Newtonsoft.Json.Formatting.None);
        }

        // ---------------------------------------------------------------- Dış yüz

        /// <summary>Kurulu parametre (float) satırı sayısı.</summary>
        public int FloatRowCount { get { return _floatRows.Count; } }

        /// <summary>Kurulu renk satırı sayısı.</summary>
        public int ColorRowCount { get { return _colorRows.Count; } }

        /// <summary>Bir float parametrenin satırı (kaydırma alanı; yoksa null) — test ve dış kullanım için.</summary>
        public ScrubSlider GetNumeric(string paramName)
        {
            foreach (var r in _floatRows) if (r.Param.Name == paramName) return r.Scrub;
            return null;
        }

        /// <summary>GetNumeric ile aynı nesne (eskiden ayrı kaydırıcıydı; G38'de satırın kendisi kaydırıcıdır).</summary>
        public ScrubSlider GetSlider(string paramName)
        {
            return GetNumeric(paramName);
        }

        /// <summary>Bir float parametrenin "Göster" düğmesi (SweepButtons kapalıysa ya da yoksa null).</summary>
        public IconButton GetSweepButton(string paramName)
        {
            foreach (var r in _floatRows) if (r.Param.Name == paramName) return r.Sweep;
            return null;
        }

        /// <summary>Float parametre adları (görsel sırayla).</summary>
        public List<string> FloatParamNames
        {
            get
            {
                var names = new List<string>();
                foreach (var r in _floatRows) names.Add(r.Param.Name);
                return names;
            }
        }

        /// <summary>Bir parametre bloğunda ekranda görünen etiket (birimsiz; yoksa null).</summary>
        public string GetLabelText(string paramName)
        {
            foreach (var r in _floatRows) if (r.Param.Name == paramName) return r.Scrub.Label;
            foreach (var r in _colorRows) if (r.Param.Name == paramName) return r.Label.LabelText;
            foreach (var r in _choiceRows) if (r.Param.Name == paramName) return r.Label.LabelText;
            return null;
        }

        /// <summary>Bir renk parametresinin seçicisi (yoksa null).</summary>
        public ColorSwatch GetSwatch(string paramName)
        {
            foreach (var r in _colorRows) if (r.Param.Name == paramName) return r.Swatch;
            return null;
        }

        public ScrubSlider AttackBox { get { return _attack; } }
        public ScrubSlider HoldBox { get { return _hold; } }
        public ScrubSlider DecayBox { get { return _decay; } }
        /// <summary>ESKİ API (geri uyum): dört klasik sönüm eğrisinin sekmeleri. Kartta görünmez; SelectedIndex sönüm eğrisini ayarlar.</summary>
        public SegmentedTabs CurveTabs { get { return _curve; } }
        public CurveButton AttackCurveButton { get { return _attackBtn; } }
        public CurveButton DecayCurveButton { get { return _decayBtn; } }
        /// <summary>"Tutma sonu" kaydırıcısı (0–1,25; 1 = düz tutma).</summary>
        public ScrubSlider HoldEndBox { get { return _holdEnd; } }
        public CurveButton HoldCurveButton { get { return _holdBtn; } }
        /// <summary>Tutma eğrisi (1'den tutma sonu seviyesine; Easing adı ya da cubic-bezier(...)).</summary>
        public string HoldCurve { get { return _holdCurve; } }
        public ToggleSwitch PulseToggle { get { return _pulseOn; } }
        public ScrubSlider PulseHzBox { get { return _pulseHz; } }
        public ScrubSlider PulseDepthBox { get { return _pulseDepth; } }
        public SegmentedTabs PulseShapeTabs { get { return _pulseShape; } }
        /// <summary>Yükseliş eğrisi (Easing adı ya da cubic-bezier(...)).</summary>
        public string AttackCurve { get { return _attackCurve; } }
        /// <summary>Sönüm eğrisi (JSON'daki "curve").</summary>
        public string DecayCurve { get { return _decayCurve; } }
        /// <summary>Açık eğri galerisi penceresi (yoksa null).</summary>
        public EasingPopup Popup { get { return _popup != null && !_popup.IsDisposed ? _popup : null; } }
        public EnvelopeGraph Graph { get { return _graph; } }

        /// <summary>Zarf kartı. EnvelopeExternal iken kapsayıcı (ItemInspector) onu kendi yerine koyar.</summary>
        public CardPanel EnvelopeCard { get { return _envelopeCard; } }

        /// <summary>true: sayı satırlarının yanında "Göster" (▷) düğmesi olur (önizlemesi olan ekran açar). Bind'dan önce ayarlanmalı.</summary>
        public bool SweepButtons
        {
            get { return _sweepButtons; }
            set
            {
                if (_sweepButtons == value) return;
                _sweepButtons = value;
                _signature = string.Empty;   // sonraki Bind satırları yeniden kursun
            }
        }

        /// <summary>
        /// Süpürme görünümü: running iken satırın değer metni previewValue'yu gösterir (Value DEĞİŞMEZ) ve ▷ → ■ olur.
        /// running false: satır gerçek değerine, simge ▷'ye döner.
        /// </summary>
        public void SetSweepVisual(string paramName, bool running, double previewValue)
        {
            foreach (var r in _floatRows)
            {
                if (r.Param.Name != paramName) continue;
                r.Scrub.PreviewValue = running ? previewValue : double.NaN;
                if (r.Sweep != null)
                {
                    r.Sweep.SetIcon(running ? IconGlyphs.Stop : IconGlyphs.Sweep, running ? SweepStopTip : SweepTip);
                    r.Sweep.Checked = running;
                }
            }
        }

        /// <summary>
        /// true: zarf kartı bu panelin içinde durmaz; kapsayıcı EnvelopeCard'ı kendi düzenine yerleştirir (ItemInspector'ın "Zarf" kartı).
        /// Bind'dan önce ayarlanmalıdır.
        /// </summary>
        public bool EnvelopeExternal
        {
            get { return _envelopeExternal; }
            set
            {
                if (_envelopeExternal == value) return;
                _envelopeExternal = value;
                if (value) Controls.Remove(_envelopeCard); else Controls.Add(_envelopeCard);
                UpdateContentSize();
            }
        }

        /// <summary>
        /// true: panel kendi içinde kaydırmaz; yüksekliğini içeriğe eşitler (kart içinde durunca). Yatay yerleşimi kapsayıcı verir.
        /// </summary>
        public bool FitToContent
        {
            get { return _fitToContent; }
            set { _fitToContent = value; AutoScroll = !value; UpdateContentSize(); }
        }

        /// <summary>İçeriğin toplam yüksekliği (parametre blokları + zarf kartı, o kart içerdeyse).</summary>
        public int ContentHeight
        {
            get
            {
                int h = ParamsHeight;
                if (!_envelopeExternal && _envelopeShown) h += _envelopeCard.Height;
                return h;
            }
        }

        /// <summary>Yalnız parametre bloklarının yüksekliği.</summary>
        public int ParamsHeight
        {
            get
            {
                int h = 0;
                foreach (var b in _blocks) if (!_collapsed.Contains(b)) h += b.Height;   // kapalı UiText.T("params.advanced") blokları yer tutmaz
                return h;
            }
        }

        /// <summary>Zarf kartının açık haldeki yüksekliği (kart dolgusu + satırlar).</summary>
        public int EnvelopeCardHeight
        {
            get
            {
                int h = _envelopeCard.Padding.Vertical;
                foreach (var r in _envelopeRows)
                    if (_pulseOn.Checked || !_pulseRows.Contains(r)) h += r.Height;   // nabız kapalıyken Hz/Derinlik/Dalga satırları yer tutmaz
                return h;
            }
        }

        // ---------------------------------------------------------------- Bind / değerler

        /// <summary>Panele efektin şemasını kurar. values null (ya da eksik) ise eksikler efektin varsayılanıyla dolar.</summary>
        public void Bind(EffectDescriptor descriptor, JObject values)
        {
            if (descriptor == null) throw new ArgumentNullException("descriptor");
            _descriptor = descriptor;

            // Değerleri efektin şemasına göre ayrıştır; geçersizse varsayılana dön (kayıtta BLL zaten kesin doğrular).
            PresetValues pv = null;
            if (values != null)
            {
                var parsed = PresetValues.TryParse(values.ToString(), descriptor);
                if (parsed.Success) pv = parsed.Values;
            }
            if (pv == null) pv = PresetValues.FromDefaults(descriptor);

            _binding = true;
            SuspendLayout();
            try
            {
                string signature = SignatureOf(descriptor);
                if (signature == _signature && _blocks.Count > 0) UpdateRows(pv);   // aynı şema: yerinde güncelle (titreme yok)
                else RebuildRows(descriptor, pv);

                EnvelopeSpec env = pv.Envelope ?? descriptor.Meta.Envelope;
                _attack.Value = env.AttackMs;
                _hold.Value = env.HoldMs;
                _decay.Value = env.DecayMs;
                _decayCurve = env.Curve ?? "exp";
                _holdEnd.Value = env.HoldEndLevel;
                _holdCurve = env.HoldCurve ?? EnvelopeSpec.DefaultHoldCurve;
                _attackCurve = env.AttackCurve ?? EnvelopeSpec.DefaultAttackCurve;
                PulseSpec pv0 = env.HoldPulse ?? new PulseSpec();   // nabız yoksa varsayılan değerler (açılınca makul bir yerden başlasın)
                _pulseHz.Value = pv0.Hz;
                _pulseDepth.Value = pv0.Depth;
                int shape = Array.IndexOf(PulseSpec.Shapes, pv0.Shape);
                _pulseShape.SelectedIndex = shape >= 0 ? shape : 0;
                _pulseOn.Checked = env.HoldPulse != null;
                UpdatePulseRows();
                SyncLegacyTabs();
                UpdateHoldCurveEnabled();
                UpdateGraph();
                _envelopeCard.Visible = true;
                _envelopeShown = true;
                ApplyConditions();   // G80
            }
            finally
            {
                ResumeLayout(true);
                _binding = false;
            }
            UpdateContentSize();
        }

        /// <summary>Tüm değerleri efektin varsayılanına döndürür (ValuesChanged tetiklenir).</summary>
        public void ResetToDefaults()
        {
            if (_descriptor == null) return;
            Bind(_descriptor, null);
            OnValuesChanged();
        }

        /// <summary>Paneldeki değerler, {"schemaVersion":1,"params":{...},"envelope":{...}} biçiminde.</summary>
        public JObject GetValues()
        {
            var ps = new JObject();
            foreach (var r in _floatRows) ps[r.Param.Name] = r.Param.IsInt ? (float)Math.Round(r.Scrub.Value) : (float)r.Scrub.Value;   // adet gibi tamsayılar tam sayı yazılır
            foreach (var r in _colorRows) ps[r.Param.Name] = r.Swatch.Hex;
            foreach (var r in _choiceRows) ps[r.Param.Name] = r.Index;

            var env = new JObject();
            if (_descriptor != null)
            {
                env["attackMs"] = (int)_attack.Value;
                env["holdMs"] = (int)_hold.Value;
                env["decayMs"] = (int)_decay.Value;
                env["curve"] = _decayCurve;
                if (_holdEnd.Value != EnvelopeSpec.DefaultHoldEndLevel) env["holdEndLevel"] = _holdEnd.Value;
                if (_holdCurve != EnvelopeSpec.DefaultHoldCurve) env["holdCurve"] = _holdCurve;
                if (_attackCurve != EnvelopeSpec.DefaultAttackCurve) env["attackCurve"] = _attackCurve;
                if (_pulseOn.Checked)
                    env["holdPulse"] = new JObject { ["hz"] = _pulseHz.Value, ["depth"] = _pulseDepth.Value, ["shape"] = PulseSpec.Shapes[Math.Max(0, _pulseShape.SelectedIndex)] };
            }
            return new JObject { ["schemaVersion"] = 1, ["params"] = ps, ["envelope"] = env };
        }

        private void OnValuesChanged()
        {
            if (_binding) return;
            var handler = ValuesChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void OnUserInteraction()
        {
            var handler = UserInteraction;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        // ---------------------------------------------------------------- Parametre blokları

        private string SignatureOf(EffectDescriptor d)
        {
            var sb = new StringBuilder(_sweepButtons ? "sweep;" : "plain;");
            if (_showKeyframes) sb.Append("keys;");
            foreach (var p in d.Params)
                sb.Append(p.Name).Append('|').Append(p.Type).Append('|').Append(p.Label).Append('|').Append(p.Unit).Append('|')
                  .Append(p.Min.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(p.Max.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                  .Append(p.Default.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(p.DefaultColor).Append('|')
                  .Append(p.Choices == null ? "" : string.Join("/", p.Choices)).Append('|').Append(p.IsInt).Append('|').Append(p.Group).Append('|').Append(p.ShowIfText).Append(';');
            sb.Append(_showStyles ? "styles:" : "nostyles;");
            foreach (var s in d.Styles) sb.Append(s.Name).Append(',');
            return sb.ToString();
        }

        private void UpdateRows(PresetValues pv)
        {
            foreach (var r in _floatRows)
                r.Scrub.Value = pv.Floats.ContainsKey(r.Param.Name) ? pv.Floats[r.Param.Name] : (float)r.Param.Default;
            foreach (var r in _colorRows)
                r.Swatch.Color = ColorTranslator.FromHtml(pv.Colors.ContainsKey(r.Param.Name) ? pv.Colors[r.Param.Name] : r.Param.DefaultColor);
            foreach (var r in _choiceRows)
            {
                int idx = ChoiceIndexOf(r.Param, pv.Floats.ContainsKey(r.Param.Name) ? pv.Floats[r.Param.Name] : (float)r.Param.Default);
                if (r.Tabs != null) r.Tabs.SelectedIndex = idx; else r.Combo.SelectedIndex = idx;
            }
        }

        private static int ChoiceIndexOf(EffectParam p, double value)
        {
            int idx = (int)Math.Floor(value + 1e-4);
            return Math.Max(0, Math.Min(p.Choices.Length - 1, idx));
        }

        private void RebuildRows(EffectDescriptor descriptor, PresetValues pv)
        {
            ClearRows();
            var built = new List<Control>();

            // 1) Hızlı stiller şeridi (yalnız ShowStyles açıkken ve efektin stili/zarı varsa)
            if (_showStyles)
            {
                _strip.Bind(descriptor, StyleValuesJson);
                if (_strip.HasContent) built.Add(_strip);
            }
            // 2) Çeşit/seçim satırları en üstte (efektin "ne olduğunu" seçer), 3) diğer ana ayarlar, 4) "Gelişmiş" bölümü
            Func<EffectParam, Control> makeRow = p =>
            {
                if (p.Choices != null) return MakeChoiceRow(p, pv.Floats.ContainsKey(p.Name) ? pv.Floats[p.Name] : (float)p.Default);
                if (p.Type == "color") return MakeColorRow(p, pv.Colors.ContainsKey(p.Name) ? pv.Colors[p.Name] : p.DefaultColor);
                return MakeFloatRow(p, pv.Floats.ContainsKey(p.Name) ? pv.Floats[p.Name] : (float)p.Default);
            };
            // G80: koşullu satır not yerini taşıyan sarmalayıcıya girer
            Func<EffectParam, Control> make = p =>
            {
                Control row = makeRow(p);
                if (p.ShowIf == null) return row;
                var wrapper = new ConditionRow(row, EffectText.ConditionNote(descriptor, p.ShowIf));
                _conditionRows[p.Name] = wrapper;
                foreach (var f in _floatRows) if (f.Row == row) f.Row = wrapper;
                foreach (var c in _colorRows) if (c.Row == row) c.Row = wrapper;
                foreach (var c in _choiceRows) if (c.Row == row) c.Row = wrapper;
                return wrapper;
            };
            foreach (var p in descriptor.Params) if (p.Group != "advanced" && p.Choices != null) built.Add(make(p));
            foreach (var p in descriptor.Params) if (p.Group != "advanced" && p.Choices == null) built.Add(make(p));
            var advanced = new List<EffectParam>();
            foreach (var p in descriptor.Params) if (p.Group == "advanced") advanced.Add(p);
            if (advanced.Count > 0)
            {
                _advancedToggle = new AdvancedToggle();
                _advancedToggle.Toggled += (s, e) => { AdvancedOpen = !AdvancedOpen; };
                built.Add(_advancedToggle);
                foreach (var p in advanced)
                {
                    Control row = make(p);
                    _advancedBlocks.Add(row);
                    built.Add(row);
                }
            }
            _blocks.AddRange(built);
            // Dock = Top: SON eklenen en üstte durur → görsel sıranın tersiyle ekle (zarf kartı daha önce eklendiği için altta kalır)
            for (int i = built.Count - 1; i >= 0; i--) Controls.Add(built[i]);
            _signature = SignatureOf(descriptor);
            ApplyAdvancedVisibility();
        }

        /// <summary>"Gelişmiş" bölümündeki bloklar açık/kapalı durumuna göre görünür ya da gizli olur; başlıktaki ok güncellenir.</summary>
        private void ApplyAdvancedVisibility()
        {
            if (_advancedToggle == null) return;
            bool open = AdvancedOpen;
            _advancedToggle.Open = open;
            SuspendLayout();
            foreach (Control b in _advancedBlocks)
            {
                // Gizleme = yükseklik 0 + devre dışı (Visible=false DEĞİL): blok yerleşimde kalır (genişliği hep doğru), ama yer tutmaz, odak almaz.
                if (open) { if (_collapsed.Remove(b)) b.Height = NaturalHeightOf(b, _heights[b]); b.Enabled = true; }
                else if (_collapsed.Add(b)) { _heights[b] = b.Height; b.Height = 0; b.Enabled = false; }
            }
            ResumeLayout(true);
            if (_envelopeShown) UpdateContentSize();
        }

        private void ClearRows()
        {
            foreach (var b in _blocks)
            {
                Controls.Remove(b);
                if (b != _strip) b.Dispose();   // şerit kalıcıdır (Bind her seferinde yeniden kurar)
            }
            _blocks.Clear();
            _floatRows.Clear();
            _colorRows.Clear();
            _choiceRows.Clear();
            _advancedBlocks.Clear();
            _collapsed.Clear();
            _heights.Clear();
            _conditionRows.Clear();
            _advancedToggle = null;
        }

        /// <summary>
        /// Etiket sonundaki " (birim)" parçasını etiketten atar ve birim olarak döndürür ("Genlik (px)" → "Genlik" + "px").
        /// Birim yalnız değerin yanında görünür; etikette tekrarlanmaz. Boşluk içeren parantez (açıklama) birim sayılmaz.
        /// </summary>
        internal static void SplitUnit(string text, string paramUnit, out string label, out string unit)
        {
            label = text;
            unit = paramUnit ?? string.Empty;
            int open = label.LastIndexOf(" (", StringComparison.Ordinal);
            if (open <= 0 || !label.EndsWith(")", StringComparison.Ordinal)) return;
            string inner = label.Substring(open + 2, label.Length - open - 3).Trim();
            if (inner.Length == 0 || inner.IndexOf(' ') >= 0) return;
            label = label.Substring(0, open).TrimEnd();
            if (unit.Length == 0) unit = inner;
        }

        private Control MakeFloatRow(EffectParam p, float value)
        {
            string label, unit;
            SplitUnit(EffectText.Label(_descriptor, p), p.Unit, out label, out unit);
            string description = EffectText.Description(_descriptor, p);

            double range = p.Max - p.Min;
            var scrub = new ScrubSlider
            {
                Label = label,
                Description = (description ?? string.Empty) + " " + UiText.F("params.defaultSuffix", p.Default.ToString("0.###", CultureInfo.InvariantCulture)),
                Unit = unit,
                Decimals = p.IsInt ? 0 : (range >= 10 ? 2 : 3),
                Minimum = p.Min,
                Maximum = Math.Max(p.Min, p.Max),
                Step = p.IsInt ? 1 : (range > 0 ? range / 100.0 : 1),
                DefaultValue = p.Default,
                Enabled = range > 0
            };
            scrub.Value = value;

            IconButton sweep = null;
            if (_sweepButtons)
            {
                sweep = new IconButton { Small = true, Faint = true, Glyph = IconGlyphs.Sweep, ToolTipText = SweepTip, TabStop = false, Enabled = range > 0 };
                sweep.Click += (s, e) =>
                {
                    var handler = SweepRequested;
                    if (handler != null) handler(this, new ParamSweepRequestEventArgs(p.Name, p.Min, Math.Max(p.Min, p.Max)));
                };
            }

            Control row;
            if (_showKeyframes)
            {
                var keyRow = new KeyframeRow(scrub, sweep, _tips);
                keyRow.PrevButton.Click += (s, e) => OnKeyRequested(p.Name, -1);
                keyRow.KeyButton.Click += (s, e) => OnKeyRequested(p.Name, 0);
                keyRow.ClearKeysRequested += (s, e) => { OnUserInteraction(); var h = ClearKeysRequested; if (h != null) h(p.Name); };
                keyRow.NextButton.Click += (s, e) => OnKeyRequested(p.Name, 1);
                row = keyRow;
            }
            else row = new ScrubLine(scrub, sweep);
            scrub.ValueChanged += (s, e) => { if (!_binding) ApplyConditions(); OnValuesChanged(); };
            scrub.InteractionStarted += (s, e) => { OnUserInteraction(); var h = ValueStarted; if (h != null) h(this, EventArgs.Empty); };
            scrub.ValueCommitted += (s, e) => { var h = ValueCommitted; if (h != null) h(this, EventArgs.Empty); };

            _floatRows.Add(new FloatRow { Param = p, Scrub = scrub, Sweep = sweep, Row = row, Keys = row as KeyframeRow });
            return row;
        }

        private void OnKeyRequested(string paramName, int direction)
        {
            OnUserInteraction();
            var handler = KeyRequested;
            if (handler != null) handler(this, new ParamKeyEventArgs(paramName, direction));
        }

        private ParamRow MakeColorRow(EffectParam p, string hex)
        {
            string label = EffectText.Label(_descriptor, p);
            string description = EffectText.Description(_descriptor, p);
            var swatch = new ColorSwatch { Color = ColorTranslator.FromHtml(hex), AccessibleName = label };
            var row = new ParamRow(label, description, swatch, UiTheme.ButtonWidth, null);
            if (!string.IsNullOrEmpty(description)) { _tips.SetToolTip(row, description); _tips.SetToolTip(swatch, description); }
            swatch.ColorChanged += (s, e) => OnValuesChanged();
            _colorRows.Add(new ColorRow { Param = p, Swatch = swatch, Row = row, Label = row });
            return row;
        }

        /// <summary>
        /// Seçim (@choice) satırı: ≤ 4 seçenekte etiket + altında SegmentedTabs (sekmeler), fazlasında etiket + sağda RoundComboBox.
        /// Seçim sırası (0'dan) parametrenin değeridir.
        /// </summary>
        private Control MakeChoiceRow(EffectParam p, float value)
        {
            string label = EffectText.Label(_descriptor, p);
            string description = EffectText.Description(_descriptor, p);
            int index = ChoiceIndexOf(p, value);
            ParamRow row;
            var cr = new ChoiceRow { Param = p };
            if (p.Choices.Length <= 4)
            {
                var tabs = new SegmentedTabs { AccessibleName = label, Height = UiTheme.ControlHeight };
                for (int i = 0; i < p.Choices.Length; i++) tabs.Items.Add(EffectText.Choice(_descriptor, p, i));
                tabs.SelectedIndex = index;
                tabs.SelectedIndexChanged += (s, e) => { OnUserInteraction(); if (!_binding) ApplyConditions(); OnValuesChanged(); };
                row = new ParamRow(label, description, null, 0, tabs);
                cr.Tabs = tabs;
            }
            else
            {
                var combo = new RoundComboBox { AccessibleName = label };
                for (int i = 0; i < p.Choices.Length; i++) combo.Items.Add(EffectText.Choice(_descriptor, p, i));
                combo.SelectedIndex = index;
                combo.SelectedIndexChanged += (s, e) => { OnUserInteraction(); if (!_binding) ApplyConditions(); OnValuesChanged(); };
                row = new ParamRow(label, description, combo, 0, null);
                cr.Combo = combo;
            }
            if (!string.IsNullOrEmpty(description)) _tips.SetToolTip(row, description);
            cr.Row = row;
            cr.Label = row;
            _choiceRows.Add(cr);
            return row;
        }

        /// <summary>"Gelişmiş ▸" başlık satırı: tıklayınca gelişmiş parametreler açılır/kapanır. Ok, açıkken ▾ olur.</summary>
        internal sealed class AdvancedToggle : Control, IThemeAware
        {
            private bool _open, _hover, _pressed;
            public event EventHandler Toggled;

            public AdvancedToggle()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
                SetStyle(ControlStyles.StandardClick, false);   // Click'i kendi OnMouseUp'ımız tetikler (gerçek fare yolu)
                Dock = DockStyle.Top;
                Height = UiTheme.ControlHeight + UiTheme.Space2;
                Cursor = Cursors.Hand;
                TabStop = true;
                AccessibleName = UiText.T("params.more");
                AccessibleRole = AccessibleRole.PushButton;
            }

            public bool Open { get { return _open; } set { _open = value; Invalidate(); } }
            public void ApplyTheme() { Invalidate(); }

            protected override void OnMouseEnter(EventArgs e) { _hover = true; base.OnMouseEnter(e); Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; base.OnMouseLeave(e); Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) _pressed = true; base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                bool fire = _pressed && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location);
                _pressed = false;
                base.OnMouseUp(e);
                if (fire) { Focus(); var h = Toggled; if (h != null) h(this, EventArgs.Empty); }
            }
            protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Enter || keyData == Keys.Space || base.IsInputKey(keyData); }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; var h = Toggled; if (h != null) h(this, EventArgs.Empty); }
                base.OnKeyDown(e);
            }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(RoundRect.ParentBack(this));
                Color c = _hover || Focused ? UiTheme.Accent : UiTheme.MutedText;
                var line = new Rectangle(0, 0, Width, UiTheme.ControlHeight);
                TextRenderer.DrawText(g, AccessibleName, UiTheme.BoldFont, line, _hover || Focused ? UiTheme.Accent : UiTheme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, _open ? "▾" : "▸", UiTheme.BodyFont, line, c,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
        }

        /// <summary>
        /// Tek satır: tam genişlik kaydırma alanı + (varsa) sağında küçük "Göster" düğmesi; altında satırlar arası boşluk (Space2).
        /// </summary>
        internal sealed class ScrubLine : Control, IThemeContainer
        {
            private readonly ScrubSlider _scrub;
            private readonly Control _side;

            public ScrubLine(ScrubSlider scrub, Control side)
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                         | ControlStyles.ResizeRedraw, true);
                _scrub = scrub;
                _side = side;
                Dock = DockStyle.Top;
                scrub.Stacked = true;
                if (side != null) Controls.Add(side);   // önce eklenen üstte: düğme kaydırıcının üst satırında durur
                Controls.Add(scrub);
                Height = UiTheme.ScrubStackedHeight + UiTheme.Space2;
                AccessibleName = scrub.Label;
            }

            public ScrubSlider Scrub { get { return _scrub; } }

            public void ApplyTheme() { Invalidate(); }

            protected override void OnLayout(LayoutEventArgs levent)
            {
                base.OnLayout(levent);
                _scrub.SetBounds(0, 0, Width, UiTheme.ScrubStackedHeight);
                ScrubSide.Arrange(_scrub, _side, null, null, null, false);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(RoundRect.ParentBack(this));
            }
        }

        // ---------------------------------------------------------------- Zarf kartı

        private void BuildEnvelopeCard()
        {
            _envelopeCard.HeaderText = UiText.T("params.envelopeHeader");
            _envelopeCard.Dock = DockStyle.Top;
            _envelopeCard.Visible = false;

            string attackTip = UiText.T("params.attackTip");
            string attackCurveTip = UiText.T("params.attackCurveTip");
            string decayCurveTip = UiText.T("params.decayCurveTip");
            string holdTip = UiText.T("params.holdTip");
            string decayTip = UiText.T("params.decayTip");
            string holdEndTip = UiText.T("params.holdEndTip");
            string holdCurveTip = UiText.T("params.holdCurveTip");
            string pulseTip = UiText.T("params.pulseTip");
            ConfigureEnvelopeBox(_attack, UiText.T("params.attack"), attackTip, 40);
            ConfigureEnvelopeBox(_hold, UiText.T("params.hold"), holdTip, 0);
            ConfigureEnvelopeBox(_decay, UiText.T("params.decay"), decayTip, 300);

            // Tutma sonu seviyesi (tutma eğrisi): 1 = eski düz tutma
            _holdEnd.Minimum = 0;
            _holdEnd.Maximum = EnvelopeSpec.MaxValue;
            _holdEnd.Step = 0.05;
            _holdEnd.Decimals = 2;
            _holdEnd.Label = UiText.T("params.holdEnd");
            _holdEnd.Description = holdEndTip;
            _holdEnd.DefaultValue = EnvelopeSpec.DefaultHoldEndLevel;
            _holdEnd.Value = EnvelopeSpec.DefaultHoldEndLevel;
            _holdBtn.Curve = _holdCurve;

            // Eski API: dört klasik sönüm eğrisinin sekmesi (kartta GÖRÜNMEZ; kod ve eski testler için kısa yol)
            foreach (string c in Curves) _curve.Items.Add(c);
            _curve.AccessibleName = UiText.T("params.curve");
            _curve.Height = UiTheme.ControlHeight;
            _curve.ItemPainter = DrawCurveIcon;

            // Nabız satırları
            _pulseHz.Minimum = PulseSpec.MinHz;
            _pulseHz.Maximum = PulseSpec.MaxHz;
            _pulseHz.Step = 0.5;
            _pulseHz.Decimals = 1;
            _pulseHz.Unit = "Hz";
            _pulseHz.Label = UiText.T("params.pulseRate");
            _pulseHz.Description = UiText.T("params.pulseRateTip");
            _pulseHz.DefaultValue = PulseSpec.DefaultHz;
            _pulseHz.Value = PulseSpec.DefaultHz;
            _pulseDepth.Minimum = 0;
            _pulseDepth.Maximum = 1;
            _pulseDepth.Step = 0.05;
            _pulseDepth.Decimals = 2;
            _pulseDepth.Label = UiText.T("params.pulseDepth");
            _pulseDepth.Description = UiText.T("params.pulseDepthTip");
            _pulseDepth.DefaultValue = PulseSpec.DefaultDepth;
            _pulseDepth.Value = PulseSpec.DefaultDepth;
            _pulseShape.Items.Add(UiText.T("params.sine"));
            _pulseShape.Items.Add(UiText.T("params.square"));
            _pulseShape.AccessibleName = UiText.T("params.pulseShapeName");
            _pulseShape.Height = UiTheme.ControlHeight;
            _pulseShape.SelectedIndex = 0;
            _pulseOn.Width = UiTheme.ToggleWidth + 2 * (UiTheme.FocusRingWidth + UiTheme.FocusRingGap);

            _attackBtn.Curve = _attackCurve;
            _decayBtn.Curve = _decayCurve;

            var pulseRow = new ParamRow(UiText.T("params.pulse"), pulseTip, _pulseOn, _pulseOn.Width, null);
            var shapeRow = new ParamRow(UiText.T("params.wave"), UiText.T("params.waveTip"), _pulseShape, UiTheme.LabelWidth * 5 / 4, null);
            var hzLine = new ScrubLine(_pulseHz, null);
            var depthLine = new ScrubLine(_pulseDepth, null);
            _pulseRows.Add(hzLine);
            _pulseRows.Add(depthLine);
            _pulseRows.Add(shapeRow);

            _envelopeRows.Add(new ParamRow(string.Empty, null, null, 0, _graph));
            // Eğri düğmesi ms satırının HEMEN ALTINDA kendi satırında (yanında olsa kaydırma alanı 200 px'in altına düşerdi: editör düzen kapısı)
            _envelopeRows.Add(new ScrubLine(_attack, null));
            _envelopeRows.Add(new ParamRow(UiText.T("params.attackCurve"), attackCurveTip, _attackBtn, UiTheme.CurveButtonWidth, null));
            _envelopeRows.Add(new ScrubLine(_hold, null));
            _envelopeRows.Add(new ScrubLine(_holdEnd, null));
            _envelopeRows.Add(new ParamRow(UiText.T("params.holdCurve"), holdCurveTip, _holdBtn, UiTheme.CurveButtonWidth, null));
            _envelopeRows.Add(pulseRow);
            _envelopeRows.Add(hzLine);
            _envelopeRows.Add(depthLine);
            _envelopeRows.Add(shapeRow);
            _envelopeRows.Add(new ScrubLine(_decay, null));
            _envelopeRows.Add(new ParamRow(UiText.T("params.decayCurve"), decayCurveTip, _decayBtn, UiTheme.CurveButtonWidth, null));
            _tips.SetToolTip(pulseRow, pulseTip);
            _tips.SetToolTip(_pulseOn, pulseTip);
            _tips.SetToolTip(_graph, UiText.T("params.graphTip"));

            // Dock = Top: görsel sıranın tersiyle ekle
            for (int i = _envelopeRows.Count - 1; i >= 0; i--) _envelopeCard.Controls.Add(_envelopeRows[i]);
            UpdatePulseRows();

            _attack.ValueChanged += OnEnvelopeChanged;
            _hold.ValueChanged += OnEnvelopeChanged;
            _decay.ValueChanged += OnEnvelopeChanged;
            _holdEnd.ValueChanged += (s, e) => { UpdateHoldCurveEnabled(); OnEnvelopeChanged(s, e); };
            _pulseHz.ValueChanged += OnEnvelopeChanged;
            _pulseDepth.ValueChanged += OnEnvelopeChanged;
            _pulseShape.SelectedIndexChanged += OnEnvelopeChanged;
            _pulseOn.CheckedChanged += (s, e) => { UpdatePulseRows(); OnEnvelopeChanged(s, e); };
            _curve.SelectedIndexChanged += OnLegacyCurveChanged;
            _attackBtn.Click += (s, e) => OpenCurveGallery(true);
            _decayBtn.Click += (s, e) => OpenCurveGallery(false);
            _holdBtn.Click += (s, e) => OpenHoldCurveGallery();
            _holdEnd.InteractionStarted += (s, e) => OnUserInteraction();
            _attack.InteractionStarted += (s, e) => OnUserInteraction();
            _hold.InteractionStarted += (s, e) => OnUserInteraction();
            _decay.InteractionStarted += (s, e) => OnUserInteraction();
            _pulseHz.InteractionStarted += (s, e) => OnUserInteraction();
            _pulseDepth.InteractionStarted += (s, e) => OnUserInteraction();

            // Grafikteki tutamak sürüklenince satırlar ona uyar; panel tek ValuesChanged verir (üç satır ayrı ayrı değil)
            _graph.ValueChanged += (s, e) =>
            {
                _envelopeSync = true;
                try
                {
                    _attack.Value = _graph.AttackMs;
                    _hold.Value = _graph.HoldMs;
                    _decay.Value = _graph.DecayMs;
                }
                finally { _envelopeSync = false; }
                UpdateGraph();   // satır sınırına (60 sn) kırpıldıysa grafik de kırpılsın
                OnValuesChanged();
            };
            _graph.MouseDown += (s, e) => OnUserInteraction();
        }

        /// <summary>Tutma eğrisi düğmesi yalnız "Tutma sonu" 1'den farklıyken etkin (1 iken tutma zaten düz).</summary>
        private void UpdateHoldCurveEnabled()
        {
            _holdBtn.Enabled = _holdEnd.Value != EnvelopeSpec.DefaultHoldEndLevel;
        }

        /// <summary>Nabız kapalıyken Hz / Derinlik / Dalga satırları gizlenir (kart kısalır).</summary>
        private void UpdatePulseRows()
        {
            foreach (Control r in _pulseRows) r.Visible = _pulseOn.Checked;
            _envelopeCard.Height = EnvelopeCardHeight;
            if (_envelopeShown) UpdateContentSize();
        }

        private void OnLegacyCurveChanged(object sender, EventArgs e)
        {
            if (_curveSync || _curve.SelectedIndex < 0 || _curve.SelectedIndex >= Curves.Length) return;
            _decayCurve = Curves[_curve.SelectedIndex];
            _decayBtn.Curve = _decayCurve;
            OnEnvelopeChanged(sender, e);
        }

        /// <summary>Eski sekmeler sönüm eğrisini yansıtır (klasik dört adsa); eğri düğmeleri güncellenir.</summary>
        private void SyncLegacyTabs()
        {
            int idx = Array.IndexOf(Curves, _decayCurve);
            _curveSync = true;
            try { if (idx >= 0) _curve.SelectedIndex = idx; }
            finally { _curveSync = false; }
            _attackBtn.Curve = _attackCurve;
            _decayBtn.Curve = _decayCurve;
            _holdBtn.Curve = _holdCurve;
        }

        /// <summary>
        /// Eğri galerisini düğmenin altında açar (attack: yükseliş, değilse sönüm). Seçim anında panele işlenir (OnEnvelopeChanged yolu);
        /// Bezier tutamağı sürüklenirken her harekette canlı güncellenir.
        /// </summary>
        public EasingPopup OpenCurveGallery(bool attack)
        {
            CloseCurveGallery();
            OnUserInteraction();
            CurveButton anchor = attack ? _attackBtn : _decayBtn;
            _popup = EasingPopup.Open(anchor, attack ? _attackCurve : _decayCurve, (s, e) => SetCurve(attack, e.Name));
            return _popup;
        }

        /// <summary>Tutma eğrisi galerisini açar (yalnız "Tutma sonu" ≠ 1 iken anlamlı).</summary>
        public EasingPopup OpenHoldCurveGallery()
        {
            CloseCurveGallery();
            OnUserInteraction();
            _popup = EasingPopup.Open(_holdBtn, _holdCurve, (s, e) => SetHoldCurve(e.Name));
            return _popup;
        }

        /// <summary>Tutma eğrisini ayarlar; grafiği günceller ve ValuesChanged tetikler.</summary>
        public void SetHoldCurve(string name)
        {
            if (string.IsNullOrEmpty(name) || _holdCurve == name) return;
            _holdCurve = name;
            SyncLegacyTabs();
            OnEnvelopeChanged(this, EventArgs.Empty);
        }

        public void CloseCurveGallery()
        {
            if (_popup != null && !_popup.IsDisposed) _popup.Close();
            _popup = null;
        }

        /// <summary>Yükseliş (attack) ya da sönüm eğrisini ayarlar; grafiği günceller ve ValuesChanged tetikler.</summary>
        public void SetCurve(bool attack, string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (attack) { if (_attackCurve == name) return; _attackCurve = name; }
            else { if (_decayCurve == name) return; _decayCurve = name; }
            SyncLegacyTabs();
            OnEnvelopeChanged(this, EventArgs.Empty);
        }

        private static void ConfigureEnvelopeBox(ScrubSlider box, string name, string tip, int defaultMs)
        {
            box.Minimum = 0;
            box.Maximum = MaxEnvelopeMs;
            box.SoftMaximum = EnvelopeSoftMaxMs;
            box.Step = EnvelopeStepMs;
            box.IsInteger = true;
            box.Unit = EnvelopeUnit;
            box.Label = name;
            box.Description = tip;
            box.DefaultValue = defaultMs;
        }

        private void OnEnvelopeChanged(object sender, EventArgs e)
        {
            if (_envelopeSync) return;
            UpdateGraph();
            OnValuesChanged();
        }

        private void UpdateGraph()
        {
            PulseSpec pulse = _pulseOn.Checked
                ? new PulseSpec { Hz = _pulseHz.Value, Depth = _pulseDepth.Value, Shape = PulseSpec.Shapes[Math.Max(0, _pulseShape.SelectedIndex)] }
                : null;
            _graph.SetEnvelope((int)_attack.Value, (int)_hold.Value, (int)_decay.Value, _decayCurve, _attackCurve, pulse, _holdEnd.Value, _holdCurve);
        }

        /// <summary>
        /// ESKİ SEKMELER için eğri resmi: o eğriyle tepeden sıfıra iniş (motorun EnvelopeSpec.Evaluate'iyle örneklenir —
        /// hapın içindeki şekil, videoda efektin söneceği şekildir). exp hızlı düşüp uzar, linear düz iner, bounce seker.
        /// </summary>
        private static void DrawCurveIcon(Graphics g, int index, Rectangle r, Color color)
        {
            var spec = new EnvelopeSpec { AttackMs = 0, HoldMs = 0, DecayMs = 100, Curve = Curves[index] };
            const int samples = 24;
            var pts = new PointF[samples];
            for (int i = 0; i < samples; i++)
            {
                double ms = 100.0 * i / (samples - 1);
                double v = Math.Max(0, Math.Min(1, spec.Evaluate(ms)));
                pts[i] = new PointF(r.Left + (float)(ms / 100.0 * (r.Width - 1)), r.Bottom - 1 - (float)(v * (r.Height - 2)));
            }
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(color, UiTheme.InputFocusBorderWidth) { LineJoin = LineJoin.Round }) g.DrawLines(pen, pts);
            g.SmoothingMode = old;
        }

        // ---------------------------------------------------------------- Boyut

        /// <summary>İçerik yüksekliğine göre kaydırma alanını (ya da FitToContent'te panelin kendisini) ayarlar ve haber verir.</summary>
        private void UpdateContentSize()
        {
            if (!_envelopeExternal) _envelopeCard.Height = EnvelopeCardHeight;   // dışarıdaysa yüksekliği (daraltma dahil) kapsayıcı verir
            if (_fitToContent)
            {
                AutoScrollMinSize = Size.Empty;
                if (Height != ContentHeight) Height = ContentHeight;
            }
            else
            {
                AutoScrollMinSize = new Size(0, ContentHeight);
            }
            var handler = ContentHeightChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        /// <summary>
        /// Panel kendi başına boyanmış olabilir (Apply: zemin = Background); bir karta/forma konunca zemini ebeveyninden alsın
        /// (kartın içinde kart zemini, formda form zemini) — tema değişince de ebeveynin rolünü izler.
        /// </summary>
        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            if (Parent != null) ResetBackColor();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { CloseCurveGallery(); _tips.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
