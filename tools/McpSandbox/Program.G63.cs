using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace McpSandbox
{
    // G63: key_color aracı (renk anahtarı için zemin rengi tahmini) — gerçek stdio üzerinden.
    internal static partial class Program
    {
        private static void RunG63(McpClient c)
        {
            Section("12c) G63 key_color: yeşil perdeli foto + video, bilerek-boz: olmayan klip");
            string green = Path.Combine(_dir, "g63_yesil.png");
            string greenVideo = Path.Combine(_dir, "g63_yesil.mp4");
            Ffmpeg("-f lavfi -i \"color=c=0x00B140:s=320x180\" -frames:v 1 \"" + green + "\"");
            Ffmpeg("-f lavfi -i \"color=c=0x00B140:s=320x180:r=30:d=2\" -c:v libx264 -pix_fmt yuv420p \"" + greenVideo + "\"");
            Check("yeşil foto ve video üretildi", File.Exists(green) && File.Exists(greenVideo));

            // foto klibi: boş proje + addMedia/addClip (tek Batch, takma adlı)
            string pImg = Path.Combine(_dir, "g63_foto.vfxproj");
            ToolCall ne = c.Call("new_project", new JObject { ["project"] = pImg, ["empty"] = true, ["aspect"] = "16:9", ["durationMs"] = 3000, ["force"] = true });
            Check("boş proje", ne.Ok, ne.Raw);
            var cmds = new JArray
            {
                new JObject { ["command"] = "addMedia", ["as"] = "m", ["args"] = new JObject { ["path"] = green, ["kind"] = "image", ["width"] = 320, ["height"] = 180 } },
                new JObject { ["command"] = "addClip", ["as"] = "v", ["args"] = new JObject { ["media"] = "$m", ["startMs"] = 0, ["durationMs"] = 3000 } }
            };
            ToolCall ap = c.Call("apply_commands", new JObject { ["project"] = pImg, ["commands"] = cmds });
            Check("foto klibi eklendi", ap.Ok, ap.Raw);

            string before = File.ReadAllText(pImg);
            ToolCall kc = c.Call("key_color", new JObject { ["project"] = pImg, ["clip"] = "cl_1" }, null, 60000);
            string col = kc.Json == null ? null : (string)kc.Json["color"];
            Check("foto: color #00B140 ±2/kanal, coverage ≥ 0.9, uyarı yok", kc.Ok && col != null && ChannelsNear(col, 0x00, 0xB1, 0x40, 2) && (double)kc.Json["coverage"] >= 0.9 && kc.Json["warning"] == null, kc.Raw);
            Check("JSON şeması: ok, clip, atMs, color, coverage, confidence", kc.Json != null && (bool)kc.Json["ok"] && (string)kc.Json["clip"] == "cl_1" && kc.Json["atMs"] != null && kc.Json["confidence"] != null, kc.Raw);
            Check("proje DEĞİŞMEDİ (yalnız okuma)", File.ReadAllText(pImg) == before);

            ToolCall bad = c.Call("key_color", new JObject { ["project"] = pImg, ["clip"] = "cl_9" });
            Check("bilerek-boz: olmayan klip 'cl_9' NOT_FOUND + 'cl_1' önerisi", !bad.Ok && bad.ErrorCode() == "NOT_FOUND" && bad.ErrorHint().Contains("cl_1"), bad.Raw);
            ToolCall typo = c.Call("key_color", new JObject { ["project"] = pImg, ["clipp"] = "cl_1" });
            Check("bilerek-boz: yazım hatalı argüman (clipp) UNKNOWN_ARG", !typo.Ok && typo.ErrorCode() == "UNKNOWN_ARG", typo.Raw);

            // video klibi
            string pVid = Path.Combine(_dir, "g63_video.vfxproj");
            ToolCall nv = c.Call("new_project", new JObject { ["project"] = pVid, ["video"] = greenVideo, ["cacheDir"] = Path.Combine(_dir, "cache"), ["force"] = true }, null, 120000);
            Check("video projesi", nv.Ok, nv.Raw);
            string vclip = FirstClipId(pVid);
            ToolCall kv = c.Call("key_color", new JObject { ["project"] = pVid, ["clip"] = vclip ?? "cl_1", ["atMs"] = 500 }, null, 60000);
            string colv = kv.Json == null ? null : (string)kv.Json["color"];
            Check("video: color yeşil baskın (renk uzayı dönüşümü #00B140'ı koyulaştırır: G > 100, R,B küçük), coverage ≥ 0.9", kv.Ok && colv != null && Convert.ToInt32(colv.Substring(3, 2), 16) > 100 && Convert.ToInt32(colv.Substring(1, 2), 16) < 24 && Convert.ToInt32(colv.Substring(5, 2), 16) < 100 && (double)kv.Json["coverage"] >= 0.9, kv.Raw);
        }

        private static bool ChannelsNear(string hex, int r, int g, int b, int tol)
        {
            if (hex == null || hex.Length != 7) return false;
            int R = Convert.ToInt32(hex.Substring(1, 2), 16), G = Convert.ToInt32(hex.Substring(3, 2), 16), B = Convert.ToInt32(hex.Substring(5, 2), 16);
            return Math.Abs(R - r) <= tol && Math.Abs(G - g) <= tol && Math.Abs(B - b) <= tol;
        }

        private static string FirstClipId(string project)
        {
            var doc = JObject.Parse(File.ReadAllText(project));
            var item = doc.SelectTokens("tracks[*].items[*]").FirstOrDefault(i => i["media"] != null && ((string)i["id"] ?? "").StartsWith("cl_", StringComparison.Ordinal));
            return item == null ? null : (string)item["id"];
        }
    }
}
