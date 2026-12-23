using System;
using System.Text;
using System.Text.RegularExpressions;

namespace MyProject.UI
{
    /// <summary>
    /// Kullanıcıya görünen ADLARIN tek sözlüğü (G47). Öğrenci kararı: arayüzde "Paket" yerine "Kombo" denir.
    /// Veritabanı tablosu (Packs), BLL adları, dosya uzantısı ve JSON alanları DEĞİŞMEZ; yalnız ekranda okunan metin buradan gelir.
    /// Adı yeniden değiştirmek isterseniz yalnız bu dosyadaki sabitleri değiştirmek yeter.
    /// Türkçe ek uyumu (kombo + yu / ya / nun) yüzünden her kullanım yeri için ayrı bir sabit var: ekleri elle birleştirmek yerine tam cümleler tutulur.
    /// </summary>
    public static class UiTerms
    {
        // ---- Temel ad biçimleri
        /// <summary>Başlık/ad biçimi: "Kombo".</summary>
        public static string Combo { get { return UiText.T("terms.combo"); } }
        /// <summary>Çoğul (sekme başlığı): "Kombolar".</summary>
        public static string Combos { get { return UiText.T("terms.combos"); } }
        /// <summary>"Kombolarım": ana menü düğmesi ve yönetici pencere başlığı (eskiden Paketlerim).</summary>
        public static string MyCombos { get { return UiText.T("terms.myCombos"); } }

        // ---- Pencere, düğme ve alan adları
        public static string NewCombo { get { return UiText.T("terms.newCombo"); } }
        public static string EditCombo { get { return UiText.T("terms.editCombo"); } }
        public static string ComboName { get { return UiText.T("terms.comboName"); } }
        public static string ComboDescription { get { return UiText.T("terms.comboDescription"); } }
        public static string SearchCombo { get { return UiText.T("terms.searchCombo"); } }
        public static string ComboDuration { get { return UiText.T("terms.comboDuration"); } }
        public static string ComboSaveFailed { get { return UiText.T("terms.comboSaveFailed"); } }
        public static string ComboTimeStrip { get { return UiText.T("terms.comboTimeStrip"); } }
        public static string ComboTimeStripEmpty { get { return UiText.T("terms.comboTimeStripEmpty"); } }
        public static string SelectedComboItems { get { return UiText.T("terms.selectedComboItems"); } }
        public static string ComboImported { get { return UiText.T("terms.comboImported"); } }
        public static string ExportComboTitle { get { return UiText.T("terms.exportComboTitle"); } }
        public static string ImportComboTitle { get { return UiText.T("terms.importComboTitle"); } }
        public static string ComboFileFilter { get { return UiText.T("terms.comboFileFilter"); } }

        // ---- Durum / yönerge cümleleri
        public static string NoComboYet { get { return UiText.T("terms.noComboYet"); } }
        public static string PickComboFirst { get { return UiText.T("terms.pickComboFirst"); } }
        public static string PickComboToExport { get { return UiText.T("terms.pickComboToExport"); } }
        public static string ComboSaved { get { return UiText.T("terms.comboSaved"); } }
        public static string RemovedFromCombos { get { return UiText.T("terms.removedFromCombos"); } }

        /// <summary>Silme sorusu: "'ad' kombosu silinsin mi? Presetler silinmez."</summary>
        public static string ConfirmDeleteCombo(string name)
        {
            return UiText.F("terms.confirmDeleteCombo", name);
        }

        /// <summary>Editör durum çubuğu: "Darbe kombosu 2.000 sn'ye yerleştirildi (3 efekt)".</summary>
        public static string ComboPlaced(string title, string seconds, int count)
        {
            return UiText.F("terms.comboPlaced", title, seconds, count);
        }

