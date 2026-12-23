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

namespace VfxCli
{
    /// <summary>Komut satırı kullanım hatası (çıkış kodu 2).</summary>
    internal sealed class UsageException : Exception
    {
        public string Hint { get; private set; }
        public UsageException(string message, string hint = null) : base(message) { Hint = hint; }
    }

    /// <summary>
    /// vfxcli: proje belgesini komut satırından yönetir ve görüntü üretir (docs\VFXCLI.md).
    /// stdout = makine çıktısı (JSON), stderr = ilerleme ve uyarılar.
    /// Çıkış kodu: 0 başarı, 1 komut/doğrulama hatası, 2 kullanım hatası.
    /// </summary>
    internal static partial class Program
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private static readonly string[][] Help =
        {
            new[] { "commands", "                                   Proje komutlarının listesi (ad, açıklama, argüman şeması) — JSON" },
            new[] { "catalog", "                                    Kullanılabilir efektler ve parametreleri — JSON (--transitions: {effects, transitions}; --generators: üreticiler de)" },
            new[] { "describe-effect <kod>", "                       Tek bir efektin, geçişin ya da üreticinin tanımı (parametreler, tutamak, stil) — JSON" },
            new[] { "curves", "                                     Eğri adları (zarf yükseliş/tutma/sönüm + keyframe 'ease'): ad, aile, tür, açıklama — JSON" },
            new[] { "text-styles", "                                Hazır yazı stilleri (Altyazı, Başlık, Kelime vurgusu…), yazı tipleri ve stil alanları — JSON"  },
            new[] { "check-effect <dosya.sksl>", "                  Yazdığın efekti ayrıştırır, derler, ne kadar ağır olduğunu ölçer — JSON" },
            new[] { "import <video>", "                             Videoyu çalışma kopyasına çevirir (önbellekli)" },
            new[] { "new <proje.vfxproj> <video> [--force]", "      Videoyu içe aktarıp boş proje oluşturur" },
            new[] { "new <proje.vfxproj> --empty [--aspect 9:16|16:9|1:1|4:5] [--width W --height H] [--fps 30] [--duration-ms 10000] [--force]", " Videosuz boş proje (varsayılan 9:16, 1080x1920, 30 fps, 10000 ms)" },
            new[] { "apply <proje> <komut.json|-> [--dry-run]", "   Komut(lar)ı uygular ve projeyi kaydeder (- = stdin)" },
            new[] { "describe <proje>", "                           Projenin kısa metin özeti" },
            new[] { "frame <proje> --at <ms> --out <png> [--height N]", " Tek kareyi efektlerle PNG yazar" },
            new[] { "contact-sheet <proje> --at <ms,ms,...> | --every <ms> --out <png> [--cols 3] [--height 360]", " Birkaç anı tek PNG'de ızgara + zaman yazısıyla gösterir (en çok 48 kare)" },
            new[] { "render <proje> --out <mp4> [--height N] [--no-audio] [--gpu]", " Tüm videoyu efektlerle mp4 yazar (--gpu: GPU varsa GPU'da çiz; varsayılan CPU, belirlenimli)" },
            new[] { "render <proje> --out <mp4|gif> --from <ms> --to <ms>", " Yalnız [from, to) aralığını yazar (ikisi de isteğe bağlı: from yoksa 0, to yoksa sona kadar; ses de kesilir)" },
            new[] { "render <proje> --out <mp4> [--crf 0-51] [--preset reels|tiktok|youtube] [--limiter on|off]", " Kodlama kalitesi, hazır çıkış ayarı, ses tepe sınırlayıcı (preset verilince varsayılan on)" },
            new[] { "render <proje> --out <x.gif> [--fps 15] [--width 480]", " Tüm videoyu efektlerle GIF yazar (sessiz)" },
            new[] { "scenes <video|proje> [--threshold 0.4] [--json]", "  Sahne kesmelerini bulur" },
            new[] { "scenes <proje> --add-markers [--label kesme]", "      Her kesmeye işaret koyar (tek adım, kaydeder)" },
            new[] { "scenes <proje> --place <efekt> [--offset-ms -40]", "   Her kesmeye efekt koyar (tek adım, kaydeder)" },
            new[] { "analyze <video|proje> [--force] [--score]", "                   Sesi/görüntüyü bir kez analiz eder (vuruş, sessizlik, ses yüksekliği, sahne kesmesi) → analysis.json yolu + özet; --score: an puanı (netlik, pozlama, hareket)" },
            new[] { "beats <video|proje> [--json] [--min-strength 0.3] [--accents-only] [--every 1|2|4] [--media md_2]", " Müziğin vuruşları (BPM, güven, vuruş listesi; projede PROJE zamanında)" },
            new[] { "beats <proje> --cuts [--json] [--media md_2]", " Kesim–vuruş raporu: her kesmenin en yakın vuruşa sapması (ms), 70 ms içindekilerin oranı, medyan, en kötü 5" },
            new[] { "beats <proje> --add-markers [--label vuruş]  |  --place <efekt> [--offset-ms -40] [--every 2|4]", " Vuruşlara işaret / efekt koyar (tek adım, kaydeder; güven < 0.3 ise durur: --min-confidence)" },
            new[] { "structure <video|proje> [--json] [--add-markers] [--media md_2]", " Müziğin yapısı: bölümler (intro/build/drop/break/outro/verse) + drop anları; --add-markers (proje) bölüm başlarına/drop'lara işaret koyar (tek adım, kaydeder)" },
            new[] { "silence <video|proje> [--threshold-db -35] [--min-ms 400] [--json]", " Sessiz aralıklar (yalnız öneri; kesme UYGULANMAZ)" },
            new[] { "loudness <video|proje>", "                  Ses yüksekliği: entegre LUFS, LRA, gerçek tepe dBTP, 1 sn'lik seri, en yüksek an — JSON" },
            new[] { "lint <proje> [--fast] [--json]", "           Proje denetimi (art arda efekt, strobe riski, boşluk, siyah ilk kare, donmuş görüntü, ses seviyesi); error varsa çıkış 1" },
            new[] { "moments <proje> [--count 6] [--sheet out.png]", " En önemli N an (güçlü vuruş, sahne kesmesi, en yüksek ses, efekt başlangıcı) + isteğe bağlı contact sheet" },
            new[] { "keycolor <proje> --clip cl_1 [--at 1500]", " Klibin efektsiz karesinin kenar şeridinden zemin rengini tahmin eder (renk anahtarı için) → JSON {color, coverage, confidence, warning?}" },
            new[] { "sfx list", "                                   Kodla üretilen ses efektleri kataloğu (tür, ne duyulur/hangi matematik, ayarlar) — JSON" },
            new[] { "sfx render <tür> --out x.wav [--seed N] [--param ad=değer ...]", " Bir ses efektini WAV'a yazar (dinlemek için); ayarlar: durationMs, pitch, tone, intensity, pan" },
            new[] { "music list", "                                 Kodla üretilen müzik kataloğu (tarzlar, tempo aralıkları, ayarlar) — JSON" },
            new[] { "music render <phonk|trap> --out x.wav [--seed N] [--bpm N] [--key Am] [--durationMs N] [--energy 0..1]", " Bir parçayı WAV'a yazar (yanına kesin vuruş/bölüm analizi de)" },
            new[] { "help", "                                       Bu liste" }
        };

