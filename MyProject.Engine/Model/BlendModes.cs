using MyProject.Effects;
using System.Collections.Generic;
using System.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Karışım modu (G57-B): bir klibin / yazının / efekt öğesinin altındaki görüntüyle nasıl birleştiği.
    /// Ad kümesi üç yerde AYNIDIR (klip, yazı, efekt öğesi). Belgede yalnız "normal"den farklıysa yazılır (eski projeler bayt bayt aynı).
    ///   normal    : üstteki, alttakini örter (alfa kadar)
    ///   screen    : "ekran" — 1 − (1−alt)(1−üst): aydınlatır, 1'i aşmaz (ışık, sis)
    ///   add       : "topla" — alt + üst: ışıklar toplanır (kıvılcım, parıltı); LİNEER ışık uzayında hesaplanır (efektlerle aynı kural)
    ///   multiply  : "çarp" — alt · üst: yalnız karartır (gölge, doku)
    ///   overlay   : "bindir" — koyuda çarp, açıkta ekran: kontrastı artırır
    ///   softlight : "yumuşak ışık" — overlay'in yumuşak hâli
    ///   darken    : "koyulaştır" — her kanalda ikisinin KÜÇÜĞÜ
    ///   lighten   : "açıklaştır" — her kanalda ikisinin BÜYÜĞÜ
    /// </summary>
    public static class BlendModes
    {
        public const string Normal = "normal";

        /// <summary>Geçerli adlar, arayüzde gösterim sırasıyla.</summary>
        public static readonly string[] Names = { "normal", "screen", "add", "multiply", "overlay", "softlight", "darken", "lighten" };

        private static readonly Dictionary<string, string> Labels = new Dictionary<string, string>
        {
            { "normal", "Normal" }, { "screen", "Ekran" }, { "add", "Topla" }, { "multiply", "Çarp" },
            { "overlay", "Bindir" }, { "softlight", "Yumuşak ışık" }, { "darken", "Koyulaştır" }, { "lighten", "Açıklaştır" }
        };

        public static bool IsValid(string name)
        {
            return name != null && Names.Contains(name);
        }

        /// <summary>Arayüz adı ("screen" → "Ekran"); bilinmeyen ad olduğu gibi döner.</summary>
        public static string Label(string name)
        {
            string l;
            return name != null && Labels.TryGetValue(name, out l) ? l : name;
        }

        /// <summary>Arayüz adından kod adına ("Ekran" → "screen"); bulunamazsa null.</summary>
        public static string FromLabel(string label)
        {
            foreach (KeyValuePair<string, string> kv in Labels)
                if (kv.Value == label) return kv.Key;
            return null;
        }

        /// <summary>Hata metni (geçersizse) ya da null. Yol, hatanın konumudur.</summary>
        public static MessageText Check(string name)
        {
            if (IsValid(name)) return null;
            return Msg.Concat(Msg.T("engine.blend.invalidMode", "karışım modu '{0}' geçersiz. ", name), Suggest.Hint(name, Names, Msg.T("engine.label.validModes", "geçerli modlar")));
        }

        /// <summary>null/"normal" → null (belgede yazılmaz); diğerleri olduğu gibi.</summary>
        public static string ForStorage(string name)
        {
            return string.IsNullOrEmpty(name) || name == Normal ? null : name;
        }
    }
}
