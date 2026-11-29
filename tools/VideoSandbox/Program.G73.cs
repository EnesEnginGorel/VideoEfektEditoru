using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using MyProject.Video.Analysis;
using SharedTools;

namespace VideoSandbox
{
    /// <summary>
    /// G73: vuruş bulmanın PUANI. SynthMusic ile kodla üretilen 8 parçanın gerçek vuruş anları bilinir; AudioAnalyzer'ın bulduğu vuruşlar bu doğru
    /// cevapla (±20 ms, bire bir) eşlenir. F ölçüsü = isabet ile kapsamayı tek sayıda birleştirir: 1,00 = her vuruş bulundu ve hiç uydurma yok.
    /// WAV'lar %TEMP%\G73_music'te kalır (dinlenebilir).
    /// </summary>
    internal static partial class Program
    {
        private const long G73ToleranceMs = 20;

        /// <summary>Doğru liste ile bulunan listenin eşlemesi. Pair[i] = i'nci doğru vuruşa eşlenen bulunan vuruşun sırası (yoksa -1).</summary>
        private sealed class BeatScore
        {
            public int Truth, Found, Hit;
            public int[] Pair;
            public int Missed { get { return Truth - Hit; } }
            public int Invented { get { return Found - Hit; } }
            public double F { get { return Truth + Found == 0 ? 0 : 2.0 * Hit / (Truth + Found); } }
        }

        /// <summary>
        /// Bire bir eşleme: iki liste de zamana sıralı; her doğru vuruş, tolerans içindeki henüz kullanılmamış en erken bulunan vuruşu alır
        /// (eşit genişlikte pencereler için bu açgözlü yöntem en çok sayıda eşleşmeyi verir). Bir bulunan vuruş iki doğruya sayılmaz.
        /// </summary>
        private static BeatScore ScoreBeats(IList<long> truth, IList<long> found, long toleranceMs)
        {
            var s = new BeatScore { Truth = truth.Count, Found = found.Count, Pair = new int[truth.Count] };
            int j = 0;
            for (int i = 0; i < truth.Count; i++)
            {
                s.Pair[i] = -1;
                while (j < found.Count && found[j] < truth[i] - toleranceMs) j++;
                if (j < found.Count && found[j] <= truth[i] + toleranceMs) { s.Pair[i] = j; s.Hit++; j++; }
            }
            return s;
        }

        private sealed class G73Case
        {
            public SynthTrack Track;
            public string Wav;
            public AudioAnalysisResult Result;
            public BeatScore Score;
            public List<long> Truth, Found;
            public long AnalyzeMs;
            public string Octave = "yok";
            public double BpmError;
            public int InSilence, InRiser;

            /// <summary>Yalnız [startMs, endMs) penceresindeki vuruşların puanı (bölüm sınırındaki vuruş toleransla birlikte o bölüme sayılır).</summary>
            public BeatScore Window(long startMs, long endMs)
            {
                Func<long, bool> inside = t => t >= startMs - G73ToleranceMs && t < endMs - G73ToleranceMs;
                return ScoreBeats(Truth.Where(inside).ToList(), Found.Where(inside).ToList(), G73ToleranceMs);
            }

            public BeatScore Section(string name)
            {
                SynthSection s = Track.Sections.First(v => v.Name == name);
                return Window(s.StartMs, s.EndMs);
            }
        }

        private static string G73N(double v, string format) { return v.ToString(format, CultureInfo.InvariantCulture); }

        /// <summary>FNV-1a: örnek dizisinin parmak izi (tek bit değişse bile başka sayı çıkar).</summary>
        private static ulong SampleHash(float[] x)
        {
            var bytes = new byte[x.Length * 4];
            Buffer.BlockCopy(x, 0, bytes, 0, bytes.Length);
            ulong h = 14695981039346656037UL;
            unchecked { foreach (byte b in bytes) { h ^= b; h *= 1099511628211UL; } }
            return h;
        }

