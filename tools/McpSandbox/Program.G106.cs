using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace McpSandbox
{
    // G106: replaceClipMedia, removeMedia ve yazıda splitAt MCP üzerinden (apply_commands), gerçek stdio ile.
    internal static partial class Program
    {
        private static void RunG106(McpClient c)
        {
            Section("12c) G106 replaceClipMedia, removeMedia, yazı bölme");
            string proj = Path.Combine(_dir, "g106.vfxproj");
            ToolCall made = c.Call("new_project", new JObject { ["project"] = proj, ["empty"] = true, ["durationMs"] = 10000, ["force"] = true });
            ToolCall ap = c.Call("apply_commands", new JObject
            {
                ["project"] = proj,
                ["commands"] = JArray.Parse(@"[
                    { ""command"": ""addMedia"", ""as"": ""a"", ""args"": { ""path"": ""a.png"", ""width"": 100, ""height"": 100 } },
                    { ""command"": ""addMedia"", ""as"": ""b"", ""args"": { ""path"": ""b.mp4"", ""durationMs"": 1500, ""width"": 100, ""height"": 100 } },
                    { ""command"": ""addClip"", ""as"": ""k"", ""args"": { ""media"": ""$a"", ""startMs"": 0, ""durationMs"": 2000 } },
                    { ""command"": ""replaceClipMedia"", ""args"": { ""id"": ""$k"", ""media"": ""$b"" } },
                    { ""command"": ""removeMedia"", ""args"": { ""id"": ""$a"" } },
                    { ""command"": ""addText"", ""as"": ""t"", ""args"": { ""text"": ""Merhaba"", ""startMs"": 0, ""durationMs"": 2000 } },
                    { ""command"": ""splitAt"", ""args"": { ""id"": ""$t"", ""atMs"": 1200 } }]")
            });
            JToken change = ap.Json == null ? null : ap.Json.SelectToken("$..replacedClips[0]");
            Check("G106 tek çağrıda uygulanır; replacedClips eski/yeni süreyi verir", made.Ok && ap.Ok && change != null && (long)change["oldDurationMs"] == 2000 && (long)change["newDurationMs"] == 1500 && (bool)change["shortened"], ap.Raw);
            JObject doc = JObject.Parse(File.ReadAllText(proj, Utf8NoBom));
            Check("G106 dosyada tek medya ve iki yazı parçası", doc["media"].Count() == 1 && doc.SelectTokens("$..items[*]").Count(x => (string)x["text"] == "Merhaba") == 2, doc.ToString());
            ToolCall bad = c.Call("apply_commands", new JObject { ["project"] = proj, ["commands"] = new JObject { ["command"] = "removeMedia", ["args"] = new JObject { ["id"] = (string)doc["media"][0]["id"] } } });
            Check("bilerek-boz: kullanılan medya reddedilir, klibin adı yazar", !bad.Ok && bad.Raw.Contains("cl_"), bad.Raw);
        }
    }
}
