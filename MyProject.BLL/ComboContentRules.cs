using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.BLL
{
    /// <summary>
    /// G89: kombo içeriğinin (Packs.ContentJson) kayıt öncesi denetimi. BLL motoru bilmez: burada yalnız belgenin iskeleti denetlenir
    /// (sürüm, öğe sayısı, tür, zaman). Öğe alanlarının ayrıntısını bırakma sırasında motorun ComboContent'i doğrular. Biçim: docs\PAKET_BICIMI.md ("content").
    /// </summary>
    internal static class ComboContentRules
    {
        public const int SupportedSchemaVersion = 1;
        public const int MaxItems = 200;
        public const int MaxBytes = 1024 * 1024;
        public const int MaxStartMs = 600000;

        /// <summary>Metni okur; geçersizse null + Türkçe neden.</summary>
        public static JObject Read(string json, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(json)) { error = "Kombo içeriği boş."; return null; }
            if (Encoding.UTF8.GetByteCount(json) > MaxBytes) { error = "Kombo çok büyük: içerik en çok 1 MB olabilir."; return null; }
            JObject o;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None }) o = JToken.ReadFrom(reader) as JObject;
            }
            catch (JsonReaderException ex) { error = "Kombo içeriği okunamadı (satır " + ex.LineNumber + "): " + ex.Message; return null; }
            if (o == null) { error = "Kombo içeriği bir JSON nesnesi olmalı."; return null; }
            List<KeyValuePair<string, string>> errors = Check(o);
            if (errors.Count == 0) return o;
            error = errors[0].Key + ": " + errors[0].Value;
            return null;
        }

        /// <summary>İskelet hataları: (alan yolu, ileti). Boş liste = sağlam.</summary>
        public static List<KeyValuePair<string, string>> Check(JObject o)
        {
            var errors = new List<KeyValuePair<string, string>>();
            Action<string, string> err = (path, message) => errors.Add(new KeyValuePair<string, string>(path, message));
            JToken sv = o["schemaVersion"];
            if (sv == null || sv.Type != JTokenType.Integer || (long)sv < 1) err("schemaVersion", "eksik ya da geçersiz; " + SupportedSchemaVersion + " olmalı.");
            else if ((long)sv > SupportedSchemaVersion) err("schemaVersion", (long)sv + " desteklenmeyen sürüm; bu uygulama en çok " + SupportedSchemaVersion + " okur.");
            var lanes = o["lanes"] as JArray;
            if (lanes == null || lanes.Count == 0) err("lanes", "eksik ya da boş; ör. [{\"kind\":\"effects\"}].");
            var items = o["items"] as JArray;
            if (items == null || items.Count == 0) { err("items", "boş; kombo en az 1 öğe içermelidir."); return errors; }
            if (items.Count > MaxItems) { err("items", items.Count + " öğe var; en çok " + MaxItems + " olabilir."); return errors; }
            for (int i = 0; i < items.Count; i++)
            {
                string path = "items[" + i.ToString(CultureInfo.InvariantCulture) + "]";
                var item = items[i] as JObject;
                if (item == null) { err(path, "nesne olmalı."); continue; }
                if (item["type"] == null || item["type"].Type != JTokenType.String) err(path + ".type", "eksik; effect, text ya da sfx olmalı.");
                JToken start = item["startMs"];
                if (start != null && (start.Type != JTokenType.Integer || (long)start < 0 || (long)start > MaxStartMs))
                    err(path + ".startMs", "tamsayı ve 0.." + MaxStartMs + " ms aralığında olmalı.");
                JToken lane = item["lane"];
                if (lane == null || lane.Type != JTokenType.Integer || (long)lane < 0 || lanes != null && (long)lane >= lanes.Count)
                    err(path + ".lane", "lanes dizisindeki bir katmanın sırası olmalı.");
            }
            return errors;
        }

        public static int ItemCount(string json)
        {
            string error;
            JObject o = Read(json, out error);
            return o == null ? 0 : ((JArray)o["items"]).Count;
        }

        /// <summary>İçerikteki efekt öğeleri ("effect" türünde, efekt kodu yazılı olanlar).</summary>
        public static IEnumerable<JObject> EffectItems(JObject content)
        {
            return (content["items"] as JArray ?? new JArray()).OfType<JObject>()
                .Where(i => i["type"] != null && i["type"].Type == JTokenType.String && (string)i["type"] == "effect" && i["effect"] != null && i["effect"].Type == JTokenType.String);
        }
    }
}