        private static G73Case G73Run(string dir, string name)
        {
            var c = new G73Case { Track = SynthMusic.Create(name), Wav = Path.Combine(dir, name + ".wav") };
            SynthMusic.WriteWav(c.Wav, c.Track.Samples);
            var sw = Stopwatch.StartNew();
            c.Result = AudioAnalyzer.Analyze(c.Wav);
            c.AnalyzeMs = sw.ElapsedMilliseconds;
            c.Truth = c.Track.Beats.Select(b => b.AtMs).ToList();
            c.Found = c.Result.Beats.Select(b => b.AtMs).ToList();
            c.Score = ScoreBeats(c.Truth, c.Found, G73ToleranceMs);

            // BPM hatası: parçadaki tempolardan en yakınına göre; oktav hatası = bulunan tempo gerçeğin yarısı ya da iki katı (±%4)
            double bpm = c.Result.Bpm;
            List<double> expected = c.Track.Sections.Where(s => s.Bpm > 0).Select(s => s.Bpm).ToList();
            c.BpmError = expected.Min(e => Math.Abs(bpm - e));
            if (expected.Any(e => Math.Abs(bpm / e - 1) <= 0.04)) c.Octave = "yok";
            else if (expected.Any(e => Math.Abs(bpm / e - 2) <= 0.08)) c.Octave = "iki kat";
            else if (expected.Any(e => Math.Abs(bpm / e - 0.5) <= 0.02)) c.Octave = "yarı";

            // Vuruş beklenmeyen bölümlerdeki bulunan vuruşlar (doğruya eşleşenler hariç: drop'un ilk vuruşu sınırda olabilir)
            var matched = new HashSet<int>(c.Score.Pair.Where(p => p >= 0));
            for (int i = 0; i < c.Found.Count; i++)
            {
                if (matched.Contains(i)) continue;
                SynthSection s = c.Track.Sections.FirstOrDefault(v => c.Found[i] >= v.StartMs && c.Found[i] < v.EndMs);
                if (s == null || s.Bpm > 0) continue;
                if (s.Name == "riser") c.InRiser++; else c.InSilence++;
            }
            return c;
        }

        private static void StepG73()
        {
            string dir = Path.Combine(Path.GetTempPath(), "G73_music");
            Directory.CreateDirectory(dir);
            Console.WriteLine("    sentetik parçalar: " + dir + "  (analizör sürümü " + AudioAnalyzer.Version + ")");

            var cases = new Dictionary<string, G73Case>();
            foreach (string name in SynthMusic.ScenarioNames) cases[name] = G73Run(dir, name);

            G73Table(cases.Values.ToList());
            G73Targets(cases);
            G73Determinism(cases);
            G73Sabotage(cases["net_124"]);
            G73Speed(dir);
        }

