using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// Bir efektin parametre paneli. Satırlar efektin ŞEMASINDAN (EffectDescriptor) otomatik kurulur: efekt dosyasına
    /// yeni parametre yazılınca ekran koduna dokunmak gerekmez. DB ve BLL bilmez; preset ekranı da editör de kullanır.
    /// Değer biçimi: {"schemaVersion":1,"params":{ad: sayı | "#RRGGBB"},"envelope":{attackMs,holdMs,decayMs,curve}}
    /// </summary>
    public class ParamPanel : UserControl
    {
        /// <summary>TrackBar adım sayısı: kaydırıcı min..max aralığını bu kadar parçaya böler.</summary>
        private const int TrackSteps = 1000;
        private const int MaxEnvelopeMs = 60000;
        private const int EnvelopeStepMs = 10;
        private static readonly string[] Curves = { "exp", "linear", "smooth", "bounce" };

        private sealed class FloatRow
        {
            public EffectParam Param;
            public TrackBar Track;
            public NumericUpDown Numeric;
        }

        private sealed class ColorRow
        {
            public EffectParam Param;
            public Label Swatch;
            public Label HexLabel;
            public string Hex;
        }

        private readonly TableLayoutPanel _table = new TableLayoutPanel();
        private readonly ToolTip _tips = new ToolTip();
        private readonly List<FloatRow> _floatRows = new List<FloatRow>();
        private readonly List<ColorRow> _colorRows = new List<ColorRow>();
        private NumericUpDown _attack, _hold, _decay;
        private ComboBox _curve;
        private EffectDescriptor _descriptor;
        private bool _binding;

        /// <summary>Dar panelde sayı kutusunun/düğmenin sabit genişliği (düğme genişliğinin dörtte üçü).</summary>
        private static readonly int NarrowFieldWidth = UiTheme.ButtonWidth * 3 / 4;
        /// <summary>Kaydırıcıya tanınan en az genişlik: panel LabelWidth + bu değerden darsa satırlar iki satıra bölünür.</summary>
        private const int MinTrackWidth = 260;
        private bool _narrow;
        private int _rowCursor;

        /// <summary>Kullanıcı herhangi bir değeri değiştirince (kaydırıcı sürüklerken de) tetiklenir.</summary>
        public event EventHandler ValuesChanged;

        public ParamPanel()
        {
            UiTheme.Apply(this);
            AutoScroll = true;

            _table.ColumnCount = 3;
            _table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.LabelWidth));
            _table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ButtonWidth));
            _table.Dock = DockStyle.Top;
            _table.AutoSize = true;
            _table.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Controls.Add(_table);
        }

        /// <summary>Kurulu parametre (float) satırı sayısı.</summary>
        public int FloatRowCount { get { return _floatRows.Count; } }

        /// <summary>Kurulu renk satırı sayısı.</summary>
        public int ColorRowCount { get { return _colorRows.Count; } }

        /// <summary>Bir float parametrenin sayı kutusu (yoksa null) — test ve dış kullanım için.</summary>
        public NumericUpDown GetNumeric(string paramName)
        {
            foreach (var r in _floatRows) if (r.Param.Name == paramName) return r.Numeric;
            return null;
        }

        /// <summary>Panele efektin şemasını kurar. values null (ya da eksik) ise eksikler efektin varsayılanıyla dolar.</summary>
        public void Bind(EffectDescriptor descriptor, JObject values)
        {
            if (descriptor == null) throw new ArgumentNullException("descriptor");
            _descriptor = descriptor;
            _narrow = IsNarrow();
            _table.ColumnStyles[2].Width = _narrow ? NarrowFieldWidth : UiTheme.ButtonWidth;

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
                ClearRows();
                // Satır imleci: her Add... kullandığı satır kadar ilerletir (dar düzende parametre 2 satır tutar)
                _rowCursor = 0;

                foreach (var p in descriptor.Params)
                {
                    if (p.Type == "color") AddColorRow(_rowCursor, p, pv.Colors.ContainsKey(p.Name) ? pv.Colors[p.Name] : p.DefaultColor);
                    else AddFloatRow(_rowCursor, p, pv.Floats.ContainsKey(p.Name) ? pv.Floats[p.Name] : (float)p.Default);
                }

                AddHeader(_rowCursor, "Zarf (ne zaman, ne kadar güçlü)");
                var env = pv.Envelope ?? descriptor.Meta.Envelope;
                _attack = AddEnvelopeRow(_rowCursor, "Yükseliş (attackMs)", env.AttackMs, "Efektin sıfırdan tepeye çıkma süresi (ms).");
                _hold = AddEnvelopeRow(_rowCursor, "Tutma (holdMs)", env.HoldMs, "Tepe değerde kalma süresi (ms).");
                _decay = AddEnvelopeRow(_rowCursor, "Sönüm (decayMs)", env.DecayMs, "Tepeden sıfıra inme süresi (ms).");
                _curve = AddCurveRow(_rowCursor, env.Curve);
            }
            finally
            {
                ResumeLayout(true);
                _binding = false;
            }
        }

        /// <summary>Panel kaydırıcıya yetecek kadar geniş değil mi? (Dar: etiket üstte, kaydırıcı + sayı kutusu altta.)</summary>
        private bool IsNarrow()
        {
            return ClientSize.Width < UiTheme.LabelWidth + MinTrackWidth;
        }

        /// <summary>Genişlik eşiği geçilince düzeni (tek satır ↔ iki satır) mevcut değerleri koruyarak yeniden kurar.</summary>
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_descriptor == null || _binding || IsNarrow() == _narrow) return;
            Bind(_descriptor, GetValues());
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
            foreach (var r in _floatRows) ps[r.Param.Name] = (float)r.Numeric.Value;
            foreach (var r in _colorRows) ps[r.Param.Name] = r.Hex;

            var env = new JObject();
            if (_attack != null)
            {
                env["attackMs"] = (int)_attack.Value;
                env["holdMs"] = (int)_hold.Value;
                env["decayMs"] = (int)_decay.Value;
                env["curve"] = Convert.ToString(_curve.SelectedItem, CultureInfo.InvariantCulture);
            }
            return new JObject { ["schemaVersion"] = 1, ["params"] = ps, ["envelope"] = env };
        }

        private void OnValuesChanged()
        {
            if (_binding) return;
            var handler = ValuesChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void ClearRows()
        {
            var old = new List<Control>();
            foreach (Control c in _table.Controls) old.Add(c);
            _table.Controls.Clear();
            foreach (var c in old) c.Dispose();
            _table.RowStyles.Clear();
            _table.RowCount = 0;
            _floatRows.Clear();
            _colorRows.Clear();
            _attack = _hold = _decay = null;
            _curve = null;
        }

        private void AddRowStyle()
        {
            _table.RowCount++;
            _table.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));
        }

        private Label MakeLabel(string text, string tip)
        {
            var l = new Label { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            if (!string.IsNullOrEmpty(tip)) _tips.SetToolTip(l, tip);
            return l;
        }

        private void AddHeader(int row, string text)
        {
            AddRowStyle();
            var l = new Label { Text = text, Font = UiTheme.HeaderFont, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            _table.Controls.Add(l, 0, row);
            _table.SetColumnSpan(l, 3);
            _rowCursor = row + 1;
        }

        // ---------- float parametre: etiket + kaydırıcı + sayı kutusu ----------

        private void AddFloatRow(int row, EffectParam p, float value)
        {
            AddRowStyle();
            string text = p.Label + (p.Unit != null ? " (" + p.Unit + ")" : "");
            var label = MakeLabel(text, p.Description);

            double range = p.Max - p.Min;
            var track = new TrackBar
            {
                Minimum = 0,
                Maximum = TrackSteps,
                TickStyle = TickStyle.None,
                Dock = DockStyle.Fill,
                Enabled = range > 0
            };
            var num = new NumericUpDown
            {
                DecimalPlaces = range >= 10 ? 2 : 3,
                Minimum = (decimal)p.Min,
                Maximum = (decimal)p.Max,
                Increment = range > 0 ? (decimal)(range / 100.0) : 1m,
                Dock = DockStyle.Fill
            };
            num.Value = Clamp((decimal)value, num.Minimum, num.Maximum);
            track.Value = ToTrack(num.Value, p);
            if (!string.IsNullOrEmpty(p.Description)) { _tips.SetToolTip(track, p.Description); _tips.SetToolTip(num, p.Description); }

            var fr = new FloatRow { Param = p, Track = track, Numeric = num };
            bool syncing = false;
            track.ValueChanged += (s, e) =>
            {
                if (syncing || _binding) return;
                syncing = true;
                decimal v = (decimal)p.Min + (decimal)range * track.Value / TrackSteps;
                num.Value = Clamp(Math.Round(v, num.DecimalPlaces), num.Minimum, num.Maximum);
                syncing = false;
                OnValuesChanged();
            };
            num.ValueChanged += (s, e) =>
            {
                if (syncing || _binding) return;
                syncing = true;
                track.Value = ToTrack(num.Value, p);
                syncing = false;
                OnValuesChanged();
            };

            if (_narrow)
            {
                // Dar: üstte etiket (tam genişlik), altta kaydırıcı (kalanı doldurur) + sabit genişlikli sayı kutusu
                _table.Controls.Add(label, 0, row);
                _table.SetColumnSpan(label, 3);
                AddRowStyle();
                _table.Controls.Add(track, 0, row + 1);
                _table.SetColumnSpan(track, 2);
                _table.Controls.Add(num, 2, row + 1);
                _rowCursor = row + 2;
            }
            else
            {
                _table.Controls.Add(label, 0, row);
                _table.Controls.Add(track, 1, row);
                _table.Controls.Add(num, 2, row);
                _rowCursor = row + 1;
            }
            _floatRows.Add(fr);
        }

        private static decimal Clamp(decimal v, decimal min, decimal max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        /// <summary>Değerin kaydırıcıdaki konumu: (değer - min) / (max - min) oranı × adım sayısı.</summary>
        private static int ToTrack(decimal value, EffectParam p)
        {
            double range = p.Max - p.Min;
            if (range <= 0) return 0;
            int t = (int)Math.Round((double)(value - (decimal)p.Min) / range * TrackSteps);
            return Math.Max(0, Math.Min(TrackSteps, t));
        }

        // ---------- renk parametresi: örnek + #RRGGBB + "Seç…" ----------

        private void AddColorRow(int row, EffectParam p, string hex)
        {
            AddRowStyle();
            var label = MakeLabel(p.Label, p.Description);
            var swatch = new Label { Dock = DockStyle.Left, Width = UiTheme.ButtonWidth / 2, BorderStyle = BorderStyle.FixedSingle, BackColor = ColorFromHex(hex) };
            var hexLabel = new Label { Text = hex, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = UiTheme.MonoFont };
            var pick = new Button { Text = "Seç…", Dock = DockStyle.Fill };
            if (!string.IsNullOrEmpty(p.Description)) { _tips.SetToolTip(swatch, p.Description); _tips.SetToolTip(pick, p.Description); }

            var cr = new ColorRow { Param = p, Swatch = swatch, HexLabel = hexLabel, Hex = hex };
            pick.Click += (s, e) =>
            {
                using (var dlg = new ColorDialog { Color = swatch.BackColor, FullOpen = true })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    cr.Hex = "#" + dlg.Color.R.ToString("X2") + dlg.Color.G.ToString("X2") + dlg.Color.B.ToString("X2");
                    swatch.BackColor = ColorFromHex(cr.Hex);
                    hexLabel.Text = cr.Hex;
                    OnValuesChanged();
                }
            };

            var holder = new Panel { Dock = DockStyle.Fill };
            holder.Controls.Add(hexLabel);   // Fill önce eklenir, Left sonra: Left kenara yaslanır
            holder.Controls.Add(swatch);
            hexLabel.Padding = new Padding(UiTheme.SmallGap, 0, 0, 0);
            hexLabel.BringToFront();

            if (_narrow)
            {
                // Dar: üstte etiket, altta örnek + #RRGGBB (kalanı doldurur) + "Seç…" düğmesi
                _table.Controls.Add(label, 0, row);
                _table.SetColumnSpan(label, 3);
                AddRowStyle();
                _table.Controls.Add(holder, 0, row + 1);
                _table.SetColumnSpan(holder, 2);
                _table.Controls.Add(pick, 2, row + 1);
                _rowCursor = row + 2;
            }
            else
            {
                _table.Controls.Add(label, 0, row);
                _table.Controls.Add(holder, 1, row);
                _table.Controls.Add(pick, 2, row);
                _rowCursor = row + 1;
            }
            _colorRows.Add(cr);
        }

        private static Color ColorFromHex(string hex)
        {
            // "#RRGGBB": iki hane kırmızı, iki hane yeşil, iki hane mavi (onaltılık)
            return ColorTranslator.FromHtml(hex);
        }

        // ---------- zarf ----------

        private NumericUpDown AddEnvelopeRow(int row, string text, int value, string tip)
        {
            AddRowStyle();
            var label = MakeLabel(text, tip);
            var num = new NumericUpDown
            {
                Minimum = 0,
                Maximum = MaxEnvelopeMs,
                Increment = EnvelopeStepMs,
                Dock = DockStyle.Fill
            };
            num.Value = Clamp(value, num.Minimum, num.Maximum);
            _tips.SetToolTip(num, tip);
            num.ValueChanged += (s, e) => OnValuesChanged();
            _table.Controls.Add(label, 0, row);
            AddInput(num, row);
            return num;
        }

        private ComboBox AddCurveRow(int row, string curve)
        {
            AddRowStyle();
            var label = MakeLabel("Eğri (curve)", "Sönüm eğrisi: exp = hızlı düşüp uzun kuyruk, linear = düz, smooth = yumuşak, bounce = sekme.");
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            combo.Items.AddRange(Curves);
            int idx = Array.IndexOf(Curves, curve);
            combo.SelectedIndex = idx >= 0 ? idx : 0;
            combo.SelectedIndexChanged += (s, e) => OnValuesChanged();
            _table.Controls.Add(label, 0, row);
            AddInput(combo, row);
            return combo;
        }

        /// <summary>Zarf satırının giriş kutusu: geniş düzende sağ sütunda; dar düzende boş orta sütunu da kullanır.</summary>
        private void AddInput(Control input, int row)
        {
            if (_narrow)
            {
                _table.Controls.Add(input, 1, row);
                _table.SetColumnSpan(input, 2);
            }
            else
            {
                _table.Controls.Add(input, 2, row);
            }
            _rowCursor = row + 1;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tips.Dispose();
            base.Dispose(disposing);
        }
    }
}
