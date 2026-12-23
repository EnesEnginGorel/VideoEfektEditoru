using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>replaceClipMedia'nın sonucu: klibin eski ve yeni süresi. Sonuç JSON'unda "replacedClips".</summary>
    public sealed class ClipMediaChange
    {
        public string Clip { get; internal set; }
        public string OldMedia { get; internal set; }
        public string Media { get; internal set; }
        /// <summary>Klibin zaman çizgisindeki süresi, önce ve sonra (ms).</summary>
        public long OldDurationMs { get; internal set; }
        public long NewDurationMs { get; internal set; }
        /// <summary>Yeni dosya yetmediği için klip kısaldı mı?</summary>
        public bool Shortened { get { return NewDurationMs < OldDurationMs; } }

        public JObject ToJson()
        {
            return new JObject { ["clip"] = Clip, ["oldMedia"] = OldMedia, ["media"] = Media, ["oldDurationMs"] = OldDurationMs, ["newDurationMs"] = NewDurationMs, ["shortened"] = Shortened };
        }
    }

    /// <summary>G106: klibin dosyasını yerinde değiştirme (replaceClipMedia) ve kullanılmayan medyayı havuzdan çıkarma (removeMedia).</summary>
    internal static class ClipMediaCommands
    {
        /// <summary>
        /// Klip aynı öğe olarak kalır (kimlik, yer, geçiş, efekt, grup, dönüşüm); yalnız kaynağı değişir. Ekrandaki süre elden geldiğince aynıdır:
        /// yeni dosya yetmiyorsa klip kısalır, arkasındakiler kaymaz (boşluk kalır). Komşuluğu bozulan geçişi CommandRegistry'deki kanca kaldırır.
        /// </summary>
        public static void Replace(CommandContext c, JObject a, string p)
        {
            Track track;
            ClipItem clip = TimelineCommands.FindClip(c, (string)a["id"], p + ".id", out track);
            if (clip == null) return;
            if (clip.IsGenerator)
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.clipMedia.generatorHasNoFile", "'{0}' bir üretici klibi: dosyası yok, değiştirilemez.", clip.Id),
                    Msg.T("engine.clipMedia.useSetGenerator", "türünü değiştirmek için setGenerator; dosya koymak için addClip"), p + ".id");
                return;
            }
            MediaRef media = TimelineCommands.FindMedia(c, (string)a["media"], p + ".media");
            if (media == null) return;
            if (!TimelineCommands.TrackAccepts(track, media))
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.clipMedia.wrongKind", "'{0}' klibi '{1}' izinde; '{2}' türündeki '{3}' oraya konamaz.", clip.Id, track.Kind, media.Kind, media.Id),
                    Msg.T("engine.clipMedia.validKinds", "video izindeki klibe video ya da görüntü, ses izindekine ses ya da video verin"), p + ".media");
                return;
            }

            var change = new ClipMediaChange { Clip = clip.Id, OldMedia = clip.Media, Media = media.Id, OldDurationMs = Timeline.ClipLengthMs(clip) };
            clip.Media = media.Id;
            Fit(clip, media, change.OldDurationMs, a["keepRange"] != null && (bool)a["keepRange"]);
            long after = change.NewDurationMs = Timeline.ClipLengthMs(clip);
            clip.FadeInMs = Math.Min(clip.FadeInMs, after);   // ses solması klipten uzun olamaz
            clip.FadeOutMs = Math.Min(clip.FadeOutMs, after);
            int dropped = 0;
            foreach (EffectItem e in (clip.Effects ?? new List<EffectItem>()).Where(e => e.StartMs >= after).ToList())
            {
                clip.Effects.Remove(e);   // klibin bitişinden sonra başlayan efekt artık hiç görünmez
                c.Doc.RemoveFromGroups(e.Id);
                dropped++;
            }
            if (change.Shortened)
                c.Warnings.Add(Msg.T("engine.clipMedia.shortened", "'{0}': yeni dosya yetmediği için klip kısaldı ({1} → {2} ms); arkasındakiler kaymadı.", clip.Id, change.OldDurationMs, after));
            if (dropped > 0)
                c.Warnings.Add(Msg.T("engine.clipMedia.effectsDropped", "'{0}': kısalan klibin dışında kalan {1} efekt kaldırıldı.", clip.Id, dropped));
            c.NoChange = change.OldMedia == change.Media;   // aynı dosya, aynı aralık: belge de aynıysa geri al adımı açılmaz
            c.ClipMedia = change;
            c.HistorySummary = Msg.T("engine.history.replaceMedia", "{0} → {1}", clip.Id, media.Id);
        }

        /// <summary>Hiçbir klipte kullanılmayan medyayı havuzdan çıkarır. Diskteki dosyaya dokunmaz.</summary>
        public static void Remove(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            MediaRef media = c.Doc.FindMedia(id);
            if (media == null)
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.tempo.noMediaWithId", "'{0}' kimlikli medya bulunamadı.", id), Suggest.Hint(id, c.Doc.MediaPool.Select(x => x.Id), Msg.T("engine.label.poolMedia", "havuzdaki medyalar")), p + ".id");
                return;
            }
            List<string> users = c.Doc.Tracks.SelectMany(t => t.Clips).Where(x => x.Media == id).Select(x => x.Id).ToList();
            if (users.Count > 0)
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.clipMedia.mediaInUse", "'{0}' kullanılıyor, havuzdan çıkarılamaz. Kullanan {1} klip: {2}.", id, users.Count, string.Join(", ", users)),
                    Msg.T("engine.clipMedia.freeItFirst", "önce o klipleri silin (removeItem) ya da dosyalarını değiştirin (replaceClipMedia)"), p + ".id");
                return;
            }
            c.Doc.MediaPool.Remove(media);
        }

        /// <summary>Klibin kaynak aralığını yeni dosyaya sığdırır.</summary>
        private static void Fit(ClipItem clip, MediaRef media, long lengthMs, bool keepRange)
        {
            if (media.Kind == MediaRef.ImageKind)
            {
                // Resim durağandır ve sessizdir: hız, ters oynatma, donma ve ses ayarı düşer; ekrandaki süre aynı kalır
                clip.DurationMs = lengthMs;
                clip.FreezeAtMs = null;
                clip.InMs = clip.OutMs = 0;
                clip.Reverse = false;
                clip.Speed = 1;
                clip.Volume = 1;
                clip.FadeInMs = clip.FadeOutMs = 0;
                foreach (string path in new[] { "speed", "volume" }) clip.Animations.Remove(path);
                clip.Modulators.RemoveAll(m => m.Target == "speed" || m.Target == "volume");
                return;
            }
            if (clip.FreezeAtMs.HasValue) { clip.FreezeAtMs = Math.Min(clip.FreezeAtMs.Value, media.DurationMs - 1); return; }   // donmuş parça: yeni dosyanın aynı anı
            long need = clip.IsImage ? lengthMs : clip.OutMs - clip.InMs;
            // keepRange: kayıp dosyanın kendisi yeniden gösterildi, aynı yer oynasın (sığmazsa sola kayar). Değilse yeni dosya başından oynar.
            clip.InMs = keepRange && !clip.IsImage ? Math.Min(clip.InMs, Math.Max(0, media.DurationMs - need)) : 0;
            clip.OutMs = Math.Min(media.DurationMs, clip.InMs + need);
            clip.DurationMs = null;
        }
    }
}
