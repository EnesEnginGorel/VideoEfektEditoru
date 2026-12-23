using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G86 (T6-1 C): kesim–vuruş raporu.
    internal static partial class Program
    {
        // ---------------------------------------------------------------- C: kesim–vuruş raporu

        /// <summary>Kesme anlarında bölünmüş görsel klipler + 0'dan başlayan müzik klibi.</summary>
        private static EditorSession G86CutProject(string wav, long musicMs, IList<long> cutsAt, long endMs)
        {
            EditorSession s = G45Videoless(endMs);
            string color = G45Png();
            long prev = 0;
            foreach (long at in cutsAt.Concat(new[] { endMs })) { G86Clip(s, color, prev, at - prev); prev = at; }
            G86AudioClip(s, wav, musicMs, 0, 0, musicMs);
            return s;
        }

        private static JObject G86CutReport(EditorSession s, MediaAnalysis analysis)
        {
            var input = new AnalysisInput { Doc = s.Document };
            input.Media.Add(new AnalyzedMedia { Media = s.Document.MediaPool.First(m => m.Kind == MediaRef.AudioKind), Analysis = analysis, CoverageMs = analysis.SourceDurationMs > 0 ? analysis.SourceDurationMs : 1 });
            BeatsQuery q = AnalysisReports.QueryBeats(input, null, new BeatPlacement.Filter());
            if (q.Error != null) throw new InvalidOperationException(q.Error.Message);
            return CutReport.Report(input, q);
        }

        private static string G86Devs(JToken list)
        {
            return string.Join(",", ((JArray)list).Select(c => (long)c["deviationMs"]));
        }

        static partial void G86_Cuts()
        {
            Section("G86-3 kesim–vuruş raporu (120 BPM; işaretli sapma, ≤ 70 ms oranı, medyan, en kötü 5)");
            string wav = Path.Combine(_g45Dir, "ton_kesim.wav");
            G45WriteWav(wav, G45Tone(10, -14));
            // elle: vuruşlar 500·k; kesmeler → sapma +30, −50, +100, 0, −200, +70, +71
            var cutsAt = new long[] { 1030, 1950, 3100, 4000, 4800, 6070, 7071 };
            EditorSession s = G86CutProject(wav, 10000, cutsAt, 9000);
            var beats = new long[20];
            for (int i = 0; i < beats.Length; i++) beats[i] = 500 * i;
            MediaAnalysis fake = G45FakeAnalysis(0.9, beats);
            JObject r = G86CutReport(s, fake);
            Check("G86 kesmeler = bitişik klip çiftleri (7), sapmalar elle hesapla aynı ve işaretli", (int)r["cutCount"] == 7 && G86Devs(r["cuts"]) == "30,-50,100,0,-200,70,71", r.ToString());
            Check("G86 ≤ 70 ms oranı 4/7, medyan +30, mutlak medyan 70", (int)r["onBeatCount"] == 4 && Math.Abs((double)r["onBeatRatio"] - 0.571) < 1e-9 && (double)r["medianMs"] == 30 && (double)r["medianAbsMs"] == 70,
                r["onBeatCount"] + " " + r["onBeatRatio"] + " " + r["medianMs"] + " " + r["medianAbsMs"]);
            Check("G86 en kötü 5 (mutlak sapmaya göre)", G86Devs(r["worst"]) == "-200,100,71,70,-50", G86Devs(r["worst"]));
            Check("G86 rapor beats kalıbında: ok, source (mediaId, bpm), timeBase=project, 'beats' listesi yok", (bool)r["ok"] && r["source"]["mediaId"] != null && (string)r["timeBase"] == "project" && r["beats"] == null);
            JObject off = CutReport.Measure(new long[] { 1100, 2100 }, beats);
            Check("bilerek-boz: 100 ms geç kesmeler → vuruşta 0", (int)off["onBeatCount"] == 0 && (double)off["medianMs"] == 100);
            JObject outside = CutReport.Measure(new long[] { 2000, 30000 }, beats);
            Check("G86 müziğin bittiği yerdeki kesme ayrı sayılır (outsideMusic)", (int)outside["cutCount"] == 1 && (int)outside["outsideMusic"] == 1);
            JObject none = CutReport.Measure(new long[0], beats);
            Check("G86 kesmesiz projede rapor boş ve hatasız", (int)none["cutCount"] == 0 && none["medianMs"] == null);

            // 3 dakikalık gerçek analiz: tık izi 120 BPM, ilk tık 300 ms → vuruşlar 300 + 500·k; kesmeler her 2 sn'de tam vuruşta
            string longWav = Path.Combine(_g45Dir, "tik180.wav");
            G45WriteWav(longWav, G45Clicks(120, 181));
            MediaAnalysis real = AnalysisCache.Compute(longWav, false);
            var onBeat = new List<long>();
            for (long at = 2300; at <= 178300; at += 2000) onBeat.Add(at);
            JObject lr = G86CutReport(G86CutProject(longWav, 181000, onBeat, 180000), real);
            List<long> devs = ((JArray)lr["cuts"]).Select(c => (long)c["deviationMs"]).ToList();
            double firstTen = devs.Take(10).Average(), lastTen = devs.Skip(devs.Count - 10).Average();
            Check("G86 3 dakika 120 BPM: " + devs.Count + " kesmenin hepsi vuruşta (en büyük " + devs.Max(d => Math.Abs(d)) + " ms), birikimli kayma yok (ilk 10 ort. " + firstTen.ToString("0.0") + ", son 10 ort. " + lastTen.ToString("0.0") + ")",
                devs.Count == onBeat.Count && (double)lr["onBeatRatio"] == 1.0 && devs.Max(d => Math.Abs(d)) <= 20 && Math.Abs(lastTen - firstTen) <= 5, G86Devs(lr["cuts"]));
        }
    }
}
