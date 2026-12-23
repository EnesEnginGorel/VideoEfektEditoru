using System;
using System.Collections.Generic;
using System.IO;

namespace MyProject.Video
{
    /// <summary>ffmpeg.exe ve ffprobe.exe'nin yerini bulur: önce exe'nin yanındaki "ffmpeg" klasörü (dağıtım paketi), sonra exe klasörü,
    /// en son PATH. İstenirse yol elle verilir (Override).</summary>
    public static class FfmpegLocator
    {
        private static readonly object Sync = new object();
        private static string _ffmpegPath;
        private static string _ffprobePath;

        public static string FfmpegPath
        {
            get
            {
                lock (Sync)
                {
                    if (_ffmpegPath == null) _ffmpegPath = Find("ffmpeg.exe");
                    return _ffmpegPath;
                }
            }
        }

        public static string FfprobePath
        {
            get
            {
                lock (Sync)
                {
                    if (_ffprobePath == null) _ffprobePath = Find("ffprobe.exe");
                    return _ffprobePath;
                }
            }
        }

        /// <summary>İleride ayarlardan yol verebilmek için: arama yerine bu yolları kullanır.</summary>
        public static void Override(string ffmpegPath, string ffprobePath)
        {
            if (string.IsNullOrWhiteSpace(ffmpegPath)) throw new ArgumentException("ffmpeg yolu boş olamaz.", "ffmpegPath");
            if (string.IsNullOrWhiteSpace(ffprobePath)) throw new ArgumentException("ffprobe yolu boş olamaz.", "ffprobePath");
            if (!File.Exists(ffmpegPath)) throw new FileNotFoundException("ffmpeg bu yolda bulunamadı: " + ffmpegPath, ffmpegPath);
            if (!File.Exists(ffprobePath)) throw new FileNotFoundException("ffprobe bu yolda bulunamadı: " + ffprobePath, ffprobePath);

            lock (Sync)
            {
                _ffmpegPath = ffmpegPath;
                _ffprobePath = ffprobePath;
            }
        }

        private static string Find(string exeName)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string found = Search(exeName, baseDir, Environment.GetEnvironmentVariable("PATH"));
            if (found != null) return found;

            string tool = Path.GetFileNameWithoutExtension(exeName);
            throw new FileNotFoundException(
                tool + " bulunamadı. Uygulama klasöründeki 'ffmpeg' klasörü eksik: paketi zip'ten yeniden, bütün klasörüyle çıkarın (aranan yer: "
                + Path.Combine(baseDir, PackageFolder) + "). Paketsiz kullanıyorsanız kurulum: winget install Gyan.FFmpeg (sonra uygulamayı yeniden başlatın).",
                exeName);
        }

        /// <summary>Dağıtım paketinde ffmpeg'in durduğu alt klasör.</summary>
        public const string PackageFolder = "ffmpeg";

        /// <summary>Arama sırası (saf: ortamı okumaz, sınanabilir). Bulunamazsa null.</summary>
        public static string Search(string exeName, string baseDirectory, string pathVariable)
        {
            var dirs = new List<string> { Path.Combine(baseDirectory, PackageFolder), baseDirectory };
            dirs.AddRange((pathVariable ?? "").Split(Path.PathSeparator));
            foreach (string rawDir in dirs)
            {
                string dir = rawDir.Trim().Trim('"');
                if (dir.Length == 0) continue;
                try
                {
                    string candidate = Path.Combine(dir, exeName);
                    if (File.Exists(candidate)) return candidate;
                }
                catch (ArgumentException)
                {
                    // PATH içindeki geçersiz karakterli girdiyi atla
                }
            }
            return null;
        }
    }
}
