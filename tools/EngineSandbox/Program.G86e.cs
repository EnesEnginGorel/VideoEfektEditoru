using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G86 (T6-1 E): ters oynatılan ve bölünen müzikte vuruş anları; klip efektinde setItem.startMs sınırı.
    internal static partial class Program
    {
        static partial void G86_Small()
        {
            Section("G86-5 küçük düzeltmeler: ters klipte vuruşlar, bölünen müzikte çift vuruş, klip efektinde setItem.startMs");
            string wav = Path.Combine(_g45Dir, "ton_ters.wav");
            G45WriteWav(wav, G45Tone(10, -14));
            var beatMs = new long[20];
            for (int i = 0; i < beatMs.Length; i++) beatMs[i] = 500 * i;

            Func<EditorSession> project = () =>
            {
                EditorSession s = G45Videoless(20000);
                G86AudioClip(s, wav, 10000, 2000, 1000, 6200);   // kaynak 1000–6200 → proje 2000–7200
                return s;
            };
            Func<EditorSession, List<long>> beats = s =>
            {
                var am = new AnalyzedMedia { Media = s.Document.MediaPool.First(m => m.Kind == MediaRef.AudioKind), Analysis = G45FakeAnalysis(0.9, beatMs), CoverageMs = 5200 };
                return ProjectAnalysis.BeatsInProject(s.Document, am).Select(b => b.AtMs).ToList();
            };
            Func<List<long>, string> list = l => string.Join(",", l);

            EditorSession r = project();
            string clip = r.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            CommandResult rev = Run(r, "setClip", "{\"id\":\"" + clip + "\",\"reverse\":true}");
            // ters: proje anı = 2000 + (6200 − kaynak vuruşu); kaynak 6000 en önce (2200), kaynak 1000 en sonda (7200)
            var expected = Enumerable.Range(2, 11).Select(k => 2000L + 6200 - 500 * k).OrderBy(x => x).ToList();
            Check("G86 ters klipte vuruşlar aynalanır (2200 … 7200)", rev.Ok && beats(r).SequenceEqual(expected), list(beats(r)));
            Check("bilerek-boz: ters klipte düz hesap (2000, 2500…) çıkmaz", !beats(r).Contains(2000) && !beats(r).Contains(2500));
            CommandResult fast = Run(r, "setClip", "{\"id\":\"" + clip + "\",\"speed\":2}");
            Check("G86 ters + 2× hızlı: ilk vuruş 2100, son 4600", fast.Ok && beats(r).First() == 2100 && beats(r).Last() == 4600, list(beats(r)));

            // bölme tam vuruşta: kaynak 3000 = proje 4000
            EditorSession s1 = project();
            List<long> before = beats(s1);
            CommandResult sp = Run(s1, "splitAt", "{\"id\":\"" + s1.Document.Tracks.SelectMany(t => t.Clips).First().Id + "\",\"atMs\":4000}");
            Check("G86 müzik vuruşta bölününce vuruş listesi değişmez (çift vuruş yok)", sp.Ok && beats(s1).SequenceEqual(before) && before.Count(x => x == 4000) == 1, list(beats(s1)));
            List<ClipItem> halves = s1.Document.Tracks.SelectMany(t => t.Clips).ToList();
            Check("bilerek-boz: ayıklama olmasa 4000 iki parçadan da gelirdi", halves.Count == 2 && halves.All(c => ProjectAnalysis.SourceToProjectMs(c, 3000) == 4000));
            EditorSession s2 = project();
            string c2 = s2.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            Run(s2, "setClip", "{\"id\":\"" + c2 + "\",\"reverse\":true}");
            List<long> revBefore = beats(s2);
            CommandResult sp2 = Run(s2, "splitAt", "{\"id\":\"" + c2 + "\",\"atMs\":" + revBefore[4] + "}");
            Check("G86 ters müzik vuruşta bölününce de liste aynı", sp2.Ok && beats(s2).SequenceEqual(revBefore), list(beats(s2)));

            // klip efektinde setItem.startMs
            EditorSession e = G45Videoless(10000);
            string img = G45ImageClip(e, 1000, 2000);
            CommandResult add = Run(e, "addEffect", "{\"effect\":\"flash\",\"clip\":\"" + img + "\",\"startMs\":0}");
            string fx = add.Ok ? add.CreatedIds[0] : "?";
            Check("G86 klip efektinde setItem startMs klip süresinin içinde (1999) olur", add.Ok && Run(e, "setItem", "{\"id\":\"" + fx + "\",\"startMs\":1999}").Ok);
            ExpectError(e, "bilerek-boz: klip süresi kadar startMs (2000) → OUT_OF_RANGE", "setItem", "{\"id\":\"" + fx + "\",\"startMs\":2000}", ErrorCodes.OutOfRange, "1999", "startMs");
            ExpectError(e, "bilerek-boz: zaman çizgisi içinde ama klip dışında (2500) → OUT_OF_RANGE", "setItem", "{\"id\":\"" + fx + "\",\"startMs\":2500}", ErrorCodes.OutOfRange, "1999", "startMs");
            G45ImageClip(e, 3000, 5000);
            CommandResult trackFx = Run(e, "addEffect", "{\"effect\":\"flash\",\"startMs\":0}");
            Check("G86 efekt izindeki efektte sınır yine zaman çizgisi (5000 olur)", trackFx.Ok && Run(e, "setItem", "{\"id\":\"" + trackFx.CreatedIds[0] + "\",\"startMs\":5000}").Ok);
        }
    }
}
