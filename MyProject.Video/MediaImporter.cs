using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace MyProject.Video
{
    /// <summary>İçe aktarma sonucu: önizleme/render/dışa aktarma yalnız WorkingCopyPath'i okur.</summary>
    public sealed class ImportResult
    {
        public string WorkingCopyPath { get; internal set; }

        /// <summary>Çalışma kopyasının ffprobe bilgisi (rotasyon 0, SAR 1:1, SDR, CFR; ColorSpace "bt709").</summary>
        public VideoInfo WorkingInfo { get; internal set; }
        public ImportPlan Plan { get; internal set; }

        /// <summary>true: kopya önceden vardı, ffmpeg çalıştırılmadı.</summary>
        public bool FromCache { get; internal set; }
        public TimeSpan Elapsed { get; internal set; }

        /// <summary>
        /// Dönüştürmeyi durdurmayan sorunlar (G39): kaynakta kod çözme hatası vardı ama kopya doğrulamadan geçti
        /// (kare sayısı tam; bozuk bölüm tekrar/bozuk kare olabilir). Önbellekten gelen sonuçta boştur.
        /// </summary>
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Kullanıcının videosunu BİR KEZ temiz bir "çalışma kopyasına" çevirir (Kdenlive/Shotcut'ın "edit-friendly" dönüştürmesi gibi).
    /// Telefon videolarının tuhaflıkları (VFR, döndürme metaverisi, kare olmayan piksel, HDR, 4K, uzun GOP, çeşitli ses)
    /// burada TEK yerde çözülür; geri kalan kod hep aynı temiz biçimi görür: sabit kare hızı, 0° döndürme, kare piksel,
    /// SDR BT.709, en fazla 1920x1080, yarım saniyede bir anahtar kare, AAC 48 kHz stereo.
    /// </summary>
    public static class MediaImporter
    {
        /// <summary>Dönüşüm kuralları değişirse artırılır: anahtara girdiği için eski kopyalar geçersiz olur.</summary>
        public const int PipelineVersion = 1;

        /// <summary>Bozuk/kesik KAYNAK için öneri (çalışma kopyası değil, kullanıcının dosyası sorunlu).</summary>
        public const string SourceHint = "kaynak video bozuk ya da yarım kopyalanmış olabilir; dosyayı yeniden kopyalayıp (ya da indirip) tekrar içe aktarın";

        private static string _cacheDirectory;

        /// <summary>Çalışma kopyalarının klasörü. Varsayılan %LOCALAPPDATA%\VideoEfektEditoru\media; değiştirilebilir.</summary>
        public static string CacheDirectory
        {
            get
            {
                if (_cacheDirectory == null)
                    _cacheDirectory = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoEfektEditoru", "media");
                return _cacheDirectory;
            }
            set
            {
                if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Önbellek klasörü boş olamaz.", "value");
                _cacheDirectory = value;
            }
        }

        /// <summary>Hiçbir şey çalıştırmadan kararları verir (saf, test edilebilir).</summary>
        public static ImportPlan Plan(VideoInfo info)
        {
            return ImportPlan.Create(info);
        }

        /// <summary>Kaynak dosya için önbellek anahtarı (16 hex karakter). Dosya değişirse (boyut/zaman) anahtar da değişir.</summary>
        public static string CacheKey(string sourcePath)
        {
            var fi = new FileInfo(Path.GetFullPath(sourcePath));
            string text = fi.FullName.ToLowerInvariant() + "|" + fi.Length.ToString(CultureInfo.InvariantCulture)
                + "|" + fi.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)
                + "|" + PipelineVersion.ToString(CultureInfo.InvariantCulture);
            using (SHA1 sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                var sb = new StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        public static ImportResult Import(string sourcePath, IProgress<double> progress = null, CancellationToken ct = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(sourcePath)) throw new ArgumentException("Video yolu boş olamaz.", "sourcePath");
            if (!File.Exists(sourcePath)) throw new FileNotFoundException("Video dosyası bulunamadı: " + sourcePath, sourcePath);
            ct.ThrowIfCancellationRequested();

            var sw = Stopwatch.StartNew();
            string key = CacheKey(sourcePath);
            Directory.CreateDirectory(CacheDirectory);
            string finalPath = Path.Combine(CacheDirectory, key + ".mp4");
            string sidecarPath = Path.Combine(CacheDirectory, key + ".json");
            string partPath = Path.Combine(CacheDirectory, key + ".part.mp4");

            // 1) Önbellek: mp4 + okunabilir sidecar varsa ffmpeg çalıştırmadan dön
            ImportResult cached = TryLoadCached(sourcePath, finalPath, sidecarPath);
            if (cached != null)
            {
                cached.Elapsed = sw.Elapsed;
                if (progress != null) progress.Report(1.0);
                return cached;
            }

            // 2) Plan
            VideoInfo source = VideoInfo.Probe(sourcePath);
            ImportPlan plan = Plan(source);
            if (plan.ToneMap && !FfmpegCapabilities.HasFilter("zscale"))
                throw new InvalidOperationException(
                    "Bu video HDR; dönüştürmek için ffmpeg'in 'full' derlemesi gerekir (zscale yok). Kurulum: winget install Gyan.FFmpeg");

            // 3) .part dosyasına yaz; hata/iptalde sil
            bool moved = false;
            try
            {
                if (File.Exists(partPath)) File.Delete(partPath);
                string stderr = RunFfmpeg(sourcePath, partPath, source, plan, progress, ct);
                string ffmpegTail = FrameReadOutcome.TailLines(stderr, 3);

                // 4) Doğrula, sonra taşı, en son sidecar (önbellekte yarım dosya olmaz).
                // ÖLÇÜM (G39): kesik kaynakta ffmpeg 0 ile çıkar; kopyayı yakalayan kare sayısı kontrolüdür (Validate, ±2 kare).
                VideoInfo work = VideoInfo.Probe(partPath);
                string problem = Validate(work, plan, source);
                if (problem != null)
                    throw new InvalidDataException("Çalışma kopyası doğrulamadan geçemedi: " + problem + " (kaynak: " + sourcePath + ")."
                        + (ffmpegTail.Length > 0 ? " ffmpeg: " + ffmpegTail + "." : "") + " İpucu: " + SourceHint + ".");

                if (File.Exists(finalPath)) File.Delete(finalPath);
                File.Move(partPath, finalPath);
                moved = true;
                WriteSidecar(sidecarPath, sourcePath, plan, new FileInfo(finalPath).Length);

                ct.ThrowIfCancellationRequested();
                var result = new ImportResult
                {
                    WorkingCopyPath = finalPath,
                    WorkingInfo = VideoInfo.Probe(finalPath),
                    Plan = plan,
                    FromCache = false,
                    Elapsed = sw.Elapsed
                };
                if (ffmpegTail.Length > 0)
                    result.Warnings.Add("Kaynak videoda kod çözme hatası var; çalışma kopyası tam süreli ama bazı kareler bozuk ya da tekrar olabilir. ffmpeg: "
                        + ffmpegTail + " (kaynak: " + sourcePath + ").");
                return result;
            }
            catch
            {
                // İptal ya da hata: kopya yarım/geçersiz kalmasın
                DeleteQuietly(partPath);
                if (moved) { DeleteQuietly(finalPath); DeleteQuietly(sidecarPath); }
                throw;
            }
        }

        // ---------- ffmpeg ----------

        /// <returns>ffmpeg'in stderr metni ("-v error": boş değilse kod çözme hatası olmuştur).</returns>
        private static string RunFfmpeg(string sourcePath, string partPath, VideoInfo source, ImportPlan plan, IProgress<double> progress, CancellationToken ct)
        {
            string args = BuildArguments(sourcePath, partPath, source, plan);
            double totalSeconds = source.Duration.TotalSeconds;
            double lastReported = -1;

            using (FfmpegProcess ff = FfmpegProcess.Start(FfmpegLocator.FfmpegPath, args, false, true))
            using (ct.Register(() => ff.Kill()))
            {
                // -progress pipe:1 satır satır "anahtar=değer" yazar; out_time_us işlenen süre (mikrosaniye)
                string line;
                while ((line = ff.Process.StandardOutput.ReadLine()) != null)
                {
                    double value = -1;
                    if (line.StartsWith("out_time_us=", StringComparison.Ordinal))
                    {
                        long us;
                        if (long.TryParse(line.Substring(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out us) && us >= 0 && totalSeconds > 0)
                            value = Math.Min(1.0, us / 1000000.0 / totalSeconds);
                    }
                    else if (line == "progress=end") value = 1.0;

                    // İlerleme azalmaz
                    if (value > lastReported && progress != null)
                    {
                        lastReported = value;
                        progress.Report(value);
                    }
                    else if (value > lastReported) lastReported = value;
                }
                ff.Process.WaitForExit(); // asenkron stderr'in bitmesini de bekler

                ct.ThrowIfCancellationRequested();
                if (ff.Process.ExitCode != 0)
                    throw new InvalidOperationException("ffmpeg videoyu çalışma kopyasına çeviremedi (çıkış kodu " + ff.Process.ExitCode + "): " + ff.Stderr.Trim()
                        + " İpucu: " + SourceHint + ".");
                return ff.Stderr;
            }
        }

        internal static string BuildArguments(string sourcePath, string partPath, VideoInfo source, ImportPlan plan)
        {
            // Yarım saniyede bir anahtar kare. Aşağı yuvarlanır: 25 fps'te round(12,5)=13 kare = 0,52 sn olurdu (sınır 0,5 sn).
            int gop = Math.Max(1, (int)Math.Floor(plan.TargetFps.Value / 2.0));

            // Süzgeç zinciri (sırayla):
            //  HDR ise: doğrusal ışığa çevir -> 32-bit float RGB -> BT.709 ana renkler -> Hable ton eşlemesi (parlak HDR tepeleri
            //           SDR aralığına yumuşakça sıkıştırılır) -> BT.709 gama/matris/TV aralığı -> yuv420p
            //  fps:    kareleri sabit aralığa oturtur (VFR -> CFR)
            //  scale:  görünen boyuta çeker (döndürmeyi ffmpeg kendiliğinden uygular, SAR burada kare piksele düzelir)
            //  setsar=1, setparams: kare özelliklerini açıkça BT.709/TV yazar (ffmpeg 8 kodlayıcı seçeneklerini karedeki etiketle ezer)
            var filter = new StringBuilder();
            if (plan.ToneMap)
                filter.Append("zscale=t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0,"
                    + "zscale=t=bt709:m=bt709:r=tv,format=yuv420p,");
            // Etiketsiz SDR: ffmpeg BT.601 varsayar; HD için BT.709 doğru (FrameReader ile aynı mantık)
            string matrix = (!plan.ToneMap && source.ColorSpace == null) ? ":in_color_matrix=bt709" : "";
            filter.Append("fps=").Append(plan.TargetFps)
                .Append(",scale=").Append(FfmpegProcess.Inv(plan.Width)).Append(':').Append(FfmpegProcess.Inv(plan.Height))
                .Append(":flags=bicubic").Append(matrix)
                .Append(",setsar=1,format=yuv420p,setparams=colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv");

            string audio = plan.HasAudio ? "-c:a aac -b:a 192k -ar 48000 -ac 2" : "-an";

            return "-nostdin -v error -y -i " + FfmpegProcess.Quote(sourcePath)
                + " -map 0:v:0 -map 0:a:0? -vf " + FfmpegProcess.Quote(filter.ToString())
                + " -fps_mode cfr -c:v libx264 -preset veryfast -crf 16 -g " + FfmpegProcess.Inv(gop) + " -bf 0 -pix_fmt yuv420p"
                + " -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv "
                + audio + " -movflags +faststart -progress pipe:1 -nostats -stats_period 0.1 "
                + FfmpegProcess.Quote(partPath);
        }

        // ---------- Doğrulama ----------

        /// <summary>Kopya plana uyuyor mu? Uymayan kontrolü yazar; her şey uyuyorsa null.</summary>
        private static string Validate(VideoInfo work, ImportPlan plan, VideoInfo source)
        {
            if (work.IsVariableFrameRate) return "kare hızı hâlâ değişken (VFR)";
            if (work.Fps != plan.TargetFps) return "kare hızı " + work.Fps + ", beklenen " + plan.TargetFps;
            if (work.Rotation != 0) return "döndürme " + work.Rotation + "°, beklenen 0°";
            if (work.SampleAspectRatio != "1:1") return "SAR " + work.SampleAspectRatio + ", beklenen 1:1";
            if (work.IsHdr) return "kopya hâlâ HDR";
            if (work.DisplayWidth != plan.Width || work.DisplayHeight != plan.Height)
                return "boyut " + work.DisplayWidth + "x" + work.DisplayHeight + ", beklenen " + plan.Width + "x" + plan.Height;

            double seconds = source.Duration.TotalSeconds;
            double expected = seconds * plan.TargetFps.Value;
            long frames = work.FrameCount.HasValue ? work.FrameCount.Value : (long)Math.Round(work.Duration.TotalSeconds * plan.TargetFps.Value);
            if (Math.Abs(frames - expected) > 2)
                return "kare sayısı " + frames + ", beklenen yaklaşık " + expected.ToString("F1", CultureInfo.InvariantCulture) + " (±2)";

            if (work.HasAudio != plan.HasAudio) return "ses " + (work.HasAudio ? "var" : "yok") + ", beklenen " + (plan.HasAudio ? "var" : "yok");
            return null;
        }

        // ---------- Önbellek ----------

        private static ImportResult TryLoadCached(string sourcePath, string finalPath, string sidecarPath)
        {
            if (!File.Exists(finalPath) || !File.Exists(sidecarPath)) return null;
            try
            {
                JObject sidecar = JObject.Parse(File.ReadAllText(sidecarPath, Encoding.UTF8));
                if ((int?)sidecar["pipelineVersion"] != PipelineVersion) return null;
                // G39: yarım/kesik kopya "hazır" sanılmasın. Alan yoksa (G39 öncesi sidecar) boyut denetimi atlanır.
                long? size = (long?)sidecar["workingSizeBytes"];
                if (size.HasValue && new FileInfo(finalPath).Length != size.Value) return null;

                VideoInfo work = VideoInfo.Probe(finalPath);
                int w = (int)sidecar["plan"]["width"];
                int h = (int)sidecar["plan"]["height"];
                FrameRate fps = FrameRate.Parse((string)sidecar["plan"]["targetFps"]);
                var plan = new ImportPlan(fps, w, h, (bool)sidecar["plan"]["toneMap"], (bool)sidecar["plan"]["hasAudio"], (string)sidecar["plan"]["reason"]);
                return new ImportResult { WorkingCopyPath = finalPath, WorkingInfo = work, Plan = plan, FromCache = true };
            }
            catch (Exception ex)
            {
                // Bozuk sidecar/kopya: önbellek yokmuş gibi yeniden üret
                if (ex is IOException || ex is InvalidDataException || ex is FormatException || ex is InvalidCastException
                    || ex is NullReferenceException || ex is Newtonsoft.Json.JsonException || ex is ArgumentException || ex is UnauthorizedAccessException)
                    return null;
                throw;
            }
        }

        private static void WriteSidecar(string sidecarPath, string sourcePath, ImportPlan plan, long workingSizeBytes)
        {
            var json = new JObject
            {
                { "schemaVersion", 1 },
                { "pipelineVersion", PipelineVersion },
                // G39: kopya sonradan kesilirse (disk doldu, yarım kopyalandı) boyut tutmaz ve kopya yeniden üretilir
                { "workingSizeBytes", workingSizeBytes },
                { "sourcePath", Path.GetFullPath(sourcePath) },
                { "ffmpegVersion", FfmpegCapabilities.Version },
                { "createdUtc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) },
                {
                    "plan", new JObject
                    {
                        { "targetFps", plan.TargetFps.ToString() },
                        { "width", plan.Width },
                        { "height", plan.Height },
                        { "toneMap", plan.ToneMap },
                        { "hasAudio", plan.HasAudio },
                        { "reason", plan.Reason }
                    }
                }
            };
            File.WriteAllText(sidecarPath, json.ToString(), new UTF8Encoding(false));
        }

        private static void DeleteQuietly(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
