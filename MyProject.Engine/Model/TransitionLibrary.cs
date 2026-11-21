using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G53: geçiş kodundan geçiş tanımına (EffectDescriptor, kind = transition) ulaşma yolu. Yalnız yerleşik geçişler (BuiltIn\Transitions).
    /// Efekt kaynaklarından (<see cref="IEffectSource"/>) AYRIDIR: geçişler efekt listesinde ve efekt kataloğunda görünmez.
    /// </summary>
    public static class TransitionLibrary
    {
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
                foreach (BuiltInEffect e in BuiltInTransitions.LoadAll()) { map[e.Code] = e.Descriptor; codes.Add(e.Code); }
                _codes = codes;
                _byCode = map;
            }
        }

        /// <summary>Geçiş kodlarının listesi (listede görünme sırasıyla).</summary>
        public static IReadOnlyList<string> Codes { get { Ensure(); return _codes; } }

        /// <summary>Bulunamazsa null.</summary>
        public static EffectDescriptor Resolve(string code)
        {
            Ensure();
            EffectDescriptor d;
            return code != null && _byCode.TryGetValue(code, out d) ? d : null;
        }

        /// <summary>
        /// LLM'in "hangi geçişler var?" sorusu: her geçişin tanımı tek JSON dizisinde (kod, ad, açıklama, varsayılan süre, eğri, parametreler).
        /// Efekt kataloğu (<see cref="EffectCatalog.ToJson"/>) ile AYNI biçim; ek alanlar: kind, durationMs, curve. Efekt listesine karışmaz.
        /// </summary>
        public static string ToJson()
        {
            var arr = new JArray();
            foreach (string code in Codes)
            {
                EffectDescriptor d = Resolve(code);
                var o = JObject.Parse(d.ToJson());
                o["code"] = code;
                arr.Add(o);
            }
            return arr.ToString(Formatting.Indented);
        }
    }
}