        private static readonly string[] Commands = { "commands", "catalog", "curves", "text-styles", "check-effect", "import", "new", "apply", "describe", "frame", "contact-sheet", "render", "scenes",
            "analyze", "beats", "structure", "silence", "loudness", "lint", "moments", "keycolor", "describe-effect", "sfx", "music", "help" };

        private static int Main(string[] argv)
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006)
            Console.OutputEncoding = Utf8NoBom;
            try
            {
                if (argv.Length == 0) { WriteUsage(Console.Error); return 2; }
                string sub = argv[0];
                if (sub == "help" || sub == "--help" || sub == "-h" || sub == "/?") { WriteUsage(Console.Out); return 0; }

                string known = Commands.FirstOrDefault(c => c == sub);
                if (known == null)
                {
                    string near = Closest(sub, Commands);
                    throw new UsageException("Bilinmeyen alt komut: '" + sub + "'.",
                        near != null ? "bunu mu demek istediniz: '" + near + "'?" : "geçerli alt komutlar: " + string.Join(", ", Commands));
                }

                var rest = argv.Skip(1).ToArray();
                switch (sub)
                {
                    case "commands": return CmdCommands(Parse(rest, 0, 0));
                    case "catalog": return CmdCatalog(Parse(rest, 0, 0, "transitions", "generators"));
                    case "describe-effect": return CmdDescribeEffect(Parse(rest, 1, 1));
                    case "curves": return CmdCurves(Parse(rest, 0, 0));
                    case "text-styles": return CmdTextStyles(Parse(rest, 0, 0));
                    case "check-effect": return CmdCheckEffect(Parse(rest, 1, 1));
                    case "import": return CmdImport(Parse(rest, 1, 1));
                    case "new": return CmdNew(Parse(rest, 1, 2, "force", "empty"));
                    case "apply": return CmdApply(Parse(rest, 2, 2, "dry-run"));
                    case "describe": return CmdDescribe(Parse(rest, 1, 1));
                    case "frame": return CmdFrame(Parse(rest, 1, 1));
                    case "contact-sheet": return CmdContactSheet(Parse(rest, 1, 1));
                    case "render": return CmdRender(Parse(rest, 1, 1, "no-audio", "gpu"));
                    case "scenes": return CmdScenes(Parse(rest, 1, 1, "json", "add-markers"));
                    case "analyze": return CmdAnalyze(Parse(rest, 1, 1, "force", "score"));
                    case "beats": return CmdBeats(Parse(rest, 1, 1, "json", "add-markers", "accents-only", "cuts"));
                    case "structure": return CmdStructure(Parse(rest, 1, 1, "json", "add-markers"));
                    case "silence": return CmdSilence(Parse(rest, 1, 1, "json"));
                    case "loudness": return CmdLoudness(Parse(rest, 1, 1));
                    case "lint": return CmdLint(Parse(rest, 1, 1, "json", "fast"));
                    case "moments": return CmdMoments(Parse(rest, 1, 1));
                    case "keycolor": return CmdKeyColor(Parse(rest, 1, 1));
                    case "sfx": return CmdSfx(rest);
                    case "music": return CmdMusic(rest);
                    default: return 2;
                }
            }
            catch (UsageException ex)
            {
                Console.Error.WriteLine("Kullanım hatası: " + ex.Message + (ex.Hint != null ? " (" + ex.Hint + ")" : ""));
                Console.Error.WriteLine("Alt komutların listesi için: vfxcli help");
                WriteErrors(new List<EngineError> { new EngineError("USAGE", ex.Message, ex.Hint, null) });
                return 2;
            }
            catch (Exception ex)
            {
                WriteErrors(new List<EngineError> { new EngineError(ErrorCodes.RenderFailed, ex.GetType().Name + ": " + ex.Message, "ayrıntı için stderr'e bakın", null) });
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        // ---------------------------------------------------------------- Alt komutlar

        private static int CmdCommands(Args a)
        {
            Console.Out.WriteLine(CommandRegistry.ToJson());
            return 0;
        }

        /// <summary>Eğri kataloğu (listCurves sorgusu): LLM/kullanıcı zarf ve keyframe eğri adlarını buradan öğrenir.</summary>
        private static int CmdCurves(Args a)
        {
            Console.Out.WriteLine(CommandRegistry.ListCurvesJson());
            return 0;
        }

        /// <summary>G44: hazır yazı stilleri sorgusu (listTextStyles): applyTextStyle'ın adları ve style alanları.</summary>
        private static int CmdTextStyles(Args a)
        {
            Console.Out.WriteLine(CommandRegistry.ListTextStylesJson());
            return 0;
        }

        private static int CmdCatalog(Args a)
        {
            IEffectSource source = OpenEffects(a);
            string effects = EffectCatalog.ToJson(source);
            if (a.Flags.Contains("transitions") || a.Flags.Contains("generators"))
            {
                // G53/G59: --transitions / --generators → {"effects":[…],"transitions":[…],"generators":[…]} (varsayılan çıktı değişmez: yalnız efekt dizisi)
                var o = new Newtonsoft.Json.Linq.JObject { ["effects"] = Newtonsoft.Json.Linq.JArray.Parse(effects) };
                if (a.Flags.Contains("transitions")) o["transitions"] = Newtonsoft.Json.Linq.JArray.Parse(TransitionLibrary.ToJson());
                if (a.Flags.Contains("generators")) o["generators"] = Newtonsoft.Json.Linq.JArray.Parse(GeneratorLibrary.ToJson(source));
                Console.Out.WriteLine(o.ToString(Newtonsoft.Json.Formatting.Indented));
                return 0;
            }
            Console.Out.WriteLine(effects);
            return 0;
        }

        /// <summary>G59: tek tanım — efekt (yerleşik ya da --effects-dir), geçiş ya da üretici. Kodu bulunamazsa en yakın ad önerilir.</summary>
        private static int CmdDescribeEffect(Args a)
        {
            string code = a.Positional[0];
            IEffectSource source = OpenEffects(a);
            MyProject.Effects.EffectDescriptor d = source.Resolve(code) ?? TransitionLibrary.Resolve(code) ?? GeneratorLibrary.Resolve(code);
            if (d == null)
            {
                var all = source.Codes.Concat(TransitionLibrary.Codes).Concat(GeneratorLibrary.Codes).ToList();
                string near = Closest(code, all);
                return Fail(ErrorCodes.UnknownEffect, "'" + code + "' adlı efekt, geçiş ya da üretici yok.",
                    near != null ? "bunu mu demek istediniz: '" + near + "'?" : "listeler: vfxcli catalog --transitions --generators", "code");
            }
            var o = JObject.Parse(d.ToJson());
            o["code"] = code;
            Console.Out.WriteLine(o.ToString(Formatting.Indented));
            return 0;
        }

        /// <summary>
        /// Kullanıcının yazdığı tek .sksl dosyasını dener (uygulamadaki Shader editörünün Derle düğmesiyle aynı kod: EffectTrial).
        /// Çıkış: 0 geçerli, 1 hatalı efekt, 2 kullanım hatası (dosya yok).
        /// </summary>
        private static int CmdCheckEffect(Args a)
        {
            string path = a.Positional[0];
            if (!File.Exists(path))
                throw new UsageException("Efekt dosyası bulunamadı: " + path, "yolu kontrol edin (örn. vfxcli check-effect efektlerim\\benim_efektim.sksl)");

            EffectTrialResult r = EffectTrial.Check(File.ReadAllText(path, Utf8NoBom));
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
                Console.Out.WriteLine(o.ToString(Formatting.Indented));
                return 1;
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
            if (r.Warnings.Count > 0) o["warnings"] = new JArray(r.Warnings);   // G80
            if (r.Note != null)
            {
                // G76: geçiş/üretici dosyası: ağırlık ölçülmez (efekt gibi tek girdisi yok); yığın izi yerine açıklama
                o["kind"] = r.Kind;
                o["note"] = r.Note;
                Console.Out.WriteLine(o.ToString(Formatting.Indented));
                return 0;
            }
            o["estimate1080pMs"] = Math.Round(r.Estimated1080pMs, 1);
            o["estimate480pMs"] = Math.Round(r.Estimated480pMs, 1);
            o["weight"] = r.Weight;
            o["weightText"] = r.WeightText;
            o["passCount"] = r.PassCount;   // G67: çok geçişli efektte geçiş sayısı (tek geçişli = 1)
            Console.Out.WriteLine(o.ToString(Formatting.Indented));
            return 0;
        }

        private static int CmdImport(Args a)
        {
            ApplyCacheDir(a);
            string video = a.Positional[0];
            if (!File.Exists(video)) return Fail(ErrorCodes.NotFound, "Video dosyası bulunamadı: " + video, "yolu kontrol edin", "video");

            ImportResult r;
            if (!TryImport(video, out r)) return 1;
            JObject o = ImportJson(r);
            o["ok"] = true;
            Console.Out.WriteLine(o.ToString(Formatting.Indented));
            return 0;
        }

        /// <summary>C60: new --empty — video verilmeden, yalnız tuval + süreyle proje açar.</summary>
        private static int CmdNewEmpty(Args a)
        {
            if (a.Positional.Count != 1)
                throw new UsageException("--empty ile video verilmez: yalnız proje yolu.", "örnek: vfxcli new proje.vfxproj --empty --aspect 9:16 --duration-ms 15000");
            string project = a.Positional[0];
            if (File.Exists(project) && !a.Flags.Contains("force"))
                return Fail(ErrorCodes.InvalidValue, "Proje dosyası zaten var: " + project, "üzerine yazmak için --force ekleyin", "project");

            int? width = a.Has("width") ? (int?)ParseInt(a.Options["width"], "--width", "1080") : null;
            int? height = a.Has("height") ? (int?)ParseInt(a.Options["height"], "--height", "1920") : null;
            long? duration = a.Has("duration-ms") ? (long?)ParseLong(a.Options["duration-ms"], "--duration-ms", "15000") : null;
            var errors = new List<EngineError>();
            ProjectDocument doc;
            if (!ProjectDocument.TryCreateVideoless(a.Has("aspect") ? a.Options["aspect"] : null, width, height, a.Has("fps") ? a.Options["fps"] : null, duration, out doc, errors))
            {
                WriteErrors(errors);
                return 1;
            }
            ProjectFile.Save(project, doc);
            var o = new JObject
            {
                ["ok"] = true,
                ["project"] = Path.GetFullPath(project),
                ["empty"] = true,
                ["width"] = doc.Canvas.Width,
                ["height"] = doc.Canvas.Height,
                ["fps"] = doc.Fps,
                ["durationMs"] = doc.Canvas.DurationMs,
                ["warnings"] = new JArray()
            };
            Console.Out.WriteLine(o.ToString(Formatting.Indented));
            return 0;
        }

        private static int CmdNew(Args a)
        {
            bool empty = a.Flags.Contains("empty");
            if (empty) return CmdNewEmpty(a);
            foreach (string only in new[] { "aspect", "duration-ms", "width", "height", "fps" })
                if (a.Has(only))
                    throw new UsageException("--" + only + " yalnız --empty ile kullanılır (video verilen projede boyut/süre videodan gelir).",
                        "örnek: vfxcli new proje.vfxproj --empty --" + only + " " + (only == "aspect" ? "9:16" : only == "duration-ms" ? "15000" : only == "fps" ? "30" : "1080"));
            if (a.Positional.Count != 2)
                throw new UsageException("Video verilmedi: 'new' proje yolu ve video ister.", "örnek: vfxcli new proje.vfxproj klip.mp4  (videosuz proje için: vfxcli new proje.vfxproj --empty)");
            ApplyCacheDir(a);
            string project = a.Positional[0];
            string video = a.Positional[1];
            IEffectSource effects = OpenEffects(a);
            if (File.Exists(project) && !a.Flags.Contains("force"))
                return Fail(ErrorCodes.InvalidValue, "Proje dosyası zaten var: " + project, "üzerine yazmak için --force ekleyin", "project");
            if (!File.Exists(video)) return Fail(ErrorCodes.NotFound, "Video dosyası bulunamadı: " + video, "yolu kontrol edin", "video");

            ImportResult r;
            if (!TryImport(video, out r)) return 1;
            JObject media = ImportJson(r);

            var session = new EditorSession(ProjectDocument.CreateEmpty(r.WorkingInfo.Fps), effects);
            var args = new JObject
            {
                ["path"] = media["workingCopyPath"],
                ["sourcePath"] = Path.GetFullPath(video),   // orijinal video: çalışma kopyası silinirse editör buradan yeniden içe aktarır
                ["fps"] = media["fps"],
                ["durationMs"] = media["durationMs"],
                ["width"] = media["width"],
                ["height"] = media["height"]
            };
            CommandResult cr = session.Execute("setMedia", args);
            if (!cr.Ok) { WriteErrors(cr.Errors); return 1; }
            ProjectFile.Save(project, session.Document);

            media["ok"] = true;
            media["project"] = Path.GetFullPath(project);
            Console.Out.WriteLine(media.ToString(Formatting.Indented));
            return 0;
        }

        private static int CmdApply(Args a)
        {
            ApplyCacheDir(a);   // G83: addMedia sequence=true çalışma kopyası üretir
            ProjectDocument doc;
            if (!LoadProject(a.Positional[0], out doc)) return 1;
            IEffectSource effects = OpenEffects(a);

            string commandArg = a.Positional[1];
            string text = commandArg == "-" ? ReadStdin() : ReadCommandFile(commandArg);

            var session = new EditorSession(doc, effects);
            CommandResult result = session.Execute(text);
            if (result.Ok && !a.Flags.Contains("dry-run"))
                ProjectFile.Save(a.Positional[0], session.Document);   // atomik kayıt
            Console.Out.WriteLine(result.ToJson());
            return result.Ok ? 0 : 1;
        }

        private static int CmdDescribe(Args a)
        {
            ProjectDocument doc;
            if (!LoadProject(a.Positional[0], out doc)) return 1;
            var session = new EditorSession(doc, OpenEffects(a));
            Console.Out.WriteLine(session.DescribeProject());
            return 0;
        }

        private static int CmdFrame(Args a)
        {
            string atText = a.Require("at", "--at <ms>  (örn. --at 1033)");
            string outPath = a.Require("out", "--out <dosya.png>");
            long atMs = ParseLong(atText, "--at", "1033");
            int? height = a.Has("height") ? (int?)ParseInt(a.Options["height"], "--height", "360") : null;

            ProjectDocument doc;
            if (!LoadProject(a.Positional[0], out doc)) return 1;

            RenderFrameResult r = RenderService.RenderFrameToPng(doc, OpenEffects(a), atMs, outPath, height);
            foreach (EngineError w in r.PrepareErrors) Console.Error.WriteLine("UYARI: " + w);
            foreach (EngineError w in r.Warnings) Console.Error.WriteLine("UYARI: " + w);   // G67: modülatör analiz uyarıları vb.
            var o = new JObject
            {
                ["ok"] = r.Ok,
                ["out"] = Path.GetFullPath(outPath),
                ["frameIndex"] = r.FrameIndex,
                ["width"] = r.Width,
                ["height"] = r.Height,
                ["warnings"] = ErrorsJson(r.PrepareErrors.Concat(r.Warnings)),
                ["errors"] = ErrorsJson(r.Errors)
            };
            Console.Out.WriteLine(o.ToString(Formatting.Indented));
            if (!r.Ok) WriteErrorJsonToStderr(r.Errors);
            return r.Ok ? 0 : 1;
        }

        private static int CmdRender(Args a)
        {
            string outPath = a.Require("out", "--out <dosya.mp4>");
            int? height = a.Has("height") ? (int?)ParseInt(a.Options["height"], "--height", "360") : null;
            if (outPath.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
            {
                foreach (string mp4Only in new[] { "crf", "preset", "limiter" })
                    if (a.Has(mp4Only)) throw new UsageException("--" + mp4Only + " yalnız mp4 çıktısında kullanılır (GIF sessizdir, renk paleti kendi ayarlıdır).", "örnek: vfxcli render proje.vfxproj --out cikti.mp4 --" + mp4Only + " " + (mp4Only == "crf" ? "20" : mp4Only == "preset" ? "reels" : "on"));
                return CmdRenderGif(a, outPath, height);
            }
            if (a.Has("fps") || a.Has("width"))
                throw new UsageException("--fps ve --width yalnız GIF çıktısında kullanılır.", "örnek: vfxcli render proje.vfxproj --out cikti.gif --fps 15 --width 480");

            ProjectDocument doc;
            if (!LoadProject(a.Positional[0], out doc)) return 1;

            var options = new ExportOptions { OutputPath = outPath, MaxHeight = height, IncludeAudio = !a.Flags.Contains("no-audio"),
                Backend = a.Flags.Contains("gpu") ? RenderBackend.Auto : RenderBackend.Cpu };   // varsayılan CPU: LLM doğrulaması belirlenimli olsun
            ReadRange(a, options);

            // C59: kodlama ayarı / hazır / sınırlayıcı (hiçbiri verilmezse eski çıktı bayt bayt aynı)
            string preset = a.Has("preset") ? a.Options["preset"] : null;
            int? crf = a.Has("crf") ? (int?)(int)Math.Max(-1000, Math.Min(1000, ParseLong(a.Options["crf"], "--crf", "20"))) : null;
            bool? limiter = null;
            if (a.Has("limiter"))
            {
                string lv = a.Options["limiter"];
                if (lv != "on" && lv != "off") throw new UsageException("--limiter için 'on' ya da 'off' bekleniyordu, verilen: '" + lv + "'.", "örnek: --limiter on");
                limiter = lv == "on";
            }
            var presetErrors = new List<EngineError>();
            var presetNotes = new List<string>();
            if (!ExportPresets.Apply(options, preset, crf, height, limiter, presetErrors, presetNotes)) { WriteErrors(presetErrors); return 1; }
            foreach (string note in presetNotes) Console.Error.WriteLine("UYARI: " + note);
            using (var cts = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler onCancel = (s, e) => { e.Cancel = true; cts.Cancel(); };
                Console.CancelKeyPress += onCancel;
                try
                {
                    ExportResult r = RenderService.Export(doc, OpenEffects(a), options, new StderrProgress("render"), cts.Token);
                    var o = new JObject
                    {
                        ["ok"] = r.Ok,
                        ["out"] = Path.GetFullPath(outPath),
                        ["framesWritten"] = r.FramesWritten,
                        ["elapsedMs"] = (long)r.Elapsed.TotalMilliseconds,
                        ["framesPerSecond"] = Math.Round(r.FramesPerSecond, 1),
                        ["backend"] = r.BackendInfo,
                        ["warnings"] = ErrorsJson(r.Warnings),
                        ["errors"] = ErrorsJson(r.Errors.Concat(r.PrepareErrors))
                    };
                    if (preset != null) { o["preset"] = preset; o["presetNotes"] = new JArray(presetNotes); }
                    AddRangeJson(o, options);
                    foreach (EngineError w in r.Warnings) Console.Error.WriteLine("UYARI: " + w);
                    Console.Out.WriteLine(o.ToString(Formatting.Indented));
                    if (!r.Ok) WriteErrorJsonToStderr(r.Errors.Concat(r.PrepareErrors));   // G39: hata stderr'de de makinece okunur
                    return r.Ok ? 0 : 1;
                }
                catch (OperationCanceledException)
                {
                    // FrameWriter yarım dosyayı kendisi siler (Dispose); ffmpeg süreçleri kapanmıştır
                    return Fail(ErrorCodes.Cancelled, "Dışa aktarma iptal edildi; yarım çıktı dosyası silindi.", "yeniden başlatmak için komutu tekrar çalıştırın", null);
                }
                finally
                {
                    Console.CancelKeyPress -= onCancel;
                }
            }
        }

        /// <summary>C58: --from / --to (tamsayı ms) → ExportOptions.FromMs/ToMs. Doğrulama (aralık, süre) Engine'de; burada yalnız sayı biçimi.</summary>
        private static void ReadRange(Args a, ExportOptions options)
        {
            if (a.Has("from")) options.FromMs = ParseLong(a.Options["from"], "--from", "17000");
            if (a.Has("to")) options.ToMs = ParseLong(a.Options["to"], "--to", "20000");
        }

        private static void AddRangeJson(JObject o, ExportOptions options)
        {
            if (!options.FromMs.HasValue && !options.ToMs.HasValue) return;   // eski çıktı aynı
            o["fromMs"] = options.FromMs ?? 0;
            if (options.ToMs.HasValue) o["toMs"] = options.ToMs.Value;
        }

        /// <summary>C64: contact-sheet — birkaç anı tek PNG'de ızgara + zaman yazısıyla gösterir.</summary>
        private static int CmdContactSheet(Args a)
        {
            string outPath = a.Require("out", "--out <dosya.png>");
            if (a.Has("at") == a.Has("every"))
                throw new UsageException("--at ve --every'den TAM BİRİ verilmeli.", "örnek: --at 3000,18300,23000  ya da  --every 2000");
            int cols = a.Has("cols") ? ParseRange(a.Options["cols"], "--cols", 1, 12, "3") : RenderService.ContactSheetDefaultCols;
            int height = a.Has("height") ? ParseInt(a.Options["height"], "--height", "360") : RenderService.ContactSheetDefaultHeight;

            ProjectDocument doc;
            if (!LoadProject(a.Positional[0], out doc)) return 1;

            var times = new List<long>();
            if (a.Has("at"))
            {
                foreach (string part in a.Options["at"].Split(','))
                    times.Add(ParseLong(part.Trim(), "--at", "3000,18300,23000"));
            }
            else
            {
                var everyErrors = new List<EngineError>();
                if (!RenderService.TryEveryTimes(doc, ParseLong(a.Options["every"], "--every", "2000"), times, everyErrors)) { WriteErrors(everyErrors); return 1; }
            }

            ContactSheetResult r = RenderService.RenderContactSheet(doc, OpenEffects(a), times, outPath, cols, height);
            foreach (EngineError w in r.PrepareErrors) Console.Error.WriteLine("UYARI: " + w);
            var frames = new JArray();
            foreach (ContactSheetFrame f in r.Frames) frames.Add(new JObject { ["atMs"] = f.AtMs, ["frameIndex"] = f.FrameIndex });
            var o = new JObject
            {
                ["ok"] = r.Ok,
                ["out"] = Path.GetFullPath(outPath),
                ["frames"] = frames,
                ["width"] = r.Width,
                ["height"] = r.Height,
                ["frameWidth"] = r.FrameWidth,
                ["frameHeight"] = r.FrameHeight,
                ["cols"] = r.Cols,
                ["rows"] = r.Rows,
                ["warnings"] = ErrorsJson(r.PrepareErrors),
                ["errors"] = ErrorsJson(r.Errors)
            };
            Console.Out.WriteLine(o.ToString(Formatting.Indented));
            if (!r.Ok) WriteErrorJsonToStderr(r.Errors);
            return r.Ok ? 0 : 1;
        }

        /// <summary>render --out x.gif: önce %TEMP%'e sessiz mp4 (aynı Renderer), sonra GifEncoder; geçici mp4 her durumda silinir.</summary>
        private static int CmdRenderGif(Args a, string outPath, int? height)
        {
            int fps = a.Has("fps") ? ParseRange(a.Options["fps"], "--fps", GifEncoder.MinFps, GifEncoder.MaxFps, "15") : 15;
            int width = a.Has("width") ? ParseRange(a.Options["width"], "--width", GifEncoder.MinWidth, GifEncoder.MaxWidth, "480") : 480;

            ProjectDocument doc;
            if (!LoadProject(a.Positional[0], out doc)) return 1;

            string tempMp4 = Path.Combine(Path.GetTempPath(), "vfxcli_gif_" + Guid.NewGuid().ToString("N") + ".mp4");
            var progress = new StderrProgress("render");
            using (var cts = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler onCancel = (s, e) => { e.Cancel = true; cts.Cancel(); };
                Console.CancelKeyPress += onCancel;
                try
                {
                    // İlerleme: mp4 %0–80, GIF %80–100
                    var options = new ExportOptions { OutputPath = tempMp4, MaxHeight = height, IncludeAudio = false, Backend = a.Flags.Contains("gpu") ? RenderBackend.Auto : RenderBackend.Cpu };
                    ReadRange(a, options);   // C58: GIF'te de --from/--to
                    ExportResult r = RenderService.Export(doc, OpenEffects(a), options, new ScaledProgress(progress, 0.0, 0.8), cts.Token);
                    var o = new JObject { ["ok"] = r.Ok, ["out"] = Path.GetFullPath(outPath), ["format"] = "gif", ["fps"] = fps, ["width"] = width };
                    AddRangeJson(o, options);
                    var errors = r.Errors.Concat(r.PrepareErrors).ToList();
                    if (r.Ok)
                    {
                        try
                        {
                            TimeSpan gifTime = GifEncoder.Encode(tempMp4, outPath, fps, width, new ScaledProgress(progress, 0.8, 1.0), cts.Token);
                            o["elapsedMs"] = (long)(r.Elapsed + gifTime).TotalMilliseconds;
                        }
                        catch (Exception ex) when (ex is InvalidDataException || ex is InvalidOperationException)
                        {
                            // G39: GIF geçişi eksik/başarısız: yarım GIF GifEncoder'da silinir
                            errors.Add(new EngineError(ErrorCodes.RenderFailed, ex.Message, "ffmpeg hata metnine bakın", "outputPath"));
                            o["ok"] = false;
                        }
                    }
                    o["framesWritten"] = r.FramesWritten;
                    o["warnings"] = ErrorsJson(r.Warnings);
                    o["errors"] = ErrorsJson(errors);
                    foreach (EngineError w in r.Warnings) Console.Error.WriteLine("UYARI: " + w);
                    Console.Out.WriteLine(o.ToString(Formatting.Indented));
                    if (errors.Count > 0) WriteErrorJsonToStderr(errors);
                    return errors.Count == 0 ? 0 : 1;
                }
                catch (OperationCanceledException)
                {
                    return Fail(ErrorCodes.Cancelled, "GIF dışa aktarma iptal edildi; yarım çıktı dosyası silindi.", "yeniden başlatmak için komutu tekrar çalıştırın", null);
                }
                finally
                {
                    Console.CancelKeyPress -= onCancel;
                    try { if (File.Exists(tempMp4)) File.Delete(tempMp4); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        /// <summary>
        /// scenes: sahne kesmelerini bulur. Proje verilirse projenin videosu taranır; --add-markers / --place ile her kesmeye
        /// işaret / efekt TEK Batch'te eklenir (atomik: biri hatalıysa hiçbiri eklenmez, tek geri alma adımı) ve proje kaydedilir.
        /// </summary>
        private static int CmdScenes(Args a)
        {
            string input = a.Positional[0];
            bool isProject = input.EndsWith(".vfxproj", StringComparison.OrdinalIgnoreCase);
            bool addMarkers = a.Flags.Contains("add-markers");
            string place = a.Has("place") ? a.Options["place"] : null;
            if ((addMarkers || place != null) && !isProject)
                throw new UsageException("--add-markers ve --place bir proje dosyası (.vfxproj) ister, verilen: " + input + ".",
                    "örnek: vfxcli scenes proje.vfxproj --place flash");
            if (a.Has("label") && !addMarkers) throw new UsageException("--label yalnız --add-markers ile kullanılır.", "örnek: vfxcli scenes proje.vfxproj --add-markers --label kesme");
            if (a.Has("offset-ms") && place == null) throw new UsageException("--offset-ms yalnız --place ile kullanılır.", "örnek: vfxcli scenes proje.vfxproj --place flash --offset-ms -40");

            double threshold = 0.4;
            if (a.Has("threshold"))
            {
                string t = a.Options["threshold"];
                if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out threshold)
                    || threshold < SceneDetector.MinThreshold || threshold > SceneDetector.MaxThreshold)
                    throw new UsageException("--threshold " + SceneDetector.MinThreshold.ToString("0.00", CultureInfo.InvariantCulture) + "–"
                        + SceneDetector.MaxThreshold.ToString("0.00", CultureInfo.InvariantCulture) + " arasında bir sayı olmalı (ondalık ayırıcı nokta), verilen: '" + t + "'.",
                        "örnek: --threshold 0.4 (yumuşak geçişler için 0.25)");
            }
            long offsetMs = a.Has("offset-ms") ? ParseLong(a.Options["offset-ms"], "--offset-ms", "-40") : -40;
            string label = a.Has("label") ? a.Options["label"] : "kesme";

            ProjectDocument doc = null;
            string video = input;
            if (isProject)
            {
                if (!LoadProject(input, out doc)) return 1;
                if (doc.Media == null || string.IsNullOrEmpty(doc.Media.Path))
                    return Fail(ErrorCodes.NoMedia, "Projede video yok.", "önce vfxcli new proje.vfxproj klip.mp4", "media");
                video = doc.Media.Path;
            }
            if (!File.Exists(video)) return Fail(ErrorCodes.NotFound, "Video dosyası bulunamadı: " + video, "yolu kontrol edin", isProject ? "media.path" : "video");

            SceneDetectResult found;
            using (var cts = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler onCancel = (s, e) => { e.Cancel = true; cts.Cancel(); };
                Console.CancelKeyPress += onCancel;
                try { found = SceneDetector.Detect(video, threshold, new StderrProgress("scenes"), cts.Token); }
                catch (OperationCanceledException)
                {
                    return Fail(ErrorCodes.Cancelled, "Sahne taraması iptal edildi; proje değişmedi.", "yeniden başlatmak için komutu tekrar çalıştırın", null);
                }
                finally { Console.CancelKeyPress -= onCancel; }
            }
            Console.Error.WriteLine(found.Cuts.Count + " kesme bulundu (" + (long)found.Elapsed.TotalMilliseconds + " ms)");
            foreach (string w in found.Warnings) Console.Error.WriteLine("UYARI: " + w);   // G39: bozuk/kesik videoda kesmeler eksik olabilir

            var cuts = new JArray();
            foreach (SceneCut c in found.Cuts)
                cuts.Add(new JObject { ["atMs"] = c.AtMs, ["score"] = double.IsNaN(c.Score) ? null : (JToken)Math.Round(c.Score, 3) });

            // Yalnız listeleme
            if (!addMarkers && place == null)
            {
                if (a.Flags.Contains("json")) { Console.Out.WriteLine(cuts.ToString(Formatting.Indented)); return 0; }
                Console.Out.WriteLine("Sahne kesmeleri (eşik " + threshold.ToString("0.###", CultureInfo.InvariantCulture) + "): " + found.Cuts.Count);
                foreach (SceneCut c in found.Cuts)
                    Console.Out.WriteLine("  " + c.AtMs.ToString(CultureInfo.InvariantCulture) + " ms"
                        + (double.IsNaN(c.Score) ? "" : "  puan " + c.Score.ToString("0.000", CultureInfo.InvariantCulture)));
                return 0;
            }

            if (found.Cuts.Count == 0)
            {
                var none = new JObject
                {
                    ["ok"] = true, ["createdIds"] = new JArray(), ["cuts"] = cuts,
                    ["warnings"] = new JArray("Kesme bulunamadı, proje değişmedi. Daha düşük eşik deneyin (örn. --threshold 0.25)."),
                    ["errors"] = new JArray()
                };
                Console.Out.WriteLine(none.ToString(Formatting.Indented));
                return 0;
            }

            // Tek Batch: önce işaretler, sonra efektler. Darbenin tepesi kesmeye denk gelsin diye efekt offsetMs kadar önce başlar (0'a kıstırılır).
            var batch = new JArray();
            if (addMarkers)
                foreach (SceneCut c in found.Cuts)
                    batch.Add(new JObject { ["command"] = "addMarker", ["args"] = new JObject { ["atMs"] = c.AtMs, ["label"] = label } });
            if (place != null)
                foreach (SceneCut c in found.Cuts)
                    batch.Add(new JObject { ["command"] = "addEffect", ["args"] = new JObject { ["effect"] = place, ["startMs"] = Math.Max(0, c.AtMs + offsetMs) } });

            var session = new EditorSession(doc, OpenEffects(a));
            CommandResult result = session.ExecuteBatch(batch);
            if (result.Ok) ProjectFile.Save(input, session.Document);   // atomik kayıt
            JObject o = JObject.Parse(result.ToJson());
            o["cuts"] = cuts;
            o["commands"] = batch;
            Console.Out.WriteLine(o.ToString(Formatting.Indented));
            return result.Ok ? 0 : 1;
        }

        // ---------------------------------------------------------------- Yardımcılar

        /// <summary>
        /// İçe aktarır; bozuk/kesik kaynakta (G39) anlaşılır MEDIA_DECODE_FAILED hatası yazar (stdout + stderr JSON) ve false döner.
        /// Yarım çalışma kopyası önbellekte kalmaz (MediaImporter siler).
        /// </summary>
        private static bool TryImport(string video, out ImportResult result)
        {
            try
            {
                result = MediaImporter.Import(video, new StderrProgress("içe aktarma"), CancellationToken.None);
                foreach (string w in result.Warnings) Console.Error.WriteLine("UYARI: " + w);
                return true;
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is InvalidOperationException)
            {
                result = null;
                var errors = new List<EngineError>
                {
                    new EngineError(ErrorCodes.MediaDecodeFailed, "Video içe aktarılamadı: " + ex.Message, MediaImporter.SourceHint, "video")
                };
                WriteErrors(errors);
                WriteErrorJsonToStderr(errors);
                return false;
            }
        }

        /// <summary>Hata JSON'unu (stdout'takiyle aynı biçim, tek satır) stderr'e de yazar: ilerleme satırları arasında da makinece bulunur.</summary>
        private static void WriteErrorJsonToStderr(IEnumerable<EngineError> errors)
        {
            var o = new JObject { ["ok"] = false, ["errors"] = ErrorsJson(errors) };
            Console.Error.WriteLine(o.ToString(Formatting.None));
        }

        private static JObject ImportJson(ImportResult r)
        {
            VideoInfo info = r.WorkingInfo;
            return new JObject
            {
                ["workingCopyPath"] = r.WorkingCopyPath,
                ["fromCache"] = r.FromCache,
                ["width"] = info.DisplayWidth,
                ["height"] = info.DisplayHeight,
                ["fps"] = info.Fps.ToString(),
                ["durationMs"] = (long)Math.Round(info.Duration.TotalMilliseconds),
                ["hasAudio"] = info.HasAudio,
                ["warnings"] = new JArray(r.Warnings)
            };
        }

        /// <summary>Yerleşik efektler + (varsa) --effects-dir klasöründeki kullanıcı efektleri. Klasör hataları stderr'e uyarı olarak yazılır.</summary>
        private static IEffectSource OpenEffects(Args a)
        {
            var builtIn = new BuiltInEffectSource();
            if (!a.Has("effects-dir")) return builtIn;
            var dir = new DirectoryEffectSource(a.Options["effects-dir"]);
            foreach (string err in dir.LoadErrors) Console.Error.WriteLine("UYARI: efekt dosyası atlandı — " + err);
            return new CompositeEffectSource(builtIn, dir);
        }

        private static void ApplyCacheDir(Args a)
        {
            if (a.Has("cache-dir")) MediaImporter.CacheDirectory = Path.GetFullPath(a.Options["cache-dir"]);   // tam yol: proje başka klasörden de açılabilsin
        }

        private static bool LoadProject(string path, out ProjectDocument doc)
        {
            ProjectLoadResult r = ProjectFile.Load(path);
            doc = r.Document;
            foreach (string w in r.Warnings) Console.Error.WriteLine("UYARI: " + w);
            if (r.Success) return true;
            WriteErrors(r.Errors);
            return false;
        }

        private static string ReadStdin()
        {
            using (var reader = new StreamReader(Console.OpenStandardInput(), Utf8NoBom, true))
                return reader.ReadToEnd();
        }

        private static string ReadCommandFile(string path)
        {
            if (!File.Exists(path)) throw new UsageException("Komut dosyası bulunamadı: " + path, "yolu kontrol edin ya da stdin için '-' verin");
            return File.ReadAllText(path, Utf8NoBom);
        }

        private static JArray ErrorsJson(IEnumerable<EngineError> errors)
        {
            var arr = new JArray();
            foreach (EngineError e in errors) arr.Add(e.ToJObject());
            return arr;
        }

        private static void WriteErrors(List<EngineError> errors)
        {
            var o = new JObject { ["ok"] = false, ["errors"] = ErrorsJson(errors) };
            Console.Out.WriteLine(o.ToString(Formatting.Indented));
        }

        private static int Fail(string code, string message, string hint, string path)
        {
            WriteErrors(new List<EngineError> { new EngineError(code, message, hint, path) });
            return 1;
        }

        private static void WriteUsage(TextWriter w)
        {
            w.WriteLine("vfxcli — Video Efekt Editörü komut satırı (ayrıntı: docs\\VFXCLI.md)");
            w.WriteLine();
            // G84: bir LLM'in ilk okuyacağı 3 satır
            w.WriteLine("Taslak (düzenlerken): render <proje> --out taslak.mp4 --height 480 --gpu  (küçük + GPU; 1080p 5 efektte CPU 172 ms → GPU 18 ms/kare)");
            w.WriteLine("Son çıktı: --height ve --gpu vermeden (tam boyut, CPU, belirlenimli) ya da --preset reels|tiktok|youtube");
            w.WriteLine("Müziğe göre zaman: önce analyze, sonra apply ile \"startMs\":\"beat:8\" (ya da \"bar:2\"), \"durationMs\":\"beats:2\" (belgeye ms yazılır)");
            w.WriteLine();
            foreach (string[] h in Help) w.WriteLine("  vfxcli " + h[0] + h[1]);
            w.WriteLine();
            w.WriteLine("Ortak seçenekler: --effects-dir <klasör> (kullanıcı efektleri), --cache-dir <klasör> (çalışma kopyaları; import/new/apply)");
            w.WriteLine("Çıkış kodu: 0 başarı, 1 komut/doğrulama hatası (stdout'ta JSON), 2 kullanım hatası");
        }

        private static long ParseLong(string text, string option, string example)
        {
            long v;
            if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                throw new UsageException(option + " için sayı bekleniyordu, verilen: '" + text + "'.", "örnek: " + option + " " + example);
            return v;
        }

        private static int ParseInt(string text, string option, string example)
        {
            int v;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) || v < 2)
                throw new UsageException(option + " için 2 ya da daha büyük bir tamsayı bekleniyordu, verilen: '" + text + "'.", "örnek: " + option + " " + example);
            return v;
        }

        private static int ParseRange(string text, string option, int min, int max, string example)
        {
            int v;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) || v < min || v > max)
                throw new UsageException(option + " için " + min + "–" + max + " arasında bir tamsayı bekleniyordu, verilen: '" + text + "'.", "örnek: " + option + " " + example);
            return v;
        }

        // ---------------------------------------------------------------- Argüman ayrıştırma

        private static readonly string[] ValueOptions = { "effects-dir", "cache-dir", "at", "out", "height", "fps", "width", "threshold", "label", "place", "offset-ms",
            "from", "to", "crf", "preset", "limiter", "aspect", "duration-ms", "every", "cols",
            "min-strength", "threshold-db", "min-ms", "count", "sheet", "media", "min-confidence", "clip" };

        private sealed class Args
        {
            public List<string> Positional = new List<string>();
            public Dictionary<string, string> Options = new Dictionary<string, string>(StringComparer.Ordinal);
            public HashSet<string> Flags = new HashSet<string>(StringComparer.Ordinal);
            public bool Has(string name) { return Options.ContainsKey(name); }
            public string Require(string name, string usage)
            {
                string v;
                if (!Options.TryGetValue(name, out v)) throw new UsageException("Gerekli seçenek eksik: --" + name + ".", "örnek: " + usage);
                return v;
            }
        }

        /// <summary>Konumsal argümanlar min..max adet; "--ad değer" seçenekleri ve verilen bayraklar.</summary>
        private static Args Parse(string[] rest, int minPositional, int maxPositional, params string[] flags)
        {
            var a = new Args();
            var allOptions = ValueOptions.Concat(flags).ToList();
            for (int i = 0; i < rest.Length; i++)
            {
                string t = rest[i];
                if (t.StartsWith("--", StringComparison.Ordinal))
                {
                    string name = t.Substring(2);
                    if (flags.Contains(name)) { a.Flags.Add(name); continue; }
                    if (ValueOptions.Contains(name))
                    {
                        if (i + 1 >= rest.Length) throw new UsageException("--" + name + " bir değer bekliyor.", "örnek: --" + name + " <değer>");
                        a.Options[name] = rest[++i];
                        continue;
                    }
                    string near = Closest(name, allOptions);
                    throw new UsageException("Bilinmeyen seçenek: --" + name + ".",
                        near != null ? "bunu mu demek istediniz: '--" + near + "'?" : "bu komutta geçerli seçenekler: " + string.Join(", ", allOptions.Select(o => "--" + o)));
                }
                a.Positional.Add(t);
            }
            if (a.Positional.Count < minPositional || a.Positional.Count > maxPositional)
                throw new UsageException("Argüman sayısı yanlış: " + a.Positional.Count + " verildi, " +
                    (minPositional == maxPositional ? minPositional.ToString(CultureInfo.InvariantCulture) : minPositional + ".." + maxPositional) + " bekleniyordu.",
                    "alt komutların biçimi için: vfxcli help");
            return a;
        }

        /// <summary>Levenshtein uzaklığı ≤ 2 olan en yakın aday (Engine'deki Suggest.Closest'in kopyası; o internal).</summary>
        private static string Closest(string input, IEnumerable<string> candidates)
        {
            if (string.IsNullOrEmpty(input)) return null;
            string lowered = input.ToLowerInvariant();
            string best = null;
            int bestDistance = int.MaxValue;
            foreach (string c in candidates)
            {
                int d = Distance(lowered, c.ToLowerInvariant());
                if (d < bestDistance) { best = c; bestDistance = d; }
            }
            return bestDistance <= 2 && bestDistance < Math.Max(2, input.Length) ? best : null;
        }

        private static int Distance(string a, string b)
        {
            var prev = new int[b.Length + 1];
            var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                }
                var t = prev; prev = cur; cur = t;
            }
            return prev[b.Length];
        }

        /// <summary>İlerlemeyi stderr'e "render %37" olarak yazar; yalnız yüzde değişince (eşzamanlı: sıra bozulmaz).</summary>
        private sealed class StderrProgress : IProgress<double>
        {
            private readonly string _label;   // şimdilik yalnız tanı için
            private int _last = -1;
            public StderrProgress(string label) { _label = label; }
            public void Report(double value)
            {
                int pct = (int)Math.Floor(Math.Max(0, Math.Min(1, value)) * 100);
                if (pct == _last) return;
                _last = pct;
                Console.Error.WriteLine("%" + pct.ToString(CultureInfo.InvariantCulture));
            }
        }

        /// <summary>Bir alt işin 0–1 ilerlemesini genel ilerlemenin [from, to] dilimine eşler (render → GIF iki aşama).</summary>
        private sealed class ScaledProgress : IProgress<double>
        {
            private readonly IProgress<double> _inner;
            private readonly double _from, _to;
            public ScaledProgress(IProgress<double> inner, double from, double to) { _inner = inner; _from = from; _to = to; }
            public void Report(double value) { _inner.Report(_from + (_to - _from) * value); }
        }
    }
}
