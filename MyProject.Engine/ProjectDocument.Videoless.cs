using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Video;

namespace MyProject.Engine
{
    // C60: videosuz ("boş") proje. Belge modeline eklenen tek şey Canvas.DurationMs (canvas.durationMs); tuval boyutu ve arka plan zaten vardı.
    // Biçimin tanımı: docs\PROJE_BICIMI.md → "Videosuz proje".
    public sealed partial class ProjectDocument
    {
        public const string DefaultAspect = "9:16";
        public const long DefaultVideolessDurationMs = 10000;
        public const long MaxVideolessDurationMs = 3600000;   // 1 saat: daha uzunu yanlış yazılmış ms demektir (ör. sn girildi)
        public const int MaxCanvasSide = 8192;

        /// <summary>Hazır oran adları (setCanvas ile aynı tablo).</summary>
        public static string[] AspectNames { get { return TimelineCommandsAspects.Names; } }

        /// <summary>
        /// Videosuz proje kurar: tuval + süre + GEREKLİ iz (effects). Video/yazı izleri ilk klip/yazı eklenirken kendiliğinden açılır.
        /// Her şey verilmezse: 9:16 (1080×1920), 30 fps, 10000 ms. aspect ile width/height birlikte verilemez.
        /// Hata varsa false ve errors dolu (anlaşılır Türkçe + geçerli değerler).
        /// </summary>
        public static bool TryCreateVideoless(string aspect, int? width, int? height, string fps, long? durationMs, out ProjectDocument doc, List<EngineError> errors)
        {
            doc = null;
            int before = errors.Count;
            int w = 1080, h = 1920;

            if (aspect != null && (width.HasValue || height.HasValue))
                errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.timeline.aspectAndWidthHeightCannotBe", "'aspect' ile 'width'/'height' birlikte verilmez."), Msg.T("engine.document.eitherAspect916OrWidth", "ya --aspect 9:16 ya da --width 1080 --height 1920"), "aspect"));
            else if (aspect != null)
            {
                int[] size;
                if (!TimelineCommandsAspects.TryGet(aspect, out size))
                    errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.unknownRatio", "Bilinmeyen oran: '{0}'.", aspect),
                        Msg.T("engine.document.validRatiosOrGiveWidthHeight", "geçerli oranlar: {0}; ya da width + height verin", string.Join(", ", TimelineCommandsAspects.Names)), "aspect"));
                else { w = size[0]; h = size[1]; }
            }
            else if (width.HasValue || height.HasValue)
            {
                if (!width.HasValue || !height.HasValue)
                    errors.Add(new EngineError(ErrorCodes.MissingArg, Msg.T("engine.timeline.widthAndHeightMustBeGiven", "'width' ve 'height' birlikte verilmeli."), Msg.T("engine.document.eGWidth1080Height1920", "örn. --width 1080 --height 1920"), width.HasValue ? "height" : "width"));
                else
                {
                    w = width.Value; h = height.Value;
                    foreach (var side in new[] { new { Name = "width", V = w }, new { Name = "height", V = h } })
                    {
                        if (side.V < 2 || side.V > MaxCanvasSide)
                            errors.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.document.isOutOfRange", "'{0}' {1} aralık dışında.", side.Name, side.V), Msg.T("engine.document.validRange2EvenNumber", "geçerli aralık 2..{0} (çift sayı)", MaxCanvasSide), side.Name));
                        else if (side.V % 2 != 0)
                            errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.timeline.mustBeAnEvenNumberThe", "'{0}' çift sayı olmalı (video kodlayıcı tek boyutu kabul etmez), verilen {1}.", side.Name, side.V),
                                Msg.T("engine.timeline.didYouMean", "bunu mu demek istediniz: {0}?", (side.V + 1)), side.Name));
                    }
                }
            }

            FrameRate rate = new FrameRate(30, 1);
            if (fps != null && (!FrameRate.TryParse(fps, out rate) || !rate.IsValid))
                errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.couldNotReadFps", "fps anlaşılamadı: \"{0}\".", fps), Msg.T("engine.document.eG3060301", "örn. 30, 60, \"30/1\" ya da \"30000/1001\""), "fps"));
            else if (fps != null && (rate.Value < 1 || rate.Value > 240))
                errors.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.document.fpsIsOutOfRange", "fps {0} aralık dışında.", fps), Msg.T("engine.document.validRange1240EG", "geçerli aralık 1–240 (ör. 24, 30, 60)"), "fps"));

            long dur = durationMs ?? DefaultVideolessDurationMs;
            if (dur < 1 || dur > MaxVideolessDurationMs)
                errors.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.document.durationmsIsOutOfRange", "durationMs {0} aralık dışında.", dur),
                    Msg.T("engine.document.validRange1Ms15Seconds", "geçerli aralık 1..{0} ms (15 saniye = 15000)", MaxVideolessDurationMs), "durationMs"));

            if (errors.Count > before) return false;

            doc = CreateEmpty(rate);
            doc.Canvas.Width = w;
            doc.Canvas.Height = h;
            doc.Canvas.DurationMs = dur;
            return true;
        }
    }

    /// <summary>setCanvas ile videosuz projenin ortak hazır oran tablosu (tek tanım: TimelineCommands.Aspects).</summary>
    internal static class TimelineCommandsAspects
    {
        public static string[] Names { get { return TimelineCommands.Aspects.Keys.ToArray(); } }

        public static bool TryGet(string name, out int[] size)
        {
            return TimelineCommands.Aspects.TryGetValue(name, out size);
        }
    }
}
