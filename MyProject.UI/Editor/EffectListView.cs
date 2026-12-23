using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Belgedeki efekt öğelerini sırasıyla listeler; ekle/sil/sırala. İş mantığı yok: her düğme bir EditorSession komutudur,
    /// sonuç Ok değilse hata metni StatusChanged ile bildirilir (form durum çubuğunda gösterir).
    /// </summary>
    public class EffectListView : UserControl
    {
        private sealed class Choice
        {
            public string Code;
            public string Text;
            public override string ToString() { return Text; }
        }

        private sealed class Row
        {
            public string Id;
            public string Code;
            public long StartMs;
            public string Text;
            /// <summary>Efektin görünen adı (iletilerde; iç kimlik kullanıcıya gösterilmez).</summary>
            public string Name;
            /// <summary>Efektin izi ve o izin zincirindeki sırası (moveItem sırası izin içindedir).</summary>
            public string TrackId;
            public int Index;
            public override string ToString() { return Text; }
        }

        private readonly RoundComboBox _picker = new RoundComboBox();
        private readonly Button _add = new RoundButton();
        private readonly Button _remove = new RoundButton();
        private readonly Button _up = new RoundButton();
        private readonly Button _down = new RoundButton();
        private readonly ListBox _list = new ListBox();

        private readonly RoundComboBox _presetPicker = new RoundComboBox();
        private readonly Button _presetApply = new RoundButton();
        private readonly TableLayoutPanel _presetRow = new TableLayoutPanel();

        private EditorSession _session;
        private IEffectSource _effects;
        private IEditorLibrary _library;
        private Func<long> _playheadMs;
        private Action<long> _seekMs;
        private bool _refreshing;
        private string _selectedId;

        public EffectListView()
        {
            _presetPicker.Dock = DockStyle.Fill;
            _presetApply.Text = UiText.T("fxList.apply");
            _presetApply.Dock = DockStyle.Fill;
            _presetApply.Height = UiTheme.ButtonHeight;
            _presetRow.Dock = DockStyle.Top;
            _presetRow.ColumnCount = 3;
            _presetRow.RowCount = 1;
            _presetRow.Height = UiTheme.ButtonHeight + UiTheme.Gap;
            _presetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.LabelWidth / 2));
            _presetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _presetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ButtonWidth));
            _presetRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _presetRow.Controls.Add(MakeRowLabel(UiText.T("fxList.presetLabel")), 0, 0);
            _presetRow.Controls.Add(_presetPicker, 1, 0);
            _presetRow.Controls.Add(_presetApply, 2, 0);
            _presetRow.Visible = false;

            _picker.Dock = DockStyle.Fill;
            _add.Text = UiText.T("fxList.add");
            _remove.Text = UiText.T("common.delete");
            _up.Text = UiText.T("fxList.up");
            _down.Text = UiText.T("fxList.down");
            foreach (Button b in new[] { _add, _remove, _up, _down })
            {
                b.Dock = DockStyle.Fill;
                b.Height = UiTheme.ButtonHeight;
            }
            _list.Dock = DockStyle.Fill;
            _list.IntegralHeight = false;
            _list.BorderStyle = BorderStyle.None;
            _list.AccessibleName = UiText.T("shell.projectEffects");
            // G64: her satırın sağında efekt maliyet rozeti ("≈ 23 ms"); satırı biz çizeriz
            _list.DrawMode = DrawMode.OwnerDrawFixed;
            _list.ItemHeight = UiTheme.RowHeight;
            _list.DrawItem += OnDrawItem;
            _list.MouseMove += OnListMouseMove;

            var top = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 3, RowCount = 1, Height = UiTheme.ButtonHeight + UiTheme.Gap };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.LabelWidth / 2));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ButtonWidth));
            top.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            top.Controls.Add(MakeRowLabel(UiText.T("fxList.effectLabel")), 0, 0);
            top.Controls.Add(_picker, 1, 0);
            top.Controls.Add(_add, 2, 0);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 3, RowCount = 1, Height = UiTheme.ButtonHeight + UiTheme.Gap };
            for (int i = 0; i < 3; i++) bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
            bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            bottom.Controls.Add(_remove, 0, 0);
            bottom.Controls.Add(_up, 1, 0);
            bottom.Controls.Add(_down, 2, 0);

            BuildClipPanel();   // G70

            // Fill denetim önce eklenir (Dock sırası)
            Controls.Add(_list);
            Controls.Add(bottom);
            Controls.Add(_presetRow);   // Top'lar: sonradan eklenen üstte olur → sıra yukarıdan: Efekt seçici, ipucu, Preset
            Controls.Add(new Label
            {
                Text = UiText.T("fxList.orDrag"),
                Dock = DockStyle.Top,
                Height = UiTheme.RowHeight / 2 + UiTheme.SmallGap,
                ForeColor = UiTheme.MutedText,
                TextAlign = System.Drawing.ContentAlignment.MiddleLeft
            });
            Controls.Add(_clipPanel);   // G70: yalnız klip seçiliyken görünür; efekt seçicinin hemen altında
            Controls.Add(top);
            Padding = new Padding(UiTheme.SmallGap);

            _presetApply.Click += (s, e) => ApplyPreset();
            _list.SelectedIndexChanged += (s, e) => { if (!_refreshing) UpdateSelection(); };
            _add.Click += (s, e) => AddSelected();
            _remove.Click += (s, e) => RemoveSelected();
            _up.Click += (s, e) => MoveSelected(-1);
            _down.Click += (s, e) => MoveSelected(1);
            _list.DoubleClick += (s, e) => SeekToSelected();
        }

        // ---------------------------------------------------------------- G70: seçili klibe efekt

        public static string AddToClipText { get { return UiText.T("fxList.addToClip"); } }
        public static string AddPresetToClipText { get { return UiText.T("fxList.addPresetToClip"); } }
        public static string AddToTrackText { get { return UiText.T("fxList.addToTrack"); } }

        private readonly Panel _clipPanel = new Panel();
        private readonly RoundButton _addToClip = new RoundButton { Text = AddToClipText, Kind = ButtonKind.Secondary };
        private readonly RoundButton _presetToClip = new RoundButton { Text = AddPresetToClipText, Kind = ButtonKind.Secondary };
        private readonly Label _clipCaption = new Label();
        private readonly Panel _clipRows = new Panel();
        private readonly List<RoundButton> _clipOpenButtons = new List<RoundButton>();
        private readonly List<RoundButton> _clipDeleteButtons = new List<RoundButton>();
        private string _clipSignature = "";
        private bool _clipPanelShown;
        private ContextMenuStrip _clipDropMenu;

        /// <summary>Zaman çizgisinde tek başına seçili öğenin kimliği (EditorForm verir). Görsel bir klipse "Seçili klibe ekle" yolları açılır.</summary>
        public Func<string> SelectedClipId;

        /// <summary>Bir klip efekti denetçide açılsın: (efekt kimliği, Parametreler sekmesine de geçilsin mi). EditorForm karşılar.</summary>
        public event Action<string, bool> ClipEffectRequested;

        public RoundButton AddToClipButton { get { return _addToClip; } }
        public RoundButton PresetToClipButton { get { return _presetToClip; } }
        /// <summary>Klip bölümü görünüyor mu (görsel bir klip seçiliyken).</summary>
        public bool ClipSectionShown { get { return _clipPanelShown; } }
        public string ClipCaption { get { return _clipPanelShown ? _clipCaption.Text : null; } }
        /// <summary>Seçili klibin efekt satırlarındaki "… — ayarla" düğmeleri (zincir sırasıyla).</summary>
        public IList<RoundButton> ClipEffectButtons { get { return _clipOpenButtons.ToArray(); } }
        public IList<RoundButton> ClipEffectDeleteButtons { get { return _clipDeleteButtons.ToArray(); } }
        /// <summary>Açık "bırakma" menüsü (kapalıysa null) — test için.</summary>
        public ContextMenuStrip ClipDropMenu { get { return _clipDropMenu; } }

        private void BuildClipPanel()
        {
            _clipPanel.Dock = DockStyle.Top;
            _clipPanel.Visible = false;
            foreach (RoundButton b in new[] { _addToClip, _presetToClip }) { b.Dock = DockStyle.Top; b.Height = UiTheme.ControlHeight; }
            _clipCaption.Dock = DockStyle.Top;
            _clipCaption.Height = UiTheme.ControlHeight;
            _clipCaption.TextAlign = ContentAlignment.MiddleLeft;
            _clipCaption.ForeColor = UiTheme.MutedText;
            _clipCaption.AutoEllipsis = true;
            _clipRows.Dock = DockStyle.Top;
            // Dock = Top: görsel sıranın tersiyle ekle
            _clipPanel.Controls.Add(_clipRows);
            _clipPanel.Controls.Add(_clipCaption);
            _clipPanel.Controls.Add(Spacer());
            _clipPanel.Controls.Add(_presetToClip);
            _clipPanel.Controls.Add(Spacer());
            _clipPanel.Controls.Add(_addToClip);
            _costTip.SetToolTip(_addToClip, UiText.T("fxList.addToClipTip"));
            _addToClip.Click += (s, e) => AddSelectedToClip();
            _presetToClip.Click += (s, e) => ApplyPresetToClip();
        }

        private static Panel Spacer() { return new Panel { Dock = DockStyle.Top, Height = UiTheme.Space1 }; }

        private ClipItem TargetClip()
        {
            if (_session == null || SelectedClipId == null) return null;
            string id = SelectedClipId();
            ClipItem clip = id == null ? null : _session.Document.FindClip(id);
            return clip != null && clip.Transform != null && clip.Effects != null ? clip : null;
        }

        /// <summary>Seçim ya da belge değişti: klip bölümünü (düğmeler + seçili klibin efektleri) yeniden kurar.</summary>
        public void RefreshClipSection()
        {
            ClipItem clip = TargetClip();
            _clipPanelShown = clip != null;
            if (clip == null)
            {
                _clipPanel.Visible = false;
                _clipSignature = "";
                return;
            }
            _addToClip.Text = AddToClipText;
            _presetToClip.Visible = _library != null;
            _clipCaption.Text = clip.Effects.Count == 0 ? UiText.F("fxList.clipEmpty", ClipTitle(clip)) : UiText.F("fxList.clipEffects", ClipTitle(clip));

            string signature = clip.Id;
            foreach (EffectItem e in clip.Effects) signature += "|" + e.Id + ":" + e.Effect + ":" + e.Label;
            if (signature != _clipSignature)
            {
                _clipSignature = signature;
                RebuildClipRows(clip);
            }
            int buttons = (_library != null ? 2 : 1) * (UiTheme.ControlHeight + UiTheme.Space1);
            _clipPanel.Height = buttons + (_library != null ? 0 : UiTheme.Space1) + _clipCaption.Height + _clipRows.Height + UiTheme.Space2;
            _clipPanel.Visible = true;
        }

        private void RebuildClipRows(ClipItem clip)
        {
            var old = new List<Control>();
            foreach (Control c in _clipRows.Controls) old.Add(c);
            _clipRows.Controls.Clear();
            _clipOpenButtons.Clear();
            _clipDeleteButtons.Clear();
            var rows = new List<Control>();
            foreach (EffectItem item in clip.Effects)
            {
                string id = item.Id;
                EffectDescriptor d = _effects.Resolve(item.Effect);
                string name = !string.IsNullOrEmpty(item.Label) ? item.Label : d != null ? EffectText.Name(d) : item.Effect;
                var open = new RoundButton { Text = UiText.F("fxList.adjust", name), Kind = ButtonKind.Secondary, Dock = DockStyle.Fill, AccessibleName = UiText.F("fxList.adjustName", name) };
                var delete = new RoundButton { Text = UiText.T("common.delete"), Kind = ButtonKind.Secondary, Dock = DockStyle.Right, Width = UiTheme.ButtonWidth / 2 + UiTheme.Space3, AccessibleName = UiText.F("fxList.deleteName", name) };
                open.Click += (s, e) => RaiseClipEffect(id, true);
                // Silme bu satırı yok eder: komut tıklama bittikten sonra çalışsın
                delete.Click += (s, e) => Later(() => Run("removeItem", new JObject { ["id"] = id }, UiText.F("timeline.deleted", name)));
                var row = new Panel { Dock = DockStyle.Top, Height = UiTheme.ControlHeight + UiTheme.Space1, Padding = new Padding(0, 0, 0, UiTheme.Space1) };
                row.Controls.Add(open);
                row.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space1 });
                row.Controls.Add(delete);
                rows.Add(row);
                _clipOpenButtons.Add(open);
                _clipDeleteButtons.Add(delete);
            }
            for (int i = rows.Count - 1; i >= 0; i--) _clipRows.Controls.Add(rows[i]);
            _clipRows.Height = rows.Count * (UiTheme.ControlHeight + UiTheme.Space1);
            if (old.Count > 0) Later(() => { foreach (Control c in old) c.Dispose(); });
        }

        private void Later(Action action)
        {
            if (IsHandleCreated) BeginInvoke(action); else action();
        }

        private void RaiseClipEffect(string effectId, bool openTab)
        {
            var h = ClipEffectRequested;
            if (h != null) h(effectId, openTab);
        }

        /// <summary>Klip efektinde startMs klibin başına göredir: an klibin içindeyse oradan, değilse klibin başından başlar.</summary>
        private static long ClipLocalStart(ClipItem clip, long atMs)
        {
            return atMs > clip.StartMs && atMs < MyProject.Engine.Timeline.ClipEndMs(clip) ? atMs - clip.StartMs : 0;
        }

        private void AddSelectedToClip()
        {
            var choice = _picker.SelectedItem as Choice;
            if (choice == null) { Report(UiText.T("library.pickEffect"), true); return; }
            ClipItem clip = TargetClip();
            if (clip == null) { Report(UiText.T("fxList.pickClip"), true); return; }
            AddToClip(new JObject { ["effect"] = choice.Code }, clip, ClipLocalStart(clip, _playheadMs()), choice.Code);
        }

        /// <summary>Son açılan "Bu klibe efekt ekle" menüsü (test).</summary>
        public ContextMenuStrip ClipMenu { get; private set; }

        /// <summary>Klibin "Efektler" sekmesindeki "Bu klibe efekt ekle": kategorilere ayrılmış efekt menüsü; seçilen efekt seçili klibe eklenir.</summary>
        public ContextMenuStrip ShowAddToClipMenu(Control below)
        {
            var menu = new ContextMenuStrip();
            ThemeToolStripRenderer.Style(menu);
            var groups = _effects.Codes.Select(code => new { Code = code, D = _effects.Resolve(code) }).Where(x => x.D != null && !x.D.IsGenerator)
                .GroupBy(x => EffectCategories.Normalize(x.D.Meta.Category)).ToDictionary(g => g.Key, g => g.ToList());
            foreach (string category in EffectCategories.All.Where(groups.ContainsKey))
            {
                var parent = new ToolStripMenuItem(EffectText.Category(category));
                ThemeToolStripRenderer.Style(parent.DropDown);
                foreach (var x in groups[category].OrderBy(x => EffectText.Name(x.D), StringComparer.CurrentCulture))
                {
                    string code = x.Code, name = EffectText.Name(x.D);
                    var item = new ToolStripMenuItem(name) { ToolTipText = EffectText.Description(x.D) };
                    item.Click += (s, e) =>
                    {
                        ClipItem clip = TargetClip();
                        if (clip == null) Report(UiText.T("fxList.pickClip"), true);
                        else AddToClip(new JObject { ["effect"] = code }, clip, 0, name);
                    };
                    parent.DropDownItems.Add(item);
                }
                menu.Items.Add(parent);
            }
            ClipMenu = menu;
            menu.Closed += (s, e) => { if (menu.IsHandleCreated) menu.BeginInvoke(new Action(menu.Dispose)); };
            menu.Show(below, new Point(0, below.Height));
            return menu;
        }

        private void ApplyPresetToClip()
        {
            var preset = _presetPicker.SelectedItem as PresetChoice;
            if (preset == null) { Report(UiText.T("fxList.pickPreset"), true); return; }
            ClipItem clip = TargetClip();
            if (clip == null) { Report(UiText.T("fxList.pickClip"), true); return; }
            AddToClip(PresetArgs(preset, 0), clip, ClipLocalStart(clip, _playheadMs()), preset.Name);
        }

        private void AddToClip(JObject args, ClipItem clip, long localStartMs, string title)
        {
            string clipId = clip.Id;
            args["clip"] = clipId;
            args["startMs"] = localStartMs;
            args.Remove("index");
            args.Remove("track");
            CommandResult result = _session.Execute("addEffect", args);
            if (!result.Ok) { Report(ErrorText(result), true); return; }
            Report(UiText.F("fxList.addedToClip", title, ClipTitle(clip), Seconds(localStartMs)), false);
            if (result.CreatedIds.Count > 0) RaiseClipEffect(result.CreatedIds[0], false);
        }

        /// <summary>
        /// Kütüphaneden zaman çizgisine bırakılan efekt / preset, SEÇİLİ klibin süresine denk geldiyse iki seçenekli menü açar
        /// ("Seçili klibe ekle" / "Efekt izine ekle") ve true döner; değilse false (bırakma eskisi gibi efekt izine gider).
        /// </summary>
        /// <param name="addEffectArgs">Efekt izine gidecek addEffect argümanları (efekt, parametre, zarf…).</param>
        /// <param name="addToTrack">"Efekt izine ekle" seçilirse çağrılır.</param>
        public bool OfferClipDrop(JObject addEffectArgs, string title, long atMs, Action addToTrack)
        {
            ClipItem clip = TargetClip();
            if (clip == null || addEffectArgs == null || atMs < clip.StartMs || atMs >= MyProject.Engine.Timeline.ClipEndMs(clip)) return false;
            if (_clipDropMenu != null) _clipDropMenu.Close();
            var menu = new ContextMenuStrip();
            ThemeToolStripRenderer.Style(menu);
            var args = (JObject)addEffectArgs.DeepClone();
            string clipId = clip.Id;
            menu.Items.Add(AddToClipText, null, (s, e) =>
            {
                ClipItem now = _session.Document.FindClip(clipId);
                if (now != null) AddToClip(args, now, ClipLocalStart(now, atMs), title);
            });
            menu.Items.Add(AddToTrackText, null, (s, e) => addToTrack());
            menu.Closed += (s, e) =>
            {
                if (_clipDropMenu == menu) _clipDropMenu = null;
                // Tık, Closed'dan SONRA biter: menü hemen yok edilirse seçilen iş hiç çalışmaz. Kuyruğa menünün kendisi alır;
                // bu panel almaz, çünkü "Liste" sekmesi hiç açılmadıysa panelin penceresi yoktur (Later o zaman beklemeden çalışır).
                menu.BeginInvoke(new Action(menu.Dispose));
            };
            _clipDropMenu = menu;
            menu.Show(Cursor.Position);
            return true;
        }

        // ---------------------------------------------------------------- G64: maliyet rozeti

        private readonly ToolTip _costTip = new ToolTip();

        /// <summary>Satırın efekt maliyeti ölçüldüyse ms; ölçülmediyse false (rozet yok).</summary>
        public bool TryGetRowCost(int index, out double ms)
        {
            ms = 0;
            var row = index >= 0 && index < _list.Items.Count ? _list.Items[index] as Row : null;
            return row != null && EffectCost.TryGet(_effects, row.Code, out ms);
        }

        /// <summary>Satırın rozet dikdörtgeni (liste istemci pikseli); rozet yoksa boş.</summary>
        public Rectangle RowBadgeRect(int index)
        {
            double ms;
            if (!TryGetRowCost(index, out ms) || !CostBadge.IsHeavy(ms)) return Rectangle.Empty;
            Rectangle item = _list.GetItemRectangle(index);
            Size size = CostBadge.Measure();
            return new Rectangle(item.Right - UiTheme.Space2 - size.Width, item.Top + (item.Height - size.Height) / 2, size.Width, size.Height);
        }

        public ListBox ListControl { get { return _list; } }

        private void OnDrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _list.Items.Count) return;
            var row = (Row)_list.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            Color back = selected ? UiTheme.Accent : _list.BackColor;
            Color fore = selected ? UiTheme.AccentText : _list.ForeColor;
            using (var br = new SolidBrush(back)) e.Graphics.FillRectangle(br, e.Bounds);

            Rectangle textArea = new Rectangle(e.Bounds.Left + UiTheme.Space1, e.Bounds.Top, e.Bounds.Width - UiTheme.Space1, e.Bounds.Height);
            double ms;
            if (EffectCost.TryGet(_effects, row.Code, out ms))
            {
                Rectangle area = new Rectangle(e.Bounds.Left, e.Bounds.Top, e.Bounds.Width - UiTheme.Space2, e.Bounds.Height);
                Rectangle badge = CostBadge.DrawRight(e.Graphics, area, ms, selected);
                if (!badge.IsEmpty) textArea.Width = Math.Max(0, badge.Left - UiTheme.Space1 - textArea.Left);
            }
            TextRenderer.DrawText(e.Graphics, row.Text, _list.Font, textArea, fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        private void OnListMouseMove(object sender, MouseEventArgs e)
        {
            int index = _list.IndexFromPoint(e.Location);
            double ms;
            string tip = index >= 0 && RowBadgeRect(index).Contains(e.Location) && TryGetRowCost(index, out ms) ? CostBadge.Tooltip(ms) : "";
            if (_costTip.GetToolTip(_list) != tip) _costTip.SetToolTip(_list, tip);
        }

        private void OnCostMeasured(string code)
        {
            if (!IsDisposed) _list.Invalidate();
        }

        private static Label MakeRowLabel(string text)
        {
            return new Label { Text = text, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        }

        /// <summary>Metin, true = hata.</summary>
        public event Action<string, bool> StatusChanged;

        /// <summary>Seçili öğe (kimlikle) gerçekten değişince tetiklenir; yenileme sırasında kimlik aynı kaldıysa tetiklenmez.</summary>
        public event EventHandler SelectedItemChanged;

        /// <summary>Seçili efekt öğesinin kimliği (fx_2); seçim yoksa null.</summary>
        public string SelectedItemId { get { return _selectedId; } }

        public RoundComboBox PresetPicker { get { return _presetPicker; } }
        public Button PresetApplyButton { get { return _presetApply; } }

        /// <summary>Kimlikle seçer (yoksa seçimi kaldırır).</summary>
        public void SelectById(string id)
        {
            for (int i = 0; i < _list.Items.Count; i++)
                if (((Row)_list.Items[i]).Id == id) { _list.SelectedIndex = i; return; }
            _list.SelectedIndex = -1;
        }

        /// <summary>Preset listesini kütüphaneden yeniden yükler (kütüphane yoksa preset satırı gizli kalır).</summary>
        public void ReloadPresets()
        {
            _presetPicker.Items.Clear();
            _presetRow.Visible = _library != null;
            if (_library == null) return;
            try
            {
                foreach (PresetChoice p in _library.GetPresets()) _presetPicker.Items.Add(p);
            }
            catch (Exception ex)
            {
                Report(UiText.F("fxList.presetsFailed", ex.Message), true);
            }
            if (_presetPicker.Items.Count > 0) _presetPicker.SelectedIndex = 0;
        }

        /// <summary>Listedeki satırların metni (sandbox/tanı).</summary>
        public IList<string> RowTexts
        {
            get
            {
                var r = new List<string>();
                foreach (object o in _list.Items) r.Add(o.ToString());
                return r;
            }
        }

        public int RowCount { get { return _list.Items.Count; } }
        public RoundComboBox Picker { get { return _picker; } }
        public Button AddButton { get { return _add; } }
        public Button RemoveButton { get { return _remove; } }

        public void Select(int index)
        {
            if (index >= 0 && index < _list.Items.Count) _list.SelectedIndex = index;
        }

        public void SelectEffect(string code)
        {
            for (int i = 0; i < _picker.Items.Count; i++)
                if (((Choice)_picker.Items[i]).Code == code) { _picker.SelectedIndex = i; return; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                EffectCost.Measured -= OnCostMeasured;
                _costTip.Dispose();
            }
            base.Dispose(disposing);
        }

        public void Attach(EditorSession session, IEffectSource effects, Func<long> playheadMs, Action<long> seekMs, IEditorLibrary library = null)
        {
            _session = session;
            _effects = effects;
            _library = library;
            EffectCost.Measured -= OnCostMeasured;
            EffectCost.Measured += OnCostMeasured;
            _playheadMs = playheadMs;
            _seekMs = seekMs;
            ReloadPresets();

            _picker.Items.Clear();
            foreach (string code in effects.Codes)
            {
                EffectDescriptor d = effects.Resolve(code);
                if (d != null && d.IsGenerator) continue;   // G59-b: üretici efekt olarak eklenmez ("Üretici ▾" menüsünde)
                _picker.Items.Add(new Choice { Code = code, Text = d != null ? EffectText.Name(d) : code });
            }
            if (_picker.Items.Count > 0) _picker.SelectedIndex = 0;
            RefreshList();
        }

        /// <summary>Belgeden yeniden çizer; seçili öğe (kimlikle) korunur.</summary>
        public void RefreshList()
        {
            if (_session == null) return;
            string selectedId = _selectedId;
            _refreshing = true;
            try
            {
                _list.BeginUpdate();
                _list.Items.Clear();
                // Bütün effects izleri, alttan üste (G94: eskiden yalnız ilk iz listeleniyordu)
                foreach (Track track in _session.Document.Tracks)
                    for (int i = 0; i < track.Items.Count; i++)
                    {
                        EffectItem item = track.Items[i];
                        var row = new Row { Id = item.Id, Code = item.Effect, StartMs = item.StartMs, Text = Describe(item), Name = NameOf(item), TrackId = track.Id, Index = i };
                        EffectCost.Request(_effects, item.Effect);   // ilk gösterimde bir kez, arka planda ölçülür
                        int at = _list.Items.Add(row);
                        if (item.Id == selectedId) _list.SelectedIndex = at;
                    }
                _list.EndUpdate();
            }
            finally
            {
                _refreshing = false;
            }
            RefreshClipSection();   // G70
            UpdateSelection();
        }

        /// <summary>Listedeki seçimi kimliğe çevirir; kimlik gerçekten değiştiyse olayı tetikler.</summary>
        private void UpdateSelection()
        {
            Row row = SelectedRow();
            string id = row != null ? row.Id : null;
            if (id == _selectedId) return;
            _selectedId = id;
            var handler = SelectedItemChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private string NameOf(EffectItem item)
        {
            EffectDescriptor d = _effects.Resolve(item.Effect);
            return d != null ? EffectText.Name(d) : UiText.F("fxList.notFound", item.Effect);
        }

        /// <summary>Klibin kullanıcıya görünen adı: dosyasının adı; dosyasız (üretici) klipte türü.</summary>
        private string ClipTitle(ClipItem clip)
        {
            string file = InspectorHeader.ClipName(_session.Document, clip);
            return file.Length > 0 ? file : UiText.T("layer.generator");
        }

        private string Describe(EffectItem item)
        {
            long end = item.StartMs + (item.Envelope != null ? item.Envelope.TotalMs : 0);
            return NameOf(item) + " · " + UiText.F("common.seconds", Seconds(item.StartMs) + "–" + Seconds(end));
        }

        private static string Seconds(long ms)
        {
            return (ms / 1000.0).ToString("0.000", CultureInfo.InvariantCulture);
        }

        private Row SelectedRow() { return _list.SelectedItem as Row; }

        /// <summary>Efektin üstüne bineceği hiçbir şey yok: ana video yok ve (G59-b) proje videosuz kurulmamış (süresi / klibi yok).</summary>
        private bool NothingToDrawOn
        {
            get { return _session.Document.Media == null && !MyProject.Engine.Render.RenderService.UsesCompositor(_session.Document); }
        }

        // ---------------------------------------------------------------- Eylemler (her biri bir komut)

        private void AddSelected()
        {
            var choice = _picker.SelectedItem as Choice;
            if (choice == null) { Report(UiText.T("library.pickEffect"), true); return; }
            if (NothingToDrawOn) { Report(UiText.T("fxList.openVideoFirst"), true); return; }
            long start = _playheadMs();
            Run("addEffect", new JObject { ["effect"] = choice.Code, ["startMs"] = start, ["layer"] = "free" },
                UiText.F("editor.addedAt", choice.Code, Seconds(start)));
        }

        /// <summary>Seçili preseti oynatma kafasına ekler: efekt + parametre + zarf presetten, etiket = preset adı.</summary>
        private void ApplyPreset()
        {
            var preset = _presetPicker.SelectedItem as PresetChoice;
            if (preset == null) { Report(UiText.T("fxList.pickPreset"), true); return; }
            if (NothingToDrawOn) { Report(UiText.T("fxList.openVideoFirst"), true); return; }
            long start = _playheadMs();
            Run("addEffect", new JObject(PresetArgs(preset, start)) { ["layer"] = "free" }, UiText.F("fxList.presetAddedAt", preset.Name, Seconds(start)));
        }

        /// <summary>Presetten addEffect argümanları: efekt + parametre + zarf presetten, etiket = preset adı. Uygula düğmesi ve kütüphaneden bırakma aynı yolu kullanır.</summary>
        public static JObject PresetArgs(PresetChoice preset, long startMs)
        {
            var args = new JObject
            {
                ["effect"] = preset.EffectRef,
                ["startMs"] = startMs,
                ["params"] = preset.Params != null ? (JObject)preset.Params.DeepClone() : new JObject(),
                ["label"] = preset.Name
            };
            if (preset.Envelope != null) args["envelope"] = (JObject)preset.Envelope.DeepClone();
            return args;
        }

        private void RemoveSelected()
        {
            Row row = SelectedRow();
            if (row == null) { Report(UiText.T("fxList.pickToDelete"), true); return; }
            int index = _list.SelectedIndex;
            if (Run("removeItem", new JObject { ["id"] = row.Id }, UiText.F("timeline.deleted", row.Name)) && _list.Items.Count > 0)
                _list.SelectedIndex = Math.Min(index, _list.Items.Count - 1);
        }

        private void MoveSelected(int delta)
        {
            Row row = SelectedRow();
            if (row == null) { Report(UiText.T("fxList.pickToMove"), true); return; }
            Track track = _session.Document.FindTrack(row.TrackId);
            int to = row.Index + delta;
            if (track == null || to < 0 || to >= track.Items.Count) return;   // sıra yalnız kendi izinde değişir
            Run("moveItem", new JObject { ["id"] = row.Id, ["toIndex"] = to }, UiText.F("fxList.moved", row.Name));
        }

        private void SeekToSelected()
        {
            Row row = SelectedRow();
            if (row != null && _seekMs != null) _seekMs(row.StartMs);
        }

        private bool Run(string command, JObject args, string okText)
        {
            CommandResult result = _session.Execute(command, args);
            if (result.Ok)
            {
                Report(okText, false);
                // Yeni eklenen öğe otomatik seçilir (parametre sekmesi onu gösterir)
                if (command == "addEffect" && result.CreatedIds.Count > 0) SelectById(result.CreatedIds[0]);
                return true;
            }
            Report(ErrorText(result), true);
            return false;
        }

        /// <summary>İlk hatanın metni + ipucu (formun durum çubuğu için tek satır).</summary>
        public static string ErrorText(CommandResult result)
        {
            var sb = new StringBuilder(EngineText.Line(result.Errors[0]));   // G87: arayüz dilinde
            if (result.Errors.Count > 1) sb.Append(UiText.F("common.moreErrors", result.Errors.Count - 1));
            return sb.ToString();
        }

        private void Report(string text, bool isError)
        {
            var handler = StatusChanged;
            if (handler != null) handler(text, isError);
        }
    }
}
