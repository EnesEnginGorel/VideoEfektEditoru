using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Controls;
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
            public override string ToString() { return Text; }
        }

        private readonly ComboBox _picker = new ComboBox();
        private readonly Button _add = new RoundButton();
        private readonly Button _remove = new RoundButton();
        private readonly Button _up = new RoundButton();
        private readonly Button _down = new RoundButton();
        private readonly ListBox _list = new ListBox();

        private readonly ComboBox _presetPicker = new ComboBox();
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
            _presetPicker.DropDownStyle = ComboBoxStyle.DropDownList;
            _presetPicker.Dock = DockStyle.Fill;
            _presetApply.Text = "Uygula";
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
            _presetRow.Controls.Add(MakeRowLabel("Preset:"), 0, 0);
            _presetRow.Controls.Add(_presetPicker, 1, 0);
            _presetRow.Controls.Add(_presetApply, 2, 0);
            _presetRow.Visible = false;

            _picker.DropDownStyle = ComboBoxStyle.DropDownList;
            _picker.Dock = DockStyle.Fill;
            _add.Text = "Ekle";
            _remove.Text = "Sil";
            _up.Text = "Yukarı";
            _down.Text = "Aşağı";
            foreach (Button b in new[] { _add, _remove, _up, _down })
            {
                b.Dock = DockStyle.Fill;
                b.Height = UiTheme.ButtonHeight;
            }
            _list.Dock = DockStyle.Fill;
            _list.IntegralHeight = false;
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
            top.Controls.Add(MakeRowLabel("Efekt:"), 0, 0);
            top.Controls.Add(_picker, 1, 0);
            top.Controls.Add(_add, 2, 0);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 3, RowCount = 1, Height = UiTheme.ButtonHeight + UiTheme.Gap };
            for (int i = 0; i < 3; i++) bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
            bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            bottom.Controls.Add(_remove, 0, 0);
            bottom.Controls.Add(_up, 1, 0);
            bottom.Controls.Add(_down, 2, 0);

            // Fill denetim önce eklenir (Dock sırası)
            Controls.Add(_list);
            Controls.Add(bottom);
            Controls.Add(_presetRow);   // Top'lar: sonradan eklenen üstte olur → sıra yukarıdan: Efekt seçici, ipucu, Preset
            Controls.Add(new Label
            {
                Text = "ya da zaman çizgisine sürükle",
                Dock = DockStyle.Top,
                Height = UiTheme.RowHeight / 2 + UiTheme.SmallGap,
                ForeColor = UiTheme.MutedText,
                TextAlign = System.Drawing.ContentAlignment.MiddleLeft
            });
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
            if (!TryGetRowCost(index, out ms)) return Rectangle.Empty;
            Rectangle item = _list.GetItemRectangle(index);
            Size size = CostBadge.Measure(ms);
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
                textArea.Width = Math.Max(0, badge.Left - UiTheme.Space1 - textArea.Left);
            }
            TextRenderer.DrawText(e.Graphics, row.Text, _list.Font, textArea, fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        private void OnListMouseMove(object sender, MouseEventArgs e)
        {
            int index = _list.IndexFromPoint(e.Location);
            string tip = index >= 0 && RowBadgeRect(index).Contains(e.Location) ? CostBadge.Tooltip : "";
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

        public ComboBox PresetPicker { get { return _presetPicker; } }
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
                Report("Presetler yüklenemedi: " + ex.Message, true);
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
        public ComboBox Picker { get { return _picker; } }
        public Button AddButton { get { return _add; } }
        public Button RemoveButton { get { return _remove; } }

        public void Select(int index)
        {
            if (index >= 0 && index < _list.Items.Count) _list.SelectedIndex = index;
        }

        public void SelectEffect(string code)
        {
            foreach (object o in _picker.Items)
                if (((Choice)o).Code == code) { _picker.SelectedItem = o; return; }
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
                _picker.Items.Add(new Choice { Code = code, Text = (d != null ? d.Meta.Name : code) + " (" + code + ")" });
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
                Track track = _session.Document.EffectsTrack;
                if (track != null)
                    foreach (EffectItem item in track.Items)
                    {
                        var row = new Row { Id = item.Id, Code = item.Effect, StartMs = item.StartMs, Text = Describe(item) };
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

        private string Describe(EffectItem item)
        {
            EffectDescriptor d = _effects.Resolve(item.Effect);
            string name = d != null ? d.Meta.Name : item.Effect + " (bulunamadı)";
            long end = item.StartMs + (item.Envelope != null ? item.Envelope.TotalMs : 0);
            return item.Id + " · " + name + " · " + Seconds(item.StartMs) + "–" + Seconds(end) + " sn";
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
            if (choice == null) { Report("Önce listeden bir efekt seçin.", true); return; }
            if (NothingToDrawOn) { Report("Önce bir video açın: efekt videonun üstüne eklenir.", true); return; }
            long start = _playheadMs();
            Run("addEffect", new JObject { ["effect"] = choice.Code, ["startMs"] = start },
                "'" + choice.Code + "' " + Seconds(start) + " sn'de eklendi.");
        }

        /// <summary>Seçili preseti oynatma kafasına ekler: efekt + parametre + zarf presetten, etiket = preset adı.</summary>
        private void ApplyPreset()
        {
            var preset = _presetPicker.SelectedItem as PresetChoice;
            if (preset == null) { Report("Önce listeden bir preset seçin.", true); return; }
            if (NothingToDrawOn) { Report("Önce bir video açın: efekt videonun üstüne eklenir.", true); return; }
            long start = _playheadMs();
            Run("addEffect", PresetArgs(preset, start), "'" + preset.Name + "' preseti " + Seconds(start) + " sn'de eklendi.");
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
            if (row == null) { Report("Silmek için listeden bir efekt seçin.", true); return; }
            int index = _list.SelectedIndex;
            if (Run("removeItem", new JObject { ["id"] = row.Id }, row.Id + " silindi.") && _list.Items.Count > 0)
                _list.SelectedIndex = Math.Min(index, _list.Items.Count - 1);
        }

        private void MoveSelected(int delta)
        {
            Row row = SelectedRow();
            if (row == null) { Report("Taşımak için listeden bir efekt seçin.", true); return; }
            int to = _list.SelectedIndex + delta;
            if (to < 0 || to >= _list.Items.Count) return;
            Run("moveItem", new JObject { ["id"] = row.Id, ["toIndex"] = to }, row.Id + " taşındı.");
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
            var sb = new StringBuilder();
            EngineError e = result.Errors[0];
            sb.Append(e.Message);
            if (!string.IsNullOrEmpty(e.Hint)) sb.Append(" (").Append(e.Hint).Append(')');
            if (result.Errors.Count > 1) sb.Append(" [+").Append(result.Errors.Count - 1).Append(" hata daha]");
            return sb.ToString();
        }

        private void Report(string text, bool isError)
        {
            var handler = StatusChanged;
            if (handler != null) handler(text, isError);
        }
    }
}
