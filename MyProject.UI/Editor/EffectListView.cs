using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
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
            public long StartMs;
            public string Text;
            public override string ToString() { return Text; }
        }

        private readonly ComboBox _picker = new ComboBox();
        private readonly Button _add = new Button();
        private readonly Button _remove = new Button();
        private readonly Button _up = new Button();
        private readonly Button _down = new Button();
        private readonly ListBox _list = new ListBox();

        private EditorSession _session;
        private IEffectSource _effects;
        private Func<long> _playheadMs;
        private Action<long> _seekMs;

        public EffectListView()
        {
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

            var top = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, Height = UiTheme.ButtonHeight + UiTheme.Gap };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ButtonWidth));
            top.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            top.Controls.Add(_picker, 0, 0);
            top.Controls.Add(_add, 1, 0);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 3, RowCount = 1, Height = UiTheme.ButtonHeight + UiTheme.Gap };
            for (int i = 0; i < 3; i++) bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
            bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            bottom.Controls.Add(_remove, 0, 0);
            bottom.Controls.Add(_up, 1, 0);
            bottom.Controls.Add(_down, 2, 0);

            // Fill denetim önce eklenir (Dock sırası)
            Controls.Add(_list);
            Controls.Add(bottom);
            Controls.Add(top);
            Padding = new Padding(UiTheme.SmallGap);

            _add.Click += (s, e) => AddSelected();
            _remove.Click += (s, e) => RemoveSelected();
            _up.Click += (s, e) => MoveSelected(-1);
            _down.Click += (s, e) => MoveSelected(1);
            _list.DoubleClick += (s, e) => SeekToSelected();
        }

        /// <summary>Metin, true = hata.</summary>
        public event Action<string, bool> StatusChanged;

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

        public void Attach(EditorSession session, IEffectSource effects, Func<long> playheadMs, Action<long> seekMs)
        {
            _session = session;
            _effects = effects;
            _playheadMs = playheadMs;
            _seekMs = seekMs;

            _picker.Items.Clear();
            foreach (string code in effects.Codes)
            {
                EffectDescriptor d = effects.Resolve(code);
                _picker.Items.Add(new Choice { Code = code, Text = (d != null ? d.Meta.Name : code) + " (" + code + ")" });
            }
            if (_picker.Items.Count > 0) _picker.SelectedIndex = 0;
            RefreshList();
        }

        /// <summary>Belgeden yeniden çizer; seçili öğe (kimlikle) korunur.</summary>
        public void RefreshList()
        {
            if (_session == null) return;
            string selectedId = SelectedRow() != null ? SelectedRow().Id : null;
            _list.BeginUpdate();
            _list.Items.Clear();
            Track track = _session.Document.EffectsTrack;
            if (track != null)
                foreach (EffectItem item in track.Items)
                {
                    var row = new Row { Id = item.Id, StartMs = item.StartMs, Text = Describe(item) };
                    int at = _list.Items.Add(row);
                    if (item.Id == selectedId) _list.SelectedIndex = at;
                }
            _list.EndUpdate();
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

        // ---------------------------------------------------------------- Eylemler (her biri bir komut)

        private void AddSelected()
        {
            var choice = _picker.SelectedItem as Choice;
            if (choice == null) { Report("Önce listeden bir efekt seçin.", true); return; }
            if (_session.Document.Media == null) { Report("Önce bir video açın: efekt videonun üstüne eklenir.", true); return; }
            long start = _playheadMs();
            Run("addEffect", new JObject { ["effect"] = choice.Code, ["startMs"] = start },
                "'" + choice.Code + "' " + Seconds(start) + " sn'de eklendi.");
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
            if (result.Ok) { Report(okText, false); return true; }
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
