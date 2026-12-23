using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Klibin "Efektler" sekmesi (G98 Aşama 2): yalnız bu klibe etki eden efektler, uygulanma sırasıyla. Ada basınca efektin ayarları açılır, sağdaki çöp
    /// kutusu siler; altta "Bu klibe efekt ekle". Ekleme ve silme komutunu form gönderir (burada iş mantığı yok).
    /// </summary>
    public sealed class ClipEffectsSection : Panel, IThemeContainer
    {
        private readonly Label _empty = new Label { Dock = DockStyle.Top, ForeColor = UiTheme.MutedText };
        private readonly RoundButton _add = new RoundButton { Kind = ButtonKind.Secondary, Dock = DockStyle.Fill, LeadingGlyph = IconGlyphs.Add };
        private readonly Panel _addRow = new Panel { Dock = DockStyle.Top, Height = UiTheme.ControlHeight + UiTheme.Space2, Padding = new Padding(0, 0, 0, UiTheme.Space2) };
        private readonly List<RoundButton> _open = new List<RoundButton>();
        private readonly List<IconButton> _delete = new List<IconButton>();
        private string _signature;

        /// <summary>Efektin ayarları açılsın (efekt kimliği).</summary>
        public event Action<string> OpenRequested;
        /// <summary>Efekt silinsin (efekt kimliği, görünen ad).</summary>
        public event Action<string, string> DeleteRequested;
        /// <summary>"Bu klibe efekt ekle": form efekt menüsünü bu düğmenin altında açar.</summary>
        public event Action<Control> AddRequested;

        public ClipEffectsSection()
        {
            Dock = DockStyle.Top;
            _empty.Text = UiText.T("clipFx.empty");
            _empty.Height = UiTheme.CardTextLineHeight * 2 + UiTheme.Space2;
            _add.Text = _add.AccessibleName = UiText.T("clipFx.add");
            _add.Click += (s, e) => { var h = AddRequested; if (h != null) h(_add); };
            _addRow.Controls.Add(_add);
        }

        public RoundButton AddButton { get { return _add; } }
        public IList<RoundButton> OpenButtons { get { return _open.ToArray(); } }
        public IList<IconButton> DeleteButtons { get { return _delete.ToArray(); } }

        public void ApplyTheme() { _empty.ForeColor = UiTheme.MutedText; Invalidate(); }

        public void Bind(EditorSession session, IEffectSource effects, string clipId)
        {
            ClipItem clip = session == null || clipId == null ? null : session.Document.FindClip(clipId);
            string signature = clip == null ? "" : clip.Id;
            if (clip != null && clip.Effects != null) foreach (EffectItem e in clip.Effects) signature += "|" + e.Id + ":" + e.Effect + ":" + e.Label;
            if (signature == _signature) return;
            _signature = signature;

            var old = new List<Control>();
            foreach (Control c in Controls) if (c != _empty && c != _addRow) old.Add(c);
            Controls.Clear();
            _open.Clear();
            _delete.Clear();
            var rows = new List<Control>();
            if (clip != null && clip.Effects != null)
                foreach (EffectItem item in clip.Effects) rows.Add(BuildRow(effects, item));
            if (rows.Count == 0) rows.Add(_empty);
            rows.Add(_addRow);
            int h = 0;
            for (int i = rows.Count - 1; i >= 0; i--) { Controls.Add(rows[i]); h += rows[i].Height; }   // Dock = Top: ters sırayla
            UiTheme.Apply(this);
            Height = h;
            // Silme düğmesi kendi satırını yok eder: tıklama bittikten sonra bırakılır
            if (old.Count > 0 && IsHandleCreated) BeginInvoke(new Action(() => { foreach (Control c in old) c.Dispose(); }));
            else foreach (Control c in old) c.Dispose();
        }

        private Control BuildRow(IEffectSource effects, EffectItem item)
        {
            string id = item.Id;
            EffectDescriptor d = effects.Resolve(item.Effect);
            string name = !string.IsNullOrEmpty(item.Label) ? item.Label : d != null ? EffectText.Name(d) : item.Effect;
            var open = new RoundButton { Text = name, Kind = ButtonKind.Secondary, Dock = DockStyle.Fill, AccessibleName = UiText.F("fxList.adjustName", name) };
            var delete = new IconButton { Glyph = IconGlyphs.Delete, ToolTipText = UiText.F("fxList.deleteName", name), Dock = DockStyle.Right };
            open.Click += (s, e) => { var h = OpenRequested; if (h != null) h(id); };
            delete.Click += (s, e) => { var h = DeleteRequested; if (h != null) h(id, name); };
            var row = new Panel { Dock = DockStyle.Top, Height = UiTheme.ControlHeight + UiTheme.Space2, Padding = new Padding(0, 0, 0, UiTheme.Space2) };
            row.Controls.Add(open);
            row.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space1 });
            row.Controls.Add(delete);
            _open.Add(open);
            _delete.Add(delete);
            return row;
        }
    }
}
