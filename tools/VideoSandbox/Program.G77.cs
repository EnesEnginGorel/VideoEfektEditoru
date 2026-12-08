using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MyProject.Video.Analysis;
using SharedTools;

namespace VideoSandbox
{
    /// <summary>
    /// G77: müzik yapısı (intro / build / drop / break / outro) puanı. SynthMusic'in 10 senaryosunda doğru bölüm listesi ve drop anları bilinir;
    /// MusicStructureAnalyzer'ın bulduğu sınırlar bu listeyle (±1 ölçü, bire bir) eşlenir. Tablo: isabet / kaçan / uydurma.
    /// WAV'lar %TEMP%\G77_music'te kalır.
    /// </summary>
    internal static partial class Program
    {
        private sealed class G77Case
        {
            public SynthTrack Track;
            public string Wav;
            public AudioAnalysisResult Result;
            public List<long> TruthBounds, FoundBounds;
            public int Hit;
            public long BarMs, BeatMs;
            public int DropsFound, DropsHit, DropsInvented, StrongDrops;
            public double MaxDropStrength;
        }

        private static string G77N(double v, string f) { return v.ToString(f, CultureInfo.InvariantCulture); }

        private static string G77Kinds(IEnumerable<MusicSection> s) { return string.Join(">", s.Select(v => v.Kind)); }

        private static string G77Digest(MusicStructure st)
        {
            return string.Join(";", st.Sections.Select(s => s.StartMs + "-" + s.EndMs + ":" + s.Kind + ":" + G77N(s.Energy, "0.000")))
                + "|" + string.Join(";", st.Drops.Select(d => d.AtMs + ":" + G77N(d.Strength, "0.000")));
        }

        private static G77Case G77Run(string dir, string name)
        {
            var c = new G77Case { Track = SynthMusic.Create(name), Wav = Path.Combine(dir, name + ".wav") };
            SynthMusic.WriteWav(c.Wav, c.Track.Samples);
            c.Result = AudioAnalyzer.Analyze(c.Wav);
            c.BeatMs = (long)Math.Round(60000.0 / c.Track.Bpm);
            c.BarMs = c.BeatMs * 4;
            c.TruthBounds = c.Track.Parts.Skip(1).Select(p => p.StartMs).ToList();
            c.FoundBounds = c.Result.Structure.Sections.Skip(1).Select(s => s.StartMs).ToList();
            c.Hit = ScoreBeats(c.TruthBounds, c.FoundBounds, c.BarMs).Hit;   // G73'ün bire bir eşlemesi; tolerans = 1 ölçü

            BeatScore ds = ScoreBeats(c.Track.DropsMs, c.Result.Structure.Drops.Select(d => d.AtMs).ToList(), c.BeatMs);
            c.DropsFound = c.Result.Structure.Drops.Count;
            c.DropsHit = ds.Hit;
            c.DropsInvented = ds.Invented;
            c.StrongDrops = c.Result.Structure.Drops.Count(d => d.Strength >= 0.5);
            c.MaxDropStrength = c.Result.Structure.Drops.Count == 0 ? 0 : c.Result.Structure.Drops.Max(d => d.Strength);
            return c;
        }