        private static void G73Table(List<G73Case> cases)
        {
            Console.WriteLine("    senaryo              bpm(beklenen) bpm(bulunan) hata  oktav    güven  doğru bulunan isabet kaçan uydurma    F  sessizde riser'da downbeat uyarı");
            foreach (G73Case c in cases)
            {
                string expected = string.Join("/", c.Track.Sections.Where(s => s.Bpm > 0).Select(s => G73N(s.Bpm, "0")));
                int dbTruth = 0, dbOk = 0;
                for (int i = 0; i < c.Truth.Count; i++)
                {
                    if (!c.Track.Beats[i].Downbeat || c.Score.Pair[i] < 0) continue;
                    dbTruth++;
                    if (c.Result.Beats[c.Score.Pair[i]].Downbeat) dbOk++;
                }
                bool hasQuiet = c.Track.Sections.Any(s => s.Bpm <= 0);
                Console.WriteLine("    " + c.Track.Name.PadRight(20) + " " + expected.PadLeft(13) + " " + G73N(c.Result.Bpm, "0.0").PadLeft(12) + " " + G73N(c.BpmError, "0.0").PadLeft(5)
                    + "  " + c.Octave.PadRight(7) + " " + G73N(c.Result.Confidence, "0.00").PadLeft(5) + " " + c.Score.Truth.ToString().PadLeft(6) + " " + c.Score.Found.ToString().PadLeft(7)
                    + " " + c.Score.Hit.ToString().PadLeft(6) + " " + c.Score.Missed.ToString().PadLeft(5) + " " + c.Score.Invented.ToString().PadLeft(7) + " " + G73N(c.Score.F, "0.00").PadLeft(5)
                    + " " + (hasQuiet ? c.InSilence.ToString() : "-").PadLeft(8) + " " + (hasQuiet ? c.InRiser.ToString() : "-").PadLeft(8)
                    + " " + (dbTruth == 0 ? "-" : "%" + G73N(100.0 * dbOk / dbTruth, "0")).PadLeft(8) + " " + (c.Result.Warnings.Count > 0 ? "var" : "yok"));
            }
            foreach (G73Case c in cases)
            {
                List<SynthSection> parts = c.Track.Sections.Where(s => s.Bpm > 0).ToList();
                if (c.Track.Sections.Count < 2) continue;
                Console.WriteLine("  BİLGİ  G73 " + c.Track.Name + " bölümler: " + string.Join("; ", parts.Select(s =>
                {
                    BeatScore w = c.Window(s.StartMs, s.EndMs);
                    return s.Name + " F " + G73N(w.F, "0.00") + " (isabet " + w.Hit + "/" + w.Truth + ", uydurma " + w.Invented + ")";
                })));
            }
            // Sapma: eşleşen vuruşlar gerçeğin kaç ms önünde/gerisinde
            Console.WriteLine("  BİLGİ  G73 eşleşen vuruşların ortalama mutlak sapması (ms): " + string.Join(", ", cases.Select(c =>
            {
                var d = new List<double>();
                for (int i = 0; i < c.Truth.Count; i++) if (c.Score.Pair[i] >= 0) d.Add(Math.Abs(c.Found[c.Score.Pair[i]] - c.Truth[i]));
                return c.Track.Name + " " + (d.Count == 0 ? "-" : G73N(d.Average(), "0.0"));
            })));
        }

