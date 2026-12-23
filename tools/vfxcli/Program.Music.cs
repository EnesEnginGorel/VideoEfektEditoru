using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Audio.Music;
using MyProject.Engine.Audio.Sfx;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VfxCli
{
    // T5-1: kodla müzik alt komutu. "music list" kataloğu yazar; "music render" bir parçayı WAV'a yazar (yanına kesin analiz de).
    // İş mantığı MyProject.Engine\Audio\Music'te.
    internal static partial class Program
    {
        private const string MusicUsage = "vfxcli music list  |  vfxcli music render <phonk|trap> --out x.wav [--seed N] [--bpm N] [--key Am] [--durationMs N] [--energy 0..1]";

        private static int CmdMusic(string[] rest)
        {
            if (rest.Length == 0) throw new UsageException("'music' için alt komut gerekir: list ya da render.", "örnek: " + MusicUsage);
            string sub = rest[0];
            if (sub == "list")
            {
                if (rest.Length > 1) throw new UsageException("'music list' argüman almaz.", "örnek: vfxcli music list");
                Console.Out.WriteLine(CommandRegistry.ListMusicJson());
                return 0;
            }
            if (sub != "render")
                throw new UsageException("Bilinmeyen music alt komutu: '" + sub + "'.", Closest(sub, new[] { "list", "render" }) != null ? "bunu mu demek istediniz: '" + Closest(sub, new[] { "list", "render" }) + "'?" : "geçerli: list, render");

            string[] options = { "out", "seed", "bpm", "key", "durationMs", "energy" };
            string style = null, outPath = null;
            int seed = 1;
            var prms = new Dictionary<string, double>(StringComparer.Ordinal);
            for (int i = 1; i < rest.Length; i++)
            {
                string t = rest[i];
                if (t.StartsWith("--", StringComparison.Ordinal))
                {
                    string name = t.Substring(2);
                    if (!options.Contains(name))
                    {
                        string near = Closest(name, options);
                        throw new UsageException("Bilinmeyen seçenek: " + t + ".", near != null ? "bunu mu demek istediniz: '--" + near + "'?" : "geçerli: --" + string.Join(", --", options));
                    }
                    if (i + 1 >= rest.Length) throw new UsageException(t + " bir değer bekliyor.", "örnek: " + MusicUsage);
                    string v = rest[++i];
                    if (name == "out") outPath = v;
                    else if (name == "seed")
                    {
                        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed) || seed < 1)
                            throw new UsageException("--seed pozitif tamsayı olmalı, verilen '" + v + "'.", "örnek: --seed 7");
                    }
                    else if (name == "key")
                    {
                        int? key = MusicCatalog.ParseKey(v);
                        if (key == null) throw new UsageException("Ton anlaşılamadı: '" + v + "' (yalnız minör).", "örnek: --key Am, --key F#");
                        prms["key"] = key.Value;
                    }
                    else
                    {
                        double num;
                        if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out num))
                            throw new UsageException(t + " sayı olmalı, verilen '" + v + "'.", "örnek: --bpm 150, --energy 0.8 (ondalık için nokta)");
                        prms[name] = num;
                    }
                }
                else if (style == null) style = t;
                else throw new UsageException("Fazla argüman: '" + t + "'.", "örnek: " + MusicUsage);
            }
            if (style == null) throw new UsageException("Müzik tarzı verilmedi.", "tarzlar: " + string.Join(", ", MusicCatalog.Codes));
            if (outPath == null) throw new UsageException("Gerekli seçenek eksik: --out.", "örnek: " + MusicUsage);

            EngineError bad = MusicCatalog.Validate(style, prms, null);
            if (bad != null)
            {
                WriteErrors(new List<EngineError> { bad });
                return 1;
            }
            MusicTrack track = MusicSynth.Render(style, prms, seed);
            string full = Path.GetFullPath(outPath);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            SfxFiles.WriteWav(full, track.Samples);
            MediaAnalysis analysis = MusicAnalysis.Build(track.Score, track.Samples);
            AnalysisCache.SaveFor(full, analysis);

            MusicScore score = track.Score;
            var sections = new JArray();
            foreach (var s in analysis.Structure.Sections) sections.Add(new JObject { ["kind"] = s.Kind, ["startMs"] = s.StartMs, ["endMs"] = s.EndMs });
            var o = new JObject
            {
                ["ok"] = true, ["style"] = style, ["seed"] = seed, ["bpm"] = score.Bpm, ["key"] = MusicCatalog.KeyName(score.Key),
                ["path"] = full, ["analysisPath"] = MediaAnalysis.SidecarPath(full), ["durationMs"] = score.DurationMs,
                ["beats"] = analysis.Beats.Count, ["dropsMs"] = new JArray(analysis.Structure.Drops.Select(d => d.AtMs)), ["sections"] = sections,
                ["integratedLufs"] = track.IntegratedLufs, ["truePeakDbtp"] = track.TruePeakDbtp
            };
            Console.Out.WriteLine(o.ToString(Formatting.Indented));
            return 0;
        }
    }
}
