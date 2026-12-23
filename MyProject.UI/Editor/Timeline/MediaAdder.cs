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
        public string SequenceFps;     // G83: PNG dizisi ise kare hızı (SourcePath = ilk kare); değilse null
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
                return UiText.F("media.unknownType", Path.GetFileName(path), MediaFileKinds.SupportedText());
            if (!File.Exists(path)) return UiText.F("media.notFound", Path.GetFileName(path));
            try
            {
                if (kind == MediaRef.ImageKind)
                {
                    using (SKCodec codec = SKCodec.Create(path))
                    {
                        if (codec == null) return UiText.F("media.badImage", Path.GetFileName(path));
                        media = new ProbedMedia { Kind = kind, Path = Path.GetFullPath(path), Width = codec.Info.Width, Height = codec.Info.Height };
                    }
                    return null;
                }
                if (kind == MediaRef.AudioKind)
                {
                    long? ms = MediaStrips.ProbeAudioDurationMs(path);
                    if (!ms.HasValue) return UiText.F("media.noAudio", Path.GetFileName(path));
                    media = new ProbedMedia { Kind = kind, Path = Path.GetFullPath(path), DurationMs = ms.Value };
                    return null;
                }
                return UiText.F("media.needsImport", Path.GetFileName(path));
            }
            catch (Exception ex)
            {
                return UiText.F("media.readFailed", Path.GetFileName(path), ex.Message);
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

        /// <summary>G83: içe aktarılmış PNG dizisinden eklenecek medya bilgisi (firstFrame = dizinin ilk karesi).</summary>
        public static ProbedMedia FromSequence(ImportResult imported, string firstFrame, FrameRate fps)
        {
            ProbedMedia media = FromImport(imported, firstFrame);
            media.SequenceFps = fps.ToString();
            return media;
        }

        /// <summary>Zaman çizgisindeki süresi (ms): video/ses medya süresi, görüntü 3000.</summary>
        public static long LengthOf(ProbedMedia m)
        {
            return m.Kind == MediaRef.ImageKind ? 3000 : m.DurationMs;
        }

        /// <summary>Ana video: en alttaki video katmanı (yoksa null).</summary>
        public static Track MainVideoTrack(ProjectDocument doc)
        {
            return doc.Tracks.FirstOrDefault(t => t.Kind == ProjectDocument.VideoKind);
        }

        public static long EndOf(Track t) { return t.Clips.Count == 0 ? 0 : t.Clips.Max(c => MyProject.Engine.Timeline.ClipEndMs(c)); }

        /// <summary>
        /// Ana video katmanı fotoğrafla mı başlıyor (henüz video yokken)? O zaman ilk video da sıranın sonuna gelir. Yalnız arka plan (üretici) varsa
        /// ilk video eskisi gibi kendi katmanında açılır ve tuvali belirler.
        /// </summary>
        public static bool StartsWithImages(ProjectDocument doc)
        {
            Track main = MainVideoTrack(doc);
            return main != null && main.Clips.Any(c => c.Generator == null);
        }

        /// <summary>
        /// addMedia + addClip komut dizisi. Medya kimliği sayaçtan önceden bilinir ("md_" + sayaç + 1): Batch içinde ikinci komut onu kullanır.
        /// Yanlış tahmin olursa addClip "medya yok" der ve Batch bütünüyle geri alınır (yarım iş kalmaz).
        /// </summary>
        public static JArray BuildAdd(ProjectDocument doc, ProbedMedia m, long startMs, string hintTrackId, int newTrackAt, out long length, out string trackId)
        {
            length = LengthOf(m);
            string kind = m.Kind == MediaRef.AudioKind ? ProjectDocument.AudioKind : ProjectDocument.VideoKind;
            Track hint = hintTrackId == null ? null : doc.FindTrack(hintTrackId);
            if (hint != null && (hint.Kind != kind || hint.Locked)) hint = null;
            // araya bırakıldı → yeni katman; belli katman → orası, doluysa hemen üstüne yeni katman; yoksa en üstteki boş katman, o da yoksa addClip açar
            var layer = new JArray();
            string track = null;
            trackId = null;
            if (newTrackAt >= 0) track = LayerCommands.AppendNewTrack(layer, kind, Math.Min(newTrackAt, doc.Tracks.Count));
            else if (hint != null && !LayerCommands.IsFree(hint, startMs, length)) track = LayerCommands.AppendNewTrack(layer, kind, LayerCommands.IndexAbove(doc, hint));
            else
            {
                Track free = hint ?? LayerCommands.FreeTrack(doc, kind, startMs, length);
                if (free != null) track = trackId = free.Id;
            }
            var clip = new JObject { ["media"] = NextMediaId(doc), ["startMs"] = startMs };
            if (track != null) clip["track"] = track;
            if (m.Kind == MediaRef.ImageKind) clip["durationMs"] = length;

            layer.Add(new JObject { ["command"] = "addMedia", ["args"] = AddMediaArgs(m) });
            layer.Add(new JObject { ["command"] = "addClip", ["args"] = clip });
            return layer;
        }

        /// <summary>Sıradaki addMedia'nın vereceği kimlik (belirlenimli sayaç).</summary>
        public static string NextMediaId(ProjectDocument doc)
        {
            int counter;
            doc.IdCounters.TryGetValue("md", out counter);
            return "md_" + (counter + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public static JObject AddMediaArgs(ProbedMedia m)
        {
            // G83: PNG dizisinde komut diziyi kendisi okur (kopya önbellekte hazır): ilk kare + fps verilir
            if (m.SequenceFps != null) return new JObject { ["path"] = m.SourcePath, ["sequence"] = true, ["fps"] = m.SequenceFps };
            var add = new JObject { ["path"] = m.Path, ["kind"] = m.Kind };
            if (!string.IsNullOrEmpty(m.SourcePath)) add["sourcePath"] = m.SourcePath;
            if (m.Kind != MediaRef.ImageKind) add["durationMs"] = m.DurationMs;
            if (m.Kind != MediaRef.AudioKind) { add["width"] = m.Width; add["height"] = m.Height; }
            if (m.Kind == MediaRef.VideoKind && m.HasAudio.HasValue) add["hasAudio"] = m.HasAudio.Value;
            return add;
        }
    }
}
