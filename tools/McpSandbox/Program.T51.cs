using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace McpSandbox
{
    // T5-1: kodla müzik MCP üzerinden (list_music + apply_commands addMusic), gerçek stdio ile.
    // Sunucu VFX_CACHE_DIR ile başlatılır: parça test klasörüne yazılır, uygulamanın gerçek önbelleğine DEĞİL (M0-1).
    internal static partial class Program
    {
        private static void RunT51(McpClient c)
        {
            Section("12f) T5-1 kodla müzik: list_music + addMusic (analiz hazır gelir)");
            ToolCall cat = c.Call("list_music", new JObject());
            JObject cj = cat.Json as JObject;
            Check("list_music: phonk ve trap, tempo aralıkları, bölüm sırası", cat.Ok && cj != null && ((JArray)cj["styles"]).Select(s => (string)s["code"]).SequenceEqual(new[] { "phonk", "trap" })
                && (int)cj["styles"][0]["minBpm"] == 110 && ((JArray)cj["sections"]).Count == 6, cat.Raw);
            ToolCall cmds = c.Call("list_commands", new JObject());
            Check("list_commands: addMusic şemasıyla listede", cmds.Ok && cmds.Raw.Contains("addMusic") && cmds.Raw.Contains("energy"), "addMusic yok");

            string proj = Path.Combine(_dir, "t51.vfxproj");
            ToolCall ne = c.Call("new_project", new JObject { ["project"] = proj, ["empty"] = true, ["durationMs"] = 14000, ["force"] = true });
            ToolCall ap = c.Call("apply_commands", new JObject
            {
                ["project"] = proj,
                ["commands"] = new JArray(
                    new JObject { ["command"] = "addMusic", ["args"] = new JObject { ["style"] = "phonk", ["seed"] = 11, ["durationMs"] = 14000, ["key"] = "Am" } },
                    new JObject { ["command"] = "addMarker", ["args"] = new JObject { ["atMs"] = "beat:8" } })
            }, null, 120000);
            string text = File.Exists(proj) ? File.ReadAllText(proj, Utf8NoBom) : "";
            Check("addMusic + \"beat:8\" (8 × 60000/140 = 3429 ms) analyze ÇALIŞTIRMADAN uygulanır; belgede synth tarifi",
                ne.Ok && ap.Ok && text.Contains("\"synth\"") && text.Contains("\"phonk\"") && text.Contains("\"atMs\": 3429"), ap.Raw);
            // M0-1: WAV ve analizi test klasöründe; belge oradaki dosyayı gösteriyor
            string sfx = Path.Combine(_dir, "cache", "sfx");
            var media = text.Length > 0 ? (JArray)JObject.Parse(text)["media"] : new JArray();
            Check("VFX_CACHE_DIR: üretilen parça test klasörünün önbelleğinde (gerçek uygulama önbelleğinde değil)",
                media.Count == 1 && ((string)media[0]["path"]).StartsWith(sfx, System.StringComparison.OrdinalIgnoreCase) && File.Exists((string)media[0]["path"]),
                media.Count > 0 ? (string)media[0]["path"] : "medya yok");
            ToolCall beats = c.Call("beats", new JObject { ["input"] = proj }, null, 60000);
            JObject bj = beats.Json as JObject;
            Check("beats: kesin bpm 140, güven 1", beats.Ok && bj != null && (double)bj["source"]["bpm"] == 140 && (double)bj["source"]["confidence"] == 1, beats.Raw);
            string before = File.ReadAllText(proj, Utf8NoBom);
            ToolCall bad = c.Call("apply_commands", new JObject
            {
                ["project"] = proj,
                ["commands"] = new JArray(new JObject { ["command"] = "addMusic", ["args"] = new JObject { ["style"] = "phonkk" } })
            });
            Check("bilerek-boz: bilinmeyen tarz → hata metni 'phonk' önerir, proje değişmez", !bad.Ok && bad.Raw.Contains("phonk") && File.ReadAllText(proj, Utf8NoBom) == before, bad.Raw);
        }
    }
}
