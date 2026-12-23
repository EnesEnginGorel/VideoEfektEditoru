using System.IO;
using Newtonsoft.Json.Linq;

namespace McpSandbox
{
    // G89: kombo bırakma (placeCombo) MCP üzerinden, gerçek stdio ile.
    internal static partial class Program
    {
        private static void RunG89(McpClient c)
        {
            Section("12g) G89 kombo: placeCombo (araç sayısı değişmez)");
            string proj = Path.Combine(_dir, "g89.vfxproj");
            ToolCall ne = c.Call("new_project", new JObject { ["project"] = proj, ["empty"] = true, ["durationMs"] = 5000, ["force"] = true });
            JObject content = JObject.Parse(@"{'schemaVersion':1,'lanes':[{'kind':'effects'},{'kind':'text'}],'items':[
                {'type':'effect','lane':0,'effect':'shake','startMs':0,'durationMs':400,'params':{'amplitude':{'keys':[{'tMs':0,'v':60},{'tMs':300,'v':5}]}},'envelope':{'attackMs':40,'holdMs':0,'decayMs':360,'curve':'exp'}},
                {'type':'text','lane':1,'text':'DARBE','startMs':100,'durationMs':800,'transform':{'x':0.5,'y':0.5,'scale':1,'rotationDeg':0,'opacity':1},'style':{'sizePx':200}}]}");
            ToolCall ok = c.Call("apply_commands", new JObject
            {
                ["project"] = proj,
                ["commands"] = new JArray(new JObject { ["command"] = "placeCombo", ["args"] = new JObject { ["atMs"] = 1000, ["label"] = "Sert darbe", ["content"] = content } })
            });
            string after = File.ReadAllText(proj, Utf8NoBom);
            JArray groups = JObject.Parse(after)["groups"] as JArray;
            Check("G89 placeCombo: efekt + yazı tek grup olarak 1000 ms'ye bırakılır", ne.Ok && ok.Ok && after.Contains("DARBE") && after.Contains("\"startMs\": 1100")
                && groups != null && groups.Count == 1, ok.Raw);

            JObject broken = (JObject)content.DeepClone();
            broken["schemaVersion"] = 99;
            ToolCall bad = c.Call("apply_commands", new JObject
            {
                ["project"] = proj,
                ["commands"] = new JArray(new JObject { ["command"] = "placeCombo", ["args"] = new JObject { ["atMs"] = 1000, ["content"] = broken } })
            });
            Check("bilerek-boz: içerik sürümü 99 → hata, proje değişmez", !bad.Ok && File.ReadAllText(proj, Utf8NoBom) == after, bad.Raw);
        }
    }
}