        private static void G73Targets(Dictionary<string, G73Case> cases)
        {
            Console.WriteLine("  -- G73 hedefler (±" + G73ToleranceMs + " ms, bire bir)");
            Func<G73Case, string> f = c => "F " + G73N(c.Score.F, "0.00");

            G73Case net = cases["net_124"];
            Check("G73 net_124: F ≥ 0,95 (" + f(net) + ")", net.Score.F >= 0.95);
            Check("G73 net_124: BPM 124 ±1 (" + G73N(net.Result.Bpm, "0.0") + ")", Math.Abs(net.Result.Bpm - 124) <= 1.0);

            G73Case noisy = cases["gurultulu_120"];
            Check("G73 gurultulu_120: F ≥ 0,90 (" + f(noisy) + ")", noisy.Score.F >= 0.90);

            G73Case swing = cases["swing_96"];
            Check("G73 swing_96: F ≥ 0,90 (" + f(swing) + ")", swing.Score.F >= 0.90);
            Check("G73 swing_96: oktav hatası yok (" + G73N(swing.Result.Bpm, "0.0") + " BPM, " + swing.Octave + ")", swing.Octave == "yok" && swing.BpmError <= 1.0);

            G73Case bass = cases["bas_baskin_140"];
            Check("G73 bas_baskin_140: F ≥ 0,85 (" + f(bass) + ", " + G73N(bass.Result.Bpm, "0.0") + " BPM)", bass.Score.F >= 0.85);

            G73Case hip = cases["hiphop_vokal_90"];
            Check("G73 hiphop_vokal_90: F ≥ 0,85 (" + f(hip) + ", " + G73N(hip.Result.Bpm, "0.0") + " BPM)", hip.Score.F >= 0.85);

            G73Case drop = cases["drop_150"];
            Check("G73 drop_150: sessiz girişte ≤ 1 uydurma vuruş (" + drop.InSilence + ")", drop.InSilence <= 1);
            BeatScore after = drop.Section("drop");
            Check("G73 drop_150: drop sonrası F ≥ 0,90 (" + G73N(after.F, "0.00") + ")", after.F >= 0.90);

            G73Case piano = cases["piyano_davulsuz_72"];
            bool honest = piano.Result.Confidence < AudioAnalyzer.LowConfidence && piano.Result.Warnings.Count > 0;
            Check("G73 piyano_davulsuz_72: düşük güven + uyarı YA DA F ≥ 0,70 (güven " + G73N(piano.Result.Confidence, "0.00") + ", uyarı " + piano.Result.Warnings.Count + ", " + f(piano) + ")",
                honest || piano.Score.F >= 0.70);

            G73Case tempo = cases["tempo_degisimi"];
            foreach (SynthSection s in tempo.Track.Sections)
            {
                BeatScore w = tempo.Window(s.StartMs, s.EndMs);
                Check("G73 tempo_degisimi " + s.Name + " yarısı: F ≥ 0,80 (" + G73N(w.F, "0.00") + ")", w.F >= 0.80);
            }
            Check("G73 tempo_degisimi: tempo değişimi uyarıda söylenir (iki tempo da yazılı)",
                tempo.Result.Warnings.Any(v => v.StartsWith("Tempo parça içinde değişiyor", StringComparison.Ordinal) && v.Contains("100.0 BPM") && v.Contains("128.0 BPM")),
                string.Join(" | ", tempo.Result.Warnings));
            List<string> falseSplit = cases.Values.Where(c => c.Track.Name != "tempo_degisimi"
                && c.Result.Warnings.Any(v => v.StartsWith("Tempo parça içinde değişiyor", StringComparison.Ordinal))).Select(c => c.Track.Name).ToList();
            Check("bilerek-boz: sabit tempolu 7 parçanın hiçbiri 'tempo değişiyor' diye bölünmez", falseSplit.Count == 0, string.Join(", ", falseSplit));
        }

        private static void G73Determinism(Dictionary<string, G73Case> cases)
        {
            Console.WriteLine("  -- G73 belirlenimlilik");
            var differentSamples = new List<string>();
            var differentResults = new List<string>();
            foreach (G73Case c in cases.Values)
            {
                if (SampleHash(SynthMusic.Create(c.Track.Name).Samples) != SampleHash(c.Track.Samples)) differentSamples.Add(c.Track.Name);
                if (Digest(AudioAnalyzer.Analyze(c.Wav)) != Digest(c.Result)) differentResults.Add(c.Track.Name);
            }
            Check("G73 aynı senaryo + tohum iki kez üretilince örnek dizisi aynı (8 senaryo, hash)", differentSamples.Count == 0, string.Join(", ", differentSamples));
            Check("G73 aynı WAV iki kez analiz edilince vuruş/onset/bpm/güven aynı (8 senaryo)", differentResults.Count == 0, string.Join(", ", differentResults));
            Check("bilerek-boz: başka tohum başka örnek dizisi üretir",
                SampleHash(SynthMusic.Create("net_124", SynthMusic.DefaultSeed + 1).Samples) != SampleHash(cases["net_124"].Track.Samples));
            Check("G73 her senaryo 30–60 sn, örnekler -1..1 içinde, doğru liste zamana sıralı",
                cases.Values.All(c => c.Track.Samples.Length >= 30 * SynthMusic.SampleRate && c.Track.Samples.Length <= 60 * SynthMusic.SampleRate
                    && c.Track.Samples.All(v => v >= -1f && v <= 1f) && c.Truth.Zip(c.Truth.Skip(1), (a, b) => b > a).All(v => v)));
            double quiet = SynthMusic.Create("drop_150").Samples.Take(8 * SynthMusic.SampleRate).Max(v => Math.Abs(v));
            Check("G73 drop_150 sessiz giriş gerçekten kısık: tepe ≤ -34 dBFS (" + G73N(20 * Math.Log10(quiet), "0.0") + " dBFS)", quiet > 0 && 20 * Math.Log10(quiet) <= -34);
            Check("bilerek-boz: bilinmeyen senaryo adı ArgumentException", Throws<ArgumentException>(() => SynthMusic.Create("yok_999")));
        }

