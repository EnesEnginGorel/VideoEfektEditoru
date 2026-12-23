using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Packs
{
    /// <summary>
    /// Paket öğelerinin zamanlama hesabı. Bir öğe, paketin başından "gecikme" kadar sonra başlar ve presetin zarfı
    /// (attack + hold + decay) kadar sürer: bitiş = gecikme + attack + hold + decay. Paket süresi en geç biten öğenin bitişidir.
    /// </summary>
    public static class PackTiming
    {
        /// <summary>Öğenin paket başından itibaren bitiş anı (ms). Zarf yoksa ya da JSON okunamazsa zarf süresi 0 sayılır.</summary>
        public static int EndMs(int offsetMs, string paramValuesJson)
        {
            return offsetMs + EnvelopeMs(paramValuesJson);
        }

        /// <summary>Verilen (gecikme, presetJson) çiftlerinin en büyük bitişi; boş listede 0.</summary>
        public static int TotalMs(IEnumerable<KeyValuePair<int, string>> items)
        {
            int total = 0;
            if (items == null) return total;
            foreach (var it in items) total = Math.Max(total, EndMs(it.Key, it.Value));
            return total;
        }

        /// <summary>Milisaniyeyi "0.590 sn" biçimine çevirir (nokta ayracı; Türkçe Windows'ta virgül çıkmasın).</summary>
        public static string FormatSeconds(int ms)
        {
            return UiText.F("packs.seconds", (ms / 1000.0).ToString("0.000", CultureInfo.InvariantCulture));
        }

        private static int EnvelopeMs(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return 0;
            JObject root;
            try { root = JObject.Parse(json); }
            catch (JsonException) { return 0; }

            var env = root["envelope"] as JObject;
            if (env == null) return 0;
            return ReadMs(env["attackMs"]) + ReadMs(env["holdMs"]) + ReadMs(env["decayMs"]);
        }

        private static int ReadMs(JToken token)
        {
            if (token == null) return 0;
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float) return 0;
            double v = (double)token;
            return v > 0 ? (int)Math.Round(v) : 0;
        }
    }
}
