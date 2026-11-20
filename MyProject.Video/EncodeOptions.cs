namespace MyProject.Video
{
    /// <summary>
    /// FrameWriter için isteğe bağlı kodlama ayarları (G65). Hepsi varsayılandayken çıktı eski FrameWriter ile bayt bayt aynıdır:
    /// kaynağın sesi aac ise KOPYALANIR, başka biçimse aac 192k'ye kodlanır.
    /// </summary>
    public sealed class EncodeOptions
    {
        /// <summary>x264 kalite sayısı 0–51 (küçük = daha iyi; 18 = görsel olarak kayıpsıza yakın).</summary>
        public int Crf { get; set; } = 18;

        /// <summary>Ses kaynağının hangi saniyesinden başlanacağı (kısmi render: çıktının 0. anı = bu an). 0 = baştan.</summary>
        public double AudioStartSeconds { get; set; }

        /// <summary>Sesten alınacak süre (saniye); null = sonuna kadar.</summary>
        public double? AudioDurationSeconds { get; set; }

        /// <summary>
        /// Ses çıkışına tepe sınırlayıcı (ffmpeg alimiter): sesin tepesi LimiterCeiling'i aşmaz.
        /// Sınırlayıcı sesi süzgeçten geçirdiği için ses her zaman yeniden kodlanır (aac kopyası kullanılmaz).
        /// </summary>
        public bool Limiter { get; set; }

        /// <summary>Sınırlayıcı tavanı (doğrusal genlik): 0.891 ≈ −1 dBFS (20·log10(0.891) = −1.0).</summary>
        public double LimiterCeiling { get; set; } = 0.891;

        /// <summary>true ise kaynak aac olsa bile ses aac 192k'ye yeniden kodlanır (preset çıktısı her zaman aynı ses ayarını taşısın).</summary>
        public bool ForceAudioReencode { get; set; }

        /// <summary>Ses kesilecek mi (başlangıç ya da süre verilmiş)? Kesmek kopyalamayı olanaksız kılar: yeniden kodlanır.</summary>
        public bool AudioIsCut { get { return AudioStartSeconds > 0 || AudioDurationSeconds.HasValue; } }
    }
}
