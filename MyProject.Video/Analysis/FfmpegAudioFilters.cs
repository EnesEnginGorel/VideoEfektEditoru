using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace MyProject.Video.Analysis
{
    /// <summary>
    /// G75: sessizlik bulma ve EBU R128 ses yüksekliği artık SAF C# (PcmSilence.cs, EbuR128.cs): ffmpeg yalnız sesi çözüp ham PCM verir (AudioReader),
    /// ölçümü kendi kodumuz yapar (telefonda ffmpeg süreci olmayacak; ayrıca eşik/pay gibi ince ayar bizde).
    /// Eski ffmpeg süzgeç yolları aşağıda <see cref="FfmpegSilenceReference"/> ve <see cref="FfmpegLoudnessReference"/> adıyla DURUR:
    /// yalnız test ve karşılaştırma için (VideoSandbox G75 "saf C# ≈ ffmpeg" kontrolleri). Sayılar InvariantCulture ile ayrıştırılır.
    /// </summary>
    public static class SilenceDetector
    {
        public const double DefaultThresholdDb = -35.0;
        public const long DefaultMinMs = 400;

        /// <summary>
        /// Eşiğin (dBFS) altında en az minMs süren aralıkları bulur. −35 dB: tepe genliğin yaklaşık %1,8'i (konuşma arası, müzikte duraklama).
        /// Ses izi yoksa boş liste. durationHintMs: dosya sessizlikle bitiyorsa son aralığı kapatmak için (verilmezse okunan sesin süresi).
        /// Ses 100 ms'lik parçalar halinde işlenir: uzun dosya belleği şişirmez.
        /// </summary>
        public static List<SilenceSpan> Detect(string path, double thresholdDb = DefaultThresholdDb, long minMs = DefaultMinMs, long? durationHintMs = null,
            CancellationToken ct = default(CancellationToken))
        {
            FfmpegSilenceReference.Validate(path, thresholdDb, minMs);
            if (!AudioReader.HasAudioStream(path)) return new List<SilenceSpan>();

            var detector = new PcmSilenceDetector(AudioReader.SampleRate, AudioReader.Channels, thresholdDb, minMs);
            PcmFileScan.Run(path, ct, detector.Push);
            return detector.Finish(durationHintMs);
        }
    }

    /// <summary>EBU R128 ses yüksekliği ölçümü (saf C#: K-ağırlıklama + kapılama + 4× aşırı örneklemeli gerçek tepe; bkz. EbuR128Meter).</summary>
    public static class LoudnessMeter
    {
        /// <summary>"−∞" (sessizlik) değerleri için taban.</summary>
        public const double Floor = -120.0;

        /// <summary>
        /// Ses yoksa null. Entegre LUFS (tüm parça, kapılı ortalama), LRA (ses yüksekliği aralığı, LU), gerçek tepe dBTP ve 1 sn adımlı seri.
        /// Seri değeri = o saniyede biten 400 ms'lik "anlık" (momentary, M) ses yüksekliği: en gürültülü anı bulmak için.
        /// Kanallar: AudioReader sesi hep 48 kHz STEREO verir (mono kaynak ffmpeg'de −3 dB ile iki kanala dağılır, toplam enerji aynı kalır ve gerçek tepeye +3,01 dB düzeltme eklenir; 5.1 kaynak
        /// stereoya indirilmiş olarak ölçülür — ffmpeg ebur128'in 5.1 ağırlıklarından küçük fark çıkabilir).
        /// </summary>
        public static LoudnessResult Measure(string path, CancellationToken ct = default(CancellationToken))
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Dosya bulunamadı: " + path, path);
            if (!AudioReader.HasAudioStream(path)) return null;

            var meter = new EbuR128Meter(AudioReader.SampleRate, AudioReader.Channels);
            PcmFileScan.Run(path, ct, meter.Push);
            if (meter.TotalFrames == 0)
                throw new InvalidDataException("Ses okunamadı (ses yüksekliği ölçülemedi); dosya bozuk ya da ses çok kısa olabilir: " + path);
            // ffmpeg mono kaynağı iki kanala −3,01 dB ile yayar; ffmpeg ebur128 ise kaynağın tek kanalını ölçer → gerçek tepeyi +3,01 dB düzelt.
            return meter.Finish(ProbeSourceChannels(path) == 1 ? 20.0 * Math.Log10(Math.Sqrt(2.0)) : 0.0);
        }

        /// <summary>İlk ses akışının kanal sayısı (ffprobe); okunamazsa 0 (düzeltme yapılmaz).</summary>
        private static int ProbeSourceChannels(string path)
        {
            try
            {
                ProcessOutput o = FfmpegProcess.RunToEnd(FfmpegLocator.FfprobePath, "-v error -select_streams a:0 -show_entries stream=channels -of csv=p=0 " + FfmpegProcess.Quote(path));
                int n;
                return o.ExitCode == 0 && int.TryParse(o.Stdout.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
            }
            catch (Exception) { return 0; }
        }
    }

    /// <summary>Dosyanın sesini AudioReader ile (48 kHz, stereo, 16 bit) parça parça okur, float'a çevirip alıcıya verir. Bellek: tek küçük tampon.</summary>
    internal static class PcmFileScan
    {
        private const int ChunkFrames = 4800;   // 100 ms

        /// <summary>İşlenen toplam kare sayısını döndürür. İptalde OperationCanceledException.</summary>
        public static long Run(string path, CancellationToken ct, Action<float[], int> sink)
        {
            ct.ThrowIfCancellationRequested();
            var bytes = new byte[ChunkFrames * AudioReader.BytesPerFrame];
            var floats = new float[ChunkFrames * AudioReader.Channels];
            long totalFrames = 0;
            using (var reader = new AudioReader(path, 0.0))
            using (ct.Register(reader.Cancel))
            {
                int have = 0;   // bytes içindeki henüz işlenmemiş bayt (çerçeve sınırı artığı)
                while (true)
                {
                    int n = reader.Read(bytes, have, bytes.Length - have);
                    if (n <= 0) break;
                    have += n;
                    int frames = have / AudioReader.BytesPerFrame;
                    if (frames == 0) continue;
                    int samples = frames * AudioReader.Channels;
                    for (int i = 0; i < samples; i++)
                    {
                        short s = (short)(bytes[2 * i] | (bytes[2 * i + 1] << 8));
                        floats[i] = s / 32768f;   // 16 bit tamsayı → −1..1 (ffmpeg de aynı böler)
                    }
                    sink(floats, frames);
                    totalFrames += frames;
                    int used = frames * AudioReader.BytesPerFrame;
                    have -= used;
                    if (have > 0) Buffer.BlockCopy(bytes, used, bytes, 0, have);
                }
                ct.ThrowIfCancellationRequested();
            }
            return totalFrames;
        }
    }

    /// <summary>ESKİ yol (G75 öncesi): ffmpeg <c>silencedetect</c> süzgeci. Yalnız test ve karşılaştırma için; ürün kodu SilenceDetector kullanır.</summary>
    public static class FfmpegSilenceReference
    {
        internal static void Validate(string path, double thresholdDb, long minMs)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Dosya bulunamadı: " + path, path);
            if (double.IsNaN(thresholdDb) || thresholdDb > 0 || thresholdDb < -120)
                throw new ArgumentException("Sessizlik eşiği -120 ile 0 dB arasında olmalı (verilen: " + thresholdDb.ToString(CultureInfo.InvariantCulture) + "). Önerilen: -35 (varsayılan), çok sessiz kayıt için -45.", "thresholdDb");
            if (minMs < 50 || minMs > 600000)
                throw new ArgumentException("En kısa sessizlik 50–600000 ms olmalı (verilen: " + minMs + "). Önerilen: 400.", "minMs");
        }

        public static List<SilenceSpan> Detect(string path, double thresholdDb = SilenceDetector.DefaultThresholdDb, long minMs = SilenceDetector.DefaultMinMs, long? durationHintMs = null,
            CancellationToken ct = default(CancellationToken))
        {
            Validate(path, thresholdDb, minMs);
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

    /// <summary>ESKİ yol (G75 öncesi): ffmpeg <c>ebur128=peak=true</c> süzgeci. Yalnız test ve karşılaştırma için; ürün kodu LoudnessMeter kullanır.</summary>
    public static class FfmpegLoudnessReference
    {
        private static readonly Regex FrameLine = new Regex(@"\bt:\s*(?<t>[0-9.]+).*?\bM:\s*(?<m>\S+)\s+S:", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static LoudnessResult Measure(string path, CancellationToken ct = default(CancellationToken))
        {
            double floor = LoudnessMeter.Floor;
            if (!File.Exists(path)) throw new FileNotFoundException("Dosya bulunamadı: " + path, path);
            if (!AudioReader.HasAudioStream(path)) return null;

            var lines = new List<string>();
            string args = "-hide_banner -nostdin -vn -i " + FfmpegProcess.Quote(path) + " -af ebur128=peak=true -f null -";
            AudioFilterRunner.Run(args, lines, ct, "ses yüksekliği ölçümü");

            var result = new LoudnessResult { IntegratedLufs = floor, Lra = 0, TruePeakDbtp = floor };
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
                        result.ShortTerm.Add(new LoudnessPoint { AtMs = nextSecond * 1000, Lufs = Math.Round(Math.Max(floor, momentary), 1) });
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
            result.IntegratedLufs = Math.Round(Math.Max(floor, result.IntegratedLufs), 1);
            result.Lra = Math.Round(result.Lra, 1);
            result.TruePeakDbtp = Math.Round(Math.Max(floor, result.TruePeakDbtp), 1);
            return result;
        }

        private static double ParseDb(string text)
        {
            text = text.Trim();
            double v;
            if (text.IndexOf("inf", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("nan", StringComparison.OrdinalIgnoreCase) >= 0) return LoudnessMeter.Floor;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : LoudnessMeter.Floor;
        }
    }

    /// <summary>ffmpeg'i çalıştırır, stderr satırlarını toplar (asenkron, sınırsız), hata koduyla biterse anlaşılır istisna atar. Yalnız ffmpeg referans yolları kullanır.</summary>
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
