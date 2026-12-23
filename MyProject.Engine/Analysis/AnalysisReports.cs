using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine.Render;
using MyProject.Video;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Analysis
{
    /// <summary>Girdi çözülemedi (dosya yok, proje geçersiz, video bozuk…): makinece okunur hatalarla.</summary>
    public sealed class AnalysisInputException : Exception
    {
        public List<EngineError> Errors { get; private set; }
        public AnalysisInputException(EngineError error) : base(error.Message) { Errors = new List<EngineError> { error }; }
        public AnalysisInputException(List<EngineError> errors) : base(errors.Count > 0 ? errors[0].Message : "Girdi açılamadı.") { Errors = errors; }
    }

    /// <summary>
    /// Analiz komutlarının girdisi: bir proje (.vfxproj) ya da tek bir medya dosyası (video/ses). vfxcli ve MCP aynı kodu kullanır.
    /// Dosya girdisinde zamanlar KAYNAK zamanıdır; projede PROJE zamanıdır (klip başlangıcı, kırpma ve hız hesaba katılır).
    /// </summary>
    public sealed class AnalysisInput
    {
        public ProjectDocument Doc { get; set; }
        public string ProjectPath { get; set; }
        public List<AnalyzedMedia> Media { get; set; } = new List<AnalyzedMedia>();
        public bool IsProject { get { return Doc != null; } }
        public List<string> Warnings { get; } = new List<string>();

        public static readonly string[] AudioExtensions = { ".mp3", ".wav", ".m4a", ".aac", ".ogg", ".opus", ".flac", ".wma" };

        /// <summary>
        /// Girdiyi açar ve analizleri alır (önbellekli). cacheOnly: yalnız önbellekteki analizler (ffmpeg yok; lint için).
        /// Video dosyası verilirse önce çalışma kopyasına çevrilir (MediaImporter, önbellekli) ve analiz onun yanına yazılır.
        /// </summary>
        public static AnalysisInput Open(string path, bool force, bool cacheOnly, Action<string> status, CancellationToken ct, IMediaBackend mediaBackend = null)
        {
            IMediaBackend backend = mediaBackend ?? MediaBackends.Default;
            if (string.IsNullOrWhiteSpace(path)) throw new AnalysisInputException(new EngineError(ErrorCodes.MissingArg, "Girdi yolu boş.", "bir .vfxproj ya da video/ses dosyası verin", "input"));
            if (!File.Exists(path))
                throw new AnalysisInputException(new EngineError(ErrorCodes.NotFound, "Dosya bulunamadı: " + path, Msg.T("engine.project.checkThePath", "yolu kontrol edin"), "input"));
            var input = new AnalysisInput();
            if (path.EndsWith(".vfxproj", StringComparison.OrdinalIgnoreCase))
            {
                ProjectLoadResult r = ProjectFile.Load(path);
                foreach (string w in r.Warnings) input.Warnings.Add(w);
                if (!r.Success) throw new AnalysisInputException(r.Errors);
                input.Doc = r.Document;
                input.ProjectPath = path;
                input.Media = ProjectAnalysis.AnalyzeAll(r.Document, force, status, ct, cacheOnly);
                if (force) input.NoteExactKept();
                return input;
            }

            string full = Path.GetFullPath(path);
            string ext = Path.GetExtension(full).ToLowerInvariant();
            var media = new MediaRef { Id = "media", Path = full, SourcePath = full };
            if (AudioExtensions.Contains(ext)) media.Kind = MediaRef.AudioKind;
            else
            {
                media.Kind = MediaRef.VideoKind;
                if (!cacheOnly)
                {
                    try
                    {
                        if (status != null) status("video çalışma kopyasına çevriliyor (önbellekli)…");
                        ImportResult imp = backend.Importer.Import(full, null, ct);
                        media.Path = imp.WorkingCopyPath;
                        foreach (string w in imp.Warnings) input.Warnings.Add(w);
                    }
                    catch (Exception ex) when (ex is InvalidDataException || ex is InvalidOperationException)
                    {
                        throw new AnalysisInputException(new EngineError(ErrorCodes.MediaDecodeFailed, "Video içe aktarılamadı: " + ex.Message,
                            "ses dosyasıysa uzantısı " + string.Join(", ", AudioExtensions) + " olmalı; bozuk dosyada: " + backend.Importer.SourceHint, "input"));
                    }
                }
            }
            input.Media.Add(ProjectAnalysis.AnalyzeOne(media, force, cacheOnly, status, ct));
            if (force) input.NoteExactKept();
            return input;
        }

        /// <summary>"Yeniden analiz et" istendi ama medya kodla üretilmiş müzik: neden sonucun değişmediğini söyle.</summary>
        private void NoteExactKept()
        {
            foreach (AnalyzedMedia am in Media)
                if (am.Analysis != null && am.Analysis.Exact)
                    Warnings.Add(am.Media.Id + ": kodla üretilen müziğin kesin analizi korundu (vuruşlar besteden bilinir; yeniden analiz etme isteği bu medyada uygulanmaz).");
        }
    }

    /// <summary>Vuruş sorgusunun sonucu (kaynak medya + süzülmüş liste) ya da hata.</summary>
    public sealed class BeatsQuery
    {
        public AnalyzedMedia Source { get; set; }
        public List<ProjectBeat> All { get; set; } = new List<ProjectBeat>();
        public List<ProjectBeat> Selected { get; set; } = new List<ProjectBeat>();
        public EngineError Error { get; set; }
        public bool LowConfidence { get { return Source != null && Source.Analysis != null && Source.Analysis.Confidence < AudioAnalyzer.LowConfidence; } }
    }

    /// <summary>
    /// vfxcli ve MCP'nin ORTAK iş kodu: analiz sonuçlarını sorgular, makinece okunur JSON üretir, vuruşlara işaret/efekt koyar.
    /// Biçimlerin tek tanımı docs\ANALIZ.md; komut satırı ve MCP burada üretilen JSON'u olduğu gibi yazar.
    /// </summary>
    public static class AnalysisReports
    {
        public const string LowConfidenceCode = "LOW_CONFIDENCE";
        public const string NoAudioCode = "NO_AUDIO";

        // ------------------------------------------------------------------ analyze

        public static JObject AnalyzedMediaJson(AnalyzedMedia am)
        {
            var o = new JObject
            {
                ["id"] = am.Media.Id,
                ["kind"] = am.Media.Kind,
                ["path"] = am.Media.Path,
                ["ok"] = am.Analysis != null
            };
            if (am.Analysis == null) { o["error"] = am.Error ?? "analiz yok"; return o; }
            MediaAnalysis a = am.Analysis;
            o["analysisPath"] = MediaAnalysis.SidecarPath(am.Media.Path);
            o["fromCache"] = am.FromCache;
            o["durationMs"] = a.SourceDurationMs;
            o["hasAudio"] = a.HasAudio;
            if (a.HasAudio)
            {
                o["bpm"] = Math.Round(a.Bpm, 1);
                o["confidence"] = Math.Round(a.Confidence, 3);
                if (am.Media.Tempo != null) o["manualTempo"] = new JObject { ["bpm"] = am.Media.Tempo.Bpm, ["firstBeatMs"] = am.Media.Tempo.FirstBeatMs, ["detectedBpm"] = Math.Round(am.DetectedBpm, 1) };   // G99
                o["beatCount"] = a.Beats.Count;
                o["downbeatCount"] = a.Beats.Count(b => b.Downbeat);
                o["accentCount"] = a.Beats.Count(b => b.Accent);
                o["onsetCount"] = a.Onsets.Count;
                o["silenceCount"] = a.Silences.Count;
                if (a.Structure != null)
                {
                    o["sectionCount"] = a.Structure.Sections.Count;   // G77: müzik yapısı özeti (ayrıntı: vfxcli structure)
                    if (a.Structure.Drops.Count > 0) o["firstDropMs"] = a.Structure.Drops[0].AtMs;
                }
                if (a.Loudness != null)
                    o["loudness"] = new JObject { ["integratedLufs"] = a.Loudness.IntegratedLufs, ["lra"] = a.Loudness.Lra, ["truePeakDbtp"] = a.Loudness.TruePeakDbtp };
            }
            if (a.HasVideo) o["sceneCutCount"] = a.SceneCuts.Count;
            o["warnings"] = new JArray(a.Warnings);
            return o;
        }

        public static JObject AnalyzeReport(AnalysisInput input)
        {
            var media = new JArray();
            var errors = new JArray();
            foreach (AnalyzedMedia am in input.Media)
            {
                media.Add(AnalyzedMediaJson(am));
                if (am.Analysis == null) errors.Add(new EngineError(ErrorCodes.RenderFailed, am.Error ?? (am.Media.Id + " analiz edilemedi."), "dosyanın var ve ffmpeg ile açılabilir olduğunu kontrol edin", am.Media.Id).ToJObject());
            }
            if (input.Media.Count == 0) errors.Add(new EngineError(ErrorCodes.NoMedia, "Projede ses/video medyası yok.", "önce vfxcli new proje.vfxproj klip.mp4", "media").ToJObject());
            return new JObject { ["ok"] = errors.Count == 0, ["media"] = media, ["warnings"] = new JArray(input.Warnings), ["errors"] = errors };
        }

        /// <summary>
        /// G86: analyze raporuna video medyalarının an puanlarını ekler (yoksa hesaplar, analysis.json'a yazar). Rapora özet girer
        /// (en iyi 5 an + ivme tepesi); bütün örnekler analysis.json "clipScore" bölümündedir. Zamanlar KAYNAK zamanıdır.
        /// </summary>
        public static void AddClipScores(JObject report, AnalysisInput input, bool force, CancellationToken ct)
        {
            foreach (AnalyzedMedia am in input.Media)
            {
                if (am.Analysis == null || !am.Analysis.HasVideo || am.Media.Kind != MediaRef.VideoKind) continue;
                JObject o = ((JArray)report["media"]).OfType<JObject>().First(x => (string)x["id"] == am.Media.Id);
                try
                {
                    ClipScores s = ClipScorer.GetOrCompute(am.Media.Path, force, ct);
                    var best = new JArray();
                    foreach (ClipSample p in s.Samples.OrderByDescending(x => x.Score).ThenBy(x => x.AtMs).Take(5))
                        best.Add(new JObject { ["atMs"] = p.AtMs, ["score"] = p.Score, ["sharpness"] = p.Sharpness, ["exposure"] = p.Exposure, ["motion"] = p.Motion });
                    var summary = new JObject { ["timeBase"] = "source", ["samplesPerSecond"] = ClipScores.SamplesPerSecond, ["sampleCount"] = s.Samples.Count, ["best"] = best };
                    if (s.AccelPeakMs >= 0) { summary["accelPeakMs"] = s.AccelPeakMs; summary["accelPeak"] = s.AccelPeak; }
                    o["clipScore"] = summary;
                }
                catch (Exception ex) when (ex is InvalidDataException || ex is InvalidOperationException || ex is IOException)
                {
                    ((JArray)report["errors"]).Add(new EngineError(ErrorCodes.MediaDecodeFailed, am.Media.Id + " puanlanamadı: " + ex.Message, "videonun açılabildiğini kontrol edin", am.Media.Id).ToJObject());
                    report["ok"] = false;
                }
            }
        }

        // ------------------------------------------------------------------ beats

        /// <summary>Vuruşları (proje girdisinde PROJE zamanında) süzerek verir.</summary>
        public static BeatsQuery QueryBeats(AnalysisInput input, string mediaId, BeatPlacement.Filter filter)
        {
            var q = new BeatsQuery();
            MessageText err;
            q.Source = ProjectAnalysis.PickAudioSourceText(input.Media, mediaId, true, out err);
            if (q.Source == null)
            {
                q.Error = new EngineError(NoAudioCode, err, "ses izli bir klip ekleyin; --media md_N ile belirli bir medyayı seçebilirsiniz", mediaId ?? "media");
                return q;
            }
            if (input.IsProject) q.All = ProjectAnalysis.BeatsInProject(input.Doc, q.Source);
            else
                foreach (BeatInfo b in q.Source.Analysis.Beats)
                    q.All.Add(new ProjectBeat { AtMs = b.AtMs, Strength = b.Strength, Downbeat = b.Downbeat, Accent = b.Accent, MediaId = q.Source.Media.Id });
            try { q.Selected = BeatPlacement.Select(q.All, filter); }
            catch (ArgumentException ex) { q.Error = new EngineError(ErrorCodes.OutOfRange, ex.Message, "örn. --every 2", "every"); }
            return q;
        }

        public static JObject BeatsReport(AnalysisInput input, BeatsQuery q)
        {
            MediaAnalysis a = q.Source.Analysis;
            var warnings = new JArray(a.Warnings.Where(w => w.IndexOf("Düşük güven", StringComparison.Ordinal) >= 0 || w.IndexOf("Tempo bulunamadı", StringComparison.Ordinal) >= 0));
            foreach (string w in input.Warnings) warnings.Add(w);
            var beats = new JArray();
            foreach (ProjectBeat b in q.Selected) beats.Add(BeatPlacement.BeatJson(b));
            return new JObject
            {
                ["ok"] = true,
                ["source"] = new JObject { ["mediaId"] = q.Source.Media.Id, ["path"] = q.Source.Media.Path, ["bpm"] = Math.Round(a.Bpm, 1), ["confidence"] = Math.Round(a.Confidence, 3), ["lowConfidence"] = q.LowConfidence },
                ["timeBase"] = input.IsProject ? "project" : "source",
                ["totalBeats"] = q.All.Count,
                ["count"] = q.Selected.Count,
                ["beats"] = beats,
                ["warnings"] = warnings
            };
        }

        /// <summary>
        /// Seçilen vuruşlara işaret (label verilmişse) ve/veya efekt (effect verilmişse) koyar: TEK Batch (atomik, tek geri alma adımı).
        /// Projeyi KAYDETMEZ: çağıran result.Ok ise session.Document'ı yazar. Güven eşiğin altındaysa hata döner (minConfidence 0 = denetimi kapat).
        /// </summary>
        public static CommandResult Place(AnalysisInput input, BeatsQuery q, IEffectSource effects, string markerLabel, string effect, long offsetMs, double minConfidence,
            out EditorSession session, out JArray batch)
        {
            session = null;
            batch = new JArray();
            var fail = new CommandResult();
            if (!input.IsProject)
            {
                fail.Errors.Add(new EngineError(ErrorCodes.InvalidValue, "İşaret/efekt koymak için proje (.vfxproj) gerekir; verilen tek dosya.", "örn. vfxcli beats proje.vfxproj --place flash --every 2", "input"));
                return fail;
            }
            double conf = q.Source.Analysis.Confidence;
            if (conf < minConfidence)
            {
                fail.Errors.Add(new EngineError(LowConfidenceCode,
                    "Vuruş güveni düşük (" + conf.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " < " + minConfidence.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    + "): bu sesin düzenli vuruşu yok ya da belirsiz; bu vuruşlara efekt koymak müzikle uyumsuz çıkar. Proje değişmedi.",
                    "sesi kontrol edin (vuruş var mı?); yine de koymak için --min-confidence 0 (MCP: minConfidence 0) verin", "minConfidence"));
                return fail;
            }
            if (markerLabel != null) foreach (JToken t in BeatPlacement.MarkerBatch(q.Selected, markerLabel)) batch.Add(t);
            if (effect != null) foreach (JToken t in BeatPlacement.EffectBatch(q.Selected, effect, offsetMs)) batch.Add(t);
            session = new EditorSession(input.Doc, effects);
            if (batch.Count == 0) return new CommandResult();
            return session.ExecuteBatch(batch);
        }

        // ------------------------------------------------------------------ silence

        public static JObject SilenceReport(AnalysisInput input, string mediaId, double thresholdDb, long minMs, CancellationToken ct, out EngineError error)
        {
            error = null;
            MessageText err;
            AnalyzedMedia src = ProjectAnalysis.PickAudioSourceText(input.Media, mediaId, false, out err);
            if (src == null) { error = new EngineError(NoAudioCode, err, "ses izli bir klip ekleyin; --media md_N ile medya seçin", mediaId ?? "media"); return null; }
            MediaAnalysis a = src.Analysis;
            List<SilenceSpan> spans;
            bool isDefault = Math.Abs(thresholdDb - a.SilenceThresholdDb) < 1e-9 && minMs == a.SilenceMinMs;
            if (isDefault) spans = a.Silences;
            else spans = SilenceDetector.Detect(src.Media.Path, thresholdDb, minMs, a.SourceDurationMs, ct);   // başka eşik: önbelleğe yazılmaz
            if (input.IsProject) spans = ProjectAnalysis.SilencesInProject(input.Doc, src, spans);
            var arr = new JArray();
            foreach (SilenceSpan s in spans) arr.Add(new JObject { ["startMs"] = s.StartMs, ["endMs"] = s.EndMs, ["durationMs"] = s.EndMs - s.StartMs });
            return new JObject
            {
                ["ok"] = true,
                ["source"] = new JObject { ["mediaId"] = src.Media.Id, ["path"] = src.Media.Path },
                ["timeBase"] = input.IsProject ? "project" : "source",
                ["thresholdDb"] = thresholdDb,
                ["minMs"] = minMs,
                ["count"] = spans.Count,
                ["silences"] = arr,
                ["note"] = "Yalnız öneri listesi: hiçbir kesme uygulanmadı. Kesmek için öğrencinin/kullanıcının onayı gerekir."
            };
        }

        // ------------------------------------------------------------------ loudness

        public static JObject LoudnessReport(AnalysisInput input, string mediaId, out EngineError error)
        {
            error = null;
            MessageText err;
            AnalyzedMedia src = ProjectAnalysis.PickAudioSourceText(input.Media, mediaId, false, out err);
            if (src == null) { error = new EngineError(NoAudioCode, err, "ses izli bir klip ekleyin; --media md_N ile medya seçin", mediaId ?? "media"); return null; }
            LoudnessResult l = src.Analysis.Loudness;
            if (l == null) { error = new EngineError(NoAudioCode, "Bu medyada ses yüksekliği ölçülemedi.", "analizi --force ile yenileyin", "media"); return null; }
            List<LoudnessPoint> series;
            if (input.IsProject) series = ProjectAnalysis.LoudnessInProject(input.Doc, src);
            else series = l.ShortTerm.ToList();
            LoudnessPoint loudest = series.OrderByDescending(p => p.Lufs).ThenBy(p => p.AtMs).FirstOrDefault();
            var arr = new JArray();
            foreach (LoudnessPoint p in series) arr.Add(new JObject { ["atMs"] = p.AtMs, ["lufs"] = p.Lufs });
            var o = new JObject
            {
                ["ok"] = true,
                ["source"] = new JObject { ["mediaId"] = src.Media.Id, ["path"] = src.Media.Path },
                ["timeBase"] = input.IsProject ? "project" : "source",
                ["integratedLufs"] = l.IntegratedLufs,
                ["lra"] = l.Lra,
                ["truePeakDbtp"] = l.TruePeakDbtp,
                ["shortTermLufs"] = arr,
                ["note"] = "shortTermLufs: her saniyede biten 400 ms'lik anlık ses yüksekliği (LUFS); sosyal medya hedefi entegre −14 LUFS, gerçek tepe ≤ −1 dBTP."
            };
            if (loudest != null && loudest.Lufs > LoudnessMeter.Floor) o["loudest"] = new JObject { ["atMs"] = loudest.AtMs, ["lufs"] = loudest.Lufs };
            return o;
        }

        // ------------------------------------------------------------------ lint

        public static JObject LintReport(ProjectDocument doc, IEffectSource effects, bool fast, IList<AnalyzedMedia> cachedAnalyses, IProgress<double> progress, CancellationToken ct)
        {
            List<LintFinding> findings = ProjectLint.CheckStatic(doc, cachedAnalyses);
            if (!fast) findings = ProjectLint.Combine(findings, ProjectLint.CheckRendered(doc, effects, progress, ct));   // G86: ölçülen flaş, sayımın yerine geçer
            int errors = findings.Count(f => f.Severity == LintFinding.Error);
            var arr = new JArray();
            foreach (LintFinding f in findings) arr.Add(f.ToJObject());
            return new JObject
            {
                ["ok"] = errors == 0,
                ["fast"] = fast,
                ["errorCount"] = errors,
                ["warningCount"] = findings.Count(f => f.Severity == LintFinding.Warning),
                ["infoCount"] = findings.Count(f => f.Severity == LintFinding.Info),
                ["findings"] = arr
            };
        }

        // ------------------------------------------------------------------ moments

        public static JObject MomentsReport(ProjectDocument doc, IList<AnalyzedMedia> analyses, int count, out List<long> times)
        {
            List<Moment> found = Moments.Find(doc, analyses, count);
            times = found.Select(m => m.AtMs).ToList();
            var arr = new JArray();
            foreach (Moment m in found) arr.Add(m.ToJObject());
            return new JObject { ["ok"] = true, ["count"] = found.Count, ["moments"] = arr };
        }
    }
}
