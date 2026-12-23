using System;
using MyProject.Engine;

namespace MyProject.UI.Editor
{
    // G89: seçimi kombo olarak kaydetme isteği. Zaman çizgisi yalnız "istendi" der; pencereyi form açar, kaydı kütüphane yapar.
    public partial class TimelineView
    {
        /// <summary>Sağ tık › "Kombo olarak kaydet…" ya da kısayolu.</summary>
        public event EventHandler SaveComboRequested;

        /// <summary>Seçim boşsa ne yapılacağını söyler; doluysa formdan pencereyi ister.</summary>
        public bool RequestSaveCombo()
        {
            if (_session == null) return false;
            if (_selected.Count == 0) { Report(UiText.T("combo.selectFirst"), true); return false; }
            var h = SaveComboRequested;
            if (h != null) h(this, EventArgs.Empty);
            return h != null;
        }

        /// <summary>Seçimde komboya girebilecek en az bir öğe (efekt, yazı, kodla üretilen ses efekti) var mı? Hızlı denetim: içerik kurulmaz.</summary>
        public bool HasComboItems
        {
            get
            {
                if (_session == null) return false;
                foreach (string id in _selected)
                {
                    ItemInfo it = FindInfo(id);
                    if (it == null) continue;
                    if (it.Effect != null || it.Text != null) return true;
                    if (it.Kind == ItemKind.AudioClip && ComboContent.IsSfx(_session.Document.FindMedia(it.Clip.Media))) return true;
                }
                return false;
            }
        }
    }
}
