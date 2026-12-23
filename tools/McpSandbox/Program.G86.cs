using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace McpSandbox
{
    // G86 (T6-1): kesim–vuruş raporu MCP üzerinden (beats cuts:true), gerçek stdio ile.
    internal static partial class Program
    {
        private static void RunG86(McpClient c)
        {
            Section("12e) G86 kesim–vuruş raporu: beats cuts=true (araç sayısı değişmez)");
            string wav = Path.Combine(_dir, "g86_muzik.wav"), png = Path.Combine(_dir, "g86.png"), proj = Path.Combine(_dir, "g86.vfxproj");
            G84WriteClicks(wav);   // 120 BPM, ilk tık 0 ms
            File.WriteAllBytes(png, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhWpBJgAAAABJRU5ErkJggg=="));
            ToolCall ne = c.Call("new_project", new JObject { ["project"] = proj, ["empty"] = true, ["durationMs"] = 8000, ["force"] = true });
            Func<long, long, JObject> clip = (start, duration) => new JObject { ["command"] = "addClip", ["args"] = new JObject { ["media"] = "$i", ["startMs"] = start, ["durationMs"] = duration } };
            ToolCall ap = c.Call("apply_commands", new JObject
            {
                ["project"] = proj,
                ["commands"] = new JArray(
                    new JObject { ["command"] = "addMedia", ["as"] = "m", ["args"] = new JObject { ["path"] = wav, ["kind"] = "audio", ["durationMs"] = 8000 } },
                    new JObject { ["command"] = "addMedia", ["as"] = "i", ["args"] = new JObject { ["path"] = png, ["kind"] = "image", ["width"] = 2, ["height"] = 2 } },
                    new JObject { ["command"] = "addClip", ["args"] = new JObject { ["media"] = "$m", ["startMs"] = 0 } },
                    clip(0, 2000), clip(2000, 1700), clip(3700, 2000))   // kesmeler 2000 (vuruşta) ve 3700 (vuruş 3500/4000'den 200-300 ms uzakta)
            });
            Check("G86 kurulum: müzik + bitişik 3 görsel klip", ne.Ok && ap.Ok, ap.Raw);
            ToolCall an = c.Call("analyze", new JObject { ["input"] = proj }, null, 120000);
            string before = File.ReadAllText(proj, Utf8NoBom);
            ToolCall cuts = c.Call("beats", new JObject { ["input"] = proj, ["cuts"] = true }, null, 60000);
            JObject j = cuts.Json as JObject;
            Check("G86 beats cuts=true: 2 kesme, biri vuruşta, işaretli sapma; proje değişmez", an.Ok && cuts.Ok && j != null && (int)j["cutCount"] == 2 && (int)j["onBeatCount"] == 1
                && Math.Abs((long)j["cuts"][0]["deviationMs"]) <= 20 && Math.Abs((long)j["cuts"][1]["deviationMs"]) >= 180 && j["beats"] == null && File.ReadAllText(proj, Utf8NoBom) == before, cuts.Raw);
            ToolCall bad = c.Call("beats", new JObject { ["input"] = proj, ["cuts"] = true, ["addMarkers"] = true });
            Check("bilerek-boz: cuts + addMarkers birlikte → hata, proje değişmez", !bad.Ok && File.ReadAllText(proj, Utf8NoBom) == before, bad.Raw);

            // Klip an puanı: aynı video bir kez score'lu, bir kez score'suz analiz edilir; alan yalnız istenince gelir.
            string video = Path.Combine(_dir, "g86_an.mp4");
            File.Copy(Path.Combine(_dir, "klip.mp4"), video, true);
            ToolCall scored = c.Call("analyze", new JObject { ["input"] = video, ["score"] = true }, null, 120000);
            ToolCall plain = c.Call("analyze", new JObject { ["input"] = video }, null, 120000);
            JToken cs = scored.Json?.SelectToken("media[0].clipScore");
            Check("G86 analyze score=true: clipScore (10 örnek, en iyi anlar) yalnız istenince gelir", scored.Ok && plain.Ok && cs != null && (int)cs["sampleCount"] == 10
                && ((JArray)cs["best"]).Count > 0 && plain.Json.SelectToken("media[0].clipScore") == null, scored.Raw);
        }
    }
}
