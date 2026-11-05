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
        private long _bytesRead;
        private readonly string _path;

        public double StartSeconds { get; private set; }

        /// <summary>ffmpeg'in şimdiye kadar yazdığı hata metni.</summary>
        public string LastError { get { return _ffmpeg.Stderr; } }

        /// <summary>Test/tanı için: ffmpeg sürecinin kimliği.</summary>
        public int ProcessId { get { return _ffmpeg.Process.Id; } }

        private readonly double _tempo = 1.0;

        /// <summary>Okumayı hızlandırma çarpanı (1 = olduğu gibi). Perde korunur (atempo).</summary>
        public double Tempo { get { return _tempo; } }

        public AudioReader(string path, double startSeconds) : this(path, startSeconds, 1.0)
        {
        }

        /// <summary>
        /// tempo ≠ 1 ise ses ffmpeg'in <c>atempo</c> süzgeciyle hızlandırılır/yavaşlatılır: tempo 2 = iki kat hızlı ve yarı süre, AMA perde (ton) aynı kalır
        /// (atempo sesi küçük parçalara bölüp üst üste bindirerek uzatır/kısaltır; yeniden örnekleme yapmaz). startSeconds KAYNAK dosyadaki yerdir.
        /// Tek atempo 0,5–2 arasını kabul eder; dışı zincirlenir (4 kat = atempo=2,atempo=2).
        /// </summary>
        public AudioReader(string path, double startSeconds, double tempo)
        {
            if (tempo <= 0 || double.IsNaN(tempo) || double.IsInfinity(tempo))
                throw new ArgumentOutOfRangeException("tempo", "Hız çarpanı 0'dan büyük olmalı (verilen: " + tempo.ToString(CultureInfo.InvariantCulture) + ").");
            _tempo = tempo;
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Video yolu boş olamaz.", "path");
            if (!File.Exists(path)) throw new FileNotFoundException("Video dosyası bulunamadı: " + path, path);
            if (startSeconds < 0 || double.IsNaN(startSeconds) || double.IsInfinity(startSeconds))
                throw new ArgumentOutOfRangeException("startSeconds", "Başlangıç saniyesi 0 ya da daha büyük olmalı (verilen: " + startSeconds.ToString(CultureInfo.InvariantCulture) + ").");
            StartSeconds = startSeconds;
            _path = path;

            // -ss girişten ÖNCE: hızlı arama; ses paketlerinin hepsi anahtar olduğundan ffmpeg tam o örneğe kırpar.
            string seek = startSeconds > 0 ? "-ss " + startSeconds.ToString("0.######", CultureInfo.InvariantCulture) + " " : "";
            string args = "-nostdin -v error " + seek + "-i " + FfmpegProcess.Quote(path)
                + " -vn -sn -dn" + TempoFilter(tempo) + " -ac " + Channels + " -ar " + SampleRate + " -f s16le pipe:1";
            _ffmpeg = FfmpegProcess.Start(FfmpegLocator.FfmpegPath, args, false, true);
            _stdout = _ffmpeg.Process.StandardOutput.BaseStream;
        }

        /// <summary>tempo → ffmpeg süzgeç argümanı (" -af atempo=2,atempo=1.5"); tempo 1 ise boş (eski komut satırı aynen).</summary>
        internal static string TempoFilter(double tempo)
        {
            if (Math.Abs(tempo - 1.0) < 1e-9) return "";
            var parts = new System.Collections.Generic.List<string>();
            double t = tempo;
            while (t > 2.0) { parts.Add("atempo=2"); t /= 2.0; }       // tek atempo en çok 2
            while (t < 0.5) { parts.Add("atempo=0.5"); t *= 2.0; }     // ve en az 0,5
            parts.Add("atempo=" + t.ToString("0.#########", CultureInfo.InvariantCulture));
            return " -af " + string.Join(",", parts);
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
            try
            {
                int n = _stdout.Read(buffer, offset, count);
                if (n > 0) _bytesRead += n;
                return n;
            }
            catch (IOException) { return 0; }             // süreç öldürüldü (iptal)
            catch (ObjectDisposedException) { return 0; }
        }

        /// <summary>
        /// Read 0 döndükten (akış bittikten) SONRA, iptal edilmediyse çağrılır: ffmpeg'in nasıl bittiğine bakar (G39).
        /// Sorun yoksa null; ffmpeg hata koduyla çıktıysa ya da kod çözme hatası yazdıysa Türkçe açıklama.
        /// ffmpeg timeoutMs içinde çıkmazsa karar verilemez: null.
        /// </summary>
        public string FinishProblem(int timeoutMs = 2000)
        {
            if (_disposed) return null;
            if (!_ffmpeg.Process.WaitForExit(timeoutMs)) return null;
            _ffmpeg.Process.WaitForExit(); // parametresiz: asenkron stderr'in bitmesini de bekler
            int code = _ffmpeg.Process.ExitCode;
            string tail = FrameReadOutcome.TailLines(_ffmpeg.Stderr, 3);
            if (code != 0)
                return "Ses okunurken ffmpeg yarıda kesildi (çıkış kodu " + code + ")." + (tail.Length > 0 ? " ffmpeg: " + tail : "");
            if (tail.Length > 0)
                return "Ses okunurken ffmpeg kod çözme hatası yazdı; ses erken bitmiş ya da bozuk olabilir. ffmpeg: " + tail;

            // ÖLÇÜM (G39): kesik dosyada ffmpeg sesi 0 ile ve stderr'e yazmadan erken bitirir: okunan süreyi dosyada yazan ses süresiyle kıyasla
            double? total;
            try { total = VideoInfo.ProbeAudioDuration(_path); }
            catch (InvalidDataException) { return null; }
            double read = _bytesRead / (double)(BytesPerFrame * SampleRate);
            double expected = total.HasValue ? (total.Value - StartSeconds) / _tempo : 0;   // hızlandırılmış okumada çıkış süresi 1/tempo
            if (expected > 0 && read < expected - Math.Max(0.5, expected * 0.05))
                return "Ses erken bitti: " + read.ToString("0.0", CultureInfo.InvariantCulture) + " sn okundu, beklenen "
                    + expected.ToString("0.0", CultureInfo.InvariantCulture) + " sn (ffmpeg 0 koduyla çıktı); video dosyası kesik olabilir.";
            return null;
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
