using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G53: iki KOMŞU klip arasındaki geçiş. Bir video izinde saklanır (<see cref="Track.Transitions"/>); klipler değil, aralarındaki bağ.
    /// Biçim: docs\PROJE_BICIMI.md "Geçişler". Kimlik "tr_N" (diğer öğeler gibi bir daha kullanılmaz).
    /// </summary>
    public sealed class TransitionItem
    {
        public string Id { get; set; }
        /// <summary>Geçiş kodu: "fade", "push" … (BuiltInTransitions).</summary>
        public string Transition { get; set; }
        /// <summary>Çıkan klip (kesmeden önceki).</summary>
        public string FromClip { get; set; }
        /// <summary>Giren klip (kesmeden sonraki); FromClip'in bitişine BİTİŞİK başlamalıdır.</summary>
        public string ToClip { get; set; }
        /// <summary>Geçişin istenen süresi, ms. Klipler kısaysa etkin süre kısalır (<see cref="TransitionRules.Window"/>).</summary>
        public int DurationMs { get; set; }
        /// <summary>Parametre adı → değer (sayı ya da "#RRGGBB"). Eksiksiz tutulur: belge kendi kendine yeter.</summary>
        public JObject Params { get; set; } = new JObject();
        /// <summary>"center" (kesme anının iki yanında), "start" (kesmede başlar), "end" (kesmede biter).</summary>
        public string Align { get; set; } = TransitionRules.AlignCenter;

        public TransitionItem Clone()
        {
            return new TransitionItem { Id = Id, Transition = Transition, FromClip = FromClip, ToClip = ToClip, DurationMs = DurationMs, Params = (JObject)Params.DeepClone(), Align = Align };
        }
    }

    /// <summary>Bir geçişin zaman çizgisindeki penceresi: hangi klipler, hangi aralık, kesme anı.</summary>
    public sealed class TransitionWindow
    {
        public TransitionItem Item { get; internal set; }
        public Track Track { get; internal set; }
        public ClipItem From { get; internal set; }
        public ClipItem To { get; internal set; }
        /// <summary>Kesme anı = çıkan klibin bittiği = giren klibin başladığı an (ms).</summary>
        public long CutMs { get; internal set; }
        /// <summary>Pencere [StartMs, EndMs): bu aralıkta iz geçiş shader'ıyla çizilir.</summary>
        public long StartMs { get; internal set; }
        public long EndMs { get; internal set; }
        /// <summary>Etkin süre = EndMs − StartMs (istenenden kısa olabilir).</summary>
        public long DurationMs { get { return EndMs - StartMs; } }
        /// <summary>İstenen süre klip uzunluklarına sığmadığı için kısaldı mı?</summary>
        public bool Shortened { get; internal set; }
    }

    /// <summary>
    /// G53 geçiş kuralları: komşuluk, pencere (hizalama + süre kısaltma), belge tutarlılığı (klip taşınınca/kırpılınca/silinince geçişi güncelle ya da kaldır),
    /// ses çapraz sönümü kazancı. Saf fonksiyonlar; belgeyi yalnız <see cref="Reconcile"/> değiştirir.
    /// </summary>
    public static class TransitionRules
    {
        public const string AlignCenter = "center", AlignStart = "start", AlignEnd = "end";
        public static readonly string[] Aligns = { AlignCenter, AlignStart, AlignEnd };
        public const int MinDurationMs = EffectDescriptor.MinTransitionMs;
        public const int MaxDurationMs = EffectDescriptor.MaxTransitionMs;

        /// <summary>Belgede en az bir geçiş var mı (hızlı ret: geçişsiz projede her şey eskisi gibi, ek maliyet yok).</summary>
        public static bool Any(ProjectDocument doc)
        {
            foreach (Track t in doc.Tracks) if (t.Transitions.Count > 0) return true;
            return false;
        }

        /// <summary>İki klip komşu mu? Çıkan klibin bittiği an = giren klibin başladığı an (kesme dikişi).</summary>
        public static bool AreAdjacent(ClipItem from, ClipItem to)
        {
            return from != null && to != null && Timeline.ClipEndMs(from) == to.StartMs;
        }

        /// <summary>
        /// Aynı izdeki komşu klip çiftleri (kesmeler), zamana göre. Çift = (çıkan, giren, kesme anı).
        /// </summary>
        public static List<KeyValuePair<ClipItem, ClipItem>> Cuts(Track track)
        {
            var list = new List<KeyValuePair<ClipItem, ClipItem>>();
            List<ClipItem> sorted = track.Clips.OrderBy(c => c.StartMs).ToList();
            for (int i = 0; i + 1 < sorted.Count; i++)
                if (AreAdjacent(sorted[i], sorted[i + 1])) list.Add(new KeyValuePair<ClipItem, ClipItem>(sorted[i], sorted[i + 1]));
            return list;
        }

        /// <summary>
        /// Geçişin penceresi; klipler yoksa ya da komşu değilse null.
        ///  center: [kesme − d/2, kesme + d/2]; start: [kesme, kesme + d]; end: [kesme − d, kesme].
        /// Etkin süre d, klip uzunluklarına sığacak kadar KISALTILIR (seçimimiz): çıkan klibin kesmeden önceki payı ve giren klibin kesmeden sonraki payı
        /// pencerenin o yandaki yarısından uzun olmalıdır (başka bir klibe taşmasın). Kısalan geçiş hata değil, Shortened = true.
        /// Kesmenin ÖTE yanındaki kareler (giren klibin başından önceki, çıkan klibin sonundan sonraki) kaynakta payı varsa gerçek kareler, yoksa
        /// ilk/son kare dondurularak kullanılır (Compositor); docs\EFEKT_YAZMA.md §15.
        /// </summary>
        public static TransitionWindow Window(Track track, TransitionItem tr)
        {
            ClipItem from = track.Clips.FirstOrDefault(c => c.Id == tr.FromClip);
            ClipItem to = track.Clips.FirstOrDefault(c => c.Id == tr.ToClip);
            if (from == null || to == null || !AreAdjacent(from, to)) return null;
            long cut = to.StartMs;
            long lenA = Timeline.ClipLengthMs(from), lenB = Timeline.ClipLengthMs(to);
            long d = tr.DurationMs;
            long before, after;   // kesmeden önce / sonra kaç ms
            switch (tr.Align)
            {
                case AlignStart: after = Math.Min(d, lenB); before = 0; break;
                case AlignEnd: before = Math.Min(d, lenA); after = 0; break;
                default:
                    long half = d / 2;
                    before = half; after = d - half;
                    // iki yarıdan biri kendi klibine sığmıyorsa pencere iki yanda simetrik küçülür
                    long maxHalf = Math.Min(lenA, lenB);
                    if (before > lenA || after > lenB) { before = Math.Min(before, maxHalf); after = Math.Min(after, maxHalf); }
                    break;
            }
            long eff = before + after;
            if (eff < 1) return null;
            return new TransitionWindow
            {
                Item = tr, Track = track, From = from, To = to, CutMs = cut,
                StartMs = cut - before, EndMs = cut + after, Shortened = eff < d
            };
        }

        /// <summary>İzin tüm geçerli pencereleri (belge sırasıyla).</summary>
        public static List<TransitionWindow> Windows(Track track)
        {
            var list = new List<TransitionWindow>();
            foreach (TransitionItem tr in track.Transitions)
            {
                TransitionWindow w = Window(track, tr);
                if (w != null) list.Add(w);
            }
            return list;
        }

        /// <summary>İzin ms anında etkin geçiş penceresi (yoksa null). Pencereler çakışmaz: komşu iki geçişin pencereleri klip uzunluğuyla sınırlıdır.</summary>
        public static TransitionWindow ActiveAt(Track track, double ms)
        {
            if (track.Transitions.Count == 0) return null;
            foreach (TransitionItem tr in track.Transitions)
            {
                TransitionWindow w = Window(track, tr);
                if (w != null && ms >= w.StartMs && ms < w.EndMs) return w;
            }
            return null;
        }

        /// <summary>Geçişin klibi, hangi iz? (kimlik tr_N)</summary>
        public static TransitionItem Find(ProjectDocument doc, string id, out Track track)
        {
            foreach (Track t in doc.Tracks)
            {
                TransitionItem tr = t.Transitions.FirstOrDefault(x => x.Id == id);
                if (tr != null) { track = t; return tr; }
            }
            track = null;
            return null;
        }

        public static IEnumerable<TransitionItem> All(ProjectDocument doc)
        {
            return doc.Tracks.SelectMany(t => t.Transitions);
        }

        /// <summary>
        /// Belge tutarlılığı: her geçişin iki klibi izde var ve KOMŞU olmalı. Olmayan geçiş KALDIRILIR ve uyarı yazılır
        /// ("geçiş 'tr_1' kaldırıldı: 'cl_2' ile 'cl_3' artık bitişik değil"). Klibin hızı/boyu değişince geçiş kalır, penceresi (Window) yeniden hesaplanır.
        /// Komşuluk bozulmadıysa hiçbir şeye dokunmaz. Dönüş: kaldırılan geçiş sayısı.
        /// </summary>
        internal static int Reconcile(ProjectDocument doc, WarningList warnings)
        {
            int removed = 0;
            foreach (Track t in doc.Tracks)
            {
                if (t.Transitions.Count == 0) continue;
                for (int i = t.Transitions.Count - 1; i >= 0; i--)
                {
                    TransitionItem tr = t.Transitions[i];
                    ClipItem a = t.Clips.FirstOrDefault(c => c.Id == tr.FromClip);
                    ClipItem b = t.Clips.FirstOrDefault(c => c.Id == tr.ToClip);
                    MessageText why = null;
                    if (a == null) why = Msg.T("engine.transition.clipIsNoLongerOnTheTrack", "'{0}' klibi bu izde artık yok", tr.FromClip);
                    else if (b == null) why = Msg.T("engine.transition.clipIsNoLongerOnTheTrack", "'{0}' klibi bu izde artık yok", tr.ToClip);
                    else if (!AreAdjacent(a, b)) why = Msg.T("engine.transition.clipsAreNoLongerAdjacent", "'{0}' ({1} ms'de bitiyor) ile '{2}' ({3} ms'de başlıyor) artık bitişik değil", tr.FromClip, Timeline.ClipEndMs(a), tr.ToClip, b.StartMs);
                    if (why == null) continue;
                    t.Transitions.RemoveAt(i);
                    removed++;
                    if (warnings != null) warnings.Add(Msg.T("engine.transition.transitionRemoved", "Geçiş '{0}' ({1}) kaldırıldı: {2}. Geri almak için undo; yeniden eklemek için addTransition.", tr.Id, tr.Transition, why));
                }
            }
            return removed;
        }

        // ---------------------------------------------------------------- Ses çapraz sönümü

        /// <summary>
        /// Eşit güç çapraz sönüm kazancı. progress = (t − pencereBaşı)/pencereSüresi, 0..1 (doğrusal).
        /// Çıkan klip cos(π/2·p), giren klip sin(π/2·p): ortada (p = 0,5) ikisi de 0,7071 = −3,01 dB; kareleri toplamı HEP 1 (toplam güç sabit).
        /// Doğrusal sönümde (1−p, p) ortada iki klip −6 dB olur ve toplam güç %50'ye düşer: "ortada ses çöküyor" hissi. Eşit güç bunu önler.
        /// </summary>
        public static double AudioGain(TransitionWindow w, bool isFrom, double projectMs)
        {
            double len = w.EndMs - w.StartMs;
            if (len <= 0) return 1.0;
            double p = (projectMs - w.StartMs) / len;
            if (p <= 0.0) return isFrom ? 1.0 : 0.0;
            if (p >= 1.0) return isFrom ? 0.0 : 1.0;
            return isFrom ? Math.Cos(Math.PI * 0.5 * p) : Math.Sin(Math.PI * 0.5 * p);
        }

        /// <summary>Geçişin ilerlemesi (0..1, eğri UYGULANMAMIŞ): (t − pencereBaşı)/süre.</summary>
        public static double LinearProgress(TransitionWindow w, double ms)
        {
            double len = w.EndMs - w.StartMs;
            return len <= 0 ? 1.0 : Math.Max(0.0, Math.Min(1.0, (ms - w.StartMs) / len));
        }
    }
}
