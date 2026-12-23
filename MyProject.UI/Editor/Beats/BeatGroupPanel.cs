using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor.Shell;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor.Beats
{
    /// <summary>İki düğmeyi yan yana, eşit genişlikte dizen satır.</summary>
    internal sealed class ButtonPair : Panel
    {
        private readonly Control _left, _right;
        public ButtonPair(Control left, Control right)
        {
            _left = left;
            _right = right;
            Height = UiTheme.ControlHeight;
            Controls.Add(left);
            Controls.Add(right);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_left == null) return;
            int w = (Width - UiTheme.Space2) / 2;
            _left.SetBounds(0, 0, w, Height);
            _right.SetBounds(w + UiTheme.Space2, 0, Width - w - UiTheme.Space2, Height);
        }
    }

    /// <summary>
    /// G97 §C: vuruşlara konan grubun sonucu (sağ panel). Ne kondu, nerelere kondu (tıkla git), hepsinin sıklığı ve gücü, ayırma ve kaldırma.
    /// Sıklık ve güç aynı grubu yeniden dizer (replaceGroup); elle değiştirilmiş parça varsa önce sorulur, çünkü o değişiklikler silinir.
    /// </summary>
    public sealed class BeatGroupPanel : Panel
    {
        private const int PageSize = 24;   // 400 yer tek seferde çip olmaz: kafanın bulunduğu 24'lük dilim görünür

        private readonly BeatsToolbar _beats;
        private readonly Func<EditorSession> _session;
        private readonly IEffectSource _effects;
        private readonly StackPanel _stack = new StackPanel();
        private readonly InspectorHeader _header = new InspectorHeader { Dock = DockStyle.Top };
        private readonly ShellLabel _what = new ShellLabel("", false), _edited = new ShellLabel("", false), _whereTitle = new ShellLabel("", true);
        private readonly ChipBar _where = new ChipBar { MaxRows = 6 }, _every = new ChipBar { MaxRows = 2 };
        private readonly RoundButton _prev = new RoundButton { Text = UiText.T("beats.prevPlace") }, _next = new RoundButton { Text = UiText.T("beats.nextPlace") },
            _play = new RoundButton { Text = UiText.T("beats.playFromStart") }, _remove = new RoundButton { Text = UiText.T("beats.removeAll") },
            _detach = new RoundButton { Text = UiText.T("beats.detach"), Height = UiTheme.ControlHeight };
        private readonly ScrubSlider _power = new ScrubSlider { Label = UiText.T("insp.strength"), Description = UiText.T("beats.powerTip"), Minimum = 0.05, Maximum = 4, DefaultValue = 1, Step = 0.05, Decimals = 2, Percent = true, Mark = 1, Stacked = true };
        private List<long> _places = new List<long>();
        private string _groupId;
        private bool _syncing;

        public BeatGroupPanel(BeatsToolbar beats, Func<EditorSession> session, IEffectSource effects)
        {
            _beats = beats;
            _session = session;
            _effects = effects;
            Padding = new Padding(UiTheme.Space2);
            _where.AccessibleName = UiText.T("beats.whereName");
            _every.AccessibleName = UiText.T("beats.whichBeats");
            _every.SetChips(BeatRecipe.EveryChips(), "2");
            foreach (RoundButton b in new[] { _prev, _next, _play, _remove, _detach }) { b.Kind = ButtonKind.Secondary; b.AccessibleName = b.Text; }
            _stack.Add(_what, null, UiTheme.Space2);
            _stack.Add(_edited, null, UiTheme.Space2);
            _stack.Add(_whereTitle, null, UiTheme.Space1 + 2);
            _stack.Add(_where, w => _where.Height, UiTheme.Space2);
            _stack.Add(new ButtonPair(_prev, _next), null, UiTheme.Space1 + 2);
            _stack.Add(new ButtonPair(_play, _remove), null, UiTheme.Space4);
            _stack.Add(new ShellLabel(UiText.T("beats.tuneAll"), true), null, UiTheme.Space1 + 2);
            _stack.Add(new ShellLabel(UiText.T("beats.whichBeats"), false), null, UiTheme.Space1);
            _stack.Add(_every, w => _every.Height, UiTheme.Space3);
            _stack.Add(_power, null, UiTheme.Space3);
            _stack.Add(_detach, null, UiTheme.Space1);
            _stack.Add(new ShellLabel(UiText.T("beats.detachHint"), false));
            Controls.Add(_stack);
            Controls.Add(new Panel { Dock = DockStyle.Top, Height = UiTheme.Space2 });
            Controls.Add(_header);

            _where.SizeChanged += (s, e) => _stack.Arrange();
            _every.SizeChanged += (s, e) => _stack.Arrange();
            _where.SelectionChanged += (s, e) => { if (!_syncing && _where.Selected != null) GoTo(int.Parse(_where.Selected, CultureInfo.InvariantCulture)); };
            _every.SelectionChanged += (s, e) => { if (_syncing) return; var c = new JObject(); BeatRecipe.SetEvery(c, _every.Selected); Rearrange(c); };
            _power.ValueCommitted += (s, e) => CommitPower();
            _prev.Click += (s, e) => Step(false);
            _next.Click += (s, e) => Step(true);
            _play.Click += (s, e) => { var h = PlayFromStart; if (h != null) h(this, EventArgs.Empty); };
            _remove.Click += (s, e) => Run("removeItem", n => UiText.F("beats.removed", n));
            _detach.Click += (s, e) => Run("ungroup", n => UiText.F("beats.detached", n));
        }

        public event EventHandler PlayFromStart;

        // Test/tanı
        internal InspectorHeader Header { get { return _header; } }
        public ChipBar PlaceChips { get { return _where; } }
        public ChipBar EveryChips { get { return _every; } }
        public ScrubSlider PowerSlider { get { return _power; } }
        public RoundButton PrevButton { get { return _prev; } }
        public RoundButton NextButton { get { return _next; } }
        public RoundButton PlayButton { get { return _play; } }
        public RoundButton RemoveButton { get { return _remove; } }
        public RoundButton DetachButton { get { return _detach; } }
        public string GroupId { get { return _groupId; } }
        public IList<long> Places { get { return _places; } }

        private ItemGroup Group { get { return _groupId == null ? null : _session().Document.FindGroup(_groupId); } }

        /// <summary>Grubu gösterir; null = panel boşta. Belge değişince aynı kimlikle yeniden çağrılır.</summary>
        public void Bind(string groupId)
        {
            _groupId = groupId;
            ItemGroup g = Group;
            if (g == null || g.Recipe == null) { _groupId = null; _places = new List<long>(); return; }
            JObject args = g.Recipe.Args;
            _places = BeatRecipe.PlacesOf(_session().Document, g);
            string name = BeatRecipe.NameOf(_effects, args, g.Label);
            string code = BeatRecipe.EffectOf(args);
            EffectDescriptor d = code == null ? null : _effects.Resolve(code);
            _header.SetContent(BeatRecipe.Title(name, args), UiText.F("beats.groupCaption", _places.Count), UiTheme.CategoryColor(d == null ? null : d.Meta.Category));
            _what.Text = UiText.F("beats.resultWhat", _places.Count, name);
            int edited = _beats.Plan(new JObject { ["replaceGroup"] = _groupId }).EditedCount;
            _edited.Text = edited > 0 ? UiText.F("beats.editedCount", edited) : "";
            _syncing = true;
            try
            {
                _every.Selected = BeatRecipe.EveryOf(args);
                _power.Maximum = d == null || args["pack"] != null ? EffectDescriptor.DefaultIntensityMax : d.IntensityMax;
                _power.Value = BeatRecipe.PowerOf(args);
                ShowPlaces(Nearest(PlayheadMs));
            }
            finally { _syncing = false; }
            _stack.Arrange();
        }

        private long PlayheadMs { get { return _beats.PlayheadMs == null ? 0 : _beats.PlayheadMs(); } }

        /// <summary>Oynatma kafasının üstünde durduğu yer (kare yuvarlaması kadar pay); yoksa -1.</summary>
        private int Nearest(long ms) { return _places.FindIndex(p => Math.Abs(p - ms) <= FrameSlackMs); }

        internal const int FrameSlackMs = 45;

        private void ShowPlaces(int current)
        {
            int at = current >= 0 ? current : Math.Max(0, _places.FindLastIndex(p => p <= PlayheadMs));
            int first = at / PageSize * PageSize, count = Math.Min(PageSize, _places.Count - first);
            _whereTitle.Text = _places.Count <= PageSize ? UiText.T("beats.whereTitle") : UiText.F("beats.whereTitlePage", first + 1, first + count, _places.Count);
            _where.SetChips(Enumerable.Range(first, count).Select(i => new KeyValuePair<string, string>(i.ToString(CultureInfo.InvariantCulture), UiText.Number(_places[i] / 1000.0, "0.0"))),
                current < 0 ? null : current.ToString(CultureInfo.InvariantCulture));
        }

        private void GoTo(int index)
        {
            if (index < 0 || index >= _places.Count) return;
            if (_beats.SeekMs != null) _beats.SeekMs(_places[index]);
            _syncing = true;
            try { ShowPlaces(index); }
            finally { _syncing = false; }
        }

        /// <summary>Kafanın bulunduğu yere göre bir önceki / sonraki; uçta öteki uca döner.</summary>
        private void Step(bool forward)
        {
            if (_places.Count == 0) return;
            long now = PlayheadMs;
            int i = forward ? _places.FindIndex(p => p > now + FrameSlackMs) : _places.FindLastIndex(p => p < now - FrameSlackMs);
            GoTo(i >= 0 ? i : forward ? 0 : _places.Count - 1);
        }

        private void CommitPower()
        {
            ItemGroup g = Group;
            if (_syncing || g == null || Math.Abs(BeatRecipe.PowerOf(g.Recipe.Args) - _power.Value) < 1e-6) return;
            var change = new JObject();
            BeatRecipe.SetPower(change, g.Recipe.Args, _power.Value);
            Rearrange(change);
        }

        private void Rearrange(JObject change)
        {
            if (Group == null) return;
            change["replaceGroup"] = _groupId;
            BeatPlan plan = _beats.Plan(change);
            if (plan.Ok && plan.Count == 0) { _beats.ShowStatus(UiText.T("beats.noPlaceKept"), true); Bind(_groupId); return; }
            if (plan.Ok && plan.EditedCount > 0 && !BeatDialogs.Confirm(FindForm(), UiText.T("beats.editedTitle"), UiText.F("beats.editedAsk", plan.EditedCount), UiText.T("beats.rearrange"))) { Bind(_groupId); return; }
            CommandResult r = _session().Execute("placeOnBeats", change);
            if (!r.Ok) { _beats.ShowStatus(EffectListView.ErrorText(r), true); Bind(_groupId); return; }
            _beats.ShowStatus(UiText.F("beats.rearranged", plan.Count), false);
        }

        private void Run(string command, Func<string, string> done)
        {
            ItemGroup g = Group;
            if (g == null) return;
            string name = BeatRecipe.NameOf(_effects, g.Recipe.Args, g.Label);
            CommandResult r = _session().Execute(command, new JObject { ["id"] = _groupId });
            _beats.ShowStatus(!r.Ok ? EffectListView.ErrorText(r) : done(name), !r.Ok);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && IsHandleCreated) BeginInvoke(new Action(() => { if (!IsDisposed) _stack.Arrange(); }));
        }
    }
}
