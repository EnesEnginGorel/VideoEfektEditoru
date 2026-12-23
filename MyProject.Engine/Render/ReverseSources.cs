using MyProject.Effects;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using MyProject.Video;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// G68: ters bir klibin çalışma kopyası. Klibin kaynak aralığı [FirstFrame, EndFrame) karedir; kopyanın j. karesi kaynağın
    /// (EndFrame − 1 − j). karesidir. Bu yüzden ters klibi çizmek kopyayı DÜZ oynatmaktır (normal klip kadar hızlı).
    /// </summary>
    public sealed class ReverseSource
    {
        public string ClipId { get; internal set; }
        /// <summary>Klibin kendi medyası (asıl kaynak).</summary>
        public MediaRef Media { get; internal set; }
        public ReverseRequest Request { get; internal set; }
        public string Path { get; internal set; }
        public long FirstFrame { get { return Request.FirstFrame; } }
        public long FrameCount { get { return Request.FrameCount; } }
        public long EndFrame { get { return Request.FirstFrame + Request.FrameCount; } }
        /// <summary>Kopyanın süresi, ms.</summary>
        public long DurationMs { get { return (long)Math.Round(TimeMap.MsOfFrame(Request.Fps, Request.FrameCount)); } }
        public bool IsReady { get { return File.Exists(Path); } }

        /// <summary>
        /// Klibin kaynakta "sourceMs" konumunda göstermesi gereken KOPYA karesi: sondan kat edilen süre (outMs − sourceMs) kareye çevrilir.
        /// </summary>
        public long ProxyFrame(ClipItem clip, double sourceMs)
        {
            long j = TimeMap.FrameAtMs(Request.Fps, (long)Math.Round(clip.OutMs - sourceMs));
            return Math.Max(0, Math.Min(FrameCount - 1, j));
        }

        /// <summary>Kopyayı medya gibi gösterir (ses karıştırıcı bunu açar).</summary>
        public MediaRef AsMedia()
        {
            return new MediaRef
            {
                Id = Media.Id + "~" + System.IO.Path.GetFileNameWithoutExtension(Path), Kind = Media.Kind, Path = Path, DurationMs = DurationMs,
                Width = Media.Width, Height = Media.Height, HasAudio = Media.Kind == MediaRef.VideoKind ? (bool?)Request.HasAudio : null
            };
        }
    }

    /// <summary>
    /// G68: ters kliplerin kaynak hesabı ve çalışma kopyalarının hazırlanması. Compositor (görüntü), AudioMixer (ses), RenderService
    /// (dışa aktarma öncesi hazırlık) ve arayüz (arka planda hazırlama) AYNI kuralı buradan okur.
    /// </summary>
    public static class ReverseSources
    {
        private static readonly ConcurrentDictionary<string, bool> AudioKnown = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Klip ters değilse (ya da medyası uygun değilse) null.</summary>
        public static ReverseSource Describe(ProjectDocument doc, ClipItem clip)
        {
            if (doc == null || clip == null || !clip.Reverse || clip.IsImage || clip.Media == null) return null;
            MediaRef media = doc.FindMedia(clip.Media);
            if (media == null || media.Kind == MediaRef.ImageKind || string.IsNullOrWhiteSpace(media.Path)) return null;
            FrameRate fps;
            if (!FrameRate.TryParse(doc.Fps, out fps) || !fps.IsValid) return null;

            long total = Math.Max(1, TimeMap.FrameAtMs(fps, media.DurationMs));
            long end = Math.Min(total, Math.Max(1, TimeMap.FrameAtMs(fps, clip.OutMs)));
            long first = Math.Max(0, Math.Min(end - 1, TimeMap.FrameAtMs(fps, clip.InMs)));

            bool video = media.Kind == MediaRef.VideoKind;
            if (video && (media.Width < 2 || media.Height < 2)) return null;
            var request = new ReverseRequest
            {
                SourcePath = media.Path,
                Fps = fps,
                FirstFrame = first,
                FrameCount = end - first,
                Width = video ? media.Width - media.Width % 2 : 0,
                Height = video ? media.Height - media.Height % 2 : 0,
                HasVideo = video,
                HasAudio = !video || HasAudio(media)
            };
            return new ReverseSource { ClipId = clip.Id, Media = media, Request = request, Path = ReverseProxy.PathFor(request) };
        }

        private static bool HasAudio(MediaRef media)
        {
            if (media.HasAudio.HasValue) return media.HasAudio.Value;
            bool known;
            if (AudioKnown.TryGetValue(media.Path, out known)) return known;
            if (!File.Exists(media.Path)) return false;
            known = AudioReader.HasAudioStream(media.Path);
            AudioKnown[media.Path] = known;
            return known;
        }

        /// <summary>Belgedeki ters klipler (iz sırasıyla).</summary>
        public static List<ReverseSource> All(ProjectDocument doc)
        {
            var list = new List<ReverseSource>();
            if (doc == null) return list;
            foreach (Track t in doc.Tracks)
                foreach (ClipItem c in t.Clips)
                {
                    ReverseSource s = c.Reverse ? Describe(doc, c) : null;
                    if (s != null) list.Add(s);
                }
            return list;
        }

        /// <summary>Henüz hazırlanmamış kopyalar (aynı dosyayı isteyen klipler bir kez). Kaynağı olmayanlar sayılmaz (medya hatası ayrıca bildirilir).</summary>
        public static List<ReverseSource> Missing(ProjectDocument doc)
        {
            var list = new List<ReverseSource>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ReverseSource s in All(doc))
                if (!s.IsReady && File.Exists(s.Media.Path) && seen.Add(s.Path)) list.Add(s);
            return list;
        }

        /// <summary>
        /// Eksik kopyaları sırayla hazırlar; ilerleme 0–1 (kare sayısına göre ağırlıklı). Hata olursa errors'a Türkçe açıklama yazar ve false.
        /// İptalde OperationCanceledException.
        /// </summary>
        public static bool EnsureAll(ProjectDocument doc, IProgress<double> progress, CancellationToken ct, List<EngineError> errors)
        {
            List<ReverseSource> missing = Missing(doc);
            if (missing.Count == 0) return true;
            long total = 0;
            foreach (ReverseSource s in missing) total += s.FrameCount;
            long done = 0;
            foreach (ReverseSource s in missing)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    ReverseProxy.Ensure(s.Request, progress == null ? null : new Part(progress, (double)done / total, (double)s.FrameCount / total), ct);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    if (errors != null)
                        errors.Add(new EngineError(ErrorCodes.MediaDecodeFailed, Msg.T("engine.export.couldNotPrepareTheReversedCopy", "'{0}' klibinin ters kopyası hazırlanamadı: {1}", s.ClipId, ex.Message),
                            Msg.T("engine.export.checkTheSourceVideoAndFree", "kaynak videoyu kontrol edin, diskte yer olduğundan emin olun; ya da ters oynatmayı kapatın: setClip {{\"id\":\"{0}\",\"reverse\":false}}", s.ClipId), s.ClipId + ".reverse"));
                    return false;
                }
                done += s.FrameCount;
            }
            return true;
        }

        /// <summary>
        /// Zaman çizgisinde projectMs anında klibin EKRANDA gösterdiği kaynak karesi (hız ve ters oynatma dahil): kareyi dondurma bunu kullanır,
        /// böylece donan kare kullanıcının oynatma kafasında gördüğü karedir.
        /// </summary>
        public static long ShownSourceFrame(ProjectDocument doc, ClipItem clip, FrameRate fps, long projectMs)
        {
            long frame = TimeMap.FrameAtMs(fps, projectMs);
            // Compositor ile aynı: yerel zaman klibin oturduğu kareden sayılır (G100)
            FrameSpan span = new FrameGrid(doc, fps).Of(clip);
            frame = Math.Max(span.StartFrame, Math.Min(Math.Max(span.StartFrame, span.EndFrame - 1), frame));
            long ms = clip.StartMs + (long)Math.Floor(TimeMap.MsOfFrame(fps, frame - span.StartFrame) + 1e-6);
            ms = Math.Min(Timeline.ClipEndMs(clip) - 1, ms);
            double source = Timeline.SourceMs(clip, ms);
            ReverseSource r = clip.Reverse ? Describe(doc, clip) : null;
            long k = r != null ? r.EndFrame - 1 - r.ProxyFrame(clip, source) : TimeMap.FrameAtMs(fps, (long)Math.Round(source));
            MediaRef media = doc.FindMedia(clip.Media);
            long last = media != null ? Math.Max(0, TimeMap.FrameAtMs(fps, media.DurationMs) - 1) : k;
            return Math.Max(0, Math.Min(last, k));
        }

        private sealed class Part : IProgress<double>
        {
            private readonly IProgress<double> _inner;
            private readonly double _offset, _span;
            public Part(IProgress<double> inner, double offset, double span) { _inner = inner; _offset = offset; _span = span; }
            public void Report(double value) { _inner.Report(_offset + _span * value); }
        }
    }
}
