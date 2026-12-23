using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Katman hesapları (SAF: ekrana bakmaz, belgeyi değiştirmez): efektlerin alt satırları ve izde boş yer arama.
    /// Bir iz = bir satırdır; yalnız zamanı ÜST ÜSTE binen efektler (eski projeler, paketler) ek satır açar. Belge hiç değişmez.
    /// </summary>
    internal static class TimelineLayers
    {
        /// <summary>
        /// Öğe başına alt satır (0 = en ALT). Kural: öğe, kendinden önce uygulanan ve zamanda kestiği efektlerin hepsinin bir üstündedir;
        /// kestiği yoksa en alttadır. Gözle: iki efekt aynı anda çalışıyorsa sonra uygulanan (sonucu ötekinin üstüne binen) üstte görünür.
        /// Uç uca değen iki efekt (birinin bitişi = ötekinin başlangıcı) binmiş sayılmaz.
        /// </summary>
        public static int[] SubRows(IList<long[]> spans)
        {
            var rows = new int[spans.Count];
            for (int i = 0; i < spans.Count; i++)
                for (int j = 0; j < i; j++)
                    if (Overlaps(spans[i], spans[j])) rows[i] = Math.Max(rows[i], rows[j] + 1);
            return rows;
        }

        /// <summary>Kaç alt satır gerekir (en az 1: boş iz de bir satırdır).</summary>
        public static int CountOf(int[] subRows)
        {
            int n = 1;
            foreach (int r in subRows) n = Math.Max(n, r + 1);
            return n;
        }

        /// <summary>
        /// Öğeler bu ize (kaydırılmış hâlde) sığar mı? Motorun moveToLayer kuralıyla aynı: "sona kadar" efekt başladığı andan sonrasını hep doldurur.
        /// ignore = sayılmayacak öğeler (birlikte taşınanlar).
        /// </summary>
        public static bool Fits(Track track, IEnumerable<ItemInfo> items, long shiftMs, ICollection<string> ignore)
        {
            List<long[]> busy = Busy(track, ignore, true);
            foreach (ItemInfo it in items)
            {
                long from = it.Start + shiftMs, to = it.Effect != null && it.Effect.UntilEnd ? Forever : it.End + shiftMs;
                if (busy.Any(b => from < b[1] && b[0] < to)) return false;
            }
            return true;
        }

        /// <summary>
        /// Efekt için izdeki en yakın boş başlangıç. Zaten bindiği efektler (startNow'da) engel sayılmaz: eski projedeki yığın yerinden oynatılabilsin.
        /// Boş yer hep limit'ten önce aranır; yoksa öğe yerinde kalır.
        /// </summary>
        public static long NearestFreeEffectStart(Track track, string id, long startNow, long wanted, long length, long limit)
        {
            List<long[]> busy = Busy(track, new[] { id }, false).Where(b => !(startNow < b[1] && b[0] < startNow + length)).ToList();
            if (!busy.Any(b => wanted < b[1] && b[0] < wanted + length)) return wanted;
            var candidates = new List<long>();
            long gap = 0;
            foreach (long[] b in busy.OrderBy(x => x[0]))
            {
                if (b[0] - length >= gap) candidates.Add(Math.Min(Math.Max(wanted, gap), b[0] - length));
                gap = Math.Max(gap, b[1]);
            }
            candidates.Add(Math.Max(gap, wanted));
            candidates.RemoveAll(c => c >= limit);
            return candidates.Count == 0 ? startNow : candidates.OrderBy(c => Math.Abs(c - wanted)).ThenBy(c => c).First();
        }

        private const long Forever = long.MaxValue / 4;

        private static List<long[]> Busy(Track track, ICollection<string> ignore, bool untilEndIsForever)
        {
            var list = new List<long[]>();
            foreach (EffectItem e in track.Items)
                if (!ignore.Contains(e.Id)) list.Add(new[] { e.StartMs, untilEndIsForever && e.UntilEnd ? Forever : e.StartMs + (e.Envelope != null ? e.Envelope.TotalMs : 0) });
            foreach (ClipItem c in track.Clips) if (!ignore.Contains(c.Id)) list.Add(new[] { c.StartMs, Timeline.ClipEndMs(c) });
            foreach (TextItem x in track.Texts) if (!ignore.Contains(x.Id)) list.Add(new[] { x.StartMs, x.StartMs + x.DurationMs });
            return list;
        }

        // Süresi 0 olan efekt de ekranda bir çizgi kadar yer kaplar: en az 1 ms sayılır.
        private static bool Overlaps(long[] a, long[] b)
        {
            return a[0] < Math.Max(b[1], b[0] + 1) && b[0] < Math.Max(a[1], a[0] + 1);
        }
    }
}
