using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace McpSandbox
{
    // G84: vuruş birimi MCP üzerinden (apply_commands + list_commands), gerçek stdio ile.
    internal static partial class Program
    {
        private static void RunG84(McpClient c)
        {
            Section("12d) G84 vuruş birimi: analiz yok → hata; analyze → \"beat:4\"; şema");
            string wav = Path.Combine(_dir, "g84_muzik.wav");
            G84WriteClicks(wav);
            string proj = Path.Combine(_dir, "g84.vfxproj");
            ToolCall ne = c.Call("new_project", new JObject { ["project"] = proj, ["empty"] = true, ["durationMs"] = 10000, ["force"] = true });
            ToolCall ap = c.Call("apply_commands", new JObject
            {
                ["project"] = proj,
                ["commands"] = new JArray(
                    new JObject { ["command"] = "addMedia", ["as"] = "m", ["args"] = new JObject { ["path"] = wav, ["kind"] = "audio", ["durationMs"] = 8000 } },
                    new JObject { ["command"] = "addClip", ["args"] = new JObject { ["media"] = "$m", ["startMs"] = 0 } })
            });
            Check("G84 kurulum: boş proje + müzik klibi", ne.Ok && ap.Ok, ap.Raw);

            var beatCmd = new JArray(new JObject { ["command"] = "addEffect", ["args"] = new JObject { ["effect"] = "flash", ["startMs"] = "beat:4", ["durationMs"] = "beats:1" } });
            ToolCall early = c.Call("apply_commands", new JObject { ["project"] = proj, ["commands"] = beatCmd });
            Check("G84 analiz yokken beat → ANALYSIS_MISSING + 'analyze' önerisi", !early.Ok && early.ErrorCode() == "ANALYSIS_MISSING" && early.ErrorHint().Contains("analyze"), early.Raw);

            ToolCall an = c.Call("analyze", new JObject { ["input"] = proj }, null, 120000);
            ToolCall ok = c.Call("apply_commands", new JObject { ["project"] = proj, ["commands"] = beatCmd });
            JObject doc = JObject.Parse(File.ReadAllText(proj, Utf8NoBom));
            JToken fx = doc.SelectTokens("$..items[*]").FirstOrDefault(t => (string)t["effect"] == "flash");
            Check("G84 analyze sonrası beat:4 uygulanır; dosyada tamsayı startMs (2000–2600 ms)", an.Ok && ok.Ok && fx != null && fx["startMs"].Type == JTokenType.Integer
                && (long)fx["startMs"] >= 2000 && (long)fx["startMs"] <= 2600 && !File.ReadAllText(proj, Utf8NoBom).Contains("beat:"), ok.Raw);
            ToolCall bad = c.Call("apply_commands", new JObject { ["project"] = proj, ["commands"] = new JObject { ["command"] = "addMarker", ["args"] = new JObject { ["atMs"] = "bead:3" } } });
            Check("bilerek-boz: \"bead:3\" → hata + \"beat:3\" önerisi", !bad.Ok && bad.ErrorHint().Contains("beat:3"), bad.Raw);

            ToolCall lc = c.Call("list_commands", new JObject(), null, 60000);
            JToken add = lc.Json == null ? null : ((JArray)lc.Json["commands"]).FirstOrDefault(x => (string)x["name"] == "addEffect");
            Check("G84 list_commands: addEffect.startMs integer|string ve beat anlatılır", add != null && add.SelectToken("argsSchema.properties.startMs.type") is JArray
                && ((string)add.SelectToken("argsSchema.properties.startMs.description")).Contains("beat:3.5"), lc.Raw);
        }

        /// <summary>8 sn, 120 BPM tık izi (mono 16 bit 48 kHz).</summary>
        private static void G84WriteClicks(string path)
        {
            var x = new short[8 * 48000];
            uint s = 12345;
            for (int t = 0; t < 7900; t += 500)
                for (int i = 0; i < 480; i++)
                {
                    s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                    x[t * 48 + i] = (short)(16000 * (s / 2147483648.0 - 1.0) * (1.0 - i / 480.0));
                }
            using (var w = new BinaryWriter(new FileStream(path, FileMode.Create)))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + x.Length * 2); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(48000); w.Write(96000); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(x.Length * 2);
                foreach (short v in x) w.Write(v);
            }
        }
    }
}
