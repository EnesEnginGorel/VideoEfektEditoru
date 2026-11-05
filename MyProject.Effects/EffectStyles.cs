using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Effects
{
    /// <summary>
    /// Hızlı stil: adı olan hazır bir parametre takımı (üst bilgideki "styles" listesinden).
    /// Tek tıkla uygulanır; yazılmayan parametreler olduğu gibi kalır. İsteğe bağlı zarf alanları da değişir.
    ///   { "name": "Altın yağmur", "params": { "kind": 0, "count": 48, "color": "#FFD27A" }, "envelope": { "decayMs": 900 } }
    /// </summary>
    public sealed class EffectStyle
    {
        public const int MaxPerEffect = 8;

        public string Name { get; set; }
        /// <summary>Sayı parametreleri (seçim = sıra numarası).</summary>
        public Dictionary<string, double> Floats { get; } = new Dictionary<string, double>();
        /// <summary>Renk parametreleri, büyük harf "#RRGGBB".</summary>
        public Dictionary<string, string> Colors { get; } = new Dictionary<string, string>();
        /// <summary>İsteğe bağlı kısmi zarf (attackMs/holdMs/decayMs/curve/...); doğrulanmış. Yoksa null.</summary>
        public JObject Envelope { get; set; }

        /// <summary>Stilin parametreleri (sayı + renk) tek JSON nesnesi olarak, efektteki sırayla.</summary>
        public JObject ParamsJson(EffectDescriptor d)
        {
            var o = new JObject();
            foreach (EffectParam p in d.Params)
            {
                double v; string c;
                if (p.Type == "color") { if (Colors.TryGetValue(p.Name, out c)) o[p.Name] = c; }
                else if (Floats.TryGetValue(p.Name, out v)) o[p.Name] = v == Math.Floor(v) && Math.Abs(v) < 1e9 ? (JToken)(long)v : (JToken)v;
            }
            return o;
        }

        public JObject ToJson(EffectDescriptor d)
        {
            var o = new JObject { ["name"] = Name, ["params"] = ParamsJson(d) };
            if (Envelope != null) o["envelope"] = (JObject)Envelope.DeepClone();
            return o;
        }

        private static readonly string[] EnvelopeKeys = { "attackMs", "holdMs", "decayMs", "curve", "attackCurve", "holdEndLevel", "holdCurve", "holdPulse" };

        // ---- ayrıştırma (EffectDescriptor çağırır) ----

        internal static List<EffectStyle> Parse(JToken token, List<EffectParam> pars, EnvelopeSpec baseEnvelope, List<string> errors)
        {
            var list = new List<EffectStyle>();
            if (token == null || token.Type == JTokenType.Null) return list;
            var arr = token as JArray;
            if (arr == null)
            {
                errors.Add("Üst bilgi: 'styles' bir liste olmalı. Örnek: \"styles\": [ { \"name\": \"Güçlü\", \"params\": { \"amplitude\": 30 } } ] (docs\\EFEKT_YAZMA.md §13).");
                return list;
            }
            if (arr.Count > MaxPerEffect)
                errors.Add("Üst bilgi: 'styles' en çok " + MaxPerEffect + " stil içerebilir (kart şeridi sığsın diye), " + arr.Count + " verilmiş. İdeal: 3–6 stil.");

            for (int i = 0; i < arr.Count; i++)
            {
                string at = "Üst bilgi: styles[" + i + "]";
                var o = arr[i] as JObject;
                if (o == null) { errors.Add(at + " bir nesne olmalı: { \"name\": \"...\", \"params\": { ... } }"); continue; }

                JToken nt = o["name"];
                string name = nt != null && nt.Type == JTokenType.String ? nt.Value<string>() : null;
                if (string.IsNullOrWhiteSpace(name)) { errors.Add(at + ": 'name' eksik (boş olmayan bir metin, ör. \"Altın yağmur\")."); continue; }
                at = "Üst bilgi: styles[" + i + "] (\"" + name + "\")";
                if (list.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    errors.Add(at + ": aynı ad iki kez kullanılmış; stil adları eşsiz olmalı.");
                    continue;
                }

                int before = errors.Count;
                var style = new EffectStyle { Name = name };
                var po = o["params"] as JObject;
                if (o["params"] != null && po == null) errors.Add(at + ": 'params' bir nesne olmalı: { \"parametreAdı\": değer }.");
                if (po != null)
                    foreach (JProperty prop in po.Properties())
                        ReadParam(prop, pars, style, at, errors);
                if ((po == null || !po.HasValues) && o["envelope"] == null)
                    errors.Add(at + ": ne 'params' ne 'envelope' var; stil hiçbir şeyi değiştirmiyor.");

                if (o["envelope"] != null)
                {
                    var eo = o["envelope"] as JObject;
                    if (eo == null) errors.Add(at + ": 'envelope' bir nesne olmalı (kısmi olabilir: { \"decayMs\": 900 }).");
                    else style.Envelope = CheckEnvelope(eo, baseEnvelope, at, errors);
                }
                if (errors.Count == before) list.Add(style);
            }
            return list;
        }

        private static void ReadParam(JProperty prop, List<EffectParam> pars, EffectStyle style, string at, List<string> errors)
        {
            EffectParam p = pars.FirstOrDefault(q => q.Name == prop.Name);
            if (p == null)
            {
                string guess = TextHelp.Closest(prop.Name, pars.Select(q => q.Name));
                errors.Add(at + ": tanımsız parametre '" + prop.Name + "'" + (guess != null ? " — bunu mu demek istediniz: '" + guess + "'?" : ".") +
                           " Efektin parametreleri: " + string.Join(", ", pars.Select(q => q.Name)) + ".");
                return;
            }
            JToken v = prop.Value;
            if (p.Type == "color")
            {
                string s = v.Type == JTokenType.String ? v.Value<string>() : null;
                if (s == null || !TextHelp.HexColor.IsMatch(s)) errors.Add(at + ": '" + p.Name + "' bir renk olmalı, biçim \"#RRGGBB\" (ör. \"#FFD27A\"); verilen " + v.ToString(Newtonsoft.Json.Formatting.None) + ".");
                else style.Colors[p.Name] = s.ToUpperInvariant();
                return;
            }
            double x;
            if (p.Choices != null && v.Type == JTokenType.String)
            {
                int idx = Array.FindIndex(p.Choices, c => string.Equals(c, v.Value<string>(), StringComparison.OrdinalIgnoreCase));
                if (idx < 0)
                {
                    errors.Add(at + ": '" + p.Name + "' için '" + v.Value<string>() + "' bir seçenek değil. Seçenekler: " + string.Join(" | ", p.Choices) + ".");
                    return;
                }
                x = idx;
            }
            else if (v.Type == JTokenType.Integer || v.Type == JTokenType.Float) x = v.Value<double>();
            else { errors.Add(at + ": '" + p.Name + "' bir sayı olmalı (" + Fmt(p.Min) + ".." + Fmt(p.Max) + "); verilen " + v.ToString(Newtonsoft.Json.Formatting.None) + "."); return; }

            if (double.IsNaN(x) || double.IsInfinity(x) || x < p.Min || x > p.Max)
            {
                errors.Add(at + ": '" + p.Name + "' = " + Fmt(x) + " aralık dışında; geçerli aralık " + Fmt(p.Min) + ".." + Fmt(p.Max) + ".");
                return;
            }
            if (p.IsDiscrete && x != Math.Floor(x))
            {
                errors.Add(at + ": '" + p.Name + "' = " + Fmt(x) + " tamsayı olmalı" + (p.Choices != null ? " (seçenek sırası 0.." + (p.Choices.Length - 1) + ")" : "") + ".");
                return;
            }
            style.Floats[p.Name] = x;
        }

        /// <summary>Kısmi zarfı efektin kendi zarfının üstüne uygulayıp denetler (aralıklar, eğri adları, toplam süre).</summary>
        private static JObject CheckEnvelope(JObject eo, EnvelopeSpec baseEnv, string at, List<string> errors)
        {
            int before = errors.Count;
            foreach (JProperty prop in eo.Properties())
                if (!EnvelopeKeys.Contains(prop.Name))
                {
                    string guess = TextHelp.Closest(prop.Name, EnvelopeKeys);
                    errors.Add(at + ": bilinmeyen zarf alanı '" + prop.Name + "'" + (guess != null ? " — bunu mu demek istediniz: '" + guess + "'?" : ".") + " Geçerli: " + string.Join(", ", EnvelopeKeys) + ".");
                }
            EnvelopeSpec env = baseEnv.Clone();
            foreach (string key in new[] { "attackMs", "holdMs", "decayMs" })
            {
                JToken t = eo[key];
                if (t == null) continue;
                if (t.Type != JTokenType.Integer || t.Value<long>() < 0 || t.Value<long>() > 600000)
                { errors.Add(at + ": envelope." + key + " 0..600000 arası tamsayı milisaniye olmalı; verilen " + t.ToString(Newtonsoft.Json.Formatting.None) + "."); continue; }
                int ms = t.Value<int>();
                if (key == "attackMs") env.AttackMs = ms; else if (key == "holdMs") env.HoldMs = ms; else env.DecayMs = ms;
            }
            JToken c = eo["curve"];
            if (c != null)
            {
                string cerr = c.Type == JTokenType.String ? EnvelopeSpec.CheckCurve(c.Value<string>()) : "metin olmalı";
                if (cerr != null) errors.Add(at + ": envelope.curve: " + cerr);
            }
            EnvelopeSpec.ReadExtras(eo, env, at + ": envelope.", errors);
            if (errors.Count == before && (env.TotalMs < 1 || env.TotalMs > 60000))
                errors.Add(at + ": zarf süresi (attack+hold+decay) 1..60000 ms olmalı, çıkan " + env.TotalMs + ".");
            return errors.Count == before ? (JObject)eo.DeepClone() : null;
        }

        private static string Fmt(double v) { return v.ToString("0.###############", CultureInfo.InvariantCulture); }
    }
}
