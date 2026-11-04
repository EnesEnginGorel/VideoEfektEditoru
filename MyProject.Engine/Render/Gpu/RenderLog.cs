using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// Çizim arka ucu günlüğü: bağlam açılınca TEK satır (tarih | GL_VENDOR | GL_RENDERER | GL_VERSION | arka uç | neden).
    /// %LOCALAPPDATA%\VideoEfektEditoru\logs\render.log; dosya 1 MB'ı geçerse baştan başlanır. Günlük yazılamazsa sessizce atlanır
    /// (günlük yüzünden çizim asla başarısız olmaz).
    /// </summary>
    public static class RenderLog
    {
        private const long MaxBytes = 1024 * 1024;
        private static readonly object Gate = new object();

        /// <summary>Günlük dosyasının yolu (test kancası: null değilse oraya yazılır).</summary>
        public static string PathOverride;

        public static string FilePath
        {
            get
            {
                if (PathOverride != null) return PathOverride;
                string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(root, "VideoEfektEditoru", "logs", "render.log");
            }
        }

        internal static void Write(string vendor, string renderer, string version, string backend, string note)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                + " | " + (vendor ?? "-") + " | " + (renderer ?? "-") + " | " + (version ?? "-") + " | " + backend + (string.IsNullOrEmpty(note) ? "" : " | " + note);
            lock (Gate)
            {
                try
                {
                    string path = FilePath;
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    var fi = new FileInfo(path);
                    if (fi.Exists && fi.Length > MaxBytes) File.Delete(path);
                    File.AppendAllText(path, line + Environment.NewLine, new UTF8Encoding(false));
                }
                catch (Exception) { }
            }
        }
    }
}
