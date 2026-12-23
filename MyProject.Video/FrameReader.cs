using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;

namespace MyProject.Video
{
    /// <summary>
    /// Videoyu ffmpeg ile kare kare, ham BGRA bayt olarak okur (ffmpeg stdout -> boru -> bu sınıf).
    /// Kareler SABİT kare hızında gelir: değişken kare hızlı (VFR) videoda da n. kare = start + n*Den/Num sn.
    /// G83: kaynak ŞEFFAFSA kareler "önceden çarpılmış" (premultiplied) alfayla gelir: renk kanalları alfa ile çarpılmıştır
    /// (yarı saydam kırmızı = B 0, G 0, R 128, A 128). Alfasız kaynakta baytlar ffmpeg'in verdiği gibidir (A = 255).
    /// </summary>
    public sealed class FrameReader : IDisposable
    {
        private readonly FfmpegProcess _ffmpeg;
        private readonly Stream _stdout;
        private readonly bool _premultiply;   // G83: şeffaf kaynak: her okunan kare önceden çarpılmış alfaya çevrilir
        private bool _disposed;

        // Alfalı kaynağın görünen boyutu (yol + boyut + zaman → bir kez ffprobe): ölçekleme gerekip gerekmediğini bilmek için
        private static readonly ConcurrentDictionary<string, FrameSize> AlphaSizes = new ConcurrentDictionary<string, FrameSize>(StringComparer.OrdinalIgnoreCase);

        public FrameRate Fps { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }

        /// <summary>Bir karenin bayt sayısı: genişlik * yükseklik * 4 (B, G, R, A).</summary>
        public int FrameSizeBytes { get; private set; }

        public long FramesRead { get; private set; }
        public double StartSeconds { get; private set; }

        /// <summary>ffmpeg'in şimdiye kadar yazdığı hata metni.</summary>
        public string LastError { get { return _ffmpeg.Stderr; } }

        /// <summary>Test/tanı için: ffmpeg sürecinin kimliği.</summary>
        public int ProcessId { get { return _ffmpeg.Process.Id; } }

        /// <param name="outWidth">Çıkış kare genişliği (VideoInfo.FitWithin'den, yani görüntü boyutundan verin).</param>
        public FrameReader(string path, int outWidth, int outHeight, FrameRate fps, double startSeconds = 0)
            : this(path, outWidth, outHeight, fps, startSeconds, null, true)
        {
        }

        /// <summary>
        /// Kaynağın renk matrisi zaten biliniyorsa ffprobe çalıştırmaz (önizlemede her atlamada ~50 ms kazanç).
        /// sourceColorSpace: ffprobe'un color_space değeri; null/boş = etiketsiz (BT.709 varsayılır).
        /// Çalışma kopyası hep "bt709" etiketlidir (ImportResult.WorkingInfo.ColorSpace).
        /// </summary>
        public FrameReader(string path, int outWidth, int outHeight, FrameRate fps, double startSeconds, string sourceColorSpace)
            : this(path, outWidth, outHeight, fps, startSeconds, sourceColorSpace, false)
        {
        }

        private FrameReader(string path, int outWidth, int outHeight, FrameRate fps, double startSeconds, string sourceColorSpace, bool probeColorSpace)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Video yolu boş olamaz.", "path");
            if (!File.Exists(path)) throw new FileNotFoundException("Video dosyası bulunamadı: " + path, path);
            if (outWidth < 1 || outHeight < 1)
                throw new ArgumentOutOfRangeException("outWidth", "Çıkış boyutu en az 1x1 olmalı (verilen: " + outWidth + "x" + outHeight + ").");
            if (!fps.IsValid)
                throw new ArgumentException("Kare hızı geçersiz (" + fps + "). Örnek: new FrameRate(30, 1) ya da FrameRate.Parse(\"30000/1001\").", "fps");
            if (startSeconds < 0 || double.IsNaN(startSeconds) || double.IsInfinity(startSeconds))
                throw new ArgumentOutOfRangeException("startSeconds", "Başlangıç saniyesi 0 ya da daha büyük olmalı (verilen: " + startSeconds.ToString(CultureInfo.InvariantCulture) + ").");

            long bytes = (long)outWidth * outHeight * 4;
            if (bytes > int.MaxValue) throw new ArgumentOutOfRangeException("outWidth", "Kare çok büyük: " + outWidth + "x" + outHeight + ".");

