using System;
using System.Collections.Generic;

namespace MyProject.Video
{
    /// <summary>Kurulu ffmpeg'in neleri desteklediği (hangi filtreler var, sürüm). Sonuç bir kez sorulur, önbelleğe alınır.</summary>
    public static class FfmpegCapabilities
    {
        private static readonly object Sync = new object();
        private static HashSet<string> _filters;
        private static string _version;

        /// <summary>Filtre var mı? Örn. HasFilter("zscale") (HDR dönüşümü için gerekir), HasFilter("tonemap").</summary>
        public static bool HasFilter(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            lock (Sync)
            {
                if (_filters == null) _filters = LoadFilters();
                return _filters.Contains(name.Trim());
            }
        }

        /// <summary>"ffmpeg -version" çıktısının ilk satırı (sidecar dosyasına yazılır).</summary>
        public static string Version
        {
            get
            {
                lock (Sync)
                {
                    if (_version == null)
                    {
                        ProcessOutput o = FfmpegProcess.RunToEnd(FfmpegLocator.FfmpegPath, "-hide_banner -version");
                        string text = (o.Stdout ?? "").Trim();
                        int nl = text.IndexOf('\n');
                        _version = (nl >= 0 ? text.Substring(0, nl) : text).Trim();
                    }
                    return _version;
                }
            }
        }

        private static HashSet<string> LoadFilters()
        {
            ProcessOutput o = FfmpegProcess.RunToEnd(FfmpegLocator.FfmpegPath, "-hide_banner -filters");
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (string line in (o.Stdout ?? "").Split('\n'))
            {
                // Satır biçimi: " .S zscale            V->V       ..."  -> ilk sözcük bayraklar (3 karakter), İKİNCİ sözcük filtre adı
                string[] words = line.Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                // (bayrak sütunu 2-3 karakter: ".S", "TSC"; açıklama satırlarında ikinci sözcük "=")
                if (words.Length >= 3 && words[0].Length <= 3 && words[1] != "=") set.Add(words[1]);
            }
            return set;
        }
    }
}
