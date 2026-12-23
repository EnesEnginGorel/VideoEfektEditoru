using System;
using System.Windows.Forms;
using MyProject.BLL;

namespace MyProject.UI.Packs
{
    /// <summary>Kombo dosyası (.pkt.json) seçme pencereleri ve sürüklenen dosya: eski yönetici ile Kütüphanem › Kombolar ortak kullanır.</summary>
    internal static class PackFileDialogs
    {
        public static string AskExportPath(IWin32Window owner, string suggestedName)
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = UiTerms.ExportComboTitle;
                dlg.Filter = UiTerms.ComboFileFilter + " (*" + PackExchangeService.FileExtension + ")|*" + PackExchangeService.FileExtension + "|" + UiText.T("packs.allFiles") + " (*.*)|*.*";
                dlg.FileName = suggestedName;
                dlg.OverwritePrompt = true;
                return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.FileName : null;
            }
        }

        public static string AskImportPath(IWin32Window owner)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = UiTerms.ImportComboTitle;
                dlg.Filter = UiTerms.ComboFileFilter + " (*" + PackExchangeService.FileExtension + ")|*" + PackExchangeService.FileExtension + "|JSON (*.json)|*.json|" + UiText.T("packs.allFiles") + " (*.*)|*.*";
                return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.FileName : null;
            }
        }

        /// <summary>Sürüklenen veride tek bir .json dosyası varsa yolu; yoksa null.</summary>
        public static string DroppedPackFile(IDataObject data)
        {
            var files = data == null ? null : data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length != 1) return null;
            return files[0].EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? files[0] : null;
        }
    }
}
