using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MyProject.Video;
using MyProject.Video.Analysis;

namespace MyProject.Engine.Analysis
{
    /// <summary>
    /// Medya analizini hesaplar ve çalışma kopyasının yanındaki analysis.json'da saklar.
    /// Önbellek geçerliliği: şema + çözümleyici sürümü aynı, kaynak dosyanın boyutu ve son değişiklik zamanı aynı.
    /// Kaynak değişirse yeniden hesaplanır; önbellek isabetinde dosya yeniden YAZILMAZ ve ffmpeg çalışmaz.
    /// Yazma: önce .part, doğrula (geri oku), sonra taşı (CLAUDE.md: yarım dosya kalmasın).
    /// </summary>
    public static class AnalysisCache
    {
        /// <summary>Önbellekten geçerli analizi okur; yoksa/geçersizse null. ffmpeg çalıştırmaz.</summary>
        public static MediaAnalysis TryLoad(string mediaPath)
        {
            string sidecar = MediaAnalysis.SidecarPath(mediaPath);
            if (!File.Exists(mediaPath) || !File.Exists(sidecar)) return null;
            MediaAnalysis a;
            try { a = MediaAnalysis.TryParse(File.ReadAllText(sidecar)); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            if (a == null) return null;
            long size, modified;
            Fingerprint(mediaPath, out size, out modified);
            return a.SourceSizeBytes == size && a.SourceModifiedUnixMs == modified ? a : null;
        }

        /// <summary>
        /// Önbelleği kullanır (force değilse); yoksa hesaplar ve yazar. isVideo: sahne kesmeleri de bulunsun.
        /// Kesin analiz (<see cref="MediaAnalysis.Exact"/>: kodla üretilen müzik) dosya değişmediyse force ile de EZİLMEZ.
        /// </summary>
        public static MediaAnalysis GetOrCompute(string mediaPath, bool isVideo, bool force, out bool fromCache, IProgress<double> progress = null, CancellationToken ct = default(CancellationToken), IMediaBackend media = null)
        {
            MediaAnalysis cached = TryLoad(mediaPath);
            // video istendi ama önbellekte video bölümü yoksa (ses olarak analiz edilmişti) yeniden hesapla
            if (cached != null && (!force || cached.Exact) && (!isVideo || cached.HasVideo)) { fromCache = true; return cached; }
            fromCache = false;
            MediaAnalysis a = Compute(mediaPath, isVideo, progress, ct, media);
            Save(mediaPath, a);
            return a;
        }

        /// <summary>Ses (vuruş/onset), sessizlik, ses yüksekliği ve (video ise) sahne kesmelerini PARALEL ffmpeg süreçleriyle hesaplar; sonuç belirlenimlidir.</summary>
        public static MediaAnalysis Compute(string mediaPath, bool isVideo, IProgress<double> progress = null, CancellationToken ct = default(CancellationToken), IMediaBackend media = null)
        {
            if (string.IsNullOrWhiteSpace(mediaPath)) throw new ArgumentException("Medya yolu boş olamaz.", "mediaPath");
            if (!File.Exists(mediaPath)) throw new FileNotFoundException("Medya dosyası bulunamadı: " + mediaPath, mediaPath);

            var a = new MediaAnalysis();
            long size, modified;
            Fingerprint(mediaPath, out size, out modified);
            a.SourceSizeBytes = size;
            a.SourceModifiedUnixMs = modified;

            bool hasAudio = AudioReader.HasAudioStream(mediaPath);
            Task<List<SilenceSpan>> silenceTask = null;
            Task<LoudnessResult> loudnessTask = null;
            Task<SceneDetectResult> sceneTask = null;
            if (hasAudio)
            {
                silenceTask = Task.Run(() => SilenceDetector.Detect(mediaPath, SilenceDetector.DefaultThresholdDb, SilenceDetector.DefaultMinMs, null, ct), ct);
                loudnessTask = Task.Run(() => LoudnessMeter.Measure(mediaPath, ct), ct);
            }
            if (isVideo) sceneTask = Task.Run(() => SceneDetector.Detect(mediaPath, 0.4, null, ct), ct);

            AudioAnalysisResult audio;
            try { audio = AudioAnalyzer.Analyze(mediaPath, progress, ct); }
            catch (Exception) { WaitQuietly(silenceTask, loudnessTask, sceneTask); throw; }

            a.HasAudio = audio.HasAudio;
            a.SourceDurationMs = audio.DurationMs;
            a.Bpm = audio.Bpm;
            a.Confidence = audio.Confidence;
            a.Beats.AddRange(audio.Beats);
            a.Onsets.AddRange(audio.Onsets);
            a.Levels = audio.Levels;   // G60
            a.Structure = audio.Structure;   // G77
            a.Warnings.AddRange(audio.Warnings);
            try
            {
                if (silenceTask != null) a.Silences.AddRange(silenceTask.Result);
                if (loudnessTask != null) a.Loudness = loudnessTask.Result;
            }
            catch (AggregateException ex)
            {
                WaitQuietly(sceneTask);
                throw ex.InnerException ?? ex;
            }
            if (sceneTask != null)
            {
                try
                {
                    SceneDetectResult scenes = sceneTask.Result;
                    a.HasVideo = true;
                    foreach (SceneCut c in scenes.Cuts) a.SceneCuts.Add(new SceneCutInfo { AtMs = c.AtMs, Score = double.IsNaN(c.Score) ? (double?)null : c.Score });
                    a.Warnings.AddRange(scenes.Warnings);
                }
                catch (AggregateException ex)
                {
                    Exception inner = ex.InnerException ?? ex;
                    if (inner is OperationCanceledException) throw inner;
                    a.HasVideo = true;   // sahne taraması çalışmadı: boş liste + uyarı (ses analizi yine geçerli)
                    a.Warnings.Add("Sahne kesmeleri bulunamadı: " + inner.Message);
                }
            }
            if (a.SourceDurationMs <= 0 && isVideo)
            {
                try { a.SourceDurationMs = (long)Math.Round((media ?? MediaBackends.Default).Probe.Probe(mediaPath).Duration.TotalMilliseconds); }
                catch (InvalidDataException) { }
            }
            return a;
        }

        /// <summary>Kaynak dosyanın parmak izini (boyut, değişiklik zamanı) analize yazıp kaydeder: analizi hesaplamadan BİLEN üretici için.</summary>
        public static void SaveFor(string mediaPath, MediaAnalysis a)
        {
            long size, modified;
            Fingerprint(mediaPath, out size, out modified);
            a.SourceSizeBytes = size;
            a.SourceModifiedUnixMs = modified;
            Save(mediaPath, a);
        }

        /// <summary>.part → doğrula → taşı. Yazılamazsa (salt okunur klasör) istisna: analiz yine de bellekte kullanılabilir, çağıran yakalar.</summary>
        public static void Save(string mediaPath, MediaAnalysis a)
        {
            string sidecar = MediaAnalysis.SidecarPath(mediaPath);
            string part = sidecar + ".part";
            string json = a.ToJson();
            try
            {
                File.WriteAllText(part, json, new System.Text.UTF8Encoding(false));
                if (MediaAnalysis.TryParse(File.ReadAllText(part)) == null)
                    throw new InvalidDataException("Analiz dosyası yazıldıktan sonra geri okunamadı: " + part);
                if (File.Exists(sidecar)) File.Delete(sidecar);
                File.Move(part, sidecar);
            }
            finally
            {
                try { if (File.Exists(part)) File.Delete(part); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static void Fingerprint(string path, out long size, out long modifiedUnixMs)
        {
            var fi = new FileInfo(path);
            size = fi.Length;
            modifiedUnixMs = (long)(fi.LastWriteTimeUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        private static void WaitQuietly(params Task[] tasks)
        {
            foreach (Task t in tasks)
            {
                if (t == null) continue;
                try { t.Wait(); }
                catch (AggregateException) { }
            }
        }
    }
}
