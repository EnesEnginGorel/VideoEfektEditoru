using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G59: üretici kodundan üretici tanımına (EffectDescriptor, kind = generator) ulaşma yolu. Üretici = girdisi olmayan, görüntüyü formülle çizen katman
    /// (<see cref="ClipItem.Generator"/>). Yerleşikler BuiltIn\Generators; kullanıcının "kind": "generator" efekti "user/&lt;kod&gt;" adıyla efekt kaynağından gelir.
    /// Yerleşik üreticiler efekt listesinde ve efekt kataloğunda görünmez.
    /// </summary>
    public static class GeneratorLibrary
    {
        public const string UserPrefix = "user/";

        private static readonly object Gate = new object();
        private static Dictionary<string, EffectDescriptor> _byCode;
        private static List<string> _codes;

        private static void Ensure()
        {
            if (_byCode != null) return;
            lock (Gate)
            {
                if (_byCode != null) return;
                var map = new Dictionary<string, EffectDescriptor>(StringComparer.Ordinal);
                var codes = new List<string>();
                foreach (BuiltInEffect e in BuiltInGenerators.LoadAll()) { map[e.Code] = e.Descriptor; codes.Add(e.Code); }
                _codes = codes;
                _byCode = map;
            }
        }

        /// <summary>Yerleşik üretici kodları (listede görünme sırasıyla).</summary>
        public static IReadOnlyList<string> Codes { get { Ensure(); return _codes; } }

        /// <summary>Yerleşik üretici; bulunamazsa null.</summary>
        public static EffectDescriptor Resolve(string code)
        {
            Ensure();
            EffectDescriptor d;
            return code != null && _byCode.TryGetValue(code, out d) ? d : null;
        }

        /// <summary>Yerleşik üretici ya da kaynaktaki kullanıcı üreticisi; bulunamazsa (ya da kod bir üretici değilse) null.</summary>
        public static EffectDescriptor Resolve(IEffectSource effects, string code)
        {
            EffectDescriptor d = Resolve(code);
            if (d != null) return d;
            d = effects != null && code != null ? effects.Resolve(code) : null;
            return d != null && d.IsGenerator ? d : null;
        }

        /// <summary>Yerleşikler + kaynaktaki kullanıcı üreticileri.</summary>
        public static List<string> AllCodes(IEffectSource effects)
        {
            var list = new List<string>(Codes);
            if (effects != null)
                foreach (string code in effects.Codes)
                {
                    if (list.Contains(code)) continue;
                    EffectDescriptor d = effects.Resolve(code);
                    if (d != null && d.IsGenerator) list.Add(code);
                }
            return list;
        }

        /// <summary>İnsan için ad: "Gradyan (Doğrusal)". Parantez içi, üreticinin ilk seçim (@choice) parametresinin o anki seçeneğidir.</summary>
        public static string DisplayName(EffectDescriptor d, JObject prms)
        {
            if (d == null) return "?";
            EffectParam p = d.Params.FirstOrDefault(x => x.Choices != null && (x.Name == "kind" || x.Name == "palette" || x.Name == "look"));
            if (p == null) return d.Meta.Name;
            JToken t = prms != null ? prms[p.Name] : null;
            double v = t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? (double)t : p.Default;
            int i = (int)Math.Floor(v + 1e-4);
            return i >= 0 && i < p.Choices.Length ? d.Meta.Name + " (" + p.Choices[i] + ")" : d.Meta.Name;
        }

        /// <summary>
        /// LLM'in "hangi üreticiler var?" sorusu: her üreticinin tanımı tek JSON dizisinde (kod, ad, açıklama, varsayılan karışım, parametreler, tutamak, stil).
        /// Efekt kataloğu (<see cref="EffectCatalog.ToJson"/>) ile aynı biçim; ek alan: kind. 'effects' verilirse kullanıcı üreticileri de eklenir.
        /// </summary>
        public static string ToJson(IEffectSource effects = null)
        {
            var arr = new JArray();
            foreach (string code in AllCodes(effects))
            {
                EffectDescriptor d = Resolve(effects, code);
                var o = JObject.Parse(d.ToJson());
                o["code"] = code;
                arr.Add(o);
            }
            return arr.ToString(Formatting.Indented);
        }
    }

    /// <summary>
    /// G59: efekt kaynağına yerleşik üretici ÇÖZÜMLEMESİ ekleyen sarmalayıcı (önizlemedeki denetçi, tutamaklar ve proje özeti üretici öğesinin
    /// tanımını bulsun diye). <see cref="Codes"/> DEĞİŞMEZ: efekt listeleri, katalog ve öneriler üreticileri göstermez.
    /// </summary>
    public sealed class GeneratorEffectSource : IEffectSource
    {
        private readonly IEffectSource _inner;

        private GeneratorEffectSource(IEffectSource inner) { _inner = inner; }

        /// <summary>Zaten sarılıysa aynısını döner.</summary>
        public static IEffectSource Wrap(IEffectSource inner)
        {
            if (inner == null) throw new ArgumentNullException("inner");
            return inner as GeneratorEffectSource ?? new GeneratorEffectSource(inner);
        }

        public EffectDescriptor Resolve(string effectRef)
        {
            return _inner.Resolve(effectRef) ?? GeneratorLibrary.Resolve(effectRef);
        }

        public IReadOnlyList<string> Codes { get { return _inner.Codes; } }
    }
}
