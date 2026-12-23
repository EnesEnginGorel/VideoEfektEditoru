using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace MyProject.Video
{
    /// <summary>ffprobe ile okunan video bilgisi. Boyutlar için Width/Height KODLANMIŞ, DisplayWidth/Height GÖRÜNEN boyuttur.</summary>
    public sealed class VideoInfo
    {
        private const double VfrTolerance = 0.01;

        public string Path { get; private set; }

        /// <summary>Kodlanmış boyut (telefon videosunda 1280x720 olabilir, görünen 720x1280 iken).</summary>
        public int Width { get; private set; }
        public int Height { get; private set; }

        public FrameRate Fps { get; private set; }
        public TimeSpan Duration { get; private set; }
        public long? FrameCount { get; private set; }
        public bool HasAudio { get; private set; }
        public string AudioCodec { get; private set; }
        public bool IsVariableFrameRate { get; private set; }

        /// <summary>Yan veriden gelen döndürme: 0, 90, 180 ya da 270.</summary>
        public int Rotation { get; private set; }
        public string SampleAspectRatio { get; private set; }

        /// <summary>Döndürme ve SAR uygulandıktan sonra ekranda görünen boyut (çift sayı).</summary>
        public int DisplayWidth { get; private set; }
        public int DisplayHeight { get; private set; }

        public string PixelFormat { get; private set; }
        public string ColorTransfer { get; private set; }
        public string ColorPrimaries { get; private set; }
        public string ColorSpace { get; private set; }

        /// <summary>HLG (arib-std-b67) ya da PQ (smpte2084) ise true. Bu katman HDR'yi dönüştürmez, yalnız algılar.</summary>
        public bool IsHdr { get; private set; }

        /// <summary>İlk video akışının kodek adı ("h264", "vp9", "prores", "png"…).</summary>
        public string VideoCodec { get; private set; }

        /// <summary>
        /// G83: karede ŞEFFAFLIK (alfa) kanalı var mı? İki yerden okunur: pix_fmt (rgba, argb, yuva444p12le…) ya da WebM'in
        /// "alpha_mode=1" etiketi. WebM/VP8-VP9'da ffprobe pix_fmt'i "yuv420p" der; alfa ayrı bir yan akıştadır, yalnız etiketten anlaşılır.
        /// </summary>
        public bool HasAlpha { get; private set; }

        private VideoInfo() { }

        public static VideoInfo Probe(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Video yolu boş olamaz.", "path");
            if (!File.Exists(path)) throw new FileNotFoundException("Video dosyası bulunamadı: " + path, path);

            Dictionary<string, string> v = RunProbe(
                "-v error -select_streams v:0 " +
                "-show_entries stream=codec_name,width,height,r_frame_rate,avg_frame_rate,nb_frames,sample_aspect_ratio,pix_fmt,color_transfer,color_primaries,color_space:stream_side_data=rotation:stream_tags=alpha_mode " +
                "-show_entries format=duration -of default=noprint_wrappers=1 " + FfmpegProcess.Quote(path), path);

            int width, height;
            if (!TryInt(v, "width", out width) || !TryInt(v, "height", out height) || width <= 0 || height <= 0)
                throw new InvalidDataException("Dosyada video akışı bulunamadı ya da boyutu okunamadı: " + path);

            var info = new VideoInfo();
            info.Path = path;
            info.Width = width;
            info.Height = height;

            // Kare hızı: sabit hızlı videoda r_frame_rate tam kesirdir; değişken hızlıda ortalama (avg) anlamlıdır.
            FrameRate r, avg;
            bool hasR = FrameRate.TryParse(Get(v, "r_frame_rate"), out r) && r.IsValid;
            bool hasAvg = FrameRate.TryParse(Get(v, "avg_frame_rate"), out avg) && avg.IsValid;
            if (hasR && hasAvg)
            {
                info.IsVariableFrameRate = Math.Abs(r.Value - avg.Value) > VfrTolerance;
                info.Fps = info.IsVariableFrameRate ? avg : r;
            }
            else if (hasAvg) info.Fps = avg;
            else if (hasR) info.Fps = r;
            else throw new InvalidDataException("Videonun kare hızı okunamadı: " + path);

            long frames;
            if (long.TryParse(Get(v, "nb_frames") ?? "", NumberStyles.Integer, CultureInfo.InvariantCulture, out frames) && frames > 0)
                info.FrameCount = frames;

            double seconds;
            if (double.TryParse(Get(v, "duration") ?? "", NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) && seconds >= 0)
                info.Duration = TimeSpan.FromSeconds(seconds);
            else if (info.FrameCount.HasValue)
                info.Duration = TimeSpan.FromSeconds(info.Fps.TimeOfFrame(info.FrameCount.Value));

            // Döndürme: işaret önemsiz, 90'ın katına yuvarla
            double rotation;
            if (double.TryParse(Get(v, "rotation") ?? "", NumberStyles.Float, CultureInfo.InvariantCulture, out rotation))
            {
                int quarter = (int)Math.Round(Math.Abs(rotation) / 90.0);
                info.Rotation = (quarter * 90) % 360;
            }

            // SAR: "0:1" / "N/A" -> 1:1
            string sarText = Get(v, "sample_aspect_ratio");
            double sar;
            if (!TryParseSar(sarText, out sar))
            {
                sar = 1.0;
                sarText = "1:1";
            }
            info.SampleAspectRatio = sarText;

            // Görünen boyut: önce döndürme (90/270'te en-boy takas), sonra SAR genişliğe uygulanır
            bool swap = info.Rotation == 90 || info.Rotation == 270;
            int rotW = swap ? height : width;
            int rotH = swap ? width : height;
            info.DisplayWidth = RoundToEven(rotW * sar);
            info.DisplayHeight = RoundToEven(rotH);

            info.PixelFormat = Get(v, "pix_fmt");
            info.ColorTransfer = Get(v, "color_transfer");
            info.ColorPrimaries = Get(v, "color_primaries");
            info.ColorSpace = Get(v, "color_space");
            info.IsHdr = info.ColorTransfer == "arib-std-b67" || info.ColorTransfer == "smpte2084";
            info.VideoCodec = Get(v, "codec_name");
            info.HasAlpha = IsAlphaPixelFormat(info.PixelFormat) || HasAlphaModeTag(v);

            info.AudioCodec = ProbeAudioCodec(path);
            info.HasAudio = info.AudioCodec != null;
            return info;
        }

        /// <summary>
        /// DisplayWidth x DisplayHeight'i en-boy oranını koruyarak (maxWidth x maxHeight) kutusuna sığdırır.
        /// Büyütmez. Sonuç çift sayıdır (libx264 + yuv420p tek sayı kabul etmez).
        /// Dikey 720x1280 video FitWithin(854,480) -> 270x480 (yatay kutuya ezilmez).
        /// </summary>
        public FrameSize FitWithin(int maxWidth, int maxHeight)
        {
            return Fit(DisplayWidth, DisplayHeight, maxWidth, maxHeight);
        }

        // G83: PNG dizisi de (VideoInfo'su olmadan) aynı kurala göre sığdırılır
        internal static FrameSize Fit(int displayWidth, int displayHeight, int maxWidth, int maxHeight)
        {
            if (maxWidth < 2 || maxHeight < 2)
                throw new ArgumentOutOfRangeException("maxWidth", "Sığdırma kutusu en az 2x2 olmalı (verilen: " + maxWidth + "x" + maxHeight + ").");

            double scale = Math.Min(1.0, Math.Min((double)maxWidth / displayWidth, (double)maxHeight / displayHeight));
            int w = RoundToEven(displayWidth * scale);
            int h = RoundToEven(displayHeight * scale);

            // Çifte yuvarlamak kutuyu 1 piksel aşırabilir (kutu tek sayıysa): bir çift adım geri
            if (w > maxWidth && w > 2) w -= 2;
            if (h > maxHeight && h > 2) h -= 2;
            return new FrameSize(w, h);
        }

        // Alfa kanalı taşıyan ffmpeg piksel biçimlerinin adları hep bu öneklerden biriyle başlar (yuva420p, yuva444p12le, rgba64le, ya16be…).
        private static readonly string[] AlphaFormatPrefixes = { "yuva", "rgba", "bgra", "argb", "abgr", "gbrap", "ya8", "ya16", "ayuv", "vuya" };

        /// <summary>G83: ffmpeg piksel biçimi adında alfa kanalı var mı? (pal8 sayılmaz: GIF zaten görüntü olarak açılır.)</summary>
        public static bool IsAlphaPixelFormat(string pixelFormat)
        {
            if (string.IsNullOrEmpty(pixelFormat)) return false;
            foreach (string prefix in AlphaFormatPrefixes)
                if (pixelFormat.StartsWith(prefix, StringComparison.Ordinal)) return true;
            return false;
        }

        // ffprobe etiketi "TAG:alpha_mode=1" diye yazar; bazı dosyalarda adı büyük harfle gelir
        private static bool HasAlphaModeTag(Dictionary<string, string> values)
        {
            foreach (KeyValuePair<string, string> pair in values)
                if (string.Equals(pair.Key, "TAG:alpha_mode", StringComparison.OrdinalIgnoreCase)) return pair.Value == "1";
            return false;
        }

        /// <summary>
        /// FrameReader'ın kaynağı okumadan önce bilmesi gerekenler (tek ffprobe): renk matrisi (etiketsizse ColorSpace null),
        /// alfa olup olmadığı ve kodek adı. Yalnız bu alanlar doldurulur.
        /// </summary>
        internal static VideoInfo ProbeForReading(string path)
        {
            Dictionary<string, string> v = RunProbe(
                "-v error -select_streams v:0 -show_entries stream=codec_name,pix_fmt,color_space:stream_tags=alpha_mode -of default=noprint_wrappers=1 " + FfmpegProcess.Quote(path), path);
            var info = new VideoInfo();
            info.Path = path;
            info.ColorSpace = Get(v, "color_space");
            info.PixelFormat = Get(v, "pix_fmt");
            info.VideoCodec = Get(v, "codec_name");
            info.HasAlpha = IsAlphaPixelFormat(info.PixelFormat) || HasAlphaModeTag(v);
            return info;
        }

        /// <summary>İlk ses akışının kodek adı; ses yoksa null.</summary>
        internal static string ProbeAudioCodec(string path)
        {
            ProcessOutput o = FfmpegProcess.RunToEnd(FfmpegLocator.FfprobePath,
                "-v error -select_streams a:0 -show_entries stream=codec_name -of csv=p=0 " + FfmpegProcess.Quote(path));
            if (o.ExitCode != 0)
                throw new InvalidDataException("ffprobe ses bilgisini okuyamadı (" + path + "): " + o.Stderr.Trim());
            string codec = o.Stdout.Trim();
            return codec.Length == 0 ? null : codec;
        }

        /// <summary>İlk ses akışının kapsayıcıda yazan süresi (sn); ses yoksa ya da yazmıyorsa null (G39: kesik dosya denetimi).</summary>
        internal static double? ProbeAudioDuration(string path)
        {
            Dictionary<string, string> a = RunProbe(
                "-v error -select_streams a:0 -show_entries stream=duration -of default=noprint_wrappers=1 " + FfmpegProcess.Quote(path), path);
            double seconds;
            if (double.TryParse(Get(a, "duration") ?? "", NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) && seconds > 0) return seconds;
            return null;
        }

        internal static int RoundToEven(double value)
        {
            int even = (int)(Math.Round(value / 2.0, MidpointRounding.AwayFromZero) * 2.0);
            return even < 2 ? 2 : even;
        }

        private static Dictionary<string, string> RunProbe(string arguments, string path)
        {
            ProcessOutput o = FfmpegProcess.RunToEnd(FfmpegLocator.FfprobePath, arguments);
            if (o.ExitCode != 0)
                throw new InvalidDataException("ffprobe videoyu okuyamadı (" + path + "). Dosya bozuk ya da video değil olabilir: " + o.Stderr.Trim());

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in o.Stdout.Split('\n'))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1).Trim();
                values[key] = val;
            }
            return values;
        }

        // "N/A", "unknown" ve boş değerleri null say
        private static string Get(Dictionary<string, string> values, string key)
        {
            string val;
            if (!values.TryGetValue(key, out val)) return null;
            if (val.Length == 0 || val == "N/A" || val == "unknown" || val == "unspecified") return null;
            return val;
        }

        private static bool TryInt(Dictionary<string, string> values, string key, out int result)
        {
            return int.TryParse(Get(values, key) ?? "", NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
        }

        // "32:27" -> 1.185...; geçersiz ya da "0:1" ise false
        private static bool TryParseSar(string text, out double sar)
        {
            sar = 1.0;
            if (text == null) return false;
            string[] parts = text.Split(':', '/');
            int num, den;
            if (parts.Length != 2
                || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out num)
                || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out den)
                || num <= 0 || den <= 0)
                return false;
            sar = (double)num / den;
            return true;
        }
    }
}
