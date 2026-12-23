using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G71: konum / boyut / döndürme satırları. LayerInspector ile AYNI davranış: ◀ ◆ ▶, değer yazma kuralı PropertyEdit
    // (alanda anahtar varsa oynatma çizgisindeki anahtar güncellenir ya da eklenir; yoksa düz değer değişir; Otomatik keyframe açıksa anahtar konur).
    public partial class TextInspector
    {
        private sealed class KeyRow
        {
            public string Path;
            public double Scale;              // belge değeri × Scale = ekranda gösterilen
            public ScrubSlider Scrub;
            public EditStripButton Prev, Key, Next;
        }

        private readonly ScrubSlider _rotation = new ScrubSlider();
        private readonly List<KeyRow> _keyRows = new List<KeyRow>();
        private readonly System.Windows.Forms.Timer _playTimer = new System.Windows.Forms.Timer { Interval = 80 };
        private ContextMenuStrip _keyMenu;
        private long _lastMs = long.MinValue;
        private string _gesture;
        private int _gestureCounter;

        // ---------------------------------------------------------------- Ev sahibi (oynatma kafası)

        // EditorForm denetçiye yalnız oturumu verir; oynatma kafası, kafayı taşıma ve "Otomatik keyframe" içinde durduğu formdan okunur.
        private EditorForm Host { get { return FindForm() as EditorForm; } }

        private long PlayheadMs { get { EditorForm f = Host; return f != null ? f.Transport.PlayheadMs : 0; } }

        private bool AutoKey { get { EditorForm f = Host; return f != null && f.Gizmo.AutoKeyframe; } }

        private void SeekTo(long ms)
        {
            EditorForm f = Host;
            if (f != null) f.Player.Seek(TimeMap.FrameAtMs(f.Transport.Fps, ms));
        }

        private TextItem Current { get { return _session != null && _itemId != null ? _session.Document.FindText(_itemId) : null; } }

        // ---------------------------------------------------------------- Kurulum

        private Control AddKeyRow(string path, ScrubSlider scrub, double scale)
        {
            var row = new KeyRow { Path = path, Scale = scale, Scrub = scrub };
            string label = scrub.Label;
            row.Prev = new EditStripButton { Glyph = "◀", GlyphIsText = true, AccessibleName = UiText.F("keyframe.prevName", label) };
            row.Key = new EditStripButton { Glyph = "◇", GlyphIsText = true, AccessibleName = UiText.F("keyframe.toggleName", label) };
            row.Next = new EditStripButton { Glyph = "▶", GlyphIsText = true, AccessibleName = UiText.F("keyframe.nextName", label) };
            _tips.SetToolTip(row.Prev, UiText.T("keyframe.prevTip"));
            _tips.SetToolTip(row.Key, UiText.T("textInsp.keyTip"));
            _tips.SetToolTip(row.Next, UiText.T("keyframe.nextTip"));
            _keyRows.Add(row);
            var line = new LayerInspector.KeyLine(scrub, row.Prev, row.Key, row.Next);
            // G81: "Göster" aralıkları (ekrandaki birim): yazı ekranda kalsın
            if (path == "transform.x" || path == "transform.y") line.SetSweep(ShowKey(scrub, path, scale, 30, 70));
            else if (path == "transform.scale") line.SetSweep(ShowKey(scrub, path, scale, 0.5, 1.5));
            else line.SetSweep(ShowKey(scrub, path, scale, -30, 30));
            return line;
        }

        private void WireKeyRows()
        {
            foreach (KeyRow r in _keyRows)
            {
                KeyRow row = r;
                row.Scrub.InteractionStarted += (s, e) => { _gesture = NewGesture(); };
                row.Scrub.ValueCommitted += (s, e) => { _gesture = null; };
                row.Scrub.ValueChanged += (s, e) => SendKeyValue(row);
                row.Key.Click += (s, e) => ToggleKey(row);
                row.Key.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) ShowKeyMenu(row); };
                row.Prev.Click += (s, e) => GoToKey(row, false);
                row.Next.Click += (s, e) => GoToKey(row, true);
            }
            _playTimer.Tick += (s, e) => OnPlayheadChanged();
        }

        private string NewGesture()
        {
            return "txt-" + (++_gestureCounter).ToString(CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------------- Komutlar

        private void SendKeyValue(KeyRow row)
        {
            if (_loading || _itemId == null || _session == null) return;
            RunGesture(PropertyEdit.Build(_session.Document, null, _itemId, row.Path, row.Scrub.Value / row.Scale, PlayheadMs, AutoKey));
        }

        /// <summary>Bir fare hareketinin komutları: aynı hareket boyunca TEK geri al adımı.</summary>
        private void RunGesture(JArray commands)
        {
            if (commands.Count == 0) return;
            _executing = true;
            CommandResult r;
            try { r = _session.ExecuteGesture(_gesture ?? NewGesture(), commands); }
            finally { _executing = false; }
            if (!r.Ok)
            {
                Report(EffectListView.ErrorText(r), true);
                ResyncLater();
                return;
            }
            foreach (string w in EngineText.Warnings(r)) Report(w, false);
            RefreshKeyStates();
        }

        private void ToggleKey(KeyRow row)
        {
            TextItem item = Current;
            if (item == null) return;
            long local = Math.Max(0, PlayheadMs - item.StartMs);
            List<Keyframe> keys;
            bool here = item.Animations.TryGetValue(row.Path, out keys) && keys.Any(k => k.TMs == local);
            if (here) Run("removeKeyframe", new JObject { ["id"] = _itemId, ["path"] = row.Path, ["tMs"] = local }, true);
            else Run("setKeyframe", new JObject { ["id"] = _itemId, ["path"] = row.Path, ["tMs"] = local, ["v"] = Animatable.ValueAt(item, row.Path, local) }, true);
        }

        private void GoToKey(KeyRow row, bool next)
        {
            TextItem item = Current;
            List<Keyframe> keys;
            if (item == null || !item.Animations.TryGetValue(row.Path, out keys) || keys.Count == 0) { Report(UiText.T("common.noKeyframe"), false); return; }
            long local = Math.Max(0, PlayheadMs - item.StartMs);
            Keyframe target = next ? keys.FirstOrDefault(k => k.TMs > local) : keys.LastOrDefault(k => k.TMs < local);
            if (target == null) { Report(next ? UiText.T("common.noNextKeyframe") : UiText.T("common.noPrevKeyframe"), false); return; }
            SeekTo(item.StartMs + target.TMs);
        }

        /// <summary>Bir satırın ◆ sağ tık menüsü (test de madde listesini okur). Alanda anahtar yoksa madde pasiftir.</summary>
        public ContextMenuStrip BuildKeyMenu(string path)
        {
            var menu = new ContextMenuStrip();
            ThemeToolStripRenderer.Style(menu);
            TextItem item = Current;
            List<Keyframe> keys = null;
            int count = item != null && item.Animations.TryGetValue(path, out keys) ? keys.Count : 0;
            var clear = new ToolStripMenuItem(LayerInspector.ClearKeysText + (count > 0 ? " (" + count + ")" : "")) { Enabled = count > 0 };
            string id = _itemId;
            clear.Click += (s, e) => { if (_itemId == id) Run("clearKeyframes", new JObject { ["id"] = id, ["path"] = path }, true); };
            menu.Items.Add(clear);
            return menu;
        }

        private void ShowKeyMenu(KeyRow row)
        {
            if (_itemId == null) return;
            ContextMenuStrip menu = BuildKeyMenu(row.Path);
            _keyMenu = menu;
            OpenKeyMenu = menu;
            menu.Closed += (s, e) =>
            {
                if (OpenKeyMenu == menu) OpenKeyMenu = null;
                if (IsHandleCreated) BeginInvoke(new Action(menu.Dispose));
            };
            menu.Show(row.Key, new Point(0, row.Key.Height));
        }

        // ---------------------------------------------------------------- Yükleme

        /// <summary>Oynatma kafası oynadı: anahtarlı alanların o andaki değeri ve ◆ durumları tazelenir.</summary>
        public void OnPlayheadChanged()
        {
            TextItem item = Current;
            if (item == null || !Visible || PlayheadMs == _lastMs) return;
            bool was = _loading;
            _loading = true;
            try { LoadKeyValues(item); }
            finally { _loading = was; }
            RefreshKeyStates();
        }

        private void LoadKeyValues(TextItem item)
        {
            _lastMs = PlayheadMs;
            long local = Math.Max(0, _lastMs - item.StartMs);
            foreach (KeyRow r in _keyRows)
                if (!r.Scrub.IsDragging && !r.Scrub.IsEditing) r.Scrub.Value = Animatable.ValueAt(item, r.Path, local) * r.Scale;
        }

        /// <summary>◆ düğmelerinin durumu: kafada anahtar → ◆ dolu (işaretli); başka yerde anahtar var → ◈; yok → ◇.</summary>
        private void RefreshKeyStates()
        {
            TextItem item = Current;
            if (item == null) return;
            long local = Math.Max(0, PlayheadMs - item.StartMs);
            foreach (KeyRow r in _keyRows)
            {
                List<Keyframe> keys;
                bool any = item.Animations.TryGetValue(r.Path, out keys) && keys.Count > 0;
                bool here = any && keys.Any(k => k.TMs == local);
                r.Key.Glyph = here ? "◆" : (any ? "◈" : "◇");
                r.Key.Checked = here;
                ((LayerInspector.KeyLine)r.Prev.Parent).Keyed = any;
                r.Prev.Enabled = any && keys.Any(k => k.TMs < local);
                r.Next.Enabled = any && keys.Any(k => k.TMs > local);
            }
        }

        // ---------------------------------------------------------------- Test erişimcileri

        public ScrubSlider ScaleBox { get { return _scaleBox; } }
        public ScrubSlider RotationBox { get { return _rotation; } }
        /// <summary>Satırdaki ◆ düğmesi (yol: "transform.x" …).</summary>
        public EditStripButton KeyButton(string path) { KeyRow r = _keyRows.FirstOrDefault(x => x.Path == path); return r == null ? null : r.Key; }
        public EditStripButton PrevKeyButton(string path) { KeyRow r = _keyRows.FirstOrDefault(x => x.Path == path); return r == null ? null : r.Prev; }
        public EditStripButton NextKeyButton(string path) { KeyRow r = _keyRows.FirstOrDefault(x => x.Path == path); return r == null ? null : r.Next; }
        /// <summary>Açık ◆ sağ tık menüsü (kapalıysa null).</summary>
        public ContextMenuStrip OpenKeyMenu { get; private set; }
        /// <summary>Kartların kaydırma alanı.</summary>
        public Panel ScrollHost { get { return _scroll; } }
    }
}
