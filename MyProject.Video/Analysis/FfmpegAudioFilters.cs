using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace MyProject.Video.Analysis
{
    /// <summary>
    /// ffmpeg'in iki ölçüm süzgeci: sessizlik bulma (silencedetect) ve EBU R128 ses yüksekliği (ebur128).
    /// ffmpeg çıktısını satır satır okur (stderr ASENKRON, Job Object'e bağlı; FfmpegProcess deseni). Skia/efekt bilmez.
    /// Sayılar InvariantCulture ile ayrıştırılır (Türkçe Windows'ta ondalık virgül tuzağı).
    /// </summary>
    public static class SilenceDetector
    {
        public const double DefaultThresholdDb = -35.0;
        public const long DefaultMinMs = 400;

        /// <summary>
        /// Eşiğin (dBFS) altında en az minMs süren aralıkları bulur. −35 dB: tepe genliğin yaklaşık %1,8'i (konuşma arası, müzikte duraklama).
        /// Ses izi yoksa boş liste. durationHintMs: dosya sessizlikle bitiyorsa son aralığı kapatmak için (ffmpeg bitiş yazmaz).
        /// </summary>
        public static List<SilenceSpan> Detect(string path, double thresholdDb = DefaultThresholdDb, long minMs = DefaultMinMs, long? durationHintMs = null,
            CancellationToken ct = default(CancellationToken))
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Dosya bulunamadı: " + path, path);
            if (double.IsNaN(thresholdDb) || thresholdDb > 0 || thresholdDb < -120)
                throw new ArgumentException("Sessizlik eşiği -120 ile 0 dB arasında olmalı (verilen: " + thresholdDb.ToString(CultureInfo.InvariantCulture) + "). Önerilen: -35 (varsayılan), çok sessiz kayıt için -45.", "thresholdDb");
            if (minMs < 50 || minMs > 600000)
                throw new ArgumentException("En kısa sessizlik 50–600000 ms olmalı (verilen: " + minMs + "). Önerilen: 400.", "minMs");
            var spans = new List<SilenceSpan>();
            if (!AudioReader.HasAudioStream(path)) return spans;

            var lines = new List<string>();
            string args = "-hide_banner -nostdin -vn -i " + FfmpegProcess.Quote(path) + " -af silencedetect=noise="
                + thresholdDb.ToString("0.###", CultureInfo.InvariantCulture) + "dB:d=" + (minMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + " -f null -";
            AudioFilterRunner.Run(args, lines, ct, "sessizlik taraması");

            long? open = null;
            foreach (string line in lines)
            {
                double v;
                int s = line.IndexOf("silence_start:", StringComparison.Ordinal);
                if (s >= 0 && TryParseSeconds(line.Substring(s + 14), out v)) { open = Math.Max(0, (long)Math.Round(v * 1000.0)); continue; }
                int e = line.IndexOf("silence_end:", StringComparison.Ordinal);
                if (e >= 0 && TryParseSeconds(line.Substring(e + 12), out v) && open.HasValue)
                {
                    long end = (long)Math.Round(v * 1000.0);
                    if (end > open.Value) spans.Add(new SilenceSpan { StartMs = open.Value, EndMs = end });
                    open = null;
                }
            }
            if (open.HasValue)   // dosya sessizlikle bitiyor
            {
                long? total = durationHintMs;
                if (!total.HasValue) { double? d = VideoInfo.ProbeAudioDuration(path); if (d.HasValue) total = (long)Math.Round(d.Value * 1000.0); }
                if (total.HasValue && total.Value > open.Value) spans.Add(new SilenceSpan { StartMs = open.Value, EndMs = total.Value });
            }
            return spans;
        }

        private static bool TryParseSeconds(string text, out double v)
        {
            text = text.Trim();
            int sp = text.IndexOfAny(new[] { ' ', '|', '\t' });
            if (sp > 0) text = text.Substring(0, sp);
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }
    }

    /// <summary>EBU R128 ses yüksekliği ölçümü (ffmpeg ebur128, peak=true: gerçek tepe).</summary>
    public static class LoudnessMeter
    {
        /// <summary>ebur128'in "−∞" (sessizlik) değerleri için taban.</summary>
        public const double Floor = -120.0;

        private static readonly Regex FrameLine = new Regex(@"\bt:\s*(?<t>[0-9.]+).*?\bM:\s*(?<m>\S+)\s+S:", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>
        /// Ses yoksa null. Entegre LUFS (tüm parça, kapılı ortalama), LRA (ses yüksekliği aralığı, LU), gerçek tepe dBTP ve 1 sn adımlı seri.
        /// Seri değeri = o saniyede biten 400 ms'lik "anlık" (momentary, M) ses yüksekliği: en gürültülü anı bulmak için.
        /// </summary>
        public static LoudnessResult Measure(string path, CancellationToken ct = default(CancellationToken))
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Dosya bulunamadı: " + path, path);
            if (!AudioReader.HasAudioStream(path)) return null;

            var lines = new List<string>();
            string args = "-hide_banner -nostdin -vn -i " + FfmpegProcess.Quote(path) + " -af ebur128=peak=true -f null -";
            AudioFilterRunner.Run(args, lines, ct, "ses yüksekliği ölçümü");

            var result = new LoudnessResult { IntegratedLufs = Floor, Lra = 0, TruePeakDbtp = Floor };
            bool summary = false;
            long nextSecond = 1;
            bool haveI = false, havePeak = false;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (!summary)
                {
                    if (line.EndsWith("Summary:", StringComparison.Ordinal)) { summary = true; continue; }
                    Match m = FrameLine.Match(line);
                    if (!m.Success) continue;
                    double t, momentary;
                    if (!double.TryParse(m.Groups["t"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out t)) continue;
                    momentary = ParseDb(m.Groups["m"].Value);
                    if (t >= nextSecond - 1e-6)
                    {
                        result.ShortTerm.Add(new LoudnessPoint { AtMs = nextSecond * 1000, Lufs = Math.Round(Math.Max(Floor, momentary), 1) });
                        nextSecond = (long)Math.Floor(t + 1e-6) + 1;
                    }
                    continue;
                }
                if (!haveI && line.StartsWith("I:", StringComparison.Ordinal)) { result.IntegratedLufs = ParseDb(line.Substring(2).Replace("LUFS", "")); haveI = true; }
                else if (line.StartsWith("LRA:", StringComparison.Ordinal)) result.Lra = Math.Max(0, ParseDb(line.Substring(4).Replace("LU", "")));
                else if (!havePeak && line.StartsWith("Peak:", StringComparison.Ordinal)) { result.TruePeakDbtp = ParseDb(line.Substring(5).Replace("dBFS", "")); havePeak = true; }
            }
            if (!summary || !haveI)
                throw new InvalidDataException("ffmpeg ebur128 özeti okunamadı (ses yüksekliği ölçülemedi); dosya bozuk ya da ses çok kısa olabilir: " + path);
            result.IntegratedLufs = Math.Round(Math.Max(Floor, result.IntegratedLufs), 1);
            result.Lra = Math.Round(result.Lra, 1);
            result.TruePeakDbtp = Math.Round(Math.Max(Floor, result.TruePeakDbtp), 1);
            return result;
        }

        private static double ParseDb(string text)
        {
            text = text.Trim();
            double v;
            if (text.IndexOf("inf", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("nan", StringComparison.OrdinalIgnoreCase) >= 0) return Floor;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : Floor;
        }
    }

    /// <summary>ffmpeg'i çalıştırır, stderr satırlarını toplar (asenkron, sınırsız), hata koduyla biterse anlaşılır istisna atar.</summary>
    internal static class AudioFilterRunner
    {
        public static void Run(string args, List<string> lines, CancellationToken ct, string what)
        {
            ct.ThrowIfCancellationRequested();
            using (FfmpegProcess ff = FfmpegProcess.Start(FfmpegLocator.FfmpegPath, args, false, false))
            {
                // FfmpegProcess stderr'i 64 KB'ta keser (ebur128 saniyede 10 satır yazar): satırları kendimiz de topluyoruz.
                ff.Process.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (lines) lines.Add(e.Data); };
                using (ct.Register(() => ff.Kill()))
                {
                    ff.Process.WaitForExit();   // parametresiz: asenkron stderr'in bitmesini de bekler
                    ct.ThrowIfCancellationRequested();
                    if (ff.Process.ExitCode != 0)
                        throw new InvalidOperationException("ffmpeg " + what + " başarısız (çıkış kodu " + ff.Process.ExitCode + "): " + FrameReadOutcome.TailLines(ff.Stderr, 3));
                }
            }
        }
    }
}
