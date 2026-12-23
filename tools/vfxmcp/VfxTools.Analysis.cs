using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Keying;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace VfxMcp
{
    // G45: analiz katmanı araçları. İş mantığı MyProject.Engine\Analysis'te (vfxcli ile ORTAK); burada yalnız şema + argüman okuma.
    internal static partial class VfxTools
    {
        private const string AudioExample = "C:\\Videolar\\sarki.mp3";

        private static List<ToolDef> AnalysisToolDefs()
        {
            return new List<ToolDef>
            {
                new ToolDef
                {
                    Name = "analyze",
                    Description = "Sesi ve görüntüyü BİR KEZ analiz edip makinece okunur analysis.json yazar (çalışma kopyasının yanına; ikinci çağrı önbellekten gelir, dosya değişince yenilenir): "
                        + "müziğin vuruşları ve tempo (BPM, güven), ani ses artışları, sessiz aralıklar, ses yüksekliği (LUFS) ve sahne kesmeleri. "
                        + "beats/silence/loudness/moments bu analizi kullanır (gerekirse kendisi alır); önceden çağırmak şart değil ama uzun videoda tek seferde bekletmek için yararlı. "
                        + "Girdi bir proje (.vfxproj; projedeki her ses/video medyası) ya da tek video/ses dosyası olabilir.",
                    InputSchema = Schema(new JObject
                    {
                        ["input"] = Str("Proje dosyası (.vfxproj) ya da video/ses dosyası, tam yol (örn. " + ProjectExample + " ya da " + AudioExample + ")."),
                        ["force"] = Bool("true: önbelleği yok say, yeniden analiz et (varsayılan false)."),
                        ["score"] = Bool("true: video medyalarına an puanı da ekle (netlik, pozlama, hareket, hareketin ani değiştiği an; en iyi 5 an kaynak zamanında)."),
                        ["cacheDir"] = Str("İsteğe bağlı: video çalışma kopyalarının önbellek klasörü, tam yol (yalnız video dosyası verilirse).")
                    }, "input"),
                    ReadOnly = true,
                    Run = AnalyzeTool
                },
                new ToolDef
                {
                    Name = "beats",
                    Description = "Müziğin vuruşlarını verir: BPM, güven (0–1) ve vuruş listesi {atMs, strength 0–1, downbeat (ölçü başı), accent (en güçlü %10, 'drop' adayı)}. "
                        + "Projede zamanlar PROJE zamanındadır (klip başlangıcı/kırpma/hız hesaba katılır). 'Müziğin her vuruşuna flaş' gibi isteklerde: bu aracı place='flash' (efekt kodu, list_effects'ten) "
                        + "ile çağır — tüm vuruşlara efektler TEK atomik adımda eklenir ve proje kaydedilir; every=2 her ikinci vuruşa, every=4 yalnız ölçü başlarına koyar. "
                        + "offsetMs (varsayılan −40): efekt vuruştan biraz ÖNCE başlasın ki tepe noktası vuruşa denk gelsin. addMarkers=true her vuruşa işaret koyar. "
                        + "Güven < 0,3 ise (vuruşsuz ses) place/addMarkers reddedilir (LOW_CONFIDENCE); minConfidence=0 ile zorlanır. Sonra lint ve contact_sheet ile sonucu kontrol et. "
                        + "cuts=true: kesim–vuruş raporu (her kesmenin en yakın vuruşa işaretli sapması ms, ≤ 70 ms oranı, medyan, en kötü 5); kurgu vuruşa oturdu mu sorusunun sayısal cevabı.",
                    InputSchema = Schema(new JObject
                    {
                        ["input"] = Str("Proje dosyası (.vfxproj) ya da video/ses dosyası, tam yol. place/addMarkers yalnız proje ile çalışır."),
                        ["minStrength"] = new JObject { ["type"] = "number", ["description"] = "Yalnız bu güçte ve üstündeki vuruşlar (0–1, örn. 0.3).", ["minimum"] = 0, ["maximum"] = 1 },
                        ["accentsOnly"] = Bool("true: yalnız accent (en güçlü %10) vuruşlar."),
                        ["every"] = Int("Her N'inci vuruş (1 = hepsi, 2 = her ikinci, 4 = her dördüncü = ölçü başları). İlk ölçü başından sayılır.", 1, BeatPlacement.MaxEvery),
                        ["media"] = Str("İsteğe bağlı: hangi medyanın vuruşları (örn. \"md_2\"). Verilmezse zaman çizgisinde en çok yer kaplayan (vuruş güveni düşükse güvenilir olan) seçilir."),
                        ["cuts"] = Bool("true: kesim–vuruş sapma raporu (yalnız proje; hiçbir şey değiştirmez)."),
                        ["addMarkers"] = Bool("true: her seçili vuruşa işaret (marker) koy ve projeyi kaydet."),
                        ["label"] = Str("addMarkers için işaret adı (varsayılan \"vuruş\")."),
                        ["place"] = Str("Efekt kodu (örn. \"flash\"): her seçili vuruşa bu efekti koy ve projeyi kaydet. Kodlar list_effects'te."),
                        ["offsetMs"] = new JObject { ["type"] = "integer", ["description"] = "place için kaydırma, ms (varsayılan −40: vuruştan 40 ms önce başlar; 0'a kıstırılır)." },
                        ["minConfidence"] = new JObject { ["type"] = "number", ["description"] = "place/addMarkers için en düşük vuruş güveni (varsayılan 0.3; 0 = denetimi kapat).", ["minimum"] = 0, ["maximum"] = 1 },
                        ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektleri klasörü, tam yol."),
                        ["cacheDir"] = Str("İsteğe bağlı: video çalışma kopyalarının önbellek klasörü, tam yol.")
                    }, "input"),
                    ReadOnly = false,
                    Run = BeatsTool
                },
                new ToolDef
                {
                    Name = "silence",
                    Description = "Sessiz aralıkları listeler [{startMs, endMs, durationMs}] (varsayılan: −35 dB altı, en az 400 ms). YALNIZ ÖNERİ: hiçbir kesme uygulanmaz; "
                        + "sessizlikleri kesmek kullanıcının onayı gerektirir. Projede zamanlar proje zamanıdır.",
                    InputSchema = Schema(new JObject
                    {
                        ["input"] = Str("Proje dosyası (.vfxproj) ya da video/ses dosyası, tam yol."),
                        ["thresholdDb"] = new JObject { ["type"] = "number", ["description"] = "Sessizlik eşiği, dBFS (−120..0; varsayılan −35; çok sessiz kayıt için −45).", ["minimum"] = -120, ["maximum"] = 0 },
                        ["minMs"] = Int("En kısa sessizlik süresi, ms (varsayılan 400).", 50, 600000),
                        ["media"] = Str("İsteğe bağlı: hangi medya (örn. \"md_1\")."),
                        ["cacheDir"] = Str("İsteğe bağlı: video çalışma kopyalarının önbellek klasörü, tam yol.")
                    }, "input"),
                    ReadOnly = true,
                    Run = SilenceTool
                },
                new ToolDef
                {
                    Name = "loudness",
                    Description = "Ses yüksekliği (EBU R128): entegre LUFS, LRA (dinamik aralık, LU), gerçek tepe dBTP, 1 sn adımlı seri ve en yüksek an. "
                        + "Sosyal medya hedefi entegre −14 LUFS (±2), gerçek tepe ≤ −1 dBTP. Girdinin SESİNİ ölçer (efektli çıktıyı değil); çıktı sesi için lint (render'lı) bakar.",
                    InputSchema = Schema(new JObject
                    {
                        ["input"] = Str("Proje dosyası (.vfxproj) ya da video/ses dosyası, tam yol."),
                        ["media"] = Str("İsteğe bağlı: hangi medya (örn. \"md_1\")."),
                        ["cacheDir"] = Str("İsteğe bağlı: video çalışma kopyalarının önbellek klasörü, tam yol.")
                    }, "input"),
                    ReadOnly = true,
                    Run = LoudnessTool
                },
                new ToolDef
                {
                    Name = "lint",
                    Description = "Projeyi denetler; bulgular {kind, severity (error|warning|info), atMs, message (ne yanlış + nasıl düzelir)}. "
                        + "Render'sız: aynı efekt art arda (< 300 ms), 60 sn'de aynı efekt > 2, saniyede > 3 flaş/darbe (ışığa duyarlılık), görüntüsüz boşluk, tekdüze klip süreleri, 3 kareden kısa artık klip. "
                        + "fast=false (varsayılan) ayrıca ≤ 480p render eder: ilk/son kare siyah, ortada > 2 kare siyah, ÖLÇÜLEN flaş ve doygun kırmızı flaş (resmî uygunluk testi değildir), donmuş görüntü, "
                        + "müzikli projede > 5 sn iç sessizlik, çıktı ses yüksekliği (−14 LUFS ±2 dışı) ve gerçek tepe (> −1 dBTP). "
                        + "ok=false yalnız 'error' varsa. Kurgu bitince export_video'dan önce çağır.",
                    InputSchema = Schema(new JObject
                    {
                        ["project"] = Str("Proje dosyası, tam yol (örn. " + ProjectExample + ")."),
                        ["fast"] = Bool("true: yalnız render'sız kontroller (anında biter). Varsayılan false."),
                        ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektleri klasörü, tam yol.")
                    }, "project"),
                    ReadOnly = true,
                    Run = LintTool
                },
                new ToolDef
                {
                    Name = "moments",
                    Description = "Videonun en önemli N anını verir (güçlü vuruşlar, en büyük sahne kesmesi, en yüksek ses anı, efekt başlangıçları) ve nedenlerini: tüm videoyu gezmeden nereye bakacağını söyler. "
                        + "sheet=true ise bu anları TEK PNG'de (contact sheet) görüntü olarak da döndürür.",
                    InputSchema = Schema(new JObject
                    {
                        ["project"] = Str("Proje dosyası, tam yol (örn. " + ProjectExample + ")."),
                        ["count"] = Int("Kaç an (varsayılan 6, en çok 48).", 1, RenderService.ContactSheetMaxFrames),
                        ["sheet"] = Bool("true: anları contact sheet PNG olarak da döndür (varsayılan false)."),
                        ["cols"] = Int("sheet için sütun sayısı (varsayılan 3).", 1, 12),
                        ["height"] = Int("sheet için kare yüksekliği, piksel (varsayılan 360).", 2, MaxFrameHeight),
                        ["effectsDir"] = Str("İsteğe bağlı: kullanıcı efektleri klasörü, tam yol."),
                        ["cacheDir"] = Str("İsteğe bağlı: video çalışma kopyalarının önbellek klasörü, tam yol.")
                    }, "project"),
                    ReadOnly = true,
                    Run = MomentsTool
                },
                new ToolDef
                {
                    Name = "key_color",
                    Description = "Renk anahtarı (arka planı kaldır) için ZEMİN RENGİNİ tahmin eder: klibin EFEKTSİZ karesinin kenar şeridinde en sık görülen renk. "
                        + "Yeşil/mavi perde, siyah fon, beyaz kâğıt hepsi olur. Sonuç {color '#RRGGBB', coverage 0–1 (kenarın bu renkte olan oranı), confidence 0–1, warning?}; "
                        + "warning varsa (kenarda baskın renk yok) rengi damlalıkla/elle seçtir. Projeyi DEĞİŞTİRMEZ. Sonra apply_commands ile TEK adımda: "
                        + "batch [addEffect {effect:'colorkey', clip:'cl_1', startMs:0, untilEnd:true (klip sonuna kadar sürer)}, setParam {id:'$fx', name:'keyColor', value:'#00B140'}] "
                        + "(addEffect'e \"as\":\"fx\" verip setParam'da id:'$fx' yazın). colorkey YALNIZ klibe eklenir; efekt izine eklenirse tüm tuval saydam olur.",
                    InputSchema = Schema(new JObject
                    {
                        ["project"] = Str("Proje dosyası, tam yol (örn. " + ProjectExample + ")."),
                        ["clip"] = Str("Klip kimliği (örn. \"cl_1\"; describe_project'te görünür)."),
                        ["atMs"] = new JObject { ["type"] = "integer", ["description"] = "Karenin PROJE zamanı, ms (varsayılan: klibin başı; klibin dışındaysa klibe sıkıştırılır)." },
                        ["cacheDir"] = Str("İsteğe bağlı: video çalışma kopyalarının önbellek klasörü, tam yol.")
                    }, "project", "clip"),
                    ReadOnly = true,
                    Run = KeyColorTool
                }
            };
        }

        /// <summary>Girdiyi açar; hata ToolException olur. cacheDir verilmişse video çalışma kopyası oraya gider (çağrı bitince eski değer geri konur).</summary>
        private static AnalysisInput OpenAnalysis(ToolArgs a, string inputName, string example, bool force, bool cacheOnly, IProgress<double> progress, CancellationToken ct, List<string> warnings)
        {
            string path = a.ExistingFile(inputName, null, example);
            string cacheDir = a.Path("cacheDir", null, DirExample);
            string previous = MediaImporter.CacheDirectory;
            try
            {
                if (cacheDir != null) MediaImporter.CacheDirectory = cacheDir;
                AnalysisInput input = AnalysisInput.Open(path, force, cacheOnly, null, ct);
                warnings.AddRange(input.Warnings);
                return input;
            }
            catch (AnalysisInputException ex)
            {
                EngineError first = ex.Errors[0];
                throw new ToolException(first.Code, first.Message, first.Hint, first.Path ?? inputName);
            }
            finally
            {
                MediaImporter.CacheDirectory = previous;
            }
        }

        private static ToolOutput AnalyzeTool(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            var warnings = new List<string>();
            AnalysisInput input = OpenAnalysis(a, "input", ProjectExample, a.Bool("force", false), false, progress, ct, warnings);
            JObject report = AnalysisReports.AnalyzeReport(input);
            if (a.Bool("score", false)) AnalysisReports.AddClipScores(report, input, a.Bool("force", false), ct);   // G86
            foreach (string w in warnings) ((JArray)report["warnings"]).Add(w);
            bool ok = (bool)report["ok"];
            int good = input.Media.Count(m => m.Analysis != null);
            if (!ok)
                return new ToolOutput { Ok = false, Json = report, Summary = "Analiz tamamlanamadı: " + ((JArray)report["errors"]).Select(e => (string)e["message"]).FirstOrDefault() };
            return new ToolOutput { Ok = true, Json = report, Summary = good + " medya analiz edildi (" + input.Media.Count(m => m.FromCache) + " önbellekten)." };
        }

        private static ToolOutput BeatsTool(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            bool addMarkers = a.Bool("addMarkers", false);
            string place = a.String("place");
            string label = a.String("label");
            long? offsetRaw = a.Long("offsetMs", -3600000, 3600000);
            if (label != null && !addMarkers) throw new ToolException(ErrorCodes.InvalidValue, "'label' yalnız addMarkers=true ile kullanılır.", "addMarkers=true ekleyin", "label");
            if (offsetRaw.HasValue && place == null) throw new ToolException(ErrorCodes.InvalidValue, "'offsetMs' yalnız 'place' ile kullanılır.", "place=\"flash\" ekleyin", "offsetMs");
            var filter = new BeatPlacement.Filter
            {
                AccentsOnly = a.Bool("accentsOnly", false),
                MinStrength = a.Double("minStrength", 0, 1) ?? 0,
                Every = (int)(a.Long("every", 1, BeatPlacement.MaxEvery) ?? 1)
            };
            double minConfidence = a.Double("minConfidence", 0, 1) ?? 0.3;
            string media = a.String("media");

            var warnings = new List<string>();
            string inputPath = a.ExistingFile("input", null, ProjectExample);
            bool isProject = inputPath.EndsWith(".vfxproj", StringComparison.OrdinalIgnoreCase);
            bool cuts = a.Bool("cuts", false);
            if (cuts && (addMarkers || place != null)) throw new ToolException(ErrorCodes.InvalidValue, "'cuts' yalnız rapor verir; addMarkers/place ile birlikte kullanılmaz.", "iki ayrı çağrı yapın", "cuts");
            if (cuts && !isProject) throw new ToolException(ErrorCodes.InvalidValue, "cuts bir proje dosyası (.vfxproj) ister, verilen: " + Path.GetFileName(inputPath) + ".", "input olarak proje dosyasını verin", "input");
            if ((addMarkers || place != null) && !isProject)
                throw new ToolException(ErrorCodes.InvalidValue, "addMarkers/place bir proje dosyası (.vfxproj) ister, verilen: " + Path.GetFileName(inputPath) + ".",
                    "önce new_project ile proje açın, sonra input olarak onu verin", "input");
            IEffectSource effects = OpenEffects(a, warnings);

            AnalysisInput input = OpenAnalysis(a, "input", ProjectExample, false, false, progress, ct, warnings);
            BeatsQuery q = AnalysisReports.QueryBeats(input, media, filter);
            if (q.Error != null) return Failure(new List<EngineError> { q.Error }, "Vuruşlar alınamadı.");
            JObject report = cuts ? CutReport.Report(input, q) : AnalysisReports.BeatsReport(input, q);
            foreach (string w in warnings) ((JArray)report["warnings"]).Add(w);
            MediaAnalysis an = q.Source.Analysis;
            string head = "BPM " + an.Bpm.ToString("0.0", CultureInfo.InvariantCulture) + ", güven " + an.Confidence.ToString("0.00", CultureInfo.InvariantCulture) + (q.LowConfidence ? " (DÜŞÜK)" : "")
                + ", " + q.Selected.Count + "/" + q.All.Count + " vuruş";
            if (cuts)
                return new ToolOutput { Ok = true, Json = report, Summary = head + "; " + report["cutCount"] + " kesmenin " + (report["onBeatCount"] ?? 0) + "'i vuruşta (±" + report["thresholdMs"] + " ms)"
                    + (report["medianMs"] == null ? "." : ", medyan sapma " + ((double)report["medianMs"]).ToString("0.#", CultureInfo.InvariantCulture) + " ms.") };
            if (!addMarkers && place == null) return new ToolOutput { Ok = true, Json = report, Summary = head + "." };

            if (q.Selected.Count == 0)
            {
                ((JArray)report["warnings"]).Add("Seçilen vuruş yok (filtreler çok sıkı ya da ses vuruşsuz), proje değişmedi.");
                report["createdIds"] = new JArray();
                return new ToolOutput { Ok = true, Json = report, Summary = head + "; proje değişmedi." };
            }
            EditorSession session;
            JArray batch;
            CommandResult result = AnalysisReports.Place(input, q, effects, addMarkers ? (label ?? "vuruş") : null, place, offsetRaw ?? -40, minConfidence, out session, out batch);
            if (!result.Ok) return Failure(result.Errors, "Vuruşlara yerleştirme yapılmadı (proje değişmedi).");
            ProjectFile.Save(inputPath, session.Document);   // atomik kayıt
            JObject o = JObject.Parse(result.ToJson());
            o["beats"] = report["beats"];
            o["source"] = report["source"];
            o["warnings"] = report["warnings"];
            o["saved"] = true;
            return Success(o, head + "; " + batch.Count + " komut tek adımda uygulandı ve kaydedildi (" + result.CreatedIds.Count + " yeni öğe).");
        }

        private static ToolOutput SilenceTool(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            double thr = a.Double("thresholdDb", -120, 0) ?? MyProject.Video.Analysis.SilenceDetector.DefaultThresholdDb;
            long minMs = a.Long("minMs", 50, 600000) ?? MyProject.Video.Analysis.SilenceDetector.DefaultMinMs;
            var warnings = new List<string>();
            AnalysisInput input = OpenAnalysis(a, "input", ProjectExample, false, false, progress, ct, warnings);
            EngineError error;
            JObject report = AnalysisReports.SilenceReport(input, a.String("media"), thr, minMs, ct, out error);
            if (report == null) return Failure(new List<EngineError> { error }, "Sessizlik bulunamadı.");
            report["warnings"] = new JArray(warnings);
            return Success(report, report["count"] + " sessiz aralık (eşik " + thr.ToString("0.###", CultureInfo.InvariantCulture) + " dB, en az " + minMs + " ms); yalnız öneri, kesme uygulanmadı.");
        }

        private static ToolOutput LoudnessTool(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            var warnings = new List<string>();
            AnalysisInput input = OpenAnalysis(a, "input", ProjectExample, false, false, progress, ct, warnings);
            EngineError error;
            JObject report = AnalysisReports.LoudnessReport(input, a.String("media"), out error);
            if (report == null) return Failure(new List<EngineError> { error }, "Ses yüksekliği alınamadı.");
            report["warnings"] = new JArray(warnings);
            return Success(report, "Entegre " + ((double)report["integratedLufs"]).ToString("0.0", CultureInfo.InvariantCulture) + " LUFS, gerçek tepe "
                + ((double)report["truePeakDbtp"]).ToString("0.0", CultureInfo.InvariantCulture) + " dBTP, LRA " + ((double)report["lra"]).ToString("0.0", CultureInfo.InvariantCulture) + " LU.");
        }

        private static ToolOutput LintTool(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            string project = a.ExistingFile("project", ".vfxproj", ProjectExample);
            bool fast = a.Bool("fast", false);
            var warnings = new List<string>();
            IEffectSource effects = OpenEffects(a, warnings);
            ProjectDocument doc = LoadProject(project, warnings);
            List<AnalyzedMedia> cached = ProjectAnalysis.AnalyzeAll(doc, false, null, ct, true);   // yalnız önbellek
            JObject report = AnalysisReports.LintReport(doc, effects, fast, cached, fast ? null : progress, ct);
            report["warnings"] = new JArray(warnings);
            int errors = (int)report["errorCount"], warns = (int)report["warningCount"], infos = (int)report["infoCount"];
            return new ToolOutput
            {
                Ok = true,   // araç çalıştı; projede hata olması araç hatası değildir (ok alanı JSON'da: error yoksa true)
                Json = report,
                Summary = errors + " hata, " + warns + " uyarı, " + infos + " bilgi" + (fast ? " (render'sız)" : "") + "."
                    + (report["findings"].HasValues ? " İlk bulgu: " + (string)((JArray)report["findings"])[0]["message"] : "")
            };
        }

        // G63: key_color — mantık MyProject.Engine\Keying'de (vfxcli keycolor ile ortak JSON)
        private static ToolOutput KeyColorTool(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            string project = a.ExistingFile("project", ".vfxproj", ProjectExample);
            string clipId = a.String("clip");
            long? at = a.Long("atMs", 0, 100000000);
            var warnings = new List<string>();
            ProjectDocument doc = LoadProject(project, warnings);
            ClipItem clip = doc.FindClip(clipId);
            KeyColorResult r = KeyColorService.EstimateForClip(doc, clipId, at ?? (clip != null ? clip.StartMs : 0));
            if (!r.Ok) return Failure(r.Errors, "Anahtar rengi tahmin edilemedi.");
            JObject report = r.ToJObject(clipId);
            report["warnings"] = new JArray(warnings);
            return Success(report, "Zemin rengi " + r.Estimate.Color + " (kapsama %" + (int)Math.Round(r.Estimate.Coverage * 100) + ")." + (r.Estimate.Warning != null ? " UYARI: " + r.Estimate.Warning : ""));
        }

        private static ToolOutput MomentsTool(ToolArgs a, IProgress<double> progress, CancellationToken ct)
        {
            int count = (int)(a.Long("count", 1, RenderService.ContactSheetMaxFrames) ?? 6);
            int cols = (int)(a.Long("cols", 1, 12) ?? RenderService.ContactSheetDefaultCols);
            int height = (int)(a.Long("height", 2, MaxFrameHeight) ?? RenderService.ContactSheetDefaultHeight);
            bool sheet = a.Bool("sheet", false);
            var warnings = new List<string>();
            IEffectSource effects = OpenEffects(a, warnings);
            string project = a.ExistingFile("project", ".vfxproj", ProjectExample);
            AnalysisInput input = OpenAnalysis(a, "project", ProjectExample, false, false, progress, ct, warnings);
            List<long> times;
            JObject report = AnalysisReports.MomentsReport(input.Doc, input.Media, count, out times);
            report["warnings"] = new JArray(warnings);
            string summary = ((int)report["count"]) + " an bulundu.";
            if (!sheet || times.Count == 0) return Success(report, summary);

            string png = Path.Combine(FrameDirectory, Path.GetFileNameWithoutExtension(project) + "_moments_" + times.Count.ToString(CultureInfo.InvariantCulture) + "_"
                + cols.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture) + "p.png");
            ContactSheetResult r = RenderService.RenderContactSheet(input.Doc, effects, times, png, cols, height);
            if (!r.Ok) return Failure(r.Errors, "Anların contact sheet'i çizilemedi.");
            report["png"] = png;
            return new ToolOutput { Ok = true, Json = Ok(report), Summary = summary + " Contact sheet " + r.Width + "x" + r.Height + ".", Png = File.ReadAllBytes(png) };
        }
    }
}
