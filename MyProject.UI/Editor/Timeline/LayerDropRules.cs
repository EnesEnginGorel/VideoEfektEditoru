using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;

namespace MyProject.UI.Editor
{
    /// <summary>Bırakma yerinin anlamı.</summary>
    internal enum LayerDropKind
    {
        /// <summary>Kendi katmanı: yalnız zaman değişir.</summary>
        Same,
        /// <summary>Var olan aynı tür katmanın içine.</summary>
        Into,
        /// <summary>Araya (ya da en üste / en alta) açılacak yeni katman.</summary>
        New,
        /// <summary>Buraya bırakılamaz; neden Reason'da.</summary>
        Forbidden
    }

    internal enum LayerDropReason { None, AudioOnVisual, VisualOnAudio, Locked }

    /// <summary>Kuralın bildiği kadarıyla bir satır: ekranda üstten aşağı sırada, içerik koordinatlarında.</summary>
    internal sealed class LayerRow
    {
        public string TrackId;
        public string Kind;
        /// <summary>Belgedeki iz sırası (0 = en alt).</summary>
        public int DocIndex;
        public int Top;
        public int Bottom;
        public bool Locked;
        public bool Audio { get { return Kind == ProjectDocument.AudioKind; } }
    }

    internal sealed class LayerDrop
    {
        public LayerDropKind Kind;
        /// <summary>Into: hedef iz.</summary>
        public string TrackId;
        /// <summary>New: yeni izin belgedeki sırası.</summary>
        public int NewAt = -1;
        /// <summary>New: mavi çizginin yeri (içerik koordinatı); yoksa −1.</summary>
        public int LineY = -1;
        public LayerDropReason Reason;
    }

    /// <summary>
    /// "Şu yükseklikte bırakırsam ne olur?" Dört tür öğe, kütüphaneden bırakma ve dosya bırakma aynı kuralı kullanır. SAF: ekrana ve belgeye bakmaz.
    /// Satır ÜÇE bölünür: üst kenar (araya yeni katman) · orta (o katmanın içi) · alt kenar (araya yeni katman).
    /// </summary>
    internal static class LayerDropRules
    {
        /// <summary>Kenar bölgesi en az bu kadar yüksektir (px): dar satırda da tutturulabilsin.</summary>
        public const int MinEdge = 6;
        /// <summary>Öğe kendi satırından bu kadar dışarı çıkmadan katman değiştirmez (px): yatay sürüklerken elin titremesi sayılmaz.</summary>
        public const int LeaveSlack = 6;

        public static int EdgeOf(int rowHeight) { return Math.Max(MinEdge, rowHeight / 4); }

        /// <param name="rows">Katman satırları, ekranda üstten aşağı (ses bölümü en altta).</param>
        /// <param name="y">İmlecin içerik koordinatındaki yüksekliği.</param>
        /// <param name="kind">Bırakılan öğenin iz türü.</param>
        /// <param name="currentTrackId">Öğenin şimdiki izi; dışarıdan geliyorsa null.</param>
        /// <param name="alone">Öğeler o izdeki her şeyse true: hemen yanına yeni katman açmak hiçbir şeyi değiştirmez.</param>
        /// <param name="mixed">Farklı türler birlikte taşınıyorsa true: tek bir katmanın içine giremezler, hep araya konurlar.</param>
        public static LayerDrop Resolve(IList<LayerRow> rows, int y, string kind, string currentTrackId, bool alone, bool mixed)
        {
            bool audio = kind == ProjectDocument.AudioKind;
            LayerRow own = currentTrackId == null ? null : rows.FirstOrDefault(r => r.TrackId == currentTrackId);
            if (own != null && y >= own.Top - LeaveSlack && y < own.Bottom + LeaveSlack) return new LayerDrop { Kind = LayerDropKind.Same };

            LayerRow row = rows.FirstOrDefault(r => y >= r.Top && y < r.Bottom);
            LayerDrop drop;
            if (row != null && row.Audio != audio)
                return new LayerDrop { Kind = LayerDropKind.Forbidden, Reason = audio ? LayerDropReason.AudioOnVisual : LayerDropReason.VisualOnAudio };
            if (row == null) drop = OutsideRows(rows.Where(r => r.Audio == audio).ToList(), rows, y, audio);
            else
            {
                // Kendi satırının hemen komşusunda pay (LeaveSlack) kadar içeriden başlanır: çizgi bölgesi elin altında kalsın
                int upper = row.Top + EdgeOf(row.Bottom - row.Top) + (own != null && own.Bottom == row.Top ? LeaveSlack : 0);
                int lower = row.Bottom - EdgeOf(row.Bottom - row.Top) - (own != null && own.Top == row.Bottom ? LeaveSlack : 0);
                bool enterable = row.Kind == kind && !mixed;
                if (enterable && y >= upper && y < lower)
                {
                    if (row.Locked) return new LayerDrop { Kind = LayerDropKind.Forbidden, TrackId = row.TrackId, Reason = LayerDropReason.Locked };
                    return new LayerDrop { Kind = LayerDropKind.Into, TrackId = row.TrackId };
                }
                drop = Beside(row, enterable ? y < upper : y < (row.Top + row.Bottom) / 2);
            }
            // Katmanın tamamı kendi yanına: sonuç aynı belge olurdu
            if (own != null && alone && (drop.NewAt == own.DocIndex || drop.NewAt == own.DocIndex + 1)) return new LayerDrop { Kind = LayerDropKind.Same };
            return drop;
        }

        /// <summary>Satırın hemen üstüne ya da altına (EKRANDA) yeni katman. Görüntüde üst = listede sonra; ses izleri ekranda belge sırasıyladır.</summary>
        public static LayerDrop Beside(LayerRow row, bool above)
        {
            return new LayerDrop
            {
                Kind = LayerDropKind.New,
                NewAt = row.Audio == above ? row.DocIndex : row.DocIndex + 1,
                LineY = above ? row.Top : row.Bottom
            };
        }

        private static LayerDrop OutsideRows(List<LayerRow> section, IList<LayerRow> all, int y, bool audio)
        {
            if (section.Count > 0) return y < section[0].Top ? Beside(section[0], true) : Beside(section[section.Count - 1], false);
            // Bu bölümde hiç katman yok: görüntü en üste, ses en alta açılır
            return new LayerDrop
            {
                Kind = LayerDropKind.New,
                NewAt = all.Count == 0 ? 0 : all.Max(r => r.DocIndex) + 1,
                LineY = all.Count == 0 ? 0 : audio ? all.Max(r => r.Bottom) : all.Min(r => r.Top)
            };
        }
    }
}
