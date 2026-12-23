using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Entities;
using MyProject.UI.Controls;
using MyProject.UI.Editor.Shell;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor.Beats
{
    /// <summary>
    /// G97 §C: "Vuruşlara efekt koy" sayfası. Ayar değiştikçe motorun planı sorulur (belge değişmez): zaman çizgisinde sarı çizgiler nereye konacağını,
    /// düğme kaç yere konacağını gösterir. "Koy" tek komuttur (tek grup, tek katman, tek geri al).
    /// Ayarlar kontrollerde durur: başka bölüme geçip dönünce kaldığı yerdedir.
    /// </summary>
    public sealed class BeatSetupView : Panel
    {
        private static readonly string[] Suggested = { "flash", "shake", "zoomblur", "radialburst" };

        private readonly BeatsToolbar _beats;
        private readonly Func<EditorSession> _session;
        private readonly IEffectSource _effects;
        private readonly IEditorLibrary _library;
        private readonly StackPanel _stack = new StackPanel();
        private readonly ToolCard _back = new ToolCard(UiText.T("beats.allTools"), UiText.T("beats.placeCard"));
        private readonly ChipBar _what = new ChipBar { MaxRows = 3 }, _every = new ChipBar { MaxRows = 2 };
        private readonly RoundButton _other = new RoundButton { Text = UiText.T("beats.otherEffect"), Kind = ButtonKind.Secondary, Height = UiTheme.ControlHeight };
        private readonly ContextMenuStrip _otherMenu = new ContextMenuStrip();
        private readonly ToggleSwitch _strong = new ToggleSwitch { Text = UiText.T("beats.strongOnlyShort"), Height = UiTheme.ControlHeight }, _byStrength = new ToggleSwitch { Text = UiText.T("beats.powerByBeat"), Height = UiTheme.ControlHeight };
        private readonly ScrubSlider _offset;
        private readonly Panel _footer = new Panel { Dock = DockStyle.Bottom };
        private readonly ShellLabel _summary = new ShellLabel("", false) { Dock = DockStyle.Top };
        private readonly RoundButton _place = new RoundButton { Kind = ButtonKind.Strong, Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight + UiTheme.Space3 };
        private readonly List<KeyValuePair<string, string>> _choices = new List<KeyValuePair<string, string>>();
        private readonly Dictionary<string, JObject> _sources = new Dictionary<string, JObject>(StringComparer.Ordinal);   // çip → effect / preset / pack argümanı

        public BeatSetupView(BeatsToolbar beats, Func<EditorSession> session, IEffectSource effects, IEditorLibrary library)
        {
            _beats = beats;
            _session = session;
            _effects = effects;
            _library = library;
            foreach (string code in Suggested)
            {
                EffectDescriptor d = effects.Resolve(code);
                if (d != null) AddChoice("fx:" + code, EffectText.Name(d), new JObject { ["effect"] = code });
            }
            _what.AccessibleName = UiText.T("beats.whatToPlace");
            _what.SetChips(_choices, _choices.Count > 0 ? _choices[0].Key : null);
            _every.AccessibleName = UiText.T("beats.whichBeats");
            _every.SetChips(BeatRecipe.EveryChips(), "2");
            _offset = BeatDialogs.ArgSlider("placeOnBeats", "offsetMs", UiText.T("beats.shift"), PlaceOnBeatsChoice.DefaultOffsetMs, 10, UiText.T("beats.offsetHelp"));
            _offset.Dock = DockStyle.None;
            _offset.Stacked = true;
            _offset.Unit = "ms";
            _offset.SoftMinimum = -500;
            _offset.SoftMaximum = 500;
            _strong.AccessibleName = _strong.Text;
            _byStrength.AccessibleName = _byStrength.Text;
            ThemeToolStripRenderer.Style(_otherMenu);

            _stack.Add(_back, null, UiTheme.Space3);
            _stack.Add(new ShellLabel(UiText.T("beats.whatToPlace"), true), null, UiTheme.Space1 + 2);
            _stack.Add(_what, w => _what.Height, UiTheme.Space1 + 2);
            _stack.Add(_other, null, UiTheme.Space3);
            _stack.Add(new ShellLabel(UiText.T("beats.whichBeats"), true), null, UiTheme.Space1 + 2);
            _stack.Add(_every, w => _every.Height, UiTheme.Space2);
            _stack.Add(_strong, null, UiTheme.Space1);
            _stack.Add(_byStrength, null, UiTheme.Space2);
            _stack.Add(_offset, null, UiTheme.Space2);
            _footer.Controls.Add(_summary);
            _footer.Controls.Add(_place);
            _footer.Padding = new Padding(0, UiTheme.Space2, 0, 0);
            Controls.Add(_stack);
            Controls.Add(_footer);

            _back.Click += (s, e) => { var h = Closed; if (h != null) h(this, EventArgs.Empty); };
            _other.Click += (s, e) => { FillOtherMenu(); _otherMenu.Show(_other, new Point(0, _other.Height)); };
            _place.Click += (s, e) => PlaceOrFind();
            _what.SizeChanged += (s, e) => _stack.Arrange();
            _every.SizeChanged += (s, e) => _stack.Arrange();
            _what.SelectionChanged += (s, e) => RefreshPlan();
            _every.SelectionChanged += (s, e) => RefreshPlan();
            _strong.CheckedChanged += (s, e) => RefreshPlan();
            _byStrength.CheckedChanged += (s, e) => RefreshPlan();
            _offset.ValueChanged += (s, e) => RefreshPlan();
        }

        public event EventHandler Closed;
        /// <summary>Konan grubun kimliği.</summary>
        public event Action<string> Placed;
        /// <summary>Konacak yerler değişti (zaman çizgisindeki sarı çizgiler).</summary>
        public event EventHandler PlacesChanged;

        /// <summary>Konacak vuruşların anları (ms); plan yoksa ya da hatalıysa boş.</summary>
        public IList<long> Places { get; private set; } = new long[0];

        // Test/tanı
        public ChipBar WhatChips { get { return _what; } }
        public ChipBar EveryChips { get { return _every; } }
        public ToggleSwitch StrongToggle { get { return _strong; } }
        public ToggleSwitch ByStrengthToggle { get { return _byStrength; } }
        public ScrubSlider OffsetSlider { get { return _offset; } }
        public RoundButton PlaceButton { get { return _place; } }
        public RoundButton OtherButton { get { return _other; } }
        public ContextMenuStrip OtherMenu { get { return _otherMenu; } }
        public ToolCard BackCard { get { return _back; } }
        public string Summary { get { return _summary.Text; } }

        private void AddChoice(string key, string title, JObject source)
        {
            if (_sources.ContainsKey(key)) return;
            _sources[key] = source;
            _choices.Add(new KeyValuePair<string, string>(key, title));
        }

        /// <summary>Menüden seçilen: çip olarak eklenir ve seçilir, sonraki seferde elinin altında durur.</summary>
        private void Choose(string key, string title, JObject source)
        {
            AddChoice(key, title, source);
            _what.SetChips(_choices, key);
            _stack.Arrange();
            RefreshPlan();
        }

        /// <summary>Bütün efektler kategorilere, kayıtlı ayarlar ve kombolar kendi alt menülerine ayrılır.</summary>
        private void FillOtherMenu()
        {
            foreach (ToolStripItem old in _otherMenu.Items.Cast<ToolStripItem>().ToList()) old.Dispose();
            _otherMenu.Items.Clear();
            var groups = new Dictionary<string, List<ToolStripItem>>(StringComparer.Ordinal);
            foreach (string code in _effects.Codes)
            {
                EffectDescriptor d = _effects.Resolve(code);
                if (d == null || d.IsGenerator) continue;
                string effect = code, title = EffectText.Name(d);
                string group = code.StartsWith("user/", StringComparison.Ordinal) ? UiText.T("library.myEffects") : EffectText.Category(EffectCategories.Normalize(d.Meta.Category));
                AddTo(groups, group, title, () => Choose("fx:" + effect, title, new JObject { ["effect"] = effect }));
            }
            if (_library != null)
            {
                try
                {
                    foreach (PresetChoice p in _library.GetPresets())
                    {
                        PresetChoice preset = p;
                        AddTo(groups, UiText.T("shell.groupPreset"), p.Name, () =>
                        {
                            JObject args = EffectListView.PresetArgs(preset, 0);
                            args.Remove("startMs");
                            Choose("preset:" + preset.PresetId, preset.Name, new JObject { ["preset"] = args });
                        });
                    }
                    // Zaman çizgisinden kaydedilen kombo (içeriği klip, yazı da olabilir) vuruşlara dizilemez; motor yalnız efekt listesi alır
                    foreach (PackChoice p in _library.GetPacks().Where(x => x.Content == null))
                    {
                        PackChoice pack = p;
                        AddTo(groups, UiText.T("shell.combo"), p.Name, () => ChoosePack(pack));
                    }
                }
                catch (Exception ex) { _beats.ShowStatus(UiText.F("editor.presetsUnreadable", ex.Message), true); }
            }
            foreach (var g in groups)
            {
                var item = new ToolStripMenuItem(g.Key);
                item.DropDownItems.AddRange(g.Value.ToArray());
                ThemeToolStripRenderer.Style(item.DropDown);
                _otherMenu.Items.Add(item);
            }
        }

        private static void AddTo(Dictionary<string, List<ToolStripItem>> groups, string group, string title, Action run)
        {
            List<ToolStripItem> list;
            if (!groups.TryGetValue(group, out list)) groups[group] = list = new List<ToolStripItem>();
            list.Add(new ToolStripMenuItem(title.Replace("&", "&&"), null, (s, e) => run()));
        }

        private void ChoosePack(PackChoice pack)
        {
            DataResult<JObject> r = _library.GetPackPlacement(pack.PackId);
            if (!r.Success || !(r.Data["items"] is JArray)) { _beats.ShowStatus(r.Success ? UiTerms.ComboReadFailed : UiTerms.Localize(r.Message), true); return; }
            Choose("pack:" + pack.PackId, pack.Name, new JObject { ["pack"] = new JObject { ["label"] = pack.Name, ["items"] = r.Data["items"].DeepClone() } });
        }

        /// <summary>Şu anki ayarların placeOnBeats argümanları; efekt seçilmediyse null.</summary>
        public JObject Args()
        {
            JObject source;
            if (_what.Selected == null || !_sources.TryGetValue(_what.Selected, out source)) return null;
            var args = (JObject)source.DeepClone();
            BeatRecipe.SetEvery(args, _every.Selected);
            args["offsetMs"] = (int)_offset.Value;
            if (_strong.Checked) args["minStrength"] = PlaceOnBeatsChoice.StrongThreshold;
            if (_byStrength.Checked) args["intensityByStrength"] = true;
            args["layer"] = "free";
            return args;
        }

        /// <summary>Planı motordan yeniden okur (ayar ya da belge değişince; sayfa görünürken).</summary>
        public void RefreshPlan()
        {
            JObject args = Args();
            IList<long> places = new long[0];
            string text;
            bool can = false;
            if (_beats.Grid == null) { text = _beats.Tempo.HasOldAnalysis() ? UiText.T("beats.tempoOldAnalysisShort") : UiText.T("beats.findFirst"); _place.Text = BeatsToolbar.FindBeatsText; can = !_beats.Busy; }
            else
            {
                BeatPlan plan = args == null ? null : _beats.Plan(args);
                if (plan == null || !plan.Ok) text = plan == null ? "" : EngineText.Line(plan.Errors[0]);
                else
                {
                    places = plan.Places.Select(p => p.BeatMs).ToList();
                    int same = plan.Skipped.Count(x => x.Reason == BeatSkip.SameEffect);
                    text = plan.Count == 0 ? (same > 0 ? UiText.T("beats.allTaken") : UiText.T("beats.noBeatsInSelection")) : UiText.F("beats.willPlaceLines", plan.Count) + (same > 0 ? " " + UiText.F("beats.takenSkipped", same) : "");
                }
                can = places.Count > 0;
                _place.Text = UiText.F("beats.placeN", places.Count);
            }
            _place.AccessibleName = _place.Text;
            _place.Enabled = can && Enabled;
            _summary.Text = text;
            LayoutFooter();
            Places = places;
            var h = PlacesChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void LayoutFooter()
        {
            _summary.Height = _summary.HeightFor(Math.Max(1, Width)) + UiTheme.Space2;
            _footer.Height = _footer.Padding.Top + _summary.Height + _place.Height;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutFooter(); }

        private void PlaceOrFind()
        {
            if (_beats.Grid == null) { _beats.FindBeatsAsync(); RefreshPlan(); return; }
            JObject args = Args();
            CommandResult r = _session().Execute("placeOnBeats", args);
            if (!r.Ok || r.BeatPlans.Count == 0 || r.BeatPlans[0].Count == 0) { _beats.ShowStatus(r.Ok ? EngineText.Warnings(r).FirstOrDefault() : EffectListView.ErrorText(r), true); return; }
            BeatPlan plan = r.BeatPlans[0];
            _beats.ShowStatus(UiText.F("beats.placedAt", plan.Count, BeatRecipe.NameOf(_effects, args, null)), false);
            var h = Placed;
            if (h != null) h(plan.GroupId);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && IsHandleCreated) BeginInvoke(new Action(() => { if (!IsDisposed) { _stack.Arrange(); LayoutFooter(); } }));
        }

        protected override void Dispose(bool disposing) { if (disposing) _otherMenu.Dispose(); base.Dispose(disposing); }
    }
}