            Width = outWidth;
            Height = outHeight;
            Fps = fps;
            StartSeconds = startSeconds;
            FrameSizeBytes = (int)bytes;

            // Kaynak renk matrisi etiketsizse ffmpeg BT.601 varsayar; HD video için BT.709 doğrusu. Etiketliyse etikete güveniriz.
            string decoder = "";
            if (probeColorSpace)
            {
                VideoInfo probe = VideoInfo.ProbeForReading(path);   // renk matrisi + alfa: tek ffprobe
                sourceColorSpace = probe.ColorSpace;
                _premultiply = probe.HasAlpha;
                decoder = MediaImporter.AlphaDecoderArguments(probe, FfmpegCapabilities.HasDecoder);   // alfalı VP8/VP9: "-c:v libvpx…"
            }
            else _premultiply = MediaImporter.IsAlphaWorkingCopy(path);   // ffprobe'suz yol: alfayı çalışma kopyasının adı söyler
            string matrix = string.IsNullOrEmpty(sourceColorSpace) ? ":in_color_matrix=bt709" : "";

            // fps filtresi kareleri sabit aralığa oturtur; scale boyutu verilen boyuta çeker; setsar=1 kare piksel yapar.
            // Döndürmeyi ffmpeg kendiliğinden uygular (-noautorotate KULLANILMAZ), bu yüzden outWidth/outHeight görüntü boyutudur.
            string scale = "scale=" + FfmpegProcess.Inv(outWidth) + ":" + FfmpegProcess.Inv(outHeight) + ":flags=bilinear";
            string filter = "fps=" + fps + "," + scale + matrix + ",setsar=1";
            if (_premultiply && NeedsResize(path, outWidth, outHeight))
            {
                // Şeffaf kareyi DÜZ alfayla küçültmek, saydam piksellerin rengini kenara karıştırır (koyu saçak). Önce renk alfa ile
                // çarpılır, ölçeklenir, geri bölünür; aşağıdaki Premultiply son adımı her zamanki gibi yapar.
                filter = "fps=" + fps + "," + (matrix.Length > 0 ? "scale=in_color_matrix=bt709," : "")
                    + "format=gbrap,premultiply=inplace=1," + scale + ",unpremultiply=inplace=1,setsar=1";
            }

            // -ss girişten ÖNCE: hızlı arama ve kare olarak tam doğru. -nostdin: ffmpeg konsoldan tuş beklemesin.
            string seek = startSeconds > 0
                ? "-ss " + startSeconds.ToString("0.######", CultureInfo.InvariantCulture) + " "
                : "";
            string args = "-nostdin -v error " + seek + decoder + "-i " + FfmpegProcess.Quote(path)
                + " -an -sn -dn -vf " + FfmpegProcess.Quote(filter) + " -f rawvideo -pix_fmt bgra pipe:1";

            _ffmpeg = FfmpegProcess.Start(FfmpegLocator.FfmpegPath, args, false, true);
            // Ham kare akışı: metin okuyucu değil BaseStream
            _stdout = _ffmpeg.Process.StandardOutput.BaseStream;
        }

