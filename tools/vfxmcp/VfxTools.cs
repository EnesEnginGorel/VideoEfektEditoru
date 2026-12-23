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
    internal static partial class VfxTools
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
                    + "ve zarf (attackMs/holdMs/decayMs). addEffect komutunun 'effect' alanına buradaki 'code' yazılır. "
                    + "generators=true verilirse ÜRETİCİ KATMANLAR da (videosuz, formülle çizilen: gradient, pattern, noise, lensflare…) 'generators' listesinde döner; onlar addGenerator komutuyla eklenir.",
                InputSchema = Schema(new JObject
                {
                    ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektlerinin (.sksl) klasörü, tam yol (örn. " + DirExample + "). Verilirse o efektler 'user/<kod>' olarak eklenir."),
                    ["generators"] = Bool("true: üretici katman listesi de dönsün (kod, ad, varsayılan karışım, parametreler). Varsayılan false.")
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
                Name = "list_sfx",
                Description = "KODLA üretilen ses efektlerinin (telifsiz, tohumdan formülle) kataloğu: tür (whoosh, impact, riser, downlifter, bassdrop, glitch, shutter, swoosh_rev), "
                    + "kulağa nasıl geldiği/hangi matematik olduğu, varsayılan süre, kesmeye göre yerleşimi ve ayarları (durationMs, pitch, tone, intensity, pan: min/max/varsayılan). "
                    + "Sesler addSfx (tek ses) ve placeSfxOnCuts (her kesmeye/geçişe/işarete/vuruşa) komutlarıyla apply_commands üzerinden eklenir; vfxcli ile aynı katalog.",
                InputSchema = Schema(new JObject()),
                ReadOnly = true,
                Run = ListSfx
            },
            new ToolDef
            {
                Name = "list_music",
                Description = "KODLA üretilen arka plan müziğinin (telifsiz, örnek ses dosyası yok) kataloğu: tarzlar (phonk, trap), tempo aralıkları ve varsayılanları, ayarlar "
                    + "(bpm, key, durationMs, energy, seed) ve bölüm sırası (giriş → yükseliş → drop → ara → drop → çıkış, hepsi ölçü başında). "
                    + "Parça addMusic komutuyla apply_commands üzerinden eklenir; vuruş, bölüm ve drop anları kesin bilinir (analyze gerekmez); vfxcli ile aynı katalog.",
                InputSchema = Schema(new JObject()),
                ReadOnly = true,
                Run = ListMusic
            },
            new ToolDef
            {
                Name = "new_project",
                Description = "Videoyu içe aktarır (çalışma kopyasına çevirir, önbellekli) ve efektsiz yeni bir proje dosyası (.vfxproj) yazar. "
                    + "Sonuç videonun boyutunu, kare hızını (kesir) ve süresini (ms) verir. "
                    + "empty=true ise VİDEO VERİLMEZ: videosuz boş proje açılır (yalnız tuval + süre; varsayılan 9:16 1080x1920, 30 fps, 10000 ms); "
                    + "sonra apply_commands ile görsel/yazı/efekt eklenir, render_frame/export_video çalışır (arka plan düz siyah).",
                InputSchema = Schema(new JObject
                {
                    ["project"] = Str("Yazılacak proje dosyası, tam yol, .vfxproj uzantılı (örn. " + ProjectExample + ")."),
                    ["video"] = Str("Kaynak video, tam yol (örn. " + VideoExample + "). empty=true iken verilmez."),
                    ["force"] = Bool("Proje dosyası zaten varsa üzerine yazılsın mı (varsayılan false)."),
                    ["empty"] = Bool("true: videosuz boş proje (video verilmez). Varsayılan false."),
                    ["aspect"] = new JObject { ["type"] = "string", ["enum"] = new JArray("9:16", "16:9", "1:1", "4:5"), ["description"] = "Yalnız empty=true: hazır oran (width/height ile birlikte verilmez). Varsayılan 9:16." },
                    ["width"] = Int("Yalnız empty=true: tuval genişliği, piksel (çift sayı; height ile birlikte).", 2, 8192),
                    ["height"] = Int("Yalnız empty=true: tuval yüksekliği, piksel (çift sayı; width ile birlikte).", 2, 8192),
                    ["fps"] = Str("Yalnız empty=true: kare hızı, örn. \"30\", \"60\", \"30000/1001\" (varsayılan 30)."),
                    ["durationMs"] = Int("Yalnız empty=true: proje süresi, ms (varsayılan 10000; eklenen öğe daha geç bitiyorsa o geçerli).", 1, 3600000),
                    ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektleri klasörü, tam yol."),
                    ["cacheDir"] = Str("İsteğe bağlı: çalışma kopyalarının önbellek klasörü, tam yol (varsayılan: uygulamanın önbelleği).")
                }, "project"),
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
                    + "Zaman milisaniye tamsayı (müziğe göre: \"beat:3.5\", \"bar:4\", süre \"beats:2\"; önce analyze); yeni öğe kimlikleri createdIds'te döner. dryRun=true yalnız dener, kaydetmez. "
                    + "Büyük işler için önce NİYET komutlarını seç (tek atomik adım): placeOnBeats (her vuruşa efekt/paket), alignToBeats (vuruşa hizala), cutSilences (sessizliği kes; kesmeden önce dryRun), setPlatform (reels/tiktok/shorts/youtube/square/portrait45 + güvenli alan). Bunlar önce analiz ister.",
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
                    ["fromMs"] = Int("Kısmi render: başlangıç, proje zamanı ms (varsayılan 0). Kareler/efekt zamanı tam render'la AYNI kalır; ses de bu andan kesilir.", 0),
                    ["toMs"] = Int("Kısmi render: bitiş (dahil değil), ms (varsayılan proje sonu; süreyi aşarsa kıstırılır + uyarı). fromMs'ten büyük olmalı.", 1),
                    ["crf"] = Int("x264 kalitesi 0–51 (varsayılan 18; küçük = daha iyi/büyük dosya, 23 = x264 varsayılanı).", 0, 51),
                    ["preset"] = new JObject { ["type"] = "string", ["enum"] = new JArray("reels", "tiktok", "shorts", "youtube"), ["description"] = "Hazır çıkış ayarı. reels/tiktok/shorts: yükseklik ≤1920, crf 20, ses AAC 192k; youtube: yükseklik ≤1080, crf 18, ses AAC 192k. Hepsinde ses tepe sınırlayıcı (−1 dBFS) varsayılan AÇIK. Açıkça verilen height/crf/limiter preset'i ezer." },
                    ["limiter"] = Bool("Ses çıkışına tepe sınırlayıcı (alimiter, −1 dBFS). Varsayılan: preset verildiyse true, verilmediyse false (eski çıktı bayt bayt aynı)."),
                    ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektleri klasörü, tam yol.")
                }, "project", "out"),
                Run = ExportVideo
            },
            new ToolDef
            {
                Name = "contact_sheet",
                Description = "Birkaç anı TEK PNG'de ızgara olarak çizer (her karenin altında zaman, örn. 00:18.300) ve görüntü olarak döndürür: videoyu kare kare istemeden tek bakışta gözden geçir. "
                    + "Kareler render_frame ile aynı yoldan çizilir. 'atMs' listesi YA DA 'everyMs' ver (en çok 48 kare). PNG ayrıca %TEMP%\\vfxmcp altına kaydedilir.",
                InputSchema = Schema(new JObject
                {
                    ["project"] = Str("Proje dosyası, tam yol (örn. " + ProjectExample + ")."),
                    ["atMs"] = new JObject { ["type"] = "array", ["items"] = new JObject { ["type"] = "integer", ["minimum"] = 0 }, ["description"] = "Kare anları, ms (örn. [3000, 18300, 23000]). everyMs ile birlikte verilmez." },
                    ["everyMs"] = Int("0'dan sona kadar her N ms'de bir kare (örn. 2000). 48'den fazla kare çıkarsa hata + önerilen aralık. atMs ile birlikte verilmez.", 1),
                    ["cols"] = Int("Izgara sütun sayısı (varsayılan 3).", 1, 12),
                    ["height"] = Int("Her karenin yüksekliği, piksel (varsayılan 360, en çok 1080).", 2, MaxFrameHeight),
                    ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektleri klasörü, tam yol.")
                }, "project"),
                ReadOnly = true,
                Run = ContactSheet
            }
        }.Concat(AnalysisToolDefs()).ToList();   // G45: analyze, beats, silence, loudness, lint, moments (VfxTools.Analysis.cs)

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

        private static ToolOutput ListSfx(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            JObject o = CommandRegistry.ListSfx();
            return Success(o, ((JArray)o["kinds"]).Count + " ses efekti türü.");
        }

        private static ToolOutput ListMusic(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            JObject o = CommandRegistry.ListMusic();
            return Success(o, ((JArray)o["styles"]).Count + " müzik tarzı.");
        }

        private static ToolOutput ListEffects(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            var warnings = new List<string>();
            IEffectSource effects = OpenEffects(a, warnings);
            var catalog = JArray.Parse(EffectCatalog.ToJson(effects));
            var o = new JObject { ["effects"] = catalog, ["transitions"] = JArray.Parse(TransitionLibrary.ToJson()), ["warnings"] = new JArray(warnings) };   // G53: geçişler efektten ayrı liste
            string extra = "";
            if (a.Bool("generators", false))   // G59: istenirse üreticiler (varsayılan yanıt değişmez)
            {
                JArray generators = JArray.Parse(GeneratorLibrary.ToJson(effects));
                o["generators"] = generators;
                extra = ", " + generators.Count + " üretici";
            }
            return Success(o, catalog.Count + " efekt" + extra + (warnings.Count > 0 ? ", " + warnings.Count + " uyarı" : "") + ".");
        }

        private static ToolOutput NewProject(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            string project = a.Path("project", ".vfxproj", ProjectExample);
            bool empty = a.Bool("empty", false);
            bool force = a.Bool("force", false);
            var warnings = new List<string>();
            if (File.Exists(project) && !force)
                throw new ToolException(ErrorCodes.InvalidValue, "Proje dosyası zaten var: " + project, "üzerine yazmak için force=true verin ya da başka ad seçin", "project");
            if (empty) return NewEmptyProject(a, project);
            foreach (string emptyOnly in new[] { "aspect", "width", "height", "fps", "durationMs" })
                if (a.Raw(emptyOnly) != null)
                    throw new ToolException(ErrorCodes.InvalidValue, "'" + emptyOnly + "' yalnız empty=true ile kullanılır (video verilen projede boyut/süre videodan gelir).",
                        "videosuz proje için empty=true verin", emptyOnly);
            if (a.Raw("video") == null)
                throw new ToolException(ErrorCodes.MissingArg, "'video' verilmedi.", "kaynak videonun tam yolunu verin (örn. " + VideoExample + ") ya da videosuz proje için empty=true", "video");
            string video = a.ExistingFile("video", null, VideoExample);
            string cacheDir = a.Path("cacheDir", null, DirExample);
            IEffectSource effects = OpenEffects(a, warnings);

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

        /// <summary>C60: videosuz boş proje (vfxcli new --empty ile aynı Engine kodu).</summary>
        private static ToolOutput NewEmptyProject(ToolArgs a, string project)
        {
            if (a.Raw("video") != null)
                throw new ToolException(ErrorCodes.InvalidValue, "empty=true iken 'video' verilmez.", "videolu proje için empty'yi kaldırın", "video");
            int? width = (int?)a.Long("width", 2, 8192);
            int? height = (int?)a.Long("height", 2, 8192);
            long? duration = a.Long("durationMs", 1, 3600000);
            var errors = new List<EngineError>();
            ProjectDocument doc;
            if (!ProjectDocument.TryCreateVideoless(a.String("aspect"), width, height, a.String("fps"), duration, out doc, errors))
                return Failure(errors, "Boş proje oluşturulamadı.");
            ProjectFile.Save(project, doc);
            var o = new JObject
            {
                ["project"] = project,
                ["empty"] = true,
                ["width"] = doc.Canvas.Width,
                ["height"] = doc.Canvas.Height,
                ["fps"] = doc.Fps,
                ["durationMs"] = doc.Canvas.DurationMs,
                ["warnings"] = new JArray()
            };
            return Success(o, "Boş proje oluşturuldu: " + Path.GetFileName(project) + " (" + doc.Canvas.Width + "x" + doc.Canvas.Height + ", " + doc.Fps + " fps, " + doc.Canvas.DurationMs + " ms).");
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

            o["results"] = PerCommandResults(original, effects, commands, result);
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
        private static JArray PerCommandResults(string originalJson, IEffectSource effects, JToken commands, CommandResult batchResult)
        {
            var list = commands as JArray ?? new JArray(commands);
            // C61: Batch'te takma ad ("as" / "$ad") varsa komutlar tek tek yeniden oynatılamaz (öncekinin kimliğine bağlıdır);
            // bilgiyi Engine'in Batch çekirdeği zaten verir (CommandResult.Steps). Takma adsız Batch eski yoldan (yeniden oynatma) gider.
            if (batchResult.Steps.Count == list.Count && list.Any(c => c is JObject && ((JObject)c)["as"] != null))
            {
                var fromSteps = new JArray();
                foreach (CommandStep s in batchResult.Steps)
                {
                    var step = new JObject
                    {
                        ["index"] = s.Index,
                        ["command"] = s.Command,
                        ["createdIds"] = new JArray(s.CreatedIds),
                        ["warnings"] = new JArray(s.Warnings)
                    };
                    if (s.Alias != null) step["as"] = s.Alias;
                    fromSteps.Add(step);
                }
                return fromSteps;
            }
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
                ["warnings"] = new JArray(warnings.Concat(r.PrepareErrors.Select(e => e.ToString())).Concat(r.Warnings.Select(e => e.ToString())))   // G67: hazırlık uyarıları (modülatör analiz yok vb.)
            };
            return new ToolOutput
            {
                Ok = true,
                Json = Ok(o),
                Summary = atMs + " ms (kare " + r.FrameIndex + "), " + r.Width + "x" + r.Height + " PNG" + (r.PrepareErrors.Count > 0 ? "; " + r.PrepareErrors.Count + " efekt hatası atlandı" : "") + (r.Warnings.Count > 0 ? "; " + r.Warnings.Count + " uyarı (warnings alanı)" : "") + ".",
                Png = File.ReadAllBytes(png)
            };
        }

        /// <summary>C64: vfxcli contact-sheet ile aynı Engine kodu; PNG'yi görüntü olarak da döndürür.</summary>
        private static ToolOutput ContactSheet(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            string project = a.ExistingFile("project", ".vfxproj", ProjectExample);
            List<long> at = a.LongList("atMs", 0, long.MaxValue);
            long? every = a.Long("everyMs", 1, long.MaxValue);
            if ((at != null) == every.HasValue)
                throw new ToolException(ErrorCodes.InvalidValue, "'atMs' ve 'everyMs'ten TAM BİRİ verilmeli.", "örn. atMs [3000, 18300, 23000] ya da everyMs 2000", "atMs");
            int cols = (int)(a.Long("cols", 1, 12) ?? RenderService.ContactSheetDefaultCols);
            int height = (int)(a.Long("height", 2, MaxFrameHeight) ?? RenderService.ContactSheetDefaultHeight);
            var warnings = new List<string>();
            IEffectSource effects = OpenEffects(a, warnings);
            ProjectDocument doc = LoadProject(project, warnings);

            var times = new List<long>();
            if (at != null) times.AddRange(at);
            else
            {
                var everyErrors = new List<EngineError>();
                if (!RenderService.TryEveryTimes(doc, every.Value, times, everyErrors)) return Failure(everyErrors, "Contact sheet çizilemedi.");
            }

            string png = Path.Combine(FrameDirectory, Path.GetFileNameWithoutExtension(project) + "_sheet_"
                + string.Join("-", times.Take(6).Select(t => t.ToString(CultureInfo.InvariantCulture))) + (times.Count > 6 ? "-etc" + times.Count.ToString(CultureInfo.InvariantCulture) : "")
                + "_" + cols.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture) + "p.png");
            ContactSheetResult r = RenderService.RenderContactSheet(doc, effects, times, png, cols, height);
            if (!r.Ok) return Failure(r.Errors, "Contact sheet çizilemedi.");

            var frames = new JArray();
            foreach (ContactSheetFrame f in r.Frames) frames.Add(new JObject { ["atMs"] = f.AtMs, ["frameIndex"] = f.FrameIndex });
            var o = new JObject
            {
                ["png"] = png,
                ["frames"] = frames,
                ["width"] = r.Width,
                ["height"] = r.Height,
                ["frameWidth"] = r.FrameWidth,
                ["frameHeight"] = r.FrameHeight,
                ["cols"] = r.Cols,
                ["rows"] = r.Rows,
                ["warnings"] = new JArray(warnings.Concat(r.PrepareErrors.Select(e => e.ToString())))
            };
            return new ToolOutput
            {
                Ok = true,
                Json = Ok(o),
                Summary = r.Frames.Count + " kare, " + r.Cols + "x" + r.Rows + " ızgara, " + r.Width + "x" + r.Height + " PNG.",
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
                if (p.ShowIf != null) po["showIf"] = p.ShowIf.Text;   // G80
                ps.Add(po);
            }
            o["params"] = ps;
            o["estimate1080pMs"] = Math.Round(r.Estimated1080pMs, 1);
            o["estimate480pMs"] = Math.Round(r.Estimated480pMs, 1);
            o["weight"] = r.Weight;
            o["weightText"] = r.WeightText;
            o["passCount"] = r.PassCount;   // G67
            if (r.Warnings.Count > 0) o["warnings"] = new JArray(r.Warnings);   // G80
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
            options.FromMs = a.Long("fromMs", 0, long.MaxValue);   // C58: doğrulama (aralık/süre) Engine'de
            options.ToMs = a.Long("toMs", 1, long.MaxValue);
            // C59: kodlama ayarı / hazır / sınırlayıcı (vfxcli ile aynı Engine kodu)
            string preset = a.String("preset");
            int? crf = (int?)a.Long("crf", 0, 51);
            bool? limiter = a.Raw("limiter") != null ? (bool?)a.Bool("limiter", false) : null;
            var presetErrors = new List<EngineError>();
            var presetNotes = new List<string>();
            if (!ExportPresets.Apply(options, preset, crf, (int?)height, limiter, presetErrors, presetNotes)) return Failure(presetErrors, "Dışa aktarma başarısız.");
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
                ["warnings"] = new JArray(warnings.Concat(r.Warnings.Select(w => w.ToString())).Concat(presetNotes))
            };
            if (preset != null) o["preset"] = preset;
            if (options.FromMs.HasValue || options.ToMs.HasValue)
            {
                o["fromMs"] = options.FromMs ?? 0;
                if (options.ToMs.HasValue) o["toMs"] = options.ToMs.Value;
            }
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