        private static void StepG77()
        {
            string dir = Path.Combine(Path.GetTempPath(), "G77_music");
            Directory.CreateDirectory(dir);
            Console.WriteLine("    sentetik parçalar: " + dir + "  (analizör sürümü " + AudioAnalyzer.Version + ")");
            var cases = new Dictionary<string, G77Case>();
            foreach (string name in SynthMusic.StructureScenarioNames) cases[name] = G77Run(dir, name);

            Console.WriteLine("    senaryo              sınır(doğru) bulunan isabet kaçan uydurma  drop(doğru) bulunan isabet uydurma en güçlü");
            foreach (G77Case c in cases.Values)
                Console.WriteLine("    " + c.Track.Name.PadRight(20) + " " + c.TruthBounds.Count.ToString().PadLeft(11) + " " + c.FoundBounds.Count.ToString().PadLeft(7)
                    + " " + c.Hit.ToString().PadLeft(6) + " " + (c.TruthBounds.Count - c.Hit).ToString().PadLeft(5) + " " + (c.FoundBounds.Count - c.Hit).ToString().PadLeft(7)
                    + "  " + c.Track.DropsMs.Count.ToString().PadLeft(10) + " " + c.DropsFound.ToString().PadLeft(7) + " " + c.DropsHit.ToString().PadLeft(6)
                    + " " + c.DropsInvented.ToString().PadLeft(7) + " " + G77N(c.MaxDropStrength, "0.00").PadLeft(7));
            foreach (G77Case c in cases.Values)
                Console.WriteLine("  BİLGİ  G77 " + c.Track.Name + ": doğru " + string.Join(">", c.Track.Parts.Select(p => p.Kind)) + " [" + string.Join(",", c.TruthBounds) + "]"
                    + "  bulunan " + G77Kinds(c.Result.Structure.Sections) + " [" + string.Join(",", c.FoundBounds) + "]"
                    + " drop [" + string.Join(",", c.Result.Structure.Drops.Select(d => d.AtMs + "@" + G77N(d.Strength, "0.00"))) + "]"
                    + " enerji [" + string.Join(",", c.Result.Structure.Sections.Select(s => G77N(s.Energy, "0.00"))) + "]");

            Console.WriteLine("  -- G77 hedefler (sınır ±1 ölçü, drop ±1 vuruş, bire bir)");
            foreach (string name in new[] { "drop_150", "yapi_128", "yapi_120" })
            {
                G77Case c = cases[name];
                Check("G77 " + name + ": bütün bölüm sınırları bulundu (" + c.Hit + "/" + c.TruthBounds.Count + ")", c.Hit == c.TruthBounds.Count);
                Check("G77 " + name + ": uydurma sınır yok (" + (c.FoundBounds.Count - c.Hit) + ")", c.FoundBounds.Count == c.Hit);
                Check("G77 " + name + ": her drop anı ±1 vuruşta bulundu (" + c.DropsHit + "/" + c.Track.DropsMs.Count + ") ve uydurma drop yok (" + c.DropsInvented + ")",
                    c.DropsHit == c.Track.DropsMs.Count && c.DropsInvented == 0);
                Check("G77 " + name + ": bölüm adları doğru (" + G77Kinds(c.Result.Structure.Sections) + ")",
                    G77Kinds(c.Result.Structure.Sections) == string.Join(">", c.Track.Parts.Select(p => p.Kind)));
            }
            foreach (string name in new[] { "net_124", "tempo_degisimi", "swing_96", "bas_baskin_140", "hiphop_vokal_90", "piyano_davulsuz_72", "gurultulu_120" })
            {
                G77Case c = cases[name];
                Check("G77 " + name + ": düz parçada uydurma bölüm sınırı yok (" + (c.FoundBounds.Count - c.Hit) + ")", c.FoundBounds.Count == 0);
                Check("G77 " + name + ": uydurma drop yok ya da güçsüz (en güçlü " + G77N(c.MaxDropStrength, "0.00") + " < 0,5)", c.StrongDrops == 0);
            }

            Console.WriteLine("  -- G77 biçim ve belirlenimlilik");
            Check("G77 bölümler boşluksuz ve sıralı: 0'da başlar, süre sonunda biter, en az 2 ölçü",
                cases.Values.All(c =>
                {
                    List<MusicSection> s = c.Result.Structure.Sections;
                    if (s.Count == 0 || s[0].StartMs != 0 || s[s.Count - 1].EndMs != c.Result.DurationMs) return false;
                    for (int i = 0; i < s.Count; i++)
                    {
                        if (s[i].EndMs <= s[i].StartMs || (i > 0 && s[i].StartMs != s[i - 1].EndMs)) return false;
                        if (!MusicStructure.Kinds.Contains(s[i].Kind) || s[i].Energy < 0 || s[i].Energy > 1) return false;
                    }
                    return true;
                }));
            var different = new List<string>();
            foreach (G77Case c in cases.Values)
                if (G77Digest(AudioAnalyzer.Analyze(c.Wav).Structure) != G77Digest(c.Result.Structure)) different.Add(c.Track.Name);
            Check("G77 aynı WAV iki kez analiz edilince bölümler/drop'lar aynı (10 senaryo)", different.Count == 0, string.Join(", ", different));
            G77Case y = cases["yapi_128"];
            Check("G77 yapi_128 örnekleri belirlenimli (aynı tohum aynı hash)", SampleHash(SynthMusic.Create("yapi_128").Samples) == SampleHash(y.Track.Samples));
            Check("G77 yapi_128 drop gücü: ilk drop (yükselişten sonra) ve ikinci drop (kırılmadan sonra) ≥ 0,5 ("
                + string.Join(", ", y.Result.Structure.Drops.Select(d => G77N(d.Strength, "0.00"))) + ")", y.Result.Structure.Drops.Count == 2 && y.Result.Structure.Drops.All(d => d.Strength >= 0.5));

            Console.WriteLine("  -- G77 bilerek-boz");
            LevelEnvelope flat = new LevelEnvelope { Full = Enumerable.Repeat((byte)120, 6000).ToArray(), Bass = Enumerable.Repeat((byte)100, 6000).ToArray(),
                Mid = Enumerable.Repeat((byte)90, 6000).ToArray(), High = Enumerable.Repeat((byte)80, 6000).ToArray() };
            MusicStructure fs = MusicStructureAnalyzer.Analyze(flat, new List<BeatInfo>(), new List<OnsetInfo>(), 120, 60000);
            Check("bilerek-boz: tamamen düz zarf → tek bölüm, drop yok (" + G77Kinds(fs.Sections) + ")", fs.Sections.Count == 1 && fs.Drops.Count == 0);
            MusicStructure shortS = MusicStructureAnalyzer.Analyze(flat, null, null, 0, 2000);
            Check("bilerek-boz: 2 sn'lik ses → boş yapı, istisna yok", shortS.Sections.Count == 0 && shortS.Drops.Count == 0);
            Check("bilerek-boz: zarfsız (null) girdi → boş yapı", MusicStructureAnalyzer.Analyze(null, null, null, 0, 60000).Sections.Count == 0);
            // Yarıdan sonra sessizleşen zarf: tek basamak sınır üretir ama drop değildir (düşüş)
            var half = new LevelEnvelope { Full = new byte[6000], Bass = new byte[6000], Mid = new byte[6000], High = new byte[6000] };
            for (int i = 0; i < 3000; i++) { half.Full[i] = 200; half.Bass[i] = 200; half.Mid[i] = 150; half.High[i] = 150; }
            MusicStructure down = MusicStructureAnalyzer.Analyze(half, new List<BeatInfo>(), new List<OnsetInfo>(), 120, 60000);
            Check("bilerek-boz: yüksek→sessiz basamak: sınır var, drop yok, ikinci bölüm break/outro (" + G77Kinds(down.Sections) + ")",
                down.Sections.Count == 2 && down.Drops.Count == 0 && (down.Sections[1].Kind == "outro" || down.Sections[1].Kind == "break"));
            var up = new LevelEnvelope { Full = new byte[6000], Bass = new byte[6000], Mid = new byte[6000], High = new byte[6000] };
            for (int i = 3000; i < 6000; i++) { up.Full[i] = 200; up.Bass[i] = 200; up.Mid[i] = 150; up.High[i] = 150; }
            MusicStructure upS = MusicStructureAnalyzer.Analyze(up, new List<BeatInfo>(), new List<OnsetInfo>(), 120, 60000);
            Check("bilerek-boz: sessiz→yüksek basamak: tam 1 drop ~30 sn'de (" + string.Join(",", upS.Drops.Select(d => d.AtMs)) + ")",
                upS.Drops.Count == 1 && Math.Abs(upS.Drops[0].AtMs - 30000) <= 2000);
        }
    }
}
