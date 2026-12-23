using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Render;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VfxCli
{
    // G45: analiz katmanı alt komutları (analyze, beats, silence, loudness, lint, moments). İş mantığı MyProject.Engine\Analysis'te (MCP ile ortak);
    // burada yalnız argüman ayrıştırma + JSON/metin yazma var.
    internal static partial class Program
    {
        /// <summary>Girdiyi açar (proje ya da video/ses); hata olursa JSON yazıp null döner (çıkış kodu 1).</summary>
        private static AnalysisInput OpenAnalysisInput(Args a, bool force, bool cacheOnly, CancellationToken ct)
        {
            ApplyCacheDir(a);
            try
            {
                AnalysisInput input = AnalysisInput.Open(a.Positional[0], force, cacheOnly, s => Console.Error.WriteLine(s), ct);
                foreach (string w in input.Warnings) Console.Error.WriteLine("UYARI: " + w);
                return input;
            }
            catch (AnalysisInputException ex)
            {
                WriteErrors(ex.Errors);
                WriteErrorJsonToStderr(ex.Errors);
                return null;
            }
        }

        private static double ParseDouble(string text, string option, double min, double max, string example)
        {
            double v;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v) || v < min || v > max)
                throw new UsageException(option + " için " + min.ToString(CultureInfo.InvariantCulture) + "–" + max.ToString(CultureInfo.InvariantCulture)
                    + " arasında bir sayı bekleniyordu (ondalık ayırıcı nokta), verilen: '" + text + "'.", "örnek: " + option + " " + example);
            return v;
        }

        private static CancellationTokenSource LinkCtrlC(out ConsoleCancelEventHandler handler)
        {
            var cts = new CancellationTokenSource();
            handler = (s, e) => { e.Cancel = true; cts.Cancel(); };
            Console.CancelKeyPress += handler;
            return cts;
        }

        private static int Cancelled()
        {
            return Fail(ErrorCodes.Cancelled, "Analiz iptal edildi; proje değişmedi.", "yeniden başlatmak için komutu tekrar çalıştırın", null);
        }

        // ---------------------------------------------------------------- analyze

        private static int CmdAnalyze(Args a)
        {
            ConsoleCancelEventHandler h;
            using (CancellationTokenSource cts = LinkCtrlC(out h))
            {
                try
                {
                    AnalysisInput input = OpenAnalysisInput(a, a.Flags.Contains("force"), false, cts.Token);
                    if (input == null) return 1;
                    JObject report = AnalysisReports.AnalyzeReport(input);
                    if (a.Flags.Contains("score")) AnalysisReports.AddClipScores(report, input, a.Flags.Contains("force"), cts.Token);   // G86: an puanları
                    Console.Out.WriteLine(report.ToString(Formatting.Indented));
                    bool ok = (bool)report["ok"];
                    if (!ok) WriteErrorJsonToStderr(((JArray)report["errors"]).Select(e => new EngineError((string)e["code"], (string)e["message"], (string)e["hint"], (string)e["path"])));
                    return ok ? 0 : 1;
                }
                catch (OperationCanceledException) { return Cancelled(); }
                finally { Console.CancelKeyPress -= h; }
            }
        }

        // ---------------------------------------------------------------- beats

        private static int CmdBeats(Args a)
        {
            bool addMarkers = a.Flags.Contains("add-markers");
            string place = a.Has("place") ? a.Options["place"] : null;
            if (a.Has("label") && !addMarkers) throw new UsageException("--label yalnız --add-markers ile kullanılır.", "örnek: vfxcli beats proje.vfxproj --add-markers --label vuruş");
            if (a.Has("offset-ms") && place == null) throw new UsageException("--offset-ms yalnız --place ile kullanılır.", "örnek: vfxcli beats proje.vfxproj --place flash --offset-ms -40");
            bool isProject = a.Positional[0].EndsWith(".vfxproj", StringComparison.OrdinalIgnoreCase);
            bool cuts = a.Flags.Contains("cuts");   // G86: kesim–vuruş raporu (yalnız okur)
            if (cuts && (addMarkers || place != null)) throw new UsageException("--cuts yalnız rapor verir; --add-markers/--place ile birlikte kullanılmaz.", "örnek: vfxcli beats proje.vfxproj --cuts");
            if (cuts && !isProject) throw new UsageException("--cuts bir proje dosyası (.vfxproj) ister, verilen: " + a.Positional[0] + ".", "örnek: vfxcli beats proje.vfxproj --cuts");
            if ((addMarkers || place != null) && !isProject)
                throw new UsageException("--add-markers ve --place bir proje dosyası (.vfxproj) ister, verilen: " + a.Positional[0] + ".", "örnek: vfxcli beats proje.vfxproj --place flash --every 2");

            var filter = new BeatPlacement.Filter
            {
                AccentsOnly = a.Flags.Contains("accents-only"),
                MinStrength = a.Has("min-strength") ? ParseDouble(a.Options["min-strength"], "--min-strength", 0, 1, "0.3") : 0,
                Every = a.Has("every") ? ParseRange(a.Options["every"], "--every", 1, BeatPlacement.MaxEvery, "2") : 1
            };
            long offsetMs = a.Has("offset-ms") ? ParseLong(a.Options["offset-ms"], "--offset-ms", "-40") : -40;
            string label = a.Has("label") ? a.Options["label"] : "vuruş";
            double minConfidence = a.Has("min-confidence") ? ParseDouble(a.Options["min-confidence"], "--min-confidence", 0, 1, "0.3") : 0.3;
            string media = a.Has("media") ? a.Options["media"] : null;

            ConsoleCancelEventHandler h;
            using (CancellationTokenSource cts = LinkCtrlC(out h))
            {
                try
                {
                    AnalysisInput input = OpenAnalysisInput(a, false, false, cts.Token);
                    if (input == null) return 1;
                    BeatsQuery q = AnalysisReports.QueryBeats(input, media, filter);
                    if (q.Error != null) { WriteErrors(new List<EngineError> { q.Error }); WriteErrorJsonToStderr(new[] { q.Error }); return 1; }
                    if (q.LowConfidence)
                        Console.Error.WriteLine("UYARI: vuruş güveni düşük (" + q.Source.Analysis.Confidence.ToString("0.00", CultureInfo.InvariantCulture) + "): vuruşlar tahmindir.");

                    if (cuts) return WriteCutReport(CutReport.Report(input, q), a.Flags.Contains("json"));

                    JObject report = AnalysisReports.BeatsReport(input, q);
                    if (!addMarkers && place == null)
                    {
                        if (a.Flags.Contains("json")) { Console.Out.WriteLine(report.ToString(Formatting.Indented)); return 0; }
                        MyProject.Engine.Analysis.MediaAnalysis an = q.Source.Analysis;
                        Console.Out.WriteLine("Tempo: " + an.Bpm.ToString("0.0", CultureInfo.InvariantCulture) + " BPM, güven " + an.Confidence.ToString("0.00", CultureInfo.InvariantCulture)
                            + (q.LowConfidence ? " (DÜŞÜK)" : "") + "; vuruş: " + q.Selected.Count + "/" + q.All.Count + " (" + (input.IsProject ? "proje" : "kaynak") + " zamanı)");
                        foreach (ProjectBeat b in q.Selected)
                            Console.Out.WriteLine("  " + b.AtMs.ToString(CultureInfo.InvariantCulture) + " ms  güç " + b.Strength.ToString("0.00", CultureInfo.InvariantCulture)
                                + (b.Downbeat ? "  ölçü başı" : "") + (b.Accent ? "  ACCENT" : ""));
                        return 0;
                    }

                    if (q.Selected.Count == 0)
                    {
                        report["warnings"] = new JArray(report["warnings"].Concat(new[] { (JToken)"Seçilen vuruş yok (filtreler çok sıkı ya da ses vuruşsuz), proje değişmedi." }));
                        report["createdIds"] = new JArray();
                        Console.Out.WriteLine(report.ToString(Formatting.Indented));
                        return 0;
                    }

                    EditorSession session;
                    JArray batch;
                    CommandResult result = AnalysisReports.Place(input, q, OpenEffects(a), addMarkers ? label : null, place, offsetMs, minConfidence, out session, out batch);
                    if (!result.Ok)
                    {
                        // Güven/seçenek hatası da, Batch hatası da aynı biçim: ok=false + errors (dosya değişmedi)
                        JObject fail = JObject.Parse(result.ToJson());
                        Console.Out.WriteLine(fail.ToString(Formatting.Indented));
                        WriteErrorJsonToStderr(result.Errors);
                        return 1;
                    }
                    ProjectFile.Save(a.Positional[0], session.Document);   // atomik kayıt
                    JObject o = JObject.Parse(result.ToJson());
                    o["beats"] = report["beats"];
                    o["source"] = report["source"];
                    o["commands"] = batch;
                    Console.Out.WriteLine(o.ToString(Formatting.Indented));
                    return 0;
                }
                catch (OperationCanceledException) { return Cancelled(); }
                finally { Console.CancelKeyPress -= h; }
            }
        }

        private static int WriteCutReport(JObject r, bool json)
        {
            if (json) { Console.Out.WriteLine(r.ToString(Formatting.Indented)); return 0; }
            int count = (int)r["cutCount"];
            Console.Out.WriteLine("Kesme: " + count + " (müzik dışında kalan " + r["outsideMusic"] + ")"
                + (count == 0 ? "" : "; vuruşta (±" + r["thresholdMs"] + " ms): " + r["onBeatCount"] + " = %" + Math.Round((double)r["onBeatRatio"] * 100).ToString(CultureInfo.InvariantCulture)
                    + "; medyan sapma " + ((double)r["medianMs"]).ToString("0.#", CultureInfo.InvariantCulture) + " ms (mutlak " + ((double)r["medianAbsMs"]).ToString("0.#", CultureInfo.InvariantCulture) + " ms)"));
            foreach (JObject c in (JArray)r["cuts"])
                Console.Out.WriteLine("  " + c["atMs"] + " ms  sapma " + ((long)c["deviationMs"]).ToString("+0;-0;0", CultureInfo.InvariantCulture) + " ms (vuruş " + c["beatMs"] + ")");
            if (count > CutReport.WorstCount)
                Console.Out.WriteLine("En kötü " + CutReport.WorstCount + ": " + string.Join(", ", ((JArray)r["worst"]).Select(c => c["atMs"] + " ms (" + ((long)c["deviationMs"]).ToString("+0;-0;0", CultureInfo.InvariantCulture) + ")")));
            return 0;
        }

        // ---------------------------------------------------------------- silence

        private static int CmdSilence(Args a)
        {
            double thr = a.Has("threshold-db") ? ParseDouble(a.Options["threshold-db"], "--threshold-db", -120, 0, "-35") : MyProject.Video.Analysis.SilenceDetector.DefaultThresholdDb;
            long minMs = a.Has("min-ms") ? ParseLong(a.Options["min-ms"], "--min-ms", "400") : MyProject.Video.Analysis.SilenceDetector.DefaultMinMs;
            if (minMs < 50 || minMs > 600000) throw new UsageException("--min-ms 50–600000 arasında olmalı, verilen: " + minMs + ".", "örnek: --min-ms 400");
            string media = a.Has("media") ? a.Options["media"] : null;
            ConsoleCancelEventHandler h;
            using (CancellationTokenSource cts = LinkCtrlC(out h))
            {
                try
                {
                    AnalysisInput input = OpenAnalysisInput(a, false, false, cts.Token);
                    if (input == null) return 1;
                    EngineError error;
                    JObject report = AnalysisReports.SilenceReport(input, media, thr, minMs, cts.Token, out error);
                    if (report == null) { WriteErrors(new List<EngineError> { error }); WriteErrorJsonToStderr(new[] { error }); return 1; }
                    if (a.Flags.Contains("json")) { Console.Out.WriteLine(report.ToString(Formatting.Indented)); return 0; }
                    Console.Out.WriteLine("Sessiz aralıklar (eşik " + thr.ToString("0.###", CultureInfo.InvariantCulture) + " dB, en az " + minMs + " ms): " + report["count"]);
                    foreach (JObject s in (JArray)report["silences"])
                        Console.Out.WriteLine("  " + s["startMs"] + "–" + s["endMs"] + " ms  (" + s["durationMs"] + " ms)");
                    Console.Out.WriteLine("(yalnız öneri: kesme uygulanmadı)");
                    return 0;
                }
                catch (OperationCanceledException) { return Cancelled(); }
                finally { Console.CancelKeyPress -= h; }
            }
        }

        // ---------------------------------------------------------------- loudness

        private static int CmdLoudness(Args a)
        {
            string media = a.Has("media") ? a.Options["media"] : null;
            ConsoleCancelEventHandler h;
            using (CancellationTokenSource cts = LinkCtrlC(out h))
            {
                try
                {
                    AnalysisInput input = OpenAnalysisInput(a, false, false, cts.Token);
                    if (input == null) return 1;
                    EngineError error;
                    JObject report = AnalysisReports.LoudnessReport(input, media, out error);
                    if (report == null) { WriteErrors(new List<EngineError> { error }); WriteErrorJsonToStderr(new[] { error }); return 1; }
                    Console.Out.WriteLine(report.ToString(Formatting.Indented));
                    return 0;
                }
                catch (OperationCanceledException) { return Cancelled(); }
                finally { Console.CancelKeyPress -= h; }
            }
        }

        // ---------------------------------------------------------------- lint

        private static int CmdLint(Args a)
        {
            string path = a.Positional[0];
            if (!path.EndsWith(".vfxproj", StringComparison.OrdinalIgnoreCase))
                throw new UsageException("lint bir proje dosyası (.vfxproj) ister, verilen: " + path + ".", "örnek: vfxcli lint proje.vfxproj --fast");
            bool fast = a.Flags.Contains("fast");
            ConsoleCancelEventHandler h;
            using (CancellationTokenSource cts = LinkCtrlC(out h))
            {
                try
                {
                    AnalysisInput input = OpenAnalysisInput(a, false, true, cts.Token);   // yalnız önbellekteki analizler (ffmpeg çalıştırmaz)
                    if (input == null) return 1;
                    JObject report = AnalysisReports.LintReport(input.Doc, OpenEffects(a), fast, input.Media, fast ? null : new StderrProgress("lint"), cts.Token);
                    int errors = (int)report["errorCount"];
                    if (a.Flags.Contains("json")) Console.Out.WriteLine(report.ToString(Formatting.Indented));
                    else
                    {
                        Console.Out.WriteLine("Lint" + (fast ? " (--fast: render'sız)" : "") + ": " + errors + " hata, " + report["warningCount"] + " uyarı, " + report["infoCount"] + " bilgi");
                        foreach (JObject f in (JArray)report["findings"])
                            Console.Out.WriteLine("  [" + ((string)f["severity"]).ToUpperInvariant() + "] " + (f["atMs"] != null ? f["atMs"] + " ms  " : "") + f["kind"] + ": " + f["message"]);
                    }
                    return errors > 0 ? 1 : 0;
                }
                catch (OperationCanceledException) { return Cancelled(); }
                finally { Console.CancelKeyPress -= h; }
            }
        }

        // ---------------------------------------------------------------- moments

        private static int CmdMoments(Args a)
        {
            string path = a.Positional[0];
            if (!path.EndsWith(".vfxproj", StringComparison.OrdinalIgnoreCase))
                throw new UsageException("moments bir proje dosyası (.vfxproj) ister, verilen: " + path + ".", "örnek: vfxcli moments proje.vfxproj --count 6 --sheet anlar.png");
            int count = a.Has("count") ? ParseRange(a.Options["count"], "--count", 1, RenderService.ContactSheetMaxFrames, "6") : 6;
            int cols = a.Has("cols") ? ParseRange(a.Options["cols"], "--cols", 1, 12, "3") : RenderService.ContactSheetDefaultCols;
            int height = a.Has("height") ? ParseInt(a.Options["height"], "--height", "360") : RenderService.ContactSheetDefaultHeight;
            ConsoleCancelEventHandler h;
            using (CancellationTokenSource cts = LinkCtrlC(out h))
            {
                try
                {
                    AnalysisInput input = OpenAnalysisInput(a, false, false, cts.Token);
                    if (input == null) return 1;
                    List<long> times;
                    JObject report = AnalysisReports.MomentsReport(input.Doc, input.Media, count, out times);
                    if (a.Has("sheet") && times.Count > 0)
                    {
                        string png = a.Options["sheet"];
                        ContactSheetResult r = RenderService.RenderContactSheet(input.Doc, OpenEffects(a), times, png, cols, height);
                        foreach (EngineError w in r.PrepareErrors) Console.Error.WriteLine("UYARI: " + w);
                        if (!r.Ok)
                        {
                            report["ok"] = false;
                            report["errors"] = ErrorsJson(r.Errors);
                            Console.Out.WriteLine(report.ToString(Formatting.Indented));
                            WriteErrorJsonToStderr(r.Errors);
                            return 1;
                        }
                        report["sheet"] = Path.GetFullPath(png);
                        report["sheetWidth"] = r.Width;
                        report["sheetHeight"] = r.Height;
                    }
                    else if (a.Has("sheet")) report["warnings"] = new JArray("Gösterilecek an bulunamadı; contact sheet yazılmadı.");
                    Console.Out.WriteLine(report.ToString(Formatting.Indented));
                    return 0;
                }
                catch (OperationCanceledException) { return Cancelled(); }
                finally { Console.CancelKeyPress -= h; }
            }
        }
    }
}
