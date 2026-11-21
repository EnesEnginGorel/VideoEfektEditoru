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
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// G60: "Modülasyon" bölümü — bir öğenin (efekt, klip, yazı, kamera) sayılarını müziğe / salınıma / gürültüye bağlar.
    /// Her sayı için YAZILI bir "Bağla ▾" düğmesi; menüden seçince o sayı için bir satır açılır: miktar kaydırıcısı + kaynağa göre bir ayar
    /// (sönüm ms / bant / Hz) + o anki modüle değeri gösteren ince "canlı" çizgi. Her değişiklik bir setModulator komutudur
    /// (Form iş mantığı içermez: belgeyi yalnız komutlar değiştirir, burada yalnız komut gönderilir ve belge çizilir).
    /// </summary>
    public sealed class ModulationSection : Panel, IThemeContainer
    {
        private const string BeatLabel = "Vuruşa bağla", LevelLabel = "Ses düzeyine bağla (bas)", LfoLabel = "LFO (salınım)", NoiseLabel = "Gürültü", RemoveLabel = "Bağlantıyı kaldır";

        private sealed class RowUi
        {
            public string Target, Name;
            public double Min, Max, AmountMax;
            public Panel Host;
            public Label Caption;
            public RoundButton Button;
            public ScrubSlider Amount, Setting;
            public RoundComboBox Band;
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

        /// <summary>Yükseklik değişince (satır açılıp kapanınca) kartı yeniden yerleştirmek için.</summary>
        public event EventHandler ContentHeightChanged;

        public ModulationSection()
        {
            Dock = DockStyle.Top;
            Height = UiTheme.ControlHeight;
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

        public void Bind(string ownerId)
        {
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
            string sig = _ownerId + "|" + string.Join(";", targets.Select(t => t.Key)) + "|" + string.Join(";", owner.Modulators.Select(m => m.Target + ">" + m.Source));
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
                    list.Add(new KeyValuePair<string, string>(p, prm != null && !string.IsNullOrEmpty(prm.Label) ? prm.Label : p.Substring(7)));
                }
                list.Add(new KeyValuePair<string, string>("intensity", "Güç"));
                list.Add(new KeyValuePair<string, string>("mix", "Görünürlük"));
                return list;
            }
            if (owner is CameraData)
            {
                list.Add(new KeyValuePair<string, string>("zoom", "Yakınlaştırma"));
                list.Add(new KeyValuePair<string, string>("rotationDeg", "Döndürme"));
                list.Add(new KeyValuePair<string, string>("x", "Konum X"));
                list.Add(new KeyValuePair<string, string>("y", "Konum Y"));
                list.Add(new KeyValuePair<string, string>("shake.amp", "Sarsıntı"));
                return list;
            }
            var valid = ModulatorSpec.ValidTargets(owner);
            foreach (var t in new[] { new[] { "transform.scale", "Ölçek" }, new[] { "transform.rotationDeg", "Döndürme" }, new[] { "transform.opacity", "Saydamlık" }, new[] { "transform.x", "Konum X" }, new[] { "transform.y", "Konum Y" } })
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

        // ---------------------------------------------------------------- Kurulum

        private void Clear()
        {
            _timer.Enabled = false;
            foreach (RowUi r in _rows) r.Host.Dispose();
            _rows.Clear();
            Controls.Clear();
            _signature = "";
            Height = UiTheme.ControlHeight;
        }

        private void Rebuild(IAnimatable owner, List<KeyValuePair<string, string>> targets)
        {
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
            r.Button = new RoundButton { Text = "Bağla ▾", Kind = ButtonKind.Secondary, Dock = DockStyle.Right, Width = UiTheme.ButtonWidth + UiTheme.Space3, AccessibleName = name + ": modülasyona bağla" };
            RowUi row = r;
            r.Button.Click += (s, e) => ShowMenu(row);
            var head = new Panel { Dock = DockStyle.Top, Height = UiTheme.ControlHeight };
            head.Controls.Add(r.Caption);
            head.Controls.Add(r.Button);
            r.Host.Tag = head;

            ModulatorSpec m = owner.Modulators.FirstOrDefault(x => x.Target == target);
            r.Source = m != null ? m.Source : null;
            if (m != null)
            {
                r.Amount = new ScrubSlider { Label = "Miktar", Description = name + " için sinyalin en çok ekleyeceği miktar (negatif = çıkarır).", Minimum = -r.AmountMax, Maximum = r.AmountMax, Decimals = 2, Step = r.AmountMax / 100.0, DefaultValue = 0, Dock = DockStyle.Top, Height = UiTheme.ScrubHeight };
                r.Amount.ValueChanged += (s, e) => { if (!_loading) SendFromRow(row); };
                if (m.Source == ModulatorSpec.Level)
                {
                    r.Band = new RoundComboBox { Dock = DockStyle.Top, AccessibleName = name + ": ses bandı" };
                    foreach (string b in new[] { "Hepsi (full)", "Bas (≤ 150 Hz)", "Orta (150 Hz–2 kHz)", "Tiz (2 kHz üstü)" }) r.Band.Items.Add(b);
                    r.Band.SelectedIndexChanged += (s, e) => { if (!_loading) SendFromRow(row); };
                }
                else
                {
                    r.Setting = new ScrubSlider { Dock = DockStyle.Top, Height = UiTheme.ScrubHeight };
                    if (m.Source == ModulatorSpec.Beat) { r.Setting.Label = "Sönüm"; r.Setting.Unit = "ms"; r.Setting.Minimum = ModulatorSpec.MinDecayMs; r.Setting.Maximum = 2000; r.Setting.IsInteger = true; r.Setting.Step = 10; r.Setting.DefaultValue = ModulatorSpec.DefaultDecayMs; r.Setting.Description = "Vuruştan sonra etkinin sönme süresi."; }
                    else if (m.Source == ModulatorSpec.Lfo) { r.Setting.Label = "Hız"; r.Setting.Unit = "Hz"; r.Setting.Minimum = ModulatorSpec.MinLfoHz; r.Setting.Maximum = 20; r.Setting.Decimals = 2; r.Setting.Step = 0.05; r.Setting.DefaultValue = 1; r.Setting.Description = "Saniyedeki salınım sayısı."; }
                    else { r.Setting.Label = "Hız"; r.Setting.Unit = "Hz"; r.Setting.Minimum = ModulatorSpec.MinNoiseHz; r.Setting.Maximum = 30; r.Setting.Decimals = 1; r.Setting.Step = 0.1; r.Setting.DefaultValue = 4; r.Setting.Description = "Saniyedeki yeni gürültü değeri sayısı."; }
                    r.Setting.ValueChanged += (s, e) => { if (!_loading) SendFromRow(row); };
                }
                r.Live = new Panel { Dock = DockStyle.Top, Height = UiTheme.Space1 };
                r.Live.Paint += (s, e) => PaintLive(row, e.Graphics, r.Live.ClientRectangle);
                // Dock = Top: son eklenen en üstte → görsel sıra: başlık, miktar, ayar, canlı çizgi
                r.Host.Controls.Add(r.Live);
                if (r.Setting != null) r.Host.Controls.Add(r.Setting);
                if (r.Band != null) r.Host.Controls.Add(r.Band);
                r.Host.Controls.Add(r.Amount);
            }
            r.Host.Controls.Add(head);
            return r;
        }

        private void RelayoutHeights(IAnimatable owner)
        {
            int total = 0;
            foreach (RowUi r in _rows)
            {
                int h = UiTheme.ControlHeight;
                if (r.Amount != null) h += UiTheme.ScrubHeight + (r.Setting != null ? UiTheme.ScrubHeight : 0) + (r.Band != null ? UiTheme.ControlHeight : 0) + UiTheme.Space1;
                r.Host.Height = h + UiTheme.Space1;
                total += r.Host.Height;
            }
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
                    r.Button.Text = m == null ? "Bağla ▾" : SourceText(m) + " ▾";
                    if (m == null || r.Amount == null) continue;
                    if (!r.Amount.IsDragging && !r.Amount.IsEditing && Math.Abs(r.Amount.Value - m.Amount) > 1e-9) r.Amount.Value = m.Amount;
                    if (r.Setting != null && !r.Setting.IsDragging && !r.Setting.IsEditing)
                    {
                        double v = m.Source == ModulatorSpec.Beat ? m.DecayMs : m.Source == ModulatorSpec.Lfo ? m.LfoHz : m.NoiseHz;
                        if (Math.Abs(r.Setting.Value - v) > 1e-9) r.Setting.Value = v;
                    }
                    if (r.Band != null) r.Band.SelectedIndex = Math.Max(0, Array.IndexOf(ModulatorSpec.Bands, m.Band));
                }
            }
            finally { _loading = false; }
        }

        private static string SourceText(ModulatorSpec m)
        {
            switch (m.Source)
            {
                case ModulatorSpec.Beat: return "Vuruş";
                case ModulatorSpec.Level: return "Ses düzeyi";
                case ModulatorSpec.Lfo: return "LFO";
                default: return "Gürültü";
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

        private void SendFromRow(RowUi row)
        {
            if (row.Source == null || row.Amount == null) return;
            JObject sub = new JObject();
            if (row.Source == ModulatorSpec.Beat) sub["decayMs"] = (int)Math.Round(row.Setting.Value);
            else if (row.Source == ModulatorSpec.Level) sub["band"] = ModulatorSpec.Bands[Math.Max(0, row.Band.SelectedIndex)];
            else sub["hz"] = row.Setting.Value;
            Send(row.Target, row.Source, row.Amount.Value, sub);
        }

        private bool Send(string target, string source, double amount, JObject sub)
        {
            // Aynı kaynağın önceki ayarları (eğri, every…) korunsun: mevcut modülatörün JSON'u üstüne yeni alanlar yazılır
            IAnimatable owner = Owner;
            ModulatorSpec old = owner == null ? null : owner.Modulators.FirstOrDefault(x => x.Target == target && x.Source == source);
            JObject merged = old != null && old.ToJson()[source] is JObject ? (JObject)old.ToJson()[source] : new JObject();
            foreach (JProperty p in sub.Properties()) merged[p.Name] = p.Value;
            var args = new JObject { ["id"] = _ownerId, ["target"] = target, ["source"] = source, ["amount"] = amount, [source] = merged };
            return Run("setModulator", args);
        }

        private bool Run(string command, JObject args)
        {
            if (_session == null || _ownerId == null) return false;
            CommandResult r = _session.Execute(command, args);
            if (!r.Ok)
            {
                _report(r.Errors.Count > 0 ? r.Errors[0].Message + (r.Errors[0].Hint != null ? " (" + r.Errors[0].Hint + ")" : "") : "Modülasyon uygulanamadı.", true);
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
            if (disposing) { _timer.Dispose(); _menu.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
