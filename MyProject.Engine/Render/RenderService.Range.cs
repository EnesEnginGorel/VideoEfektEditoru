using System;
using System.Collections.Generic;
using System.Globalization;
using MyProject.Video;

namespace MyProject.Engine.Render
{
    // C58: kısmi render. Tek uygulama burada; vfxcli ve MCP yalnız ExportOptions.FromMs/ToMs doldurur.
    public static partial class RenderService
    {
        /// <summary>Dışa aktarılacak kare aralığı: [FirstFrame, FirstFrame + FrameCount). Tam render'da FirstFrame 0.</summary>
        internal struct ExportRange
        {
            public long FirstFrame;
            public long FrameCount;
            public bool Partial;
        }

        /// <summary>
        /// FromMs/ToMs'i kare aralığına çevirir ve doğrular. Kare indeksi PROJE zamanından sayılır (kısmi render'ın ilk karesi, tam render'ın
        /// aynı numaralı karesidir: efekt zamanı, uFrame ve rastgelelik tohumu aynı kalır).
        /// Hata: from &lt; 0, to ≤ from, from ≥ süre. to &gt; süre → süreye kıstırılır + uyarı.
        /// </summary>
        internal static bool ResolveRange(FrameRate fps, long durationMs, long fullFrames, ExportOptions opt, ExportResult result, out ExportRange range)
        {
            range = new ExportRange { FirstFrame = 0, FrameCount = fullFrames, Partial = false };
            if (!opt.FromMs.HasValue && !opt.ToMs.HasValue) return true;

            long from = opt.FromMs ?? 0;
            long to = opt.ToMs ?? durationMs;
            string valid = "geçerli aralık 0–" + durationMs.ToString(CultureInfo.InvariantCulture) + " ms (from < " + durationMs.ToString(CultureInfo.InvariantCulture) + ", to ≤ "
                + durationMs.ToString(CultureInfo.InvariantCulture) + ", to > from)";
            if (from < 0)
            {
                result.Errors.Add(new EngineError(ErrorCodes.OutOfRange, "fromMs " + from + " eksi olamaz.", valid, "fromMs"));
                return false;
            }
            if (from >= durationMs)
            {
                result.Errors.Add(new EngineError(ErrorCodes.OutOfRange, "fromMs " + from + " proje süresinin (" + durationMs + " ms) sonunda ya da ötesinde.", valid, "fromMs"));
                return false;
            }
            if (to <= from)
            {
                result.Errors.Add(new EngineError(ErrorCodes.OutOfRange, "toMs " + to + " fromMs'ten (" + from + ") büyük olmalı.", valid, "toMs"));
                return false;
            }
            if (to > durationMs)
            {
                result.Warnings.Add(new EngineError("RANGE_CLAMPED", "toMs " + to + " proje süresini (" + durationMs + " ms) aşıyor; süreye kıstırıldı.",
                    "sona kadar render için toMs'i hiç vermeyebilirsiniz", "toMs"));
                to = durationMs;
            }

            long first = TimeMap.FrameAtMs(fps, from);
            long end = Math.Min(fullFrames, TimeMap.FrameAtMs(fps, to));
            if (end <= first)
            {
                result.Errors.Add(new EngineError(ErrorCodes.OutOfRange, "[" + from + ", " + to + ") aralığına tek bir kare bile düşmüyor (kare hızı " + fps + ").",
                    "aralığı en az bir kare süresi kadar açın; " + valid, "toMs"));
                return false;
            }
            range = new ExportRange { FirstFrame = first, FrameCount = end - first, Partial = true };
            return true;
        }

        /// <summary>İlk karenin başladığı an, ses örnekleme hızında (48 kHz) örnek sırası: kısmi renderda ses bu örnekten başlar (A/V senkron).</summary>
        internal static long AudioStartSample(FrameRate fps, long firstFrame)
        {
            return firstFrame * fps.Den * (long)MyProject.Engine.Audio.AudioMixer.SampleRate / fps.Num;
        }

        /// <summary>İlk karenin başladığı an, saniye (FFmpeg -ss için).</summary>
        internal static double AudioStartSeconds(FrameRate fps, long firstFrame)
        {
            return (double)(firstFrame * fps.Den) / fps.Num;
        }
    }
}
