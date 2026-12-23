using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using MyProject.UI.Controls;

namespace MyProject.UI.Editor
{
    /// <summary>Ayarları sekmelere bölünmüş denetçi: bir ayarın durduğu sekmeyi açabilir.</summary>
    public interface ITabbedInspector
    {
        /// <summary>Sekme çubuğu (tek sekmelik seçimde gizlidir).</summary>
        SegmentedTabs TabBar { get; }

        /// <summary>Verilen denetimin durduğu sekme (0'dan); denetim sekmelerin içinde değilse -1.</summary>
        int TabIndexOf(Control c);
    }

    /// <summary>
    /// Sağ paneldeki sekmelerin ortak davranışı (G98 Aşama 2): seçilen öğeye göre gösterilen sekme listesi ve açık sekme. Açık sekme öğeler arasında korunur
    /// (art arda klip hızlandıran kullanıcı her seferinde sekmeye dönmesin); yeni öğede o sekme yoksa ilk sekmeye düşer.
    /// </summary>
    internal sealed class InspectorTabs
    {
        private readonly SegmentedTabs _bar = new SegmentedTabs { Quiet = true, Height = UiTheme.InspectorTabHeight, Dock = DockStyle.Top };
        private readonly Panel _host = new Panel { Dock = DockStyle.Top, Padding = new Padding(0, 0, 0, UiTheme.Space2) };
        private List<KeyValuePair<string, string>> _items = new List<KeyValuePair<string, string>>();
        private string _wanted;     // kullanıcının son seçtiği sekme
        private bool _filling;

        /// <summary>Kullanıcı başka sekme seçti.</summary>
        public event EventHandler Changed;

        public InspectorTabs(string accessibleName)
        {
            _bar.AccessibleName = accessibleName;
            _host.Height = _bar.Height + _host.Padding.Bottom;
            _host.Controls.Add(_bar);
            _bar.SelectedIndexChanged += (s, e) =>
            {
                if (_filling || _bar.SelectedIndex < 0) return;
                _wanted = _items[_bar.SelectedIndex].Key;
                var h = Changed;
                if (h != null) h(this, EventArgs.Empty);
            };
        }

        public SegmentedTabs Bar { get { return _bar; } }
        /// <summary>Çubuğu ve altındaki boşluğu taşıyan panel (Dock = Top).</summary>
        public Panel Host { get { return _host; } }

        /// <summary>Açık sekmenin anahtarı; sekme yoksa null.</summary>
        public string Current { get { return _bar.SelectedIndex >= 0 && _bar.SelectedIndex < _items.Count ? _items[_bar.SelectedIndex].Key : null; } }

        /// <summary>Sekme listesi: (anahtar, görünen ad). Bir taneyse çubuk gizlenir.</summary>
        public void Set(params KeyValuePair<string, string>[] items)
        {
            if (!items.SequenceEqual(_items))
            {
                _filling = true;
                try
                {
                    _items = items.ToList();
                    _bar.Items.Clear();
                    foreach (var i in items) _bar.Items.Add(i.Value);
                    _bar.SelectedIndex = Math.Max(0, IndexOf(_wanted));
                }
                finally { _filling = false; }
            }
            _host.Visible = _items.Count > 1;
        }

        /// <summary>Sekmeyi açar (aramadan gelince); seçili öğede yoksa false.</summary>
        public bool Select(string key)
        {
            int i = IndexOf(key);
            if (i >= 0) _bar.SelectedIndex = i;
            return i >= 0;
        }

        public int IndexOf(string key) { return _items.FindIndex(i => i.Key == key); }

        public static KeyValuePair<string, string> Tab(string key, string text) { return new KeyValuePair<string, string>(key, text); }
    }
}
