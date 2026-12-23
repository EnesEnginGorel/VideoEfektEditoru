using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using MyProject.Engine.Render;
using MyProject.Video;
using SkiaSharp;

namespace MyProject.Engine.Keying
{
    /// <summary>Anahtar rengi tahmininin sonucu: başarılıysa Estimate dolu; değilse Errors (Türkçe + öneri).</summary>
    public sealed class KeyColorResult
    {
        public KeyColorEstimate Estimate { get; set; }
        public List<EngineError> Errors { get; } = new List<EngineError>();
        /// <summary>Karenin okunduğu proje zamanı (istenen an klibin dışındaysa klibe sıkıştırılmıştır).</summary>
        public long UsedAtMs { get; set; }
        public bool Ok { get { return Errors.Count == 0 && Estimate != null; } }

        /// <summary>
        /// vfxcli ve MCP'nin ORTAK JSON çıktısı. Başarı: {ok, clip, atMs, color, coverage, confidence, warning?}; hata: {ok:false, errors:[…]}.
        /// coverage/confidence 3 ondalığa yuvarlanır (belirlenimli çıktı).
        /// </summary>
        public Newtonsoft.Json.Linq.JObject ToJObject(string clipId)
        {
            var o = new Newtonsoft.Json.Linq.JObject { ["ok"] = Ok };
            if (!Ok)
            {
                var arr = new Newtonsoft.Json.Linq.JArray();
                foreach (EngineError e in Errors) arr.Add(e.ToJObject());
                o["errors"] = arr;
                return o;
            }
            o["clip"] = clipId;
            o["atMs"] = UsedAtMs;
            o["color"] = Estimate.Color;
            o["coverage"] = Math.Round(Estimate.Coverage, 3);
            o["confidence"] = Math.Round(Estimate.Confidence, 3);
            if (Estimate.Warning != null) o["warning"] = Estimate.Warning;
            return o;
        }
    }

    /// <summary>
    /// Klibin EFEKTSİZ kaynak karesini okuyup kenar şeridinden zemin rengini tahmin eder (UI ve DB bilmez; belgeyi DEĞİŞTİRMEZ).
    /// Belge değiştiren iş mevcut komutlarla yapılır: addEffect {effect:"colorkey", clip} + setParam keyColor (Batch).
    /// Kare okuma: video klibinde VideoClipSource (Compositor'ın okuduğu yol, bt709 etiketli), görsel klibinde Compositor.LoadPremul.
    /// Okuma boyutu ≤ 960 piksel genişlik: kenar şeridi tahmini için yeter, hızlıdır.
    /// </summary>
    public static class KeyColorService
    {
        private const int MaxReadWidth = 960;

        public static KeyColorResult EstimateForClip(ProjectDocument doc, string clipId, long atMs, IMediaBackend mediaBackend = null)
        {
            var result = new KeyColorResult();
            if (doc == null) throw new ArgumentNullException("doc");
            ClipItem clip = string.IsNullOrEmpty(clipId) ? null : doc.FindClip(clipId);
            if (clip == null)
            {
                string[] valid = doc.Tracks.SelectMany(t => t.Clips).Select(c => c.Id).ToArray();
                result.Errors.Add(new EngineError(ErrorCodes.NotFound, Msg.T("engine.beat.noClipWithId", "'{0}' kimlikli klip bulunamadı.", clipId),
                    Suggest.Hint(clipId ?? "", valid, Msg.T("engine.label.clips", "klipler")), "clip"));
                return result;
            }
            MediaRef media = doc.FindMedia(clip.Media);
            if (media == null || media.Kind == MediaRef.AudioKind)
            {
                result.Errors.Add(new EngineError(ErrorCodes.NoMedia, media == null ? Msg.T("engine.keyColor.clipMediaNotInPool", "{0} klibinin görüntü medyası yok (medya '{1}' havuzda yok).", clip.Id, clip.Media) : Msg.T("engine.keyColor.clipIsAnAudioClip", "{0} klibinin görüntü medyası yok (ses klibi).", clip.Id),
                    Msg.T("engine.keyColor.pickAVideoOrPhotoClip", "video ya da foto klibi seçin; medya havuzda yoksa addMedia ile ekleyin"), "clip"));
                return result;
            }
            if (!File.Exists(media.Path))
            {
                result.Errors.Add(new EngineError(ErrorCodes.NotFound, Msg.T("engine.keyColor.mediaFileNotFound", "Medya dosyası bulunamadı: {0}", media.Path),
                    Msg.T("engine.keyColor.theFileMayHaveBeenMoved", "dosya taşınmış ya da silinmiş olabilir; yeniden içe aktarıp yolunu güncelleyin"), "clip.media"));
                return result;
            }

            long end = Timeline.ClipEndMs(clip);
            long at = Math.Max(clip.StartMs, Math.Min(Math.Max(clip.StartMs, end - 1), atMs));   // klibe sıkıştır
            result.UsedAtMs = at;

            if (media.Kind == MediaRef.ImageKind) EstimateImage(media, result);
            else EstimateVideo(doc, clip, media, at, result, mediaBackend);
            return result;
        }

