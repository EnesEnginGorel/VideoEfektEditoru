using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>JSON Schema alt kümesi kurucu: komut şemalarını kısa yazmak için.</summary>
    internal static class S
    {
        public static JObject Obj(JObject properties, string[] required, string description)
        {
            var o = new JObject { ["type"] = "object", ["properties"] = properties };
            if (required != null && required.Length > 0) o["required"] = new JArray(required);
            o["additionalProperties"] = false;
            if (description != null) o["description"] = description;
            return o;
        }

        /// <summary>Serbest nesne: iç yapısı komutun anlamsal doğrulamasında denetlenir (ör. params efektten bağımlı).</summary>
        public static JObject FreeObj(string description)
        {
            return new JObject { ["type"] = "object", ["description"] = description };
        }

        public static JObject Str(string description) { return new JObject { ["type"] = "string", ["description"] = description }; }

        public static JObject Enum(string description, params string[] values)
        {
            return new JObject { ["type"] = "string", ["enum"] = new JArray(values), ["description"] = description };
        }

        public static JObject Any(string description) { return new JObject { ["description"] = description }; }

        public static JObject Int(string description, long? min = null, long? max = null)
        {
            var o = new JObject { ["type"] = "integer" };
            if (min.HasValue) o["minimum"] = min.Value;
            if (max.HasValue) o["maximum"] = max.Value;
            o["description"] = description;
            return o;
        }

        public static JObject Num(string description, double? min = null, double? max = null)
        {
            var o = new JObject { ["type"] = "number" };
            if (min.HasValue) o["minimum"] = min.Value;
            if (max.HasValue) o["maximum"] = max.Value;
            o["description"] = description;
            return o;
        }

        public static JObject Arr(JObject items, string description, int minItems = 0)
        {
            var o = new JObject { ["type"] = "array", ["items"] = items };
            if (minItems > 0) o["minItems"] = minItems;
            o["description"] = description;
            return o;
        }
    }

    /// <summary>
    /// Argümanları komutun ArgsSchema'sına göre doğrular (tür, zorunlu, bilinmeyen argüman, aralık, enum).
    /// Her komutta tekrar yazılmaz; hata kodları ve Türkçe mesajlar burada üretilir.
    /// </summary>
    internal static class ArgsValidator
    {
        public static void Validate(JToken value, JObject schema, string path, List<EngineError> errors)
        {
            string type = (string)schema["type"];
            string description = (string)schema["description"];

            if (type != null && !TypeMatches(value, type))
            {
                errors.Add(new EngineError(ErrorCodes.BadType,
                    "'" + Leaf(path) + "' " + TypeName(type) + " olmalı, verilen " + Show(value) + " (" + ActualTypeName(value) + ").",
                    "beklenen tür: " + TypeName(type) + (description != null ? ". Açıklama: " + description : ""), path));
                return;
            }

            switch (type)
            {
                case "integer":
                case "number":
                    CheckRange(value, schema, path, errors);
                    break;
                case "string":
                    CheckEnum((string)value, schema, path, errors);
                    break;
                case "object":
                    CheckObject((JObject)value, schema, path, errors);
                    break;
                case "array":
                    CheckArray((JArray)value, schema, path, errors);
                    break;
            }
        }

        private static void CheckRange(JToken value, JObject schema, string path, List<EngineError> errors)
        {
            double v = Suggest.ToDouble(value);
            JToken min = schema["minimum"], max = schema["maximum"];
            bool low = min != null && v < (double)min;
            bool high = max != null && v > (double)max;
            if (!low && !high) return;

            string message, range;
            if (min != null && max != null)
            {
                range = Suggest.Num((double)min) + ".." + Suggest.Num((double)max);
                message = "'" + Leaf(path) + "' " + range + " aralığında olmalı, verilen " + Suggest.Num(v) + ".";
            }
            else if (min != null)
            {
                range = "en az " + Suggest.Num((double)min);
                message = "'" + Leaf(path) + "' en az " + Suggest.Num((double)min) + " olmalı, verilen " + Suggest.Num(v) + ".";
            }
            else
            {
                range = "en çok " + Suggest.Num((double)max);
                message = "'" + Leaf(path) + "' en çok " + Suggest.Num((double)max) + " olmalı, verilen " + Suggest.Num(v) + ".";
            }
            errors.Add(new EngineError(ErrorCodes.OutOfRange, message, "geçerli aralık " + range, path));
        }

        private static void CheckEnum(string value, JObject schema, string path, List<EngineError> errors)
        {
            var allowed = schema["enum"] as JArray;
            if (allowed == null) return;
            var values = allowed.Select(t => (string)t).ToList();
            if (values.Contains(value)) return;
            errors.Add(new EngineError(ErrorCodes.InvalidValue,
                "'" + Leaf(path) + "' için '" + value + "' geçerli değil.", Suggest.Hint(value, values, "geçerli değerler"), path));
        }

        private static void CheckObject(JObject obj, JObject schema, string path, List<EngineError> errors)
        {
            var props = schema["properties"] as JObject;
            var required = schema["required"] as JArray;

            if (required != null)
                foreach (JToken r in required)
                {
                    string name = (string)r;
                    if (obj[name] != null) continue;
                    JToken propSchema = props != null ? props[name] : null;
                    string desc = propSchema != null ? (string)propSchema["description"] : null;
                    string type = propSchema != null ? (string)propSchema["type"] : null;
                    errors.Add(new EngineError(ErrorCodes.MissingArg, "Zorunlu '" + name + "' argümanı eksik.",
                        "'" + name + "' ekleyin" + (type != null ? " (tür: " + TypeName(type) + ")" : "") + (desc != null ? ". Açıklama: " + desc : ""),
                        path + "." + name));
                }

            if (props == null) return;
            bool closed = schema["additionalProperties"] != null && schema["additionalProperties"].Type == JTokenType.Boolean && !(bool)schema["additionalProperties"];
            var known = props.Properties().Select(p => p.Name).ToList();

            foreach (JProperty p in obj.Properties())
            {
                JObject childSchema = props[p.Name] as JObject;
                if (childSchema == null)
                {
                    if (closed)
                        errors.Add(new EngineError(ErrorCodes.UnknownArg, "Bilinmeyen argüman: '" + p.Name + "'.", Suggest.Hint(p.Name, known, "geçerli argümanlar"), path + "." + p.Name));
                    continue;
                }
                Validate(p.Value, childSchema, path + "." + p.Name, errors);
            }
        }

        private static void CheckArray(JArray arr, JObject schema, string path, List<EngineError> errors)
        {
            JToken minItems = schema["minItems"];
            if (minItems != null && arr.Count < (int)minItems)
                errors.Add(new EngineError(ErrorCodes.OutOfRange, "'" + Leaf(path) + "' en az " + (int)minItems + " öğe içermeli, verilen " + arr.Count + ".",
                    "en az " + (int)minItems + " öğe ekleyin", path));
            var items = schema["items"] as JObject;
            if (items == null) return;
            for (int i = 0; i < arr.Count; i++) Validate(arr[i], items, path + "[" + i + "]", errors);
        }

        private static bool TypeMatches(JToken v, string type)
        {
            switch (type)
            {
                case "object": return v.Type == JTokenType.Object;
                case "array": return v.Type == JTokenType.Array;
                case "string": return v.Type == JTokenType.String;
                case "boolean": return v.Type == JTokenType.Boolean;
                case "number": return v.Type == JTokenType.Integer || v.Type == JTokenType.Float;
                case "integer":
                    if (v.Type == JTokenType.Integer) return true;
                    if (v.Type == JTokenType.Float) { double d = (double)v; return d == Math.Floor(d); }
                    return false;
                default: return true;
            }
        }

        private static string TypeName(string type)
        {
            switch (type)
            {
                case "object": return "nesne";
                case "array": return "dizi";
                case "string": return "metin";
                case "boolean": return "true/false";
                case "number": return "sayı";
                case "integer": return "tamsayı";
                default: return type;
            }
        }

        private static string ActualTypeName(JToken v)
        {
            switch (v.Type)
            {
                case JTokenType.Object: return "nesne";
                case JTokenType.Array: return "dizi";
                case JTokenType.String: return "metin";
                case JTokenType.Boolean: return "true/false";
                case JTokenType.Integer: return "tamsayı";
                case JTokenType.Float: return "ondalıklı sayı";
                case JTokenType.Null: return "null";
                default: return v.Type.ToString();
            }
        }

        private static string Show(JToken v)
        {
            string s = v.ToString(Formatting.None);
            return s.Length > 40 ? s.Substring(0, 40) + "…" : s;
        }

        /// <summary>"args.params.amplitude" → "amplitude"; "args.items[2]" → "items[2]".</summary>
        internal static string Leaf(string path)
        {
            int dot = path.LastIndexOf('.');
            return dot >= 0 ? path.Substring(dot + 1) : path;
        }
    }
}
