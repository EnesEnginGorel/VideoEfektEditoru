using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Effects
{
    /// <summary>
    /// Önizleme tuvalinde tutulup sürüklenebilen bir nokta (üst bilgideki "handles" listesinden).
    /// Üç tür:
    ///   point  — tuvalde bir nokta (X,Y parametreleri, 0–1, y aşağı)            { "kind":"point", "x":"cx", "y":"cy", "label":"Kaynak" }
    ///   radius — bir noktadan uzaklık = parametre (parametrenin kendi birimiyle)   { "kind":"radius", "of":"cx,cy", "param":"radius" }
    ///   angle  — bir noktadan yön = parametre (derece, 0 = sağ, saat yönü)         { "kind":"angle", "of":"cx,cy", "param":"angleDeg" }
    /// Bu sınıf yalnız TANIM'dır; çizim ve sürükleme G57-B'nin işidir.
    /// </summary>
    public sealed class EffectHandle
    {
        public const string Point = "point", Radius = "radius", Angle = "angle";
        public static readonly string[] Kinds = { Point, Radius, Angle };

        public string Kind { get; set; }
        /// <summary>Tutamağın adı (arayüzde ipucu); verilmezse tür adı.</summary>
        public string Label { get; set; }
        /// <summary>point: x ve y parametre adları.</summary>
        public string X { get; set; }
        public string Y { get; set; }
        /// <summary>radius/angle: merkez noktanın x ve y parametre adları ("of": "cx,cy").</summary>
        public string OfX { get; set; }
        public string OfY { get; set; }
        /// <summary>radius/angle: sürüklenince değişen parametre.</summary>
        public string Param { get; set; }

        public JObject ToJson()
        {
            var o = new JObject { ["kind"] = Kind };
            if (Kind == Point) { o["x"] = X; o["y"] = Y; }
            else { o["of"] = OfX + "," + OfY; o["param"] = Param; }
            if (Label != null) o["label"] = Label;
            return o;
        }

        // ---- ayrıştırma (EffectDescriptor çağırır) ----

        internal static List<EffectHandle> Parse(JToken token, List<EffectParam> pars, List<string> errors)
        {
            var list = new List<EffectHandle>();
            if (token == null || token.Type == JTokenType.Null) return list;
            var arr = token as JArray;
            if (arr == null)
            {
                errors.Add("Üst bilgi: 'handles' bir liste olmalı. Örnek: \"handles\": [ { \"kind\": \"point\", \"x\": \"cx\", \"y\": \"cy\", \"label\": \"Merkez\" } ] (docs\\EFEKT_YAZMA.md §13).");
                return list;
            }
            for (int i = 0; i < arr.Count; i++)
            {
                string at = "Üst bilgi: handles[" + i + "]";
                var o = arr[i] as JObject;
                if (o == null) { errors.Add(at + " bir nesne olmalı: { \"kind\": \"point\", ... }"); continue; }

                string kind = Str(o, "kind");
                if (kind == null)
                {
                    errors.Add(at + ": 'kind' eksik. Geçerli türler: " + string.Join(", ", Kinds) + ".");
                    continue;
                }
                if (!Kinds.Contains(kind))
                {
                    string guess = TextHelp.Closest(kind, Kinds);
                    errors.Add(at + ": bilinmeyen tutamak türü '" + kind + "'" + (guess != null ? " — bunu mu demek istediniz: '" + guess + "'?" : ".") +
                               " Geçerli türler: " + string.Join(", ", Kinds) + ".");
                    continue;
                }

                var h = new EffectHandle { Kind = kind, Label = Str(o, "label") };
                int before = errors.Count;
                if (kind == Point)
                {
                    h.X = FloatParam(o, "x", at, pars, errors);
                    h.Y = FloatParam(o, "y", at, pars, errors);
                }
                else
                {
                    string of = Str(o, "of");
                    if (of == null) errors.Add(at + ": '" + kind + "' tutamağı 'of' ister: merkez noktanın iki parametresi, ör. \"of\": \"cx,cy\".");
                    else
                    {
                        string[] two = of.Split(',').Select(s => s.Trim()).ToArray();
                        if (two.Length != 2 || two[0].Length == 0 || two[1].Length == 0)
                            errors.Add(at + ": 'of' = \"" + of + "\" geçersiz; iki parametre adı virgülle yazılmalı, ör. \"cx,cy\".");
                        else
                        {
                            h.OfX = CheckFloat(two[0], "of", at, pars, errors);
                            h.OfY = CheckFloat(two[1], "of", at, pars, errors);
                        }
                    }
                    h.Param = FloatParam(o, "param", at, pars, errors);
                }
                if (errors.Count == before) list.Add(h);
            }
            return list;
        }

        private static string Str(JObject o, string key)
        {
            JToken t = o[key];
            return t != null && t.Type == JTokenType.String && !string.IsNullOrWhiteSpace(t.Value<string>()) ? t.Value<string>() : null;
        }

        /// <summary>o[key] bir parametre adı olmalı (var, sayısal, seçim değil). Hatada null döner ve errors'a yazar.</summary>
        private static string FloatParam(JObject o, string key, string at, List<EffectParam> pars, List<string> errors)
        {
            string name = Str(o, key);
            if (name == null) { errors.Add(at + ": '" + key + "' eksik (bir parametre adı olmalı)."); return null; }
            return CheckFloat(name, key, at, pars, errors);
        }

        private static string CheckFloat(string name, string key, string at, List<EffectParam> pars, List<string> errors)
        {
            EffectParam p = pars.FirstOrDefault(x => x.Name == name);
            if (p == null)
            {
                string guess = TextHelp.Closest(name, pars.Select(x => x.Name));
                errors.Add(at + ": '" + key + "' = \"" + name + "\" adlı parametre efektte yok" + (guess != null ? " — bunu mu demek istediniz: '" + guess + "'?" : ".") +
                           " Efektin parametreleri: " + string.Join(", ", pars.Select(x => x.Name)) + ".");
                return null;
            }
            if (p.Type != "float" || p.IsDiscrete)
            {
                errors.Add(at + ": '" + name + "' tutamağa bağlanamaz (" + (p.Type == "color" ? "renk" : p.Choices != null ? "seçim" : "tamsayı") +
                           " parametresi). Tutamak sürekli (ondalık) bir sayı parametresi ister.");
                return null;
            }
            return name;
        }
    }
}
