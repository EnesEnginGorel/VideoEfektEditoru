using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.UI.Controls;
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
        private const string SweepTip = "Göster: değeri en küçükten en büyüğe kendisi gezdirir (yeniden bas / Esc: dur)";
        private const string SweepStopTip = "Göstermeyi durdur (Esc)";

        private sealed class FloatRow
        {
            public EffectParam Param;
            public ScrubSlider Scrub;
            public IconButton Sweep;
            public Control Row;
        }

        private sealed class ColorRow
        {
            public EffectParam Param;
            public ColorSwatch Swatch;
            public ParamRow Row;
        }

        private readonly ToolTip _tips = new ToolTip();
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
        private readonly CurveButton _attackBtn = new CurveButton { Caption = "Yükseliş eğrisi" };
        private readonly CurveButton _decayBtn = new CurveButton { Caption = "Sönüm eğrisi" };
        private readonly ScrubSlider _holdEnd = new ScrubSlider();
        private readonly CurveButton _holdBtn = new CurveButton { Caption = "Tutma eğrisi" };
        private readonly ToggleSwitch _pulseOn = new ToggleSwitch { AccessibleName = "Nabız" };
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

        /// <summary>Kullanıcı herhangi bir değeri değiştirince (kaydırıcı sürüklerken de) tetiklenir.</summary>
        public event EventHandler ValuesChanged;

        /// <summary>İçeriğin yüksekliği değişti (Bind sonrası): FitToContent kullanan kapsayıcı kartı yeniden ölçer.</summary>
        public event EventHandler ContentHeightChanged;

        /// <summary>Bir satırın "Göster" düğmesine basıldı (SweepButtons açıkken).</summary>
        public event EventHandler<ParamSweepRequestEventArgs> SweepRequested;

        /// <summary>Kullanıcı bir satıra dokundu (fare basıldı, yazma kipi, tuş): süren gösterim durmalı.</summary>
        public event EventHandler UserInteraction;

        public ParamPanel()
        {
            UiTheme.Apply(this);
            AutoScroll = true;
            HoverWheel.Register(this);   // imleç panelin üstündeyken tekerlek, odak başka yerde olsa da panele gelir

            BuildEnvelopeCard();
            Controls.Add(_envelopeCard);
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
            foreach (var r in _colorRows) if (r.Param.Name == paramName) return r.Row.LabelText;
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
                foreach (var b in _blocks) h += b.Height;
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
                if (signature == _signature && _blocks.Count == descriptor.Params.Count) UpdateRows(pv);   // aynı şema: yerinde güncelle (titreme yok)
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
            foreach (var r in _floatRows) ps[r.Param.Name] = (float)r.Scrub.Value;
            foreach (var r in _colorRows) ps[r.Param.Name] = r.Swatch.Hex;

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
            foreach (var p in d.Params)
                sb.Append(p.Name).Append('|').Append(p.Type).Append('|').Append(p.Label).Append('|').Append(p.Unit).Append('|')
                  .Append(p.Min.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(p.Max.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                  .Append(p.Default.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(p.DefaultColor).Append(';');
            return sb.ToString();
        }

        private void UpdateRows(PresetValues pv)
        {
            foreach (var r in _floatRows)
                r.Scrub.Value = pv.Floats.ContainsKey(r.Param.Name) ? pv.Floats[r.Param.Name] : (float)r.Param.Default;
            foreach (var r in _colorRows)
                r.Swatch.Color = ColorTranslator.FromHtml(pv.Colors.ContainsKey(r.Param.Name) ? pv.Colors[r.Param.Name] : r.Param.DefaultColor);
        }

        private void RebuildRows(EffectDescriptor descriptor, PresetValues pv)
        {
            ClearRows();
            var built = new List<Control>();
            foreach (var p in descriptor.Params)
            {
                if (p.Type == "color") built.Add(MakeColorRow(p, pv.Colors.ContainsKey(p.Name) ? pv.Colors[p.Name] : p.DefaultColor));
                else built.Add(MakeFloatRow(p, pv.Floats.ContainsKey(p.Name) ? pv.Floats[p.Name] : (float)p.Default));
            }
            _blocks.AddRange(built);
            // Dock = Top: SON eklenen en üstte durur → görsel sıranın tersiyle ekle (zarf kartı daha önce eklendiği için altta kalır)
            for (int i = built.Count - 1; i >= 0; i--) Controls.Add(built[i]);
            _signature = SignatureOf(descriptor);
        }

        private void ClearRows()
        {
            foreach (var b in _blocks)
            {
                Controls.Remove(b);
                b.Dispose();
            }
            _blocks.Clear();
            _floatRows.Clear();
            _colorRows.Clear();
        }

        /// <summary>
        /// Etiket sonundaki " (birim)" parçasını etiketten atar ve birim olarak döndürür ("Genlik (px)" → "Genlik" + "px").
        /// Birim yalnız değerin yanında görünür; etikette tekrarlanmaz. Boşluk içeren parantez (açıklama) birim sayılmaz.
        /// </summary>
        internal static void SplitUnit(EffectParam p, out string label, out string unit)
        {
            label = string.IsNullOrEmpty(p.Label) ? p.Name : p.Label;
            unit = p.Unit ?? string.Empty;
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
            SplitUnit(p, out label, out unit);

            double range = p.Max - p.Min;
            var scrub = new ScrubSlider
            {
                Label = label,
                Description = (p.Description ?? string.Empty) + " (varsayılan " + p.Default.ToString("0.###", CultureInfo.InvariantCulture) + ")",
                Unit = unit,
                Decimals = range >= 10 ? 2 : 3,
                Minimum = p.Min,
                Maximum = Math.Max(p.Min, p.Max),
                Step = range > 0 ? range / 100.0 : 1,
                DefaultValue = p.Default,
                Enabled = range > 0
            };
            scrub.Value = value;

            IconButton sweep = null;
            if (_sweepButtons)
            {
                sweep = new IconButton { Small = true, Glyph = IconGlyphs.Sweep, ToolTipText = SweepTip, TabStop = false, Enabled = range > 0 };
                sweep.Click += (s, e) =>
                {
                    var handler = SweepRequested;
                    if (handler != null) handler(this, new ParamSweepRequestEventArgs(p.Name, p.Min, Math.Max(p.Min, p.Max)));
                };
            }

            var row = new ScrubLine(scrub, sweep);
            scrub.ValueChanged += (s, e) => OnValuesChanged();
            scrub.InteractionStarted += (s, e) => OnUserInteraction();

            _floatRows.Add(new FloatRow { Param = p, Scrub = scrub, Sweep = sweep, Row = row });
            return row;
        }

        private ParamRow MakeColorRow(EffectParam p, string hex)
        {
            string label = string.IsNullOrEmpty(p.Label) ? p.Name : p.Label;
            var swatch = new ColorSwatch { Color = ColorTranslator.FromHtml(hex), AccessibleName = label };
            var row = new ParamRow(label, p.Description, swatch, UiTheme.ButtonWidth, null);
            if (!string.IsNullOrEmpty(p.Description)) { _tips.SetToolTip(row, p.Description); _tips.SetToolTip(swatch, p.Description); }
            swatch.ColorChanged += (s, e) => OnValuesChanged();
            _colorRows.Add(new ColorRow { Param = p, Swatch = swatch, Row = row });
            return row;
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
                Controls.Add(scrub);
                if (side != null) Controls.Add(side);
                Height = UiTheme.ScrubHeight + UiTheme.Space2;
                AccessibleName = scrub.Label;
            }

            public ScrubSlider Scrub { get { return _scrub; } }

            public void ApplyTheme() { Invalidate(); }

            protected override void OnLayout(LayoutEventArgs levent)
            {
                base.OnLayout(levent);
                int sideW = _side != null ? _side.Width + UiTheme.Space1 : 0;
                _scrub.SetBounds(0, 0, Math.Max(0, Width - sideW), UiTheme.ScrubHeight);
                if (_side != null) _side.Location = new Point(Width - _side.Width, (UiTheme.ScrubHeight - _side.Height) / 2);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(RoundRect.ParentBack(this));
            }
        }

        // ---------------------------------------------------------------- Zarf kartı

        private void BuildEnvelopeCard()
        {
            _envelopeCard.HeaderText = "Zarf (ne zaman, ne kadar güçlü)";
            _envelopeCard.Dock = DockStyle.Top;
            _envelopeCard.Visible = false;

            const string attackTip = "Efektin sıfırdan tepeye çıkma süresi (ms).";
            const string attackCurveTip = "Yükseliş eğrisi: tepeye nasıl çıkar? (in = yavaş başlar, out = yavaş biter; tıkla: galeri)";
            const string decayCurveTip = "Sönüm eğrisi: tepeden nasıl iner? (exp = hızlı düşüp uzun kuyruk; tıkla: galeri)";
            const string holdTip = "Tepe değerde kalma süresi (ms).";
            const string decayTip = "Tepeden sıfıra inme süresi (ms).";
            const string holdEndTip = "Tutmanın sonundaki güç (0–1,25). 1 = tutma boyunca düz tepe; 0,5 = tutma 1'den 0,5'e iner, sönüm oradan başlar.";
            const string holdCurveTip = "Tutma eğrisi: güç 1'den 'Tutma sonu' seviyesine nasıl gider? (Tutma sonu 1 iken etkisiz; tıkla: galeri)";
            const string pulseTip = "Nabız: tutma sırasında efekt tepede düz durmak yerine gidip gelir (titreşir).";
            ConfigureEnvelopeBox(_attack, "Yükseliş", attackTip, 40);
            ConfigureEnvelopeBox(_hold, "Tutma", holdTip, 0);
            ConfigureEnvelopeBox(_decay, "Sönüm", decayTip, 300);

            // Tutma sonu seviyesi (tutma eğrisi): 1 = eski düz tutma
            _holdEnd.Minimum = 0;
            _holdEnd.Maximum = EnvelopeSpec.MaxValue;
            _holdEnd.Step = 0.05;
            _holdEnd.Decimals = 2;
            _holdEnd.Label = "Tutma sonu";
            _holdEnd.Description = holdEndTip;
            _holdEnd.DefaultValue = EnvelopeSpec.DefaultHoldEndLevel;
            _holdEnd.Value = EnvelopeSpec.DefaultHoldEndLevel;
            _holdBtn.Curve = _holdCurve;

            // Eski API: dört klasik sönüm eğrisinin sekmesi (kartta GÖRÜNMEZ; kod ve eski testler için kısa yol)
            foreach (string c in Curves) _curve.Items.Add(c);
            _curve.AccessibleName = "Eğri";
            _curve.Height = UiTheme.ControlHeight;
            _curve.ItemPainter = DrawCurveIcon;

            // Nabız satırları
            _pulseHz.Minimum = PulseSpec.MinHz;
            _pulseHz.Maximum = PulseSpec.MaxHz;
            _pulseHz.Step = 0.5;
            _pulseHz.Decimals = 1;
            _pulseHz.Unit = "Hz";
            _pulseHz.Label = "Hız";
            _pulseHz.Description = "Saniyedeki nabız sayısı (0,5–15). 30 kare/sn'de 15 Hz'den hızlısı görünmez: kareler arasına düşer (Nyquist).";
            _pulseHz.DefaultValue = PulseSpec.DefaultHz;
            _pulseHz.Value = PulseSpec.DefaultHz;
            _pulseDepth.Minimum = 0;
            _pulseDepth.Maximum = 1;
            _pulseDepth.Step = 0.05;
            _pulseDepth.Decimals = 2;
            _pulseDepth.Label = "Derinlik";
            _pulseDepth.Description = "Nabzın ne kadar derine indiği: 0 = hiç, 1 = tamamen sönüp yanar.";
            _pulseDepth.DefaultValue = PulseSpec.DefaultDepth;
            _pulseDepth.Value = PulseSpec.DefaultDepth;
            _pulseShape.Items.Add("Sinüs");
            _pulseShape.Items.Add("Kare");
            _pulseShape.AccessibleName = "Nabız dalga şekli";
            _pulseShape.Height = UiTheme.ControlHeight;
            _pulseShape.SelectedIndex = 0;
            _pulseOn.Width = UiTheme.ToggleWidth + 2 * (UiTheme.FocusRingWidth + UiTheme.FocusRingGap);

            _attackBtn.Curve = _attackCurve;
            _decayBtn.Curve = _decayCurve;

            var pulseRow = new ParamRow("Nabız", pulseTip, _pulseOn, _pulseOn.Width, null);
            var shapeRow = new ParamRow("Dalga", "Sinüs = yumuşak gidip gelir; Kare = yanıp söner.", _pulseShape, UiTheme.LabelWidth * 5 / 4, null);
            var hzLine = new ScrubLine(_pulseHz, null);
            var depthLine = new ScrubLine(_pulseDepth, null);
            _pulseRows.Add(hzLine);
            _pulseRows.Add(depthLine);
            _pulseRows.Add(shapeRow);

            _envelopeRows.Add(new ParamRow(string.Empty, null, null, 0, _graph));
            // Eğri düğmesi ms satırının HEMEN ALTINDA kendi satırında (yanında olsa kaydırma alanı 200 px'in altına düşerdi: editör düzen kapısı)
            _envelopeRows.Add(new ScrubLine(_attack, null));
            _envelopeRows.Add(new ParamRow("Yükseliş eğrisi", attackCurveTip, _attackBtn, UiTheme.CurveButtonWidth, null));
            _envelopeRows.Add(new ScrubLine(_hold, null));
            _envelopeRows.Add(new ScrubLine(_holdEnd, null));
            _envelopeRows.Add(new ParamRow("Tutma eğrisi", holdCurveTip, _holdBtn, UiTheme.CurveButtonWidth, null));
            _envelopeRows.Add(pulseRow);
            _envelopeRows.Add(hzLine);
            _envelopeRows.Add(depthLine);
            _envelopeRows.Add(shapeRow);
            _envelopeRows.Add(new ScrubLine(_decay, null));
            _envelopeRows.Add(new ParamRow("Sönüm eğrisi", decayCurveTip, _decayBtn, UiTheme.CurveButtonWidth, null));
            _tips.SetToolTip(pulseRow, pulseTip);
            _tips.SetToolTip(_pulseOn, pulseTip);
            _tips.SetToolTip(_graph, "Noktaları yatay sürükle: yükseliş, tutma, sönüm (Shift: ince).");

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