        private static bool NeedsResize(string path, int width, int height)
        {
            var file = new FileInfo(path);
            string key = file.FullName + "|" + file.Length.ToString(CultureInfo.InvariantCulture) + "|" + file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture);
            FrameSize size = AlphaSizes.GetOrAdd(key, k =>
            {
                VideoInfo info = VideoInfo.Probe(path);
                return new FrameSize(info.DisplayWidth, info.DisplayHeight);
            });
            return size.Width != width || size.Height != height;
        }

        /// <summary>
        /// Düz (straight) alfayı önceden çarpılmışa (premultiplied) çevirir, YERİNDE (yeni tampon yok).
        /// Kural: renk = (renk × alfa + 127) / 255 → renk × alfa / 255'in en yakın tam sayısı. Alfa baytı değişmez.
        /// ffmpeg düz alfa verir; Skia kareyi önceden çarpılmış sayar. Bu adım atlanırsa yarı saydam kenarlar fazla parlak birleşir.
        /// </summary>
        public static void Premultiply(byte[] bgra, int length)
        {
            if (bgra == null) throw new ArgumentNullException("bgra");
            if (length < 0 || length > bgra.Length || length % 4 != 0)
                throw new ArgumentOutOfRangeException("length", "Uzunluk 4'ün katı ve tampondan küçük/eşit olmalı (verilen: " + length + ").");

            for (int i = 0; i < length; i += 4)
            {
                int a = bgra[i + 3];
                if (a == 255) continue;   // opak piksel (çoğunluk): iş yok
                if (a == 0)
                {
                    bgra[i] = 0;
                    bgra[i + 1] = 0;
                    bgra[i + 2] = 0;
                    continue;
                }
                bgra[i] = (byte)((bgra[i] * a + 127) / 255);
                bgra[i + 1] = (byte)((bgra[i + 1] * a + 127) / 255);
                bgra[i + 2] = (byte)((bgra[i + 2] * a + 127) / 255);
            }
        }

        /// <summary>n. karenin saniyesi (başlangıç saniyesi dahil değil: yalnız n * Den / Num).</summary>
        public double TimeOfFrame(long frameIndex)
        {
            return Fps.TimeOfFrame(frameIndex);
        }

        /// <summary>
        /// Tamponu tam bir kareyle doldurur. Akış bittiyse (ya da son kare yarımsa) false döner.
        /// Tamponu ÇAĞIRAN verir ve tekrar kullanır: kare başına new byte[] büyük nesne yığınını parçalar.
        /// false "her şey yolunda bitti" DEMEK DEĞİLDİR: sonra Finish ile ffmpeg'in nasıl bittiğine bakın.
        /// </summary>
        public bool ReadFrame(byte[] buffer)
        {
            if (_disposed) throw new ObjectDisposedException("FrameReader");
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (buffer.Length < FrameSizeBytes)
                throw new ArgumentException("Tampon çok küçük: " + buffer.Length + " bayt, en az " + FrameSizeBytes
                    + " gerekir (" + Width + "x" + Height + "x4).", "buffer");

            // Boru kısmi okuma verebilir; kare dolana kadar döngü
            if (EndOfStream) return false;
            int read = 0;
            while (read < FrameSizeBytes)
            {
                int n;
                try { n = _stdout.Read(buffer, read, FrameSizeBytes - read); }
                catch (IOException) { n = 0; }   // süreç dışarıdan öldürüldüyse boru kopabilir: akış sonu say, Finish nedenini söyler
                if (n <= 0)
                {
                    EndOfStream = true;
                    _partialTailBytes = read;
                    return false;
                }
                read += n;
            }

            if (_premultiply) Premultiply(buffer, FrameSizeBytes);
            FramesRead++;
            return true;
        }

        /// <summary>ReadFrame false döndü: ffmpeg'in çıktısı bitti (normal son, hata ya da süreç öldü — Finish ayırır).</summary>
        public bool EndOfStream { get; private set; }

        private int _partialTailBytes;

        /// <summary>
        /// Akış bittikten SONRA çağrılır: ffmpeg'in çıkmasını bekler ve okumanın sonucunu açıklar (çıkış kodu, okunan kare, stderr).
        /// ffmpeg bozuk/kesik dosyada çoğu zaman 0 ile çıkar; kesikliği yakalamak için expectedFrames verin (TimeMap: süre → kare).
        /// Akış bitmeden çağrılırsa hata: ffmpeg boru dolu diye bekler, WaitForExit kilitlenirdi. Erken bırakmak için Dispose edin.
        /// </summary>
        /// <param name="expectedFrames">Beklenen kare sayısı; bilinmiyorsa -1 (yalnız çıkış kodu ve stderr'e bakılır).</param>
        public FrameReadOutcome Finish(long expectedFrames = -1, int frameTolerance = FrameReadOutcome.DefaultFrameTolerance)
        {
            if (_disposed) throw new ObjectDisposedException("FrameReader");
            if (!EndOfStream)
                throw new InvalidOperationException("Finish yalnız ReadFrame false döndükten sonra çağrılır (" + FramesRead
                    + " kare okundu, akış sürüyor). Okumayı erken bırakmak için Dispose edin.");

            _ffmpeg.Process.WaitForExit(); // parametresiz: asenkron stderr'in bitmesini de bekler
            return new FrameReadOutcome(_ffmpeg.Process.ExitCode, FramesRead, expectedFrames, frameTolerance, _partialTailBytes, _ffmpeg.Stderr);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            try { _stdout.Dispose(); } catch (IOException) { }
            _ffmpeg.Dispose(); // çalışıyorsa öldürür
        }
    }
}
