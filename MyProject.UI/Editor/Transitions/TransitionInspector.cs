using System;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// G53: seçili geçişin sağ panel denetçisi: ad, süre (ms), hizalama (Orta / Başlangıç / Bitiş) ve geçişin parametreleri (mevcut ParamPanel).
    /// Form yalnız Bind(kimlik) der; her değişiklik tek EditorSession komutudur (setTransition).
    /// </summary>
    public sealed class TransitionInspector : UserControl
    {
        private static readonly string[] AlignNames = { "Orta", "Başlangıç", "Bitiş" };
        private readonly Label _title = new Label { Dock = DockStyle.Top, Height = UiTheme.RowHeight * 2, Font = UiTheme.HeaderFont, Padding = new Padding(UiTheme.Space2) };
        private readonly Label _info = new Label { Dock = DockStyle.Top, Height = UiTheme.RowHeight * 2, ForeColor = UiTheme.MutedText, Padding = new Padding(UiTheme.Space2, 0, UiTheme.Space2, 0) };
        private readonly ScrubSlider _duration = new ScrubSlider();
        private readonly SegmentedTabs _align = new SegmentedTabs();
        private readonly ParamPanel _panel = new ParamPanel();
        private EditorSession _session;
        private Action<string, bool> _report = (t, e) => { };
        private bool _loading;

        public string ItemId { get; private set; }
        public ScrubSlider DurationBox { get { return _duration; } }
        public SegmentedTabs AlignTabs { get { return _align; } }
        public ParamPanel Params { get { return _panel; } }

        public TransitionInspector()
        {
            UiTheme.Apply(this);
            _duration.Label = "Süre";
            _duration.Description = "Geçişin süresi (ms). Klipler kısaysa uygulanan süre kısalır.";
            _duration.Minimum = TransitionRules.MinDurationMs;
            _duration.Maximum = TransitionRules.MaxDurationMs;
            _duration.IsInteger = true;
            _duration.Step = 10;
            _duration.Unit = "ms";
            _duration.Dock = DockStyle.Top;
            _duration.Height = UiTheme.ControlHeight + UiTheme.Space2;
            foreach (string n in AlignNames) _align.Items.Add(n);
            _align.Dock = DockStyle.Top;
            _align.Height = UiTheme.ControlHeight + 2 * (UiTheme.FocusRingWidth + UiTheme.FocusRingGap);
            _align.AccessibleName = "Geçiş hizalaması";
            _panel.Dock = DockStyle.Fill;
            _panel.EnvelopeExternal = true;   // geçişte zarf yok
            _panel.FitToContent = false;
            Controls.Add(_panel);
            Controls.Add(_align);
            Controls.Add(_duration);
            Controls.Add(_info);
            Controls.Add(_title);
            Visible = false;

            _duration.ValueChanged += (s, e) => { if (!_loading) Send(new JObject { ["durationMs"] = (long)_duration.Value }); };
            _align.SelectedIndexChanged += (s, e) =>
            {
                if (_loading || _align.SelectedIndex < 0) return;
                Send(new JObject { ["align"] = TransitionRules.Aligns[_align.SelectedIndex] });
            };
            _panel.ValuesChanged += (s, e) =>
            {
                if (_loading || ItemId == null) return;
                JObject v = _panel.GetValues();
                if (v != null && v["params"] != null) Send(new JObject { ["params"] = v["params"].DeepClone() });
            };
        }

        public void Attach(EditorSession session, Action<string, bool> report)
        {
            _session = session;
            if (report != null) _report = report;
        }

        private void Send(JObject args)
        {
            if (_session == null || ItemId == null) return;
            args["id"] = ItemId;
            CommandResult r = _session.Execute("setTransition", args);
            if (!r.Ok) _report(EffectListView.ErrorText(r), true);
        }

        /// <summary>Geçişi bağlar (null = boş). Belge değişince OnDocumentChanged yeniden okur.</summary>
        public void Bind(string id)
        {
            ItemId = id;
            Refresh2();
        }

        public void OnDocumentChanged() { Refresh2(); }

        private void Refresh2()
        {
            if (_session == null || ItemId == null) return;
            Track track;
            TransitionItem tr = TransitionRules.Find(_session.Document, ItemId, out track);
            if (tr == null) return;
            EffectDescriptor d = TransitionLibrary.Resolve(tr.Transition);
            _loading = true;
            try
            {
                _title.Text = "⇄ " + (d != null ? d.Meta.Name : tr.Transition);
                TransitionWindow w = TransitionRules.Window(track, tr);
                _info.Text = (d != null ? d.Meta.Description : "") + (w != null && w.Shortened ? " Klipler kısa: " + w.DurationMs + " ms uygulanıyor." : "");
                if ((long)_duration.Value != tr.DurationMs) _duration.Value = tr.DurationMs;
                int ai = Array.IndexOf(TransitionRules.Aligns, tr.Align);
                if (_align.SelectedIndex != ai) _align.SelectedIndex = ai;
                if (d != null) _panel.Bind(d, new JObject { ["params"] = tr.Params.DeepClone() });
            }
            finally { _loading = false; }
        }
    }
}
