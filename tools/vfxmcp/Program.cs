using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using MyProject.Engine;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VfxMcp
{
    /// <summary>
    /// vfxmcp: Video Efekt Editörü'nün Model Context Protocol sunucusu (docs\MCP.md). Taşıma stdio: stdin/stdout'ta satır sınırlı JSON-RPC 2.0.
    /// Protokol katmanı resmî C# SDK'sı (ModelContextProtocol.Core); araçlar Engine'i doğrudan çağırır (VfxTools).
    ///
    /// KURAL: stdout YALNIZ protokol mesajlarıdır. Tek bir başıboş Console.WriteLine bile istemcinin JSON ayrıştırıcısını bozar;
    /// bu yüzden protokol akışı açıldıktan sonra Console.Out ve sürecin stdout tutamacı stderr'e yönlendirilir (çocuk ffmpeg süreçleri dahil).
    /// </summary>
    internal static class Program
    {
        private const int StdOutputHandle = -11;
        private const int StdErrorHandle = -12;
        private const string InternalError = "INTERNAL_ERROR";

        private const string Instructions =
            "Video Efekt Editörü: videolara matematikle üretilen (SkSL) efektler uygular. Tipik akış: list_effects (efekt kodları ve parametreleri) → "
            + "new_project (video + .vfxproj yolu, tam yol) → apply_commands (ör. {\"command\":\"addEffect\",\"args\":{\"effect\":\"shake\",\"startMs\":3000}}) → "
            + "render_frame ile kareyi GÖR (birkaç an için contact_sheet: tek PNG'de ızgara) ve değerlendir → gerekirse setParam/setItem ile düzelt → export_video (fromMs/toMs ile yalnız bir aralık). "
            + "Müzikle senkron kurgu: beats (BPM + vuruşlar; place=\"flash\" every=2 ile her ikinci vuruşa efekt) → lint (art arda efekt, strobe/ışık riski, siyah ilk kare, ses seviyesi) → contact_sheet; "
            + "analyze/silence/loudness/moments videoyu 'duymak' ve nereye bakacağını bulmak içindir. "
            + "NİYET KOMUTLARI (apply_commands'ta önce bunları seç; tek atomik adım, tek geri al): placeOnBeats {effect|pack|preset, every 1|2|4, accentsOnly, minStrength, offsetMs, layer:\"free\"} = müziğin vuruşlarına efekt (layer ile tek grup ve tek katman; sonra {replaceGroup:\"gr_1\", every:4} ile yeniden diz; dryRun:true önce yerleri gösterir); "
            + "alignToBeats {ids|track, edge start|end} = klipleri/öğeleri vuruşa oturt; cutSilences {clip|media, dryRun} = sessiz yerleri kes; setPlatform {preset reels|tiktok|shorts|youtube|square|portrait45, fit} = tuval + güvenli alan. "
            + "Bulunan tempo yanlışsa (kullanıcı BPM'i biliyor ya da vuruşlar tutmuyor) önce setTempo {media, bpm} = her vuruş komutu düzeltilmiş ızgarayı kullanır. "
            + "Önce analiz gerekir (analyze aracı); yoksa ANALYSIS_MISSING hatası gelir. Örn. 'her 2 vuruşa flaş, 9:16' = [{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"every\":2}},{\"command\":\"setPlatform\",\"args\":{\"preset\":\"reels\"}}]. "
            + "Videosuz iş: new_project empty=true. Tek Batch'te önceki komutun kimliğini kullanmak için komuta \"as\":\"c1\", sonrakilerde \"$c1\" yazın. Zamanlar milisaniye tamsayı; "
            + "hatalar {code, message, hint, path} biçimindedir ve hint düzeltmeyi söyler. Editör açıksa .vfxproj değişince kendiliğinden yeniden yüklenir.";

        // Engine nesneleri iş parçacığı güvenli değil ve aynı .vfxproj'a iki yazım yarışmamalı: araç çağrıları sırayla çalışır
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

        private static int Main()
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006)
            // net48 tuzağı: ilk okumadan ÖNCE BOM'suz UTF-8 (yoksa ilk yazımda BOM gider, istemci ilk mesajı ayrıştıramaz)
            Console.InputEncoding = new UTF8Encoding(false);
            Console.OutputEncoding = new UTF8Encoding(false);

            Stream input = Console.OpenStandardInput();
            Stream output = Console.OpenStandardOutput();
            // Önbellek kökü: VFX_CACHE_DIR verilirse çalışma kopyaları (media) ve üretilen sesler (sfx) uygulamanın gerçek
            // klasörü (%LOCALAPPDATA%\VideoEfektEditoru) yerine oraya yazılır (testler ve yalıtılmış LLM oturumları için)
            string cacheRoot = Environment.GetEnvironmentVariable("VFX_CACHE_DIR");
            if (!string.IsNullOrWhiteSpace(cacheRoot))
            {
                cacheRoot = Path.GetFullPath(cacheRoot);
                MyProject.Video.MediaImporter.CacheDirectory = Path.Combine(cacheRoot, "media");
                MyProject.Engine.Audio.Sfx.SfxFiles.CacheDirectory = Path.Combine(cacheRoot, "sfx");
            }

            // Protokol akışı yukarıda tutuldu; bundan sonra stdout'a yazan her şey (bizim kod, kütüphane, çocuk süreçler) stderr'e gider
            Console.SetOut(Console.Error);
            SetStdHandle(StdOutputHandle, GetStdHandle(StdErrorHandle));

            try
            {
                var options = new McpServerOptions
                {
                    ServerInfo = new Implementation { Name = "vfx", Title = "Video Efekt Editörü", Version = "1.0.0" },
                    ServerInstructions = Instructions,
                    Handlers = new McpServerHandlers
                    {
                        ListToolsHandler = (ctx, ct) => new ValueTask<ListToolsResult>(new ListToolsResult { Tools = BuildToolList() }),
                        CallToolHandler = (ctx, ct) => new ValueTask<CallToolResult>(CallToolAsync(ctx, ct))
                    }
                };

                Log("vfxmcp başladı (" + VfxTools.All.Count + " araç); kareler: " + VfxTools.FrameDirectory);
                var transport = new StreamServerTransport(input, output, "vfx", null);
                McpServer server = McpServer.Create(transport, options, null, null);
                server.RunAsync(CancellationToken.None).GetAwaiter().GetResult();   // stdin kapanınca biter
                Log("vfxmcp kapandı");
                return 0;
            }
            catch (Exception ex)
            {
                Log("ÖLÜMCÜL: " + ex);
                return 1;
            }
        }

        private static void Log(string message)
        {
            Console.Error.WriteLine("[vfxmcp " + DateTime.Now.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "] " + message);
        }

        private static IList<Tool> BuildToolList()
        {
            return VfxTools.All.Select(t => new Tool
            {
                Name = t.Name,
                Description = t.Description,
                InputSchema = ToElement(t.InputSchema),
                Annotations = new ToolAnnotations { ReadOnlyHint = t.ReadOnly, DestructiveHint = false, OpenWorldHint = false }
            }).ToList();
        }

        private static async Task<CallToolResult> CallToolAsync(RequestContext<CallToolRequestParams> ctx, CancellationToken ct)
        {
            string name = ctx.Params != null ? ctx.Params.Name : null;
            ToolDef def = VfxTools.All.FirstOrDefault(t => t.Name == name);
            if (def == null)
            {
                string near = ToolArgs.Closest(name, VfxTools.All.Select(t => t.Name));
                return ToResult(VfxTools.Failure(new EngineError(ErrorCodes.UnknownCommand, "Bilinmeyen araç: '" + name + "'.",
                    near != null ? "bunu mu demek istediniz: '" + near + "'?" : "geçerli araçlar: " + string.Join(", ", VfxTools.All.Select(t => t.Name)), "name")));
            }

            var args = new JObject();
            if (ctx.Params.Arguments != null)
                foreach (KeyValuePair<string, JsonElement> kv in ctx.Params.Arguments)
                    args[kv.Key] = ParseToken(kv.Value.GetRawText());

            IProgress<double> progress = ctx.Params.ProgressToken.HasValue
                ? new McpProgress(ctx.Server, ctx.Params.ProgressToken.Value, def.Name)
                : null;

            await Gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                Log(def.Name + " başladı");
                // Uzun işler (dışa aktarma) protokol döngüsünü tutmasın: iş havuz iş parçacığında, Engine nesneleri o çağrının içinde kalır
                ToolOutput output = await Task.Run(() => Run(def, args, progress, ct), CancellationToken.None).ConfigureAwait(false);
                Log(def.Name + (output.Ok ? " bitti" : " hata: " + output.Summary));
                return ToResult(output);
            }
            finally
            {
                Gate.Release();
            }
        }

        private static ToolOutput Run(ToolDef def, JObject args, IProgress<double> progress, CancellationToken ct)
        {
            try
            {
                return def.Run(new ToolArgs(args, def.InputSchema), progress, ct);
            }
            catch (ToolException ex)
            {
                return VfxTools.Failure(ex.Error);
            }
            catch (OperationCanceledException)
            {
                return VfxTools.Failure(new EngineError(ErrorCodes.Cancelled, "İşlem iptal edildi.", "yeniden başlatmak için aracı tekrar çağırın", null));
            }
            catch (Exception ex)
            {
                Log(def.Name + " beklenmeyen hata: " + ex);
                return VfxTools.Failure(new EngineError(InternalError, ex.GetType().Name + ": " + ex.Message, "ayrıntı sunucunun stderr günlüğünde", null));
            }
        }

        /// <summary>MCP sonucu: [0] bir satır insan özeti, [1] makinece okunur JSON, [2] (varsa) PNG görüntü.</summary>
        private static CallToolResult ToResult(ToolOutput o)
        {
            var content = new List<ContentBlock>
            {
                new TextContentBlock { Text = o.Summary },
                new TextContentBlock { Text = o.Json.ToString(Formatting.None) }
            };
            if (o.Png != null) content.Add(ImageContentBlock.FromBytes(o.Png, "image/png"));
            return new CallToolResult { Content = content, IsError = !o.Ok };
        }

        private static JsonElement ToElement(JObject o)
        {
            using (JsonDocument d = JsonDocument.Parse(o.ToString(Formatting.None)))
                return d.RootElement.Clone();
        }

        private static JToken ParseToken(string json)
        {
            using (var sr = new StringReader(json))
            using (var jr = new JsonTextReader(sr) { DateParseHandling = DateParseHandling.None })
                return JToken.ReadFrom(jr);
        }

        /// <summary>Engine'in 0..1 ilerlemesini MCP "notifications/progress" bildirimine çevirir; yalnız tam yüzde değişince gönderir.</summary>
        private sealed class McpProgress : IProgress<double>
        {
            private readonly McpServer _server;
            private readonly ProgressToken _token;
            private readonly string _label;
            private int _last = -1;

            public McpProgress(McpServer server, ProgressToken token, string label)
            {
                _server = server;
                _token = token;
                _label = label;
            }

            public void Report(double value)
            {
                int pct = (int)Math.Floor(Math.Max(0, Math.Min(1, value)) * 100);
                if (pct == _last) return;
                _last = pct;
                try
                {
                    // Sırayla gitsin diye bekleyerek gönderilir (en çok saniyede ~10 kez; Engine öyle raporlar)
                    // SDK'nın ProgressNotificationValue'su yalnız "init" ayarlayıcılı (C# 9); C# 7.3'te bildirimi JSON düğümü olarak kurarız
                    var payload = new JsonObject
                    {
                        ["progressToken"] = System.Text.Json.JsonSerializer.SerializeToNode(_token),
                        ["progress"] = pct,
                        ["total"] = 100,
                        ["message"] = _label + " %" + pct
                    };
                    _server.SendNotificationAsync("notifications/progress", payload, (JsonSerializerOptions)null, CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    Log("ilerleme bildirimi gönderilemedi: " + ex.Message);
                }
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetStdHandle(int nStdHandle, IntPtr hHandle);
    }
}
