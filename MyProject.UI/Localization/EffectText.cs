using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MyProject.Effects;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace MyProject.UI
{
    /// <summary>
    /// Efekt, geçiş, üretici, parametre, seçenek, stil ve kategori adlarının EKRANDAKİ dili (G86-2).
    /// Türkçe: efekt dosyasındaki metin aynen. İngilizce: gömülü Localization\effects.en.json; karşılığı yoksa yine Türkçe.
    /// Yalnız GÖSTERİM: belgeye, komutlara ve önbellek anahtarlarına hep asıl değer (kod, Türkçe stil adı, seçenek sırası) gider.
    /// Anahtarlar: "kod", "kod.desc", "kod.param", "kod.param.desc", "kod.param.0" (seçenek sırası), "kod.style.Türkçe ad",
    /// "@category.Ad", "@textstyle.Ad", "@blend.kod". Yalnız YERLEŞİK efektler çevrilir: kullanıcının aynı kodlu efekti kendi adını korur.
    /// </summary>
    public static class EffectText
    {
        private static readonly Dictionary<string, string> English = Load();
        private static Dictionary<string, BuiltInInfo> _builtIns;

        private sealed class BuiltInInfo
        {
            public string Sksl;
            public string Name;
        }

        private static bool Translating { get { return UiText.Language == UiLanguage.English; } }

        // ---------------------------------------------------------------- efekt / geçiş / üretici

        public static string Name(EffectDescriptor d)
        {
            return Of(d, "", d.Meta.Name);
        }

        public static string Description(EffectDescriptor d)
        {
            return Of(d, ".desc", d.Meta.Description);
        }

        /// <summary>Veritabanı satırından gelen ad (preset kartı, yerleşik efekt listesi): yalnız ad yerleşiğinkiyle aynıysa çevrilir.</summary>
        public static string NameByCode(string code, string shownName)
        {
            BuiltInInfo info;
            string text;
            if (!Translating || code == null || !BuiltIns.TryGetValue(code, out info) || info.Name != shownName) return shownName;
            return English.TryGetValue(code, out text) ? text : shownName;
        }

        /// <summary>Arama için: asıl ad + (varsa) İngilizce ad. Arama dilden bağımsız ikisini de bulur.</summary>
        public static string SearchNames(EffectDescriptor d)
        {
            string english;
            if (IsBuiltIn(d) && English.TryGetValue(d.Meta.Code, out english)) return d.Meta.Name + "\n" + english;
            return d.Meta.Name;
        }

        // ---------------------------------------------------------------- parametreler

        public static string Label(EffectDescriptor d, EffectParam p)
        {
            return Of(d, "." + p.Name, string.IsNullOrEmpty(p.Label) ? p.Name : p.Label);
        }

        public static string Description(EffectDescriptor d, EffectParam p)
        {
            return Of(d, "." + p.Name + ".desc", p.Description);
        }

        public static string Choice(EffectDescriptor d, EffectParam p, int index)
        {
            return Of(d, "." + p.Name + "." + index.ToString(System.Globalization.CultureInfo.InvariantCulture), p.Choices[index]);
        }

        /// <summary>Hızlı stilin görünen adı. Komuta giden ad stilin asıl adıdır (s.Name).</summary>
        public static string Style(EffectDescriptor d, EffectStyle s)
        {
            return Of(d, ".style." + s.Name, s.Name);
        }

        /// <summary>Koşullu ayarın kilit notu. Türkçede motorun metni (ShowIf.Note) aynen.</summary>
        public static string ConditionNote(EffectDescriptor d, ShowIfCondition c)
        {
            if (!Translating) return ShowIf.Note(d, c);
            EffectParam target = d.Params.FirstOrDefault(x => x.Name == c.Param);
            if (target == null) return ShowIf.Note(d, c);
            string label = Label(d, target);
            int paren = label.IndexOf(" (", StringComparison.Ordinal);
            if (paren > 0) label = label.Substring(0, paren);   // "Angle (°)" → "Angle"
            IEnumerable<string> names = c.Values.Select(v => target.Choices != null ? Choice(d, target, (int)v) : UiText.Number(v, "0.###"));
            string values = string.Join(c.NotEqual ? UiText.T("params.conditionAnd") : UiText.T("params.conditionOr"), names);
            return UiText.F("params.conditionNote", label + (c.NotEqual ? " ≠ " : " = ") + values);
        }

        // ---------------------------------------------------------------- ortak adlar

        /// <summary>Kategori adının görünen hali; girdi asıl (Türkçe) ad, grup/renk anahtarı olarak o kalır.</summary>
        public static string Category(string category)
        {
            return Common("@category." + category, category);
        }

        /// <summary>Hazır yazı stilinin görünen adı (applyTextStyle'a asıl ad gider).</summary>
        public static string TextStyle(string name)
        {
            return Common("@textstyle." + name, name);
        }

        /// <summary>Karışım modunun görünen adı ("screen" → "Ekran" / "Screen").</summary>
        public static string Blend(string mode)
        {
            return Common("@blend." + mode, BlendModes.Label(mode));
        }

        // ---------------------------------------------------------------- iç

        /// <summary>Test/tanı: sözlükte anahtar var mı.</summary>
        internal static bool Has(string key)
        {
            return English.ContainsKey(key);
        }

        /// <summary>Test/tanı: sözlüğün bütün anahtarları.</summary>
        internal static IEnumerable<string> Keys { get { return English.Keys; } }

        private static string Common(string key, string original)
        {
            string text;
            return Translating && English.TryGetValue(key, out text) ? text : original;
        }

        private static string Of(EffectDescriptor d, string suffix, string original)
        {
            string text;
            if (!Translating || !IsBuiltIn(d)) return original;
            return English.TryGetValue(d.Meta.Code + suffix, out text) ? text : original;
        }

        private static bool IsBuiltIn(EffectDescriptor d)
        {
            BuiltInInfo info;
            return d != null && d.Meta.Code != null && BuiltIns.TryGetValue(d.Meta.Code, out info)
                && string.Equals(info.Sksl, d.Sksl, StringComparison.Ordinal);
        }

        private static Dictionary<string, BuiltInInfo> BuiltIns
        {
            get
            {
                if (_builtIns != null) return _builtIns;
                var map = new Dictionary<string, BuiltInInfo>(StringComparer.Ordinal);
                foreach (BuiltInEffect e in BuiltInEffects.LoadAll().Concat(BuiltInTransitions.LoadAll()).Concat(BuiltInGenerators.LoadAll()))
                {
                    DescriptorResult parsed = EffectDescriptor.Parse(e.Sksl);
                    if (parsed.Success) map[e.Code] = new BuiltInInfo { Sksl = e.Sksl, Name = parsed.Descriptor.Meta.Name };
                }
                return _builtIns = map;
            }
        }

        private static Dictionary<string, string> Load()
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                using (Stream stream = typeof(EffectText).Assembly.GetManifestResourceStream("MyProject.UI.Localization.effects.en.json"))
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    foreach (var pair in JObject.Parse(reader.ReadToEnd()))
                        map[pair.Key] = (string)pair.Value;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine("Efekt adları sözlüğü okunamadı: " + ex.Message);   // adlar Türkçe görünür; test bunu yakalar
            }
            return map;
        }
    }
}
