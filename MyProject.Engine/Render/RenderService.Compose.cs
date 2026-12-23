using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using MyProject.Engine.Audio;
using MyProject.Video;

namespace MyProject.Engine.Render
{
    // Şema 2'nin gerçek çizimi: basit olmayan belgeler (çok klip, görsel, dönüşüm, maske, kamera…) Compositor ile çizilir.
    // Basit belge (Compositor.IsSimple) eski yoldan gider ve çıktısı bayt bayt aynıdır.
    public static partial class RenderService
    {
        /// <summary>Ses (G42 karıştırıcıyla) yine de yazılamadıysa (ör. karışmış ses dosyası oluşturulamadı) uyarının başı; nedeni sonuna eklenir.</summary>
        public const string AudioNotExportedMessage = "Ses dışa aktarılamadı, çıktı sessiz kaldı.";

        /// <summary>
        /// Ses karıştırıcı gerekir mi? Compositor'la çizilen (çok klip, ses klibi…) projede evet. Basit projede (tek video klibi) kaynağın sesi
        /// bayt bayt AYNEN kopyalanır (eski yol) — ta ki izde/klipte ses ayarı (iz düzeyi, sessiz, solo, klip düzeyi, sönme) varsayılandan farklı olana kadar:
        /// o zaman kopya o ayarları yok sayardı, karıştırıcı devreye girer.
        /// </summary>
        public static bool AudioNeedsMixer(ProjectDocument doc)
        {
            if (UsesCompositor(doc)) return true;
            foreach (Track t in doc.Tracks)
            {
                if (t.HasAudioSettings && !t.AudioSettingsAreDefault) return true;
                foreach (ClipItem c in t.Clips)
                    if (c.Volume != 1.0 || c.FadeInMs != 0 || c.FadeOutMs != 0 || c.Animations.ContainsKey("volume")) return true;
            }
            return false;
        }

        /// <summary>Karıştırılacak ses var mı (bilinmeyen hasAudio'yu kaynağa sorar).</summary>
        internal static bool HasMixableAudio(ProjectDocument doc, IAudioSource source)
        {
            foreach (Track t in doc.Tracks)
            {
                if (!t.HasAudioSettings) continue;
                foreach (ClipItem c in t.Clips)
                {
                    if (c.IsImage) continue;
                    MediaRef m = doc.FindMedia(c.Media);
                    if (m != null && source.HasAudio(m)) return true;
                }
            }
            return false;
        }

        private sealed class ScaledProgress : IProgress<double>
        {
            private readonly IProgress<double> _inner;
            private readonly double _offset, _span;
            public ScaledProgress(IProgress<double> inner, double offset, double span) { _inner = inner; _offset = offset; _span = span; }
            public void Report(double value) { _inner.Report(_offset + _span * value); }
        }

