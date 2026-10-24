using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Video;

namespace VideoSandbox
{
    // G34: zaman çizgisi şeritleri (küçük resimler + ses dalga formu) ve önbellekleri
    internal static partial class Program
    {
        private static void Step28MediaStrips()
        {
            MediaStrips.CacheDirectory = Path.Combine(_work, "strips_cache");
            string src = Path.Combine(_work, "strips.mp4");
            // 0.5 genlikli 440 Hz sinüs: her kovanın tepesi ≈ 0.5 olmalı
            Ffmpeg("-y -f lavfi -i testsrc2=size=1280x720:rate=30 -f lavfi -i \"aevalsrc=0.5*sin(2*PI*440*t):s=48000\" -t 4 "
                + "-c:v libx264 -pix_fmt yuv420p -c:a aac " + Q(src));

            var sw = Stopwatch.StartNew();
            ThumbnailStrip strip = MediaStrips.ExtractThumbnails(src, 48, 500, CancellationToken.None);
            Waveform wave = MediaStrips.ExtractWaveform(src, 100, CancellationToken.None);
            double firstMs = sw.Elapsed.TotalMilliseconds;
            Console.WriteLine("    ilk üretim " + firstMs.ToString("0", CultureInfo.InvariantCulture) + " ms: şerit " + strip.Frames.Count + " kare "
                + strip.Width + "x" + strip.Height + ", dalga " + wave.Peaks.Length + " kova");
            CheckNear("Şerit kare sayısı (4 sn / 500 ms)", strip.Frames.Count, 8, 1);
            Check("Şerit yüksekliği 48", strip.Height == 48, strip.Height.ToString());
            CheckNear("Şerit genişliği (48 · 1280/720, çift)", strip.Width, 85, 1);
            Check("Kare başı dizi = genişlik·yükseklik·4 bayt", strip.Frames.All(f => f.Length == strip.Width * strip.Height * 4));
            Check("Kareler birbirinden farklı (testsrc2 hareketli)", strip.Frames.Count >= 2 && !strip.Frames[0].SequenceEqual(strip.Frames[strip.Frames.Count - 1]));
            CheckNear("Dalga formu kova sayısı (4 sn · 100)", wave.Peaks.Length, 400, 2);
            double mean = wave.Peaks.Length > 0 ? wave.Peaks.Average() : 0;
            Check("Tepe ortalaması 0.5 ± 0.05 (bulunan " + mean.ToString("0.000", CultureInfo.InvariantCulture) + ")", Math.Abs(mean - 0.5) <= 0.05);
            Check("İlk üretim önbellekten değil", !strip.FromCache && !wave.FromCache);

            // İkinci çağrı: önbellek (ffmpeg/ffprobe yok)
            sw.Restart();
            ThumbnailStrip strip2 = MediaStrips.ExtractThumbnails(src, 48, 500, CancellationToken.None);
            Waveform wave2 = MediaStrips.ExtractWaveform(src, 100, CancellationToken.None);
            double cachedMs = sw.Elapsed.TotalMilliseconds;
            Check("İkinci çağrı önbellekten ≤ 50 ms (" + cachedMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms)",
                strip2.FromCache && wave2.FromCache && cachedMs <= 50);
            Check("Önbellekten gelen veri aynı",
                strip2.Frames.Count == strip.Frames.Count && strip2.Frames[3].SequenceEqual(strip.Frames[3]) && wave2.Peaks.SequenceEqual(wave.Peaks));

            // Bozuk önbellek: kısaltılmış şerit + çöp dalga dosyası → yok sayılır, yeniden üretilir
            string stripCache = MediaStrips.StripCachePath(src, 48, 500);
            string waveCache = MediaStrips.WaveformCachePath(src, 100);
            Check("Önbellek dosyaları media klasöründe (" + Path.GetFileName(stripCache) + ", " + Path.GetFileName(waveCache) + ")",
                File.Exists(stripCache) && File.Exists(waveCache) && stripCache.EndsWith(".strip48.bin") && waveCache.EndsWith(".wave100.bin"));
            using (var fs = new FileStream(stripCache, FileMode.Open)) fs.SetLength(fs.Length / 2);
            File.WriteAllBytes(waveCache, new byte[] { 1, 2, 3, 4, 5, 6, 7 });
            ThumbnailStrip strip3 = MediaStrips.ExtractThumbnails(src, 48, 500, CancellationToken.None);
            Waveform wave3 = MediaStrips.ExtractWaveform(src, 100, CancellationToken.None);
            Check("Bozuk önbellek → yeniden üretildi (önbellekten değil, kare/kova sayısı aynı)",
                !strip3.FromCache && !wave3.FromCache && strip3.Frames.Count == strip.Frames.Count && wave3.Peaks.Length == wave.Peaks.Length);
            Check("Yeniden üretilen önbellek sonraki çağrıda okunur",
                MediaStrips.ExtractThumbnails(src, 48, 500, CancellationToken.None).FromCache && MediaStrips.ExtractWaveform(src, 100, CancellationToken.None).FromCache);

