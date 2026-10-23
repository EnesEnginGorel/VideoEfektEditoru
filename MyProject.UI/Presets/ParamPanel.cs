using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// Bir efektin parametre paneli. Satırlar efektin ŞEMASINDAN (EffectDescriptor) otomatik kurulur: efekt dosyasına
    /// yeni parametre yazılınca ekran koduna dokunmak gerekmez. DB ve BLL bilmez; preset ekranı da editör de kullanır.
    /// Her parametre bir blok: üstte etiket + değer kutusu (NumberBox, birim kutuda), altında tam genişlik kaydırıcı.
    /// Altta "Zarf" kartı: zarf grafiği + yükseliş / tutma / sönüm + eğri seçimi.
    /// Değer biçimi: {"schemaVersion":1,"params":{ad: sayı | "#RRGGBB"},"envelope":{attackMs,holdMs,decayMs,curve}}
    /// </summary>
    public class ParamPanel : UserControl
    {
        private const int MaxEnvelopeMs = 60000;
        private const int EnvelopeStepMs = 10;
        private const string EnvelopeUnit = "ms";
        /// <summary>Geçerli sönüm eğrileri (motorun EnvelopeSpec.Evaluate'i bunları tanır; sıra SegmentedTabs sırasıdır).</summary>
        private static readonly string[] Curves = { "exp", "linear", "smooth", "bounce" };

        private sealed class FloatRow
        {
            public EffectParam Param;
            public ModernSlider Slider;
            public NumberBox Number;
            public ParamRow Row;
        }

        private sealed class ColorRow
        {
            public EffectParam Param;
            public ColorSwatch Swatch;
            public ParamRow Row;
        }

        private readonly ToolTip _tips = new ToolTip();
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();
        private readonly List<FloatRow> _floatRows = new List<FloatRow>();
        private readonly List<ColorRow> _colorRows = new List<ColorRow>();
        private readonly List<ParamRow> _blocks = new List<ParamRow>();      // şu an panelde olan parametre blokları (görsel sırayla)
        private readonly List<ParamRow> _envelopeRows = new List<ParamRow>();

        // Zarf bölümü kalıcıdır (Bind yalnız değerlerini günceller)
        private readonly CardPanel _envelopeCard = new CardPanel();
        private readonly EnvelopeGraph _graph = new EnvelopeGraph();
        private readonly NumberBox _attack = new NumberBox();
        private readonly NumberBox _hold = new NumberBox();
        private readonly NumberBox _decay = new NumberBox();
        private readonly SegmentedTabs _curve = new SegmentedTabs();

        private EffectDescriptor _descriptor;
        private string _signature = string.Empty;
        private bool _binding;
        private bool _envelopeExternal;
        private bool _fitToContent;
        private bool _envelopeShown;     // Bind edildi mi (Control.Visible üst gizliyken false döner; yükseklik hesabı kendi bayrağını kullanır)
        private Action _menuAction;

        /// <summary>Kullanıcı herhangi bir değeri değiştirince (kaydırıcı sürüklerken de) tetiklenir.</summary>
        public event EventHandler ValuesChanged;

        /// <summary>İçeriğin yüksekliği değişti (Bind sonrası): FitToContent kullanan kapsayıcı kartı yeniden ölçer.</summary>
        public event EventHandler ContentHeightChanged;

        public ParamPanel()
        {
            UiTheme.Apply(this);
            AutoScroll = true;

            var reset = new ToolStripMenuItem("Varsayılana dön");
            reset.Click += (s, e) => { var a = _menuAction; if (a != null) a(); };
            _menu.Items.Add(reset);
            ThemeToolStripRenderer.Style(_menu);

            BuildEnvelopeCard();
            Controls.Add(_envelopeCard);
        }

        // ---------------------------------------------------------------- Dış yüz

        /// <summary>Kurulu parametre (float) satırı sayısı.</summary>
        public int FloatRowCount { get { return _floatRows.Count; } }

        /// <summary>Kurulu renk satırı sayısı.</summary>
        public int ColorRowCount { get { return _colorRows.Count; } }

        /// <summary>Bir float parametrenin sayı kutusu (yoksa null) — test ve dış kullanım için.</summary>
        public NumberBox GetNumeric(string paramName)
        {
            foreach (var r in _floatRows) if (r.Param.Name == paramName) return r.Number;
            return null;
        }

        /// <summary>Bir float parametrenin kaydırıcısı (yoksa null).</summary>
        public ModernSlider GetSlider(string paramName)
        {
            foreach (var r in _floatRows) if (r.Param.Name == paramName) return r.Slider;
            return null;
        }

        /// <summary>Bir parametre bloğunda ekranda görünen etiket (birimsiz; yoksa null).</summary>
        public string GetLabelText(string paramName)
        {
            foreach (var r in _floatRows) if (r.Param.Name == paramName) return r.Row.LabelText;
            foreach (var r in _colorRows) if (r.Param.Name == paramName) return r.Row.LabelText;
            return null;
        }

        /// <summary>Bir renk parametresinin seçicisi (yoksa null).</summary>
        public ColorSwatch GetSwatch(string paramName)
        {
            foreach (var r in _colorRows) if (r.Param.Name == paramName) return r.Swatch;
            return null;
        }

        public NumberBox AttackBox { get { return _attack; } }
        public NumberBox HoldBox { get { return _hold; } }
        public NumberBox DecayBox { get { return _decay; } }
        public SegmentedTabs CurveTabs { get { return _curve; } }
        public EnvelopeGraph Graph { get { return _graph; } }

        /// <summary>Zarf kartı. EnvelopeExternal iken kapsayıcı (ItemInspector) onu kendi yerine koyar.</summary>
        public CardPanel EnvelopeCard { get { return _envelopeCard; } }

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
            foreach (var r in _floatRows) ps[r.Param.Name] = (float)r.Number.Value;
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

        // ---------------------------------------------------------------- Parametre blokları

        private static string SignatureOf(EffectDescriptor d)
        {
            var sb = new StringBuilder();
            foreach (var p in d.Params)
                sb.Append(p.Name).Append('|').Append(p.Type).Append('|').Append(p.Label).Append('|').Append(p.Unit).Append('|')
                  .Append(p.Min.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(p.Max.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                  .Append(p.Default.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(p.DefaultColor).Append(';');
            return sb.ToString();
        }

        private void UpdateRows(PresetValues pv)
        {
            foreach (var r in _floatRows)
            {
                decimal v = Clamp((decimal)(pv.Floats.ContainsKey(r.Param.Name) ? pv.Floats[r.Param.Name] : (float)r.Param.Default), r.Number.Minimum, r.Number.Maximum);
                r.Number.Value = v;
                r.Slider.Value = (double)r.Number.Value;
            }
            foreach (var r in _colorRows)
                r.Swatch.Color = ColorTranslator.FromHtml(pv.Colors.ContainsKey(r.Param.Name) ? pv.Colors[r.Param.Name] : r.Param.DefaultColor);
        }

        private void RebuildRows(EffectDescriptor descriptor, PresetValues pv)
        {
            ClearRows();
            var built = new List<ParamRow>();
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
        /// Birim yalnız sayı kutusunda görünür; etikette tekrarlanmaz. Boşluk içeren parantez (açıklama) birim sayılmaz.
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

        private ParamRow MakeFloatRow(EffectParam p, float value)
        {
            string label, unit;
            SplitUnit(p, out label, out unit);

            double range = p.Max - p.Min;
            int places = range >= 10 ? 2 : 3;
            var num = new NumberBox
            {
                DecimalPlaces = places,
                Minimum = (decimal)p.Min,
                Maximum = (decimal)p.Max,
                Increment = range > 0 ? (decimal)(range / 100.0) : 1m,
                Unit = unit,
                AccessibleName = label
            };
            num.Value = Clamp((decimal)value, num.Minimum, num.Maximum);

            var slider = new ModernSlider
            {
                Minimum = p.Min,
                Maximum = Math.Max(p.Min, p.Max),
                SmallStep = range > 0 ? range / 100.0 : 1,
                LargeStep = range > 0 ? range / 10.0 : 1,
                DefaultValue = p.Default,
                Enabled = range > 0,
                AccessibleName = label,
                Value = (double)num.Value
            };

            var row = new ParamRow(label, p.Description, num, ParamRow.EditorWidth(unit), slider);
            string tip = (p.Description ?? string.Empty);
            if (tip.Length > 0)
            {
                _tips.SetToolTip(row, tip);
                _tips.SetToolTip(num, tip);
                _tips.SetToolTip(slider, tip + " (çift tık / sağ tık: varsayılan " + p.Default.ToString("0.###", CultureInfo.InvariantCulture) + ")");
            }

            var fr = new FloatRow { Param = p, Slider = slider, Number = num, Row = row };
            bool syncing = false;
            slider.ValueChanged += (s, e) =>
            {
                if (syncing || _binding) return;
                syncing = true;
                decimal before = num.Value;
                try { num.Value = Clamp(Math.Round((decimal)slider.Value, places), num.Minimum, num.Maximum); }
                finally { syncing = false; }
                if (num.Value != before) OnValuesChanged();
            };
            num.ValueChanged += (s, e) =>
            {
                if (syncing || _binding) return;
                syncing = true;
                try { slider.Value = (double)num.Value; }
                finally { syncing = false; }
                OnValuesChanged();
            };

            // Sağ tık: "Varsayılana dön" (çift tık ModernSlider'ın kendi işi)
            Action resetOne = () => { num.Value = Clamp((decimal)p.Default, num.Minimum, num.Maximum); };
            MouseEventHandler rightClick = (s, e) => { if (e.Button == MouseButtons.Right) ShowResetMenu((Control)s, e.Location, resetOne); };
            slider.MouseUp += rightClick;
            row.MouseUp += rightClick;

            _floatRows.Add(fr);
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

        private void ShowResetMenu(Control owner, Point at, Action action)
        {
            _menuAction = action;
            _menu.Show(owner, at);
        }

        private static decimal Clamp(decimal v, decimal min, decimal max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        // ---------------------------------------------------------------- Zarf kartı

        private void BuildEnvelopeCard()
        {
            _envelopeCard.HeaderText = "Zarf (ne zaman, ne kadar güçlü)";
            _envelopeCard.Dock = DockStyle.Top;
            _envelopeCard.Visible = false;

            ConfigureEnvelopeBox(_attack, "Yükseliş");
            ConfigureEnvelopeBox(_hold, "Tutma");
            ConfigureEnvelopeBox(_decay, "Sönüm");
            foreach (string c in Curves) _curve.Items.Add(c);
            _curve.AccessibleName = "Eğri";
            _curve.Height = UiTheme.ControlHeight;

            const string attackTip = "Efektin sıfırdan tepeye çıkma süresi (ms).";
            const string holdTip = "Tepe değerde kalma süresi (ms).";
            const string decayTip = "Tepeden sıfıra inme süresi (ms).";
            const string curveTip = "Sönüm eğrisi: exp = hızlı düşüp uzun kuyruk, linear = düz, smooth = yumuşak, bounce = sekme.";

            _envelopeRows.Add(new ParamRow(string.Empty, null, null, 0, _graph));
            _envelopeRows.Add(MakeEnvelopeRow("Yükseliş", attackTip, _attack));
            _envelopeRows.Add(MakeEnvelopeRow("Tutma", holdTip, _hold));
            _envelopeRows.Add(MakeEnvelopeRow("Sönüm", decayTip, _decay));
            var curveRow = new ParamRow("Eğri", curveTip, null, 0, _curve);
            _tips.SetToolTip(curveRow, curveTip);
            _tips.SetToolTip(_curve, curveTip);
            _envelopeRows.Add(curveRow);

            // Dock = Top: görsel sıranın tersiyle ekle
            for (int i = _envelopeRows.Count - 1; i >= 0; i--) _envelopeCard.Controls.Add(_envelopeRows[i]);
            _envelopeCard.Height = EnvelopeCardHeight;

            _attack.ValueChanged += OnEnvelopeChanged;
            _hold.ValueChanged += OnEnvelopeChanged;
            _decay.ValueChanged += OnEnvelopeChanged;
            _curve.SelectedIndexChanged += OnEnvelopeChanged;
        }

        private static void ConfigureEnvelopeBox(NumberBox box, string name)
        {
            box.Minimum = 0;
            box.Maximum = MaxEnvelopeMs;
            box.Increment = EnvelopeStepMs;
            box.DecimalPlaces = 0;
            box.Unit = EnvelopeUnit;
            box.AccessibleName = name;
        }

        private ParamRow MakeEnvelopeRow(string label, string tip, NumberBox box)
        {
            var row = new ParamRow(label, tip, box, ParamRow.EditorWidth(EnvelopeUnit), null);
            _tips.SetToolTip(row, tip);
            _tips.SetToolTip(box, tip);
            return row;
        }

        private void OnEnvelopeChanged(object sender, EventArgs e)
        {
            UpdateGraph();
            OnValuesChanged();
        }

        private void UpdateGraph()
        {
            _graph.SetEnvelope((int)_attack.Value, (int)_hold.Value, (int)_decay.Value, Curves[Math.Max(0, _curve.SelectedIndex)]);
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
            if (disposing) { _tips.Dispose(); _menu.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
