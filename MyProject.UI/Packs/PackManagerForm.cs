using System;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.UI.Controls;

namespace MyProject.UI.Packs
{
    /// <summary>
    /// Kombolarım penceresi (eski adıyla Paketlerim): G47'den beri İNCE KABUK. Liste, ayrıntı tablosu, dışa/içe aktarma ve bütün
    /// iş akışı PackManagerView UserControl'ündedir; Kütüphanem penceresinin "Kombolar" sekmesi aynı görünümü barındırır.
    /// Eski çağıranlar ve testler bu sınıfın üyelerini aynen kullanır (hepsi görünüme iletilir).
    /// Veritabanı tablosu ve BLL adları "Pack" olarak kalır; yalnız ekranda okunan metin "Kombo"dur (UiTerms).
    /// </summary>
    public class PackManagerForm : Form
    {
        private readonly PackManagerView _view = new PackManagerView();

        public PackManagerForm()
        {
            Text = UiTerms.MyCombos;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 3, UiTheme.SidePanelWidth * 2);
            Controls.Add(_view);
            UiTheme.Apply(this);
        }

        /// <summary>İçerik görünümü (Kütüphanem'deki sekmeyle aynı sınıf).</summary>
        public PackManagerView View { get { return _view; } }

        /// <summary>.json dosyasını forma bırakıp içe aktarma açık mı (görünümün AllowDrop'u).</summary>
        public override bool AllowDrop { get { return _view.AllowDrop; } set { _view.AllowDrop = value; } }

        public Func<string, bool> Confirm { get { return _view.Confirm; } set { _view.Confirm = value; } }
        public Func<string, string> ChooseExportPath { get { return _view.ChooseExportPath; } set { _view.ChooseExportPath = value; } }
        public Func<string> ChooseImportPath { get { return _view.ChooseImportPath; } set { _view.ChooseImportPath = value; } }
        public Action<PackImportReport> ShowImportReport { get { return _view.ShowImportReport; } set { _view.ShowImportReport = value; } }
        public Action<string> ShowImportError { get { return _view.ShowImportError; } set { _view.ShowImportError = value; } }

        public int RowCount { get { return _view.RowCount; } }
        public int DetailRowCount { get { return _view.DetailRowCount; } }
        public RoundButton ExportButton { get { return _view.ExportButton; } }
        public RoundButton ImportButton { get { return _view.ImportButton; } }
        public string StatusText { get { return _view.StatusText; } }
        public int SelectedPackId { get { return _view.SelectedPackId; } }

        public Result ExportSelected() { return _view.ExportSelected(); }
        public DataResult<PackImportReport> ImportWithDialog() { return _view.ImportWithDialog(); }
        public DataResult<PackImportReport> ImportFile(string path) { return _view.ImportFile(path); }
        public void ReloadList(string search = null) { _view.ReloadList(search); }
        public void SelectById(int packId) { _view.SelectById(packId); }
        public static Pack BuildCopy(Pack source) { return PackManagerView.BuildCopy(source); }
        public Result DeleteSelected() { return _view.DeleteSelected(); }
    }
}
