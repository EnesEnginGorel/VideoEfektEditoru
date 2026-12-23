using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// C59: dışa aktarma hazırları (vfxcli --preset, MCP preset). Tek uygulama burada; iki yüz yalnız çağırır.
    /// Hazır + açık seçenek birlikteyse AÇIK SEÇENEK KAZANIR (notes'a yazılır). Hazır verilmezse çıktı eskisiyle bayt bayt aynıdır.
    /// Tablo (docs\VFXCLI.md'deki ile aynı):
    ///   reels, tiktok, shorts : yükseklik ≤ 1920 (oran korunur, büyütmez, siyah kenar YOK), crf 20, ses AAC 192k, sınırlayıcı açık
    ///   youtube       : yükseklik ≤ 1080, crf 18, ses AAC 192k, sınırlayıcı açık
    /// Kare hızı kaynağın kare hızıdır (hazır değiştirmez).
    /// </summary>
    public static class ExportPresets
    {
        public sealed class Preset
        {
            public string Name { get; internal set; }
            public int MaxHeight { get; internal set; }
            public int Crf { get; internal set; }
        }

        public static readonly string[] Names = { "reels", "tiktok", "shorts", "youtube" };

        private static readonly Preset[] Table =
        {
            new Preset { Name = "reels", MaxHeight = 1920, Crf = 20 },
            new Preset { Name = "tiktok", MaxHeight = 1920, Crf = 20 },
            // YouTube Shorts: reels/tiktok ile aynı değerler, ayrı ad (G67-b)
            new Preset { Name = "shorts", MaxHeight = 1920, Crf = 20 },
            new Preset { Name = "youtube", MaxHeight = 1080, Crf = 18 }
        };

        public static Preset Find(string name)
        {
            return name == null ? null : Table.FirstOrDefault(p => p.Name == name);
        }

        /// <summary>crf geçerli mi (0–51)? Değilse anlaşılır hata.</summary>
        public static bool CheckCrf(int crf, List<EngineError> errors)
        {
            if (crf >= 0 && crf <= 51) return true;
            errors.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.export.crfIsInvalid", "crf {0} geçersiz.", crf.ToString(CultureInfo.InvariantCulture)),
                Msg.T("engine.export.validRange0510Lossless", "geçerli aralık 0–51 (0 = kayıpsız, 18 = varsayılan, görsel olarak kayıpsıza yakın; 23 = x264 varsayılanı; büyük = daha küçük ama kötü dosya)"), "crf"));
            return false;
        }

        /// <summary>
        /// Hazırı ve açık seçenekleri ExportOptions'a yazar. crf/maxHeight/limiter: kullanıcının AÇIKÇA verdikleri (null = verilmedi).
        /// notes: "açık seçenek hazırı ezdi" gibi bilgi satırları (çağıran raporlar). Hata varsa false.
        /// </summary>
        public static bool Apply(ExportOptions opt, string preset, int? crf, int? maxHeight, bool? limiter, List<EngineError> errors, List<string> notes)
        {
            Preset p = null;
            if (preset != null)
            {
                p = Find(preset);
                if (p == null)
                {
                    string near = Names.OrderBy(n => Distance(preset.ToLowerInvariant(), n)).First();
                    errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.export.unknownPreset", "Bilinmeyen preset: '{0}'.", preset),
                        Msg.T("engine.export.validPresetsDidYouMean", "geçerli presetler: {0}; bunu mu demek istediniz: '{1}'?", string.Join(", ", Names), near), "preset"));
                    return false;
                }
            }
            if (crf.HasValue && !CheckCrf(crf.Value, errors)) return false;

            if (p != null)
            {
                opt.Crf = p.Crf;
                opt.MaxHeight = p.MaxHeight;
                opt.Limiter = true;                // preset verilince sınırlayıcı varsayılan açık
                opt.ForceAudioReencode = true;     // ses her zaman AAC 192k
                if (crf.HasValue && crf.Value != p.Crf) notes.Add("--crf " + crf.Value + " preset '" + p.Name + "' değerini (" + p.Crf + ") ezdi.");
                if (maxHeight.HasValue && maxHeight.Value != p.MaxHeight) notes.Add("--height " + maxHeight.Value + " preset '" + p.Name + "' yüksekliğini (" + p.MaxHeight + ") ezdi.");
                if (limiter.HasValue && !limiter.Value) notes.Add("--limiter off preset '" + p.Name + "' sınırlayıcısını kapattı.");
            }
            if (crf.HasValue) opt.Crf = crf.Value;
            if (maxHeight.HasValue) opt.MaxHeight = maxHeight.Value;
            if (limiter.HasValue) opt.Limiter = limiter.Value;
            return true;
        }

        private static int Distance(string a, string b)
        {
            var prev = new int[b.Length + 1];
            var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                var t = prev; prev = cur; cur = t;
            }
            return prev[b.Length];
        }
    }
}
