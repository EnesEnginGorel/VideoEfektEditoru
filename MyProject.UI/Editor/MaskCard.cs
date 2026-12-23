using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// G70: efekt denetçisinin UiText.T("common.mask") kartı — LayerInspector'daki klip maskesi kartıyla aynı içerik: Şekil (Yok / Dikdörtgen / Elips), Ters,
    /// "Maskeyi tuvalde düzenle" ve maske varken X / Y / genişlik / yükseklik / yumuşaklık satırları (◀ ◆ ▶, mask.* yolları).
    /// Maske = efektin YALNIZ o bölgede görünmesi (Ters: bölgenin dışında). İş mantığı yok: her değişiklik bir EditorSession komutudur
    /// (setMask / setKeyframe / removeKeyframe; değer yazma kuralı PropertyEdit).
    /// </summary>
    public sealed class MaskCard : UserControl
    {
        public static string EditText { get { return UiText.T("common.maskEdit"); } }
        public static string EndEditText { get { return UiText.T("common.maskEditEnd"); } }

        private sealed class Field
        {
            public string Path;
            public double Scale;
            public KeyframeRow Row;
        }

        private readonly CardPanel _card = new CardPanel();
        private readonly ToolTip _tips = new ToolTip();
        private readonly RoundComboBox _shape = new RoundComboBox();
        private readonly ToggleSwitch _invert = new ToggleSwitch { Text = "" };
        private readonly RoundButton _edit = new RoundButton { Text = EditText, Kind = ButtonKind.Secondary };
        private readonly Panel _editRow = new Panel();
        private ParamRow _invertRow;
        private readonly List<Field> _fields = new List<Field>();
        private readonly List<Control> _items = new List<Control>();   // görsel sırayla

        private EditorSession _session;
        private IEffectSource _effects;
        private Func<long> _playhead = () => 0;
        private Action<long> _seek = ms => { };
        private Func<bool> _autoKey = () => false;
        private Func<GizmoController> _gizmoProvider = () => null;
        private GizmoController _gizmo;
        private Action<string, bool> _report = (t, e) => { };
        private string _id;
        private bool _loading;
        private bool _executing;
        private bool _hasMask;
        private string _gesture;
        private int _gestureCounter;

        public MaskCard()
        {
            Dock = DockStyle.Top;
            Padding = new Padding(0, 0, 0, UiTheme.Space2);

            _card.HeaderText = UiText.T("common.mask");
            _card.Flat = true;          // G98 Aşama 2: "Bölge" sekmesi zaten başlık
            _card.ShowHeader = false;
            _card.Dock = DockStyle.Fill;

            _shape.AccessibleName = UiText.T("common.maskShape");
            _shape.Items.Add(UiText.T("common.none"));
            _shape.Items.Add(UiText.T("common.rectangle"));
            _shape.Items.Add(UiText.T("common.ellipse"));
            _items.Add(new ParamRow(UiText.T("common.shape"), UiText.T("mask.shapeTip"), _shape, 0, null));
            AddField("mask.x", UiText.T("common.maskX"), UiText.T("mask.xTip"), 100, -200, 300, 1, 1, 50);
            AddField("mask.y", UiText.T("common.maskY"), UiText.T("common.maskYTip"), 100, -200, 300, 1, 1, 50);
            AddField("mask.w", UiText.T("common.maskWidth"), UiText.T("common.maskWidthTip"), 100, 0, 400, 1, 0, 60);
            AddField("mask.h", UiText.T("common.maskHeight"), UiText.T("common.maskHeightTip"), 100, 0, 400, 1, 0, 60);
            AddField("mask.feather", UiText.T("common.feather"), UiText.T("common.featherTip"), 100, 0, 50, 1, 0, 0);
            _invert.AccessibleName = UiText.T("common.maskInvertName");
            _invertRow = new ParamRow(UiText.T("common.invert"), UiText.T("mask.invertTip"), _invert, _invert.Width, null);
            _items.Add(_invertRow);
            _tips.SetToolTip(_edit, UiText.T("mask.editTip"));
            _edit.Dock = DockStyle.Top;
            _edit.Height = UiTheme.ControlHeight;
            _editRow.Dock = DockStyle.Top;
            _editRow.Height = UiTheme.ControlHeight + UiTheme.Space2;
            _editRow.Controls.Add(_edit);
            _items.Add(_editRow);
            // Dock = Top: görsel sıranın tersiyle ekle
            for (int i = _items.Count - 1; i >= 0; i--) _card.Controls.Add(_items[i]);
            Controls.Add(_card);

            _shape.SelectedIndexChanged += (s, e) => { if (!_loading) SendShape(); };
            _invert.CheckedChanged += (s, e) => { if (!_loading) SendInvert(); };
            _edit.Click += (s, e) => ToggleCanvasEdit();
            _card.CollapsedChanged += (s, e) => { if (!_card.Collapsed) ApplyRowVisibility(); Relayout(); };
            ApplyRowVisibility();
            Relayout();
        }

        private void AddField(string path, string label, string description, double scale, double min, double max, double step, int decimals, double def)
        {
            var scrub = new ScrubSlider { Label = label, Description = description, Minimum = min, Maximum = max, Step = step, Decimals = decimals, Unit = "%", DefaultValue = def };
            var f = new Field { Path = path, Scale = scale, Row = new KeyframeRow(scrub, null, _tips) };
            scrub.InteractionStarted += (s, e) => { _gesture = NewGesture(); };
            scrub.ValueCommitted += (s, e) => { _gesture = null; };
            scrub.ValueChanged += (s, e) => { if (!_loading) SendValue(f); };
            f.Row.KeyButton.Click += (s, e) => ToggleKey(f);
            f.Row.ClearKeysRequested += (s, e) => { if (Item != null) Run(new JArray(Cmd("clearKeyframes", new JObject { ["id"] = _id, ["path"] = f.Path })), NewGesture()); };
            f.Row.PrevButton.Click += (s, e) => GoToKey(f, false);
            f.Row.NextButton.Click += (s, e) => GoToKey(f, true);
            _fields.Add(f);
            _items.Add(f.Row);
        }

        // ---------------------------------------------------------------- Dış yüz

        public CardPanel Card { get { return _card; } }
        public RoundComboBox ShapeBox { get { return _shape; } }
        public ToggleSwitch InvertSwitch { get { return _invert; } }
        public RoundButton EditButton { get { return _edit; } }
        public string ItemId { get { return _id; } }
        /// <summary>Bir alanın kaydırıcısı ("mask.x" …); yoksa null.</summary>
        public ScrubSlider Scrub(string path) { Field f = Find(path); return f == null ? null : f.Row.Scrub; }
        public EditStripButton KeyButton(string path) { Field f = Find(path); return f == null ? null : f.Row.KeyButton; }
        public EditStripButton PrevKeyButton(string path) { Field f = Find(path); return f == null ? null : f.Row.PrevButton; }
        public EditStripButton NextKeyButton(string path) { Field f = Find(path); return f == null ? null : f.Row.NextButton; }
        /// <summary>Maske satırları (X, Y, …) görünüyor mu? (Yalnız maske varken.)</summary>
        public bool RowsShown { get { return _hasMask; } }

        private Field Find(string path) { return _fields.FirstOrDefault(f => f.Path == path); }

        public void Attach(EditorSession session, IEffectSource effects, Func<long> playheadMs, Action<long> seekMs, Func<bool> autoKey,
            Func<GizmoController> gizmo, Action<string, bool> report)
        {
            _session = session;
            _effects = effects;
            if (playheadMs != null) _playhead = playheadMs;
            if (seekMs != null) _seek = seekMs;
            if (autoKey != null) _autoKey = autoKey;
            if (gizmo != null) _gizmoProvider = gizmo;
            if (report != null) _report = report;
        }

        /// <summary>Gösterilen efekt değişti (null = yok).</summary>
        public void Bind(string effectId)
        {
            if (effectId != _id)
            {
                _gesture = null;
                GizmoController g = Gizmo;
                if (g != null && g.MaskTargetId != null && g.MaskTargetId != effectId) g.EndMaskEdit();
            }
            _id = effectId;
            Reload();
        }

        /// <summary>Belge ya da oynatma kafası değişti: şekil, satır görünürlüğü, değerler ve ◆ durumları belgeden.</summary>
        public void Reload()
        {
            if (_executing) return;
            EffectItem item = Item;
            if (item == null) return;
            MaskData m = item.Mask;
            bool had = _hasMask;
            _hasMask = m != null;
            _loading = true;
            try
            {
                _shape.SelectedIndex = m == null ? 0 : (m.Shape == "ellipse" ? 2 : 1);
                _invert.Checked = m != null && m.Invert;
                if (m != null)
                {
                    long local = LocalMs(item);
                    foreach (Field f in _fields)
                    {
                        ScrubSlider s = f.Row.Scrub;
                        if (s.IsDragging || s.IsEditing) continue;
                        s.Value = Animatable.ValueAt(item, f.Path, local) * f.Scale;
                    }
                }
            }
            finally { _loading = false; }
            bool resized = false;
            foreach (Field f in _fields) f.Row.SetState(KeyframeState.Of(item, f.Path, LocalMs(item)));
            SyncEditButton();
            if (had != _hasMask) { ApplyRowVisibility(); resized = true; }
            DockOrder.Keep(_card, _items);
            if (resized) Relayout();
        }

        // ---------------------------------------------------------------- Komutlar

        private EffectItem Item { get { return _session == null || _id == null ? null : _session.Document.FindItem(_id); } }

        private long LocalMs(EffectItem item) { return Math.Max(0, _playhead() - _session.Document.OriginOf(item)); }

        private string NewGesture() { return "mask-" + (++_gestureCounter); }

        private void SendShape()
        {
            EffectItem item = Item;
            if (item == null) return;
            int i = _shape.SelectedIndex;
            if (i <= 0)
            {
                if (item.Mask == null) return;
                Run(new JArray(Cmd("setMask", new JObject { ["id"] = _id, ["mask"] = JValue.CreateNull() })), NewGesture());
                return;
            }
            MaskData cur = item.Mask ?? new MaskData { X = 0.5, Y = 0.5, W = 0.6, H = 0.6 };
            Run(SetMaskKeepingKeys(item, cur, i == 1 ? "rect" : "ellipse", cur.Invert), NewGesture());
        }

        private void SendInvert()
        {
            EffectItem item = Item;
            if (item == null || item.Mask == null) return;
            Run(SetMaskKeepingKeys(item, item.Mask, item.Mask.Shape, _invert.Checked), NewGesture());
        }

        /// <summary>
        /// setMask motorda eski mask.* anahtarlarını siler. Şekil / Ters değişirken kullanıcının maske animasyonu kaybolmasın diye
        /// anahtarlar aynı Batch'te geri yazılır (tek Geri Al adımı).
        /// </summary>
        private JArray SetMaskKeepingKeys(EffectItem item, MaskData m, string shape, bool invert)
        {
            var cmds = new JArray
            {
                Cmd("setMask", new JObject
                {
                    ["id"] = _id,
                    ["mask"] = new JObject { ["shape"] = shape, ["x"] = m.X, ["y"] = m.Y, ["w"] = m.W, ["h"] = m.H, ["feather"] = m.Feather, ["invert"] = invert }
                })
            };
            foreach (var kv in item.Animations.Where(k => k.Key.StartsWith("mask.", StringComparison.Ordinal)))
                foreach (Keyframe k in kv.Value)
                    cmds.Add(Cmd("setKeyframe", new JObject { ["id"] = _id, ["path"] = kv.Key, ["tMs"] = k.TMs, ["v"] = k.V, ["ease"] = k.Ease }));
            return cmds;
        }

        private void SendValue(Field f)
        {
            if (Item == null || !_hasMask) return;
            double v = f.Row.Scrub.Value / f.Scale;
            JArray cmds = PropertyEdit.Build(_session.Document, _effects, _id, f.Path, v, _playhead(), _autoKey());
            Run(cmds, _gesture ?? NewGesture());
        }

        private void ToggleKey(Field f)
        {
            EffectItem item = Item;
            if (item == null || item.Mask == null) return;
            long local = LocalMs(item);
            var args = new JObject { ["id"] = _id, ["path"] = f.Path, ["tMs"] = local };
            string command = "removeKeyframe";
            if (!KeyframeState.Of(item, f.Path, local).Here)
            {
                command = "setKeyframe";
                args["v"] = Animatable.ValueAt(item, f.Path, local);   // anahtar o anki değeri sabitler
            }
            Run(new JArray(Cmd(command, args)), NewGesture());
        }

        private void GoToKey(Field f, bool next)
        {
            EffectItem item = Item;
            List<Keyframe> keys;
            if (item == null || !item.Animations.TryGetValue(f.Path, out keys)) return;
            long local = LocalMs(item);
            Keyframe target = next ? keys.FirstOrDefault(k => k.TMs > local) : keys.LastOrDefault(k => k.TMs < local);
            if (target == null) { _report(next ? UiText.T("common.noNextKeyframe") : UiText.T("common.noPrevKeyframe"), false); return; }
            _seek(_session.Document.OriginOf(item) + target.TMs);
            Reload();
        }

        private static JObject Cmd(string name, JObject args) { return new JObject { ["command"] = name, ["args"] = args }; }

        private void Run(JArray cmds, string gesture)
        {
            if (cmds.Count == 0) return;
            _executing = true;
            CommandResult r;
            try { r = _session.ExecuteGesture(gesture, cmds); }
            finally { _executing = false; }
            if (!r.Ok)
            {
                _report(EffectListView.ErrorText(r), true);
                if (IsHandleCreated) BeginInvoke(new Action(Reload)); else Reload();
                return;
            }
            Reload();
        }

        // ---------------------------------------------------------------- Tuvalde düzenleme

        private GizmoController Gizmo
        {
            get
            {
                if (_gizmo == null)
                {
                    _gizmo = _gizmoProvider();
                    if (_gizmo != null) _gizmo.StateChanged += (s, e) => SyncEditButton();
                }
                return _gizmo;
            }
        }

        private bool Editing { get { return _gizmo != null && _gizmo.Mode == GizmoMode.Mask && _gizmo.MaskTargetId == _id && _id != null; } }

        private void ToggleCanvasEdit()
        {
            GizmoController g = Gizmo;
            EffectItem item = Item;
            if (g == null) { _report(UiText.T("mask.editorOnly"), true); return; }
            if (item == null || item.Mask == null) return;
            if (Editing) { g.EndMaskEdit(); _report(UiText.T("mask.editClosed"), false); }
            else
            {
                g.EditMask(_id);
                _report(UiText.T("mask.editStarted"), false);
            }
            SyncEditButton();
        }

        private void SyncEditButton()
        {
            // Maske kaldırıldıysa tuval kipi de kapanır
            if (_gizmo != null && _gizmo.MaskTargetId == _id && !_hasMask && _id != null) _gizmo.EndMaskEdit();
            _edit.Text = Editing ? EndEditText : EditText;
            _edit.Enabled = _hasMask;
        }

        // ---------------------------------------------------------------- Yerleşim

        private void ApplyRowVisibility()
        {
            if (_card.Collapsed) return;
            foreach (Field f in _fields) f.Row.Visible = _hasMask;
            _invertRow.Visible = _hasMask;
            DockOrder.Keep(_card, _items);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);   // satırların penceresi burada oluşabilir
            if (Visible) DockOrder.Keep(_card, _items);
        }

        /// <summary>Maske yokken sayı satırları ve UiText.T("common.invert") yer tutmaz.</summary>
        private bool Counted(Control c)
        {
            return _hasMask || !(c is KeyframeRow || ReferenceEquals(c, _invertRow));
        }

        private void Relayout()
        {
            int content = 0;
            foreach (Control c in _items) if (Counted(c)) content += c.Height;
            int card = _card.Collapsed ? _card.HeaderHeight + UiTheme.Space1 : _card.Padding.Vertical + content;
            int total = card + Padding.Vertical;
            if (Height != total) Height = total;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tips.Dispose();
            base.Dispose(disposing);
        }
    }
}
