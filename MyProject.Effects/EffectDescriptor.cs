using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Effects
{
    public sealed class DescriptorResult
    {
        public bool Success { get { return Descriptor != null && Errors.Count == 0; } }
        public EffectDescriptor Descriptor { get; internal set; }
        public List<string> Errors { get; } = new List<string>();
    }

    /// <summary>
    /// Bir .sksl efekt dosyasının "anlamı": üst bilgi (meta) + kullanıcı parametreleri + dosyanın tamamı.
    /// Biçimin tek tanımı docs\EFEKT_YAZMA.md'dir.
    /// </summary>
    public sealed class EffectDescriptor
    {
        public const int SupportedSchemaVersion = 1;

        public EffectMeta Meta { get; set; }
        /// <summary>Dosyanın tamamı (üst bilgi dahil) — derlenen metin budur, hata satırları dosya satırlarıdır.</summary>
        public string Sksl { get; set; }
        public List<EffectParam> Params { get; set; } = new List<EffectParam>();

        private static readonly Regex HeaderRegex = new Regex(@"\A\s*/\*\s*(\{.*?\})\s*\*/", RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex UniformRegex = new Regex(@"^\s*uniform\s+(\w+)\s+(\w+)\s*;\s*(//(.*))?$", RegexOptions.Compiled);
        private static readonly Regex CodeRegex = new Regex(@"^[a-z][a-z0-9_]*$", RegexOptions.Compiled);
        // @etiket + isteğe bağlı değer: "tırnaklı metin" ya da boşluksuz sözcük (sonraki @etiketi değer saymaz)
        private static readonly Regex TagRegex = new Regex("@(\\w+)(?:\\s+(\"(?:[^\"\\\\]|\\\\.)*\"|[^\\s@\"]+))?", RegexOptions.Compiled);

        private static readonly string[] KnownTags = { "label", "min", "max", "default", "desc", "unit", "color" };
        // normal: efekt kareyi değiştirir; add/screen/multiply: efektin çıktısı (siyah zeminde ışık/renk) kareye bindirilir (EffectChain.ApplyOne)
        private static readonly string[] KnownBlends = { "normal", "add", "screen", "multiply" };

        /// <summary>
        /// Efekt dosyasını ayrıştırır. İstisna fırlatmaz; bulunan TÜM hataları satır numarasıyla toplar.
        /// </summary>
        public static DescriptorResult Parse(string sksl)
        {
            var result = new DescriptorResult();
            if (sksl == null) { result.Errors.Add("Efekt metni boş (null)."); return result; }
            sksl = sksl.TrimStart('﻿');

            var m = HeaderRegex.Match(sksl);
            if (!m.Success)
            {
                result.Errors.Add("Efekt dosyası /*{ ... }*/ üst bilgisiyle başlamalı. Örnek: /*{ \"schemaVersion\": 1, \"code\": \"benim_efektim\", \"name\": \"Adı\", ... }*/ (docs\\EFEKT_YAZMA.md §3).");
                return result;
            }

            var meta = ParseHeader(m.Groups[1].Value, LineOf(sksl, m.Groups[1].Index), result.Errors);
            var parameters = ParseParams(sksl, m.Index + m.Length, result.Errors);

            if (result.Errors.Count == 0)
            {
                result.Descriptor = new EffectDescriptor { Meta = meta, Sksl = sksl, Params = parameters };
            }
            return result;
        }

        /// <summary>Metindeki bir konumun 1 tabanlı satır numarası.</summary>
        private static int LineOf(string text, int index)
        {
            int line = 1;
            for (int i = 0; i < index && i < text.Length; i++) if (text[i] == '\n') line++;
            return line;
        }

        // ---------- Üst bilgi ----------

        private static EffectMeta ParseHeader(string json, int jsonStartLine, List<string> errors)
        {
            JObject o;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
                {
                    o = JObject.Load(reader);
                }
            }
            catch (JsonReaderException ex)
            {
                errors.Add("Satır " + (jsonStartLine + Math.Max(ex.LineNumber, 1) - 1) + ": üst bilgideki JSON geçersiz: " + ex.Message);
                return null;
            }

            var meta = new EffectMeta();
            int before = errors.Count;

            // schemaVersion: yoksa 1; desteklenenden büyükse reddet
            JToken sv = o["schemaVersion"];
            if (sv != null)
            {
                if (sv.Type != JTokenType.Integer) errors.Add("Üst bilgi: 'schemaVersion' tamsayı olmalı (şimdilik " + SupportedSchemaVersion + ").");
                else
                {
                    meta.SchemaVersion = sv.Value<int>();
                    if (meta.SchemaVersion > SupportedSchemaVersion)
                        errors.Add("Üst bilgi: schemaVersion " + meta.SchemaVersion + " desteklenmeyen sürüm (bu uygulama en çok " + SupportedSchemaVersion + " okur). Uygulamayı güncelleyin ya da dosyayı sürüm " + SupportedSchemaVersion + " biçimine çevirin.");
                    else if (meta.SchemaVersion < 1)
                        errors.Add("Üst bilgi: schemaVersion en az 1 olmalı.");
                }
            }

            meta.Code = RequiredString(o, "code", errors);
            if (meta.Code != null && !CodeRegex.IsMatch(meta.Code))
                errors.Add("Üst bilgi: 'code' (\"" + meta.Code + "\") geçersiz. Küçük harfle başlamalı; yalnız a-z, 0-9 ve _ içermeli (ör. \"shake\", \"film_grain\").");
            meta.Name = RequiredString(o, "name", errors);
            meta.Category = RequiredString(o, "category", errors);
            meta.Description = RequiredString(o, "description", errors);

            meta.Blend = RequiredString(o, "blend", errors);
            if (meta.Blend != null && !KnownBlends.Contains(meta.Blend))
                errors.Add("Üst bilgi: 'blend' değeri \"" + meta.Blend + "\" desteklenmiyor. Geçerli değerler: " + string.Join(", ", KnownBlends) +
                           " (normal = efekt kareyi değiştirir; add/screen = siyah zeminde ışık ekler; multiply = karartır/renk filtresi).");

            meta.Source = OptionalString(o, "source", errors);
            meta.License = OptionalString(o, "license", errors);
            meta.Envelope = ParseEnvelopeHeader(o["envelope"], errors);

            return errors.Count == before ? meta : null;
        }

        private static string RequiredString(JObject o, string key, List<string> errors)
        {
            JToken t = o[key];
            if (t == null || t.Type == JTokenType.Null)
            {
                errors.Add("Üst bilgi: '" + key + "' alanı eksik (zorunlu, docs\\EFEKT_YAZMA.md §3).");
                return null;
            }
            if (t.Type != JTokenType.String || string.IsNullOrWhiteSpace(t.Value<string>()))
            {
                errors.Add("Üst bilgi: '" + key + "' boş olmayan bir metin olmalı.");
                return null;
            }
            return t.Value<string>();
        }

        private static string OptionalString(JObject o, string key, List<string> errors)
        {
            JToken t = o[key];
            if (t == null || t.Type == JTokenType.Null) return null;
            if (t.Type != JTokenType.String) { errors.Add("Üst bilgi: '" + key + "' metin olmalı."); return null; }
            return t.Value<string>();
        }

        private static EnvelopeSpec ParseEnvelopeHeader(JToken t, List<string> errors)
        {
            if (t == null || t.Type == JTokenType.Null)
            {
                errors.Add("Üst bilgi: 'envelope' alanı eksik. Örnek: \"envelope\": { \"attackMs\": 40, \"holdMs\": 0, \"decayMs\": 300, \"curve\": \"exp\" }");
                return null;
            }
            var eo = t as JObject;
            if (eo == null) { errors.Add("Üst bilgi: 'envelope' bir nesne olmalı: { \"attackMs\": ..., \"holdMs\": ..., \"decayMs\": ..., \"curve\": ... }"); return null; }

            var env = new EnvelopeSpec();
            int before = errors.Count;
            env.AttackMs = ReadMs(eo, "attackMs", true, errors);
            env.HoldMs = ReadMs(eo, "holdMs", false, errors);
            env.DecayMs = ReadMs(eo, "decayMs", true, errors);
            JToken c = eo["curve"];
            if (c != null)
            {
                if (c.Type != JTokenType.String) errors.Add("Üst bilgi: envelope.curve metin olmalı (sönüm eğrisi: exp, linear, smooth, bounce, inQuad … ya da cubic-bezier(...)).");
                else
                {
                    string cerr = EnvelopeSpec.CheckCurve(c.Value<string>());
                    if (cerr != null) errors.Add("Üst bilgi: envelope.curve: " + cerr);
                    else env.Curve = c.Value<string>();
                }
            }
            EnvelopeSpec.ReadExtras(eo, env, "Üst bilgi: envelope.", errors);
            return errors.Count == before ? env : null;
        }

        private static int ReadMs(JObject eo, string key, bool required, List<string> errors)
        {
            JToken t = eo[key];
            if (t == null)
            {
                if (required) errors.Add("Üst bilgi: envelope." + key + " eksik (tamsayı milisaniye).");
                return 0;
            }
            if (t.Type != JTokenType.Integer)
            {
                errors.Add("Üst bilgi: envelope." + key + " tamsayı milisaniye olmalı (ondalık değil), örn. 300.");
                return 0;
            }
            long v = t.Value<long>();
            if (v < 0 || v > 600000)
            {
                errors.Add("Üst bilgi: envelope." + key + " = " + v + " geçersiz; 0..600000 ms aralığında olmalı.");
                return 0;
            }
            return (int)v;
        }

        // ---------- Parametreler ----------

        private static List<EffectParam> ParseParams(string sksl, int startIndex, List<string> errors)
        {
            var list = new List<EffectParam>();
            string[] lines = sksl.Replace("\r\n", "\n").Split('\n');
            int firstLine = LineOf(sksl, startIndex); // üst bilginin bittiği satır; parametreler ondan sonra aranır

            for (int i = firstLine - 1; i < lines.Length; i++)
            {
                var um = UniformRegex.Match(lines[i]);
                if (!um.Success) continue;
                string type = um.Groups[1].Value;
                string name = um.Groups[2].Value;
                int lineNo = i + 1;

                // Standart uniform'lar (u + BüyükHarf...) ve shader tipleri kullanıcı parametresi değildir
                if (type == "shader") continue;
                if (name.Length >= 2 && name[0] == 'u' && char.IsUpper(name[1])) continue;

                string comment = um.Groups[4].Success ? um.Groups[4].Value : "";
                var p = ParseOneParam(type, name, comment, lineNo, errors);
                if (p == null) continue;
                if (list.Any(x => x.Name == p.Name)) { errors.Add("Satır " + lineNo + ": '" + p.Name + "' parametresi iki kez tanımlanmış."); continue; }
                list.Add(p);
            }
            return list;
        }

        private static EffectParam ParseOneParam(string type, string name, string comment, int lineNo, List<string> errors)
        {
            string prefix = "Satır " + lineNo + ": ";
            int before = errors.Count;

            // Etiketleri topla
            var tags = new Dictionary<string, string>();
            foreach (Match tm in TagRegex.Matches(comment))
            {
                string tag = tm.Groups[1].Value;
                string value = tm.Groups[2].Success ? tm.Groups[2].Value : null;
                if (!KnownTags.Contains(tag))
                {
                    string guess = TextHelp.Closest(tag, KnownTags);
                    errors.Add(prefix + "'" + name + "' parametresinde bilinmeyen işaret '@" + tag + "'" +
                               (guess != null ? " — bunu mu demek istediniz: '@" + guess + "'?" : ".") +
                               " Geçerli işaretler: " + string.Join(", ", KnownTags.Select(k => "@" + k)) + ".");
                    continue;
                }
                if (value != null && value.StartsWith("\""))
                    value = value.Substring(1, value.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
                tags[tag] = value;
            }

            bool isColor = tags.ContainsKey("color");
            bool floatType = type == "float";
            bool vec3Type = type == "half3" || type == "float3";

            if (!floatType && !vec3Type)
            {
                errors.Add(prefix + "'" + name + "' parametresinin tipi (" + type + ") henüz desteklenmiyor. Desteklenen: float, half3/float3 + @color");
                return null;
            }
            if (vec3Type && !isColor)
            {
                errors.Add(prefix + "'" + name + "' parametresi " + type + " tipinde; renk seçici için satır sonuna @color ekleyin (ör. // @color @label \"Renk\" @default #FFFFFF).");
                return null;
            }
            if (floatType && isColor)
            {
                errors.Add(prefix + "'" + name + "' parametresi float ama @color işaretli; renk için half3 ya da float3 kullanın.");
                return null;
            }

            var p = new EffectParam { Name = name, Label = name, Description = "" };
            string v;
            if (tags.TryGetValue("label", out v)) { if (string.IsNullOrWhiteSpace(v)) errors.Add(prefix + "'" + name + "' için @label bir metin bekler: @label \"Genlik\""); else p.Label = v; }
            if (tags.TryGetValue("desc", out v)) { if (v == null) errors.Add(prefix + "'" + name + "' için @desc bir metin bekler: @desc \"Ne işe yarar\""); else p.Description = v; }

            if (tags.TryGetValue("unit", out v))
            {
                if (v != "px") errors.Add(prefix + "'" + name + "' için @unit değeri '" + v + "' geçersiz. Geçerli: px");
                else if (isColor) errors.Add(prefix + "'" + name + "' renk parametresinde @unit kullanılamaz.");
                else p.Unit = "px";
            }

            if (isColor)
            {
                p.Type = "color";
                p.DefaultColor = "#FFFFFF";
                string dc;
                if (tags.TryGetValue("default", out dc))
                {
                    if (dc == null || !TextHelp.HexColor.IsMatch(dc))
                        errors.Add(prefix + "'" + name + "' için @default \"" + dc + "\" geçerli bir renk değil. Biçim: #RRGGBB (ör. #FFF2C0).");
                    else p.DefaultColor = dc.ToUpperInvariant();
                }
                foreach (string bad in new[] { "min", "max" })
                    if (tags.ContainsKey(bad)) errors.Add(prefix + "'" + name + "' renk parametresinde @" + bad + " anlamsız; kaldırın.");
            }
            else
            {
                p.Type = "float";
                p.Min = 0; p.Max = 1;
                double d;
                if (tags.ContainsKey("min") && ReadNumber(tags["min"], "min", name, prefix, errors, out d)) p.Min = d;
                if (tags.ContainsKey("max") && ReadNumber(tags["max"], "max", name, prefix, errors, out d)) p.Max = d;
                if (p.Min > p.Max)
                    errors.Add(prefix + "'" + name + "' için @min (" + TextHelp.Num(p.Min) + ") @max'tan (" + TextHelp.Num(p.Max) + ") büyük olamaz.");
                p.Default = p.Min;
                if (tags.ContainsKey("default") && ReadNumber(tags["default"], "default", name, prefix, errors, out d))
                {
                    p.Default = d;
                    if (d < p.Min || d > p.Max)
                        errors.Add(prefix + "'" + name + "' için @default (" + TextHelp.Num(d) + ") @min..@max aralığının (" + TextHelp.Num(p.Min) + ".." + TextHelp.Num(p.Max) + ") dışında.");
                }
            }
            return errors.Count == before ? p : null;
        }

        private static bool ReadNumber(string text, string tag, string name, string prefix, List<string> errors, out double value)
        {
            if (text == null ||
                !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                double.IsNaN(value) || double.IsInfinity(value))
            {
                string hint = text != null && text.Contains(",") ? " Ondalık ayırıcı virgül değil NOKTA olmalı (ör. " + text.Replace(',', '.') + ")." : "";
                errors.Add(prefix + "'" + name + "' için @" + tag + " değeri '" + text + "' geçerli bir sayı değil." + hint);
                value = 0;
                return false;
            }
            return true;
        }

        // ---------- Dışa döküm ----------

        /// <summary>
        /// Meta + parametreleri JSON olarak döker (veritabanında DescriptorJson önbelleği; yapay zekâ için katalog dökümü).
        /// Shader kodunu içermez.
        /// </summary>
        public string ToJson()
        {
            var env = Meta.Envelope;
            var envObj = new JObject
            {
                ["attackMs"] = env.AttackMs,
                ["holdMs"] = env.HoldMs,
                ["decayMs"] = env.DecayMs,
                ["curve"] = env.Curve
            };
            env.WriteExtras(envObj);
            var o = new JObject
            {
                ["schemaVersion"] = Meta.SchemaVersion,
                ["code"] = Meta.Code,
                ["name"] = Meta.Name,
                ["category"] = Meta.Category,
                ["description"] = Meta.Description,
                ["blend"] = Meta.Blend,
                ["envelope"] = envObj
            };
            if (Meta.Source != null) o["source"] = Meta.Source;
            if (Meta.License != null) o["license"] = Meta.License;

            var arr = new JArray();
            foreach (var p in Params)
            {
                var po = new JObject { ["name"] = p.Name, ["label"] = p.Label, ["type"] = p.Type };
                if (p.Type == "color") po["default"] = p.DefaultColor;
                else
                {
                    po["min"] = p.Min;
                    po["max"] = p.Max;
                    po["default"] = p.Default;
                    if (p.Unit != null) po["unit"] = p.Unit;
                }
                po["description"] = p.Description;
                arr.Add(po);
            }
            o["params"] = arr;
            return o.ToString(Formatting.Indented);
        }
    }
}
