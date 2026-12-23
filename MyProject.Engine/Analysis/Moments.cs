using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Analysis
{
    /// <summary>İlginç/riskli bir an: proje zamanı + nedenleri.</summary>
    public sealed class Moment
    {
        public long AtMs { get; set; }
        public List<string> Reasons { get; } = new List<string>();
        internal double Priority { get; set; }

        public JObject ToJObject()
        {
            return new JObject { ["atMs"] = AtMs, ["reasons"] = new JArray(Reasons) };
        }
    }

    /// <summary>
    /// "Neye bakmalıyım?" listesi (C47 ilk parça): LLM ve kullanıcı videonun tamamını kare kare gezmeden en önemli N ana baksın.
    /// Adaylar: en güçlü (accent) vuruşlar, en büyük sahne kesmeleri, en yüksek ses anı, efekt başlangıçları.
    /// Öncelik: accent vuruş &gt; en yüksek ses &gt; sahne kesmesi &gt; efekt başlangıcı. 250 ms'den yakın anlar birleştirilir (nedenler toplanır).
    /// </summary>
    public static class Moments
    {
        public const long MergeWithinMs = 250;

        public static List<Moment> Find(ProjectDocument doc, IList<AnalyzedMedia> analyses, int count)
        {
            if (count < 1) throw new ArgumentException("count en az 1 olmalı (verilen: " + count + ").");
            var picked = new List<Moment>();

            MessageText err;
            AnalyzedMedia music = ProjectAnalysis.PickAudioSourceText(analyses, null, true, out err);
            if (music != null)
            {
                // en güçlü accent vuruşlar
                int nAccent = Math.Max(1, (count + 2) / 3);
                foreach (ProjectBeat b in ProjectAnalysis.BeatsInProject(doc, music).Where(x => x.Accent).OrderByDescending(x => x.Strength).ThenBy(x => x.AtMs).Take(nAccent))
                {
                    var m = new Moment { AtMs = b.AtMs, Priority = 4 + b.Strength };
                    m.Reasons.Add("güçlü vuruş (accent), güç " + b.Strength.ToString("0.00", CultureInfo.InvariantCulture) + (b.Downbeat ? ", ölçü başı" : ""));
                    picked.Add(m);
                }
                // en yüksek ses anı
                LoudnessPoint loud = ProjectAnalysis.LoudnessInProject(doc, music).OrderByDescending(p => p.Lufs).ThenBy(p => p.AtMs).FirstOrDefault();
                if (loud != null && loud.Lufs > -70)
                {
                    var m = new Moment { AtMs = Math.Max(0, loud.AtMs - 400), Priority = 3.5 };   // ölçüm penceresi o ana kadarki 400 ms
                    m.Reasons.Add("en yüksek ses anı (" + loud.Lufs.ToString("0.0", CultureInfo.InvariantCulture) + " LUFS)");
                    picked.Add(m);
                }
            }

            // en büyük sahne kesmeleri (tüm video medyaları)
            var cuts = new List<KeyValuePair<long, double?>>();
            foreach (AnalyzedMedia am in analyses) cuts.AddRange(ProjectAnalysis.SceneCutsInProject(doc, am));
            int nCut = Math.Max(1, (count + 3) / 4);
            foreach (var c in cuts.OrderByDescending(c => c.Value ?? 0.5).ThenBy(c => c.Key).Take(nCut))
            {
                var m = new Moment { AtMs = c.Key, Priority = 2 + (c.Value ?? 0.5) };
                m.Reasons.Add(c.Value.HasValue ? "sahne kesmesi (puan " + c.Value.Value.ToString("0.00", CultureInfo.InvariantCulture) + ")" : "sahne kesmesi");
                picked.Add(m);
            }

            // efekt başlangıçları: sayı kalan yere göre, zamana eşit aralıklı seçilir
            List<EffectOccurrence> occ = ProjectLint.Occurrences(doc);
            int room = count - picked.Count;
            if (occ.Count > 0 && room > 0)
            {
                int take = Math.Min(room, occ.Count);
                for (int i = 0; i < take; i++)
                {
                    EffectOccurrence o = occ[take == 1 ? 0 : (int)Math.Round(i * (occ.Count - 1.0) / (take - 1))];
                    var m = new Moment { AtMs = o.StartMs, Priority = 1 };
                    m.Reasons.Add("efekt başlangıcı: " + o.Code + " (" + o.Id + ")");
                    picked.Add(m);
                }
            }

            // Öncelik sırasıyla en çok count tane tut, sonra zamana göre diz ve yakınları birleştir
            List<Moment> top = picked.OrderByDescending(m => m.Priority).ThenBy(m => m.AtMs).Take(count).OrderBy(m => m.AtMs).ToList();
            var merged = new List<Moment>();
            foreach (Moment m in top)
            {
                Moment prev = merged.Count > 0 ? merged[merged.Count - 1] : null;
                if (prev != null && m.AtMs - prev.AtMs < MergeWithinMs)
                {
                    foreach (string r in m.Reasons) if (!prev.Reasons.Contains(r)) prev.Reasons.Add(r);
                    continue;
                }
                merged.Add(m);
            }
            return merged;
        }
    }
}
