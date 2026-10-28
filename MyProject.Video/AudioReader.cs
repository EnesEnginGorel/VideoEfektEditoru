using System;
using System.Globalization;
using System.IO;

namespace MyProject.Video
{
    /// <summary>
    /// Videonun sesini ffmpeg ile ham PCM olarak okur: 48 kHz, 16 bit işaretli, stereo, araya geçmeli (L R L R ...).
    /// Önizleme sesi içindir (efekt ve Skia bilmez). Dispose ffmpeg'i öldürür; bekleyen Read'i de böylece çözer (iptal).
    /// </summary>
    public sealed class AudioReader : IDisposable
    {
        public const int SampleRate = 48000;
        public const int Channels = 2;
        /// <summary>Bir örnek çerçevesinin (her kanaldan bir örnek) bayt sayısı: 2 kanal × 2 bayt.</summary>
        public const int BytesPerFrame = Channels * 2;

        private readonly FfmpegProcess _ffmpeg;
        private readonly Stream _stdout;
        private bool _disposed;

        public double StartSeconds { get; private set; }

        /// <summary>ffmpeg'in şimdiye kadar yazdığı hata metni.</summary>
        public string LastError { get { return _ffmpeg.Stderr; } }

        /// <summary>Test/tanı için: ffmpeg sürecinin kimliği.</summary>
        public int ProcessId { get { return _ffmpeg.Process.Id; } }

        public AudioReader(string path, double startSeconds)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Video yolu boş olamaz.", "path");
            if (!File.Exists(path)) throw new FileNotFoundException("Video dosyası bulunamadı: " + path, path);
            if (startSeconds < 0 || double.IsNaN(startSeconds) || double.IsInfinity(startSeconds))
                throw new ArgumentOutOfRangeException("startSeconds", "Başlangıç saniyesi 0 ya da daha büyük olmalı (verilen: " + startSeconds.ToString(CultureInfo.InvariantCulture) + ").");
            StartSeconds = startSeconds;

            // -ss girişten ÖNCE: hızlı arama; ses paketlerinin hepsi anahtar olduğundan ffmpeg tam o örneğe kırpar.
            string seek = startSeconds > 0 ? "-ss " + startSeconds.ToString("0.######", CultureInfo.InvariantCulture) + " " : "";
            string args = "-nostdin -v error " + seek + "-i " + FfmpegProcess.Quote(path)
                + " -vn -sn -dn -ac " + Channels + " -ar " + SampleRate + " -f s16le pipe:1";
            _ffmpeg = FfmpegProcess.Start(FfmpegLocator.FfmpegPath, args, false, true);
            _stdout = _ffmpeg.Process.StandardOutput.BaseStream;
        }

        /// <summary>Dosyada en az bir ses akışı var mı (ffprobe). Okunamazsa false: önizleme sessiz sürer.</summary>
        public static bool HasAudioStream(string path)
        {
            try { return File.Exists(path) && VideoInfo.ProbeAudioCodec(path) != null; }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// En çok count bayt okur (çerçeve sınırına yuvarlanmış olmayabilir; çağıran biriktirir). Akış bittiyse 0.
        /// Tamponu çağıran verir ve yeniden kullanır.
        /// </summary>
        public int Read(byte[] buffer, int offset, int count)
        {
            if (_disposed) return 0;
            try { return _stdout.Read(buffer, offset, count); }
            catch (IOException) { return 0; }             // süreç öldürüldü (iptal)
            catch (ObjectDisposedException) { return 0; }
        }

        /// <summary>Başka iş parçacığından iptal: ffmpeg'i öldürür, bekleyen Read 0 döner. Kaynakları okuyan iş parçacığı Dispose eder.</summary>
        public void Cancel()
        {
            _ffmpeg.Kill();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _ffmpeg.Kill();   // önce öldür: başka iş parçacığında bekleyen Read boru kapanınca 0 döner
            try { _stdout.Dispose(); } catch (IOException) { }
            _ffmpeg.Dispose();
        }
    }
}
