using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using MyProject.Video;
using SkiaSharp;

namespace MyProject.Engine.Render
{
    public sealed class RenderFrameResult
    {
        public bool Ok { get { return Errors.Count == 0; } }
        public List<EngineError> Errors { get; } = new List<EngineError>();
        /// <summary>Render'ı durdurmayan ama bildirilen efekt hataları (ör. bilinmeyen efekt).</summary>
        public List<EngineError> PrepareErrors { get; } = new List<EngineError>();
        /// <summary>G67: çizimi durdurmayan hazırlık uyarıları (ör. MODULATOR_NO_ANALYSIS: modülatör analiz bulamadı, sinyal 0). Dışa aktarmadaki ExportResult.Warnings ile aynı kaynak.</summary>
        public List<EngineError> Warnings { get; } = new List<EngineError>();
        public long FrameIndex { get; internal set; }
        public int Width { get; internal set; }
        public int Height { get; internal set; }
    }

    public sealed class ExportOptions
    {
        public string OutputPath { get; set; }
        /// <summary>Verilirse çıktı yüksekliği bunu aşmaz (çift sayıya yuvarlanır); büyütmez.</summary>
        public int? MaxHeight { get; set; }
        public bool IncludeAudio { get; set; } = true;
        public int Crf { get; set; } = 18;
        /// <summary>Çizim arka ucu. Varsayılan Cpu: vfxcli, MCP ve sandbox'lar değişmeden CPU'da, bayt bayt belirlenimli çizer. Arayüz Auto verir.</summary>
        public RenderBackend Backend { get; set; } = RenderBackend.Cpu;
        /// <summary>Ses karıştırıcının kaynağı (G42). Varsayılan null = ffmpeg (FfmpegAudioSource); testte sentetik kaynak verilebilir.</summary>
        public MyProject.Engine.Audio.IAudioSource AudioSource { get; set; }
        /// <summary>
        /// C58 kısmi render: yalnız [FromMs, ToMs) aralığı yazılır (proje zamanı, tamsayı ms). İkisi de null = eski davranış (bayt bayt aynı).
        /// FromMs yoksa 0, ToMs yoksa sona kadar. Kare indeksi/efekt zamanı/tohum PROJE zamanından sürer; ses de aynı aralıktan kesilir.
        /// </summary>
        public long? FromMs { get; set; }
        public long? ToMs { get; set; }
        /// <summary>
        /// Tanı/test: yazılan HER karenin (kare numarası PROJE zamanından, ham BGRA tampon) hemen önce çağrılır; tampon yeniden kullanılır, çağıran kopyalamalı/özetlemelidir.
        /// Kısmi render'ın karesinin tam render'ın aynı numaralı karesiyle bayt bayt aynı olduğu böyle sınanır. Varsayılan null = maliyet yok.
        /// </summary>
        public Action<long, byte[]> FrameTap { get; set; }
        /// <summary>C59: ses çıkışına tepe sınırlayıcı (alimiter, −1 dBFS). Varsayılan false: eski çıktı bayt bayt aynı.</summary>
        public bool Limiter { get; set; }
        /// <summary>C59: kaynak sesi aac olsa bile aac 192k'ye yeniden kodla (preset çıktıları için).</summary>
        public bool ForceAudioReencode { get; set; }
        /// <summary>Kare okuyucu/yazıcı altyapısı (T1). Varsayılan null = MediaBackends.Default (ffmpeg); telefon ya da test başka altyapı verir.</summary>
        public IMediaBackend Media { get; set; }
    }

    public sealed class ExportResult
    {
        public bool Ok { get { return Errors.Count == 0; } }
        public List<EngineError> Errors { get; } = new List<EngineError>();
        public List<EngineError> PrepareErrors { get; } = new List<EngineError>();
        /// <summary>Dışa aktarmayı durdurmayan sorunlar (ör. MEDIA_DECODE_WARNING: kaynakta kod çözme hatası, kareler tam).</summary>
        public List<EngineError> Warnings { get; } = new List<EngineError>();
        public long FramesWritten { get; internal set; }
        /// <summary>Kaynak okumanın sonucu (çıkış kodu, okunan/beklenen kare, stderr özeti); okuma bitmeden durduysa null.</summary>
        public FrameReadOutcome ReadOutcome { get; internal set; }
        public TimeSpan Elapsed { get; internal set; }
        public double FramesPerSecond { get; internal set; }
        /// <summary>Çizimin gerçekte hangi arka uçla yapıldığı: "CPU", "CPU (neden)" ya da "GPU: Intel(R) UHD Graphics". GPU karede düştüyse nedeni de yazar.</summary>
        public string BackendInfo { get; internal set; }
    }

