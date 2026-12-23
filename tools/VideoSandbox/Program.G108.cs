using System.IO;
using MyProject.Video;

namespace VideoSandbox
{
    internal static partial class Program
    {
        /// <summary>G108: paketteki ffmpeg, bilgisayarda kurulu olandan önce gelir. Boş dosyalarla sınanır, süreç başlatılmaz.</summary>
        private static void StepG108()
        {
            string root = Path.Combine(_work, "g108 paket");
            string app = Path.Combine(root, "uygulama"), packed = Path.Combine(app, FfmpegLocator.PackageFolder), onPath = Path.Combine(root, "yol");
            Directory.CreateDirectory(packed);
            Directory.CreateDirectory(onPath);
            string path = "\"" + onPath + "\";;C:\\olmayan|klasor";   // tırnaklı, boş ve geçersiz girdiler aramayı bozmaz

            Check("G108 hiçbir yerde yoksa null", FfmpegLocator.Search("ffmpeg.exe", app, path) == null);
            string third = Touch(onPath), second, first;
            Check("G108 yalnız PATH'te: oradan", FfmpegLocator.Search("ffmpeg.exe", app, path) == third);
            second = Touch(app);
            Check("G108 exe klasörü PATH'ten önce", FfmpegLocator.Search("ffmpeg.exe", app, path) == second);
            first = Touch(packed);
            Check("G108 exe yanındaki ffmpeg klasörü en önce", FfmpegLocator.Search("ffmpeg.exe", app, path) == first);
            Check("bilerek-boz: G108 PATH boşken de paketteki bulunur, ffprobe yoksa bulunmaz",
                FfmpegLocator.Search("ffmpeg.exe", app, null) == first && FfmpegLocator.Search("ffprobe.exe", app, null) == null);
        }

        private static string Touch(string directory)
        {
            string file = Path.Combine(directory, "ffmpeg.exe");
            File.WriteAllBytes(file, new byte[0]);
            return file;
        }
    }
}
