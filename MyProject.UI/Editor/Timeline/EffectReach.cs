using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Bir efekt katmanı neyi etkiler? SAF hesap: katmanın ALTINDA kalan ve zamanda efektle kesişen görüntü klipleri etkilenir; üstündekiler
    /// etkilenmez. Zamanda kesişmeyen klip hiç sayılmaz. Gizli katmandaki klip zaten çizilmediği için sayılmaz.
    /// </summary>
    internal sealed class EffectReach
    {
        /// <summary>Adı tek tek yazılacak en çok klip; fazlası "ve N klip daha".</summary>
        public const int MaxNames = 3;

        public readonly List<ClipItem> Affected = new List<ClipItem>();
        public readonly List<ClipItem> Spared = new List<ClipItem>();

        /// <summary>Efekt bir katmanda değilse (klibin kendi efekti ya da yok) null.</summary>
        public static EffectReach Of(ProjectDocument doc, string effectId)
        {
            int at = doc.Tracks.FindIndex(t => t.Items.Any(e => e.Id == effectId));
            if (at < 0) return null;
            EffectItem fx = doc.Tracks[at].Items.First(e => e.Id == effectId);
            long from = fx.StartMs, to = fx.StartMs + (fx.Envelope != null ? fx.Envelope.TotalMs : 0);
            var reach = new EffectReach();
            for (int i = 0; i < doc.Tracks.Count; i++)
            {
                Track t = doc.Tracks[i];
                if (t.Kind != ProjectDocument.VideoKind || t.Hidden) continue;
                foreach (ClipItem c in t.Clips.OrderBy(c => c.StartMs))
                    if (c.StartMs < to && from < Timeline.ClipEndMs(c)) (i < at ? reach.Affected : reach.Spared).Add(c);
            }
            return reach;
        }

        /// <summary>Sağ panelin üstündeki cümle. name = klibin kullanıcıya görünen adı.</summary>
        public string Describe(Func<ClipItem, string> name)
        {
            string text = Affected.Count == 0 ? UiText.T("inspector.reachNone") : UiText.F("inspector.reachAffects", Names(Affected, name));
            return Spared.Count == 0 ? text : text + " " + UiText.F("inspector.reachSpares", Names(Spared, name));
        }

        // Aynı adlı klipler (bölünmüş video) tek ad olur: "Sahil ×3"
        private static string Names(List<ClipItem> clips, Func<ClipItem, string> name)
        {
            var groups = clips.GroupBy(name).ToList();
            string shown = string.Join(", ", groups.Take(MaxNames).Select(g => g.Count() > 1 ? g.Key + " ×" + g.Count() : g.Key));
            int more = groups.Skip(MaxNames).Sum(g => g.Count());
            return more == 0 ? shown : UiText.F("inspector.reachMore", shown, more);
        }
    }
}