        public static string ComboReadFailed { get { return UiText.T("terms.comboReadFailed"); } }
        public static string ComboPlacementReadFailed { get { return UiText.T("terms.comboPlacementReadFailed"); } }
        public static string LibraryClosedNoCombo { get { return UiText.T("terms.libraryClosedNoCombo"); } }
        public static string CombosLoadFailed { get { return UiText.T("terms.combosLoadFailed"); } }
        public static string EditorNoComboYet { get { return UiText.T("terms.editorNoComboYet"); } }

        /// <summary>Kombo öğesi ile preset farkı açıklaması (ItemInspector ipucu).</summary>
        public static string PresetVsComboItemTip { get { return UiText.T("terms.presetVsComboItemTip"); } }

        // ---- Kütüphanem penceresi
        public static string LibraryWindow { get { return UiText.T("terms.libraryWindow"); } }
        public static string TabEffects { get { return UiText.T("terms.tabEffects"); } }
        public static string TabPresets { get { return UiText.T("terms.tabPresets"); } }
        public static string TabTransitions { get { return UiText.T("terms.tabTransitions"); } }

        // Editör sol panelinin sekme başlıkları: panel 320 px'tir ve dört başlık KIRPILMADAN sığmalı (çoğul başlıklar 339 px isterdi).
        // Bu yüzden tekil ve kısadırlar; Kütüphanem penceresinin geniş sekmeleri çoğuldur (Efektler · Ayarlar · Kombolar · Geçişler).
        public static string EditorTabEffects { get { return UiText.T("terms.editorTabEffects"); } }
        public static string EditorTabPresets { get { return UiText.T("terms.editorTabPresets"); } }
        public static string EditorTabCombos { get { return UiText.T("terms.editorTabCombos"); } }
        public static string EditorTabTransitions { get { return UiText.T("terms.editorTabTransitions"); } }

        // ---------------------------------------------------------------- Hizmet iletilerini çevirme

        // Tek tırnak içindeki parçalar KULLANICI VERİSİDİR (kombo/preset adı): olduğu gibi bırakılır, yalnız dışarıdaki sözcükler çevrilir.
        private static readonly Regex PackWord = new Regex(@"'[^']*'|\b([Pp])aket(\w*)", RegexOptions.Compiled);

        /// <summary>
        /// BLL/servis iletilerinde (değiştirmediğimiz katman) geçen "paket" sözcüklerini kullanıcıya "kombo" olarak gösterir.
        /// Yalnız ekrana yazmadan hemen önce uygulanır; ileti makineye gidiyorsa uygulanmaz. Türkçe ekler düzgün çevrilir:
        /// paket→kombo, paketi→komboyu, pakete→komboya, paketin→kombonun, paketten→kombodan, paketler→kombolar, paketlerden→kombolardan.
        /// </summary>
        public static string Localize(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return PackWord.Replace(text, m =>
            {
                if (!m.Groups[1].Success) return m.Value;   // tırnaklı kullanıcı verisi: dokunma
                string suffix = m.Groups[2].Value;
                bool upper = m.Groups[1].Value == "P";
                string tail = ConvertSuffix(suffix);
                string stem = upper ? "Kombo" : "kombo";
                return stem + tail;
            });
        }

        private static string ConvertSuffix(string suffix)
        {
            switch (suffix)
            {
                case "": return "";
                case "i": return "yu";          // paketi → komboyu
                case "e": return "ya";          // pakete → komboya
                case "in": return "nun";        // paketin → kombonun
                case "ten": return "dan";       // paketten → kombodan
                case "te": return "da";         // pakette → komboda
                case "ler": return "lar";       // paketler → kombolar
                case "leri": return "ları";     // paketleri → komboları
                case "lerin": return "ların";
                case "lere": return "lara";
                case "lerde": return "larda";
                case "lerden": return "lardan";
                case "im": return "m";
                case "lerim": return "larım";
                case "imiz": return "muz";
                default: return suffix;          // bilinmeyen ek: kök değişir, ek olduğu gibi kalır
            }
        }
    }
}
