using System;
using System.Threading;

namespace MyProject.Video
{
    /// <summary>
    /// Ham kare kaynağı (video okuyucu). Sözleşme: kareler BGRA, satır adımı = Width*4, kare hızı SABİT ve rasyonel;
    /// n. kare = StartSeconds + n*Den/Num sn. Tampon ÇAĞIRANDAN gelir ve yeniden kullanılır (kare başına new byte[] yok).
    /// Bugünkü uygulama ffmpeg (FfmpegFrameSource); telefonda Android MediaCodec / iOS AVFoundation yazılır.
    /// Yalnız kendini açan iş parçacığından kullanılır.
    /// </summary>
    public interface IFrameSource : IDisposable
    {
        int Width { get; }
        int Height { get; }
        FrameRate Fps { get; }
        /// <summary>Bir karenin bayt sayısı: Width * Height * 4.</summary>
        int FrameSizeBytes { get; }
        long FramesRead { get; }
        double StartSeconds { get; }
        /// <summary>ReadFrame false döndü (normal son, hata ya da kesik dosya: ayrımı Finish yapar).</summary>
        bool EndOfStream { get; }
        /// <summary>Altyapının şimdiye kadar bildirdiği hata metni (ffmpeg için stderr); yoksa boş.</summary>
        string LastError { get; }

        /// <summary>Tamponu tam bir kareyle doldurur; akış bittiyse false. false "her şey yolunda bitti" DEMEK DEĞİLDİR: Finish'e bakın.</summary>
        bool ReadFrame(byte[] buffer);

        /// <summary>n. karenin saniyesi (başlangıç saniyesi dahil değil: n * Den / Num).</summary>
        double TimeOfFrame(long frameIndex);

        /// <summary>Yalnız ReadFrame false döndükten SONRA: okumanın nasıl bittiğini açıklar (beklenen kare sayısı biliniyorsa kesikliği yakalar).</summary>
        FrameReadOutcome Finish(long expectedFrames = -1, int frameTolerance = FrameReadOutcome.DefaultFrameTolerance);
    }

    /// <summary>Ham kare yazıcısı (video kodlayıcı): BGRA kareler girer, dosya çıkar. Finish çağrılmadan Dispose edilirse yarım dosya silinir.</summary>
    public interface IFrameSink : IDisposable
    {
        int Width { get; }
        int Height { get; }
        FrameRate Fps { get; }
        int FrameSizeBytes { get; }
        long FramesWritten { get; }
        string LastError { get; }

        /// <summary>Uzunluğu tam FrameSizeBytes olan bir kareyi yazar. Altyapı kapanırsa InvalidOperationException.</summary>
        void WriteFrame(byte[] bgra);

        /// <summary>Girişi kapatır, dosyayı tamamlar. Başarısızsa InvalidOperationException (yarım dosya silinir).</summary>
        void Finish();
    }

    /// <summary>Medya dosyasının üstbilgisi (boyut, kare hızı, süre, döndürme…).</summary>
    public interface IMediaProbe
    {
        VideoInfo Probe(string path);
    }

    /// <summary>Kullanıcı videosunu temiz "çalışma kopyasına" çeviren içe aktarıcı (sabit fps, 0° döndürme, SDR bt709…).</summary>
    public interface IMediaImporter
    {
        ImportResult Import(string sourcePath, IProgress<double> progress, CancellationToken ct);
        /// <summary>Bozuk kaynak için hata iletisine eklenen ipucu.</summary>
        string SourceHint { get; }
    }

    /// <summary>
    /// G83: PNG dizisi içe aktarabilen altyapının ek yeteneği (IMediaImporter.Importer bunu da uygularsa kullanılır).
    /// Ayrı arayüz: dizi desteklemeyen altyapılar ve test sahteleri değişmez.
    /// </summary>
    public interface IImageSequenceImporter
    {
        ImportResult ImportSequence(string framePath, FrameRate fps, IProgress<double> progress, CancellationToken ct);
    }

    /// <summary>Medya altyapısının fabrikası: okuyucu, yazıcı, üstbilgi ve içe aktarıcıyı birlikte verir. Değişmez; paylaşılabilir.</summary>
    public interface IMediaBackend
    {
        /// <summary>Altyapının adı (ör. "ffmpeg").</summary>
        string Name { get; }

        /// <param name="sourceColorSpace">Kaynağın renk matrisi (çalışma kopyası için "bt709"); null/boş = etiketsiz.</param>
        IFrameSource OpenReader(string path, int width, int height, FrameRate fps, double startSeconds, string sourceColorSpace);

        IFrameSink OpenWriter(string outputPath, int width, int height, FrameRate fps, string audioSourcePath, EncodeOptions encode);

        IMediaProbe Probe { get; }
        IMediaImporter Importer { get; }
    }
}
