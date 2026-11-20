using System;
using System.IO;

namespace MyProject.Video
{
    /// <summary>
    /// Ham BGRA kareleri ffmpeg'e boruyla verip H.264 mp4 üretir. Renkler açıkça BT.709 olarak dönüştürülür ve etiketlenir.
    /// Finish çağrılmadan Dispose edilirse (iptal/hata) yarım çıktı dosyası silinir.
    /// </summary>
    public sealed class FrameWriter : IDisposable
    {
        private readonly FfmpegProcess _ffmpeg;
        private readonly Stream _stdin;
        private readonly string _outputPath;
        private bool _finished;
        private bool _disposed;

        /// <summary>Yalnız test için: true ise UseStdinWithoutBom çağrılmaz (BOM yedeğini sınamak için).</summary>
        internal static bool SkipStdinBomFix;

        public int Width { get; private set; }
        public int Height { get; private set; }
        public FrameRate Fps { get; private set; }
        public int FrameSizeBytes { get; private set; }
        public long FramesWritten { get; private set; }

        public string LastError { get { return _ffmpeg.Stderr; } }

        public FrameWriter(string outputPath, int width, int height, FrameRate fps, string audioSourcePath = null, int crf = 18)
            : this(outputPath, width, height, fps, audioSourcePath, new EncodeOptions { Crf = crf })
        {
        }

        /// <summary>G65: kodlama ayarlı kurucu (ses kesme, sınırlayıcı, yeniden kodlama zorlaması). Varsayılan ayarlar eski çıktıyı bayt bayt korur.</summary>
        public FrameWriter(string outputPath, int width, int height, FrameRate fps, string audioSourcePath, EncodeOptions encode)
        {
            if (encode == null) encode = new EncodeOptions();
            int crf = encode.Crf;
            if (string.IsNullOrWhiteSpace(outputPath)) throw new ArgumentException("Çıktı yolu boş olamaz.", "outputPath");
            if (width < 2 || height < 2 || width % 2 != 0 || height % 2 != 0)
                throw new ArgumentException("Genişlik ve yükseklik çift sayı olmalı (libx264 + yuv420p tek sayı kabul etmez). Verilen: "
                    + width + "x" + height + ". Bunu mu demek istediniz: " + Math.Max(2, width / 2 * 2) + "x" + Math.Max(2, height / 2 * 2) + "? (VideoInfo.FitWithin hep çift boyut verir)");
            if (!fps.IsValid)
                throw new ArgumentException("Kare hızı geçersiz (" + fps + "). Örnek: new FrameRate(30, 1) ya da FrameRate.Parse(\"30000/1001\").", "fps");
            if (crf < 0 || crf > 51)
                throw new ArgumentOutOfRangeException("crf", "crf 0 ile 51 arasında olmalı (0 = kayıpsız, 18 = görsel olarak kayıpsıza yakın, 23 = varsayılan x264, 51 = en kötü). Verilen: " + crf);
            if (audioSourcePath != null && !File.Exists(audioSourcePath))
                throw new FileNotFoundException("Ses kaynağı dosyası bulunamadı: " + audioSourcePath, audioSourcePath);

            long bytes = (long)width * height * 4;
            if (bytes > int.MaxValue) throw new ArgumentOutOfRangeException("width", "Kare çok büyük: " + width + "x" + height + ".");

            _outputPath = outputPath;
            Width = width;
            Height = height;
            Fps = fps;
            FrameSizeBytes = (int)bytes;

            string directory = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            // Ses: kaynağın sesi aac ise kopyala (yeniden kodlama yok, kalite kaybı yok), değilse aac'ye kodla
            string audioInput = "";
            string audioOptions = "";
            if (audioSourcePath != null)
            {
                string codec = VideoInfo.ProbeAudioCodec(audioSourcePath);
                if (codec != null)
                {
                    // Kesme (-ss/-t) giriş seçeneğidir: -i'den ÖNCE yazılır. Kesilen ya da süzülen ses kopyalanamaz, yeniden kodlanır.
                    string cut = "";
                    if (encode.AudioStartSeconds > 0) cut += " -ss " + encode.AudioStartSeconds.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
                    if (encode.AudioDurationSeconds.HasValue) cut += " -t " + encode.AudioDurationSeconds.Value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
                    bool copy = codec == "aac" && !encode.AudioIsCut && !encode.Limiter && !encode.ForceAudioReencode;
                    // alimiter: tepe tavanı; level=false = otomatik kazanç YOK (varsayılanı sesi yükseltir). Lookahead'i kendi hizalar.
                    string limiter = encode.Limiter
                        ? " -af alimiter=limit=" + encode.LimiterCeiling.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + ":level=false"
                        : "";
                    audioInput = cut + " -i " + FfmpegProcess.Quote(audioSourcePath);
                    audioOptions = " -map 0:v -map 1:a? " + (copy ? "-c:a copy" : "-c:a aac -b:a 192k" + limiter) + " -shortest";
                }
            }

            // RENK KAYMASI: ffmpeg RGB->YUV'da etiketsiz kalırsa BT.601 matrisi kullanır, oynatıcılar HD videoyu BT.709 sanır
            // ve renkler kayar. Bu yüzden dönüşümü scale filtresinde AÇIKÇA BT.709 / TV aralığı yapıp çıktıyı da öyle etiketliyoruz.
            // setparams: ffmpeg 8'de kare özellikleri kodlayıcı seçeneklerini ezer; scale yalnız matrisi etiketler,
            // primaries/trc "bilinmiyor" kalırdı. Üçünü de kareye açıkça yazıyoruz.
            string filter = "scale=out_color_matrix=bt709:out_range=tv:flags=bicubic+accurate_rnd,format=yuv420p,"
                + "setparams=colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv";

            // BOM YEDEĞİ: UseStdinWithoutBom WinForms'ta (konsolsuz uygulama) IOException yüzünden uygulanamayabilir.
            // O zaman .NET stdin yazıcısını Console.InputEncoding ile kurar; bu kodlama BOM'lu UTF-8 ise (makinede
            // "Beta: UTF-8" açıksa böyle olur) Process.Start akışın başına 3 bayt BOM yazar ve tüm kareler 3 bayt kayar.
            // Kodlamanın önsözü (preamble) kaç bayt ise ffmpeg'e girişten önce "-skip_initial_bytes" ile o kadar baytı atlatırız.
            if (!SkipStdinBomFix) FfmpegProcess.UseStdinWithoutBom();
            int preamble = 0;
            try { preamble = Console.InputEncoding.GetPreamble().Length; }
            catch (IOException) { }
            string skip = preamble > 0 ? " -skip_initial_bytes " + FfmpegProcess.Inv(preamble) : "";

            string args = "-v error -y -f rawvideo -pix_fmt bgra -s " + FfmpegProcess.Inv(width) + "x" + FfmpegProcess.Inv(height)
                + " -r " + fps + skip + " -i pipe:0" + audioInput + audioOptions
                + " -vf " + FfmpegProcess.Quote(filter)
                + " -c:v libx264 -preset medium -crf " + FfmpegProcess.Inv(crf) + " -pix_fmt yuv420p"
                + " -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv "
                + FfmpegProcess.Quote(outputPath);

            _ffmpeg =FfmpegProcess.Start(FfmpegLocator.FfmpegPath, args, true, false);
            // Ham kareler StandardInput (metin yazıcı) değil BaseStream'den yazılır
            _stdin = _ffmpeg.Process.StandardInput.BaseStream;
        }

