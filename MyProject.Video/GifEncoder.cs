using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace MyProject.Video
{
    /// <summary>
    /// mp4'ü paylaşılabilir GIF'e çevirir. GIF bir karede en fazla 256 renk tutar; ffmpeg'in hazır paleti videoyu bantlı/lekeli
    /// gösterir. Bu yüzden İKİ GEÇİŞ: 1) videoya özel 256 renklik palet çıkar, 2) kareleri o palete titreşimle (dither) oturt.
    /// </summary>
    public static class GifEncoder
    {
        public const int MinFps = 5, MaxFps = 30;
        public const int MinWidth = 120, MaxWidth = 1080;

        /// <returns>Toplam süre.</returns>
        public static TimeSpan Encode(string inputMp4, string outGif, int fps = 15, int width = 480,
            IProgress<double> progress = null, CancellationToken ct = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(inputMp4)) throw new ArgumentException("Girdi video yolu boş olamaz.", "inputMp4");
            if (!File.Exists(inputMp4)) throw new FileNotFoundException("Girdi videosu bulunamadı: " + inputMp4, inputMp4);
            if (string.IsNullOrWhiteSpace(outGif)) throw new ArgumentException("Çıktı GIF yolu boş olamaz.", "outGif");
            if (fps < MinFps || fps > MaxFps)
                throw new ArgumentOutOfRangeException("fps", "GIF kare hızı " + MinFps + "–" + MaxFps + " arasında olmalı (verilen: " + fps + "). Önerilen: 15 (küçük dosya), akıcı hareket için 24–30.");
            if (width < MinWidth || width > MaxWidth)
                throw new ArgumentOutOfRangeException("width", "GIF genişliği " + MinWidth + "–" + MaxWidth + " piksel arasında olmalı (verilen: " + width + "). Önerilen: 480.");
            ct.ThrowIfCancellationRequested();

            var sw = Stopwatch.StartNew();
            double totalSeconds = VideoInfo.Probe(inputMp4).Duration.TotalSeconds;
            string full = Path.GetFullPath(outGif);
            string part = full + ".part";
            string palette = Path.Combine(Path.GetTempPath(), "vfx_palette_" + Guid.NewGuid().ToString("N") + ".png");

            // Ortak başlangıç: kare hızını düşür, genişliğe ölçekle (yükseklik orana göre; lanczos = keskin küçültme)
            string pre = "fps=" + FfmpegProcess.Inv(fps) + ",scale=" + FfmpegProcess.Inv(width) + ":-1:flags=lanczos";
            try
            {
                if (File.Exists(part)) File.Delete(part);

                // 1. geçiş: palettegen tüm karelerin renk sayımından 256 renk seçer. stats_mode=diff: yalnız DEĞİŞEN pikselleri sayar,
                //    sabit arka plan paleti doldurmaz, hareket eden şeylerin renkleri daha iyi çıkar.
                string ignored;
                Run("-i " + FfmpegProcess.Quote(inputMp4) + " -vf \"" + pre + ",palettegen=stats_mode=diff\" -frames:v 1 -update 1 " + FfmpegProcess.Quote(palette),
                    totalSeconds, 0.0, 0.3, progress, ct, out ignored);

                // 2. geçiş: paletteuse her pikseli paletteki en yakın renge çevirir. dither=bayer: düzenli desenli titreşim
                //    (ara tonlar yakın iki rengin noktalı karışımıyla taklit edilir); bayer_scale=3 deseni hafif tutar, dosya küçük kalır.
                string stderr;
                double gifSeconds = Run("-i " + FfmpegProcess.Quote(inputMp4) + " -i " + FfmpegProcess.Quote(palette)
                    + " -lavfi \"" + pre + "[x];[x][1:v]paletteuse=dither=bayer:bayer_scale=3\" -f gif " + FfmpegProcess.Quote(part),
                    totalSeconds, 0.3, 1.0, progress, ct, out stderr);

                ct.ThrowIfCancellationRequested();
                // G39: kesik girdide ffmpeg 0 ile çıkar, GIF kısa kalır. ffmpeg'in son yazdığı çıkış zamanı (out_time) süreye
                // yakın olmalı; tolerans 0,5 sn ya da sürenin %5'i (son karenin süresi ve yuvarlama).
                if (totalSeconds > 0 && gifSeconds < totalSeconds - Math.Max(0.5, totalSeconds * 0.05))
                    throw new InvalidDataException("GIF eksik çıktı: " + gifSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " sn üretildi, video "
                        + totalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " sn (ffmpeg 0 koduyla çıktı ama girdinin sonuna ulaşamadı). ffmpeg: "
                        + FrameReadOutcome.TailLines(stderr, 3) + " İpucu: girdi video bozuk ya da kesik olabilir; yeniden dışa aktarmayı deneyin.");
                if (File.Exists(full)) File.Delete(full);
                File.Move(part, full);
                return sw.Elapsed;
            }
            catch
            {
                DeleteQuietly(part);   // iptal ya da hata: yarım GIF kalmasın
                throw;
            }
            finally
            {
                DeleteQuietly(palette);
            }
        }

        /// <summary>Bir ffmpeg geçişi; ilerlemeyi [from, to] aralığına eşler. Dönen değer: ffmpeg'in bildirdiği son çıkış zamanı (sn).</summary>
        private static double Run(string body, double totalSeconds, double from, double to, IProgress<double> progress, CancellationToken ct, out string stderr)
        {
            // -progress pipe:1: stdout'a "out_time_us=..." satırları (işlenen süre, mikrosaniye)
            string args = "-nostdin -v error -y -progress pipe:1 -nostats " + body;
            double last = -1;
            double outSeconds = 0;
            using (FfmpegProcess ff = FfmpegProcess.Start(FfmpegLocator.FfmpegPath, args, false, true))
            using (ct.Register(() => ff.Kill()))
            {
                string line;
                while ((line = ff.Process.StandardOutput.ReadLine()) != null)
                {
                    double f = -1;
                    long us;
                    if (line.StartsWith("out_time_us=", StringComparison.Ordinal)
                        && long.TryParse(line.Substring(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out us) && us >= 0)
                    {
                        outSeconds = Math.Max(outSeconds, us / 1000000.0);
                        if (totalSeconds > 0) f = Math.Min(1.0, us / 1000000.0 / totalSeconds);
                    }
                    else if (line == "progress=end") f = 1.0;
                    double value = from + (to - from) * f;
                    if (f >= 0 && value > last)
                    {
                        last = value;
                        if (progress != null) progress.Report(value);
                    }
                }
                ff.Process.WaitForExit(); // asenkron stderr'in bitmesini de bekler
                ct.ThrowIfCancellationRequested();
                if (ff.Process.ExitCode != 0)
                    throw new InvalidOperationException("ffmpeg GIF üretemedi (çıkış kodu " + ff.Process.ExitCode + "): " + ff.Stderr.Trim());
                stderr = ff.Stderr;
            }
            return outSeconds;
        }

        private static void DeleteQuietly(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
