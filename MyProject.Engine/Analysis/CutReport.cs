using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Analysis
{
    /// <summary>
    /// G86: kesim–vuruş raporu: her kurgu kesmesi en yakın müzik vuruşundan kaç ms uzakta? (vfxcli "beats --cuts" ve MCP "beats cuts:true")
    /// Kesme = görünür video izindeki bitişik klip çifti (<see cref="TransitionRules.Cuts"/>; snapCutsToBeats ile aynı tanım), anı sağdaki klibin başı.
    /// Sapma işaretlidir: kesme anı − vuruş anı; artı = kesme vuruştan SONRA (geç), eksi = ÖNCE (erken).
    /// Her kesme kendi vuruşuyla ölçülür (sayaç biriktirilmez): uzun projede hata toplanmaz.
    /// </summary>
    public static class CutReport
    {
        /// <summary>Kesme bu kadar (ms) içindeyse "vuruşta" sayılır (mir_eval vuruş toleransı).</summary>
        public const long OnBeatMs = 70;
        public const int WorstCount = 5;

        /// <summary>Projedeki kesme anları (ms; sıralı, tekrarsız).</summary>
        public static List<long> CutTimes(ProjectDocument doc)
        {
            return doc.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind && !t.Hidden)
                .SelectMany(t => TransitionRules.Cuts(t)).Select(p => p.Value.StartMs).Distinct().OrderBy(x => x).ToList();
        }

        /// <summary>Raporu kurar; beatTimes sıralı proje anlarıdır.</summary>
        public static JObject Measure(IList<long> cutTimes, IList<long> beatTimes)
        {
            var cuts = new List<long[]>();   // {kesme, vuruş, sapma}
            int outside = 0;
            if (beatTimes.Count > 0)
            {
                // müziğin çaldığı aralık: ilk/son vuruştan bir vuruş aralığı ötesi (dışındaki kesmenin "en yakın vuruşu" anlamsız)
                long interval = MedianInterval(beatTimes);
                foreach (long at in cutTimes)
                {
                    if (at < beatTimes[0] - interval || at > beatTimes[beatTimes.Count - 1] + interval) { outside++; continue; }
                    long beat = BeatSnap.Nearest(beatTimes, at).Value;
                    cuts.Add(new[] { at, beat, at - beat });
                }
            }
            else outside = cutTimes.Count;

            var o = new JObject { ["thresholdMs"] = OnBeatMs, ["cutCount"] = cuts.Count, ["outsideMusic"] = outside };
            if (cuts.Count > 0)
            {
                int onBeat = cuts.Count(c => Math.Abs(c[2]) <= OnBeatMs);
                o["onBeatCount"] = onBeat;
                o["onBeatRatio"] = Math.Round(onBeat / (double)cuts.Count, 3);
                o["medianMs"] = Median(cuts.Select(c => (double)c[2]));
                o["medianAbsMs"] = Median(cuts.Select(c => (double)Math.Abs(c[2])));
            }
            o["cuts"] = new JArray(cuts.Select(Json));
            o["worst"] = new JArray(cuts.OrderByDescending(c => Math.Abs(c[2])).ThenBy(c => c[0]).Take(WorstCount).Select(Json));
            return o;
        }

        private static JObject Json(long[] c)
        {
            return new JObject { ["atMs"] = c[0], ["beatMs"] = c[1], ["deviationMs"] = c[2] };
        }

        private static long MedianInterval(IList<long> beats)
        {
            if (beats.Count < 2) return 1000;   // tek vuruş: ±1 sn
            var gaps = new List<double>();
            for (int i = 1; i < beats.Count; i++) gaps.Add(beats[i] - beats[i - 1]);
            return (long)Math.Round(Median(gaps));
        }

        private static double Median(IEnumerable<double> values)
        {
            List<double> v = values.OrderBy(x => x).ToList();
            return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2.0;
        }

        /// <summary>beats raporunun kalıbı: kaynak + zaman tabanı + uyarılar, üstüne kesme ölçümü. Süzgeç (--every, --accents-only…) hangi vuruşlara bakılacağını seçer.</summary>
        public static JObject Report(AnalysisInput input, BeatsQuery q)
        {
            JObject o = AnalysisReports.BeatsReport(input, q);
            o.Remove("beats");
            foreach (JProperty p in Measure(CutTimes(input.Doc), BeatSnap.Times(q.Selected)).Properties()) o[p.Name] = p.Value;
            o["note"] = "deviationMs = kesme anı − en yakın vuruş (artı: kesme geç, eksi: erken). Yalnız rapor: proje değişmedi; kesmeleri vuruşa oturtmak için snapCutsToBeats.";
            return o;
        }
    }
}
