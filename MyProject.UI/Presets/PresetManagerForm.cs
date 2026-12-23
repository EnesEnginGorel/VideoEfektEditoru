using System;
using System.Collections.Generic;
using System.Windows.Forms;
using MyProject.Entities;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// Presetlerim penceresi: G47'den beri İNCE KABUK. Kart ızgarası ve bütün iş akışı PresetManagerView UserControl'ündedir;
    /// Kütüphanem penceresinin "Ayarlar" sekmesi (preset = ayar) aynı görünümü barındırır. Eski çağıranlar ve testler bu sınıfın
    /// üyelerini aynen kullanır (hepsi görünüme iletilir).
    /// </summary>
    public class PresetManagerForm : Form
    {
        private readonly PresetManagerView _view = new PresetManagerView();

        public PresetManagerForm()
        {
            Text = UiText.T("menu.presets");
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 3, UiTheme.SidePanelWidth * 2);
            Controls.Add(_view);
            UiTheme.Apply(this);
        }

        /// <summary>İçerik görünümü (Kütüphanem'deki sekmeyle aynı sınıf).</summary>
        public PresetManagerView View { get { return _view; } }

        public Func<string, bool> Confirm { get { return _view.Confirm; } set { _view.Confirm = value; } }
        public Func<PresetEditForm, DialogResult> RunEditDialog { get { return _view.RunEditDialog; } set { _view.RunEditDialog = value; } }

        public int RowCount { get { return _view.RowCount; } }
        public IList<PresetCard> Cards { get { return _view.Cards; } }

        public void ReloadList(string search = null) { _view.ReloadList(search); }
        public void SelectById(int presetId) { _view.SelectById(presetId); }

        public static string BuildDeleteConfirmText(string presetName, IList<string> packNames)
        {
            return PresetManagerView.BuildDeleteConfirmText(presetName, packNames);
        }

        public Result DeleteSelected() { return _view.DeleteSelected(); }
    }
}
