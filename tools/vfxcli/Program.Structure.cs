using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VfxCli
{
    // G77: müzik yapısı alt komutu (structure). İş mantığı MyProject.Engine\Analysis\StructureReports.cs'te (MCP ile ortak).
    internal static partial class Program
    {
        private static int CmdStructure(Args a)
        {
            bool addMarkers = a.Flags.Contains("add-markers");
            bool isProject = a.Positional[0].EndsWith(".vfxproj", StringComparison.OrdinalIgnoreCase);
            if (addMarkers && !isProject)
                throw new UsageException("--add-markers bir proje dosyası (.vfxproj) ister, verilen: " + a.Positional[0] + ".", "örnek: vfxcli structure proje.vfxproj --add-markers");
            string media = a.Has("media") ? a.Options["media"] : null;

            ConsoleCancelEventHandler h;
            using (CancellationTokenSource cts = LinkCtrlC(out h))
            {
                try
                {
                    AnalysisInput input = OpenAnalysisInput(a, false, false, cts.Token);
                    if (input == null) return 1;
                    StructureQuery q = StructureReports.Query(input, media);
                    if (q.Error != null) { WriteErrors(new List<EngineError> { q.Error }); WriteErrorJsonToStderr(new[] { q.Error }); return 1; }
                    JObject report = StructureReports.Report(input, q);

                    if (!addMarkers)
                    {
                        if (a.Flags.Contains("json")) { Console.Out.WriteLine(report.ToString(Formatting.Indented)); return 0; }
                        Console.Out.WriteLine("Müzik yapısı (" + (input.IsProject ? "proje" : "kaynak") + " zamanı): " + q.Sections.Count + " bölüm, " + q.Drops.Count + " drop, "
                            + q.Source.Analysis.Bpm.ToString("0.0", CultureInfo.InvariantCulture) + " BPM");
                        foreach (MyProject.Video.Analysis.MusicSection s in q.Sections)
                            Console.Out.WriteLine("  " + s.StartMs.ToString(CultureInfo.InvariantCulture).PadLeft(7) + "–" + s.EndMs.ToString(CultureInfo.InvariantCulture).PadLeft(7) + " ms  "
                                + s.Kind.PadRight(6) + "  enerji " + s.Energy.ToString("0.00", CultureInfo.InvariantCulture));
                        foreach (MyProject.Video.Analysis.MusicDrop d in q.Drops)
                            Console.Out.WriteLine("  DROP " + d.AtMs.ToString(CultureInfo.InvariantCulture) + " ms  güç " + d.Strength.ToString("0.00", CultureInfo.InvariantCulture));
                        return 0;
                    }

                    EditorSession session;
                    JArray batch;
                    CommandResult result = StructureReports.PlaceMarkers(input, q, OpenEffects(a), out session, out batch);
                    if (!result.Ok)
                    {
                        JObject fail = JObject.Parse(result.ToJson());
                        Console.Out.WriteLine(fail.ToString(Formatting.Indented));
                        WriteErrorJsonToStderr(result.Errors);
                        return 1;
                    }
                    if (batch.Count > 0) ProjectFile.Save(a.Positional[0], session.Document);   // atomik kayıt
                    JObject o = JObject.Parse(result.ToJson());
                    o["sections"] = report["sections"];
                    o["drops"] = report["drops"];
                    o["source"] = report["source"];
                    o["commands"] = batch;
                    Console.Out.WriteLine(o.ToString(Formatting.Indented));
                    return 0;
                }
                catch (OperationCanceledException) { return Cancelled(); }
                finally { Console.CancelKeyPress -= h; }
            }
        }
    }
}
