using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using MyProject.Effects;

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
        /// <summary><see cref="Command"/>'ın ekranda yazılacak hâli (hareket fiili çevrilir; komut adı olduğu gibi kalır).</summary>
        public MessageText CommandText { get; internal set; }
        /// <summary>Kısa Türkçe özet: "flash 2,4 sn'de", "cl_2 5 sn".</summary>
        public string Summary { get { return SummaryText == null ? null : SummaryText.Text; } }
        /// <summary><see cref="Summary"/>, çeviri anahtarlı (G87).</summary>
        public MessageText SummaryText { get; internal set; }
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
            return new HistoryEntry { Index = Index, Command = Command, CommandText = CommandText, SummaryText = SummaryText, Time = Time, IsRedoable = IsRedoable };
        }
    }

    /// <summary>Komut + argümanlardan geçmiş etiketi üretir (Engine'de: arayüzde metin üretilmez).</summary>
    internal static class HistoryLabels
    {
        public static MessageText ExternalChange { get { return Msg.T("engine.history.externalChange", "dışarıdan değişti"); } }
        public const string ExternalSummary = "vfxcli/MCP";

        /// <summary>Hareket (sürükleme) adımları için okunur fiil; listede yoksa komut adının kendisi gösterilir.</summary>
        private static readonly Dictionary<string, MessageText> GestureVerbs = new Dictionary<string, MessageText>
        {
            { "moveClip", Msg.T("engine.history.verbMove", "taşı") },
            { "trimClip", Msg.T("engine.history.verbTrim", "kırp") },
            { "setTransform", Msg.T("engine.history.verbTransform", "dönüştür") },
            { "setParam", Msg.T("engine.history.verbSet", "ayarla") },
            { "setItem", Msg.T("engine.history.verbSet", "ayarla") },
            { "moveItem", Msg.T("engine.history.verbReorder", "sırala") },
            { "moveToLayer", Msg.T("engine.history.verbMoveLayer", "katmana taşı") },
            { "moveKeyframe", Msg.T("engine.history.verbMoveKey", "anahtarı taşı") },
            { "setKeyframe", Msg.T("engine.history.verbKey", "anahtar") }
        };

        public static void ForCommand(string name, JObject args, out MessageText command, out MessageText summary)
        {
            command = name;
            summary = Summarize(name, args);
        }

        public static void ForBatch(JArray commands, bool gesture, out MessageText command, out MessageText summary)
        {
            if (gesture && commands != null && commands.Count > 0)
            {
                // Hareket: ilk komutun fiili + hedef (ör. "taşı · cl_3")
                string n; JObject a;
                ReadNameArgs(commands[0], out n, out a);
                MessageText verb;
                command = n != null && GestureVerbs.TryGetValue(n, out verb) ? verb : (n != null ? (MessageText)n : Msg.T("engine.history.gesture", "hareket"));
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
            summary = Msg.T("engine.history.commandCount", "{0} komut ({1})", count,
                string.Join(", ", names.GetRange(0, Math.Min(3, count))) + (count > 3 ? ", …" : ""));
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
        public static MessageText Summarize(string name, JObject args)
        {
            if (args == null) args = new JObject();
            string id = Str(args, "id");
            DecimalArg at = Sec(args, "atMs") ?? Sec(args, "startMs");
            MessageText atIn = at == null ? null : Msg.T("engine.history.atSeconds", "{0} sn'de", at);
            MessageText atS = at == null ? null : Msg.T("engine.history.seconds", "{0} sn", at);
            switch (name)
            {
                case "addEffect":
                    return Join(Str(args, "effect"), atIn);
                case "splitAt":
                    DecimalArg split = Sec(args, "atMs");
                    return Join(id, split != null ? Msg.T("engine.history.seconds", "{0} sn", split) : null);
                case "setParam":
                    return Join(id, Str(args, "name") != null ? Msg.Concat(Str(args, "name") + " = ", Val(args["value"])) : null);
                case "addClip":
                    return Join(Str(args, "media"), atIn);
                case "addText":
                    return Join(Str(args, "text") != null ? "\"" + Cut(Str(args, "text"), 20) + "\"" : null, atIn);
                case "addMarker":
                    return atIn;
                case "setMarker":   // G72: "mk_1 "Giriş""; boş ad = adı kaldırma
                    return Join(id, string.IsNullOrEmpty(Str(args, "label")) ? Msg.T("engine.history.unnamed", "adsız") : (MessageText)("\"" + Cut(Str(args, "label"), 20) + "\""));
                case "placePack":
                    return Join(Str(args, "label"), atIn);
                case "applyStyle":
                    return Join(id, Str(args, "style"));
                case "moveItem":
                    return Join(id, args["toIndex"] != null ? Msg.T("engine.history.order", "sıra {0}", Val(args["toIndex"])) : null);
                case "setKeyframes":   // "cl_1 12 anahtar"
                    var keys = args["keys"] as JArray;
                    return Join(id, keys == null ? null : Msg.T("engine.history.keyCount", "{0} anahtar", keys.Count));
                case "moveToLayer":   // "cl_2 → trk_3" · "3 öğe → yeni katman" · "fx_1 bir üst katmana"
                    var ids = args["ids"] as JArray;
                    MessageText who = ids == null || ids.Count == 0 ? null : ids.Count == 1 ? Val(ids[0]) : Msg.T("engine.history.itemCount", "{0} öğe", ids.Count);
                    MessageText where = Str(args, "track") != null ? Msg.T("engine.history.toTrack", "→ {0}", Str(args, "track"))
                        : args["newTrackAt"] != null ? Msg.T("engine.history.toNewLayer", "→ yeni katman")
                        : Str(args, "direction") == "up" ? Msg.T("engine.history.layerUp", "bir üst katmana")
                        : Str(args, "direction") == "down" ? Msg.T("engine.history.layerDown", "bir alt katmana") : null;
                    return Join(who, where);
                default:
                    return Join(id, atS);
            }
        }

        /// <summary>
        /// G84: vuruş birimiyle verilen zamanlar özete eklenir: "flash 12,4 sn'de · vuruş 32". Özette saniye yoksa o da yazılır ("12,4 sn · vuruş 32").
        /// Not yoksa özet aynen döner.
        /// </summary>
        public static MessageText WithBeats(MessageText summary, List<BeatUnits.Note> notes)
        {
            if (notes == null || notes.Count == 0) return summary;
            string shownText = summary == null ? null : summary.Text;
            var parts = new List<MessageText>();
            foreach (BeatUnits.Note n in notes)
            {
                if (parts.Count == 3) { parts.Add("…"); break; }
                bool shown = !n.ProjectMs.HasValue || (shownText != null && (shownText.Contains(Seconds(n.LocalMs.Value) + " sn") || shownText.Contains(Seconds(n.ProjectMs.Value) + " sn")));
                parts.Add(shown ? n.Text : Msg.Concat(Msg.T("engine.history.seconds", "{0} sn", Msg.Dec(n.ProjectMs.Value / 1000.0, "0.0##")), " · ", n.Text));
            }
            MessageText beats = Msg.Join(", ", parts);
            return string.IsNullOrEmpty(shownText) ? beats : Msg.Concat(summary, " · ", beats);
        }

        private static string Seconds(double ms)
        {
            return (ms / 1000.0).ToString("0.0##", CultureInfo.InvariantCulture).Replace('.', ',');
        }

        private static MessageText Join(MessageText a, MessageText b)
        {
            bool noA = a == null || a.Text.Length == 0, noB = b == null || b.Text.Length == 0;
            if (noA) return noB ? null : b;
            return noB ? a : Msg.Concat(a, " ", b);
        }

        private static string Str(JObject o, string key)
        {
            JToken t = o[key];
            return t != null && t.Type == JTokenType.String ? (string)t : null;
        }

        /// <summary>ms alanı saniye olarak (Türkçede ondalık virgüllü "2,4").</summary>
        private static DecimalArg Sec(JObject o, string key)
        {
            JToken t = o[key];
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return null;
            return Msg.Dec((double)t / 1000.0, "0.0##");
        }

        private static MessageText Val(JToken t)
        {
            if (t == null) return "?";
            if (t.Type == JTokenType.Float) return Msg.T("engine.history.number", "{0}", Msg.Dec((double)t, "0.###"));
            return Cut(t.ToString(Newtonsoft.Json.Formatting.None).Trim('"'), 20);
        }

        private static string Cut(string s, int max)
        {
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }
    }
}
