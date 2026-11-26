using System;
using System.Drawing;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace McpSandbox
{
    // G59: üretici katman MCP üzerinden — list_effects generators=true listesi, videosuz projede addGenerator + render_frame. Araç sayısı DEĞİŞMEZ.
    internal static partial class Program
    {
        private static void RunG59(McpClient c)
        {
            Section("12h) G59 üretici katman: list_effects generators=true, videosuz projede addGenerator + render_frame");
            ToolCall plain = c.Call("list_effects", new JObject());
            Check("list_effects varsayılan: 'generators' alanı yok, efektlerde üretici yok", plain.Ok && plain.Json["generators"] == null
                && !plain.Json["effects"].Any(e => (string)e["code"] == "gradient" || (string)e["code"] == "lensflare"), plain.Summary);
            ToolCall gl = c.Call("list_effects", new JObject { ["generators"] = true });
            var gens = gl.Json == null ? null : gl.Json["generators"] as JArray;
            Check("generators=true: 8 üretici (gradient … solid), her birinde ad ve parametre listesi", gl.Ok && gens != null && gens.Count == 8
                && (string)gens[0]["code"] == "gradient" && (string)gens[7]["code"] == "solid" && gens.All(g => ((string)g["name"] ?? "").Length > 0 && g["params"] is JArray), gl.Raw);
            Check("generators=true efekt listesini değiştirmez", gl.Ok && gl.Json["effects"].Count() == plain.Json["effects"].Count());

            string project = Path.Combine(_dir, "g59.vfxproj");
            ToolCall ne = c.Call("new_project", new JObject { ["project"] = project, ["empty"] = true, ["aspect"] = "9:16", ["durationMs"] = 3000, ["force"] = true });
            Check("videosuz proje", ne.Ok, ne.Raw);
            ToolCall ap = c.Call("apply_commands", new JObject
            {
                ["project"] = project,
                ["commands"] = new JArray(
                    new JObject { ["command"] = "addGenerator", ["as"] = "bg", ["args"] = new JObject { ["generator"] = "gradient", ["durationMs"] = 3000 } },
                    new JObject { ["command"] = "addGenerator", ["args"] = new JObject { ["generator"] = "lensflare", ["durationMs"] = 3000 } },
                    new JObject { ["command"] = "setGenerator", ["args"] = new JObject { ["clip"] = "$bg", ["generator"] = "meshgrad" } })
            });
            Check("apply_commands: addGenerator ×2 + setGenerator (takma adla); createdIds [cl_1, fx_1]", ap.Ok && ap.Json != null
                && (string)ap.Json.SelectToken("results[0].createdIds[0]") == "cl_1" && (string)ap.Json.SelectToken("results[0].createdIds[1]") == "fx_1", ap.Raw);
            ToolCall dp = c.Call("describe_project", new JObject { ["project"] = project });
            Check("describe_project üretici satırını gösteriyor (Akan gradyan, Lens parlaması · screen)", dp.Ok && ((string)dp.Json["summary"] ?? "").Contains("üretici Akan gradyan")
                && ((string)dp.Json["summary"]).Contains("üretici Lens parlaması") && ((string)dp.Json["summary"]).Contains("screen"), dp.Raw);
            ToolCall rf = c.Call("render_frame", new JObject { ["project"] = project, ["atMs"] = 1000 });
            Bitmap bmp = rf.Image();
            double light = 0;
            if (bmp != null)
                for (int y = 0; y < bmp.Height; y += 6)
                    for (int x = 0; x < bmp.Width; x += 6) { Color p = bmp.GetPixel(x, y); light = Math.Max(light, (p.R + p.G + p.B) / 3.0); }
            Check("render_frame: videosuz üretici karesi siyah değil (en parlak " + light.ToString("0") + ")", rf.Ok && bmp != null && light > 80, rf.Raw);
            byte[] before = File.ReadAllBytes(project);
            ToolCall bad = c.Call("apply_commands", new JObject
            {
                ["project"] = project,
                ["commands"] = new JObject { ["command"] = "addGenerator", ["args"] = new JObject { ["generator"] = "gradiant" } }
            });
            Check("bilerek-boz: 'gradiant' → UNKNOWN_EFFECT + 'gradient' önerisi, dosya değişmez", !bad.Ok && bad.ErrorCode() == "UNKNOWN_EFFECT" && bad.ErrorHint().Contains("gradient")
                && File.ReadAllBytes(project).SequenceEqual(before), bad.Raw);
        }
    }
}
