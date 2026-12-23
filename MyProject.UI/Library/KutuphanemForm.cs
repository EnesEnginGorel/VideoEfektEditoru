using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MyProject.Entities;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Effects;
using MyProject.UI.Packs;
using MyProject.UI.Presets;

namespace MyProject.UI.Library
{
    /// <summary>
    /// Kütüphanem penceresi (klasik menüden açılır; tek örnek). İçeriği LibraryView'dır; ana ekranın Kütüphanem sayfası da aynı görünümü
    /// gösterir (G88). Buradaki üyeler yalnız içeriğe iletir: pencereyi kullanan kod ve testler değişmeden çalışır.
    /// </summary>
    public class KutuphanemForm : Form
    {
        public const string KeyEffects = LibraryView.KeyEffects;
        public const string KeyPresets = LibraryView.KeyPresets;
        public const string KeyCombos = LibraryView.KeyCombos;
        public const string KeyTransitions = LibraryView.KeyTransitions;

        private static KutuphanemForm _current;

        private readonly LibraryView _view = new LibraryView();

        public KutuphanemForm()
        {
            Text = UiTerms.LibraryWindow;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(UiTheme.SidePanelWidth * 3 + UiTheme.LabelWidth * 2, UiTheme.SidePanelWidth * 2 + UiTheme.ControlHeight * 2);
            MinimumSize = new Size(UiTheme.SidePanelWidth * 3, UiTheme.SidePanelWidth * 2);
            Controls.Add(_view);
            UiTheme.Apply(this);
            Shown += (s, e) => _view.WarmUpOtherTabs();
            FormClosed += (s, e) =>
            {
                _view.Shutdown();
                if (ReferenceEquals(_current, this)) _current = null;
            };
        }

        /// <summary>Açık Kütüphanem penceresi (yoksa null).</summary>
        public static KutuphanemForm Current { get { return _current != null && !_current.IsDisposed ? _current : null; } }

        /// <summary>Pencereyi açar; zaten açıksa öne getirir (tek örnek, Projelerim deseni).</summary>
        public static KutuphanemForm Open()
        {
            var existing = Current;
            if (existing != null) { existing.Activate(); return existing; }
            _current = new KutuphanemForm();
            _current.Show();
            return _current;
        }

        public LibraryView View { get { return _view; } }

        public Func<EditorForm> FindEditor { get { return _view.FindEditor; } set { _view.FindEditor = value; } }
        public Func<string, bool> AskOpenEditor { get { return _view.AskOpenEditor; } set { _view.AskOpenEditor = value; } }
        public Func<EditorForm> EditorFactory { get { return _view.EditorFactory; } set { _view.EditorFactory = value; } }

        public SegmentedTabs Tabs { get { return _view.Tabs; } }
        public RoundInputBox SearchBox { get { return _view.SearchBox; } }
        public RoundButton UseButton { get { return _view.UseButton; } }
        public string StatusText { get { return _view.StatusText; } }
        public IList<string> TabTitles { get { return _view.TabTitles; } }
        public string CurrentKey { get { return _view.CurrentKey; } }
        public bool HasTransitionsTab { get { return _view.HasTransitionsTab; } }
        public EffectManagerView EffectsView { get { return _view.EffectsView; } }
        public PresetManagerView PresetsView { get { return _view.PresetsView; } }
        public Combos.ComboLibraryView CombosView { get { return _view.CombosView; } }
        public TransitionsView TransitionsView { get { return _view.TransitionsView; } }

        public void SelectTab(string key) { _view.SelectTab(key); }
        public void SetSearch(string text) { _view.SetSearch(text); }
        public Result UseSelectedInEditor() { return _view.UseSelectedInEditor(); }
    }
}
