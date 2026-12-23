using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Modulation;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// G60: "Modülasyon" bölümü — bir öğenin (efekt, klip, yazı, kamera) sayılarını müziğe / salınıma / gürültüye bağlar.
    /// Her sayı için YAZILI bir "Bağla ▾" düğmesi; menüden seçince o sayı için bir satır açılır: miktar kaydırıcısı + kaynağa göre bir ayar
    /// (sönüm ms / bant / Hz) + o anki modüle değeri gösteren ince "canlı" çizgi. Her değişiklik bir setModulator komutudur
    /// (Form iş mantığı içermez: belgeyi yalnız komutlar değiştirir, burada yalnız komut gönderilir ve belge çizilir).
    ///
    /// G70 ayrıntılar (kaynağa göre, hepsi yazılı etiketli): vuruş → sönüm, her kaçıncı vuruş, yalnız vurgular, şiddete göre, sönüm eğrisi,
    /// ses kaynağı · ses düzeyi → bant, yumuşatma, ses kaynağı · LFO → hız, dalga şekli, evre · gürültü → hız, tohum. Altta "Hepsini kaldır".
    /// Her sürükleme ve her seçim TEK geri al adımıdır.
    /// </summary>
    public sealed class ModulationSection : Panel, IThemeContainer
    {
        private static string BeatLabel { get { return UiText.T("mod.linkBeat"); } }
        private static string LevelLabel { get { return UiText.T("mod.linkLevel"); } }
        private static string LfoLabel { get { return UiText.T("mod.lfo"); } }
        private static string NoiseLabel { get { return UiText.T("mod.noise"); } }
        private static string RemoveLabel { get { return UiText.T("mod.remove"); } }

        private sealed class RowUi
        {
            public string Target, Name;
            public double Min, Max, AmountMax;
            public Panel Host;
            public Label Caption;
            public RoundButton Button;
            public ScrubSlider Amount, Setting;
            public RoundComboBox Band;
            // G70
            public RoundComboBox Every, Shape, MediaBox;
            public ToggleSwitch Accents, Strength;
            public ScrubSlider Phase, Smooth, Seed;
            public CurveButton Curve;
            public List<string> MediaIds;
            public Panel Live;
            public double LiveFraction = double.NaN;
            public string Source;   // null = bağlı değil
        }

        private readonly List<RowUi> _rows = new List<RowUi>();
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();
        private readonly Timer _timer = new Timer { Interval = 120 };
        private EditorSession _session;
        private IEffectSource _effects;
        private Action<string, bool> _report = (t, e) => { };
        private Func<long> _playhead = () => 0;
        private string _ownerId;
        private string _signature = "";
        private bool _loading;
        private SignalProvider _provider;
        private bool _providerFresh;
        // G70
        public static string ClearAllText { get { return UiText.T("mod.clearAll"); } }
        public static string AutoMediaText { get { return UiText.T("mod.autoMedia"); } }
        private static string[] EveryLabels { get { return new[] { UiText.T("mod.every1"), UiText.T("mod.every2"), UiText.T("mod.every4") }; } }
        private static string[] ShapeLabels { get { return new[] { UiText.T("params.sine"), UiText.T("mod.triangle"), UiText.T("params.square"), UiText.T("mod.saw") }; } }   // ModulatorSpec.Shapes sırasıyla
        private readonly RoundButton _clearAll = new RoundButton { Text = ClearAllText, Kind = ButtonKind.Secondary };
        private readonly Panel _clearHost = new Panel();
        private readonly ToolTip _tips = new ToolTip();
        private EasingPopup _popup;
        private string _gesture;
        private int _gestureCounter;

        /// <summary>Yükseklik değişince (satır açılıp kapanınca) kartı yeniden yerleştirmek için.</summary>
        public event EventHandler ContentHeightChanged;

        public ModulationSection()
        {
            Dock = DockStyle.Top;
            Height = UiTheme.ControlHeight;
            _clearHost.Dock = DockStyle.Top;
            _clearHost.Height = UiTheme.ControlHeight + UiTheme.Space1;
            _clearHost.Padding = new Padding(0, UiTheme.Space1, 0, 0);
            _clearAll.Dock = DockStyle.Fill;
            _clearHost.Controls.Add(_clearAll);
            _tips.SetToolTip(_clearAll, UiText.T("mod.clearAllTip"));
            _clearAll.Click += (s, e) => { if (_ownerId != null) Run("clearModulators", new JObject { ["id"] = _ownerId }); };
            _timer.Tick += (s, e) => RefreshLive();
            UiTheme.Apply(this);
        }

        public void Attach(EditorSession session, IEffectSource effects, Func<long> playheadMs, Action<string, bool> report)
        {
            _session = session;
            _effects = effects;
            if (playheadMs != null) _playhead = playheadMs;
            if (report != null) _report = report;
        }

        /// <summary>Gösterilen öğe (efekt fx_, klip cl_, yazı tx_ ya da "camera"); null = boş.</summary>
        public string OwnerId { get { return _ownerId; } }
        public IReadOnlyList<string> Targets { get { return _rows.Select(r => r.Target).ToList(); } }
        public int ContentHeight { get { return Height; } }

        /// <summary>Test/tanı: bir hedefin "Bağla ▾" düğmesi.</summary>
        public RoundButton ConnectButton(string target) { RowUi r = _rows.FirstOrDefault(x => x.Target == target); return r == null ? null : r.Button; }
        public ScrubSlider AmountSlider(string target) { RowUi r = _rows.FirstOrDefault(x => x.Target == target); return r == null ? null : r.Amount; }
        public ContextMenuStrip Menu { get { return _menu; } }
        // ---- G70 (test/tanı): satır yoksa ya da o kaynakta alan yoksa null
        /// <summary>"Hepsini kaldır" düğmesi (bağlantı yokken gösterilmez: null).</summary>
        public RoundButton ClearAllButton { get { return _clearHost.Parent == this ? _clearAll : null; } }
        private RowUi RowOf(string target) { return _rows.FirstOrDefault(x => x.Target == target); }
        public ScrubSlider SettingSlider(string target) { RowUi r = RowOf(target); return r == null ? null : r.Setting; }
        public ScrubSlider PhaseSlider(string target) { RowUi r = RowOf(target); return r == null ? null : r.Phase; }
        public ScrubSlider SmoothSlider(string target) { RowUi r = RowOf(target); return r == null ? null : r.Smooth; }
        public ScrubSlider SeedSlider(string target) { RowUi r = RowOf(target); return r == null ? null : r.Seed; }
        public RoundComboBox ShapeBox(string target) { RowUi r = RowOf(target); return r == null ? null : r.Shape; }
        public RoundComboBox EveryBox(string target) { RowUi r = RowOf(target); return r == null ? null : r.Every; }
        public RoundComboBox MediaBox(string target) { RowUi r = RowOf(target); return r == null ? null : r.MediaBox; }
        public RoundComboBox BandBox(string target) { RowUi r = RowOf(target); return r == null ? null : r.Band; }
        public ToggleSwitch AccentsSwitch(string target) { RowUi r = RowOf(target); return r == null ? null : r.Accents; }
        public ToggleSwitch StrengthSwitch(string target) { RowUi r = RowOf(target); return r == null ? null : r.Strength; }
        public CurveButton CurvePicker(string target) { RowUi r = RowOf(target); return r == null ? null : r.Curve; }
        /// <summary>Açık eğri galerisi (yoksa null).</summary>
        public EasingPopup Popup { get { return _popup != null && !_popup.IsDisposed ? _popup : null; } }

        public void Bind(string ownerId)
        {
            if (ownerId != _ownerId) { _gesture = null; ClosePopup(); }
            _ownerId = ownerId;
            _signature = null;
            Reload();
        }

        /// <summary>Belge değişti: yapı aynıysa yalnız değerler tazelenir (sürüklenen kaydırıcı bozulmaz), değiştiyse satırlar yeniden kurulur.</summary>
        public void Reload()
        {
            _providerFresh = false;
            IAnimatable owner = Owner;
            if (owner == null || _session == null) { Clear(); return; }
            var targets = TargetList(owner);
            string sig = _ownerId + "|" + string.Join(";", targets.Select(t => t.Key)) + "|" + string.Join(";", owner.Modulators.Select(m => m.Target + ">" + m.Source)) + "|" + string.Join(",", AudioMedia().Select(m => m.Id));
            if (sig != _signature)
            {
                _signature = sig;
                Rebuild(owner, targets);
            }
            UpdateValues(owner);
            _timer.Enabled = owner.Modulators.Count > 0 && Visible;
        }

        private IAnimatable Owner { get { return _session == null || _ownerId == null ? null : _session.Document.FindAnimatable(_ownerId); } }

        // ---------------------------------------------------------------- Hedefler

        private List<KeyValuePair<string, string>> TargetList(IAnimatable owner)
        {
            var list = new List<KeyValuePair<string, string>>();
            var e = owner as EffectItem;
            if (e != null)
            {
                EffectDescriptor d = _effects != null ? _effects.Resolve(e.Effect) : null;
                foreach (string p in ModulatorSpec.ValidTargets(owner))
                {
                    if (!p.StartsWith("params.", StringComparison.Ordinal)) continue;
                    EffectParam prm = d == null ? null : d.Params.FirstOrDefault(x => "params." + x.Name == p);
                    list.Add(new KeyValuePair<string, string>(p, prm != null ? EffectText.Label(d, prm) : p.Substring(7)));
                }
                list.Add(new KeyValuePair<string, string>("intensity", UiText.T("insp.strength")));
                list.Add(new KeyValuePair<string, string>("mix", UiText.T("insp.visibility")));
                return list;
            }
            if (owner is CameraData)
            {
                list.Add(new KeyValuePair<string, string>("zoom", UiText.T("common.zoom")));
                list.Add(new KeyValuePair<string, string>("rotationDeg", UiText.T("mod.rotate")));
                list.Add(new KeyValuePair<string, string>("x", UiText.T("common.positionX")));
                list.Add(new KeyValuePair<string, string>("y", UiText.T("common.positionY")));
                list.Add(new KeyValuePair<string, string>("shake.amp", UiText.T("mod.shake")));
                return list;
            }
            var valid = ModulatorSpec.ValidTargets(owner);
            foreach (var t in new[] { new[] { "transform.scale", UiText.T("common.scale") }, new[] { "transform.rotationDeg", UiText.T("mod.rotate") }, new[] { "transform.opacity", UiText.T("mod.transparency") }, new[] { "transform.x", UiText.T("common.positionX") }, new[] { "transform.y", UiText.T("common.positionY") } })
                if (valid.Contains(t[0])) list.Add(new KeyValuePair<string, string>(t[0], t[1]));
            return list;
        }

        /// <summary>Hedefin geçerli aralığı (efekt parametresinde tanımdan, ötekilerde yol tablosundan).</summary>
        private void RangeOf(IAnimatable owner, string target, out double min, out double max)
        {
            var e = owner as EffectItem;
            EffectDescriptor d = e != null && _effects != null ? _effects.Resolve(e.Effect) : null;
            EffectParam prm = d == null ? null : d.Params.FirstOrDefault(x => "params." + x.Name == target);
            if (prm != null) { min = prm.Min; max = prm.Max; return; }
            if (!AnimPaths.TryRange(target, out min, out max)) { min = 0; max = 1; }
        }

        private static double AmountCap(string target, double span)
        {
            switch (target)
            {
                case "transform.scale": return 2;
                case "zoom": return 2;
                case "transform.rotationDeg": case "rotationDeg": return 180;
                case "transform.x": case "transform.y": case "x": case "y": return 1;
                case "shake.freq": return 60;
            }
            return span;
        }

        /// <summary>"Müziğe bağla" için efektin ana parametresi: ilk @unit px parametre, yoksa intensity.</summary>
        public static string MainTarget(EffectDescriptor d)
        {
            if (d != null)
            {
                EffectParam px = d.Params.FirstOrDefault(p => p.Type != "color" && string.Equals(p.Unit, "px", StringComparison.Ordinal) && !p.IsDiscrete);
                if (px != null) return "params." + px.Name;
            }
            return "intensity";
        }

        /// <summary>Tek tıkla: efektin ana parametresine vuruş modülatörü (miktar = aralığın %50'si, sönüm 180 ms). Sonuç mesajı döner (hata: null).</summary>
        public string ConnectToMusic()
        {
            IAnimatable owner = Owner;
            var e = owner as EffectItem;
            if (e == null || _session == null) return null;
            string target = MainTarget(_effects != null ? _effects.Resolve(e.Effect) : null);
            double min, max;
            RangeOf(owner, target, out min, out max);
            double amount = Math.Round((max - min) * 0.5, 2);
            return Send(target, ModulatorSpec.Beat, amount, new JObject { ["decayMs"] = 180 }) ? target : null;
        }

        /// <summary>Vuruş / ses düzeyi kaynağı olabilecek medyalar: ses dosyaları ve sesi olan videolar.</summary>
        private List<MediaRef> AudioMedia()
        {
            if (_session == null) return new List<MediaRef>();
            return _session.Document.MediaPool.Where(m => m.Kind == MediaRef.AudioKind || (m.Kind == MediaRef.VideoKind && m.HasAudio != false)).ToList();
        }

        // ---------------------------------------------------------------- Kurulum

        private void Clear()
        {
            _timer.Enabled = false;
            ClosePopup();
            foreach (RowUi r in _rows) r.Host.Dispose();
            _rows.Clear();
            Controls.Clear();
            _signature = "";
            Height = UiTheme.ControlHeight;
        }

        private void Rebuild(IAnimatable owner, List<KeyValuePair<string, string>> targets)
        {
            ClosePopup();
            SuspendLayout();
            foreach (RowUi r in _rows) r.Host.Dispose();
            _rows.Clear();
            Controls.Clear();
            var built = new List<RowUi>();
            foreach (var t in targets)
            {
                RowUi r = BuildRow(owner, t.Key, t.Value);
                built.Add(r);
                _rows.Add(r);
            }
            if (owner.Modulators.Count > 0) Controls.Add(_clearHost);   // Dock = Top: İLK eklenen en altta
            for (int i = built.Count - 1; i >= 0; i--) Controls.Add(built[i].Host);   // Dock = Top: son eklenen en üstte
            UiTheme.Apply(this);
            ResumeLayout(true);
            RelayoutHeights(owner);
        }

        private RowUi BuildRow(IAnimatable owner, string target, string name)
        {
            var r = new RowUi { Target = target, Name = name };
            RangeOf(owner, target, out r.Min, out r.Max);
            r.AmountMax = Math.Max(1e-6, AmountCap(target, r.Max - r.Min));
            r.Host = new Panel { Dock = DockStyle.Top, Height = UiTheme.ControlHeight };
            r.Caption = new Label { Text = name, AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            r.Button = new RoundButton { Text = UiText.T("mod.link"), Kind = ButtonKind.Secondary, Dock = DockStyle.Right, Width = UiTheme.ButtonWidth + UiTheme.Space3, AccessibleName = UiText.F("mod.linkName", name) };
            RowUi row = r;
            r.Button.Click += (s, e) => ShowMenu(row);
            var head = new Panel { Dock = DockStyle.Top, Height = UiTheme.ControlHeight };
            head.Controls.Add(r.Caption);
            head.Controls.Add(r.Button);
            r.Host.Tag = head;

            ModulatorSpec m = owner.Modulators.FirstOrDefault(x => x.Target == target);
            r.Source = m != null ? m.Source : null;
            var body = new List<Control>();   // görsel sırayla (başlığın altında)
            if (m != null)
            {
                r.Amount = new ScrubSlider { Label = UiText.T("common.amount"), Description = UiText.F("mod.amountTip", name), Minimum = -r.AmountMax, Maximum = r.AmountMax, Decimals = 2, Step = r.AmountMax / 100.0, DefaultValue = 0, Dock = DockStyle.Top, Stacked = true };
                TrackGesture(r.Amount);
                r.Amount.ValueChanged += (s, e) => { if (!_loading) Send(row.Target, row.Source, row.Amount.Value, new JObject(), null, _gesture); };
                body.Add(r.Amount);
                switch (m.Source)
                {
                    case ModulatorSpec.Beat:
                        r.Setting = Slider(row, UiText.T("params.decay"), UiText.T("mod.decayTip"), ModulatorSpec.MinDecayMs, 2000, 10, 0, "ms", ModulatorSpec.DefaultDecayMs, v => new JObject { ["decayMs"] = (int)Math.Round(v) });
                        r.Setting.IsInteger = true;
                        r.Setting.Maximum = Math.Max(r.Setting.Maximum, m.DecayMs);
                        r.Setting.SoftMaximum = 2000;
                        body.Add(r.Setting);
                        r.Every = Combo(UiText.F("mod.whichBeatsName", name), EveryLabels);
                        r.Every.SelectedIndexChanged += (s, e) => { if (!_loading && row.Every.SelectedIndex >= 0) SendField(row, new JObject { ["every"] = ModulatorSpec.EveryValues[row.Every.SelectedIndex] }); };
                        body.Add(Labeled(UiText.T("mod.whichBeats"), UiText.T("mod.whichBeatsTip"), r.Every, 0));
                        r.Accents = Switch(UiText.F("mod.accentsName", name));
                        r.Accents.CheckedChanged += (s, e) => { if (!_loading) SendField(row, new JObject { ["accentsOnly"] = row.Accents.Checked }); };
                        body.Add(Labeled(UiText.T("mod.accents"), UiText.T("mod.accentsTip"), r.Accents, r.Accents.Width));
                        r.Strength = Switch(UiText.F("mod.byStrengthName", name));
                        r.Strength.CheckedChanged += (s, e) => { if (!_loading) SendField(row, new JObject { ["useStrength"] = row.Strength.Checked }); };
                        body.Add(Labeled(UiText.T("mod.byStrength"), UiText.T("mod.byStrengthTip"), r.Strength, r.Strength.Width));
                        r.Curve = new CurveButton { Caption = UiText.T("params.decayCurve"), AccessibleName = UiText.F("mod.decayCurveName", name) };
                        r.Curve.Click += (s, e) => OpenCurveGallery(row);
                        body.Add(Labeled(UiText.T("params.decayCurve"), UiText.T("mod.decayCurveTip"), r.Curve, UiTheme.CurveButtonWidth));
                        body.Add(MediaRow(row));
                        break;
                    case ModulatorSpec.Level:
                        r.Band = Combo(UiText.F("mod.bandName", name), new[] { UiText.T("mod.bandAll"), UiText.T("mod.bandBass"), UiText.T("mod.bandMid"), UiText.T("mod.bandHigh") });
                        r.Band.SelectedIndexChanged += (s, e) => { if (!_loading && row.Band.SelectedIndex >= 0) SendField(row, new JObject { ["band"] = ModulatorSpec.Bands[row.Band.SelectedIndex] }); };
                        body.Add(Labeled(UiText.T("mod.band"), UiText.T("mod.bandTip"), r.Band, 0));
                        r.Smooth = Slider(row, UiText.T("mod.smooth"), UiText.T("mod.smoothTip"), 0, ModulatorSpec.MaxSmoothMs, 10, 0, "ms", ModulatorSpec.DefaultSmoothMs, v => new JObject { ["smoothMs"] = (int)Math.Round(v) });
                        r.Smooth.IsInteger = true;
                        body.Add(r.Smooth);
                        body.Add(MediaRow(row));
                        break;
                    case ModulatorSpec.Lfo:
                        r.Setting = Slider(row, UiText.T("common.speed"), UiText.T("mod.lfoRateTip"), ModulatorSpec.MinLfoHz, ModulatorSpec.MaxLfoHz, 0.05, 2, "Hz", 1, v => new JObject { ["hz"] = v });
                        body.Add(r.Setting);
                        r.Shape = Combo(UiText.F("mod.shapeName", name), ShapeLabels);
                        r.Shape.SelectedIndexChanged += (s, e) => { if (!_loading && row.Shape.SelectedIndex >= 0) SendField(row, new JObject { ["shape"] = ModulatorSpec.Shapes[row.Shape.SelectedIndex] }); };
                        body.Add(Labeled(UiText.T("mod.shape"), UiText.T("mod.shapeTip"), r.Shape, 0));
                        r.Phase = Slider(row, UiText.T("mod.phase"), UiText.T("mod.phaseTip"), 0, 1, 0.05, 2, "", 0, v => new JObject { ["phase"] = v });
                        body.Add(r.Phase);
                        break;
                    default:
                        r.Setting = Slider(row, UiText.T("common.speed"), UiText.T("mod.noiseRateTip"), ModulatorSpec.MinNoiseHz, ModulatorSpec.MaxNoiseHz, 0.1, 1, "Hz", 4, v => new JObject { ["hz"] = v });
                        body.Add(r.Setting);
                        r.Seed = Slider(row, UiText.T("common.seed"), UiText.T("mod.seedTip"), Math.Min(1, m.NoiseSeed), Math.Max(999999, m.NoiseSeed), 1, 0, "", 1, v => new JObject { ["seed"] = (int)Math.Round(v) });
                        r.Seed.IsInteger = true;
                        r.Seed.SoftMaximum = 100;
                        body.Add(r.Seed);
                        break;
                }
                r.Live = new Panel { Dock = DockStyle.Top, Height = UiTheme.Space1 };
                r.Live.Paint += (s, e) => PaintLive(row, e.Graphics, r.Live.ClientRectangle);
                body.Add(r.Live);
            }
            // Dock = Top: son eklenen en üstte → görsel sıra: başlık, gövde
            for (int i = body.Count - 1; i >= 0; i--) r.Host.Controls.Add(body[i]);
            r.Host.Controls.Add(head);
            return r;
        }

        // ---------------------------------------------------------------- G70: satır parçaları

        private void TrackGesture(ScrubSlider slider)
        {
            slider.InteractionStarted += (s, e) => { _gesture = NewGesture(); };
            slider.ValueCommitted += (s, e) => { _gesture = null; };
        }

        private ScrubSlider Slider(RowUi row, string label, string description, double min, double max, double step, int decimals, string unit, double def, Func<double, JObject> sub)
        {
            var slider = new ScrubSlider { Label = label, Description = description, Minimum = min, Maximum = max, Step = step, Decimals = decimals, Unit = unit, DefaultValue = def, Dock = DockStyle.Top, Stacked = true };
            TrackGesture(slider);
            slider.ValueChanged += (s, e) => { if (!_loading) SendField(row, sub(slider.Value), null, _gesture); };
            return slider;
        }

        private static RoundComboBox Combo(string accessibleName, string[] items)
        {
            var box = new RoundComboBox { AccessibleName = accessibleName };
            foreach (string i in items) box.Items.Add(i);
            return box;
        }

        private static ToggleSwitch Switch(string accessibleName) { return new ToggleSwitch { Text = "", AccessibleName = accessibleName }; }

        private ParamRow Labeled(string label, string hint, Control editor, int editorWidth)
        {
            var row = new ParamRow(label, hint, editor, editorWidth, null);
            _tips.SetToolTip(row, hint);
            _tips.SetToolTip(editor, hint);
            return row;
        }

        private ParamRow MediaRow(RowUi row)
        {
            List<MediaRef> media = AudioMedia();
            row.MediaIds = media.Select(m => m.Id).ToList();
            var names = new List<string> { AutoMediaText };
            names.AddRange(media.Select(m => m.Id + " · " + System.IO.Path.GetFileName(m.Path)));
            row.MediaBox = Combo(UiText.F("mod.sourceName", row.Name), names.ToArray());
            row.MediaBox.SelectedIndexChanged += (s, e) =>
            {
                int i = row.MediaBox.SelectedIndex;
                if (_loading || i < 0) return;
                if (i == 0) SendField(row, new JObject(), "media");   // "Otomatik": alan belgeden kalkar
                else SendField(row, new JObject { ["media"] = row.MediaIds[i - 1] });
            };
            return Labeled(UiText.T("mod.source"), UiText.T("mod.sourceTip"), row.MediaBox, 0);
        }

        private void OpenCurveGallery(RowUi row)
        {
            IAnimatable owner = Owner;
            ModulatorSpec m = owner == null ? null : owner.Modulators.FirstOrDefault(x => x.Target == row.Target);
            if (m == null) return;
            ClosePopup();
            string gesture = NewGesture();   // galeri açık kaldıkça seçimler tek geri al adımı
            _popup = EasingPopup.Open(row.Curve, m.Curve, (s, e) => SendField(row, new JObject { ["curve"] = e.Name }, null, gesture));
        }

        private void ClosePopup()
        {
            if (_popup != null && !_popup.IsDisposed) _popup.Close();
            _popup = null;
        }

        private string NewGesture() { return "mod-" + (++_gestureCounter).ToString(CultureInfo.InvariantCulture); }

        private void RelayoutHeights(IAnimatable owner)
        {
            int total = 0;
            foreach (RowUi r in _rows)
            {
                int h = 0;
                foreach (Control c in r.Host.Controls) h += c.Height;
                r.Host.Height = h + UiTheme.Space1;
                total += r.Host.Height;
            }
            if (owner.Modulators.Count > 0) total += _clearHost.Height;
            int final = Math.Max(UiTheme.ControlHeight, total);
            if (Height != final) { Height = final; EventHandler h2 = ContentHeightChanged; if (h2 != null) h2(this, EventArgs.Empty); }
        }

        // ---------------------------------------------------------------- Değerler

        private void UpdateValues(IAnimatable owner)
        {
            _loading = true;
            try
            {
                foreach (RowUi r in _rows)
                {
                    ModulatorSpec m = owner.Modulators.FirstOrDefault(x => x.Target == r.Target);
                    r.Button.Text = m == null ? UiText.T("mod.link") : SourceText(m) + " ▾";
                    if (m == null || r.Amount == null) continue;
                    if (!r.Amount.IsDragging && !r.Amount.IsEditing && Math.Abs(r.Amount.Value - m.Amount) > 1e-9) r.Amount.Value = m.Amount;
                    Show(r.Setting, m.Source == ModulatorSpec.Beat ? m.DecayMs : m.Source == ModulatorSpec.Lfo ? m.LfoHz : m.NoiseHz);
                    Show(r.Smooth, m.SmoothMs);
                    Show(r.Phase, m.LfoPhase);
                    Show(r.Seed, m.NoiseSeed);
                    if (r.Band != null) r.Band.SelectedIndex = Math.Max(0, Array.IndexOf(ModulatorSpec.Bands, m.Band));
                    if (r.Every != null) r.Every.SelectedIndex = Math.Max(0, Array.IndexOf(ModulatorSpec.EveryValues, m.Every));
                    if (r.Shape != null) r.Shape.SelectedIndex = Math.Max(0, Array.IndexOf(ModulatorSpec.Shapes, m.LfoShape));
                    if (r.Accents != null) r.Accents.Checked = m.AccentsOnly;
                    if (r.Strength != null) r.Strength.Checked = m.UseStrength;
                    if (r.Curve != null) r.Curve.Curve = m.Curve;
                    if (r.MediaBox != null) r.MediaBox.SelectedIndex = m.Media == null ? 0 : 1 + r.MediaIds.IndexOf(m.Media);
                }
            }
            finally { _loading = false; }
        }

        private static void Show(ScrubSlider slider, double value)
        {
            if (slider == null || slider.IsDragging || slider.IsEditing) return;
            if (Math.Abs(slider.Value - value) > 1e-9) slider.Value = value;
        }

        private static string SourceText(ModulatorSpec m)
        {
            switch (m.Source)
            {
                case ModulatorSpec.Beat: return UiText.T("mod.beat");
                case ModulatorSpec.Level: return UiText.T("mod.level");
                case ModulatorSpec.Lfo: return "LFO";
                default: return UiText.T("mod.noise");
            }
        }

        // ---------------------------------------------------------------- Menü ve komutlar

        private void ShowMenu(RowUi row)
        {
            _menu.Items.Clear();
            AddItem(row, BeatLabel, ModulatorSpec.Beat);
            AddItem(row, LevelLabel, ModulatorSpec.Level);
            AddItem(row, LfoLabel, ModulatorSpec.Lfo);
            AddItem(row, NoiseLabel, ModulatorSpec.Noise);
            _menu.Items.Add(new ToolStripSeparator());
            var rm = new ToolStripMenuItem(RemoveLabel) { Enabled = row.Source != null };
            rm.Click += (s, e) => Run("removeModulator", new JObject { ["id"] = _ownerId, ["target"] = row.Target });
            _menu.Items.Add(rm);
            _menu.Show(row.Button, new Point(0, row.Button.Height));
        }

        private void AddItem(RowUi row, string text, string source)
        {
            var it = new ToolStripMenuItem(text) { Checked = row.Source == source };
            it.Click += (s, e) => Choose(row, source);
            _menu.Items.Add(it);
        }

        /// <summary>Menüden bir kaynak seçildi: varsa mevcut miktar korunur, yoksa aralığın %50'si (negatif olmayan taban için) ya da makul varsayılan.</summary>
        public void Choose(string target, string source)
        {
            RowUi r = _rows.FirstOrDefault(x => x.Target == target);
            if (r != null) Choose(r, source);
        }

        private void Choose(RowUi row, string source)
        {
            IAnimatable owner = Owner;
            ModulatorSpec old = owner == null ? null : owner.Modulators.FirstOrDefault(x => x.Target == row.Target);
            double amount = old != null ? old.Amount : Math.Round(row.AmountMax * (source == ModulatorSpec.Lfo || source == ModulatorSpec.Noise ? 0.25 : 0.5), 2);
            JObject sub = new JObject();
            if (source == ModulatorSpec.Beat) sub["decayMs"] = ModulatorSpec.DefaultDecayMs;
            else if (source == ModulatorSpec.Level) sub["band"] = "bass";
            else if (source == ModulatorSpec.Lfo) sub["hz"] = 1;
            else sub["hz"] = 4;
            Send(row.Target, source, amount, sub);
        }

        /// <summary>Bir satırın tek ayarını değiştirir: miktar ve öteki ayarlar belgedeki hâliyle kalır.</summary>
        private void SendField(RowUi row, JObject sub, string removeKey = null, string gesture = null)
        {
            IAnimatable owner = Owner;
            ModulatorSpec m = owner == null ? null : owner.Modulators.FirstOrDefault(x => x.Target == row.Target);
            if (m == null) return;
            Send(row.Target, m.Source, m.Amount, sub, removeKey, gesture ?? NewGesture());
        }

        private bool Send(string target, string source, double amount, JObject sub, string removeKey = null, string gesture = null)
        {
            // Aynı kaynağın önceki ayarları (eğri, every…) korunsun: mevcut modülatörün JSON'u üstüne yeni alanlar yazılır
            IAnimatable owner = Owner;
            ModulatorSpec old = owner == null ? null : owner.Modulators.FirstOrDefault(x => x.Target == target && x.Source == source);
            JObject merged = old != null && old.ToJson()[source] is JObject ? (JObject)old.ToJson()[source] : new JObject();
            foreach (JProperty p in sub.Properties()) merged[p.Name] = p.Value;
            if (removeKey != null) merged.Remove(removeKey);
            var args = new JObject { ["id"] = _ownerId, ["target"] = target, ["source"] = source, ["amount"] = amount, [source] = merged };
            return Run("setModulator", args, gesture);
        }

        private bool Run(string command, JObject args, string gesture = null)
        {
            if (_session == null || _ownerId == null) return false;
            CommandResult r = gesture == null ? _session.Execute(command, args)
                : _session.ExecuteGesture(gesture, new JArray(new JObject { ["command"] = command, ["args"] = args }));
            if (!r.Ok)
            {
                _report(r.Errors.Count > 0 ? EngineText.Line(r.Errors[0]) : UiText.T("mod.applyFailed"), true);
                return false;
            }
            Reload();
            return true;
        }

        // ---------------------------------------------------------------- Canlı gösterge

        private void RefreshLive()
        {
            IAnimatable owner = Owner;
            if (owner == null || _session == null) return;
            if (!_providerFresh) { _provider = SignalProvider.Create(_session.Document); _providerFresh = true; }
            long ms = _playhead();
            foreach (RowUi r in _rows)
            {
                if (r.Live == null) continue;
                double baseValue;
                double frac = double.NaN;
                if (_provider != null && AnimPaths.TryGetBase(owner, r.Target, out baseValue))
                {
                    double v = _provider.Apply(owner, r.Target, Animatable.ValueAt(owner, r.Target, Math.Max(0, ms - _session.Document.OriginOf(owner))), ms);
                    frac = r.Max > r.Min ? Math.Max(0, Math.Min(1, (v - r.Min) / (r.Max - r.Min))) : 0;
                }
                if (frac != r.LiveFraction && !(double.IsNaN(frac) && double.IsNaN(r.LiveFraction))) { r.LiveFraction = frac; r.Live.Invalidate(); }
            }
        }

        /// <summary>Test/tanı: bir hedefin canlı göstergesinin 0–1 doluluğu (NaN = yok).</summary>
        public double LiveFraction(string target) { RefreshLive(); RowUi r = _rows.FirstOrDefault(x => x.Target == target); return r == null ? double.NaN : r.LiveFraction; }

        private static void PaintLive(RowUi row, Graphics g, Rectangle rc)
        {
            using (var back = new SolidBrush(UiTheme.Border)) g.FillRectangle(back, rc);
            if (double.IsNaN(row.LiveFraction)) return;
            int w = (int)Math.Round(rc.Width * row.LiveFraction);
            using (var fill = new SolidBrush(UiTheme.Accent)) g.FillRectangle(fill, 0, 0, Math.Max(2, w), rc.Height);
        }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            IAnimatable owner = Owner;
            _timer.Enabled = Visible && owner != null && owner.Modulators.Count > 0;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { ClosePopup(); _timer.Dispose(); _menu.Dispose(); _tips.Dispose(); _clearHost.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