    /// <summary>Belgeden tek kare (PNG) ya da tam video (mp4) üreten üst düzey yardımcılar. Her çağrı kendi Renderer'ını kurar ve bırakır.</summary>
    public static partial class RenderService
    {
        /// <summary>Medya boyutunu maxHeight'a sığdırır: oran korunur, büyütmez, sonuç çift sayıdır (VideoInfo.FitWithin ile aynı kural).</summary>
        public static FrameSize FitHeight(int width, int height, int? maxHeight)
        {
            int w = RoundToEven(width), h = RoundToEven(height);
            if (!maxHeight.HasValue || maxHeight.Value >= h) return new FrameSize(w, h);
            int limit = Math.Max(2, maxHeight.Value);
            double scale = (double)limit / h;
            int nw = RoundToEven(w * scale);
            int nh = RoundToEven(h * scale);
            if (nh > limit && nh > 2) nh -= 2;
            return new FrameSize(nw, nh);
        }

        private static int RoundToEven(double value)
        {
            int even = (int)(Math.Round(value / 2.0, MidpointRounding.AwayFromZero) * 2.0);
            return even < 2 ? 2 : even;
        }

        private static bool CheckMedia(ProjectDocument doc, List<EngineError> errors)
        {
            if (doc.Media == null)
            {
                errors.Add(new EngineError(ErrorCodes.NoMedia, Msg.T("engine.export.theProjectHasNoVideo", "Projede video yok."), Msg.T("engine.export.firstRunSetmediaOpeningAProject", "önce setMedia komutunu verin (vfxcli new ile proje açmak bunu kendiliğinden yapar)"), "media"));
                return false;
            }
            if (!File.Exists(doc.Media.Path))
            {
                errors.Add(new EngineError(ErrorCodes.NotFound, Msg.T("engine.export.videoFileNotFound", "Video dosyası bulunamadı: {0}", doc.Media.Path),
                    Msg.T("engine.export.theFileMayHaveBeenMoved", "dosya taşınmış ya da silinmiş olabilir; videoyu yeniden içe aktarıp setMedia ile yolunu güncelleyin"), "media.path"));
                return false;
            }
            return true;
        }

        /// <summary>Belgenin atMs anındaki karesini efektlerle işleyip PNG yazar (önizleme ile çıktı aynı Renderer'dan geçer).</summary>
        public static RenderFrameResult RenderFrameToPng(ProjectDocument doc, IEffectSource effects, long atMs, string pngPath, int? maxHeight = null, IMediaBackend media = null)
        {
            return RenderFrameCore(doc, effects, atMs, pngPath, maxHeight, null, media);
        }

        /// <summary>
        /// RenderFrameToPng ile AYNI yol; frameSink verilirse PNG yazılmaz, bitmiş BGRA kare (tampon, genişlik, yükseklik) ona verilir.
        /// Tampon yalnız çağrı süresince geçerlidir (contact-sheet kareyi hemen kopyalar/çizer).
        /// </summary>
        internal static RenderFrameResult RenderFrameCore(ProjectDocument doc, IEffectSource effects, long atMs, string pngPath, int? maxHeight, Action<byte[], int, int> frameSink, IMediaBackend media = null)
        {
            // Basit olmayan belge (çok klip, görsel, dönüşüm, kamera…) Compositor ile çizilir; basit belge eski yoldan (bayt bayt aynı çıktı)
            if (UsesCompositor(doc)) return RenderComposedFrameToPng(doc, effects, atMs, pngPath, maxHeight, frameSink, media);

            var result = new RenderFrameResult();
            if (!CheckMedia(doc, result.Errors)) return result;
            if (atMs < 0 || atMs >= doc.Media.DurationMs)
            {
                result.Errors.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.export.atmsIsOutsideTheVideoLength", "atMs {0} video süresinin dışında.", atMs),
                    Msg.T("engine.export.validRange0Ms", "geçerli aralık 0..{0} ms", (doc.Media.DurationMs - 1)), "atMs"));
                return result;
            }

