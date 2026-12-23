using System;
using System.Collections.Generic;
using System.Globalization;

namespace MyProject.Video
{
    /// <summary>
    /// Bir videonun çalışma kopyasına nasıl çevrileceğinin kararı (hiçbir şey çalıştırmadan, yalnız VideoInfo'dan).
    /// MediaImporter.Plan üretir.
    /// </summary>
    public sealed class ImportPlan
    {
        /// <summary>Çalışma kopyasının sabit kare hızı.</summary>
        public FrameRate TargetFps { get; private set; }

        /// <summary>Çalışma kopyasının boyutu (görünen yönde, çift sayı, en fazla 1920x1080 / dikeyde 1080x1920).</summary>
        public int Width { get; private set; }
        public int Height { get; private set; }

        /// <summary>HDR (HLG/PQ) → SDR BT.709 ton eşlemesi gerekiyor mu?</summary>
        public bool ToneMap { get; private set; }

        public bool HasAudio { get; private set; }

        /// <summary>G83: kaynak şeffaf; çalışma kopyası alfayı koruyan biçimde (FFV1 bgra, .alpha.mov) yazılır.</summary>
        public bool HasAlpha { get; private set; }

        /// <summary>Tek satır Türkçe özet (insan ve LLM için): "VFR 29,87 → 30/1; döndürme 90°; ..."</summary>
        public string Reason { get; private set; }

        internal ImportPlan(FrameRate targetFps, int width, int height, bool toneMap, bool hasAudio, string reason, bool hasAlpha = false)
        {
            HasAlpha = hasAlpha;
            TargetFps = targetFps;
            Width = width;
            Height = height;
            ToneMap = toneMap;
            HasAudio = hasAudio;
            Reason = reason;
        }

        internal static readonly FrameRate[] StandardRates =
        {
            new FrameRate(24000, 1001), new FrameRate(24, 1), new FrameRate(25, 1), new FrameRate(30000, 1001),
            new FrameRate(30, 1), new FrameRate(50, 1), new FrameRate(60000, 1001), new FrameRate(60, 1)
        };

        internal static ImportPlan Create(VideoInfo info)
        {
            if (info == null) throw new ArgumentNullException("info");

            // Kare hızı: değişken hızlıysa ortalamaya en yakın standart; sabitse standart listedeyse aynen
            FrameRate target;
            if (info.IsVariableFrameRate) target = FrameRate.NearestStandard(info.Fps.Value);
            else if (Array.IndexOf(StandardRates, info.Fps) >= 0) target = info.Fps;
            else target = FrameRate.NearestStandard(info.Fps.Value);

            // Boyut: dikey videoda kutu da dikey (1080x1920), yoksa uzun kenar sınırı yanlış kısa kenara uygulanırdı
            bool portrait = info.DisplayHeight > info.DisplayWidth;
            FrameSize size = portrait ? info.FitWithin(1080, 1920) : info.FitWithin(1920, 1080);

            var parts = new List<string>();
            if (info.IsVariableFrameRate) parts.Add("VFR " + Num(info.Fps.Value) + " → " + target);
            else if (target != info.Fps) parts.Add("kare hızı " + Num(info.Fps.Value) + " → " + target);
            if (info.Rotation != 0) parts.Add("döndürme " + info.Rotation + "°");
            if (info.SampleAspectRatio != "1:1") parts.Add("SAR " + info.SampleAspectRatio + " → kare piksel");
            if (info.IsHdr) parts.Add("HDR (" + (info.ColorTransfer == "arib-std-b67" ? "HLG" : "PQ") + ") → SDR");
            if (size.Width != info.DisplayWidth || size.Height != info.DisplayHeight)
                parts.Add(info.DisplayWidth + "x" + info.DisplayHeight + " → " + size);
            if (!info.HasAudio) parts.Add("ses yok");
            // HDR ton eşlemesi zinciri alfayı taşıyamaz: HDR + alfa (pratikte yok) bugünkü HDR yolundan gider, MediaImporter uyarır
            bool alpha = info.HasAlpha && !info.IsHdr;
            if (alpha) parts.Add("şeffaflık (alfa) korunuyor");
            if (parts.Count == 0) parts.Add("dönüşüm gerekmedi (" + size + ", " + target + "); yalnız standart çalışma biçimine çevrildi");

            return new ImportPlan(target, size.Width, size.Height, info.IsHdr, info.HasAudio, string.Join("; ", parts.ToArray()), alpha);
        }

        // Türkçe ondalık virgül: 29,87
        private static string Num(double value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');
        }
    }
}
