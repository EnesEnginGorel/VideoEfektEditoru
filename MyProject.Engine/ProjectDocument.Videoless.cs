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
                errors.Add(new EngineError(ErrorCodes.InvalidValue, "'aspect' ile 'width'/'height' birlikte verilmez.", "ya --aspect 9:16 ya da --width 1080 --height 1920", "aspect"));
            else if (aspect != null)
            {
                int[] size;
                if (!TimelineCommandsAspects.TryGet(aspect, out size))
                    errors.Add(new EngineError(ErrorCodes.InvalidValue, "Bilinmeyen oran: '" + aspect + "'.",
                        "geçerli oranlar: " + string.Join(", ", TimelineCommandsAspects.Names) + "; ya da width + height verin", "aspect"));
                else { w = size[0]; h = size[1]; }
            }
            else if (width.HasValue || height.HasValue)
            {
                if (!width.HasValue || !height.HasValue)
                    errors.Add(new EngineError(ErrorCodes.MissingArg, "'width' ve 'height' birlikte verilmeli.", "örn. --width 1080 --height 1920", width.HasValue ? "height" : "width"));
                else
                {
                    w = width.Value; h = height.Value;
                    foreach (var side in new[] { new { Name = "width", V = w }, new { Name = "height", V = h } })
                    {
                        if (side.V < 2 || side.V > MaxCanvasSide)
                            errors.Add(new EngineError(ErrorCodes.OutOfRange, "'" + side.Name + "' " + side.V + " aralık dışında.", "geçerli aralık 2.." + MaxCanvasSide + " (çift sayı)", side.Name));
                        else if (side.V % 2 != 0)
                            errors.Add(new EngineError(ErrorCodes.InvalidValue, "'" + side.Name + "' çift sayı olmalı (video kodlayıcı tek boyutu kabul etmez), verilen " + side.V + ".",
                                "bunu mu demek istediniz: " + (side.V + 1) + "?", side.Name));
                    }
                }
            }

            FrameRate rate = new FrameRate(30, 1);
            if (fps != null && (!FrameRate.TryParse(fps, out rate) || !rate.IsValid))
                errors.Add(new EngineError(ErrorCodes.InvalidValue, "fps anlaşılamadı: \"" + fps + "\".", "örn. 30, 60, \"30/1\" ya da \"30000/1001\"", "fps"));
            else if (fps != null && (rate.Value < 1 || rate.Value > 240))
                errors.Add(new EngineError(ErrorCodes.OutOfRange, "fps " + fps + " aralık dışında.", "geçerli aralık 1–240 (ör. 24, 30, 60)", "fps"));

            long dur = durationMs ?? DefaultVideolessDurationMs;
            if (dur < 1 || dur > MaxVideolessDurationMs)
                errors.Add(new EngineError(ErrorCodes.OutOfRange, "durationMs " + dur + " aralık dışında.",
                    "geçerli aralık 1.." + MaxVideolessDurationMs + " ms (15 saniye = 15000)", "durationMs"));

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
