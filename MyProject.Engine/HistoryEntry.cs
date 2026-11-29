using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Geçmiş listesindeki tek adım (G64). Engine üretir ki yalnız arayüz değil yapay zekâ da okuyabilsin:
    /// "bu belge hangi komutların sonucu?" sorusunun cevabı.
    /// </summary>
    public sealed class HistoryEntry
    {
        /// <summary>0 tabanlı sıra (en eski adım = 0). <see cref="EditorSession.JumpTo"/> bu sayıyı alır.</summary>
        public int Index { get; internal set; }
        /// <summary>Komut adı ("addEffect"), hareket için fiil ("taşı"), toplu iş için "batch", dış değişiklik için "dışarıdan değişti".</summary>
        public string Command { get; internal set; }
        /// <summary>Kısa Türkçe özet: "flash 2,4 sn'de", "cl_2 5 sn".</summary>
        public string Summary { get; internal set; }
        /// <summary>Adımın uygulandığı an (oturumun saati).</summary>
        public DateTime Time { get; internal set; }
        /// <summary>true = geri alınmış, Yinele ile geri gelebilir (listede soluk görünür).</summary>
        public bool IsRedoable { get; internal set; }

        /// <summary>"addEffect · flash 2,4 sn'de" (özet yoksa yalnız komut adı).</summary>
        public string Label
        {
            get { return string.IsNullOrEmpty(Summary) ? Command : Command + " · " + Summary; }
        }

        internal HistoryEntry Copy()
        {
            return new HistoryEntry { Index = Index, Command = Command, Summary = Summary, Time = Time, IsRedoable = IsRedoable };
        }
    }

    /// <summary>Komut + argümanlardan geçmiş etiketi üretir (Engine'de: arayüzde metin üretilmez).</summary>
    internal static class HistoryLabels
    {
        public const string ExternalChange = "dışarıdan değişti";
        public const string ExternalSummary = "vfxcli/MCP";

        /// <summary>Hareket (sürükleme) adımları için okunur fiil; listede yoksa komut adının kendisi gösterilir.</summary>
        private static readonly Dictionary<string, string> GestureVerbs = new Dictionary<string, string>
        {
            { "moveClip", "taşı" },
            { "trimClip", "kırp" },
            { "setTransform", "dönüştür" },
            { "setParam", "ayarla" },
            { "setItem", "ayarla" },
            { "moveItem", "sırala" },
            { "moveKeyframe", "anahtarı taşı" },
            { "setKeyframe", "anahtar" }
        };

        public static void ForCommand(string name, JObject args, out string command, out string summary)
        {
            command = name;
            summary = Summarize(name, args);
        }

        public static void ForBatch(JArray commands, bool gesture, out string command, out string summary)
        {
            if (gesture && commands != null && commands.Count > 0)
            {
                // Hareket: ilk komutun fiili + hedef (ör. "taşı · cl_3")
                string n; JObject a;
                ReadNameArgs(commands[0], out n, out a);
                string verb;
                command = n != null && GestureVerbs.TryGetValue(n, out verb) ? verb : (n ?? "hareket");
                summary = Summarize(n, a);
                return;
            }
            command = "batch";
            var names = new List<string>();
            if (commands != null)
                foreach (JToken t in commands)
                {
                    string n; JObject a;
                    ReadNameArgs(t, out n, out a);
                    names.Add(n ?? "?");
                }
            int count = names.Count;
            summary = count + " komut (" + string.Join(", ", names.GetRange(0, Math.Min(3, count))) + (count > 3 ? ", …" : "") + ")";
        }

        private static void ReadNameArgs(JToken t, out string name, out JObject args)
        {
            name = null;
            args = null;
            var o = t as JObject;
            if (o == null) return;
            JToken c = o["command"];
            if (c != null && c.Type == JTokenType.String) name = (string)c;
            args = o["args"] as JObject;
        }

        /// <summary>Komuta göre kısa özet. Bilinmeyen komutta: kimlik + zaman (varsa).</summary>
        public static string Summarize(string name, JObject args)
        {
            if (args == null) args = new JObject();
            string id = Str(args, "id");
            string at = Sec(args, "atMs") ?? Sec(args, "startMs");
            switch (name)
            {
                case "addEffect":
                    return Join(Str(args, "effect"), at != null ? at + " sn'de" : null);
                case "splitAt":
                    return Join(id, Sec(args, "atMs") != null ? Sec(args, "atMs") + " sn" : null);
                case "setParam":
                    return Join(id, Str(args, "name") != null ? Str(args, "name") + " = " + Val(args["value"]) : null);
                case "addClip":
                    return Join(Str(args, "media"), at != null ? at + " sn'de" : null);
                case "addText":
                    return Join(Str(args, "text") != null ? "\"" + Cut(Str(args, "text"), 20) + "\"" : null, at != null ? at + " sn'de" : null);
                case "addMarker":
                    return at != null ? at + " sn'de" : null;
                case "setMarker":   // G72: "mk_1 "Giriş""; boş ad = adı kaldırma
                    return Join(id, string.IsNullOrEmpty(Str(args, "label")) ? "adsız" : "\"" + Cut(Str(args, "label"), 20) + "\"");
                case "placePack":
                    return Join(Str(args, "label"), at != null ? at + " sn'de" : null);
                case "applyStyle":
                    return Join(id, Str(args, "style"));
                case "moveItem":
                    return Join(id, args["toIndex"] != null ? "sıra " + Val(args["toIndex"]) : null);
                default:
                    return Join(id, at != null ? at + " sn" : null);
            }
        }

        private static string Join(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return string.IsNullOrEmpty(b) ? null : b;
            return string.IsNullOrEmpty(b) ? a : a + " " + b;
        }

        private static string Str(JObject o, string key)
        {
            JToken t = o[key];
            return t != null && t.Type == JTokenType.String ? (string)t : null;
        }

        /// <summary>ms alanını "2,4" (saniye, ondalık virgül) olarak yazar.</summary>
        private static string Sec(JObject o, string key)
        {
            JToken t = o[key];
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return null;
            double ms = (double)t;
            return (ms / 1000.0).ToString("0.0##", CultureInfo.InvariantCulture).Replace('.', ',');
        }

        private static string Val(JToken t)
        {
            if (t == null) return "?";
            if (t.Type == JTokenType.Float) return ((double)t).ToString("0.###", CultureInfo.InvariantCulture).Replace('.', ',');
            return Cut(t.ToString(Newtonsoft.Json.Formatting.None).Trim('"'), 20);
        }

        private static string Cut(string s, int max)
        {
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }
    }
}
