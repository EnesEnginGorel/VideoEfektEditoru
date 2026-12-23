using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Modulation;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G99: elle tempo (setTempo) her vuruş okuyanda aynı; tam bitişteki vuruşa efekt konmaz.
    internal static partial class Program
    {
        private static void T_G99()
        {
            _g46Dir = Path.Combine(_outDir, "G99");
            Directory.CreateDirectory(_g46Dir);
            _g45Dir = _g46Dir;
            G99_SetTempo();
            G99_Groups();
            G99_KeepsAfterAnalyze();
            G99_Errors();
            G99_LastBeat();
        }

        /// <summary>
        /// 24 sn'lik müzik klibi: sesler 140 BPM'de (ilk vuruş 300 ms, aralarda zayıf sekizlikler), ama analiz 2/3 tempo (93,3) bulmuş.
        /// </summary>
        private static EditorSession G99Session(string name, double confidence = 0.31)
        {
            string wav = Path.Combine(_g46Dir, name + ".wav"), clip;
            G45WriteWav(wav, new float[4800]);
            var a = new MediaAnalysis { HasAudio = true, Bpm = 93.3, Confidence = confidence, SourceDurationMs = 24000 };
            const double period = 60000.0 / 140;
            for (int i = 0; 300 + i * period / 2 < 23900; i++)
                a.Onsets.Add(new OnsetInfo { AtMs = (long)Math.Round(300 + i * period / 2), Strength = i % 2 == 1 ? 0.3 : i % 8 == 0 ? 1.0 : 0.7 });
            for (int i = 0; 300 + i * period * 1.5 < 23900; i++)
                a.Beats.Add(new BeatInfo { AtMs = (long)Math.Round(300 + i * period * 1.5), Strength = 0.5, Downbeat = i % 4 == 0 });
            a.Levels = new LevelEnvelope { Full = new byte[10], Bass = new byte[10], Mid = new byte[10], High = new byte[10] };
            AnalysisCache.SaveFor(wav, a);
            return G46Session(24000, wav, 24000, out clip);
        }

        private static double G99Off(IEnumerable<long> times, double bpm = 140, double first = 300)
        {
            double period = 60000.0 / bpm;
            List<double> d = times.Select(t => Math.Abs(t - first - Math.Round((t - first) / period) * period)).ToList();
            return d.Count == 0 ? double.MaxValue : d.Max();
        }

        private static void G99_SetTempo()
        {
            Section("G99-B setTempo: bütün okuyucular aynı düzeltilmiş ızgarayı görür");
            EditorSession s = G99Session("okur");
            var cache = new BeatGridCache();
            string md = s.Document.MediaPool.Single().Id, before = s.Document.ToJson();
            int steps = s.History.Count;
            double wrong = G99Off(cache.Get(s.Document).Beats.Select(b => b.AtMs));
            cache.Analyses(s.Document);
            Check("G99 önce: vuruşlar 2/3 tempoda, en çok " + (int)wrong + " ms kayık", wrong > 150);

            CommandResult r = s.Execute("setTempo", new JObject { ["media"] = md, ["bpm"] = 140 });
            TempoChange t = r.Tempos.SingleOrDefault();
            Check("G99 yalnız bpm: ilk vuruş bulunur ve sonuçta yazar (300 ±2 ms), json 'tempos'", r.Ok && t != null && t.FirstBeatFound && Math.Abs(t.FirstBeatMs.Value - 300) <= 2 && t.Bpm == 140
                && (long)JObject.Parse(r.ToJson())["tempos"][0]["firstBeatMs"] == t.FirstBeatMs && r.Warnings.Any(w => w.Contains("İlk vuruş")), r.ToJson());
            Check("G99 tek geçmiş satırı 'setTempo · Tempo: 140 BPM'", s.History.Count == steps + 1 && s.History.Last().Label == "setTempo · Tempo: 140 BPM", s.History.Last().Label);

            List<long> grid = cache.Get(s.Document).Beats.Select(b => b.AtMs).ToList();
            Check("G99 BeatGridCache (Invalidate'siz) yeni ızgara, sapma ≤ 3 ms", G99Off(grid) <= 3 && grid.Count > 50 && cache.Get(s.Document).Bpm == 140, G99Off(grid) + " ms, " + grid.Count);
            var args = JObject.Parse("{\"effect\":\"flash\",\"offsetMs\":0}");
            List<long> cachedPlan = s.PlanBeats(args, cache.Analyses(s.Document)).Places.Select(x => x.BeatMs).ToList(), plan = s.PlanBeats(args).Places.Select(x => x.BeatMs).ToList();
            Check("G99 PlanBeats: önbellekli ve önbelleksiz aynı, güven eşiği engel değil", plan.Count > 50 && plan.SequenceEqual(cachedPlan) && plan.All(grid.Contains), plan.Count + "/" + cachedPlan.Count);
            var input = new AnalysisInput { Doc = s.Document, Media = AnalysisAccess.Cached(s.Document) };
            BeatsQuery q = AnalysisReports.QueryBeats(input, null, new BeatPlacement.Filter());
            Check("G99 beats raporu aynı liste; analyze raporunda manualTempo ve detectedBpm", q.All.Select(b => b.AtMs).SequenceEqual(grid)
                && (double)AnalysisReports.AnalyzedMediaJson(input.Media[0])["manualTempo"]["detectedBpm"] == 93.3);

            Func<string, string, EditorSession> run = (command, json) => { EditorSession x = G45Reopen(s); G94Ok(x, command, json); return x; };
            Check("G99 \"beat:8\"", run("addMarker", "{\"atMs\":\"beat:8\"}").Document.Markers.Single().AtMs == grid[8]);
            List<long> sfx = run("placeSfxOnCuts", "{\"kind\":\"impact\",\"on\":\"beats\",\"offsetMs\":0}").Document.Tracks.SelectMany(x => x.Clips).Where(c => c.Media != md).Select(c => c.StartMs).ToList();
            Check("G99 placeSfxOnCuts on=beats (" + sfx.Count + " ses)", sfx.Count > 10 && G99Off(sfx) <= 3, G99Off(sfx).ToString("0"));

            // kesmeler: 24 sn'lik video 5. ve 9. sn'ye yakın bölünmüş
            Func<EditorSession> withVideo = () =>
            {
                EditorSession x = G45Reopen(s);
                string v = G94Ok(x, "addMedia", new JObject { ["path"] = Path.Combine(_g46Dir, "v.mp4"), ["durationMs"] = 60000, ["width"] = 1920, ["height"] = 1080 }).CreatedIds[0];
                G94Ok(x, "addClip", new JObject { ["media"] = v, ["startMs"] = 0, ["inMs"] = 10000, ["outMs"] = 34000 });
                return x;
            };
            Func<EditorSession, List<long>> cuts = x => x.Document.Tracks.Where(k => k.Kind == ProjectDocument.VideoKind).SelectMany(k => k.Clips).Select(c => c.StartMs).Where(c => c > 0).ToList();
            EditorSession cut = withVideo();
            string vid = cut.Document.Tracks.Where(k => k.Kind == ProjectDocument.VideoKind).SelectMany(k => k.Clips).Single().Id;
            G94Ok(cut, "splitAt", new JObject { ["id"] = vid, ["atMs"] = grid[11] + 60 });
            G94Ok(cut, "snapCutsToBeats", new JObject { ["media"] = md });
            Check("G99 snapCutsToBeats", cuts(cut).SequenceEqual(new[] { grid[11] }), string.Join(",", cuts(cut)));
            cut = withVideo();
            G94Ok(cut, "placeTransitionsOnBeats", new JObject { ["media"] = md, ["transition"] = "fade", ["every"] = 4, ["durationMs"] = 100, ["fromMs"] = 2000, ["toMs"] = 20000 });
            Check("G99 placeTransitionsOnBeats (" + cuts(cut).Count + " kesim)", cuts(cut).Count > 5 && cuts(cut).All(grid.Contains), string.Join(",", cuts(cut)));

            EditorSession mod = run("addEffect", "{\"effect\":\"flash\",\"startMs\":0}");
            G94Ok(mod, "setModulator", "{\"id\":\"fx_1\",\"target\":\"intensity\",\"source\":\"beat\",\"amount\":1}");
            SignalProvider sp = SignalProvider.Create(mod.Document);
            ModulatorSpec spec = mod.Document.AllItems().Single().Modulators.Single();
            Check("G99 modülatör: sinyal düzeltilmiş vuruşta tepede, aralarında düşük", sp != null && sp.Signal(spec, grid[9]) > 0.9 && sp.Signal(spec, grid[9] - 30) < 0.5,
                sp == null ? "null" : sp.Signal(spec, grid[9]) + " / " + sp.Signal(spec, grid[9] - 30));

            string after = s.Document.ToJson();
            ProjectLoadResult back = ProjectDocument.Parse(after);
            Check("G99 kaydet-aç: tempo korunur, bayt bayt aynı; elle tempo yokken 'tempo' alanı yazılmaz", back.Success && back.Document.ToJson() == after && back.Document.MediaPool[0].Tempo.Bpm == 140 && !before.Contains("\"tempo\"")
                && ProjectDocument.Parse(before).Document.ToJson() == before);
            Check("G99 tek geri al ilk belge; önbellek de eski ızgaraya döner", s.Undo() && s.Document.ToJson() == before && G99Off(cache.Get(s.Document).Beats.Select(b => b.AtMs)) == wrong);
            s.Redo();

            r = s.Execute("setTempo", new JObject { ["media"] = md, ["bpm"] = 140, ["firstBeatMs"] = 1000 });
            grid = cache.Get(s.Document).Beats.Select(b => b.AtMs).ToList();
            Check("G99 firstBeatMs verilince aynen: vuruşlar 1000 ms'den, öncesi yok, ölçü başı orada", r.Ok && grid[0] == 1000 && G99Off(grid, 140, 1000) <= 1 && cache.Get(s.Document).Beats[0].Downbeat);
            r = s.Execute("setTempo", new JObject { ["media"] = md, ["bpm"] = 140, ["firstBeatMs"] = 1000 });
            Check("G99 aynı tempo yeniden: geçmiş adımı açılmaz", r.Ok && s.History.Count == steps + 2 && r.Warnings.Any(w => w.Contains("zaten bu tempoda")));
            r = s.Execute("setTempo", new JObject { ["media"] = md, ["clear"] = true });
            Check("G99 clear: otomatik tempo, belge ilk hâli", r.Ok && r.Tempos.Single().Cleared && r.Tempos[0].Bpm == 93.3 && s.Document.ToJson() == before);
        }

        private static EditorSession G45Reopen(EditorSession s)
        {
            var x = new EditorSession(ProjectDocument.Parse(s.Document.ToJson()).Document, G45Effects);
            return x;
        }

        private static void G99_Groups()
        {
            Section("G99-B vuruş grubu eski yerinde kalır, söylenir, yeniden dizilir");
            EditorSession s = G99Session("grup");
            string md = s.Document.MediaPool.Single().Id;
            G95Place(s, "{\"effect\":\"flash\",\"every\":2,\"layer\":\"free\",\"offsetMs\":0}");
            string id = G95G(s).Id;
            List<long> old = G95Items(s).Select(e => e.StartMs).ToList();
            CommandResult r = s.Execute("setTempo", new JObject { ["media"] = md, ["bpm"] = 140 });
            Check("G99 efektler oynamadı; staleGroups ve uyarı grubu söylüyor", r.Ok && G95Items(s).Select(e => e.StartMs).SequenceEqual(old) && r.Tempos.Single().StaleGroups.SequenceEqual(new[] { id })
                && r.Warnings.Any(w => w.StartsWith("1 vuruş grubu eski tempoya göre duruyor", StringComparison.Ordinal)), string.Join(" | ", r.Warnings));
            G95Place(s, "{\"replaceGroup\":\"" + id + "\"}");
            List<long> now = G95Items(s).Select(e => e.StartMs).ToList();
            Check("G99 replaceGroup yeni ızgaraya dizer (" + old.Count + " → " + now.Count + " yer)", now.Count > old.Count && G99Off(now) <= 3, G99Off(now).ToString("0"));
        }

        private static void G99_KeepsAfterAnalyze()
        {
            Section("G99-B yeniden analiz düzeltmeyi silmez; kesin analizli müzik");
            string wav = Path.Combine(_g46Dir, "tik140.wav"), clip;
            G45WriteWav(wav, G45Clicks(140, 8));
            bool cached;
            AnalysisCache.GetOrCompute(wav, false, true, out cached);
            EditorSession s = G46Session(8000, wav, 8000, out clip);
            string md = s.Document.MediaPool.Single().Id;
            G94Ok(s, "setTempo", new JObject { ["media"] = md, ["bpm"] = 70 });
            string sidecar = File.ReadAllText(MediaAnalysis.SidecarPath(wav));
            AnalyzedMedia am = ProjectAnalysis.AnalyzeAll(s.Document, true).Single();
            Check("G99 analyze --force sonrası: vuruşlar yine 70 BPM, otomatik bulunan 140; analysis.json elle tempoyu bilmez", am.Analysis.Bpm == 70 && Math.Abs(am.DetectedBpm - 140) < 0.5
                && File.ReadAllText(MediaAnalysis.SidecarPath(wav)) == sidecar && Math.Abs(MediaAnalysis.TryParse(sidecar).Bpm - 140) < 0.5, am.Analysis.Bpm + " / " + am.DetectedBpm);

            EditorSession m = G45Videoless(16000);
            string music = G94Ok(m, "addMusic", "{\"style\":\"phonk\",\"seed\":5,\"durationMs\":16000}").CreatedIds[0];
            CommandResult r = m.Execute("setTempo", new JObject { ["media"] = music, ["bpm"] = 70 });
            Check("G99 editörün ürettiği müzikte çalışır ve uyarır", r.Ok && r.Warnings.Any(w => w.Contains("zaten kesin biliniyor")) && AnalysisAccess.Cached(m.Document).Single().Analysis.Bpm == 70, r.ToJson());
        }

        private static void G99_Errors()
        {
            Section("G99-B bilerek-boz");
            EditorSession s = G99Session("hata");
            string md = s.Document.MediaPool.Single().Id;
            string image = G94Ok(s, "addMedia", new JObject { ["path"] = Path.Combine(_g46Dir, "r.png"), ["width"] = 100, ["height"] = 100 }).CreatedIds[0];
            string raw = Path.Combine(_g46Dir, "analizsiz.wav");
            G45WriteWav(raw, new float[4800]);
            string bare = G94Ok(s, "addMedia", new JObject { ["path"] = raw, ["durationMs"] = 5000 }).CreatedIds[0];
            string before = s.Document.ToJson();
            ExpectError(s, "G99 olmayan medya", "setTempo", "{\"media\":\"md_99\",\"bpm\":120}", ErrorCodes.NotFound, md, "media");
            ExpectError(s, "G99 görsel medya", "setTempo", "{\"media\":\"" + image + "\",\"bpm\":120}", ErrorCodes.InvalidValue, "müziğin", "media");
            foreach (string bpm in new[] { "0", "-120", "1000", "29.9" })
                ExpectError(s, "G99 bpm " + bpm, "setTempo", "{\"media\":\"" + md + "\",\"bpm\":" + bpm + "}", ErrorCodes.OutOfRange, "30..400", "bpm");
            ExpectError(s, "G99 analizsiz medya", "setTempo", "{\"media\":\"" + bare + "\",\"bpm\":120}", AnalysisAccess.MissingCode, "analiz", "media");
            ExpectError(s, "G99 firstBeatMs sesin dışında", "setTempo", "{\"media\":\"" + md + "\",\"bpm\":120,\"firstBeatMs\":24000}", ErrorCodes.OutOfRange, "23999", "firstBeatMs");
            ExpectError(s, "G99 bpm de clear da yok", "setTempo", "{\"media\":\"" + md + "\"}", ErrorCodes.MissingArg, "clear", "bpm");
            ExpectError(s, "G99 clear + bpm", "setTempo", "{\"media\":\"" + md + "\",\"bpm\":120,\"clear\":true}", ErrorCodes.InvalidValue, "clear", "clear");
            CommandResult r = s.Execute("setTempo", new JObject { ["media"] = md, ["clear"] = true });
            Check("G99 hatalar belgeyi değiştirmez; düzeltme yokken clear uyarır, adım açmaz", r.Ok && r.Warnings.Count == 1 && s.Document.ToJson() == before);
            G94Ok(s, "setTempo", new JObject { ["media"] = md, ["bpm"] = 140 });
            string good = s.Document.ToJson();
            Check("G99 belgede bozuk tempo: anlaşılır hata", good.Contains("\"bpm\": 140.0") && !ProjectDocument.Parse(good.Replace("\"bpm\": 140.0", "\"bpm\": 0")).Success && !ProjectDocument.Parse(good.Replace("\"bpm\": 140.0", "\"bpm\": \"hızlı\"")).Success);
        }

        /// <summary>12 sn'lik proje, 20 sn'lik 120 BPM müzik (ilk vuruş 0): 12,00'da da vuruş var.</summary>
        private static EditorSession G99TwelveSeconds(long firstBeatMs = 0)
        {
            string clip, wav = G46FakeAudio("bitis_" + firstBeatMs, 20000, 0.9, firstBeatMs, 500);
            EditorSession s = G46Session(12000, wav, 20000, out clip);
            G94Ok(s, "trimClip", new JObject { ["id"] = clip, ["inMs"] = 0, ["outMs"] = 12000 });
            return s;
        }

        private static void G99_LastBeat()
        {
            Section("G99-D tam bitişteki vuruşa efekt konmaz, proje uzamaz");
            foreach (int offset in new[] { -40, 0, 30 })
                foreach (string layer in new[] { "", ",\"layer\":\"free\"" })
                {
                    string json = "{\"effect\":\"flash\",\"every\":2,\"offsetMs\":" + offset + layer + "}";
                    EditorSession s = G99TwelveSeconds();
                    long length = Timeline.ProjectDurationMs(s.Document);
                    BeatPlan plan = s.PlanBeats(JObject.Parse(json));
                    G94Ok(s, "placeOnBeats", json);
                    List<EffectItem> placed = G46Effects(s, "flash");
                    Check("G99 kaydırma " + offset + (layer == "" ? "" : ", tek grup") + ": 12,00 atlanır, 11,00 konur, plan " + plan.Count + " = konan " + placed.Count + ", proje 12.000 ms",
                        length == 12000 && Timeline.ProjectDurationMs(s.Document) == 12000 && plan.Count == 12 && placed.Count == 12 && placed.Last().StartMs == 11000 + offset
                        && plan.Skipped.Single().BeatMs == 12000 && plan.Skipped[0].Reason == BeatSkip.Outside, Timeline.ProjectDurationMs(s.Document) + " ms");
                }
            Func<long, BeatPlan> lastBeat = first => G99TwelveSeconds(first).PlanBeats(JObject.Parse("{\"effect\":\"flash\",\"every\":1}"));
            Check("G99 son karedeki vuruş (11.980) atlanır, bir kareden erkeni (11.960) konur", lastBeat(480).Skipped.Any(x => x.BeatMs == 11980) && lastBeat(460).Places.Last().BeatMs == 11960);
            EditorSession near = G99TwelveSeconds(300);
            G94Ok(near, "placeOnBeats", "{\"effect\":\"flash\"}");
            Console.WriteLine("  BİLGİ  G99 11,8 sn'deki vuruşa konan flaş projeyi " + (Timeline.ProjectDurationMs(near.Document) - 12000) + " ms uzatıyor (kapsam dışı; değiştirilmedi)");
        }
    }
}