        /// <summary>Damlalık sonucu: tıklanan noktanın EFEKTSİZ renkli karedeki rengi (#RRGGBB) ya da hata.</summary>
        public sealed class SampleResult
        {
            public string Color { get; set; }
            public List<EngineError> Errors { get; } = new List<EngineError>();
            public bool Ok { get { return Errors.Count == 0 && Color != null; } }
        }

        /// <summary>
        /// DAMLALIK: projeyi atMs anında ≤ 540 piksel yükseklikte, efektler KAPALI çizer (Compositor.SkipEffects: klip ve iz efektleri atlanır;
        /// yerleşim, kırpma, dönüşüm, kamera aynen) ve (x01, y01) noktasının rengini verir (0–1, sol üst = 0,0; tuvale oranla).
        /// Efektsiz okumanın nedeni: klibe renk anahtarı zaten konduysa, anahtarlanmış piksel saydam/siyah görünür; zemin rengini efektsiz karede ararız.
        /// Tuval pikseli yeterlidir (klip en üstteyse onun rengidir); altındaki katman yalnız klip o pikselde saydamsa/örtmüyorsa görünür.
        /// doc DEĞİŞMEZ kopya olmalı (EditorSession.Snapshot()); iş parçacığı güvenlidir (kendi Compositor'ını açıp kapatır).
        /// </summary>
        public static SampleResult SampleCanvasColor(ProjectDocument doc, IEffectSource effects, long atMs, double x01, double y01)
        {
            var result = new SampleResult();
            if (doc == null) throw new ArgumentNullException("doc");
            if (double.IsNaN(x01) || double.IsNaN(y01) || x01 < 0 || x01 > 1 || y01 < 0 || y01 > 1)
            {
                result.Errors.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.keyColor.positionIsInvalidXAndY", "Konum ({0}, {1}) geçersiz: x ve y 0–1 arasında olmalı.", x01, y01), Msg.T("engine.keyColor.validRange01TopLeft", "geçerli aralık 0..1 (sol üst köşe 0,0)"), "x01"));
                return result;
            }
            FrameRate fps;
            if (!FrameRate.TryParse(doc.Fps, out fps) || !fps.IsValid)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.clipTime.couldNotReadTheFrameRate", "Belgedeki kare hızı anlaşılamadı: \"{0}\".", doc.Fps), Msg.T("engine.clipTime.giveItAsAFraction30", "kesir olarak verin: \"30/1\""), "fps"));
                return result;
            }
            long duration = Timeline.ProjectDurationMs(doc);
            long at = Math.Max(0, Math.Min(atMs, Math.Max(0, duration - 1)));
            FrameSize size = RenderService.CanvasSize(doc, 540);
            using (var comp = new Compositor(effects) { SkipEffects = true })
            {
                RenderPrepareResult prep = comp.Prepare(doc, size.Width, size.Height);
                foreach (EngineError e in prep.Errors)
                    if (e.Code == ErrorCodes.NotFound || e.Code == ErrorCodes.InvalidValue) result.Errors.Add(e);
                if (result.Errors.Count > 0) return result;
                var buf = new byte[size.Width * size.Height * 4];
                comp.RenderFrame(buf, TimeMap.FrameAtMs(fps, at));
                if (comp.ReadErrors.Count > 0) { result.Errors.AddRange(comp.ReadErrors); return result; }
                int x = Math.Min(size.Width - 1, (int)(x01 * size.Width)), y = Math.Min(size.Height - 1, (int)(y01 * size.Height));
                int i = (y * size.Width + x) * 4;
                result.Color = "#" + buf[i + 2].ToString("X2", System.Globalization.CultureInfo.InvariantCulture)
                    + buf[i + 1].ToString("X2", System.Globalization.CultureInfo.InvariantCulture) + buf[i].ToString("X2", System.Globalization.CultureInfo.InvariantCulture);
            }
            return result;
        }

        private static void EstimateImage(MediaRef media, KeyColorResult result)
        {
            string error;
            using (SKBitmap bmp = Compositor.LoadPremul(media.Path, out error))
            {
                if (bmp == null)
                {
                    result.Errors.Add(new EngineError(ErrorCodes.MediaDecodeFailed, Msg.T("engine.keyColor.couldNotReadTheImage", "Görsel okunamadı ({0}): {1}", media.Path, error),
                        Msg.T("engine.keyColor.makeSureTheFileExistsAnd", "dosyanın var ve geçerli bir PNG/JPG olduğundan emin olun"), "clip.media"));
                    return;
                }
                SKBitmap use = bmp;
                SKBitmap small = null;
                try
                {
                    if (bmp.Width > MaxReadWidth)
                    {
                        int nh = Math.Max(2, (int)Math.Round(bmp.Height * (double)MaxReadWidth / bmp.Width));
                        small = bmp.Resize(new SKImageInfo(MaxReadWidth, nh, SKColorType.Bgra8888, SKAlphaType.Premul), SKFilterQuality.Medium);
                        if (small != null) use = small;
                    }
                    var bytes = new byte[use.RowBytes * use.Height];
                    Marshal.Copy(use.GetPixels(), bytes, 0, bytes.Length);
                    result.Estimate = KeyColorEstimator.Estimate(bytes, use.Width, use.Height, use.RowBytes);
                }
                finally { if (small != null) small.Dispose(); }
            }
        }

        private static void EstimateVideo(ProjectDocument doc, ClipItem clip, MediaRef media, long at, KeyColorResult result, IMediaBackend mediaBackend)
        {
            FrameRate fps;
            if (!FrameRate.TryParse(doc.Fps, out fps) || !fps.IsValid)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.clipTime.couldNotReadTheFrameRate", "Belgedeki kare hızı anlaşılamadı: \"{0}\".", doc.Fps), Msg.T("engine.clipTime.giveItAsAFraction30", "kesir olarak verin: \"30/1\""), "fps"));
                return;
            }
            if (media.Width < 1 || media.Height < 1)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.keyColor.theMediaSizeIsUnknownX", "Medyanın boyutu bilinmiyor ({0}x{1}).", media.Width, media.Height), Msg.T("engine.keyColor.importTheVideoAgain", "videoyu yeniden içe aktarın"), "clip.media"));
                return;
            }
            double scale = Math.Min(1.0, MaxReadWidth / (double)media.Width);
            int rw = Math.Max(2, (int)Math.Round(media.Width * scale));
            int rh = Math.Max(2, (int)Math.Round(media.Height * scale));
            long k = TimeMap.FrameAtMs(fps, (long)Math.Round(Timeline.SourceMs(clip, at)));
            long lastFrame = Math.Max(0, TimeMap.FrameAtMs(fps, media.DurationMs) - 1);
            if (k > lastFrame) k = lastFrame;   // tek seferlik okuma: kaynağın son karesinden ötesi yok (sıralı oynatmadaki "son kare donar" burada gerekmez)
            using (var source = new VideoClipSource(fps, mediaBackend))
            {
                source.Configure(media.Path, rw, rh);
                bool ok = source.Advance(k, media.DurationMs);
                if (!ok || source.Bitmap == null)
                {
                    result.Errors.Add(source.Error ?? new EngineError(ErrorCodes.MediaDecodeFailed, Msg.T("engine.keyColor.couldNotReadTheFrameMs", "Kare okunamadı ({0} ms).", at),
                        FrameReadOutcome.Hint, "clip.media"));
                    return;
                }
                var bytes = new byte[source.Bitmap.RowBytes * source.Bitmap.Height];
                Marshal.Copy(source.Bitmap.GetPixels(), bytes, 0, bytes.Length);
                result.Estimate = KeyColorEstimator.Estimate(bytes, source.Width, source.Height, source.Bitmap.RowBytes);
            }
        }
    }
}