        /// <summary>Bir kareyi yazar. Uzunluk tam genişlik*yükseklik*4 olmalı.</summary>
        public void WriteFrame(byte[] bgra)
        {
            if (_disposed || _finished) throw new ObjectDisposedException("FrameWriter");
            if (bgra == null) throw new ArgumentNullException("bgra");
            if (bgra.Length != FrameSizeBytes)
                throw new ArgumentException("Kare boyutu yanlış: " + bgra.Length + " bayt verildi, " + FrameSizeBytes
                    + " bekleniyordu (" + Width + "x" + Height + "x4 BGRA).", "bgra");

            try
            {
                _stdin.Write(bgra, 0, bgra.Length);
            }
            catch (IOException ex)
            {
                // ffmpeg beklenmedik şekilde kapandıysa boru kopar; asıl neden ffmpeg'in stderr'indedir
                throw new InvalidOperationException("ffmpeg kareyi alırken kapandı (" + FramesWritten + ". karede): " + _ffmpeg.Stderr.Trim(), ex);
            }
            FramesWritten++;
        }

        /// <summary>Girişi kapatır, ffmpeg bitene kadar bekler. Çıkış kodu 0 değilse hata fırlatır (yarım dosya silinir).</summary>
        public void Finish()
        {
            if (_finished) return;
            if (_disposed) throw new ObjectDisposedException("FrameWriter");

            try { _ffmpeg.Process.StandardInput.Close(); }
            catch (IOException) { /* ffmpeg zaten ölmüş olabilir; çıkış kodu aşağıda bakılır */ }

            _ffmpeg.Process.WaitForExit(); // asenkron stderr'in bitmesini de bekler
            if (_ffmpeg.Process.ExitCode != 0)
                throw new InvalidOperationException("ffmpeg videoyu yazamadı (çıkış kodu " + _ffmpeg.Process.ExitCode + "): " + _ffmpeg.Stderr.Trim());

            _finished = true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            bool complete = _finished;
            // İptalde önce öldür: giriş önce kapanırsa ffmpeg kalan kareleri bitirip dosyayı tamamlamaya çalışır
            if (!complete) _ffmpeg.Kill();
            try { _stdin.Dispose(); } catch (IOException) { }
            _ffmpeg.Dispose(); // bitmesini bekler (dosya kilidi açılsın)

            if (!complete) DeletePartialOutput();
        }

        private void DeletePartialOutput()
        {
            try
            {
                if (File.Exists(_outputPath)) File.Delete(_outputPath);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
