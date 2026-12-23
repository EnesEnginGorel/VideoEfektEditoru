using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MyProject.UI.Settings;
using Newtonsoft.Json.Linq;

namespace MyProject.UI
{
    /// <summary>Arayüz dili. Varsayılan Türkçe.</summary>
    public enum UiLanguage { Turkish, English }

    /// <summary>
    /// Arayüz metinlerinin tek kaynağı (G85): gömülü Localization\tr.json ve en.json (düz "ekran.ad" → metin).
    /// İngilizcede eksik anahtar Türkçe metne, o da yoksa anahtarın kendisine düşer; çalışma anında istisna atmaz.
    /// Anahtarlar çağrı yerinde DÜZ YAZILIR (UiText.T("export.start")): test, kaynak dosyaları tarayıp eksik/kullanılmayan anahtarı bulur.
    /// Sayı/tarih ve dosya biçimlerine dokunmaz (InvariantCulture kuralları aynen geçerli).
    /// </summary>
    public static class UiText
    {
        private static readonly Dictionary<string, string> Turkish = Load("tr.json");
        private static readonly Dictionary<string, string> English = Load("en.json");
        private static readonly CultureInfo TurkishCulture = CultureInfo.GetCultureInfo("tr-TR");
        private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");

        private static UiLanguage _language = UiLanguage.Turkish;

        /// <summary>Test için: null değilse her metin bundan geçer (kesik yazı denetiminde Türkçeyi %40 uzatmak).</summary>
        internal static Func<string, string> TestTransform { get; set; }

        /// <summary>Etkin dil. Değiştirmek için SetLanguage (kaydeder).</summary>
        public static UiLanguage Language { get { return _language; } }

        /// <summary>Biçimlendirme (F) için etkin dilin kültürü.</summary>
        public static CultureInfo Culture { get { return _language == UiLanguage.English ? EnglishCulture : TurkishCulture; } }

        /// <summary>Dil değişince tetiklenir. Açık pencereler yeniden yazılmaz; yeni açılanlar yeni dildedir.</summary>
        public static event EventHandler LanguageChanged;

        /// <summary>Dili değiştirir ve ayar dosyasına kaydeder.</summary>
        public static void SetLanguage(UiLanguage language)
        {
            Switch(language);
            UserSettings.SaveLanguage(language);
        }

        /// <summary>Kayıtlı dili yükler (dosya yok/bozuksa Türkçe).</summary>
        public static void LoadSaved()
        {
            Switch(UserSettings.LoadLanguage());
        }

        /// <summary>
        /// EKRANA yazılan sayı: ondalık ayracı arayüz dilinde ("4,0" / "4.0"). Dosya adı, komut ve json biçimleri bunu kullanmaz
        /// (onlar InvariantCulture). Yüzde işaretinin yeri de dile bağlıdır: "common.percent" ("%37" / "37%").
        /// </summary>
        public static string Number(double value, string format)
        {
            return value.ToString(format, Culture);
        }

        private static void Switch(UiLanguage language)
        {
            if (_language == language) return;
            _language = language;
            var handler = LanguageChanged;
            if (handler != null) handler(null, EventArgs.Empty);
        }

        /// <summary>Anahtarın etkin dildeki metni.</summary>
        public static string T(string key)
        {
            string text = Lookup(_language, key);
            return TestTransform == null ? text : TestTransform(text);
        }

        /// <summary>T + string.Format ({0}, {1} …). Çeviride yer tutucu bozuksa biçimlenmemiş metin döner, istisna atmaz.</summary>
        public static string F(string key, params object[] args)
        {
            string format = T(key);
            try { return string.Format(Culture, format, args); }
            catch (FormatException) { return format; }
        }

        /// <summary>Anahtar etkin dilde (ya da Türkçe yedekte) var mı; motor metinleri bulunamayanı kendi Türkçesiyle gösterir (G87).</summary>
        internal static bool TryGet(string key, out string text)
        {
            return (_language == UiLanguage.English ? English : Turkish).TryGetValue(key, out text) || Turkish.TryGetValue(key, out text);
        }

        /// <summary>Anahtarı verilen ön ekle başlayan Türkçe metinler (KnownText kalıpları).</summary>
        internal static IEnumerable<KeyValuePair<string, string>> TurkishStartingWith(string prefix)
        {
            foreach (KeyValuePair<string, string> pair in Turkish)
                if (pair.Key.StartsWith(prefix, StringComparison.Ordinal)) yield return pair;
        }

        private static string Lookup(UiLanguage language, string key)
        {
            string text;
            if (key == null) return string.Empty;
            if (language == UiLanguage.English && English.TryGetValue(key, out text)) return text;
            return Turkish.TryGetValue(key, out text) ? text : key;
        }

        /// <summary>Gömülü sözlüğü okur; okunamazsa boş sözlük (anahtarlar görünür, uygulama çalışır).</summary>
        private static Dictionary<string, string> Load(string file)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                using (Stream stream = typeof(UiText).Assembly.GetManifestResourceStream("MyProject.UI.Localization." + file))
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    foreach (var pair in JObject.Parse(reader.ReadToEnd()))
                        map[pair.Key] = (string)pair.Value;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine("Dil dosyası okunamadı (" + file + "): " + ex.Message);   // anahtarlar görünür; test bunu KALDI yapar
            }
            return map;
        }
    }
}
