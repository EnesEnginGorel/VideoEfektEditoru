using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MyProject.Video.Analysis;

namespace MyProject.Engine.Analysis
{
    /// <summary>G46 sınırları (komut ve arayüz aynı sayıyı kullanır).</summary>
    public static class IntentLimits
    {
        /// <summary>placeOnBeats tek komutta en çok bu kadar öğe koyar.</summary>
        public const int MaxPlaced = 400;
    }

    /// <summary>G46: en yakın vuruşu bulma (vuruşa hizalama için). Vuruşlar zamana göre sıralı olmalı.</summary>
    public static class BeatSnap
    {
        /// <summary>
        /// atMs'e en yakın vuruşun anını döner (eşit uzaklıkta öncekini); vuruş listesi boşsa null.
        /// Gözle: zaman çizgisinde bir noktayı iki yana bakarak en yakın dikey vuruş çizgisine "yapıştırmak" gibi.
        /// </summary>
        public static long? Nearest(IList<long> sortedBeatMs, long atMs)
        {
            if (sortedBeatMs == null || sortedBeatMs.Count == 0) return null;
            int lo = 0, hi = sortedBeatMs.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (sortedBeatMs[mid] < atMs) lo = mid + 1; else hi = mid;
            }
            long best = sortedBeatMs[lo];
            if (lo > 0 && atMs - sortedBeatMs[lo - 1] <= Math.Abs(best - atMs)) best = sortedBeatMs[lo - 1];
            return best;
        }

