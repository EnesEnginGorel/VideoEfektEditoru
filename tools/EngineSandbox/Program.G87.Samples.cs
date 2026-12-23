using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MyProject.Engine;
using MyProject.Tools;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    internal static partial class Program
    {
        /// <summary>Örnekleri koşar; her örnek için Türkçe sonuç metni (JSON + geçmiş satırı). Belge bozulmaz, her örnek ortak belgeden başlar.</summary>
        private static string G87Dump(Action<string, CommandResult, EditorSession> onResult = null, Action<string, ProjectLoadResult> onLoad = null)
        {
            string baseJson = G87Samples.BaseDocument();
            var sb = new StringBuilder();
            sb.Append("BELGE\n").Append(baseJson).Append('\n');
            foreach (KeyValuePair<string, string> sample in G87Samples.Commands())
            {
                EditorSession s = NewSession(ProjectDocument.Parse(baseJson).Document);
                CommandResult r = s.Execute(sample.Value);
                sb.Append("### ").Append(sample.Key).Append('\n').Append(r.ToJson().Replace("\r", "")).Append('\n');
                foreach (HistoryEntry h in s.History) sb.Append("geçmiş: ").Append(h.Label).Append('\n');
                if (onResult != null) onResult(sample.Key, r, s);
            }
            int n = 0;
            foreach (string doc in G87Samples.Documents(baseJson))
            {
                ProjectLoadResult r = ProjectDocument.Parse(doc);
                sb.Append("### belge ").Append(n).Append('\n');
                foreach (EngineError e in r.Errors) sb.Append(e.ToString()).Append('\n');
                foreach (string w in r.Warnings) sb.Append("uyarı: ").Append(w).Append('\n');
                if (onLoad != null) onLoad("belge " + n, r);
                n++;
            }
            return sb.ToString();
        }
    }
}
