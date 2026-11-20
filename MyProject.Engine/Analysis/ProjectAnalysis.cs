using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Analysis
{
    /// <summary>Projedeki bir medyanın analizi (ya da neden alınamadığı).</summary>
    public sealed class AnalyzedMedia
    {
        public MediaRef Media { get; set; }
        public MediaAnalysis Analysis { get; set; }
        public bool FromCache { get; set; }
        /// <summary>Analiz alınamadıysa Türkçe neden (dosya yok, bozuk…); Analysis null.</summary>
        public string Error { get; set; }
        /// <summary>Medya zaman çizgisinde ne kadar proje süresi kaplıyor (ms; klip uzunlukları toplamı) — kaynak seçimi için.</summary>
        public long CoverageMs { get; set; }
    }

    /// <summary>Proje zamanında bir vuruş (klibin başlangıcı, kırpma ve hız hesaba katılmış).</summary>
    public sealed class ProjectBeat
    {
        public long AtMs { get; set; }
        public double Strength { get; set; }
        public bool Downbeat { get; set; }
        public bool Accent { get; set; }
        public string MediaId { get; set; }
    }

    /// <summary>
    /// Proje düzeyi analiz: her ses/video medyası için analysis.json alınır (yeniden hesaplama yok, önbellekli), kaynak zamanları proje zamanına çevrilir.
    /// Çevirme: proje anı = klibin startMs'i + (kaynak anı − inMs) için geçen süre. Hız sabitse süre = fark / hız; hız eğrisi varsa Timeline ile aynı integral çözülür.
    /// Komut DEĞİL: yalnız okur; projeyi değiştiren her şey mevcut komutlara Batch ile gider (BeatPlacement).
    /// </summary>
    public static class ProjectAnalysis
    {
        /// <param name="cacheOnly">true: yalnız önbellekteki geçerli analizleri okur (ffmpeg çalıştırmaz); olmayan medyada Analysis null kalır, hata yazılmaz.</param>
        public static List<AnalyzedMedia> AnalyzeAll(ProjectDocument doc, bool force, Action<string> status = null, CancellationToken ct = default(CancellationToken), bool cacheOnly = false)
        {
            var list = new List<AnalyzedMedia>();
            foreach (MediaRef m in doc.MediaPool)
            {
                if (m.Kind != MediaRef.VideoKind && m.Kind != MediaRef.AudioKind) continue;
                list.Add(AnalyzeOne(m, force, cacheOnly, status, ct, CoverageOf(doc, m.Id)));
            }
            return list;
        }

        /// <summary>Tek medyanın analizi (önbellekli). coverageMs eksi ise (dosya girdisi) süre analizden alınır.</summary>
        public static AnalyzedMedia AnalyzeOne(MediaRef m, bool force, bool cacheOnly, Action<string> status, CancellationToken ct, long coverageMs = -1)
        {
            var am = new AnalyzedMedia { Media = m, CoverageMs = coverageMs };
            if (string.IsNullOrEmpty(m.Path) || !File.Exists(m.Path))
            {
                am.Error = "Medya dosyası bulunamadı: " + m.Path + " (" + m.Id + "). Dosyayı geri koyun ya da projeyi yeniden içe aktarın.";
                return am;
            }
            if (cacheOnly)
            {
                am.Analysis = AnalysisCache.TryLoad(m.Path);
                am.FromCache = am.Analysis != null;
            }
            else
            {
                try
                {
                    if (status != null) status(m.Id + " (" + Path.GetFileName(m.Path) + ") analizi alınıyor (önbellekte varsa hemen gelir)…");
                    bool cached;
                    am.Analysis = AnalysisCache.GetOrCompute(m.Path, m.Kind == MediaRef.VideoKind, force, out cached, null, ct);
                    am.FromCache = cached;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (ex is InvalidOperationException || ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException)
                {
                    am.Error = m.Id + " analiz edilemedi: " + ex.Message;
                }
            }
            if (am.CoverageMs < 0 && am.Analysis != null) am.CoverageMs = Math.Max(1, am.Analysis.SourceDurationMs);
            return am;
        }

        /// <summary>Klipleri bu medyaya bağlı, işitilebilir (sessiz izde olmayan) kliplerin toplam proje süresi.</summary>
        public static long CoverageOf(ProjectDocument doc, string mediaId)
        {
            long total = 0;
            foreach (Track t in doc.Tracks)
                foreach (ClipItem c in t.Clips)
                    if (c.Media == mediaId && !c.IsImage) total += Timeline.ClipLengthMs(c);
            return total;
        }

        /// <summary>
        /// Hangi medyanın sesini esas alalım: mediaId verilmişse o; yoksa zaman çizgisinde en çok yer kaplayan. beats=true ise: o medyanın vuruş güveni
        /// düşükken (&lt; 0,3) güveni yeterli başka bir medya varsa o (müzik izi, videonun kendi konuşma sesinden önce gelsin).
        /// </summary>
        public static AnalyzedMedia PickAudioSource(IList<AnalyzedMedia> all, string mediaId, bool beats, out string error)
        {
            error = null;
            var usable = all.Where(a => a.Analysis != null && a.Analysis.HasAudio && a.CoverageMs > 0).ToList();
            if (mediaId != null)
            {
                AnalyzedMedia chosen = all.FirstOrDefault(a => a.Media.Id == mediaId);
                if (chosen == null) { error = "Projede '" + mediaId + "' kimlikli medya yok; geçerli kimlikler: " + string.Join(", ", all.Select(a => a.Media.Id)) + "."; return null; }
                if (chosen.Analysis == null) { error = chosen.Error ?? (mediaId + " analiz edilemedi."); return null; }
                if (!chosen.Analysis.HasAudio) { error = mediaId + " medyasında ses izi yok."; return null; }
                return chosen;
            }
            if (usable.Count == 0)
            {
                string why = all.Count == 0 ? "Projede ses/video medyası yok." : "Projedeki hiçbir klibin ses izi yok ya da klipler zaman çizgisine konmamış.";
                var errs = all.Where(a => a.Error != null).Select(a => a.Error).ToList();
                error = why + (errs.Count > 0 ? " " + string.Join(" ", errs) : "");
                return null;
            }
            AnalyzedMedia best = usable.OrderByDescending(a => a.CoverageMs).ThenBy(a => a.Media.Id, StringComparer.Ordinal).First();
            if (beats && best.Analysis.Confidence < AudioAnalyzer.LowConfidence)
            {
                AnalyzedMedia alt = usable.Where(a => a.Analysis.Confidence >= AudioAnalyzer.LowConfidence)
                    .OrderByDescending(a => a.Analysis.Confidence).ThenBy(a => a.Media.Id, StringComparer.Ordinal).FirstOrDefault();
                if (alt != null) return alt;
            }
            return best;
        }

        /// <summary>Medyanın kaynak anını (ms) bir klipte proje anına çevirir; an klibin [inMs, outMs] dışındaysa null.</summary>
        public static long? SourceToProjectMs(ClipItem clip, double sourceMs)
        {
            if (clip.IsImage || sourceMs < clip.InMs - 1e-9 || sourceMs > clip.OutMs + 1e-9) return null;
            List<Keyframe> keys;
            clip.Animations.TryGetValue("speed", out keys);
            double local = Animatable.SolveTime(clip.Speed, keys, sourceMs - clip.InMs);
            if (double.IsInfinity(local) || double.IsNaN(local)) return null;
            return clip.StartMs + (long)Math.Round(local);
        }

        /// <summary>Klibin sesi duyuluyor mu (iz sessiz değil; başka iz solo ise solo olmayan iz susar).</summary>
        public static bool IsAudible(ProjectDocument doc, Track track)
        {
            if (track.Muted) return false;
            if (doc.Tracks.Any(t => t.Solo) && !track.Solo) return false;
            return true;
        }

        /// <summary>Medyanın vuruşları proje zamanında (klip başına, zaman sırasıyla; kırpılmış kısımdakiler atılır).</summary>
        public static List<ProjectBeat> BeatsInProject(ProjectDocument doc, AnalyzedMedia source)
        {
            var result = new List<ProjectBeat>();
            if (source.Analysis == null) return result;
            foreach (Track t in doc.Tracks)
            {
                if (!IsAudible(doc, t)) continue;
                foreach (ClipItem c in t.Clips)
                {
                    if (c.Media != source.Media.Id) continue;
                    foreach (BeatInfo b in source.Analysis.Beats)
                    {
                        long? at = SourceToProjectMs(c, b.AtMs);
                        if (!at.HasValue) continue;
                        result.Add(new ProjectBeat { AtMs = at.Value, Strength = b.Strength, Downbeat = b.Downbeat, Accent = b.Accent, MediaId = source.Media.Id });
                    }
                }
            }
            return result.OrderBy(b => b.AtMs).ToList();
        }

        /// <summary>Medyanın sessizlikleri proje zamanında: her aralık klibin [inMs, outMs] aralığıyla kesişir.</summary>
        public static List<SilenceSpan> SilencesInProject(ProjectDocument doc, AnalyzedMedia source)
        {
            return SilencesInProject(doc, source, source.Analysis == null ? new List<SilenceSpan>() : source.Analysis.Silences);
        }

        public static List<SilenceSpan> SilencesInProject(ProjectDocument doc, AnalyzedMedia source, IList<SilenceSpan> spans)
        {
            var result = new List<SilenceSpan>();
            foreach (Track t in doc.Tracks)
            {
                if (!IsAudible(doc, t)) continue;
                foreach (ClipItem c in t.Clips)
                {
                    if (c.Media != source.Media.Id || c.IsImage) continue;
                    foreach (SilenceSpan s in spans)
                    {
                        long a = Math.Max(s.StartMs, c.InMs), b = Math.Min(s.EndMs, c.OutMs);
                        if (b <= a) continue;
                        long? ps = SourceToProjectMs(c, a), pe = SourceToProjectMs(c, b);
                        if (ps.HasValue && pe.HasValue && pe.Value > ps.Value) result.Add(new SilenceSpan { StartMs = ps.Value, EndMs = pe.Value });
                    }
                }
            }
            return result.OrderBy(s => s.StartMs).ToList();
        }

        /// <summary>Medyanın sahne kesmeleri proje zamanında (kesmenin proje anı + puan).</summary>
        public static List<KeyValuePair<long, double?>> SceneCutsInProject(ProjectDocument doc, AnalyzedMedia source)
        {
            var result = new List<KeyValuePair<long, double?>>();
            if (source.Analysis == null) return result;
            foreach (Track t in doc.Tracks)
                foreach (ClipItem c in t.Clips)
                {
                    if (c.Media != source.Media.Id || c.IsImage || t.Hidden) continue;
                    foreach (SceneCutInfo cut in source.Analysis.SceneCuts)
                    {
                        long? at = SourceToProjectMs(c, cut.AtMs);
                        if (at.HasValue) result.Add(new KeyValuePair<long, double?>(at.Value, cut.Score));
                    }
                }
            return result.OrderBy(p => p.Key).ToList();
        }

        /// <summary>Kısa dönem ses yüksekliği serisi proje zamanında (kaynakta atMs → proje anı).</summary>
        public static List<LoudnessPoint> LoudnessInProject(ProjectDocument doc, AnalyzedMedia source)
        {
            var result = new List<LoudnessPoint>();
            if (source.Analysis == null || source.Analysis.Loudness == null) return result;
            foreach (Track t in doc.Tracks)
            {
                if (!IsAudible(doc, t)) continue;
                foreach (ClipItem c in t.Clips)
                {
                    if (c.Media != source.Media.Id || c.IsImage) continue;
                    foreach (LoudnessPoint p in source.Analysis.Loudness.ShortTerm)
                    {
                        long? at = SourceToProjectMs(c, p.AtMs);
                        if (at.HasValue) result.Add(new LoudnessPoint { AtMs = at.Value, Lufs = p.Lufs });
                    }
                }
            }
            return result.OrderBy(p => p.AtMs).ToList();
        }
    }

    /// <summary>Vuruşlara işaret/efekt koyma: filtreler + tek Batch'lik komut listesi (komut yazmaz; mevcut addMarker/addEffect komutlarını çağırır).</summary>
    public static class BeatPlacement
    {
        public const int MaxEvery = 16;

        public sealed class Filter
        {
            public double MinStrength { get; set; }
            public bool AccentsOnly { get; set; }
            /// <summary>1 = her vuruş; 2 = her 2.; 4 = her 4. (downbeat'ler). İlk downbeat'ten başlayarak sayılır (downbeat yoksa ilk vuruştan).</summary>
            public int Every { get; set; } = 1;
        }

        /// <summary>
        /// Önce "her N'inci" (tüm vuruş listesinde, ilk downbeat'e göre), sonra güç ve accent filtresi uygulanır.
        /// </summary>
        public static List<ProjectBeat> Select(IList<ProjectBeat> beats, Filter f)
        {
            if (f.Every < 1 || f.Every > MaxEvery)
                throw new ArgumentException("every 1–" + MaxEvery + " arasında olmalı (1 = her vuruş, 2 = her ikinci, 4 = her dördüncü/downbeat); verilen: " + f.Every + ".");
            int i0 = 0;
            for (int i = 0; i < beats.Count; i++) if (beats[i].Downbeat) { i0 = i; break; }
            var result = new List<ProjectBeat>();
            for (int i = 0; i < beats.Count; i++)
            {
                int rel = i - i0;
                if (((rel % f.Every) + f.Every) % f.Every != 0) continue;
                ProjectBeat b = beats[i];
                if (b.Strength < f.MinStrength) continue;
                if (f.AccentsOnly && !b.Accent) continue;
                result.Add(b);
            }
            return result;
        }

        /// <summary>addMarker komutları (tek Batch için).</summary>
        public static JArray MarkerBatch(IEnumerable<ProjectBeat> beats, string label)
        {
            var batch = new JArray();
            foreach (ProjectBeat b in beats)
                batch.Add(new JObject { ["command"] = "addMarker", ["args"] = new JObject { ["atMs"] = Math.Max(0, b.AtMs), ["label"] = label } });
            return batch;
        }

        /// <summary>addEffect komutları: efekt offsetMs kadar önce başlar (negatif = vuruştan önce; 0'a kıstırılır).</summary>
        public static JArray EffectBatch(IEnumerable<ProjectBeat> beats, string effect, long offsetMs)
        {
            var batch = new JArray();
            foreach (ProjectBeat b in beats)
                batch.Add(new JObject { ["command"] = "addEffect", ["args"] = new JObject { ["effect"] = effect, ["startMs"] = Math.Max(0, b.AtMs + offsetMs) } });
            return batch;
        }

        public static JObject BeatJson(ProjectBeat b)
        {
            return new JObject { ["atMs"] = b.AtMs, ["strength"] = Math.Round(b.Strength, 3), ["downbeat"] = b.Downbeat, ["accent"] = b.Accent };
        }
    }
}