        /// <summary>Geçici dosya: Dispose'da (iptal ve hata dahil) silinir.</summary>
        private sealed class TempFileGuard : IDisposable
        {
            private readonly string _path;
            public TempFileGuard(string path) { _path = path; }
            public void Dispose()
            {
                try { if (_path != null && System.IO.File.Exists(_path)) System.IO.File.Delete(_path); }
                catch (System.IO.IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>
        /// Projenin sesini karıştırıp geçici WAV'a yazar (FrameWriter bunu ses kaynağı olarak alır). Ses yoksa/yazılamadıysa null ve gerekirse uyarı.
        /// Süre: video kare sayısının süresine ya da proje süresine kadar (hangisi uzunsa) sessizlikle doldurulur: FrameWriter'ın -shortest'i görüntüyü kesmesin.
        /// </summary>
        private static string MixAudioToTemp(ProjectDocument doc, ExportOptions opt, FrameRate fps, ExportRange range, long durationMs,
            IProgress<double> audioProgress, CancellationToken ct, ExportResult result)
        {
            IAudioSource source = opt.AudioSource ?? new FfmpegAudioSource();
            if (!HasMixableAudio(doc, source)) return null;

            long videoFrames = range.FrameCount;
            long byFrames = (videoFrames * fps.Den * AudioMixer.SampleRate + fps.Num - 1) / fps.Num;   // video süresi, yukarı yuvarlı
            long totalFrames, startSample = 0;
            if (range.Partial)
            {
                // Kısmi render: ses tam olarak seçilen karelerin süresi kadar, ilk karenin anından başlar (A/V senkron)
                startSample = AudioStartSample(fps, range.FirstFrame);
                totalFrames = byFrames;
            }
            else
            {
                long byDuration = durationMs * AudioMixer.SamplesPerMs;
                totalFrames = Math.Max(byDuration, byFrames);
            }
            string wav = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vfx_mix_" + Guid.NewGuid().ToString("N") + ".wav");
            AudioMixdownResult mix = AudioMixdown.WriteWav(doc, source, wav, startSample, totalFrames, ct, audioProgress);
            foreach (EngineError w in mix.Warnings) result.Warnings.Add(w);
            if (mix.Path == null)
            {
                result.Warnings.Add(new EngineError(ErrorCodes.AudioNotExported, Msg.T("engine.export.text", "{0} {1}", AudioNotExportedMessage, mix.Error),
                    Msg.T("engine.export.checkThatFfmpegAndTheTemp", "ffmpeg ve geçici klasör ({0}) yazılabilir mi kontrol edin", System.IO.Path.GetTempPath()), "tracks"));
                return null;
            }
            return mix.Path;
        }

        /// <summary>Belge Compositor ile mi çizilir? Basit değilse ve çizilecek bir şey (medya ya da klip) varsa evet.</summary>
        public static bool UsesCompositor(ProjectDocument doc)
        {
            if (Compositor.IsSimple(doc)) return false;
            bool hasClip = doc.Tracks.Any(t => t.Kind == ProjectDocument.VideoKind && t.Clips.Count > 0);
            // C60: videosuz proje (canvas.durationMs dolu) tuval renginden çizilir; durationMs yoksa eski davranış (NO_MEDIA hatası)
            return hasClip || doc.Media != null || doc.Canvas.DurationMs.HasValue;
        }

        /// <summary>Belgenin çizim boyutu: tuval, maxHeight'a sığdırılmış (oran korunur, büyütmez, çift sayı).</summary>
        public static FrameSize CanvasSize(ProjectDocument doc, int? maxHeight)
        {
            return FitHeight(doc.Canvas.Width, doc.Canvas.Height, maxHeight);
        }

        /// <summary>Hazırlık hatalarından çizimi durduranlar: eksik medya dosyası/kimliği (ya da geçersiz kare hızı).</summary>
        private static IEnumerable<EngineError> FatalPrepareErrors(IEnumerable<EngineError> errors)
        {
            return errors.Where(e => e.Code == ErrorCodes.NotFound || e.Code == ErrorCodes.InvalidValue && e.Path == "fps");
        }

        private static RenderFrameResult RenderComposedFrameToPng(ProjectDocument doc, IEffectSource effects, long atMs, string pngPath, int? maxHeight, Action<byte[], int, int> frameSink, IMediaBackend media)
        {
            var result = new RenderFrameResult();
            long duration = Timeline.ProjectDurationMs(doc);
            if (atMs < 0 || atMs >= duration)
            {
                result.Errors.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.export.atmsIsOutsideTheProjectLength", "atMs {0} proje süresinin dışında.", atMs),
                    duration > 0 ? Msg.T("engine.export.validAtMsRange", "geçerli aralık 0..{0} ms", duration - 1) : Msg.T("engine.export.noClipWithDuration", "projede süresi olan bir klip yok; önce addClip ile klip ekleyin"), "atMs"));
                return result;
            }

            FrameRate fps;
            if (!FrameRate.TryParse(doc.Fps, out fps) || !fps.IsValid)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.clipTime.couldNotReadTheFrameRate", "Belgedeki kare hızı anlaşılamadı: \"{0}\".", doc.Fps), Msg.T("engine.clipTime.giveItAsAFraction30", "kesir olarak verin: \"30/1\""), "fps"));
                return result;
            }

            FrameSize size = CanvasSize(doc, maxHeight);
            long frame = FrameGrid.FrameWithin(fps, atMs, duration);   // son yarım karede dışa aktarmanın son karesi (ötesi siyah olurdu)
            result.FrameIndex = frame;
            result.Width = size.Width;
            result.Height = size.Height;

            // G68: ters kliplerin çalışma kopyası önce hazırlanır (tek kare de dışa aktarma ile bayt bayt aynı olsun)
            if (!ReverseSources.EnsureAll(doc, null, CancellationToken.None, result.Errors)) return result;

            using (var comp = new Compositor(effects) { Media = media })
            {
                RenderPrepareResult prep = comp.Prepare(doc, size.Width, size.Height);
                result.PrepareErrors.AddRange(prep.Errors);
                result.Errors.AddRange(FatalPrepareErrors(prep.Errors));
                if (!result.Ok) return result;

                byte[] outBuf = new byte[size.Width * size.Height * 4];
                comp.RenderFrame(outBuf, frame);
                result.Warnings.AddRange(comp.ReadWarnings);   // G67: modülatör analiz uyarıları tek karede de görünsün
                if (comp.ReadErrors.Count > 0) { result.Errors.AddRange(comp.ReadErrors); return result; }
                if (frameSink != null) frameSink(outBuf, size.Width, size.Height);
                else WritePng(outBuf, size.Width, size.Height, pngPath);
            }
            return result;
        }

        private static ExportResult ExportComposed(ProjectDocument doc, IEffectSource effects, ExportOptions opt, IProgress<double> progress, CancellationToken ct)
        {
            var result = new ExportResult();
            FrameRate fps;
            if (!FrameRate.TryParse(doc.Fps, out fps) || !fps.IsValid)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.clipTime.couldNotReadTheFrameRate", "Belgedeki kare hızı anlaşılamadı: \"{0}\".", doc.Fps), Msg.T("engine.clipTime.giveItAsAFraction30", "kesir olarak verin: \"30/1\""), "fps"));
                return result;
            }
            long duration = Timeline.ProjectDurationMs(doc);
            if (duration <= 0)
            {
                result.Errors.Add(new EngineError(ErrorCodes.NoMedia, Msg.T("engine.export.theProjectLengthIs0There", "Projenin süresi 0: dışa aktarılacak klip yok."), Msg.T("engine.export.firstAddAClipWithAddclip", "önce addClip ile bir klip ekleyin"), "tracks"));
                return result;
            }

            var sw = Stopwatch.StartNew();
            // G68: ters kliplerin çalışma kopyası (yoksa) şimdi hazırlanır; ilerlemenin ilk %30'u. İptalde yarım dosya kalmaz.
            if (ReverseSources.Missing(doc).Count > 0)
            {
                if (!ReverseSources.EnsureAll(doc, progress == null ? null : new ScaledProgress(progress, 0.0, 0.3), ct, result.Errors)) return result;
                if (progress != null) progress = new ScaledProgress(progress, 0.3, 0.7);
            }
            using (var comp = new Compositor(effects, opt.Backend) { Media = opt.Media })
            {
                result.BackendInfo = comp.BackendInfo;
                FrameSize size = CanvasSize(doc, opt.MaxHeight);
                RenderPrepareResult prep = comp.Prepare(doc, size.Width, size.Height);
                if (!prep.Ok)
                {
                    result.PrepareErrors.AddRange(prep.Errors);
                    result.Errors.Add(new EngineError(ErrorCodes.RenderFailed, Msg.T("engine.export.exportWasNotDoneBecauseOf", "Projedeki {0} hata yüzünden dışa aktarma yapılmadı.", prep.Errors.Count),
                        Msg.T("engine.export.fixTheErrorsFirstPrepareerrorsList", "önce hataları düzeltin (PrepareErrors listesi: efekt hataları, eksik medya dosyaları)"), "tracks"));
                    return result;
                }

                long fullFrames = Math.Max(1, TimeMap.FrameAtMs(fps, duration));
                ExportRange range;
                if (!ResolveRange(fps, duration, fullFrames, opt, result, out range)) return result;
                long expected = range.FirstFrame + range.FrameCount;   // son karenin (hariç) numarası; tam renderda eski değer
                // İki tampon döngüden ÖNCE bir kez ayrılır (kare başına new byte[] yok)
                byte[] outBuf = new byte[size.Width * size.Height * 4];

                // Ses (G42): karıştırıcı bütün klipleri ve izleri sese çevirip geçici WAV'a yazar; FrameWriter onu aac olarak ekler.
                // Ses yoksa/yazılamadıysa wav null: eski davranış (sessiz çıktı) + gerekirse uyarı.
                string wav = null;
                if (opt.IncludeAudio)
                {
                    if (progress != null) progress.Report(0.0);
                    wav = MixAudioToTemp(doc, opt, fps, range, duration, progress == null ? null : new ScaledProgress(progress, 0.0, 0.1), ct, result);
                    if (wav != null && progress != null) progress = new ScaledProgress(progress, 0.1, 0.9);   // kalan %90 görüntü
                }

                var encode = new EncodeOptions { Crf = opt.Crf, Limiter = opt.Limiter, ForceAudioReencode = opt.ForceAudioReencode };
                using (var audioTemp = new TempFileGuard(wav))
                using (var writer = (opt.Media ?? MediaBackends.Default).OpenWriter(opt.OutputPath, size.Width, size.Height, fps, wav, encode))
                {
                    double lastReported = -1;
                    long lastReportTicks = -1;
                    if (progress != null) { progress.Report(0.0); lastReported = 0.0; lastReportTicks = sw.ElapsedTicks; }

                    for (long frameIndex = range.FirstFrame; frameIndex < expected; frameIndex++)
                    {
                        ct.ThrowIfCancellationRequested();
                        comp.RenderFrame(outBuf, frameIndex);
                        if (comp.ReadErrors.Count > 0) break;   // kaynak okunamıyor: çıktıyı boşuna sürdürme
                        if (opt.FrameTap != null) opt.FrameTap(frameIndex, outBuf);
                        writer.WriteFrame(outBuf);

                        if (progress != null && sw.ElapsedTicks - lastReportTicks >= Stopwatch.Frequency / 10)
                        {
                            double p = Math.Min(1.0, (double)(frameIndex + 1 - range.FirstFrame) / range.FrameCount);
                            if (p > lastReported) { progress.Report(p); lastReported = p; }
                            lastReportTicks = sw.ElapsedTicks;
                        }
                    }
                    ct.ThrowIfCancellationRequested();

                    // Okuma hatası varsa Finish ÇAĞRILMAZ: Dispose ffmpeg'i öldürür ve yarım mp4'ü siler (G39 kuralı)
                    if (comp.ReadErrors.Count > 0)
                    {
                        EngineError first = comp.ReadErrors[0];
                        result.Errors.Add(new EngineError(ErrorCodes.MediaDecodeFailed, Msg.T("engine.export.exportStoppedPartWayTheOutput", "Dışa aktarma yarıda kaldı, çıktı kaydedilmedi. {0}", first.MessageText), first.HintText, first.Path));
                        return result;
                    }
                    foreach (EngineError w in comp.ReadWarnings) result.Warnings.Add(w);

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
                result.BackendInfo = comp.BackendInfo;   // düşüş olduysa nedeniyle birlikte
            }
            sw.Stop();
            result.Elapsed = sw.Elapsed;
            result.FramesPerSecond = sw.Elapsed.TotalSeconds > 0 ? result.FramesWritten / sw.Elapsed.TotalSeconds : 0;
            return result;
        }
    }
}
