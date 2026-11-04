using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Effects
{
    public sealed class PresetParseResult
    {
        public bool Success { get { return Values != null && Errors.Count == 0; } }
        public PresetValues Values { get; internal set; }
        public List<string> Errors { get; } = new List<string>();
    }

    /// <summary>
    /// Bir efektin ayarlanmış değerleri (preset): parametre değerleri + zarf.
    /// JSON: { "schemaVersion": 1, "params": { "amplitude": 20, "color": "#FFE0A0" },
    ///         "envelope": { "attackMs": 40, "holdMs": 0, "decayMs": 500, "curve": "exp",
    ///                       "attackCurve": "outQuad", "holdPulse": { "hz": 6, "depth": 0.4, "shape": "sine" } } }
    /// attackCurve ve holdPulse isteğe bağlıdır (yoksa outQuad / düz tutma).
    /// </summary>
    public sealed class PresetValues
    {
        public const int SupportedSchemaVersion = 1;

        public Dictionary<string, float> Floats { get; } = new Dictionary<string, float>();
        public Dictionary<string, string> Colors { get; } = new Dictionary<string, string>();
        public EnvelopeSpec Envelope { get; set; }
        /// <summary>Hata olmayan ama dikkat edilmesi gerekenler (bilinmeyen ad önerisi, sıkıştırılan değer…).</summary>
        public List<string> Warnings { get; } = new List<string>();

        /// <summary>Efektin kendi varsayılanları: her parametre default'unda, zarf üst bilgideki gibi.</summary>
        public static PresetValues FromDefaults(EffectDescriptor d)
        {
            var v = new PresetValues { Envelope = d.Meta.Envelope.Clone() };
            foreach (var p in d.Params)
            {
                if (p.Type == "color") v.Colors[p.Name] = p.DefaultColor;
                else v.Floats[p.Name] = (float)p.Default;
            }
            return v;
        }

        /// <summary>JSON'u ayrıştırır; geçersizse <see cref="EffectFormatException"/> fırlatır. İstisnasız sürüm: <see cref="TryParse"/>.</summary>
        public static PresetValues Parse(string json, EffectDescriptor d)
        {
            var r = TryParse(json, d);
            if (!r.Success) throw new EffectFormatException(r.Errors);
            return r.Values;
        }

        public static PresetParseResult TryParse(string json, EffectDescriptor d)
        {
            var result = new PresetParseResult();
            var errors = result.Errors;

            JObject o;
            if (string.IsNullOrWhiteSpace(json)) o = new JObject();
            else
            {
                try
                {
                    using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
                    {
                        JToken root = JToken.ReadFrom(reader);
                        o = root as JObject;
                        if (o == null) { errors.Add("Preset JSON'u bir nesne olmalı: { \"params\": { ... }, \"envelope\": { ... } }"); return result; }
                    }
                }
                catch (JsonReaderException ex)
                {
                    errors.Add("Preset JSON'u geçersiz (satır " + ex.LineNumber + "): " + ex.Message);
                    return result;
                }
            }

            var v = FromDefaults(d);
            v.Envelope = d.Meta.Envelope.Clone();

            // schemaVersion: yoksa 1
            JToken sv = o["schemaVersion"];
            if (sv != null)
            {
                if (sv.Type != JTokenType.Integer) errors.Add("Preset: 'schemaVersion' tamsayı olmalı.");
                else if (sv.Value<int>() > SupportedSchemaVersion)
                    errors.Add("Preset: schemaVersion " + sv.Value<int>() + " desteklenmeyen sürüm (bu uygulama en çok " + SupportedSchemaVersion + " okur).");
            }

            foreach (var prop in o.Properties())
            {
                if (prop.Name != "schemaVersion" && prop.Name != "params" && prop.Name != "envelope")
                    v.Warnings.Add("bilinmeyen üst düzey alan '" + prop.Name + "' yok sayıldı (geçerli: schemaVersion, params, envelope).");
            }

            ReadParams(o["params"], d, v, errors);
            ReadEnvelope(o["envelope"], v, errors);

            result.Values = v;
            return result;
        }

        private static void ReadParams(JToken token, EffectDescriptor d, PresetValues v, List<string> errors)
        {
            if (token == null || token.Type == JTokenType.Null) return;
            var po = token as JObject;
            if (po == null) { errors.Add("Preset: 'params' bir nesne olmalı: { \"ad\": değer, ... }"); return; }

            var names = d.Params.Select(p => p.Name).ToList();
            foreach (var prop in po.Properties())
            {
                var p = d.Params.FirstOrDefault(x => x.Name == prop.Name);
                if (p == null)
                {
                    string guess = TextHelp.Closest(prop.Name, names);
                    v.Warnings.Add("bilinmeyen parametre '" + prop.Name + "'" +
                        (guess != null
                            ? " — bunu mu demek istediniz: '" + guess + "'?"
                            : (names.Count > 0 ? " — bu efektin parametreleri: " + string.Join(", ", names) : " — bu efektin parametresi yok")));
                    continue;
                }

                JToken val = prop.Value;
                if (val.Type == JTokenType.Object || val.Type == JTokenType.Array)
                {
                    errors.Add("Parametre '" + p.Name + "': animasyonlu değer henüz desteklenmiyor; düz bir " +
                               (p.Type == "color" ? "\"#RRGGBB\" rengi" : "sayı") + " verin.");
                    continue;
                }

                if (p.Type == "color")
                {
                    string s = val.Type == JTokenType.String ? val.Value<string>() : null;
                    if (s != null && TextHelp.HexColor.IsMatch(s)) v.Colors[p.Name] = s.ToUpperInvariant();
                    else
                    {
                        v.Colors[p.Name] = p.DefaultColor;
                        v.Warnings.Add("'" + p.Name + "' geçerli bir renk değil (" + val.ToString(Formatting.None) + "); varsayılan " + p.DefaultColor + " kullanıldı. Biçim: \"#RRGGBB\".");
                    }
                }
                else
                {
                    if (val.Type != JTokenType.Integer && val.Type != JTokenType.Float)
                    {
                        errors.Add("Parametre '" + p.Name + "': sayı bekleniyor (" + TextHelp.Num(p.Min) + ".." + TextHelp.Num(p.Max) + "), bulunan: " + val.ToString(Formatting.None) + ".");
                        continue;
                    }
                    double x = val.Value<double>();
                    if (double.IsNaN(x) || double.IsInfinity(x))
                    {
                        errors.Add("Parametre '" + p.Name + "': sayı sonlu olmalı.");
                        continue;
                    }
                    double clamped = Math.Max(p.Min, Math.Min(p.Max, x));
                    if (clamped != x)
                        v.Warnings.Add("'" + p.Name + "' = " + TextHelp.Num(x) + " aralık dışında (" + TextHelp.Num(p.Min) + ".." + TextHelp.Num(p.Max) + "); " + TextHelp.Num(clamped) + " olarak sıkıştırıldı.");
                    v.Floats[p.Name] = (float)clamped;
                }
            }
        }

        private static void ReadEnvelope(JToken token, PresetValues v, List<string> errors)
        {
            if (token == null || token.Type == JTokenType.Null) return;
            var eo = token as JObject;
            if (eo == null) { errors.Add("Preset: 'envelope' bir nesne olmalı: { \"attackMs\": .., \"holdMs\": .., \"decayMs\": .., \"curve\": .. }"); return; }

            var env = v.Envelope;
            foreach (var prop in eo.Properties())
            {
                switch (prop.Name)
                {
                    case "attackMs": env.AttackMs = ReadMs(prop, errors, env.AttackMs); break;
                    case "holdMs": env.HoldMs = ReadMs(prop, errors, env.HoldMs); break;
                    case "decayMs": env.DecayMs = ReadMs(prop, errors, env.DecayMs); break;
                    case "curve":
                        if (prop.Value.Type != JTokenType.String) errors.Add("Preset: envelope.curve metin olmalı (sönüm eğrisi: exp, linear, smooth, bounce, inQuad … ya da cubic-bezier(...)).");
                        else
                        {
                            string cerr = EnvelopeSpec.CheckCurve(prop.Value.Value<string>());
                            if (cerr != null) errors.Add("Preset: envelope.curve: " + cerr);
                            else env.Curve = prop.Value.Value<string>();
                        }
                        break;
                    case "attackCurve":
                    case "holdPulse":
                    case "holdEndLevel":
                    case "holdCurve":
                        break;   // aşağıda EnvelopeSpec.ReadExtras okur
                    default:
                        string guess = TextHelp.Closest(prop.Name, new[] { "attackMs", "holdMs", "decayMs", "curve", "attackCurve", "holdPulse", "holdEndLevel", "holdCurve" });
                        v.Warnings.Add("bilinmeyen zarf alanı '" + prop.Name + "'" + (guess != null ? " — bunu mu demek istediniz: '" + guess + "'?" : "") + " yok sayıldı.");
                        break;
                }
            }
            EnvelopeSpec.ReadExtras(eo, env, "Preset: envelope.", errors);
        }

        private static int ReadMs(JProperty prop, List<string> errors, int fallback)
        {
            if (prop.Value.Type != JTokenType.Integer)
            {
                errors.Add("Preset: envelope." + prop.Name + " tamsayı milisaniye olmalı (ör. 300), bulunan: " + prop.Value.ToString(Formatting.None) + ".");
                return fallback;
            }
            long v = prop.Value.Value<long>();
            if (v < 0 || v > 600000)
            {
                errors.Add("Preset: envelope." + prop.Name + " = " + v + " geçersiz; 0..600000 ms aralığında olmalı.");
                return fallback;
            }
            return (int)v;
        }

        public string ToJson()
        {
            var po = new JObject();
            foreach (var kv in Floats) po[kv.Key] = kv.Value;
            foreach (var kv in Colors) po[kv.Key] = kv.Value;
            var eo = new JObject
            {
                ["attackMs"] = Envelope.AttackMs,
                ["holdMs"] = Envelope.HoldMs,
                ["decayMs"] = Envelope.DecayMs,
                ["curve"] = Envelope.Curve
            };
            Envelope.WriteExtras(eo);   // attackCurve / holdPulse yalnız varsayılandan farklıysa
            var o = new JObject
            {
                ["schemaVersion"] = SupportedSchemaVersion,
                ["params"] = po,
                ["envelope"] = eo
            };
            return o.ToString(Formatting.Indented);
        }
    }
}
