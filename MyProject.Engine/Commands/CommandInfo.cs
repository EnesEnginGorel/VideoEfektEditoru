using System.Collections.Generic;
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
        public List<string> CreatedIds { get; } = new List<string>();
        public long Revision { get; set; }

        public string ToJson()
        {
            var o = new JObject();
            o["ok"] = Ok;
            o["revision"] = Revision;
            o["createdIds"] = new JArray(CreatedIds);
            o["warnings"] = new JArray(Warnings);
            var errs = new JArray();
            foreach (EngineError e in Errors) errs.Add(e.ToJObject());
            o["errors"] = errs;
            return o.ToString(Newtonsoft.Json.Formatting.Indented);
        }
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
