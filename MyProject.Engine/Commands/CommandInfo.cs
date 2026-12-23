using System.Collections.Generic;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>Komutun kendini tanıtması: LLM listeyi okuyup doğru kullanır. ArgsSchema ileride MCP aracı inputSchema'sı olur.</summary>
    public sealed class CommandInfo
    {
        public string Name { get; set; }
        public string Description { get; set; }
        /// <summary>JSON Schema alt kümesi: type, properties, required, additionalProperties, minimum, maximum, enum, items, minItems, description.</summary>
        public JObject ArgsSchema { get; set; }
    }

    public sealed class CommandResult
    {
        public bool Ok { get { return Errors.Count == 0; } }
        public List<EngineError> Errors { get; } = new List<EngineError>();
        public List<string> Warnings { get; } = new List<string>();
        /// <summary>G87: <see cref="Warnings"/> ile aynı sırada, çeviri anahtarlarıyla. JSON çıktısına yazılmaz.</summary>
        public List<MessageText> WarningItems { get; } = new List<MessageText>();
        public List<string> CreatedIds { get; } = new List<string>();
        public long Revision { get; set; }
        /// <summary>G67: komutun kendi geçmiş özeti (örn. "32 efekt"); yoksa null ve EditorSession HistoryLabels'ı kullanır. JSON çıktısına yazılmaz.</summary>
        public string HistorySummary { get { return HistorySummaryText == null ? null : HistorySummaryText.Text; } }
        internal MessageText HistorySummaryText { get; set; }
        /// <summary>G67: son komut belgeyi değiştirmediğini bildirdi (dryRun). JSON çıktısına yazılmaz.</summary>
        internal bool NoChange { get; set; }
        /// <summary>G95: placeOnBeats planları (dryRun, "layer":"free", replaceGroup; komut sırasıyla). Boşsa JSON'a yazılmaz.</summary>
        public List<BeatPlan> BeatPlans { get; } = new List<BeatPlan>();
        /// <summary>G99: setTempo sonuçları (komut sırasıyla). Boşsa JSON'a yazılmaz.</summary>
        public List<TempoChange> Tempos { get; } = new List<TempoChange>();
        /// <summary>G106: replaceClipMedia sonuçları (komut sırasıyla). Boşsa JSON'a yazılmaz.</summary>
        public List<ClipMediaChange> ReplacedClips { get; } = new List<ClipMediaChange>();
        /// <summary>Yalnız Batch'te: her komutun kendi ürettiği kimlikler ve uyarıları (sırayla). MCP "hangi kimlik hangi komuttan" bilgisini buradan okur.</summary>
        public List<CommandStep> Steps { get; } = new List<CommandStep>();

        public string ToJson()
        {
            var o = new JObject();
            o["ok"] = Ok;
            o["revision"] = Revision;
            o["createdIds"] = new JArray(CreatedIds);
            // C61: takma ad kullanıldıysa hangi ad hangi kimliğe karşılık geldi (kullanılmadıysa alan yok: eski çıktı aynı)
            var aliases = new JObject();
            foreach (CommandStep s in Steps)
                if (s.Alias != null && s.CreatedIds.Count > 0) aliases[s.Alias] = s.CreatedIds[0];
            if (aliases.Count > 0) o["aliases"] = aliases;
            if (BeatPlans.Count > 0) o["beatPlans"] = new JArray(BeatPlans.ConvertAll(x => x.ToJson()));
            if (Tempos.Count > 0) o["tempos"] = new JArray(Tempos.ConvertAll(x => x.ToJson()));
            if (ReplacedClips.Count > 0) o["replacedClips"] = new JArray(ReplacedClips.ConvertAll(x => x.ToJson()));
            o["warnings"] = new JArray(Warnings);
            var errs = new JArray();
            foreach (EngineError e in Errors) errs.Add(e.ToJObject());
            o["errors"] = errs;
            return o.ToString(Newtonsoft.Json.Formatting.Indented);
        }
    }

    /// <summary>Batch'teki tek bir komutun sonucu (komut adı, ürettiği kimlikler, uyarıları).</summary>
    public sealed class CommandStep
    {
        public int Index { get; internal set; }
        public string Command { get; internal set; }
        public string Alias { get; internal set; }
        public List<string> CreatedIds { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public List<MessageText> WarningItems { get; } = new List<MessageText>();
    }

    public sealed class DocumentChangedEventArgs : System.EventArgs
    {
        public long Revision { get; private set; }
        /// <summary>Komut adı | "batch" | "undo" | "redo".</summary>
        public string Reason { get; private set; }

        public DocumentChangedEventArgs(long revision, string reason)
        {
            Revision = revision;
            Reason = reason;
        }
    }
}
