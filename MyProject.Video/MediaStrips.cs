using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace MyProject.Video
{
    /// <summary>Zaman çizgisi için küçük resim şeridi: eşit aralıklı (IntervalMs) kareler, her biri Width x Height BGRA.</summary>
    public sealed class ThumbnailStrip
    {
        public int Width { get; internal set; }
        public int Height { get; internal set; }
        public int IntervalMs { get; internal set; }

        /// <summary>n. kare n * IntervalMs anını gösterir. Kare başı küçük dizi (48 px'te ~16 KB): büyük nesne yığınına düşmez.</summary>
        public List<byte[]> Frames { get; internal set; }

        /// <summary>true: ffmpeg çalıştırılmadı, önbellek dosyasından okundu.</summary>
        public bool FromCache { get; internal set; }
    }

    /// <summary>Ses dalga formu: saniyede BucketsPerSecond kova, her kovada en büyük |örnek| (0–1). Ses yoksa Peaks boştur.</summary>
    public sealed class Waveform
    {
        public int BucketsPerSecond { get; internal set; }
        public float[] Peaks { get; internal set; }
        public bool FromCache { get; internal set; }
    }

    /// <summary>
    /// Videodan zaman çizgisi şeritlerini çıkarır (küçük resimler + ses dalga formu) ve ikili önbelleğe yazar.
    /// Efekt, Skia ve UI bilmez: çıktı ham BGRA baytlar ve float tepe değerleridir.
    /// </summary>
    public static class MediaStrips
    {
        /// <summary>Önbellek biçimi değişirse artırılır: eski dosyalar okunmaz, yeniden üretilir.</summary>
        public const int FormatVersion = 1;

        private const int StripMagic = 0x50525453;  // "STRP"
        private const int WaveMagic = 0x45564157;   // "WAVE"
        private const int AudioSampleRate = 8000;   // dalga formu için yeterli (aşağıdaki açıklama)
        private const int MaxFrames = 100000;        // bozuk başlığa karşı akıl sınırı

        private static string _cacheDirectory;

        /// <summary>Önbellek klasörü. Varsayılan MediaImporter'ın media klasörü (çalışma kopyalarının yanı); testler değiştirebilir.</summary>
        public static string CacheDirectory
        {
            get { return _cacheDirectory ?? MediaImporter.CacheDirectory; }
            set
            {
                if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Önbellek klasörü boş olamaz.", "value");
                _cacheDirectory = value;
            }
        }

        /// <summary>Önbellek dosyasının tam yolu (test ve tanı için).</summary>
        public static string StripCachePath(string path, int heightPx, int intervalMs)
        {
            return Path.Combine(CacheDirectory, Key(path, "strip|" + intervalMs.ToString(CultureInfo.InvariantCulture))
                + ".strip" + heightPx.ToString(CultureInfo.InvariantCulture) + ".bin");
        }

        public static string WaveformCachePath(string path, int bucketsPerSecond)
        {
            return Path.Combine(CacheDirectory, Key(path, "wave") + ".wave" + bucketsPerSecond.ToString(CultureInfo.InvariantCulture) + ".bin");
        }

        // ---------------------------------------------------------------- Küçük resimler

        /// <summary>
        /// Tek ffmpeg süreciyle her intervalMs'de bir kare alır, heightPx yüksekliğe küçültür (genişlik görünen en-boy oranından, çift sayı).
        /// İptalde ffmpeg öldürülür ve OperationCanceledException fırlar.
        /// </summary>
        public static ThumbnailStrip ExtractThumbnails(string path, int heightPx, int intervalMs, CancellationToken ct)
        {
            CheckPath(path);
            if (heightPx < 2 || heightPx > 1080)
                throw new ArgumentOutOfRangeException("heightPx", "Küçük resim yüksekliği 2–1080 px olmalı (verilen: " + heightPx + "). Zaman çizgisi 48 kullanır.");
            if (intervalMs < 10)
                throw new ArgumentOutOfRangeException("intervalMs", "Küçük resim aralığı en az 10 ms olmalı (verilen: " + intervalMs + "). Zaman çizgisi 500 kullanır.");
            ct.ThrowIfCancellationRequested();

            string cachePath = StripCachePath(path, heightPx, intervalMs);
            ThumbnailStrip cached = TryReadStrip(cachePath, heightPx, intervalMs);
            if (cached != null) return cached;

            // Genişlik GÖRÜNEN boyuttan (telefon videosu rotasyonu: kodlanmış 1280x720 ama ekranda 720x1280)
            VideoInfo info = VideoInfo.Probe(path);
            int width = VideoInfo.RoundToEven((double)heightPx * info.DisplayWidth / info.DisplayHeight);

            // fps=1000/ARALIK: saniyede 1000/ARALIK kare; ffmpeg her çıkış anına en yakın kaynak kareyi verir.
            // Etiketsiz kaynakta BT.709 matrisi (FrameReader ile aynı mantık), setsar=1 kare piksel.
            string matrix = string.IsNullOrEmpty(info.ColorSpace) ? ":in_color_matrix=bt709" : "";
            // G83: alfalı kopyada renk, küçültmeden ÖNCE alfa ile çarpılır; şerit baytları önceden çarpılmış gelir (arayüz öyle çizer)
            string alpha = MediaImporter.IsAlphaWorkingCopy(path) ? "format=gbrap,premultiply=inplace=1," : "";
            string filter = "fps=1000/" + FfmpegProcess.Inv(intervalMs) + "," + alpha + "scale=" + FfmpegProcess.Inv(width) + ":" + FfmpegProcess.Inv(heightPx)
                + ":flags=bilinear" + matrix + ",setsar=1";
            string args = "-nostdin -v error -i " + FfmpegProcess.Quote(path) + " -an -sn -dn -vf " + FfmpegProcess.Quote(filter)
                + " -f rawvideo -pix_fmt bgra pipe:1";

            int frameBytes = width * heightPx * 4;
            var frames = new List<byte[]>();
            using (FfmpegProcess ff = FfmpegProcess.Start(FfmpegLocator.FfmpegPath, args, false, true))
            using (ct.Register(() => ff.Kill()))
            {
                Stream stdout = ff.Process.StandardOutput.BaseStream;
                while (true)
                {
                    var frame = new byte[frameBytes];
                    if (!ReadFully(stdout, frame)) break;
                    frames.Add(frame);
                }
                ff.Process.WaitForExit();
                ct.ThrowIfCancellationRequested();
                if (ff.Process.ExitCode != 0)
                    throw new InvalidOperationException("ffmpeg küçük resimleri çıkaramadı (çıkış kodu " + ff.Process.ExitCode + ", " + path + "): " + ff.Stderr.Trim());

                // G39: kesik dosyada ffmpeg 0 ile çıkar ama şerit kısa kalır; kısa şerit önbelleğe yazılırsa hep kısa görünür.
                // Beklenen kare = süre / aralık (fps=1000/ARALIK); süre bilinmiyorsa (-1) yalnız çıkış koduna bakılır.
                long expected = info.Duration.TotalMilliseconds > 0 ? (long)Math.Round(info.Duration.TotalMilliseconds / intervalMs) : -1;
                var outcome = new FrameReadOutcome(ff.Process.ExitCode, frames.Count, expected, FrameReadOutcome.DefaultFrameTolerance, 0, ff.Stderr);
                if (outcome.Failed)
                    throw new InvalidDataException("Küçük resim şeridi eksik çıktı (" + path + "): " + outcome.Describe() + " İpucu: " + FrameReadOutcome.Hint + ".");
            }

            var strip = new ThumbnailStrip { Width = width, Height = heightPx, IntervalMs = intervalMs, Frames = frames };
            WriteAtomically(cachePath, w =>
            {
                w.Write(StripMagic);
                w.Write(FormatVersion);
                w.Write(width);
                w.Write(heightPx);
                w.Write(intervalMs);
                w.Write(frames.Count);
                foreach (byte[] f in frames) w.Write(f);
            });
            return strip;
        }

        private static ThumbnailStrip TryReadStrip(string cachePath, int heightPx, int intervalMs)
        {
            return TryRead(cachePath, r =>
            {
                if (r.ReadInt32() != StripMagic || r.ReadInt32() != FormatVersion) return null;
                int w = r.ReadInt32(), h = r.ReadInt32(), interval = r.ReadInt32(), count = r.ReadInt32();
                if (h != heightPx || interval != intervalMs || w < 2 || w > 4 * 1080 || count < 0 || count > MaxFrames) return null;
                int bytes = w * h * 4;
                // dosya tam olarak başlık + kareler olmalı (yarım yazılmış/bozuk dosya yeniden üretilir)
                if (r.BaseStream.Length != r.BaseStream.Position + (long)bytes * count) return null;
                var frames = new List<byte[]>(count);
                for (int i = 0; i < count; i++)
                {
                    byte[] f = r.ReadBytes(bytes);
                    if (f.Length != bytes) return null;
                    frames.Add(f);
                }
                return new ThumbnailStrip { Width = w, Height = h, IntervalMs = interval, Frames = frames, FromCache = true };
            });
        }

        // ---------------------------------------------------------------- Dalga formu

        /// <summary>
        /// Sesi tek kanal 8000 Hz 16 bit olarak okur, her kova (1/bucketsPerSecond sn) için en büyük |örnek|/32768 değerini verir.
        /// Ses akışı yoksa boş Peaks döner (hata değil). İptalde ffmpeg öldürülür.
        /// </summary>
        public static Waveform ExtractWaveform(string path, int bucketsPerSecond, CancellationToken ct)
        {
            CheckPath(path);
            if (bucketsPerSecond < 1 || bucketsPerSecond > AudioSampleRate)
                throw new ArgumentOutOfRangeException("bucketsPerSecond", "Saniyedeki kova sayısı 1–" + AudioSampleRate + " olmalı (verilen: " + bucketsPerSecond + "). Zaman çizgisi 100 kullanır.");
            ct.ThrowIfCancellationRequested();

            string cachePath = WaveformCachePath(path, bucketsPerSecond);
            Waveform cached = TryReadWaveform(cachePath, bucketsPerSecond);
            if (cached != null) return cached;

            var peaks = new List<float>();
            if (VideoInfo.ProbeAudioCodec(path) != null)
            {
                string args = "-nostdin -v error -i " + FfmpegProcess.Quote(path) + " -vn -sn -dn -ac 1 -ar "
                    + FfmpegProcess.Inv(AudioSampleRate) + " -f s16le pipe:1";
                // Kova sınırı tam sayı örnek olmayabilir (ör. 8000/300): kova i, [i*8000/B, (i+1)*8000/B) örnekleri kapsar
                long sampleIndex = 0;
                int bucket = 0;
                int peak = 0;
                bool any = false;
                var buffer = new byte[16 * 1024];
                int carry = -1; // tek bayt kalırsa (örnek ikiye bölündüyse) sonraki okumayla birleşir
                using (FfmpegProcess ff = FfmpegProcess.Start(FfmpegLocator.FfmpegPath, args, false, true))
                using (ct.Register(() => ff.Kill()))
                {
                    Stream stdout = ff.Process.StandardOutput.BaseStream;
                    int n;
                    while ((n = stdout.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        int i = 0;
                        while (i < n)
                        {
                            int lo, hi;
                            if (carry >= 0) { lo = carry; hi = buffer[i]; carry = -1; i++; }
                            else if (i + 1 < n) { lo = buffer[i]; hi = buffer[i + 1]; i += 2; }
                            else { carry = buffer[i]; i++; continue; }

                            // küçük-sonlu 16 bit işaretli örnek; |−32768| taşmasın diye int'te mutlak değer
                            int s = (short)(lo | (hi << 8));
                            int a = s < 0 ? -s : s;
                            long end = (long)(bucket + 1) * AudioSampleRate / bucketsPerSecond;
                            if (sampleIndex >= end)
                            {
                                peaks.Add(peak / 32768f);
                                bucket++;
                                peak = 0;
                            }
                            if (a > peak) peak = a;
                            any = true;
                            sampleIndex++;
                        }
                    }
                    if (any) peaks.Add(peak / 32768f);
                    ff.Process.WaitForExit();
                    ct.ThrowIfCancellationRequested();
                    if (ff.Process.ExitCode != 0)
                        throw new InvalidOperationException("ffmpeg sesi okuyamadı (çıkış kodu " + ff.Process.ExitCode + ", " + path + "): " + ff.Stderr.Trim());

                    // G39 ÖLÇÜM: kesik dosyada ffmpeg sesi 0 ile ve stderr'e HİÇ yazmadan erken bitirir. Karşılaştırma görüntüyle değil
                    // ses akışının kendi (kapsayıcıda yazan) süresiyle yapılır: sesi meşru olarak kısa olan klip yanlışlıkla reddedilmesin.
                    // Tolerans 0,5 sn ya da sürenin %5'i (AAC baş/son dolgusu).
                    double? audioSeconds = VideoInfo.ProbeAudioDuration(path);
                    double readSeconds = sampleIndex / (double)AudioSampleRate;
                    if (audioSeconds.HasValue && readSeconds < audioSeconds.Value - Math.Max(0.5, audioSeconds.Value * 0.05))
                        throw new InvalidDataException("Dalga formu eksik çıktı (" + path + "): ses " + readSeconds.ToString("0.0", CultureInfo.InvariantCulture)
                            + " sn okundu, dosyada yazan ses süresi " + audioSeconds.Value.ToString("0.0", CultureInfo.InvariantCulture) + " sn (ffmpeg 0 koduyla çıktı)."
                            + (ff.Stderr.Trim().Length > 0 ? " ffmpeg: " + FrameReadOutcome.TailLines(ff.Stderr, 3) + "." : "")
                            + " İpucu: " + FrameReadOutcome.Hint + ".");
                }
            }

            float[] result = peaks.ToArray();
            WriteAtomically(cachePath, w =>
            {
                w.Write(WaveMagic);
                w.Write(FormatVersion);
                w.Write(bucketsPerSecond);
                w.Write(result.Length);
                foreach (float p in result) w.Write(p);
            });
            return new Waveform { BucketsPerSecond = bucketsPerSecond, Peaks = result };
        }

        private static Waveform TryReadWaveform(string cachePath, int bucketsPerSecond)
        {
            return TryRead(cachePath, r =>
            {
                if (r.ReadInt32() != WaveMagic || r.ReadInt32() != FormatVersion) return null;
                int b = r.ReadInt32(), count = r.ReadInt32();
                if (b != bucketsPerSecond || count < 0 || r.BaseStream.Length != r.BaseStream.Position + 4L * count) return null;
                var peaks = new float[count];
                for (int i = 0; i < count; i++)
                {
                    float p = r.ReadSingle();
                    if (float.IsNaN(p) || p < 0 || p > 1.0001f) return null;
                    peaks[i] = p;
                }
                return new Waveform { BucketsPerSecond = b, Peaks = peaks, FromCache = true };
            });
        }

        /// <summary>
        /// G43: ses dosyasının süresi (ms) — "Medya ekle" ses klibi için. Ses akışı yoksa ya da okunamıyorsa null.
        /// (ffprobe, ses akışının kendi süresi; kapsayıcı süresi değil.)
        /// </summary>
        public static long? ProbeAudioDurationMs(string path)
        {
            CheckPath(path);
            double? seconds = VideoInfo.ProbeAudioDuration(path);
            return seconds.HasValue && seconds.Value > 0 ? (long?)Math.Round(seconds.Value * 1000.0) : null;
        }

        // ---------------------------------------------------------------- Yardımcılar

        private static void CheckPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Video yolu boş olamaz.", "path");
            if (!File.Exists(path)) throw new FileNotFoundException("Video dosyası bulunamadı: " + path, path);
        }

        /// <summary>Kaynak dosyanın anahtarı (16 hex): tam yol + boyut + değişme zamanı + biçim sürümü. Dosya değişirse anahtar da değişir.</summary>
        private static string Key(string path, string kind)
        {
            var fi = new FileInfo(Path.GetFullPath(path));
            string text = fi.FullName.ToLowerInvariant() + "|" + fi.Length.ToString(CultureInfo.InvariantCulture)
                + "|" + fi.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)
                + "|" + kind + "|" + FormatVersion.ToString(CultureInfo.InvariantCulture);
            using (SHA1 sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                var sb = new StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        private static bool ReadFully(Stream s, byte[] buffer)
        {
            int read = 0;
            while (read < buffer.Length)
            {
                int n = s.Read(buffer, read, buffer.Length - read);
                if (n <= 0) return false; // akış bitti (yarım son kare atılır)
                read += n;
            }
            return true;
        }

        /// <summary>Önbellek dosyasını okur; yoksa, kısa/bozuksa ya da okunamıyorsa null (yeniden üretilir).</summary>
        private static T TryRead<T>(string cachePath, Func<BinaryReader, T> read) where T : class
        {
            if (!File.Exists(cachePath)) return null;
            try
            {
                using (var r = new BinaryReader(File.OpenRead(cachePath)))
                    return read(r);
            }
            catch (EndOfStreamException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>Önce .part dosyasına yazar, sonra yerine taşır: yarım dosya önbellekte kalmaz. Yazılamazsa önbelleksiz devam edilir.</summary>
        private static void WriteAtomically(string cachePath, Action<BinaryWriter> write)
        {
            string part = cachePath + "." + Guid.NewGuid().ToString("N") + ".part"; // aynı anda iki yazan çakışmasın
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
                using (var w = new BinaryWriter(File.Create(part))) write(w);
                if (File.Exists(cachePath)) File.Delete(cachePath);
                File.Move(part, cachePath);
            }
            catch (IOException) { DeleteQuietly(part); }
            catch (UnauthorizedAccessException) { DeleteQuietly(part); }
        }

        private static void DeleteQuietly(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
