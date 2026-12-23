using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace McpSandbox
{
    /// <summary>
    /// vfxmcp (MCP sunucusu) uçtan uca testi: exe'yi çocuk süreç olarak başlatır, stdin/stdout borusundan JSON-RPC konuşur
    /// (gerçek bir LLM istemcisi gibi). Argümansız çalışır, çıktıyı %TEMP%\McpSandbox'a yazar; ffmpeg/ffprobe PATH'te olmalı.
    /// Her kontrol GEÇTİ/KALDI yazar; sonda "TÜM KONTROLLER GEÇTİ", çıkış kodu 0/1.
    /// </summary>
    internal static partial class Program
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly string[] ExpectedTools =
            { "list_commands", "list_effects", "list_curves", "list_text_styles", "new_project", "describe_project", "apply_commands", "render_frame", "check_effect", "export_video", "contact_sheet",
              "analyze", "beats", "silence", "loudness", "lint", "moments", "key_color", "list_sfx",
              "list_music" };   // G45: + 6 analiz aracı, G63: + key_color, G76: + list_sfx, T5-1: + list_music

        private static int _failed;
        private static int _passed;
        private static string _dir;

        private static int Main()
        {
            Console.OutputEncoding = Utf8NoBom;
            _dir = Path.Combine(Path.GetTempPath(), "McpSandbox");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            Directory.CreateDirectory(_dir);
            Console.WriteLine("Çalışma klasörü: " + _dir);

            try
            {
                string exe = FindServerExe();
                Check("vfxmcp.exe bulundu", File.Exists(exe), exe);
                if (File.Exists(exe))
                    using (var client = new McpClient(exe, Path.Combine(_dir, "cache")))
                        RunAll(client);
            }
            catch (Exception ex)
            {
                Check("beklenmeyen istisna", false, ex.ToString());
            }

            Console.WriteLine();
            if (_failed == 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ (" + _passed + ")"); return 0; }
            Console.WriteLine(_failed + " KONTROL KALDI (" + _passed + " geçti)");
            return 1;
        }

        private static void RunAll(McpClient c)
        {
            Section("1) initialize: ilk mesaj geçerli JSON-RPC");
            JObject init = c.Request("initialize", new JObject
            {
                ["protocolVersion"] = "2025-06-18",
                ["capabilities"] = new JObject(),
                ["clientInfo"] = new JObject { ["name"] = "McpSandbox", ["version"] = "1.0" }
            });
            Check("ilk stdout satırı '{' ile başlıyor (BOM / başıboş yazı yok)", c.FirstLine != null && c.FirstLine.Length > 0 && c.FirstLine[0] == '{',
                c.FirstLine == null ? "(yok)" : "ilk karakter U+" + ((int)c.FirstLine[0]).ToString("X4", CultureInfo.InvariantCulture));
            Check("initialize sonucu var", init["result"] != null, init.ToString(Formatting.None));
            Check("protocolVersion 2025-06-18", (string)init.SelectToken("result.protocolVersion") == "2025-06-18", (string)init.SelectToken("result.protocolVersion"));
            Check("serverInfo.name = vfx", (string)init.SelectToken("result.serverInfo.name") == "vfx");
            Check("tools yeteneği bildirildi", init.SelectToken("result.capabilities.tools") != null);
            c.Notify("notifications/initialized", null);

            Section("2) tools/list: " + ExpectedTools.Length + " araç, şemalar geçerli");
            JObject list = c.Request("tools/list", new JObject());
            var tools = (JArray)list.SelectToken("result.tools") ?? new JArray();
            var names = tools.Select(t => (string)t["name"]).ToList();
            Check(ExpectedTools.Length + " araç (G44: + list_text_styles, G65: + contact_sheet, G45: + analyze, beats, silence, loudness, lint, moments, G63: + key_color, G76: + list_sfx, T5-1: + list_music)", tools.Count == ExpectedTools.Length, tools.Count + ": " + string.Join(", ", names));
            Check("araç adları beklenen", ExpectedTools.All(names.Contains), string.Join(", ", ExpectedTools.Except(names)));
            foreach (JToken t in tools)
            {
                var schema = t["inputSchema"] as JObject;
                bool schemaOk = schema != null && (string)schema["type"] == "object" && schema["properties"] is JObject;
                bool propsDescribed = schemaOk && ((JObject)schema["properties"]).Properties().All(p => p.Value["description"] != null && p.Value["type"] != null);
                var required = schema != null ? schema["required"] as JArray : null;
                bool requiredExist = required == null || required.All(r => ((JObject)schema["properties"])[(string)r] != null);
                Check("şema: " + t["name"], schemaOk && propsDescribed && requiredExist && ((string)t["description"] ?? "").Length > 40,
                    t.ToString(Formatting.None));
            }

            Section("3) test videosu (lavfi testsrc2, 2 sn, 320x180)");
            string src = Path.Combine(_dir, "klip.mp4");
            Ffmpeg("-f lavfi -i \"testsrc2=size=320x180:rate=30:duration=2\" -c:v libx264 -pix_fmt yuv420p \"" + src + "\"");
            Check("video üretildi", File.Exists(src));

            Section("4) new_project");
            string proj = Path.Combine(_dir, "deneme.vfxproj");
            ToolCall np = c.Call("new_project", new JObject { ["project"] = proj, ["video"] = src, ["cacheDir"] = Path.Combine(_dir, "cache") });
            Check("new_project başarılı", np.Ok, np.Raw);
            Check("proje dosyası yazıldı", File.Exists(proj));
            Check("boyut 320x180, süre ≈ 2000 ms", np.Json != null && (int)np.Json["width"] == 320 && (int)np.Json["height"] == 180
                && Math.Abs((long)np.Json["durationMs"] - 2000) <= 50, np.Raw);
            JObject projJson = File.Exists(proj) ? JObject.Parse(File.ReadAllText(proj, Utf8NoBom)) : new JObject();
            Check("media.sourcePath = kaynak video (tam yol)", string.Equals((string)projJson.SelectToken("media[0].sourcePath"), src, StringComparison.OrdinalIgnoreCase),
                projJson.SelectToken("media") == null ? "(media yok)" : projJson["media"].ToString(Formatting.None));
            Check("bir satır insan özeti var", np.Summary != null && np.Summary.Length > 5 && !np.Summary.Contains("\n"), np.Summary);
            ToolCall again = c.Call("new_project", new JObject { ["project"] = proj, ["video"] = src });
            Check("var olan proje force olmadan reddedilir", !again.Ok && again.ErrorHint().Contains("force"), again.Raw);
            ToolCall rel = c.Call("new_project", new JObject { ["project"] = "goreli.vfxproj", ["video"] = src });
            Check("göreli yol reddedilir (tam yol ister)", !rel.Ok && rel.ErrorCode() == "INVALID_VALUE" && rel.ErrorPath() == "project", rel.Raw);

            Section("5) render_frame efektsiz (karşılaştırma için)");
            ToolCall plain = c.Call("render_frame", new JObject { ["project"] = proj, ["atMs"] = 500 });
            Bitmap plainBmp = plain.Image();
            Check("efektsiz kare döndü", plain.Ok && plainBmp != null, plain.Raw);

            Section("6) apply_commands: addEffect shake");
            // shake'in zarfı 0'dan başlar (attack 40 ms): 500 ms'deki karede görünsün diye 400 ms'ye konur
            ToolCall ap = c.Call("apply_commands", new JObject
            {
                ["project"] = proj,
                ["commands"] = new JArray(new JObject { ["command"] = "addEffect", ["args"] = new JObject { ["effect"] = "shake", ["startMs"] = 400 } })
            });
            Check("apply_commands başarılı", ap.Ok, ap.Raw);
            Check("createdIds = [fx_1]", ap.Json != null && ap.Json["createdIds"] != null && ap.Json["createdIds"].ToString(Formatting.None) == "[\"fx_1\"]", ap.Raw);
            Check("komut başına sonuç: results[0].createdIds = [fx_1]", ap.Json != null && (string)ap.Json.SelectToken("results[0].createdIds[0]") == "fx_1", ap.Raw);
            Check("kaydedildi + yeni özet", ap.Json != null && (bool)ap.Json["saved"] && ((string)ap.Json["summary"] ?? "").Length > 0, ap.Raw);

            Section("7) describe_project");
            ToolCall dp = c.Call("describe_project", new JObject { ["project"] = proj });
            Check("describe_project başarılı", dp.Ok, dp.Raw);
            Check("öğe listesinde fx_1 (shake, 400 ms)", dp.Json != null && (string)dp.Json.SelectToken("items[0].id") == "fx_1"
                && (string)dp.Json.SelectToken("items[0].effect") == "shake" && (long)dp.Json.SelectToken("items[0].startMs") == 400, dp.Raw);
            Check("metin özeti fx_1'i anıyor", dp.Json != null && ((string)dp.Json["summary"] ?? "").Contains("fx_1"), dp.Raw);

            Section("7b) list_curves: eğri kataloğu (35 hazır ad + cubic-bezier örneği)");
            ToolCall lc = c.Call("list_curves", new JObject());
            JArray lcArr = lc.Json != null ? lc.Json["curves"] as JArray : null;
            Check("list_curves başarılı, 36 satır (35 ad + özel cubic-bezier)", lc.Ok && lcArr != null && lcArr.Count == 36, lc.Raw);
            Check("outElastic ve cubic-bezier listede, her satırın açıklaması var",
                lcArr != null && lcArr.Any(e => (string)e["name"] == "outElastic") && lcArr.Any(e => ((string)e["name"]).StartsWith("cubic-bezier", StringComparison.Ordinal))
                && lcArr.All(e => ((string)e["description"] ?? "").Length > 10), lc.Raw);
            Check("bilerek-boz: listede olmayan ad ('outElasticc') katalogda YOK", lcArr != null && !lcArr.Any(e => (string)e["name"] == "outElasticc"), lc.Raw);

            Section("8) render_frame 500 ms: PNG görüntü içeriği");
            ToolCall rf = c.Call("render_frame", new JObject { ["project"] = proj, ["atMs"] = 500 });
            Check("render_frame başarılı", rf.Ok, rf.Raw);
            Check("image içeriği image/png", rf.ImageMime == "image/png", rf.ImageMime ?? "(görüntü yok)");
            Bitmap fxBmp = rf.Image();
            Check("base64 PNG çözülüyor", fxBmp != null);
            // 360 varsayılan EN ÇOK yüksekliktir; 180p video büyütülmez → 180
            Check("varsayılan yükseklik: min(360, video) = 180, oran korunur (320x180)", fxBmp != null && fxBmp.Height == 180 && fxBmp.Width == 320,
                fxBmp == null ? "" : fxBmp.Width + "x" + fxBmp.Height);
            Check("JSON'daki PNG yolu var ve aynı boyutta", rf.Json != null && File.Exists((string)rf.Json["png"]) && (int)rf.Json["height"] == 180, rf.Raw);
            double diff = plainBmp != null && fxBmp != null ? MeanAbsDiff(plainBmp, fxBmp) : 0;
            Check("efektli kare efektsizden farklı (ortalama fark > 2)", diff > 2.0, "fark " + diff.ToString("0.00", CultureInfo.InvariantCulture));
            ToolCall small = c.Call("render_frame", new JObject { ["project"] = proj, ["atMs"] = 500, ["height"] = 90 });
            Bitmap smallBmp = small.Image();
            Check("height=90 → 160x90", smallBmp != null && smallBmp.Width == 160 && smallBmp.Height == 90, small.Raw);
            ToolCall big = c.Call("render_frame", new JObject { ["project"] = proj, ["atMs"] = 500, ["height"] = 2000 });
            Check("height=2000 → OUT_OF_RANGE (en çok 1080)", !big.Ok && big.ErrorCode() == "OUT_OF_RANGE", big.Raw);
            ToolCall late = c.Call("render_frame", new JObject { ["project"] = proj, ["atMs"] = 5000 });
            Check("süre dışı atMs → OUT_OF_RANGE + aralık ipucu", !late.Ok && late.ErrorCode() == "OUT_OF_RANGE" && late.ErrorHint().Contains("0.."), late.Raw);

            Section("9) hatalı komut: bilinmeyen efekt 'shak'");
            byte[] before = File.ReadAllBytes(proj);
            DateTime beforeTime = File.GetLastWriteTimeUtc(proj);
            ToolCall bad = c.Call("apply_commands", new JObject
            {
                ["project"] = proj,
                ["commands"] = new JArray(
                    new JObject { ["command"] = "addMarker", ["args"] = new JObject { ["atMs"] = 100 } },
                    new JObject { ["command"] = "addEffect", ["args"] = new JObject { ["effect"] = "shak", ["startMs"] = 900 } })
            });
            Check("isError = true", !bad.Ok && bad.IsError, bad.Raw);
            Check("hata kodu UNKNOWN_EFFECT", bad.ErrorCode() == "UNKNOWN_EFFECT", bad.Raw);
            Check("ipucu: bunu mu demek istediniz: shake", bad.ErrorHint().Contains("bunu mu demek istediniz") && bad.ErrorHint().Contains("shake"), bad.ErrorHint());
            Check("hata yeri batch[1].args.effect", bad.ErrorPath() == "batch[1].args.effect", bad.ErrorPath());
            Check("proje dosyası değişmedi (atomik: ilk komut da uygulanmadı)", File.ReadAllBytes(proj).SequenceEqual(before) && File.GetLastWriteTimeUtc(proj) == beforeTime);
            ToolCall dry = c.Call("apply_commands", new JObject
            {
                ["project"] = proj,
                ["dryRun"] = true,
                ["commands"] = new JObject { ["command"] = "addMarker", ["args"] = new JObject { ["atMs"] = 100 } }
            });
            Check("dryRun başarılı ama dosya değişmedi", dry.Ok && !(bool)dry.Json["saved"] && File.ReadAllBytes(proj).SequenceEqual(before), dry.Raw);
            ToolCall typo = c.Call("apply_commands", new JObject { ["projet"] = proj, ["commands"] = new JArray() });
            Check("bilinmeyen argüman 'projet' → UNKNOWN_ARG + 'project' önerisi", typo.ErrorCode() == "UNKNOWN_ARG" && typo.ErrorHint().Contains("'project'"), typo.Raw);
            ToolCall noTool = c.Call("render_frme", new JObject());
            Check("bilinmeyen araç → öneri render_frame", !noTool.Ok && noTool.ErrorHint().Contains("render_frame"), noTool.Raw);

            Section("10) check_effect");
            const int badLine = 15;   // aşağıdaki metinde tanımsız değişkenin olduğu satır (1 tabanlı)
            string badSksl = string.Join("\n", new[]
            {
                "/*{",
                "  \"schemaVersion\": 1,",
                "  \"code\": \"mcp_deneme\",",
                "  \"name\": \"MCP deneme\",",
                "  \"category\": \"Darbe\",",
                "  \"description\": \"Test.\",",
                "  \"blend\": \"normal\",",
                "  \"envelope\": { \"attackMs\": 0, \"holdMs\": 200, \"decayMs\": 0, \"curve\": \"linear\" }",
                "}*/",
                "uniform shader image;",
                "uniform float uEnv;",
                "uniform float amount;   // @label \"Miktar\" @min 0 @max 1 @default 0.5",
                "half4 main(float2 p) {",
                "    half4 c = image.eval(p);",
                "    c.rgb *= 1.0 + amount * uEnv * tanimsizDegisken;",
                "    return c;",
                "}"
            });
            ToolCall ce = c.Call("check_effect", new JObject { ["sksl"] = badSksl });
            Check("hatalı sksl → isError, COMPILE_ERROR", !ce.Ok && ce.ErrorCode() == "COMPILE_ERROR", ce.Raw);
            int line = ce.Json != null ? (int?)ce.Json.SelectToken("errors[0].line") ?? -1 : -1;
            Check("hata satırı " + badLine + " (kullanıcının metnindeki satır)", line == badLine, "satır " + line);
            ToolCall good = c.Call("check_effect", new JObject { ["sksl"] = badSksl.Replace(" * tanimsizDegisken", "") });
            Check("düzeltilmiş sksl geçerli + ağırlık tahmini", good.Ok && (string)good.Json["code"] == "mcp_deneme" && good.Json["estimate1080pMs"] != null
                && ((string)good.Json["weight"] ?? "").Length > 0, good.Raw);

            Section("11) export_video 240p (ilerleme bildirimiyle)");
            string mp4 = Path.Combine(_dir, "cikti.mp4");
            c.Notifications.Clear();
            ToolCall ex = c.Call("export_video", new JObject { ["project"] = proj, ["out"] = mp4, ["height"] = 240 }, "ilerleme-1", 180000);
            Check("export_video başarılı", ex.Ok, ex.Raw);
            Check("mp4 var", File.Exists(mp4));
            double seconds = File.Exists(mp4) ? ProbeDurationSeconds(mp4) : -1;
            Check("ffprobe süresi ≈ 2 sn", Math.Abs(seconds - 2.0) <= 0.15, seconds.ToString("0.000", CultureInfo.InvariantCulture) + " sn");
            var progress = c.Notifications.Where(n => (string)n["method"] == "notifications/progress").ToList();
            Check("ilerleme bildirimleri geldi (token aynı, son %100)", progress.Count >= 2
                && progress.All(p => (string)p.SelectToken("params.progressToken") == "ilerleme-1")
                && (double)progress.Last().SelectToken("params.progress") == 100.0, progress.Count + " bildirim");

            Section("12) export_video iptali (notifications/cancelled)");
            string longSrc = Path.Combine(_dir, "uzun.mp4");
            Ffmpeg("-f lavfi -i \"testsrc2=size=320x180:rate=30:duration=30\" -c:v libx264 -pix_fmt yuv420p \"" + longSrc + "\"");
            string longProj = Path.Combine(_dir, "uzun.vfxproj");
            ToolCall lp = c.Call("new_project", new JObject { ["project"] = longProj, ["video"] = longSrc, ["cacheDir"] = Path.Combine(_dir, "cache") });
            Check("30 sn'lik proje oluşturuldu", lp.Ok, lp.Raw);
            string cancelled = Path.Combine(_dir, "iptal.mp4");
            c.Notifications.Clear();
            int exportId = c.SendRequest("tools/call", new JObject
            {
                ["name"] = "export_video",
                ["arguments"] = new JObject { ["project"] = longProj, ["out"] = cancelled, ["audio"] = false },
                ["_meta"] = new JObject { ["progressToken"] = "iptal-1" }
            });
            bool started = c.WaitForNotification(n => (string)n["method"] == "notifications/progress", 60000);
            Check("dışa aktarma başladı (ilk ilerleme bildirimi)", started);
            c.Notify("notifications/cancelled", new JObject { ["requestId"] = exportId, ["reason"] = "McpSandbox iptal testi" });
            // Araçlar sırayla çalışır: bu çağrının yanıtı, iptal edilen dışa aktarma bitip temizlendikten sonra gelir
            ToolCall after = c.Call("list_commands", new JObject(), null, 60000);
            Check("iptalden sonra sunucu yanıt veriyor", after.Ok, after.Raw);
            Check("yarım çıktı dosyası silindi", !File.Exists(cancelled));
            Check("iptal edilen istek başarıyla bitmedi", !c.Responses.Any(r => (int?)r["id"] == exportId && r.SelectToken("result.isError") != null && !(bool)r.SelectToken("result.isError")));

            RunG45(c);   // G45: analiz araçları (Program.G45.cs)
            RunG63(c);   // G63: key_color (Program.G63.cs)
            RunG59(c);   // G59: üretici katman (Program.G59.cs)
            RunG106(c);   // G106: klip dosyası, medya silme, yazı bölme (Program.G106.cs)
            RunG84(c);   // G84: vuruş birimi (Program.G84.cs)
            RunG86(c);   // G86: kesim–vuruş raporu (Program.G86.cs)
            RunT51(c);   // T5-1: kodla müzik (Program.T51.cs)
            RunG89(c);   // G89: kombo bırakma (Program.G89.cs)

            Section("12b) G65: boş proje, takma adlı Batch, contact_sheet, kısmi render + preset");
            string eproj = Path.Combine(_dir, "bos.vfxproj");
            ToolCall ne = c.Call("new_project", new JObject { ["project"] = eproj, ["empty"] = true, ["aspect"] = "9:16", ["durationMs"] = 3000 });
            Check("new_project empty=true başarılı (video verilmeden)", ne.Ok && ne.Json != null && (int)ne.Json["width"] == 1080 && (int)ne.Json["height"] == 1920 && (long)ne.Json["durationMs"] == 3000, ne.Raw);
            ToolCall badEmpty = c.Call("new_project", new JObject { ["project"] = Path.Combine(_dir, "bos2.vfxproj"), ["empty"] = true, ["video"] = src });
            Check("bilerek-boz: empty + video birlikte → hata", !badEmpty.Ok && badEmpty.ErrorCode() == "INVALID_VALUE", badEmpty.Raw);
            ToolCall noVideo = c.Call("new_project", new JObject { ["project"] = Path.Combine(_dir, "bos3.vfxproj") });
            Check("video da empty de yok → MISSING_ARG", !noVideo.Ok && noVideo.ErrorCode() == "MISSING_ARG", noVideo.Raw);

            string pngIn = Path.Combine(_dir, "g.png");
            Ffmpeg("-f lavfi -i \"testsrc2=size=200x200:rate=1\" -frames:v 1 \"" + pngIn + "\"");
            ToolCall al = c.Call("apply_commands", new JObject
            {
                ["project"] = eproj,
                ["commands"] = new JArray(
                    new JObject { ["command"] = "addMedia", ["as"] = "m", ["args"] = new JObject { ["path"] = pngIn, ["kind"] = "image", ["width"] = 200, ["height"] = 200 } },
                    new JObject { ["command"] = "addClip", ["as"] = "v", ["args"] = new JObject { ["media"] = "$m", ["startMs"] = 0, ["durationMs"] = 2000 } },
                    new JObject { ["command"] = "fitClip", ["args"] = new JObject { ["id"] = "$v", ["mode"] = "fill" } },
                    new JObject { ["command"] = "addText", ["args"] = new JObject { ["text"] = "Merhaba", ["startMs"] = 0, ["durationMs"] = 1500 } })
            });
            Check("takma adlı Batch MCP'den uygulandı", al.Ok && al.Json != null && (string)al.Json.SelectToken("aliases.v") == "cl_1", al.Raw);
            Check("results: takma adlı adımlar kimlik + 'as' ile döner", al.Json != null && (string)al.Json.SelectToken("results[1].createdIds[0]") == "cl_1" && (string)al.Json.SelectToken("results[1].as") == "v", al.Raw);
            ToolCall alBad = c.Call("apply_commands", new JObject
            {
                ["project"] = eproj,
                ["commands"] = new JArray(new JObject { ["command"] = "removeItem", ["args"] = new JObject { ["id"] = "$yok" } }, new JObject { ["command"] = "addMarker", ["as"] = "x", ["args"] = new JObject { ["atMs"] = 1 } })
            });
            Check("tanımsız takma ad → hata, dosya değişmez", !alBad.Ok && alBad.Raw.Contains("tanımlı"), alBad.Raw);

            ToolCall cs = c.Call("contact_sheet", new JObject { ["project"] = eproj, ["atMs"] = new JArray(0, 500, 1000, 1500, 2000, 2500), ["cols"] = 3, ["height"] = 360 });
            Bitmap csBmp = cs.Image();
            Check("contact_sheet başarılı + PNG görüntü döndü", cs.Ok && csBmp != null, cs.Raw);
            Check("PNG genişliği 3·w+4·8 (w=202) ve JSON ile uyumlu", cs.Json != null && csBmp != null && csBmp.Width == (int)cs.Json["width"] && csBmp.Width == 3 * (int)cs.Json["frameWidth"] + 32, cs.Raw);
            ToolCall csEvery = c.Call("contact_sheet", new JObject { ["project"] = eproj, ["everyMs"] = 1000 });
            Check("everyMs 1000 (3000 ms) → 3 kare", csEvery.Ok && csEvery.Json != null && ((JArray)csEvery.Json["frames"]).Count == 3, csEvery.Raw);
            ToolCall csMany = c.Call("contact_sheet", new JObject { ["project"] = eproj, ["everyMs"] = 10 });
            Check("everyMs 10 → 48 kare sınırı hatası + '--every' önerisi", !csMany.Ok && csMany.ErrorHint().Contains("deneyin"), csMany.Raw);
            ToolCall csBoth = c.Call("contact_sheet", new JObject { ["project"] = eproj, ["everyMs"] = 1000, ["atMs"] = new JArray(0) });
            Check("bilerek-boz: atMs + everyMs birlikte → hata", !csBoth.Ok && csBoth.ErrorCode() == "INVALID_VALUE", csBoth.Raw);

            string partOut = Path.Combine(_dir, "parca.mp4");
            ToolCall exPart = c.Call("export_video", new JObject { ["project"] = eproj, ["out"] = partOut, ["fromMs"] = 1000, ["toMs"] = 2000, ["preset"] = "reels" }, null, 120000);
            Check("export_video fromMs/toMs/preset: 30 kare (± 1), preset geri bildirildi", exPart.Ok && exPart.Json != null && Math.Abs((long)exPart.Json["framesWritten"] - 30) <= 1 && (string)exPart.Json["preset"] == "reels" && File.Exists(partOut), exPart.Raw);
            ToolCall exBad = c.Call("export_video", new JObject { ["project"] = eproj, ["out"] = Path.Combine(_dir, "k.mp4"), ["fromMs"] = 2000, ["toMs"] = 1000 });
            Check("to ≤ from → hata + geçerli aralık", !exBad.Ok && exBad.ErrorHint().Contains("0–3000"), exBad.Raw);
            ToolCall exPreset = c.Call("export_video", new JObject { ["project"] = eproj, ["out"] = Path.Combine(_dir, "k.mp4"), ["preset"] = "reeels" });
            Check("bilinmeyen preset → 'bunu mu demek istediniz: reels'", !exPreset.Ok && exPreset.ErrorHint().Contains("reels"), exPreset.Raw);

            Section("13) stdout yalnız protokol");
            Check("stdout'taki her satır JSON-RPC 2.0 (" + c.LineCount + " satır)", c.BadLines.Count == 0, string.Join(" | ", c.BadLines.Take(3)));

            if (_failed > 0)
            {
                string err = c.Stderr();
                Console.WriteLine();
                Console.WriteLine("-- sunucu stderr (son 4000 karakter) --");
                Console.WriteLine(err.Length > 4000 ? err.Substring(err.Length - 4000) : err);
            }
        }

        // ---------------------------------------------------------------- Yardımcılar

        private static void Check(string name, bool ok, string detail = null)
        {
            if (ok) _passed++; else _failed++;
            Console.WriteLine((ok ? "GEÇTİ  " : "KALDI  ") + name + (!ok && detail != null ? "  -> " + Shorten(detail) : ""));
        }

        private static string Shorten(string s) { return s.Length > 1500 ? s.Substring(0, 1500) + "…" : s; }

        private static void Section(string title)
        {
            Console.WriteLine();
            Console.WriteLine("== " + title);
        }

        /// <summary>Sandbox exe'sinin yanındaki derleme ağacından vfxmcp.exe: tools\McpSandbox\bin\(yapılandırma)\(tfm) → tools\vfxmcp\bin\(aynısı).</summary>
        private static string FindServerExe()
        {
            var baseDir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'));
            string tfm = baseDir.Name;
            string config = baseDir.Parent.Name;
            DirectoryInfo tools = baseDir.Parent.Parent.Parent.Parent;
            return Path.Combine(tools.FullName, "vfxmcp", "bin", config, tfm, "vfxmcp.exe");
        }

        private static void Ffmpeg(string args)
        {
            RunTool("ffmpeg", "-v error -y " + args);
        }

        private static double ProbeDurationSeconds(string path)
        {
            string text = RunTool("ffprobe", "-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 \"" + path + "\"");
            double d;
            return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : -1;
        }

        /// <summary>PATH'teki ffmpeg/ffprobe'u çalıştırır (stderr asenkron okunur); çıkış kodu 0 değilse istisna.</summary>
        private static string RunTool(string exe, string args)
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Utf8NoBom
            };
            var err = new StringBuilder();
            using (Process p = Process.Start(psi))
            {
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
                p.BeginErrorReadLine();
                string stdout = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException(exe + " başarısız (" + p.ExitCode + "): " + err + "  args: " + args);
                return stdout;
            }
        }

        /// <summary>İki görüntünün kanal başına ortalama mutlak farkı (0..255). Boyut farklıysa 255.</summary>
        private static double MeanAbsDiff(Bitmap a, Bitmap b)
        {
            if (a.Width != b.Width || a.Height != b.Height) return 255;
            long sum = 0;
            for (int y = 0; y < a.Height; y++)
                for (int x = 0; x < a.Width; x++)
                {
                    Color ca = a.GetPixel(x, y), cb = b.GetPixel(x, y);
                    sum += Math.Abs(ca.R - cb.R) + Math.Abs(ca.G - cb.G) + Math.Abs(ca.B - cb.B);
                }
            return sum / (3.0 * a.Width * a.Height);
        }
    }

    /// <summary>Bir tools/call sonucu: content[0] özet, content[1] JSON, (varsa) image içeriği.</summary>
    internal sealed class ToolCall
    {
        public JObject Response;
        public string Raw { get { return Response == null ? "(yanıt yok)" : Response.ToString(Formatting.None); } }
        public bool IsError { get { return Response != null && (bool?)Response.SelectToken("result.isError") == true; } }
        public string Summary;
        public JObject Json;
        public string ImageBase64;
        public string ImageMime;
        public bool Ok { get { return Response != null && Response["result"] != null && !IsError && Json != null && (bool?)Json["ok"] == true; } }

        public string ErrorCode() { return Json == null ? "" : (string)Json.SelectToken("errors[0].code") ?? ""; }
        public string ErrorHint() { return Json == null ? "" : (string)Json.SelectToken("errors[0].hint") ?? ""; }
        public string ErrorPath() { return Json == null ? "" : (string)Json.SelectToken("errors[0].path") ?? ""; }

        public Bitmap Image()
        {
            if (ImageBase64 == null) return null;
            try { return new Bitmap(new MemoryStream(Convert.FromBase64String(ImageBase64))); }
            catch (Exception) { return null; }
        }

        public static ToolCall From(JObject response)
        {
            var c = new ToolCall { Response = response };
            var content = response.SelectToken("result.content") as JArray;
            if (content == null) return c;
            foreach (JToken block in content)
            {
                string type = (string)block["type"];
                if (type == "image") { c.ImageBase64 = (string)block["data"]; c.ImageMime = (string)block["mimeType"]; }
                else if (type == "text")
                {
                    string text = (string)block["text"] ?? "";
                    if (text.StartsWith("{", StringComparison.Ordinal)) { try { c.Json = JObject.Parse(text); } catch (JsonException) { } }
                    else if (c.Summary == null) c.Summary = text;
                }
            }
            return c;
        }
    }

    /// <summary>
    /// En küçük MCP istemcisi: sunucuyu çocuk süreç olarak başlatır (Job Object'e bağlı: test çökse de sunucu ölür),
    /// satır sınırlı JSON-RPC gönderir; stdout'u ayrı iş parçacığında okur, her satırın geçerli JSON-RPC olduğunu denetler.
    /// </summary>
    internal sealed class McpClient : IDisposable
    {
        private readonly Process _process;
        private readonly BlockingCollection<JObject> _incoming = new BlockingCollection<JObject>();
        private readonly Thread _reader;
        private readonly StringBuilder _stderr = new StringBuilder();
        private readonly KillOnCloseJob _job = new KillOnCloseJob();
        private int _nextId = 1;

        public string FirstLine;
        public int LineCount;
        public readonly List<string> BadLines = new List<string>();
        public readonly List<JObject> Notifications = new List<JObject>();
        public readonly List<JObject> Responses = new List<JObject>();

        public McpClient(string exe, string cacheRoot)
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false),
                WorkingDirectory = Path.GetDirectoryName(exe)
            };
            // Sunucu gerçek uygulama önbelleğine (%LOCALAPPDATA%) yazmasın: üretilen WAV ve çalışma kopyaları test klasörüne
            psi.EnvironmentVariables["VFX_CACHE_DIR"] = cacheRoot;
            _process = Process.Start(psi);
            _job.Assign(_process);
            _process.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (_stderr) _stderr.AppendLine(e.Data); };
            _process.BeginErrorReadLine();
            _reader = new Thread(ReadLoop) { IsBackground = true, Name = "mcp-stdout" };
            _reader.Start();
        }

        private void ReadLoop()
        {
            try
            {
                string line;
                while ((line = _process.StandardOutput.ReadLine()) != null)
                {
                    if (FirstLine == null) FirstLine = line;
                    LineCount++;
                    JObject msg = null;
                    try { msg = JObject.Parse(line); } catch (JsonException) { }
                    if (msg == null || (string)msg["jsonrpc"] != "2.0") { lock (BadLines) BadLines.Add(line); continue; }
                    _incoming.Add(msg);
                }
            }
            finally
            {
                _incoming.CompleteAdding();
            }
        }

        private void Send(JObject msg)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(msg.ToString(Formatting.None) + "\n");
            _process.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
            _process.StandardInput.BaseStream.Flush();
        }

        public void Notify(string method, JObject parameters)
        {
            var msg = new JObject { ["jsonrpc"] = "2.0", ["method"] = method };
            if (parameters != null) msg["params"] = parameters;
            Send(msg);
        }

        /// <summary>İsteği gönderir, yanıtı beklemez; id'yi döndürür.</summary>
        public int SendRequest(string method, JObject parameters)
        {
            int id = _nextId++;
            Send(new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters ?? new JObject() });
            return id;
        }

        /// <summary>İstek gönderir ve aynı id'li yanıtı bekler; arada gelen bildirimler Notifications'a, başka yanıtlar Responses'a eklenir.</summary>
        public JObject Request(string method, JObject parameters, int timeoutMs = 60000)
        {
            int id = SendRequest(method, parameters);
            JObject found = null;
            if (!Pump(msg => msg["method"] == null && (int?)msg["id"] == id, m => found = m, timeoutMs))
                throw new TimeoutException(method + " yanıtı " + timeoutMs + " ms içinde gelmedi. Sunucu stderr: " + Stderr());
            return found;
        }

        public bool WaitForNotification(Func<JObject, bool> match, int timeoutMs)
        {
            lock (Notifications) if (Notifications.Any(match)) return true;
            return Pump(msg => msg["method"] != null && match(msg), m => { }, timeoutMs);
        }

        /// <summary>Gelen mesajları sınıflandırır; match tutan ilk mesajda true.</summary>
        private bool Pump(Func<JObject, bool> match, Action<JObject> onMatch, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (true)
            {
                int left = timeoutMs - (int)sw.ElapsedMilliseconds;
                JObject msg;
                if (left <= 0 || !_incoming.TryTake(out msg, left)) return false;
                if (msg["method"] == null) Responses.Add(msg);
                else lock (Notifications) Notifications.Add(msg);
                if (match(msg)) { onMatch(msg); return true; }
            }
        }

        public ToolCall Call(string tool, JObject arguments, string progressToken = null, int timeoutMs = 60000)
        {
            var p = new JObject { ["name"] = tool, ["arguments"] = arguments };
            if (progressToken != null) p["_meta"] = new JObject { ["progressToken"] = progressToken };
            return ToolCall.From(Request("tools/call", p, timeoutMs));
        }

        public string Stderr() { lock (_stderr) return _stderr.ToString(); }

        public void Dispose()
        {
            try
            {
                _process.StandardInput.Close();   // stdin kapanınca sunucu kendiliğinden biter
                if (!_process.WaitForExit(10000)) _process.Kill();
            }
            catch (Exception) { }
            _process.Dispose();
            _job.Dispose();
        }
    }

    /// <summary>MyProject.Video.ChildProcessJob kalıbı (o internal): job tutamacı kapanınca içindeki süreçleri Windows öldürür.</summary>
    internal sealed class KillOnCloseJob : IDisposable
    {
        private const int JobObjectExtendedLimitInformation = 9;
        private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
        private IntPtr _job;

        public KillOnCloseJob()
        {
            _job = CreateJobObject(IntPtr.Zero, null);
            if (_job == IntPtr.Zero) return;
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
            int size = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(info, ptr, false);
                SetInformationJobObject(_job, JobObjectExtendedLimitInformation, ptr, (uint)size);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        public void Assign(Process p)
        {
            if (_job != IntPtr.Zero) AssignProcessToJobObject(_job, p.Handle);
        }

        public void Dispose()
        {
            if (_job != IntPtr.Zero) { CloseHandle(_job); _job = IntPtr.Zero; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string lpName);

        [DllImport("kernel32.dll")]
        private static extern bool SetInformationJobObject(IntPtr hJob, int infoType, IntPtr lpJobObjectInfo, uint cbJobObjectInfoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
