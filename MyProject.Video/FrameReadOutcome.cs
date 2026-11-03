using System;
using System.Collections.Generic;

namespace MyProject.Video
{
    /// <summary>
    /// ffmpeg okuma sürecinin sonu: çıkış kodu + okunan/beklenen kare + stderr özeti.
    /// ÖLÇÜM (G39): ffmpeg kesik ya da içi bozuk dosyada çoğu zaman 0 ile çıkar; kesik dosyada kareler EKSİK gelir,
    /// içi bozuk dosyada fps filtresi boşluğu tekrar karelerle doldurur ve yalnız stderr'de iz kalır.
    /// Bu yüzden karar üç bilgiye birden bakar: çıkış kodu, kare sayısı, stderr.
    /// </summary>
    public sealed class FrameReadOutcome
    {
        /// <summary>Okunan kare beklenenden bundan FAZLA eksikse okuma başarısızdır (süre yuvarlaması ±2 kare olabilir).</summary>
        public const int DefaultFrameTolerance = 2;

        public int ExitCode { get; private set; }

        /// <summary>ffmpeg kendi isteğiyle 0 koduyla bitti (öldürülmedi, hata koduyla çıkmadı).</summary>
        public bool CompletedNormally { get { return ExitCode == 0; } }

        public long FramesRead { get; private set; }

        /// <summary>Beklenen kare sayısı; bilinmiyorsa -1 (o zaman kare denetimi yapılmaz).</summary>
        public long ExpectedFrames { get; private set; }

        public int FrameTolerance { get; private set; }

        /// <summary>Akış ortasında bitti: son karenin yalnız bir kısmı geldi (bayt).</summary>
        public int PartialTailBytes { get; private set; }

        /// <summary>ffmpeg'in tüm stderr metni ("-v error" ile çalıştığı için her satır bir hatadır).</summary>
        public string Stderr { get; private set; }

        /// <summary>stderr'in son 3 dolu satırı, " | " ile birleşik (mesajlarda gösterilir).</summary>
        public string StderrTail { get; private set; }

        public long MissingFrames
        {
            get { return ExpectedFrames < 0 ? 0 : Math.Max(0, ExpectedFrames - FramesRead); }
        }

        /// <summary>ffmpeg en az bir kod çözme/okuma hatası yazdı.</summary>
        public bool HasDecodeErrors { get { return StderrTail.Length > 0; } }

        /// <summary>Başarısız: çıkış kodu 0 değil ya da kareler toleranstan fazla eksik.</summary>
        public bool Failed
        {
            get { return !CompletedNormally || (ExpectedFrames >= 0 && MissingFrames > FrameTolerance); }
        }

        /// <summary>Başarılı ama uyarı: kareler tam, stderr'de kod çözme hatası var (görüntüde bozuk/tekrar kareler olabilir).</summary>
        public bool HasWarning { get { return !Failed && HasDecodeErrors; } }

        /// <summary>Kullanıcıya önerilecek düzeltme (Failed ya da HasWarning iken anlamlı).</summary>
        public const string Hint = "video dosyası bozuk ya da kesik olabilir; videoyu yeniden içe aktarmayı deneyin";

        public FrameReadOutcome(int exitCode, long framesRead, long expectedFrames, int frameTolerance, int partialTailBytes, string stderr)
        {
            ExitCode = exitCode;
            FramesRead = framesRead;
            ExpectedFrames = expectedFrames;
            FrameTolerance = Math.Max(0, frameTolerance);
            PartialTailBytes = partialTailBytes;
            Stderr = stderr ?? "";
            StderrTail = TailLines(Stderr, 3);
        }

        /// <summary>
        /// İnsan için tek cümle: ne oldu + kare sayısı + ffmpeg'in son 3 satırı. Sorun yoksa "sorun yok" cümlesi.
        /// </summary>
        public string Describe()
        {
            string frames = ExpectedFrames >= 0
                ? FramesRead + "/" + ExpectedFrames + " kare okundu"
                : FramesRead + " kare okundu";
            string text;
            if (!CompletedNormally)
                text = "ffmpeg videoyu okurken yarıda kesildi (çıkış kodu " + ExitCode + "; " + frames + ").";
            else if (ExpectedFrames >= 0 && MissingFrames > FrameTolerance)
                text = "Video eksik okundu: " + frames + ", " + MissingFrames + " kare eksik (ffmpeg 0 koduyla çıktı ama dosyanın sonuna ulaşamadı).";
            else if (HasDecodeErrors)
                text = "Video okundu (" + frames + ") ama ffmpeg kod çözme hatası bildirdi: bazı kareler bozuk ya da tekrar olabilir.";
            else
                return "Video sorunsuz okundu (" + frames + ").";
            if (HasDecodeErrors) text += " ffmpeg: " + StderrTail;
            return text;
        }

        /// <summary>Metnin son count dolu satırı, " | " ile birleşik; boşsa "".</summary>
        public static string TailLines(string text, int count)
        {
            if (string.IsNullOrEmpty(text) || count < 1) return "";
            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var kept = new List<string>();
            for (int i = lines.Length - 1; i >= 0 && kept.Count < count; i--)
            {
                string l = lines[i].Trim();
                if (l.Length > 0) kept.Insert(0, l);
            }
            return string.Join(" | ", kept);
        }
    }
}
