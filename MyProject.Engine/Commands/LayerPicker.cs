using System.Collections.Generic;
using System.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Öğeye uygun iz (katman) seçen TEK yer. Kombo bırakma (ComboCommands), "layer":"free" (addEffect, placePack, placeCombo) ve moveToLayer aynı
    /// kuralı kullanır. "lane" = konacak öğeleri taşıyan geçici iz; zamanları at'e göredir.
    /// </summary>
    internal static class LayerPicker
    {
        public const string Free = "free";

        /// <summary>İz bu katmanı alabilir mi: aynı tür, kilitsiz, görünür ve yeri boş (<see cref="Fits"/>).</summary>
        public static bool Usable(Track t, Track lane, long at, bool effectsNeedRoom)
        {
            return t.Kind == lane.Kind && !t.Locked && !t.Hidden && Fits(t, lane, at, effectsNeedRoom, null);
        }

        /// <summary>
        /// Katmandaki her öğenin yeri bu izde boş mu? Katmanın kendi öğeleri birbirine binebilir. Efektler zincirde üst üste binebildiği için
        /// yalnız effectsNeedRoom iken yer arar. ignore = sayılmayacak öğeler (ör. o an taşınanlar).
        /// </summary>
        public static bool Fits(Track t, Track lane, long at, bool effectsNeedRoom, ICollection<string> ignore)
        {
            List<long[]> busy = Spans(t, effectsNeedRoom, ignore);
            return Spans(lane, effectsNeedRoom, null).All(m => !busy.Any(b => b[0] < at + m[1] && b[1] > at + m[0]));
        }

        // Dolu aralıklar [başlangıç, bitiş). "Sona kadar" efekt başladığı andan sonrasını hep doldurur (proje uzayınca o da uzar).
        private static List<long[]> Spans(Track t, bool effects, ICollection<string> ignore)
        {
            const long forever = long.MaxValue / 4;   // üstüne zaman eklenince taşmasın
            var list = new List<long[]>();
            if (effects)
                foreach (EffectItem e in t.Items)
                    if (ignore == null || !ignore.Contains(e.Id)) list.Add(new[] { e.StartMs, e.UntilEnd ? forever : e.StartMs + e.Envelope.TotalMs });
            foreach (ClipItem c in t.Clips)
                if (ignore == null || !ignore.Contains(c.Id)) list.Add(new[] { c.StartMs, Timeline.ClipEndMs(c) });
            foreach (TextItem x in t.Texts)
                if (ignore == null || !ignore.Contains(x.Id)) list.Add(new[] { x.StartMs, x.StartMs + x.DurationMs });
            return list;
        }

        /// <summary>
        /// "layer":"free": efekt katmanına boş effects izi. Aralık = en üstteki video izinin üstü ile onun üstündeki ilk yazı izinin altı:
        /// yeni efekt bütün videoları etkiler, yazıyı etkilemez. Aralıktaki en alttaki uygun iz; yoksa başka yerde BOŞ duran efekt izi buraya taşınır
        /// (boş katman ortada kalıp "+ Efekt ekle" demesin); o da yoksa aralığın en üstüne yeni iz (created = true).
        /// </summary>
        public static Track FreeEffectsTrack(ProjectDocument doc, Track lane, long at, out bool created)
        {
            int from = doc.Tracks.FindLastIndex(t => t.Kind == ProjectDocument.VideoKind) + 1;
            int to = doc.Tracks.FindIndex(from, t => t.Kind == ProjectDocument.TextKind);
            if (to < 0) to = doc.Tracks.Count;
            Track found = doc.Tracks.Skip(from).Take(to - from).FirstOrDefault(t => Usable(t, lane, at, true));
            created = false;
            if (found != null) return found;
            Track idle = IdleEffectsTrack(doc);
            created = idle == null;
            if (created) return NewTrack(doc, ProjectDocument.EffectsKind, to);
            int at0 = doc.Tracks.IndexOf(idle);
            doc.Tracks.RemoveAt(at0);
            doc.Tracks.Insert(at0 < to ? to - 1 : to, idle);
            return idle;
        }

        /// <summary>Hiç öğesi olmayan, kilitsiz ve görünür efekt izi; yoksa null.</summary>
        public static Track IdleEffectsTrack(ProjectDocument doc)
        {
            return doc.Tracks.FirstOrDefault(t => t.Kind == ProjectDocument.EffectsKind && t.Items.Count == 0 && !t.Locked && !t.Hidden);
        }

        public static Track NewTrack(ProjectDocument doc, string kind, int index)
        {
            var track = new Track { Id = doc.NextTrackId(kind), Kind = kind };
            doc.Tracks.Insert(index, track);
            return track;
        }

        public static void WarnNewTrack(CommandContext c, Track track)
        {
            c.Warnings.Add(MyProject.Effects.Msg.T("engine.generator.newTrackCreated", "Yeni iz oluşturuldu: '{0}' ({1}).", track.Id, track.Kind));
        }
    }
}
