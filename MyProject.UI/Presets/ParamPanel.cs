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
    /// Değer biçimi: {"schemaVersion":1,"params":{ad: sayı | "#RRGGBB"},"envelope":{attackMs,holdMs,decayMs,curve}}
    /// </summary>
    public class ParamPanel : UserControl
    {
        private const int MaxEnvelopeMs = 60000;
        private const int EnvelopeSoftMaxMs = 2000;   // satırı uçtan uca sürüklemek 0–2 sn'yi gezer (yazarak 60 sn'ye kadar)
        private const int EnvelopeStepMs = 10;
        private const string EnvelopeUnit = "ms";
        /// <summary>Geçerli sönüm eğrileri (motorun EnvelopeSpec.Evaluate'i bunları tanır; sıra SegmentedTabs sırasıdır).</summary>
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
        private readonly SegmentedTabs _curve = new SegmentedTabs();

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
        public SegmentedTabs CurveTabs { get { return _curve; } }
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
                foreach (var r in _envelopeRows) h += r.Height;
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
                int idx = Array.IndexOf(Curves, env.Curve);
                _curve.SelectedIndex = idx >= 0 ? idx : 0;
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
                env["curve"] = Curves[Math.Max(0, _curve.SelectedIndex)];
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
            private readonly IconButton _side;

            public ScrubLine(ScrubSlider scrub, IconButton side)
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
            const string holdTip = "Tepe değerde kalma süresi (ms).";
            const string decayTip = "Tepeden sıfıra inme süresi (ms).";
            const string curveTip = "Sönüm eğrisi: exp = hızlı düşüp uzun kuyruk, linear = düz, smooth = yumuşak, bounce = sekme.";
            ConfigureEnvelopeBox(_attack, "Yükseliş", attackTip, 40);
            ConfigureEnvelopeBox(_hold, "Tutma", holdTip, 0);
            ConfigureEnvelopeBox(_decay, "Sönüm", decayTip, 300);
            foreach (string c in Curves) _curve.Items.Add(c);
            _curve.AccessibleName = "Eğri";
            _curve.Height = UiTheme.ControlHeight;
            _curve.ItemPainter = DrawCurveIcon;

            _envelopeRows.Add(new ParamRow(string.Empty, null, null, 0, _graph));
            _envelopeRows.Add(new ScrubLine(_attack, null));
            _envelopeRows.Add(new ScrubLine(_hold, null));
            _envelopeRows.Add(new ScrubLine(_decay, null));
            var curveRow = new ParamRow("Eğri", curveTip, null, 0, _curve);
            _tips.SetToolTip(curveRow, curveTip);
            _tips.SetToolTip(_curve, curveTip);
            _tips.SetToolTip(_graph, "Noktaları yatay sürükle: yükseliş, tutma, sönüm (Shift: ince).");
            _envelopeRows.Add(curveRow);

            // Dock = Top: görsel sıranın tersiyle ekle
            for (int i = _envelopeRows.Count - 1; i >= 0; i--) _envelopeCard.Controls.Add(_envelopeRows[i]);
            _envelopeCard.Height = EnvelopeCardHeight;

            _attack.ValueChanged += OnEnvelopeChanged;
            _hold.ValueChanged += OnEnvelopeChanged;
            _decay.ValueChanged += OnEnvelopeChanged;
            _curve.SelectedIndexChanged += OnEnvelopeChanged;
            _attack.InteractionStarted += (s, e) => OnUserInteraction();
            _hold.InteractionStarted += (s, e) => OnUserInteraction();
            _decay.InteractionStarted += (s, e) => OnUserInteraction();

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
            _graph.SetEnvelope((int)_attack.Value, (int)_hold.Value, (int)_decay.Value, Curves[Math.Max(0, _curve.SelectedIndex)]);
        }

        /// <summary>
        /// Eğri seçeneğinin minik çizimi: o eğriyle tepeden sıfıra iniş (motorun EnvelopeSpec.Evaluate'iyle örneklenir —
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
            if (disposing) _tips.Dispose();
            base.Dispose(disposing);
        }
    }
}
