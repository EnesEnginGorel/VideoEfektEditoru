using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VfxMcp
{
    /// <summary>Bir aracın sonucu: makinece okunur JSON + bir satır insan özeti (+ render_frame'de PNG).</summary>
    internal sealed class ToolOutput
    {
        public bool Ok;
        public JObject Json;
        public string Summary;
        public byte[] Png;
    }

    /// <summary>Araç tanımı: ad + açıklama + JSON şeması (LLM'in kullanım kılavuzu) + uygulama.</summary>
    internal sealed class ToolDef
    {
        public string Name;
        public string Description;
        public JObject InputSchema;
        public bool ReadOnly;
        public Func<ToolArgs, IProgress<double>, CancellationToken, ToolOutput> Run;
    }

    /// <summary>
    /// MCP araçları. Her biri Engine'i doğrudan çağırır (vfxcli ile aynı işler, aynı JSON biçimleri; docs\MCP.md).
    /// Durum tutmaz: her çağrı projeyi diskten okur, gerekirse atomik kaydeder. Böylece açık editör ve LLM aynı dosyada buluşur.
    /// </summary>
    internal static class VfxTools
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private const int DefaultFrameHeight = 360;
        private const int MaxFrameHeight = 1080;

        private const string ProjectExample = "C:\\Videolar\\proje.vfxproj";
        private const string VideoExample = "C:\\Videolar\\klip.mp4";
        private const string OutExample = "C:\\Videolar\\cikti.mp4";
        private const string DirExample = "C:\\Videolar\\efektlerim";

        public static string FrameDirectory { get { return Path.Combine(Path.GetTempPath(), "vfxmcp"); } }

        public static readonly List<ToolDef> All = new List<ToolDef>
        {
            new ToolDef
            {
                Name = "list_commands",
                Description = "Proje komutlarının listesi: ad, açıklama ve argümanların JSON şeması. apply_commands'a vereceğin her komut buradaki "
                    + "bir ada ve şemaya uymalı. Önce bunu (ve list_effects'i) çağır.",
                InputSchema = Schema(new JObject()),
                ReadOnly = true,
                Run = ListCommands
            },
            new ToolDef
            {
                Name = "list_effects",
                Description = "Kullanılabilir efektlerin kataloğu: kod ('shake', kullanıcınınki 'user/<kod>'), ad, kategori, parametreler (min/max/varsayılan/birim) "
                    + "ve zarf (attackMs/holdMs/decayMs). addEffect komutunun 'effect' alanına buradaki 'code' yazılır.",
                InputSchema = Schema(new JObject
                {
                    ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektlerinin (.sksl) klasörü, tam yol (örn. " + DirExample + "). Verilirse o efektler 'user/<kod>' olarak eklenir.")
                }),
                ReadOnly = true,
                Run = ListEffects
            },
            new ToolDef
            {
                Name = "list_curves",
                Description = "Eğri adlarının kataloğu: ad ('outQuad', 'inOutCubic', 'outElastic', 'exp'...), aile, tür (in/out/inOut/classic/custom) ve Türkçe 'gözle ne yapar' "
                    + "açıklaması; sonda özel cubic-bezier(x1, y1, x2, y2) yazımı. Zarfın attackCurve/curve/holdCurve alanlarına ve setKeyframe 'ease' alanına bu adlar yazılır.",
                InputSchema = Schema(new JObject()),
                ReadOnly = true,
                Run = ListCurves
            },
            new ToolDef
            {
                Name = "list_text_styles",
                Description = "Hazır yazı stilleri (Altyazı, Başlık, Kelime vurgusu, Kutulu, Neon, Alt bant): ad, açıklama ve style nesnesi; ayrıca yazı tipleri (Inter, NotoSans, Anton, BebasNeue) "
                    + "ve style alanlarının adları. applyTextStyle komutunun 'style' alanına buradaki ad yazılır; kendi stilin için setTextStyle'a aynı alanlar verilir.",
                InputSchema = Schema(new JObject()),
                ReadOnly = true,
                Run = ListTextStyles
            },
            new ToolDef
            {
                Name = "new_project",
                Description = "Videoyu içe aktarır (çalışma kopyasına çevirir, önbellekli) ve efektsiz yeni bir proje dosyası (.vfxproj) yazar. "
                    + "Sonuç videonun boyutunu, kare hızını (kesir) ve süresini (ms) verir.",
                InputSchema = Schema(new JObject
                {
                    ["project"] = Str("Yazılacak proje dosyası, tam yol, .vfxproj uzantılı (örn. " + ProjectExample + ")."),
                    ["video"] = Str("Kaynak video, tam yol (örn. " + VideoExample + ")."),
                    ["force"] = Bool("Proje dosyası zaten varsa üzerine yazılsın mı (varsayılan false)."),
                    ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektleri klasörü, tam yol."),
                    ["cacheDir"] = Str("İsteğe bağlı: çalışma kopyalarının önbellek klasörü, tam yol (varsayılan: uygulamanın önbelleği).")
                }, "project", "video"),
                Run = NewProject
            },
            new ToolDef
            {
                Name = "describe_project",
                Description = "Projenin kısa metin özeti (video, efektler zaman sırasıyla, işaretler) ve öğe listesi JSON'u (id, effect, startMs, params, envelope...). "
                    + "Komut uygulamadan önce öğe kimliklerini (fx_1...) buradan öğren.",
                InputSchema = Schema(new JObject
                {
                    ["project"] = Str("Proje dosyası, tam yol (örn. " + ProjectExample + ")."),
                    ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektleri klasörü, tam yol.")
                }, "project"),
                ReadOnly = true,
                Run = DescribeProject
            },
            new ToolDef
            {
                Name = "apply_commands",
                Description = "Projeye komut uygular ve dosyayı kaydeder. 'commands' tek komut {\"command\":\"addEffect\",\"args\":{\"effect\":\"shake\",\"startMs\":3000}} "
                    + "ya da bunların dizisidir. Dizi ATOMİKTİR: biri hatalıysa hiçbiri uygulanmaz ve dosya DEĞİŞMEZ. Komut adları ve argümanları list_commands'ta. "
                    + "Zaman milisaniye tamsayı; yeni öğe kimlikleri createdIds'te döner. dryRun=true yalnız dener, kaydetmez.",
                InputSchema = Schema(new JObject
                {
                    ["project"] = Str("Proje dosyası, tam yol (örn. " + ProjectExample + ")."),
                    ["commands"] = new JObject
                    {
                        ["type"] = new JArray("object", "array"),
                        ["description"] = "Tek komut nesnesi {\"command\":\"...\",\"args\":{...}} ya da bunların dizisi (atomik)."
                    },
                    ["dryRun"] = Bool("true: komutları dener ve sonucu döndürür ama dosyaya yazmaz (varsayılan false)."),
                    ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektleri klasörü, tam yol ('user/<kod>' efektleri için gerekli).")
                }, "project", "commands"),
                Run = ApplyCommands
            },
            new ToolDef
            {
                Name = "render_frame",
                Description = "Projenin atMs anındaki karesini efektlerle çizer ve PNG GÖRÜNTÜ olarak döndürür (kareyi kendin görüp değerlendir). "
                    + "Varsayılan yükseklik 360 piksel (en çok 1080). PNG ayrıca %TEMP%\\vfxmcp altına kaydedilir.",
                InputSchema = Schema(new JObject
                {
                    ["project"] = Str("Proje dosyası, tam yol (örn. " + ProjectExample + ")."),
                    ["atMs"] = Int("Kare anı, milisaniye (0 .. video süresi-1).", 0),
                    ["height"] = Int("Görüntü yüksekliği, piksel (varsayılan 360, en çok 1080; oran korunur, büyütmez).", 2, MaxFrameHeight),
                    ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektleri klasörü, tam yol.")
                }, "project", "atMs"),
                ReadOnly = true,
                Run = RenderFrame
            },
            new ToolDef
            {
                Name = "check_effect",
                Description = "Yazdığın SkSL efekt dosyasının METNİNİ dener (biçim: docs\\EFEKT_YAZMA.md): üst bilgiyi ayrıştırır, derler, 1080p'de kare başına ms tahmini verir. "
                    + "Hatalarda 'line' senin metnindeki 1 tabanlı satırdır (0 = satıra bağlanamadı).",
                InputSchema = Schema(new JObject
                {
                    ["sksl"] = Str("Efekt dosyasının tam metni (// @effect ... üst bilgisi + SkSL kodu).")
                }, "sksl"),
                ReadOnly = true,
                Run = CheckEffect
            },
            new ToolDef
            {
                Name = "export_video",
                Description = "Tüm videoyu efektlerle mp4 olarak yazar (uzun sürebilir; ilerleme bildirimi gönderir, iptal edilebilir). "
                    + "Projede bozuk efekt varsa hiç başlamaz. İptalde yarım dosya silinir.",
                InputSchema = Schema(new JObject
                {
                    ["project"] = Str("Proje dosyası, tam yol (örn. " + ProjectExample + ")."),
                    ["out"] = Str("Çıktı videosu, tam yol, .mp4 uzantılı (örn. " + OutExample + "). Varsa üzerine yazılır."),
                    ["height"] = Int("İsteğe bağlı en çok yükseklik, piksel (örn. 720; oran korunur, büyütmez). Verilmezse videonun kendi boyutu.", 2, 4320),
                    ["audio"] = Bool("Ses eklensin mi (varsayılan true)."),
                    ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektleri klasörü, tam yol.")
                }, "project", "out"),
                Run = ExportVideo
            }
        };

        // ---------------------------------------------------------------- Araçlar

        private static ToolOutput ListCommands(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            var commands = JArray.Parse(CommandRegistry.ToJson());
            return Success(new JObject { ["commands"] = commands },
                commands.Count + " komut: " + string.Join(", ", commands.Select(c => (string)c["name"])) + ".");
        }

        private static ToolOutput ListCurves(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            JArray curves = CommandRegistry.ListCurves();
            return Success(new JObject { ["curves"] = curves }, curves.Count + " eğri (son satır: özel cubic-bezier yazımı).");
        }

        private static ToolOutput ListTextStyles(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            JObject o = CommandRegistry.ListTextStyles();
            return Success(o, ((JArray)o["styles"]).Count + " hazır yazı stili, " + ((JArray)o["fonts"]).Count + " yazı tipi.");
        }

        private static ToolOutput ListEffects(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            var warnings = new List<string>();
            IEffectSource effects = OpenEffects(a, warnings);
            var catalog = JArray.Parse(EffectCatalog.ToJson(effects));
            var o = new JObject { ["effects"] = catalog, ["warnings"] = new JArray(warnings) };
            return Success(o, catalog.Count + " efekt" + (warnings.Count > 0 ? ", " + warnings.Count + " uyarı" : "") + ".");
        }

        private static ToolOutput NewProject(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            string project = a.Path("project", ".vfxproj", ProjectExample);
            string video = a.ExistingFile("video", null, VideoExample);
            bool force = a.Bool("force", false);
            string cacheDir = a.Path("cacheDir", null, DirExample);
            var warnings = new List<string>();
            IEffectSource effects = OpenEffects(a, warnings);
            if (File.Exists(project) && !force)
                throw new ToolException(ErrorCodes.InvalidValue, "Proje dosyası zaten var: " + project, "üzerine yazmak için force=true verin ya da başka ad seçin", "project");

            string previousCache = MediaImporter.CacheDirectory;
            ImportResult r;
            try
            {
                if (cacheDir != null) MediaImporter.CacheDirectory = cacheDir;
                r = MediaImporter.Import(video, progress, ct);
            }
            finally
            {
                MediaImporter.CacheDirectory = previousCache;
            }

            VideoInfo info = r.WorkingInfo;
            var media = new JObject
            {
                ["workingCopyPath"] = r.WorkingCopyPath,
                ["fromCache"] = r.FromCache,
                ["width"] = info.DisplayWidth,
                ["height"] = info.DisplayHeight,
                ["fps"] = info.Fps.ToString(),
                ["durationMs"] = (long)Math.Round(info.Duration.TotalMilliseconds),
                ["hasAudio"] = info.HasAudio
            };

            var session = new EditorSession(ProjectDocument.CreateEmpty(info.Fps), effects);
            var args = new JObject
            {
                ["path"] = media["workingCopyPath"],
                ["sourcePath"] = video,   // orijinal video: çalışma kopyası silinirse editör buradan yeniden içe aktarır
                ["fps"] = media["fps"],
                ["durationMs"] = media["durationMs"],
                ["width"] = media["width"],
                ["height"] = media["height"]
            };
            CommandResult cr = session.Execute("setMedia", args);
            if (!cr.Ok) return Failure(cr.Errors, "Proje oluşturulamadı.");
            ProjectFile.Save(project, session.Document);

            media["project"] = project;
            media["warnings"] = new JArray(warnings);
            return Success(media, "Proje oluşturuldu: " + Path.GetFileName(project) + " (" + media["width"] + "x" + media["height"] + ", "
                + media["fps"] + " fps, " + media["durationMs"] + " ms).");
        }

        private static ToolOutput DescribeProject(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            string project = a.ExistingFile("project", ".vfxproj", ProjectExample);
            var warnings = new List<string>();
            IEffectSource effects = OpenEffects(a, warnings);
            ProjectDocument doc = LoadProject(project, warnings);
            var session = new EditorSession(doc, effects);
            JObject o = ProjectJson(session.Document);
            o["summary"] = session.DescribeProject();
            o["warnings"] = new JArray(warnings);
            int count = ((JArray)o["items"]).Count;
            return Success(o, Path.GetFileName(project) + ": " + count + " efekt öğesi, " + ((JArray)o["markers"]).Count + " işaret.");
        }

        private static ToolOutput ApplyCommands(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            string project = a.ExistingFile("project", ".vfxproj", ProjectExample);
            bool dryRun = a.Bool("dryRun", false);
            JToken commands = a.Raw("commands");
            // Bazı istemciler JSON'u metin olarak gönderir: metinse çöz
            if (commands.Type == JTokenType.String)
            {
                try { commands = JToken.Parse((string)commands); }
                catch (JsonReaderException ex)
                {
                    throw new ToolException(ErrorCodes.InvalidJson, "'commands' metni geçerli JSON değil: " + ex.Message,
                        "nesne ya da dizi olarak verin: {\"command\":\"addEffect\",\"args\":{\"effect\":\"shake\",\"startMs\":1000}}", "commands");
                }
            }
            if (commands.Type != JTokenType.Object && commands.Type != JTokenType.Array)
                throw new ToolException(ErrorCodes.BadType, "'commands' nesne ya da dizi olmalı.",
                    "örn. [{\"command\":\"addEffect\",\"args\":{\"effect\":\"shake\",\"startMs\":1000}}]", "commands");

            var warnings = new List<string>();
            IEffectSource effects = OpenEffects(a, warnings);
            ProjectDocument doc = LoadProject(project, warnings);
            string original = doc.ToJson();

            var session = new EditorSession(doc, effects);
            CommandResult result = session.Execute(commands.ToString(Formatting.None));   // dizi = atomik Batch

            var o = JObject.Parse(result.ToJson());
            o["dryRun"] = dryRun;
            o["saved"] = false;
            foreach (string w in warnings) ((JArray)o["warnings"]).Add(w);
            if (!result.Ok)
            {
                o["ok"] = false;
                return new ToolOutput
                {
                    Ok = false,
                    Json = o,
                    Summary = "Komutlar uygulanmadı (" + result.Errors.Count + " hata); proje dosyası değişmedi. İlk hata: " + result.Errors[0]
                };
            }

            o["results"] = PerCommandResults(original, effects, commands);
            if (!dryRun)
            {
                ProjectFile.Save(project, session.Document);   // atomik kayıt
                o["saved"] = true;
            }
            o["summary"] = session.DescribeProject();
            int n = commands.Type == JTokenType.Array ? ((JArray)commands).Count : 1;
            return Success(o, n + " komut " + (dryRun ? "denendi (kaydedilmedi)" : "uygulandı ve kaydedildi")
                + (result.CreatedIds.Count > 0 ? "; yeni kimlikler: " + string.Join(", ", result.CreatedIds) : "") + ".");
        }

        /// <summary>
        /// Batch tek sonuç döndürür; LLM hangi kimliğin hangi komuttan geldiğini görsün diye komutları aynı başlangıç
        /// belgesinde TEK TEK yeniden oynatır (yalnız bilgi; kaydedilen belge atomik Batch'inkidir, kimlik sayaçları aynıdır).
        /// </summary>
        private static JArray PerCommandResults(string originalJson, IEffectSource effects, JToken commands)
        {
            var list = commands as JArray ?? new JArray(commands);
            var replay = new EditorSession(ProjectDocument.Parse(originalJson).Document, effects);
            var arr = new JArray();
            for (int i = 0; i < list.Count; i++)
            {
                CommandResult r = replay.Execute(list[i].ToString(Formatting.None));
                arr.Add(new JObject
                {
                    ["index"] = i,
                    ["command"] = list[i]["command"],
                    ["createdIds"] = new JArray(r.CreatedIds),
                    ["warnings"] = new JArray(r.Warnings)
                });
            }
            return arr;
        }

        private static ToolOutput RenderFrame(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            string project = a.ExistingFile("project", ".vfxproj", ProjectExample);
            long atMs = a.Long("atMs", 0, long.MaxValue).Value;
            int height = (int)(a.Long("height", 2, MaxFrameHeight) ?? DefaultFrameHeight);
            var warnings = new List<string>();
            IEffectSource effects = OpenEffects(a, warnings);
            ProjectDocument doc = LoadProject(project, warnings);

            string png = Path.Combine(FrameDirectory,
                Path.GetFileNameWithoutExtension(project) + "_" + atMs.ToString(CultureInfo.InvariantCulture) + "ms_" + height.ToString(CultureInfo.InvariantCulture) + "p.png");
            RenderFrameResult r = RenderService.RenderFrameToPng(doc, effects, atMs, png, height);
            if (!r.Ok) return Failure(r.Errors, "Kare çizilemedi.");

            var o = new JObject
            {
                ["png"] = png,
                ["atMs"] = atMs,
                ["frameIndex"] = r.FrameIndex,
                ["width"] = r.Width,
                ["height"] = r.Height,
                ["warnings"] = new JArray(warnings.Concat(r.PrepareErrors.Select(e => e.ToString())))
            };
            return new ToolOutput
            {
                Ok = true,
                Json = Ok(o),
                Summary = atMs + " ms (kare " + r.FrameIndex + "), " + r.Width + "x" + r.Height + " PNG" + (r.PrepareErrors.Count > 0 ? "; " + r.PrepareErrors.Count + " efekt hatası atlandı" : "") + ".",
                Png = File.ReadAllBytes(png)
            };
        }

        /// <summary>vfxcli check-effect ile aynı JSON (docs\VFXCLI.md).</summary>
        private static ToolOutput CheckEffect(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            string sksl = a.String("sksl");
            EffectTrialResult r = EffectTrial.Check(sksl);
            var o = new JObject { ["ok"] = r.Ok };
            if (!r.Ok)
            {
                var errors = new JArray();
                foreach (EffectProblem p in r.Problems)
                {
                    errors.Add(new JObject
                    {
                        ["code"] = p.Kind == "compile" ? "COMPILE_ERROR" : "INVALID_EFFECT_FILE",
                        ["line"] = p.Line,
                        ["message"] = p.Message,
                        ["hint"] = "docs\\EFEKT_YAZMA.md §9"
                    });
                }
                o["errors"] = errors;
                return new ToolOutput { Ok = false, Json = o, Summary = "Efekt geçersiz: " + r.Problems[0] };
            }

            o["code"] = r.Descriptor.Meta.Code;
            o["name"] = r.Descriptor.Meta.Name;
            var ps = new JArray();
            foreach (MyProject.Effects.EffectParam p in r.Descriptor.Params)
            {
                var po = new JObject { ["name"] = p.Name, ["label"] = p.Label };
                if (p.Type == "color") po["default"] = p.DefaultColor;
                else
                {
                    po["min"] = p.Min;
                    po["max"] = p.Max;
                    po["default"] = p.Default;
                    if (p.Unit != null) po["unit"] = p.Unit;
                }
                ps.Add(po);
            }
            o["params"] = ps;
            o["estimate1080pMs"] = Math.Round(r.Estimated1080pMs, 1);
            o["estimate480pMs"] = Math.Round(r.Estimated480pMs, 1);
            o["weight"] = r.Weight;
            o["weightText"] = r.WeightText;
            return new ToolOutput { Ok = true, Json = o, Summary = "Efekt geçerli: " + r.Descriptor.Meta.Code + " (" + r.Weight + ")." };
        }

        private static ToolOutput ExportVideo(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            string project = a.ExistingFile("project", ".vfxproj", ProjectExample);
            string outPath = a.Path("out", ".mp4", OutExample);
            long? height = a.Long("height", 2, 4320);
            bool audio = a.Bool("audio", true);
            var warnings = new List<string>();
            IEffectSource effects = OpenEffects(a, warnings);
            ProjectDocument doc = LoadProject(project, warnings);

            var options = new ExportOptions { OutputPath = outPath, MaxHeight = (int?)height, IncludeAudio = audio };
            ExportResult r;
            try
            {
                r = RenderService.Export(doc, effects, options, progress, ct);
            }
            catch (OperationCanceledException)
            {
                // FrameWriter yarım dosyayı kendisi siler (Dispose); ffmpeg süreçleri kapanmıştır
                throw new ToolException(ErrorCodes.Cancelled, "Dışa aktarma iptal edildi; yarım çıktı dosyası silindi.", "yeniden başlatmak için aracı tekrar çağırın", null);
            }
            if (!r.Ok) return Failure(r.Errors.Concat(r.PrepareErrors).ToList(), "Dışa aktarma başarısız.");

            var o = new JObject
            {
                ["out"] = outPath,
                ["framesWritten"] = r.FramesWritten,
                ["elapsedMs"] = (long)r.Elapsed.TotalMilliseconds,
                ["framesPerSecond"] = Math.Round(r.FramesPerSecond, 1),
                ["warnings"] = new JArray(warnings)
            };
            return Success(o, Path.GetFileName(outPath) + " yazıldı: " + r.FramesWritten + " kare, " + Math.Round(r.Elapsed.TotalSeconds, 1).ToString(CultureInfo.InvariantCulture) + " sn.");
        }

        // ---------------------------------------------------------------- Yardımcılar

        /// <summary>Yerleşik efektler + (varsa) effectsDir klasöründeki kullanıcı efektleri; atlanan dosyalar uyarı olur.</summary>
        private static IEffectSource OpenEffects(ToolArgs a, List<string> warnings)
        {
            var builtIn = new BuiltInEffectSource();
            string dir = a.ExistingDirectory("effectsDir", DirExample);
            if (dir == null) return builtIn;
            var user = new DirectoryEffectSource(dir);
            foreach (string err in user.LoadErrors) warnings.Add("efekt dosyası atlandı — " + err);
            return new CompositeEffectSource(builtIn, user);
        }

        private static ProjectDocument LoadProject(string path, List<string> warnings)
        {
            ProjectLoadResult r = ProjectFile.Load(path);
            warnings.AddRange(r.Warnings);
            if (r.Success) return r.Document;
            EngineError first = r.Errors.Count > 0 ? r.Errors[0] : new EngineError(ErrorCodes.InvalidJson, "Proje okunamadı: " + path, null, "project");
            throw new ToolException(first.Code, first.Message, first.Hint, first.Path ?? "project");
        }

        /// <summary>Belgenin LLM'e gösterilen JSON'u: medya, kare hızı, tüm efekt öğeleri (zincir sırasıyla) ve işaretler.</summary>
        private static JObject ProjectJson(ProjectDocument doc)
        {
            JObject full = JObject.Parse(doc.ToJson());
            var items = new JArray();
            foreach (JToken t in (JArray)full["tracks"] ?? new JArray())
            {
                if ((string)t["kind"] != "effects") continue;   // klipler/yazılar karışmasın: yalnız efekt öğeleri
                foreach (JToken i in (JArray)t["items"] ?? new JArray())
                    items.Add(i);
            }
            return new JObject
            {
                ["fps"] = full["fps"],
                ["media"] = full["media"],
                ["items"] = items,
                ["markers"] = full["markers"] ?? new JArray()
            };
        }

        private static JObject Ok(JObject o)
        {
            var r = new JObject { ["ok"] = true };
            foreach (JProperty p in o.Properties()) if (p.Name != "ok") r[p.Name] = p.Value;
            return r;
        }

        private static ToolOutput Success(JObject o, string summary)
        {
            return new ToolOutput { Ok = true, Json = Ok(o), Summary = summary };
        }

        private static ToolOutput Failure(List<EngineError> errors, string summary)
        {
            var arr = new JArray();
            foreach (EngineError e in errors) arr.Add(e.ToJObject());
            return new ToolOutput
            {
                Ok = false,
                Json = new JObject { ["ok"] = false, ["errors"] = arr },
                Summary = summary + (errors.Count > 0 ? " " + errors[0] : "")
            };
        }

        public static ToolOutput Failure(EngineError error)
        {
            return Failure(new List<EngineError> { error }, "Araç başarısız:");
        }

        // ---------------------------------------------------------------- Şema yardımcıları

        private static JObject Schema(JObject properties, params string[] required)
        {
            var s = new JObject { ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false };
            if (required.Length > 0) s["required"] = new JArray(required);
            return s;
        }

        private static JObject Str(string description) { return new JObject { ["type"] = "string", ["description"] = description }; }
        private static JObject Bool(string description) { return new JObject { ["type"] = "boolean", ["description"] = description }; }

        private static JObject Int(string description, long min, long? max = null)
        {
            var o = new JObject { ["type"] = "integer", ["description"] = description, ["minimum"] = min };
            if (max.HasValue) o["maximum"] = max.Value;
            return o;
        }
    }
}