        /// <summary>Puanlayıcının kendisi sınanır: bozuk girdiye kötü puan vermiyorsa yukarıdaki yeşil satırların anlamı olmaz.</summary>
        private static void G73Sabotage(G73Case net)
        {
            Console.WriteLine("  -- G73 puanlayıcı bilerek-boz");
            BeatScore shifted = ScoreBeats(net.Truth.Select(t => t + 250).ToList(), net.Found, G73ToleranceMs);
            Check("bilerek-boz: doğru liste 250 ms kaydırılınca F düşer (" + G73N(net.Score.F, "0.00") + " → " + G73N(shifted.F, "0.00") + ")", shifted.F < net.Score.F - 0.5);

            long fake = net.Truth[10] + 200;
            BeatScore moreFound = ScoreBeats(net.Truth, net.Found.Concat(new[] { fake }).OrderBy(t => t).ToList(), G73ToleranceMs);
            Check("bilerek-boz: bulunan listeye sahte vuruş eklenince uydurma 1 artar (" + net.Score.Invented + " → " + moreFound.Invented + ")", moreFound.Invented == net.Score.Invented + 1);
            BeatScore moreTruth = ScoreBeats(net.Truth.Concat(new[] { fake }).OrderBy(t => t).ToList(), net.Found, G73ToleranceMs);
            Check("bilerek-boz: doğru listeye sahte vuruş eklenince kaçan 1 artar, F düşer (" + net.Score.Missed + " → " + moreTruth.Missed + ")",
                moreTruth.Missed == net.Score.Missed + 1 && moreTruth.F < net.Score.F);

            BeatScore twice = ScoreBeats(new long[] { 1000 }, new long[] { 990, 1010 }, G73ToleranceMs);
            BeatScore shared = ScoreBeats(new long[] { 990, 1010 }, new long[] { 1000 }, G73ToleranceMs);
            Check("bilerek-boz: eşleme bire bir (aynı doğruya iki bulunan = 1 isabet; bir bulunan iki doğruya = 1 isabet)",
                twice.Hit == 1 && twice.Invented == 1 && shared.Hit == 1 && shared.Missed == 1);
            BeatScore edge = ScoreBeats(new long[] { 1000, 2000 }, new long[] { 1020, 2021 }, G73ToleranceMs);
            Check("bilerek-boz: 20 ms sapma isabet, 21 ms değil", edge.Hit == 1 && edge.Pair[0] == 0 && edge.Pair[1] == -1);
        }

        private static void G73Speed(string dir)
        {
            var x = new List<float>(SynthMusic.Create("net_124").Samples);
            x.AddRange(SynthMusic.Create("hiphop_vokal_90").Samples.Take(20 * SynthMusic.SampleRate));
            string wav = Path.Combine(_work, "g73_60s.wav");
            SynthMusic.WriteWav(wav, x.ToArray());
            var sw = Stopwatch.StartNew();
            AudioAnalysisResult r = AudioAnalyzer.Analyze(wav);
            sw.Stop();
            Console.WriteLine("  BİLGİ  G73 60 sn parçanın analiz süresi " + sw.ElapsedMilliseconds + " ms (süre " + r.DurationMs + " ms; yalnız bilgi, paralel yükte olabilir)");
        }
    }
}
