using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace MyProject.Video
{
    /// <summary>Bir sahne kesmesi: kesmeden sonraki İLK karenin anı ve ffmpeg'in sahne puanı (0–1).</summary>
    public sealed class SceneCut
    {
        public long AtMs { get; internal set; }

        /// <summary>ffmpeg "scene" puanı (lavfi.scene_score); ffmpeg yazmadıysa NaN.</summary>
        public double Score { get; internal set; }
    }

    public sealed class SceneDetectResult
    {
        public List<SceneCut> Cuts { get; } = new List<SceneCut>();
        public double Threshold { get; internal set; }
        public TimeSpan Elapsed { get; internal set; }

        /// <summary>
        /// Taramayı durdurmayan sorunlar (G39): ffmpeg kod çözme hatası yazdıysa video bozuk/kesik olabilir ve
        /// bozuk bölümdeki kesmeler eksik kalmış olabilir. Boşsa sorun yok.
        /// </summary>
        public List<string> Warnings { get; } = new List<string>();

        /// <summary>ffmpeg'in yazdığı [error]/[fatal] satırı sayısı.</summary>
        public int DecodeErrorCount { get; internal set; }
    }

    /// <summary>
    /// Videodaki sahne kesmelerini (kurgu kesmesi: bir karede görüntü bütünüyle değişir) ffmpeg'in "scene" ölçüsüyle bulur.
    /// Kullanıcı ya da LLM her kesmeye bir "darbe" efekti koyabilsin diye. Efekt ve Skia bilmez.
    /// </summary>
    public static class SceneDetector
    {
        public const double MinThreshold = 0.05;
        public const double MaxThreshold = 0.95;

        /// <summary>İki kesme arası bundan kısaysa ikincisi atılır (ör. flaş patlaması ya da geçiş efekti iki kez sayılmasın).</summary>
        public const long MergeWithinMs = 300;

        /// <summary>Test/tanı için: son başlatılan ffmpeg sürecinin kimliği (iptal testi sürecin öldüğünü buradan doğrular).</summary>
        internal static int LastProcessId { get; private set; }

        /// <param name="threshold">0.05–0.95. Küçük = daha çok kesme (kamera sallantısı da sayılabilir), büyük = yalnız çok sert kesmeler.</param>
        public static SceneDetectResult Detect(string path, double threshold = 0.4, IProgress<double> progress = null, CancellationToken ct = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Video yolu boş olamaz.", "path");
            if (!File.Exists(path)) throw new FileNotFoundException("Video dosyası bulunamadı: " + path, path);
            if (double.IsNaN(threshold) || threshold < MinThreshold || threshold > MaxThreshold)
                throw new ArgumentException("Sahne eşiği " + MinThreshold.ToString("0.00", CultureInfo.InvariantCulture) + "–"
                    + MaxThreshold.ToString("0.00", CultureInfo.InvariantCulture) + " aralığında olmalı (verilen: "
                    + threshold.ToString(CultureInfo.InvariantCulture) + "). Önerilen: 0.4 (sert kesmeler), yumuşak geçişler için 0.2–0.3.", "threshold");
            ct.ThrowIfCancellationRequested();

            var sw = Stopwatch.StartNew();
            double totalSeconds = VideoInfo.Probe(path).Duration.TotalSeconds;

            // Süzgeç zinciri:
            //  scale=320:-2  kareyi küçült: sahne puanı için ayrıntı gerekmez, 1080p'de birkaç kat hız kazandırır
            //  select        yalnız "scene" puanı eşiği aşan kareleri geçir (puan = bu kare ile öncekinin farkı, 0 = aynı, 1 = bambaşka)
            //  metadata      geçen karenin puanını (lavfi.scene_score) stderr'e yazar; showinfo puanı yazmaz
            //  showinfo      geçen karenin zamanını (pts_time, saniye) stderr'e yazar
            string thr = threshold.ToString("0.###", CultureInfo.InvariantCulture);
            //  -loglevel level+info: her satırın başına düzeyini yazar ("[info]", "[error]"); kod çözme hatalarını bilgi satırlarından ayırırız.
            //  ÖLÇÜM (G39): kesik/bozuk dosyada ffmpeg yine 0 ile çıkar, iz yalnız "[error]" satırlarında kalır.
            string args = "-hide_banner -loglevel level+info -nostdin -i " + FfmpegProcess.Quote(path) + " -an -vf \"scale=320:-2,select='gt(scene," + thr + ")',"
                + "metadata=print:key=lavfi.scene_score,showinfo\" -progress pipe:1 -nostats -f null -";

            var raw = new List<SceneCut>();
            var parser = new LineParser(raw);
            double lastReported = -1;

            using (FfmpegProcess ff = FfmpegProcess.Start(FfmpegLocator.FfmpegPath, args, false, true))
            {
                // FfmpegProcess stderr'i 64 KB'ta keser; kesme satırları çok olabilir diye satırları kendimiz de dinleriz.
                // Hemen abone oluyoruz: ffmpeg ilk kare satırını ancak dosyayı açıp çözdükten sonra yazar.
                ff.Process.ErrorDataReceived += (s, e) => { if (e.Data != null) parser.Feed(e.Data); };
                LastProcessId = ff.Process.Id;

                using (ct.Register(() => ff.Kill()))
                {
                    // -progress pipe:1: stdout'a "out_time_us=..." satırları (işlenen süre, mikrosaniye)
                    string line;
                    while ((line = ff.Process.StandardOutput.ReadLine()) != null)
                    {
                        double value = -1;
                        long us;
                        if (line.StartsWith("out_time_us=", StringComparison.Ordinal)
                            && long.TryParse(line.Substring(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out us) && us >= 0 && totalSeconds > 0)
                            value = Math.Min(1.0, us / 1000000.0 / totalSeconds);
                        else if (line == "progress=end") value = 1.0;
                        if (value > lastReported)
                        {
                            lastReported = value;
                            if (progress != null) progress.Report(value);
                        }
                    }
                    ff.Process.WaitForExit(); // asenkron stderr'in bitmesini de bekler

                    ct.ThrowIfCancellationRequested();
                    if (ff.Process.ExitCode != 0)
                        throw new InvalidOperationException("ffmpeg sahne kesmelerini bulamadı (çıkış kodu " + ff.Process.ExitCode + "): " + Tail(ff.Stderr));
                }
            }

            var result = new SceneDetectResult { Threshold = threshold };
            lock (raw)
            {
                result.Cuts.AddRange(Merge(raw));
                result.DecodeErrorCount = parser.ErrorCount;
                if (parser.ErrorCount > 0)
                    result.Warnings.Add("ffmpeg videoyu çözerken " + parser.ErrorCount + " hata yazdı; video bozuk ya da kesik olabilir, "
                        + "bozuk bölümdeki kesmeler eksik kalmış olabilir. ffmpeg: " + string.Join(" | ", parser.LastErrors)
                        + " İpucu: " + FrameReadOutcome.Hint + ".");
            }
            result.Elapsed = sw.Elapsed;
            return result;
        }

        /// <summary>Zamana göre sıralı kesmelerden, öncekine MergeWithinMs'den yakın olanları atar (ilki kalır).</summary>
        internal static List<SceneCut> Merge(IEnumerable<SceneCut> cuts)
        {
            var sorted = new List<SceneCut>(cuts);
            sorted.Sort((a, b) => a.AtMs.CompareTo(b.AtMs));
            var kept = new List<SceneCut>();
            foreach (SceneCut c in sorted)
                if (kept.Count == 0 || c.AtMs - kept[kept.Count - 1].AtMs >= MergeWithinMs) kept.Add(c);
            return kept;
        }

        private static string Tail(string text)
        {
            text = (text ?? "").Trim();
            return text.Length <= 2000 ? text : "…" + text.Substring(text.Length - 2000);
        }

        /// <summary>
        /// stderr satırlarını okur. Her geçen kare için önce metadata satırı ("lavfi.scene_score=0.72"), sonra showinfo satırı
        /// ("[Parsed_showinfo_3 @ ...] n: 0 pts: 15360 pts_time:1 ...") gelir; puan bekletilir, showinfo satırında kesme eklenir.
        /// </summary>
        private sealed class LineParser
        {
            private readonly List<SceneCut> _cuts;
            private double _pendingScore = double.NaN;

            /// <summary>"[error]"/"[fatal]" düzeyli satır sayısı ve son 3'ü (lock(_cuts) altında).</summary>
            public int ErrorCount;
            public readonly List<string> LastErrors = new List<string>();

            public LineParser(List<SceneCut> cuts) { _cuts = cuts; }

            public void Feed(string line)
            {
                lock (_cuts)
                {
                    if (line.IndexOf("[error]", StringComparison.Ordinal) >= 0 || line.IndexOf("[fatal]", StringComparison.Ordinal) >= 0)
                    {
                        ErrorCount++;
                        LastErrors.Add(line.Trim());
                        if (LastErrors.Count > 3) LastErrors.RemoveAt(0);
                        return;
                    }
                    int s = line.IndexOf("lavfi.scene_score=", StringComparison.Ordinal);
                    if (s >= 0)
                    {
                        double score;
                        if (double.TryParse(line.Substring(s + 18).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out score)) _pendingScore = score;
                        return;
                    }
                    if (line.IndexOf("Parsed_showinfo", StringComparison.Ordinal) < 0) return;
                    int t = line.IndexOf("pts_time:", StringComparison.Ordinal);
                    if (t < 0 || line.IndexOf(" n:", StringComparison.Ordinal) < 0) return;
                    int start = t + 9;
                    int end = start;
                    while (end < line.Length && line[end] != ' ') end++;
                    double seconds;
                    if (!double.TryParse(line.Substring(start, end - start), NumberStyles.Float, CultureInfo.InvariantCulture, out seconds)) return;
                    _cuts.Add(new SceneCut { AtMs = (long)Math.Round(seconds * 1000.0), Score = _pendingScore });
                    _pendingScore = double.NaN;
                }
            }
        }
    }
}