        /// <summary>Vuruş anları (tekrarsız, sıralı).</summary>
        public static List<long> Times(IEnumerable<ProjectBeat> beats)
        {
            return beats.Select(b => b.AtMs).Distinct().OrderBy(x => x).ToList();
        }
    }

    /// <summary>Kesilecek tek bir sessiz aralık (proje zamanında; başlangıç dahil, bitiş dahil değil).</summary>
    public sealed class SilenceCut
    {
        public string TrackId { get; set; }
        public string ClipId { get; set; }
        public long StartMs { get; set; }
        public long EndMs { get; set; }
        public long LengthMs { get { return EndMs - StartMs; } }
    }

    /// <summary>
    /// G46: "sessiz yerleri kes" planı (komut DEĞİL: yalnız plan çıkarır; uygulayan cutSilences komutudur, arayüz önce bu planı gösterir = dryRun).
    /// Her sessizlik aralığı için padding bırakılır: [başlangıç + padding, bitiş - padding) kesilir (konuşmanın başı/sonu yutulmasın).
    /// Aralık klibin kenarına dayanıyorsa (klibin başı/sonu sessizlik) o kenarda padding bırakılmaz: orada bitişik ses yok.
    /// </summary>
    public static class SilenceCutPlanner
    {
        /// <summary>Bundan kısa kesim anlamsız (1-2 kare); atlanır.</summary>
        public const long MinCutMs = 40;

        public sealed class PlanResult
        {
            public List<SilenceCut> Cuts { get; } = new List<SilenceCut>();
            public List<string> Warnings { get; } = new List<string>();
            /// <summary><see cref="Warnings"/> ile aynı sırada, çeviri anahtarlı (G87).</summary>
            public List<MessageText> WarningItems { get; } = new List<MessageText>();
            internal void AddWarning(MessageText warning) { Warnings.Add(warning.Text); WarningItems.Add(warning); }
            public AnalyzedMedia Source { get; set; }
            public long TotalCutMs { get { return Cuts.Sum(c => c.LengthMs); } }
        }

        /// <summary>
        /// Plan çıkarır. clipId verilmişse yalnız o klip; yoksa kaynak medyanın bütün klipleri. Hata varsa error dolar ve null döner.
        /// Başka eşik/süre istenirse sessizlik ffmpeg ile yeniden aranır (önbelleğe yazılmaz); varsayılanlar önbellekten gelir.
        /// </summary>
        public static PlanResult Plan(ProjectDocument doc, IList<AnalyzedMedia> all, string clipId, string mediaId, double thresholdDb, long minMs, long paddingMs,
            CancellationToken ct, out EngineError error)
        {
            error = null;
            if (clipId != null)
            {
                ClipItem one = doc.FindClip(clipId);
                if (one == null || one.IsImage)
                {
                    error = new EngineError(ErrorCodes.NotFound, Msg.T("engine.analysis.noVideoAudioClipWithId", "'{0}' kimlikli video/ses klibi bulunamadı.", clipId),
                        Suggest.Hint(clipId, doc.Tracks.SelectMany(t => t.Clips).Where(x => !x.IsImage).Select(x => x.Id), Msg.T("engine.label.clipIds", "kliplerin kimlikleri")), "clip");
                    return null;
                }
                if (mediaId != null && mediaId != one.Media)
                {
                    error = new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.analysis.clipIsBoundToMediaWhich", "'{0}' klibi '{1}' medyasına bağlı, 'media' ile verilen '{2}' ile uyuşmuyor.", clipId, one.Media, mediaId),
                        Msg.T("engine.analysis.giveOnlyClipOrUseFor", "yalnız 'clip' verin ya da 'media' için '{0}' kullanın", one.Media), "media");
                    return null;
                }
                mediaId = one.Media;
            }

            MessageText why;
            AnalyzedMedia src = AnalysisAccess.PickSource(all, mediaId, false, out why);
            if (src == null)
            {
                bool missing = why.Text == AnalysisAccess.MissingMessage;
                error = new EngineError(missing ? AnalysisAccess.MissingCode : ErrorCodes.NoMedia, why, AnalysisAccess.AnalyzeHintText, mediaId ?? "media");
                return null;
            }

            MediaAnalysis a = src.Analysis;
            List<SilenceSpan> spans;
            bool sameThreshold = Math.Abs(thresholdDb - a.SilenceThresholdDb) < 1e-9;
            if (sameThreshold && minMs >= a.SilenceMinMs) spans = a.Silences.Where(s => s.EndMs - s.StartMs >= minMs).ToList();   // önbellek yeter (daha uzun aralıklar süzülür)
            else
            {
                try { spans = SilenceDetector.Detect(src.Media.Path, thresholdDb, minMs, a.SourceDurationMs, ct); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (ex is InvalidOperationException || ex is System.IO.IOException)
                {
                    error = new EngineError(ErrorCodes.MediaDecodeFailed, Msg.T("engine.analysis.couldNotSearchForSilence", "Sessizlik aranamadı ({0}): {1}", src.Media.Id, ex.Message),
                        Msg.T("engine.analysis.checkTheFileAndFfmpegWith", "dosyayı ve ffmpeg'i kontrol edin; varsayılan eşikle (-35 dB, 400 ms) önbellekten denenebilir"), "thresholdDb");
                    return null;
                }
            }

            var result = new PlanResult { Source = src };
            foreach (Track t in doc.Tracks)
                foreach (ClipItem c in t.Clips)
                {
                    if (c.Media != src.Media.Id || c.IsImage) continue;
                    if (clipId != null && c.Id != clipId) continue;
                    foreach (SilenceSpan s in spans)
                    {
                        long ra = Math.Max(s.StartMs, c.InMs), rb = Math.Min(s.EndMs, c.OutMs);
                        if (rb <= ra) continue;
                        long? ps = ProjectAnalysis.SourceToProjectMs(c, c.Reverse ? rb : ra), pe = ProjectAnalysis.SourceToProjectMs(c, c.Reverse ? ra : rb);
                        if (!ps.HasValue || !pe.HasValue || pe.Value <= ps.Value) continue;
                        // ters klipte klibin BAŞI kaynağın sonudur (outMs)
                        bool atStart = c.Reverse ? rb >= c.OutMs : ra <= c.InMs, atEnd = c.Reverse ? ra <= c.InMs : rb >= c.OutMs;
                        if (atStart && atEnd)
                        {
                            result.AddWarning(Msg.T("engine.analysis.theWholeOfClipLooksSilent", "'{0}' klibinin tamamı sessiz görünüyor; klibi tümden silmemek için atlandı (silmek isterseniz removeItem).", c.Id));
                            continue;
                        }
                        long cs = ps.Value + (atStart ? 0 : paddingMs), ce = pe.Value - (atEnd ? 0 : paddingMs);
                        if (ce - cs < MinCutMs) continue;
                        result.Cuts.Add(new SilenceCut { TrackId = t.Id, ClipId = c.Id, StartMs = cs, EndMs = ce });
                    }
                }
            result.Cuts.Sort((x, y) => { int k = string.CompareOrdinal(x.TrackId, y.TrackId); return k != 0 ? k : x.StartMs.CompareTo(y.StartMs); });
            return result;
        }
    }

    /// <summary>Niyet komutları ve arayüz için ortak: analizi ÖNBELLEKTEN oku (komut içinde ffmpeg çalışmaz) + anlaşılır "önce analiz" hatası.</summary>
    public static class AnalysisAccess
    {
        public const string MissingCode = "ANALYSIS_MISSING";
        public const string MissingMessage = "Bu proje için ses analizi yok (vuruş/sessizlik bilgisi alınmamış).";
        internal static MessageText MissingText { get { return Msg.T("engine.analysis.thereIsNoAudioAnalysis", MissingMessage); } }
        public const string AnalyzeHint = "önce analiz edin: vfxcli analyze proje.vfxproj (MCP: analyze aracı) ya da editörde ♪ Vuruşlar → Vuruşları bul; sonra komutu yeniden deneyin";
        internal static MessageText AnalyzeHintText { get { return Msg.T("engine.analysis.analyzeFirst", AnalyzeHint); } }

        /// <summary>Yalnız önbellekteki analizler (ffmpeg yok).</summary>
        public static List<AnalyzedMedia> Cached(ProjectDocument doc)
        {
            return ProjectAnalysis.AnalyzeAll(doc, false, null, CancellationToken.None, true);
        }

        /// <summary>
        /// Kaynak medyayı seçer. Hiçbir aday medyanın analizi yoksa MissingMessage döner (çağıran ANALYSIS_MISSING hatası yapar);
        /// aksi halde ProjectAnalysis.PickAudioSource'un seçimi ve hata iletisi.
        /// </summary>
        public static AnalyzedMedia PickSource(IList<AnalyzedMedia> all, string mediaId, bool beats, out MessageText error)
        {
            error = null;
            bool anyAnalysis = all.Any(a => a.Analysis != null);
            if (!anyAnalysis && all.Any(a => a.Error == null))
            {
                // Medya var, dosyası var, ama analysis.json yok
                if (mediaId == null || all.Any(a => a.Media.Id == mediaId)) { error = MissingText; return null; }
            }
            return ProjectAnalysis.PickAudioSourceText(all, mediaId, beats, out error);
        }
    }

    /// <summary>Editörün vuruş çizgileri için: seçilen ses kaynağı + proje zamanındaki vuruşlar.</summary>
    public sealed class BeatGrid
    {
        public AnalyzedMedia Source { get; set; }
        public List<ProjectBeat> Beats { get; set; }
        public double Bpm { get { return Source.Analysis.Bpm; } }
        public double Confidence { get { return Source.Analysis.Confidence; } }
    }

    /// <summary>
    /// Arayüz için hafif vuruş ızgarası: analysis.json'lar bir kez okunur (medya havuzu değişince ya da Invalidate'ten sonra yeniden), sonra her belge
    /// değişikliğinde yalnız proje zamanına çevirme yapılır (klip taşınınca çizgiler de kayar). ffmpeg ÇALIŞTIRMAZ; analiz yoksa null.
    /// </summary>
    public sealed class BeatGridCache
    {
        private readonly Dictionary<string, MediaAnalysis> _byMedia = new Dictionary<string, MediaAnalysis>(StringComparer.Ordinal);
        private string _signature;

        /// <summary>Analiz yeni yazıldı: sonraki Get dosyaları yeniden okur.</summary>
        public void Invalidate() { _signature = null; _analysesSignature = null; }

        private List<AnalyzedMedia> _analyses;
        private string _analysesSignature;

        /// <summary>
        /// G95: <see cref="AnalysisAccess.Cached"/> ile aynı liste, dosyalar yalnız medya havuzu değişince okunur; kliplerin kapladığı süre her çağrıda
        /// güncellenir. <see cref="EditorSession.PlanBeats"/>'e verilir (kaydırıcı oynarken her seferinde diske gidilmesin).
        /// </summary>
        public List<AnalyzedMedia> Analyses(ProjectDocument doc)
        {
            string sig = string.Join("|", doc.MediaPool.Select(m => m.Id + "=" + m.Kind + "=" + m.Path + "=" + ManualTempo.KeyOf(m)));   // G99: tempo değişince de
            if (sig != _analysesSignature) { _analyses = AnalysisAccess.Cached(doc); _analysesSignature = sig; }
            foreach (AnalyzedMedia a in _analyses) a.CoverageMs = ProjectAnalysis.CoverageOf(doc, a.Media.Id);
            return _analyses;
        }

        public BeatGrid Get(ProjectDocument doc)
        {
            string sig = string.Join("|", doc.MediaPool.Where(m => m.Kind != MediaRef.ImageKind).Select(m => m.Id + "=" + m.Path));
            if (sig != _signature)
            {
                _signature = sig;
                _byMedia.Clear();
                foreach (MediaRef m in doc.MediaPool)
                {
                    if (m.Kind == MediaRef.ImageKind || string.IsNullOrEmpty(m.Path)) continue;
                    MediaAnalysis a = AnalysisCache.TryLoad(m.Path);
                    if (a != null) _byMedia[m.Id] = a;
                }
            }
            if (_byMedia.Count == 0) return null;
            var all = new List<AnalyzedMedia>();
            foreach (MediaRef m in doc.MediaPool)
            {
                MediaAnalysis a;
                if (!_byMedia.TryGetValue(m.Id, out a)) continue;
                // G99: dosyadan okunan analiz saklanır, elle tempo her çağrıda üstüne konur (tempo değişince dosya yeniden okunmaz)
                all.Add(new AnalyzedMedia { Media = m, Analysis = ManualTempo.Apply(m, a), DetectedBpm = a.Bpm, FromCache = true, CoverageMs = ProjectAnalysis.CoverageOf(doc, m.Id) });
            }
            MessageText err;
            AnalyzedMedia src = ProjectAnalysis.PickAudioSourceText(all, null, true, out err);
            if (src == null || src.Analysis.Beats.Count == 0) return null;
            List<ProjectBeat> beats = ProjectAnalysis.BeatsInProject(doc, src);
            return beats.Count == 0 ? null : new BeatGrid { Source = src, Beats = beats };
        }
    }
}
