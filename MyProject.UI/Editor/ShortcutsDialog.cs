using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.UI.Controls;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// "Kısayollar…" penceresi: eylem listesi, "Değiştir" → tuşa bas → atanır; çakışmada uyarı ("Ctrl+B zaten 'Böl' için; değiştirilsin mi?");
    /// "Varsayılana dön". Her değişiklik anında dosyaya (shortcuts.json) yazılır. Renk/yazı/boşluk yalnız UiTheme'den.
    /// İş mantığı ShortcutMap'te; burası yalnız gösterir ve tuşu yakalar.
    /// </summary>
    public sealed class ShortcutsDialog : Form
    {
        private readonly ShortcutMap _map;
        private readonly Panel _list = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        private readonly Label _message = new Label { Dock = DockStyle.Fill, AutoSize = false };
        private readonly RoundButton _yes = new RoundButton { Text = "Değiştir", Kind = ButtonKind.Secondary, Visible = false };
        private readonly RoundButton _no = new RoundButton { Text = "Vazgeç", Kind = ButtonKind.Ghost, Visible = false };
        private readonly RoundButton _resetAll = new RoundButton { Text = "Varsayılana dön", Kind = ButtonKind.Secondary };
        private readonly RoundButton _close = new RoundButton { Text = "Kapat", Kind = ButtonKind.Secondary };
        private readonly EditStripButton _wheelTime = new EditStripButton { Label = "Zamanda kaydır (varsayılan)" };
        private readonly EditStripButton _wheelTracks = new EditStripButton { Label = "İzlerde kaydır" };
        private readonly Dictionary<string, Label> _keyLabels = new Dictionary<string, Label>();
        private readonly Dictionary<string, RoundButton> _changeButtons = new Dictionary<string, RoundButton>();

        private string _capturing;          // tuş bekleyen eylem
        private string _pendingAction;       // çakışma onayı bekleyen eylem
        private Keys _pendingKey;

        public ShortcutsDialog(ShortcutMap map)
        {
            if (map == null) throw new ArgumentNullException("map");
            _map = map;
            Text = "Kısayollar";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            ClientSize = new Size(UiTheme.SidePanelWidth * 2, UiTheme.RowHeight * 19);

            var top = new Label
            {
                Dock = DockStyle.Top, AutoSize = false, Height = UiTheme.RowHeight * 2, Padding = new Padding(UiTheme.Space3, UiTheme.Space2, UiTheme.Space3, 0),
                Text = "Bir eylemin yanındaki \"Değiştir\"e basın, sonra yeni tuşa (ya da tuş birleşimine) basın. Esc vazgeçer. "
                     + "Yakalamayı kapatmak için zaman çizgisinde Alt'a basılı tutun (sabittir)."
            };

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight + UiTheme.Space3 * 2 + UiTheme.RowHeight, Padding = new Padding(UiTheme.Space3) };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight + UiTheme.Space1, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            _yes.Size = new Size(UiTheme.ButtonWidth, UiTheme.ControlHeight);
            _no.Size = new Size(UiTheme.ButtonWidth, UiTheme.ControlHeight);
            _resetAll.Size = new Size(UiTheme.ButtonWidth * 3 / 2, UiTheme.ControlHeight);
            _close.Size = new Size(UiTheme.ButtonWidth, UiTheme.ControlHeight);
            _message.Height = UiTheme.RowHeight;
            _message.Dock = DockStyle.Top;
            buttons.Controls.AddRange(new Control[] { _resetAll, _yes, _no, _close });
            // Fare tekerleği: hangi yöne kaydırsın (Shift ile öteki yön). shortcuts.json'a "wheelMode" olarak yazılır.
            var wheelRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight + UiTheme.Space1, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            var wheelLabel = new Label { Text = "Fare tekerleği:", AutoSize = false, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
            _wheelTime.Size = new Size(_wheelTime.NaturalWidth(true) + UiTheme.Space2, UiTheme.ControlHeight);
            _wheelTracks.Size = new Size(_wheelTracks.NaturalWidth(true) + UiTheme.Space2, UiTheme.ControlHeight);
            wheelRow.Controls.AddRange(new Control[] { wheelLabel, _wheelTime, _wheelTracks });
            _wheelTime.Click += (s, e) => SetWheelMode("time");
            _wheelTracks.Click += (s, e) => SetWheelMode("tracks");
            bottom.Height += UiTheme.ControlHeight + UiTheme.Space1;
            bottom.Controls.Add(buttons);
            bottom.Controls.Add(wheelRow);
            bottom.Controls.Add(_message);
            RefreshWheelButtons();

            BuildRows();

            Controls.Add(_list);
            Controls.Add(top);
            Controls.Add(bottom);

            _resetAll.Click += (s, e) => ResetAll();
            _yes.Click += (s, e) => ConfirmConflict(true);
            _no.Click += (s, e) => ConfirmConflict(false);
            _close.Click += (s, e) => Close();
            _close.TabStop = false;
            AcceptButton = null;

            _map.Changed += OnMapChanged;
            FormClosed += (s, e) => _map.Changed -= OnMapChanged;
            UiTheme.Apply(this);
        }

        private void BuildRows()
        {
            int y = UiTheme.Space1;
            int keyX = UiTheme.SidePanelWidth + UiTheme.Space2;
            int btnX = UiTheme.SidePanelWidth * 2 - UiTheme.ButtonWidth - UiTheme.Space3 * 2 - SystemInformation.VerticalScrollBarWidth;
            foreach (ShortcutAction a in ShortcutMap.Actions)
            {
                var name = new Label { Text = a.Label, AutoSize = false, Left = UiTheme.Space3, Top = y, Width = keyX - UiTheme.Space3, Height = UiTheme.RowHeight, TextAlign = ContentAlignment.MiddleLeft };
                var keys = new Label { Text = _map.Describe(a.Id), AutoSize = false, Left = keyX, Top = y, Width = btnX - keyX, Height = UiTheme.RowHeight, TextAlign = ContentAlignment.MiddleLeft, Font = UiTheme.MonoFont };
                var change = new RoundButton { Text = "Değiştir", Kind = ButtonKind.Secondary, Left = btnX, Top = y, Width = UiTheme.ButtonWidth, Height = UiTheme.RowHeight, AccessibleName = a.Label + " kısayolunu değiştir" };
                string id = a.Id;
                change.Click += (s, e) => BeginCapture(id);
                _keyLabels[a.Id] = keys;
                _changeButtons[a.Id] = change;
                _list.Controls.Add(name);
                _list.Controls.Add(keys);
                _list.Controls.Add(change);
                y += UiTheme.RowHeight + UiTheme.Space1;
            }
        }

        // ---------------------------------------------------------------- Test / tanı

        /// <summary>Şu an tuş bekleyen eylem (yoksa null).</summary>
        public string CapturingAction { get { return _capturing; } }
        /// <summary>Çakışma sorusu açıksa metni ("Ctrl+B zaten 'Böl' için; değiştirilsin mi?"), yoksa null.</summary>
        public string ConflictText { get { return _pendingAction == null ? null : _message.Text; } }
        /// <summary>Alttaki bilgi/uyarı satırı.</summary>
        public bool ConflictPending { get { return _pendingAction != null; } }
        public string MessageText { get { return _message.Text; } }
        public RoundButton ChangeButtonOf(string actionId) { RoundButton b; return _changeButtons.TryGetValue(actionId, out b) ? b : null; }
        public string KeysTextOf(string actionId) { Label l; return _keyLabels.TryGetValue(actionId, out l) ? l.Text : null; }
        public RoundButton ResetAllButton { get { return _resetAll; } }
        public RoundButton ConflictYesButton { get { return _yes; } }
        public RoundButton ConflictNoButton { get { return _no; } }

        // ---------------------------------------------------------------- Davranış

        public void BeginCapture(string actionId)
        {
            ClearConflict();
            _capturing = actionId;
            ShortcutAction a = ShortcutMap.Find(actionId);
            _message.ForeColor = UiTheme.Text;
            _message.Text = "'" + (a == null ? actionId : a.Label) + "' için yeni tuşa basın… (Esc: vazgeç)";
            foreach (KeyValuePair<string, RoundButton> kv in _changeButtons) kv.Value.Text = kv.Key == actionId ? "Tuşa basın…" : "Değiştir";
        }

        /// <summary>Tuş basıldı (gerçek klavye ProcessCmdKey'den gelir; test de bunu çağırabilir). İşlendiyse true.</summary>
        public bool PressKey(Keys keyData)
        {
            if (_capturing == null) return false;
            if (keyData == Keys.Escape) { EndCapture("Vazgeçildi."); return true; }
            Keys code = keyData & Keys.KeyCode;
            if (code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu) return true;   // yalnız değiştirici: birleşimin devamını bekle
            string why = ShortcutMap.CheckAssignable(keyData);
            if (why != null) { _message.ForeColor = UiTheme.Danger; _message.Text = why; return true; }
            string id = _capturing;
            ShortcutAction conflict;
            if (_map.Assign(id, keyData, false, out conflict))
            {
                SaveAndReport(id, keyData);
                return true;
            }
            if (conflict != null)
            {
                _pendingAction = id;
                _pendingKey = keyData;
                _message.ForeColor = UiTheme.Warning;
                _message.Text = ShortcutMap.Format(keyData) + " zaten '" + conflict.Label + "' için; değiştirilsin mi?";
                _yes.Visible = true;
                _no.Visible = true;
            }
            return true;
        }

        /// <summary>Çakışma sorusuna yanıt: true = tuşu öteki eylemden al.</summary>
        public void ConfirmConflict(bool yes)
        {
            if (_pendingAction == null) return;
            string id = _pendingAction;
            Keys key = _pendingKey;
            ClearConflict();
            if (!yes) { EndCapture("Vazgeçildi; kısayol değişmedi."); return; }
            ShortcutAction conflict;
            if (_map.Assign(id, key, true, out conflict)) SaveAndReport(id, key);
        }

        public void ResetAll()
        {
            ClearConflict();
            EndCapture(null);
            _map.ResetAll();
            string error;
            _message.ForeColor = UiTheme.Text;
            _message.Text = _map.Save(out error) ? "Bütün kısayollar varsayılana döndü." : error;
            if (error != null) _message.ForeColor = UiTheme.Danger;
        }

        private void SaveAndReport(string actionId, Keys key)
        {
            string error;
            bool ok = _map.Save(out error);
            ShortcutAction a = ShortcutMap.Find(actionId);
            EndCapture(null);
            _message.ForeColor = ok ? UiTheme.Text : UiTheme.Danger;
            _message.Text = ok ? "'" + a.Label + "' artık " + ShortcutMap.Format(key) + "." : error;
        }

        private void EndCapture(string message)
        {
            _capturing = null;
            foreach (RoundButton b in _changeButtons.Values) b.Text = "Değiştir";
            if (message != null) { _message.ForeColor = UiTheme.Text; _message.Text = message; }
        }

        private void ClearConflict()
        {
            _pendingAction = null;
            _yes.Visible = false;
            _no.Visible = false;
        }

        public EditStripButton WheelTimeButton { get { return _wheelTime; } }
        public EditStripButton WheelTracksButton { get { return _wheelTracks; } }

        /// <summary>Tekerlek modu: "time" (tekerlek zamanda, Shift izlerde) ya da "tracks" (tersi). Anında kaydedilir.</summary>
        public void SetWheelMode(string mode)
        {
            _map.WheelMode = mode;
            string error;
            bool ok = _map.Save(out error);
            _message.ForeColor = ok ? UiTheme.Text : UiTheme.Danger;
            _message.Text = ok ? (_map.WheelMode == "tracks" ? "Tekerlek artık izlerde kaydırır (Shift+tekerlek zamanda)." : "Tekerlek zamanda kaydırır (Shift+tekerlek izlerde).") : error;
            RefreshWheelButtons();
        }

        private void RefreshWheelButtons()
        {
            _wheelTime.Checked = _map.WheelMode == "time";
            _wheelTracks.Checked = _map.WheelMode == "tracks";
        }

        private void OnMapChanged(object sender, EventArgs e)
        {
            RefreshWheelButtons();
            foreach (ShortcutAction a in ShortcutMap.Actions) _keyLabels[a.Id].Text = _map.Describe(a.Id);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_capturing != null && PressKey(keyData)) return true;   // Boşluk/Enter/ok gibi tuşlar düğmeye gitmeden yakalanır
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