            FrameRate fps;
            if (!FrameRate.TryParse(doc.Fps, out fps) || !fps.IsValid)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.clipTime.couldNotReadTheFrameRate", "Belgedeki kare hızı anlaşılamadı: \"{0}\".", doc.Fps), Msg.T("engine.clipTime.giveItAsAFraction30", "kesir olarak verin: \"30/1\""), "fps"));
                return result;
            }

            FrameSize size = FitHeight(doc.Media.Width, doc.Media.Height, maxHeight);
            long frame = FrameGrid.FrameWithin(fps, atMs, doc.Media.DurationMs);
            result.FrameIndex = frame;
            result.Width = size.Width;
            result.Height = size.Height;

            using (var renderer = new Renderer(effects))
            {
                RenderPrepareResult prep = renderer.Prepare(doc);
                result.PrepareErrors.AddRange(prep.Errors);
                if (!prep.Fps.IsValid) { result.Errors.AddRange(prep.Errors); return result; }

                byte[] inBuf = new byte[size.Width * size.Height * 4];
                byte[] outBuf = new byte[inBuf.Length];
                // Çalışma kopyası bt709 etiketlidir: ffprobe çalıştırmaya gerek yok
                using (var reader = (media ?? MediaBackends.Default).OpenReader(doc.Media.Path, size.Width, size.Height, fps, TimeMap.MsOfFrame(fps, frame) / 1000.0, "bt709"))
                {
                    if (!reader.ReadFrame(inBuf))
                    {
                        // Akış bitti: ffmpeg'in nasıl bittiğine bak. Hata yazdıysa ya da öldüyse dosya bozuktur.
                        // ÖLÇÜM (G39): kesik dosyada kopuk bölgeye -ss ile atlanınca ffmpeg HİÇ hata yazmadan 0 ile çıkar; an belgedeki
                        // sürenin son 3 karesinden önceyse dosya belgede yazandan kısadır = kesik. Son 3 kare: süre yuvarlaması, hata sayılmaz.
                        FrameReadOutcome read = reader.Finish();
                        long lastFrames = TimeMap.FrameAtMs(fps, doc.Media.DurationMs) - 3;
                        if (read.Failed || read.HasDecodeErrors || frame < lastFrames)
                            result.Errors.Add(new EngineError(ErrorCodes.MediaDecodeFailed, read.Failed || read.HasDecodeErrors
                                    ? Msg.T("engine.export.couldNotReadTheFrameBecause", "Kare okunamadı ({0} ms): {1}", atMs, read.Describe())
                                    : Msg.T("engine.export.couldNotReadTheFrameTruncated", "Kare okunamadı ({0} ms): ffmpeg bu anda kare vermedi; video dosyası belgede yazan süreden ({1} ms) kısa, kesik olabilir.", atMs, doc.Media.DurationMs),
                                VideoMessages.ReadHint, "media.path"));
                        else
                            result.Errors.Add(new EngineError(ErrorCodes.RenderFailed, Msg.T("engine.export.couldNotReadTheFrameMs", "Kare okunamadı ({0} ms): ffmpeg bu anda kare vermedi.", atMs),
                                Msg.T("engine.export.pickAnAtmsWithinTheVideo", "atMs değerini videonun süresi içinde seçin"), "atMs"));
                        return result;
                    }
                }

                renderer.RenderFrame(inBuf, outBuf, size.Width, size.Height, frame);
                if (frameSink != null) frameSink(outBuf, size.Width, size.Height);
                else WritePng(outBuf, size.Width, size.Height, pngPath);
            }
            return result;
        }

        public static void WritePng(byte[] bgra, int width, int height, string pngPath)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(pngPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using (var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                int rowBytes = width * 4;
                IntPtr dst = bmp.GetPixels();
                for (int y = 0; y < height; y++)
                    Marshal.Copy(bgra, y * rowBytes, dst + y * bmp.RowBytes, rowBytes);

                using (SKPixmap pixmap = bmp.PeekPixels())
                using (SKImage image = SKImage.FromPixels(pixmap))
                using (SKData data = image.Encode(SKEncodedImageFormat.Png, 100))
                using (FileStream fs = File.Create(pngPath))
                {
                    data.SaveTo(fs);
                }
            }
        }

        /// <summary>
        /// Videoyu baştan sona efektlerle işleyip mp4 yazar. İptalde OperationCanceledException fırlatır (yarım dosya silinir,
        /// ffmpeg süreçleri kapanır). Belgede efekt hatası varsa HİÇ başlamaz: çıktıda bozuk efekt sessizce eksik kalmasın.
        /// Kaynak okunamazsa (ffmpeg çıkış kodu ≠ 0 ya da beklenenden 2'den fazla kare eksik) MEDIA_DECODE_FAILED, çıktı dosyası yok;
        /// kareler tam ama ffmpeg kod çözme hatası yazdıysa başarılı + Warnings'te MEDIA_DECODE_WARNING.
        /// </summary>
        public static ExportResult Export(ProjectDocument doc, IEffectSource effects, ExportOptions opt, IProgress<double> progress, CancellationToken ct)
        {
            var result = new ExportResult();
            if (opt == null || string.IsNullOrWhiteSpace(opt.OutputPath))
            {
                result.Errors.Add(new EngineError(ErrorCodes.MissingArg, Msg.T("engine.export.noOutputPathWasGiven", "Çıktı yolu verilmedi."), Msg.T("engine.export.exportoptionsOutputpathEGCVideo", "ExportOptions.OutputPath (ör. C:\\video\\cikti.mp4)"), "outputPath"));
                return result;
            }
            if (!ExportPresets.CheckCrf(opt.Crf, result.Errors)) return result;   // FrameWriter'ın istisnası yerine anlaşılır hata
            if (UsesCompositor(doc)) return ExportComposed(doc, effects, opt, progress, ct);
            if (!CheckMedia(doc, result.Errors)) return result;

            FrameRate fps;
            if (!FrameRate.TryParse(doc.Fps, out fps) || !fps.IsValid)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.clipTime.couldNotReadTheFrameRate", "Belgedeki kare hızı anlaşılamadı: \"{0}\".", doc.Fps), Msg.T("engine.clipTime.giveItAsAFraction30", "kesir olarak verin: \"30/1\""), "fps"));
                return result;
            }

            var sw = Stopwatch.StartNew();
            using (var renderer = new Renderer(effects, opt.Backend))
            {
                result.BackendInfo = renderer.BackendInfo;
                RenderPrepareResult prep = renderer.Prepare(doc);
                if (!prep.Ok)
                {
                    result.PrepareErrors.AddRange(prep.Errors);
                    result.Errors.Add(new EngineError(ErrorCodes.RenderFailed, Msg.T("engine.export.exportWasNotDoneBecauseOf2", "Projedeki {0} efekt hatası yüzünden dışa aktarma yapılmadı.", prep.Errors.Count),
                        Msg.T("engine.export.fixTheEffectErrorsFirstPrepareerrors", "önce efekt hatalarını düzeltin (PrepareErrors listesi)"), "tracks"));
                    return result;
                }

                FrameSize size = FitHeight(doc.Media.Width, doc.Media.Height, opt.MaxHeight);
                long fullFrames = Math.Max(1, TimeMap.FrameAtMs(fps, doc.Media.DurationMs));
                ExportRange range;
                if (!ResolveRange(fps, doc.Media.DurationMs, fullFrames, opt, result, out range)) return result;
                long expected = range.FrameCount;   // kısmi renderda yazılacak kare sayısı (tam renderda eski değer)
                string audio = opt.IncludeAudio ? doc.Media.Path : null;
                var encode = new EncodeOptions { Crf = opt.Crf, Limiter = opt.Limiter, ForceAudioReencode = opt.ForceAudioReencode };

                // G42: basit projede de iz/klip ses ayarı (düzey, sessiz, solo, sönme) varsa kaynağı KOPYALAMAK onları yok sayardı: karıştırıcı devreye girer.
                // Ayar yoksa eski yol aynen (kaynağın sesi bayt bayt kopyalanır).
                string mixedWav = null;
                if (opt.IncludeAudio && AudioNeedsMixer(doc))
                {
                    long durationMs = Timeline.ProjectDurationMs(doc);
                    mixedWav = MixAudioToTemp(doc, opt, fps, range, durationMs, progress == null ? null : new ScaledProgress(progress, 0.0, 0.1), ct, result);
                    audio = mixedWav;   // null = karıştırılacak ses yok / yazılamadı: sessiz çıktı (+ uyarı)
                    if (mixedWav != null && progress != null) progress = new ScaledProgress(progress, 0.1, 0.9);
                }
                else if (audio != null && range.Partial)
                {
                    // Kaynağın sesi doğrudan kullanılıyor: çıktının 0. anı = ilk karenin anı olacak şekilde ffmpeg'e kestir
                    encode.AudioStartSeconds = AudioStartSeconds(fps, range.FirstFrame);
                    encode.AudioDurationSeconds = (double)(range.FrameCount * fps.Den) / fps.Num;
                }

                // İki tampon döngüden ÖNCE bir kez ayrılır (1080p kare 8,3 MB; kare başına ayırmak büyük nesne yığınını parçalar)
                byte[] inBuf = new byte[size.Width * size.Height * 4];
                byte[] outBuf = new byte[inBuf.Length];

                IMediaBackend mediaBackend = opt.Media ?? MediaBackends.Default;
                using (var audioTemp = new TempFileGuard(mixedWav))
                using (var reader = mediaBackend.OpenReader(doc.Media.Path, size.Width, size.Height, fps, range.Partial ? AudioStartSeconds(fps, range.FirstFrame) : 0, "bt709"))
                using (var writer = mediaBackend.OpenWriter(opt.OutputPath, size.Width, size.Height, fps, audio, encode))
                {
                    long written = 0;
                    double lastReported = -1;
                    long lastReportTicks = -1;
                    if (progress != null) { progress.Report(0.0); lastReported = 0.0; lastReportTicks = sw.ElapsedTicks; }

                    // Tam renderda akış bitene kadar (eski davranış); kısmi renderda FrameCount kare yazılınca durur
                    while (!range.Partial || written < range.FrameCount)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (!reader.ReadFrame(inBuf)) break;
                        // Efekt zamanı PROJE zamanındandır: kısmi render'ın karesi, tam render'ın aynı numaralı karesidir
                        renderer.RenderFrame(inBuf, outBuf, size.Width, size.Height, range.FirstFrame + written);
                        if (opt.FrameTap != null) opt.FrameTap(range.FirstFrame + written, outBuf);
                        writer.WriteFrame(outBuf);
                        written++;

                        if (progress != null && sw.ElapsedTicks - lastReportTicks >= Stopwatch.Frequency / 10)
                        {
                            double p = Math.Min(1.0, (double)written / expected);
                            if (p > lastReported) { progress.Report(p); lastReported = p; }
                            lastReportTicks = sw.ElapsedTicks;
                        }
                    }

                    ct.ThrowIfCancellationRequested();

                    // Kısmi render istenen kareyi sayısını okudu: akış bitmedi, Finish çağrılamaz (ffmpeg Dispose'da kapanır)
                    FrameReadOutcome read = null;
                    if (!range.Partial || reader.EndOfStream) read = reader.Finish(expected);
                    // Süre yuvarlaması: tam renderdaki gibi en çok 2 kare eksik kabul (kaynağın son karesi)
                    if (range.Partial && written < range.FrameCount - FrameReadOutcome.DefaultFrameTolerance && (read == null || !read.Failed))
                    {
                        result.Errors.Add(new EngineError(ErrorCodes.MediaDecodeFailed, Msg.T("engine.export.thePartialRenderWroteFramesWere", "Kısmi render {0} kare yazabildi, {1} bekleniyordu: kaynak aralığın sonundan önce bitti.", written, range.FrameCount),
                            FrameReadOutcome.Hint, "media.path"));
                        return result;
                    }
                    if (read == null) read = new FrameReadOutcome(0, written, expected, FrameReadOutcome.DefaultFrameTolerance, 0, "");

                    // G39 (A2): akışın bitmesi "başarılı" demek değil. ffmpeg kesik dosyada 0 ile çıkıp kareleri eksik verir;
                    // öldürülürse kod ≠ 0. Başarısızsa writer.Finish ÇAĞRILMAZ: Dispose ffmpeg'i öldürür ve yarım mp4'ü siler.
                    result.ReadOutcome = read;
                    if (read.Failed)
                    {
                        result.Errors.Add(new EngineError(ErrorCodes.MediaDecodeFailed, Msg.T("engine.export.exportStoppedPartWayTheOutput", "Dışa aktarma yarıda kaldı, çıktı kaydedilmedi. {0}", read.Describe()),
                            FrameReadOutcome.Hint, "media.path"));
                        return result;
                    }
                    if (read.HasWarning)
                        result.Warnings.Add(new EngineError(ErrorCodes.MediaDecodeWarning, read.Describe(),
                            Msg.T("engine.export.watchTheOutputToCheckIt", "çıktıyı izleyip kontrol edin; bozuk görünüyorsa {0}", FrameReadOutcome.Hint), "media.path"));

                    try
                    {
                        writer.Finish();
                    }
                    catch (InvalidOperationException ex)
                    {
                        result.Errors.Add(new EngineError(ErrorCodes.RenderFailed, ex.Message, Msg.T("engine.export.seeTheFfmpegErrorText", "ffmpeg hata metnine bakın"), "outputPath"));
                        return result;
                    }
                    result.FramesWritten = writer.FramesWritten;
                    if (progress != null) progress.Report(1.0);
                }
                result.BackendInfo = renderer.BackendInfo;   // düşüş olduysa nedeniyle birlikte
            }
            sw.Stop();
            result.Elapsed = sw.Elapsed;
            result.FramesPerSecond = sw.Elapsed.TotalSeconds > 0 ? result.FramesWritten / sw.Elapsed.TotalSeconds : 0;
            return result;
        }
    }
}
