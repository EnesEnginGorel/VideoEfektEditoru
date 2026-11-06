using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace MyProject.UI.Editor
{
    /// <summary>Zaman çizgisine eklenecek bir medyanın bilinen bilgileri (ffprobe / içe aktarma / görüntü başlığından).</summary>
    internal sealed class ProbedMedia
    {
        public string Kind;            // MediaRef.VideoKind | AudioKind | ImageKind
        public string Path;            // belgeye yazılacak yol (video: çalışma kopyası)
        public string SourcePath;      // kullanıcının orijinal dosyası (video)
        public long DurationMs;        // video/ses süresi; görüntüde 0
        public int Width, Height;      // video/görüntü
        public bool? HasAudio;         // yalnız video
        public string DisplayName { get { return System.IO.Path.GetFileName(SourcePath ?? Path); } }
    }

    /// <summary>
    /// "Medya ekle" ve Explorer'dan bırakma: medyayı yoklar ve eklemek için komut dizisini (tek Batch = tek geri al adımı) kurar.
    /// İş mantığı değil, komut kurucu: karar ("hangi ize?") burada, ama belgeyi değiştiren yalnız EditorSession komutlarıdır.
    /// </summary>
    internal static class MediaAdder
    {
        /// <summary>Video dışındaki medyayı (ses, görüntü) yoklar. Hata metni (anlaşılır Türkçe) ya da null.</summary>
        public static string Probe(string path, out ProbedMedia media)
        {
            media = null;
            string kind = MediaFileKinds.KindOf(path);
            if (kind == null)
                return "'" + Path.GetFileName(path) + "' eklenemedi: dosya türü tanınmadı. Desteklenenler — " + MediaFileKinds.SupportedText() + ".";
            if (!File.Exists(path)) return "'" + Path.GetFileName(path) + "' bulunamadı.";
            try
            {
                if (kind == MediaRef.ImageKind)
                {
                    using (SKCodec codec = SKCodec.Create(path))
                    {
                        if (codec == null) return "'" + Path.GetFileName(path) + "' görüntü olarak okunamadı (bozuk ya da desteklenmeyen biçim).";
                        media = new ProbedMedia { Kind = kind, Path = Path.GetFullPath(path), Width = codec.Info.Width, Height = codec.Info.Height };
                    }
                    return null;
                }
                if (kind == MediaRef.AudioKind)
                {
                    long? ms = MediaStrips.ProbeAudioDurationMs(path);
                    if (!ms.HasValue) return "'" + Path.GetFileName(path) + "' içinde ses akışı bulunamadı ya da süresi okunamadı.";
                    media = new ProbedMedia { Kind = kind, Path = Path.GetFullPath(path), DurationMs = ms.Value };
                    return null;
                }
                return "'" + Path.GetFileName(path) + "' video: içe aktarma gerekir (ilerleme çubuğuyla).";
            }
            catch (Exception ex)
            {
                return "'" + Path.GetFileName(path) + "' okunamadı: " + ex.Message;
            }
        }

        /// <summary>İçe aktarılmış (çalışma kopyası hazır) videodan eklenecek medya bilgisi.</summary>
        public static ProbedMedia FromImport(ImportResult imported, string sourcePath)
        {
            VideoInfo info = imported.WorkingInfo;
            return new ProbedMedia
            {
                Kind = MediaRef.VideoKind,
                Path = imported.WorkingCopyPath,
                SourcePath = Path.GetFullPath(sourcePath),
                DurationMs = (long)Math.Round(info.Duration.TotalMilliseconds),
                Width = info.DisplayWidth,
                Height = info.DisplayHeight,
                HasAudio = info.HasAudio
            };
        }

        /// <summary>Zaman çizgisindeki süresi (ms): video/ses medya süresi, görüntü 3000.</summary>
        public static long LengthOf(ProbedMedia m)
        {
            return m.Kind == MediaRef.ImageKind ? 3000 : m.DurationMs;
        }

        /// <summary>
        /// Hangi ize: aynı türde (video/görüntü → video izi, ses → ses izi), [startMs, startMs+süre) aralığı BOŞ olan EN ÜST iz
        /// (önce 'hint' iz, sonra ekranda üstten aşağı). Yoksa null → addClip yeni iz açar.
        /// </summary>
        public static Track PickTrack(ProjectDocument doc, string kind, long startMs, long length, string hintTrackId)
        {
            string trackKind = kind == MediaRef.AudioKind ? ProjectDocument.AudioKind : ProjectDocument.VideoKind;
            var candidates = new List<Track>();
            Track hint = hintTrackId == null ? null : doc.FindTrack(hintTrackId);
            if (hint != null && hint.Kind == trackKind) candidates.Add(hint);
            for (int i = doc.Tracks.Count - 1; i >= 0; i--)
                if (doc.Tracks[i].Kind == trackKind && !candidates.Contains(doc.Tracks[i])) candidates.Add(doc.Tracks[i]);
            foreach (Track t in candidates)
                if (Timeline.OverlapWith(t, startMs, length, null) == null) return t;
            return null;
        }

        /// <summary>
        /// addMedia + addClip komut dizisi. Medya kimliği sayaçtan önceden bilinir ("md_" + sayaç + 1): Batch içinde ikinci komut onu kullanır.
        /// Yanlış tahmin olursa addClip "medya yok" der ve Batch bütünüyle geri alınır (yarım iş kalmaz).
        /// </summary>
        public static JArray BuildAdd(ProjectDocument doc, ProbedMedia m, long startMs, string hintTrackId, out long length, out string trackId)
        {
            length = LengthOf(m);
            Track track = PickTrack(doc, m.Kind, startMs, length, hintTrackId);
            trackId = track != null ? track.Id : null;
            int counter;
            doc.IdCounters.TryGetValue("md", out counter);
            string mdId = "md_" + (counter + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

            var add = new JObject { ["path"] = m.Path, ["kind"] = m.Kind };
            if (!string.IsNullOrEmpty(m.SourcePath)) add["sourcePath"] = m.SourcePath;
            if (m.Kind != MediaRef.ImageKind) add["durationMs"] = m.DurationMs;
            if (m.Kind != MediaRef.AudioKind) { add["width"] = m.Width; add["height"] = m.Height; }
            if (m.Kind == MediaRef.VideoKind && m.HasAudio.HasValue) add["hasAudio"] = m.HasAudio.Value;

            var clip = new JObject { ["media"] = mdId, ["startMs"] = startMs };
            if (track != null) clip["track"] = track.Id;
            if (m.Kind == MediaRef.ImageKind) clip["durationMs"] = length;

            return new JArray
            {
                new JObject { ["command"] = "addMedia", ["args"] = add },
                new JObject { ["command"] = "addClip", ["args"] = clip }
            };
        }
    }
}
