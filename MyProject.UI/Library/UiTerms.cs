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
        public const string Combo = "Kombo";
        /// <summary>Çoğul (sekme başlığı): "Kombolar".</summary>
        public const string Combos = "Kombolar";
        /// <summary>"Kombolarım": ana menü düğmesi ve yönetici pencere başlığı (eskiden Paketlerim).</summary>
        public const string MyCombos = "Kombolarım";

        // ---- Pencere, düğme ve alan adları
        public const string NewCombo = "Yeni kombo";
        public const string EditCombo = "Komboyu düzenle";
        public const string ComboName = "Kombo adı";
        public const string ComboDescription = "Kombo açıklaması";
        public const string SearchCombo = "Kombo ara";
        public const string ComboDuration = "Kombo süresi: ";
        public const string ComboSaveFailed = "Kombo kaydedilemedi";
        public const string ComboTimeStrip = "Kombo zaman şeridi";
        public const string ComboTimeStripEmpty = "Komboya öğe ekleyince süreleri burada görünür";
        public const string SelectedComboItems = "Seçili kombonun öğeleri";
        public const string ComboImported = "Kombo içe aktarıldı";
        public const string ExportComboTitle = "Komboyu dışa aktar";
        public const string ImportComboTitle = "Kombo içe aktar";
        public const string ComboFileFilter = "Kombo dosyası";

        // ---- Durum / yönerge cümleleri
        public const string NoComboYet = "Henüz kombonuz yok — 'Yeni' ile başlayın.";
        public const string PickComboFirst = "Önce listeden bir kombo seçin.";
        public const string PickComboToExport = "Önce listeden dışa aktarılacak komboyu seçin.";
        public const string ComboSaved = "Kombo kaydedildi.";
        public const string RemovedFromCombos = "Şu kombolardan da çıkarılacak: ";

        /// <summary>Silme sorusu: "'ad' kombosu silinsin mi? Presetler silinmez."</summary>
        public static string ConfirmDeleteCombo(string name)
        {
            return "'" + name + "' kombosu silinsin mi? Presetler silinmez.";
        }

        /// <summary>Editör durum çubuğu: "Darbe kombosu 2.000 sn'ye yerleştirildi (3 efekt)".</summary>
        public static string ComboPlaced(string title, string seconds, int count)
        {
            return title + " kombosu " + seconds + " sn'ye yerleştirildi (" + count + " efekt)";
        }

        public const string ComboReadFailed = "Kombo okunamadı: ";
        public const string ComboPlacementReadFailed = "Kombo yerleşimi okunamadı: ";
        public const string LibraryClosedNoCombo = "Kütüphane bu modda kapalı: kombo yerleştirilemez.";
        public const string CombosLoadFailed = "Kombolar yüklenemedi: ";
        public const string EditorNoComboYet = "Henüz kombo yok. Ana menüdeki Kütüphanem penceresinden (Kombolar sekmesi) oluşturabilirsiniz.";

        /// <summary>Kombo öğesi ile preset farkı açıklaması (ItemInspector ipucu).</summary>
        public const string PresetVsComboItemTip =
            "Preset = efekt + parametreler + zarf. Şiddet, karışım, tohum ve başlangıç presete GİRMEZ: onlar kombo öğesinin alanıdır.";

        // ---- Kütüphanem penceresi
        public const string LibraryWindow = "Kütüphanem";
        public const string TabEffects = "Efektler";
        public const string TabPresets = "Ayarlar";
        public const string TabTransitions = "Geçişler";

        // Editör sol panelinin sekme başlıkları: panel 320 px'tir ve dört başlık KIRPILMADAN sığmalı (çoğul başlıklar 339 px isterdi).
        // Bu yüzden tekil ve kısadırlar; Kütüphanem penceresinin geniş sekmeleri çoğuldur (Efektler · Ayarlar · Kombolar · Geçişler).
        public const string EditorTabEffects = "Efekt";
        public const string EditorTabPresets = "Ayar";
        public const string EditorTabCombos = "Kombo";
        public const string EditorTabTransitions = "Geçiş";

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
