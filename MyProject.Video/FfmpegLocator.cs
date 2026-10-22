using System;
using System.IO;

namespace MyProject.Video
{
    /// <summary>ffmpeg.exe ve ffprobe.exe'nin yerini bulur (önce PATH, istenirse elle verilen yol).</summary>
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

        /// <summary>İleride ayarlardan yol verebilmek için: PATH araması yerine bu yolları kullanır.</summary>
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
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string rawDir in path.Split(Path.PathSeparator))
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

            string tool = Path.GetFileNameWithoutExtension(exeName);
            throw new FileNotFoundException(
                tool + " bulunamadı. Kurulum: winget install Gyan.FFmpeg (kurduktan sonra uygulamayı yeniden başlatın ki PATH yenilensin).",
                exeName);
        }
    }
}
