using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using MyProject.Video;

namespace MyProject.Engine.Render
{
    // Şema 2'nin gerçek çizimi: basit olmayan belgeler (çok klip, görsel, dönüşüm, maske, kamera…) Compositor ile çizilir.
    // Basit belge (Compositor.IsSimple) eski yoldan gider ve çıktısı bayt bayt aynıdır.
    public static partial class RenderService
    {
        /// <summary>Ses karıştırıcı (G42) gelene kadar çok klipli projede ses yazılmaz; kullanıcı bilgilendirilir.</summary>
        public const string AudioNotExportedMessage = "Kesilmiş/çok klipli projede ses henüz dışa aktarılmıyor (ses karıştırıcı sonraki sürümde).";

        /// <summary>Belge Compositor ile mi çizilir? Basit değilse ve çizilecek bir şey (medya ya da klip) varsa evet.</summary>
        public static bool UsesCompositor(ProjectDocument doc)
        {
            if (Compositor.IsSimple(doc)) return false;
            bool hasClip = doc.Tracks.Any(t => t.Kind == ProjectDocument.VideoKind && t.Clips.Count > 0);
            return hasClip || doc.Media != null;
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

        private static bool HasAnyAudio(ProjectDocument doc)
        {
            foreach (Track t in doc.Tracks)
                foreach (ClipItem c in t.Clips)
                {
                    MediaRef m = doc.FindMedia(c.Media);
                    if (m == null) continue;
                    if (m.Kind == MediaRef.AudioKind) return true;
                    if (m.Kind == MediaRef.VideoKind && m.HasAudio != false) return true;
                }
            return false;
        }

        private static RenderFrameResult RenderComposedFrameToPng(ProjectDocument doc, IEffectSource effects, long atMs, string pngPath, int? maxHeight)
        {
            var result = new RenderFrameResult();
            long duration = Timeline.ProjectDurationMs(doc);
            if (atMs < 0 || atMs >= duration)
            {
                result.Errors.Add(new EngineError(ErrorCodes.OutOfRange, "atMs " + atMs + " proje süresinin dışında.",
                    duration > 0 ? "geçerli aralık 0.." + (duration - 1) + " ms" : "projede süresi olan bir klip yok; önce addClip ile klip ekleyin", "atMs"));
                return result;
            }

            FrameRate fps;
            if (!FrameRate.TryParse(doc.Fps, out fps) || !fps.IsValid)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, "Belgedeki kare hızı anlaşılamadı: \"" + doc.Fps + "\".", "kesir olarak verin: \"30/1\"", "fps"));
                return result;
            }

            FrameSize size = CanvasSize(doc, maxHeight);
            long frame = TimeMap.FrameAtMs(fps, atMs);
            result.FrameIndex = frame;
            result.Width = size.Width;
            result.Height = size.Height;

            using (var comp = new Compositor(effects))
            {
                RenderPrepareResult prep = comp.Prepare(doc, size.Width, size.Height);
                result.PrepareErrors.AddRange(prep.Errors);
                result.Errors.AddRange(FatalPrepareErrors(prep.Errors));
                if (!result.Ok) return result;

                byte[] outBuf = new byte[size.Width * size.Height * 4];
                comp.RenderFrame(outBuf, frame);
                if (comp.ReadErrors.Count > 0) { result.Errors.AddRange(comp.ReadErrors); return result; }
                WritePng(outBuf, size.Width, size.Height, pngPath);
            }
            return result;
        }

        private static ExportResult ExportComposed(ProjectDocument doc, IEffectSource effects, ExportOptions opt, IProgress<double> progress, CancellationToken ct)
        {
            var result = new ExportResult();
            FrameRate fps;
            if (!FrameRate.TryParse(doc.Fps, out fps) || !fps.IsValid)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, "Belgedeki kare hızı anlaşılamadı: \"" + doc.Fps + "\".", "kesir olarak verin: \"30/1\"", "fps"));
                return result;
            }
            long duration = Timeline.ProjectDurationMs(doc);
            if (duration <= 0)
            {
                result.Errors.Add(new EngineError(ErrorCodes.NoMedia, "Projenin süresi 0: dışa aktarılacak klip yok.", "önce addClip ile bir klip ekleyin", "tracks"));
                return result;
            }

            var sw = Stopwatch.StartNew();
            using (var comp = new Compositor(effects, opt.Backend))
            {
                result.BackendInfo = comp.BackendInfo;
                FrameSize size = CanvasSize(doc, opt.MaxHeight);
                RenderPrepareResult prep = comp.Prepare(doc, size.Width, size.Height);
                if (!prep.Ok)
                {
                    result.PrepareErrors.AddRange(prep.Errors);
                    result.Errors.Add(new EngineError(ErrorCodes.RenderFailed, "Projedeki " + prep.Errors.Count + " hata yüzünden dışa aktarma yapılmadı.",
                        "önce hataları düzeltin (PrepareErrors listesi: efekt hataları, eksik medya dosyaları)", "tracks"));
                    return result;
                }

                long expected = Math.Max(1, TimeMap.FrameAtMs(fps, duration));
                // İki tampon döngüden ÖNCE bir kez ayrılır (kare başına new byte[] yok)
                byte[] outBuf = new byte[size.Width * size.Height * 4];

                // Ses (ara çözüm, G42'ye kadar): çok klipli projede ses yazılmaz, kullanıcı bilgilendirilir
                if (opt.IncludeAudio && HasAnyAudio(doc))
                    result.Warnings.Add(new EngineError(ErrorCodes.AudioNotExported, AudioNotExportedMessage,
                        "şimdilik sesli çıktı için projeyi tek klip olarak (kesmeden) dışa aktarın", "tracks"));

                using (var writer = new FrameWriter(opt.OutputPath, size.Width, size.Height, fps, null, opt.Crf))
                {
                    double lastReported = -1;
                    long lastReportTicks = -1;
                    if (progress != null) { progress.Report(0.0); lastReported = 0.0; lastReportTicks = sw.ElapsedTicks; }

                    for (long frameIndex = 0; frameIndex < expected; frameIndex++)
                    {
                        ct.ThrowIfCancellationRequested();
                        comp.RenderFrame(outBuf, frameIndex);
                        if (comp.ReadErrors.Count > 0) break;   // kaynak okunamıyor: çıktıyı boşuna sürdürme
                        writer.WriteFrame(outBuf);

                        if (progress != null && sw.ElapsedTicks - lastReportTicks >= Stopwatch.Frequency / 10)
                        {
                            double p = Math.Min(1.0, (double)(frameIndex + 1) / expected);
                            if (p > lastReported) { progress.Report(p); lastReported = p; }
                            lastReportTicks = sw.ElapsedTicks;
                        }
                    }
                    ct.ThrowIfCancellationRequested();

                    // Okuma hatası varsa Finish ÇAĞRILMAZ: Dispose ffmpeg'i öldürür ve yarım mp4'ü siler (G39 kuralı)
                    if (comp.ReadErrors.Count > 0)
                    {
                        EngineError first = comp.ReadErrors[0];
                        result.Errors.Add(new EngineError(ErrorCodes.MediaDecodeFailed, "Dışa aktarma yarıda kaldı, çıktı kaydedilmedi. " + first.Message, first.Hint, first.Path));
                        return result;
                    }
                    foreach (EngineError w in comp.ReadWarnings) result.Warnings.Add(w);

                    try
                    {
                        writer.Finish();
                    }
                    catch (InvalidOperationException ex)
                    {
                        result.Errors.Add(new EngineError(ErrorCodes.RenderFailed, ex.Message, "ffmpeg hata metnine bakın", "outputPath"));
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