            // Sessiz video: boş dalga, hata yok
            string silent = Path.Combine(_work, "strips_silent.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=320x180:rate=30 -t 1 -c:v libx264 -pix_fmt yuv420p " + Q(silent));
            Waveform none = null;
            Exception err = null;
            try { none = MediaStrips.ExtractWaveform(silent, 100, CancellationToken.None); }
            catch (Exception ex) { err = ex; }
            Check("Sessiz video: boş dalga formu, hata yok", err == null && none != null && none.Peaks.Length == 0, err != null ? err.Message : null);

            // Dikey video (transpose → 720x1280): genişlik görünen orandan
            string vertical = Path.Combine(_work, "strips_vertical.mp4");
            Ffmpeg("-y -i " + Q(src) + " -vf transpose=1 -t 2 -c:v libx264 -pix_fmt yuv420p -an " + Q(vertical));
            ThumbnailStrip vs = MediaStrips.ExtractThumbnails(vertical, 48, 500, CancellationToken.None);
            CheckNear("Dikey video şerit genişliği (48 · 720/1280, çift)", vs.Width, 27, 1);

            // İptal: süreç ölür, OperationCanceledException
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                Check("İptal edilmiş belirteç → OperationCanceledException",
                    Throws<OperationCanceledException>(() => MediaStrips.ExtractThumbnails(vertical, 64, 250, cts.Token)));
            }
            Check("Yanlış yükseklik → anlaşılır hata", Throws<ArgumentOutOfRangeException>(() => MediaStrips.ExtractThumbnails(src, 0, 500, CancellationToken.None)));

            // Hız: 60 sn 1080p (yalnız VFX_PERF_STRICT=1 ya da VFX_STRIPS_PERF=1 iken: video üretimi uzun sürer)
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            if (strict || Environment.GetEnvironmentVariable("VFX_STRIPS_PERF") == "1")
            {
                string big = Path.Combine(_work, "strips_60s_1080p.mp4");
                Ffmpeg("-y -f lavfi -i testsrc2=size=1920x1080:rate=30 -f lavfi -i sine -t 60 -c:v libx264 -g 15 -pix_fmt yuv420p -c:a aac " + Q(big));
                sw.Restart();
                ThumbnailStrip bs = MediaStrips.ExtractThumbnails(big, 48, 500, CancellationToken.None);
                double stripMs = sw.Elapsed.TotalMilliseconds;
                sw.Restart();
                Waveform bw = MediaStrips.ExtractWaveform(big, 100, CancellationToken.None);
                double waveMs = sw.Elapsed.TotalMilliseconds;
                double totalMs = stripMs + waveMs;
                string text = "60 sn 1080p: şerit " + stripMs.ToString("0", CultureInfo.InvariantCulture) + " ms (" + bs.Frames.Count + " kare) + dalga "
                    + waveMs.ToString("0", CultureInfo.InvariantCulture) + " ms (" + bw.Peaks.Length + " kova) = " + totalMs.ToString("0", CultureInfo.InvariantCulture) + " ms (hedef ≤ 4000)";
                if (strict) Check(text, totalMs <= 4000);
                else Console.WriteLine("  " + (totalMs <= 4000 ? "BİLGİ" : "UYARI") + "  " + text);
            }
            else Console.WriteLine("  BİLGİ  60 sn 1080p hız ölçümü atlandı (VFX_PERF_STRICT=1 ya da VFX_STRIPS_PERF=1 ile çalışır)");
        }
    }
}
