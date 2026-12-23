using System;
using System.Collections.Generic;
using System.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Zamana göre sorgular (saf fonksiyonlar; render bunları kullanacak). Kare ↔ ms çevirisi burada YOK: yalnız TimeMap ile (K-024).
    /// </summary>
    public static class Timeline
    {
        /// <summary>ms anında etkin klipler, effects izlerinin etkin öğeleri ve yazılar — iz sırasıyla (alttan üste).</summary>
        public static ActiveSet ActiveAt(ProjectDocument doc, long ms)
        {
            var set = new ActiveSet { AtMs = ms };
            for (int ti = 0; ti < doc.Tracks.Count; ti++)
            {
                Track t = doc.Tracks[ti];
                foreach (EffectItem e in t.Items)
                    if (EffectActive(e, ms)) set.Effects.Add(new ActiveEffect { TrackIndex = ti, Item = e, LocalMs = ms - e.StartMs });
                foreach (ClipItem c in t.Clips)
                {
                    if (ms < c.StartMs || ms >= ClipEndMs(c)) continue;
                    var ac = new ActiveClip { TrackIndex = ti, Track = t, Clip = c, LocalMs = ms - c.StartMs, SourceMs = SourceMs(c, ms) };
                    if (c.Effects != null)
                        foreach (EffectItem e in c.Effects)
                            if (EffectActive(e, ac.LocalMs)) ac.Effects.Add(e);
                    set.Clips.Add(ac);
                }
                foreach (TextItem x in t.Texts)
                    if (ms >= x.StartMs && ms < x.StartMs + x.DurationMs) set.Texts.Add(new ActiveText { TrackIndex = ti, Item = x, LocalMs = ms - x.StartMs });
            }
            return set;
        }

        /// <summary>
        /// Klibin ms anında kaynakta okunacak yeri: inMs + ∫₀^(ms−startMs) hız(τ) dτ — hız eğrisinin altındaki alan, kaynakta kat edilen süredir.
        /// [inMs, outMs] aralığına sıkıştırılır. Görüntü klibinde kaynak zamanı yoktur: yerel zaman döner.
        /// G68: ters klipte aynı alan SONDAN geriye sayılır (outMs − ∫hız); donmuş parçada kaynak zamanı hep freezeAtMs'tir.
        /// </summary>
        public static double SourceMs(ClipItem clip, long ms)
        {
            if (clip.FreezeAtMs.HasValue) return clip.FreezeAtMs.Value;   // G68: zaman durdu
            double local = Math.Max(0, ms - clip.StartMs);
            if (clip.IsImage) return Math.Min(local, clip.DurationMs.Value);
            double travelled = Animatable.Integrate(clip.Speed, KeysOf(clip, "speed"), local);
            double src = clip.Reverse ? clip.OutMs - travelled : clip.InMs + travelled;   // G68: ters oynatma aynadır
            return Math.Min(Math.Max(src, clip.InMs), clip.OutMs);
        }

        /// <summary>
        /// Klibin zaman çizgisinde bittiği an (dahil değil): kaynak outMs'e ulaştığı ilk tam ms. Sabit hızda startMs + ⌈(out − in) / hız⌉.
        /// Görüntü klibinde startMs + durationMs.
        /// </summary>
        public static long ClipEndMs(ClipItem clip)
        {
            return clip.StartMs + ClipLengthMs(clip);
        }

        public static long ClipLengthMs(ClipItem clip)
        {
            if (clip.IsImage) return clip.DurationMs.Value;
            double t = Animatable.SolveTime(clip.Speed, KeysOf(clip, "speed"), clip.OutMs - clip.InMs);
            return Math.Max(1, (long)Math.Ceiling(t - 1e-6));   // 1e-6: kayan nokta gürültüsü 5200.0000001'i 5201 yapmasın
        }

        /// <summary>Projenin süresi: en geç biten öğe (klip, yazı, effects izi efekti). Boş projede 0.</summary>
        public static long ProjectDurationMs(ProjectDocument doc)
        {
            long end = 0;
            foreach (Track t in doc.Tracks)
            {
                foreach (EffectItem e in t.Items) if (!e.UntilEnd) end = Math.Max(end, e.StartMs + e.Envelope.TotalMs);   // C63: untilEnd efekt proje sonunu belirlemez, sonu izler
                foreach (ClipItem c in t.Clips) end = Math.Max(end, ClipEndMs(c));
                foreach (TextItem x in t.Texts) end = Math.Max(end, x.StartMs + x.DurationMs);
            }
            // C60: videosuz projenin tuval süresi (yalnız doluysa; eski projelerde null → sonuç değişmez)
            if (doc.Canvas.DurationMs.HasValue) end = Math.Max(end, doc.Canvas.DurationMs.Value);
            return end;
        }

        /// <summary>
        /// Efektin (ve kombonun, işaretin) başlayabileceği sınır: startMs bundan KÜÇÜK olmalı. Son klip/yazının bitişi (videosuz projede tuval süresi);
        /// zaman çizgisi boşsa ana medyanın süresi, o da yoksa sınırsız (long.MaxValue). Efekt öğeleri sınırı belirlemez (yoksa efekt kendi sınırını uzatırdı).
        /// G94: tek ortak hesap; motorun denetimi, placeOnBeats, moveToLayer ve arayüz bunu kullanır.
        /// </summary>
        public static long EffectStartLimitMs(ProjectDocument doc)
        {
            long end = 0;
            foreach (Track t in doc.Tracks)
            {
                foreach (ClipItem c in t.Clips) end = Math.Max(end, ClipEndMs(c));
                foreach (TextItem x in t.Texts) end = Math.Max(end, x.StartMs + x.DurationMs);
            }
            if (end == 0) return doc.Media != null ? doc.Media.DurationMs : long.MaxValue;
            return doc.Canvas.DurationMs.HasValue ? Math.Max(end, doc.Canvas.DurationMs.Value) : end;
        }

        /// <summary>
        /// İzdeki boş yerlerden 'requestedMs'e en yakın başlangıç (len süreli öğe sığacak). Dolu aralıklar [başlangıç, bitiş);
        /// 'ignoreId' (taşınan öğenin kendisi) sayılmaz.
        /// </summary>
        public static long NearestFreeStart(Track track, long requestedMs, long len, string ignoreId)
        {
            List<long[]> busy = Spans(track, ignoreId);
            var candidates = new List<long>();
            long gapStart = 0;
            foreach (long[] b in busy)
            {
                AddCandidate(candidates, gapStart, b[0] - len, requestedMs);
                gapStart = Math.Max(gapStart, b[1]);
            }
            candidates.Add(Math.Max(gapStart, requestedMs));
            return candidates.OrderBy(c => Math.Abs(c - requestedMs)).ThenBy(c => c).First();
        }

        /// <summary>[start, start+len) aralığına binen ilk öğenin kimliği (yoksa null).</summary>
        public static string OverlapWith(Track track, long start, long len, string ignoreId)
        {
            foreach (long[] b in Spans(track, ignoreId))
                if (start < b[1] && b[0] < start + len) return track.Clips.Select(c => c.Id).Concat(track.Texts.Select(x => x.Id)).ElementAt((int)b[2]);
            return null;
        }

        private static void AddCandidate(List<long> list, long from, long to, long requested)
        {
            if (to < from) return;
            list.Add(Math.Min(Math.Max(requested, from), to));
        }

        // [başlangıç, bitiş, sıra] — sıra: Clips sonra Texts birleşik listesindeki yer
        private static List<long[]> Spans(Track track, string ignoreId)
        {
            var list = new List<long[]>();
            int i = 0;
            foreach (ClipItem c in track.Clips) { if (c.Id != ignoreId) list.Add(new[] { c.StartMs, ClipEndMs(c), i }); i++; }
            foreach (TextItem x in track.Texts) { if (x.Id != ignoreId) list.Add(new[] { x.StartMs, x.StartMs + x.DurationMs, i }); i++; }
            return list.OrderBy(s => s[0]).ToList();
        }

        private static bool EffectActive(EffectItem e, long ms)
        {
            return ms >= e.StartMs && ms < e.StartMs + e.Envelope.TotalMs;
        }

        private static List<Keyframe> KeysOf(IAnimatable owner, string path)
        {
            List<Keyframe> keys;
            return owner.Animations.TryGetValue(path, out keys) ? keys : null;
        }
    }
}
