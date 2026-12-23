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

        /// <summary>
        /// G83: ALFALI çalışma kopyasının ad eki (FFV1 bgra, MOV). Alfasız kopya eskisi gibi "&lt;anahtar&gt;.mp4".
        /// Kare okuyucu şeffaf olduğunu bu ekten bilir; eki yalnız MediaImporter ve ReverseProxy verir.
        /// </summary>
        public const string AlphaSuffix = ".alpha.mov";

        /// <summary>PNG dizisinin varsayılan kare hızı.</summary>
        public const int DefaultSequenceFps = 30;

        /// <summary>G83: yol bir alfalı çalışma kopyası mı?</summary>
        public static bool IsAlphaWorkingCopy(string path)
        {
            return path != null && path.EndsWith(AlphaSuffix, StringComparison.OrdinalIgnoreCase);
        }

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
            return Hash(text);
        }

        private static string Hash(string text)
        {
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

            // 1) Önbellek: mp4 (ya da alfalı mov) + okunabilir sidecar varsa ffmpeg çalıştırmadan dön
            string alphaPath = Path.Combine(CacheDirectory, key + AlphaSuffix);
            string alphaSidecarPath = Path.Combine(CacheDirectory, key + ".alpha.json");
            ImportResult cached = TryLoadCached(sourcePath, alphaPath, alphaSidecarPath) ?? TryLoadOpaqueCached(sourcePath, finalPath, sidecarPath);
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

            // G83: şeffaf kaynak alfayı koruyan biçime yazılır; alfasız kaynağın yolu ve komut satırı eskisiyle aynı
            if (plan.HasAlpha)
            {
                finalPath = alphaPath;
                sidecarPath = alphaSidecarPath;
                partPath = Path.Combine(CacheDirectory, key + ".part" + AlphaSuffix);
            }

            string args = BuildArguments(sourcePath, partPath, source, plan);   // eksik çözücü burada anlaşılır hata verir
            double expectedFrames = source.Duration.TotalSeconds * plan.TargetFps.Value;
            ImportResult result = Produce(sourcePath, args, partPath, finalPath, sidecarPath, plan, source.HasAlpha,
                source.Duration.TotalSeconds, expectedFrames, 2, sw, progress, ct);
            if (source.HasAlpha && !plan.HasAlpha)
                result.Warnings.Add("Video HDR ve şeffaf: HDR dönüşümü alfayı taşıyamadığı için şeffaflık atıldı. Şeffaf katman için SDR dışa aktarın.");
            return result;
        }

        /// <summary>
        /// G83: PNG dizisini (dizinin herhangi bir karesinin yolu verilir) alfalı çalışma kopyasına çevirir. Kare hızı
        /// çağırandan gelir (dosyalarda yazmaz). Dizi ilk delikte durur; uyarı ImportResult.Warnings'e yazılır.
        /// Dizi değilse ya da kare boyutları farklıysa anlaşılır hata.
        /// </summary>
        public static ImportResult ImportSequence(string framePath, FrameRate fps, IProgress<double> progress = null, CancellationToken ct = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(framePath)) throw new ArgumentException("PNG yolu boş olamaz.", "framePath");
            if (!File.Exists(framePath)) throw new FileNotFoundException("PNG dosyası bulunamadı: " + framePath, framePath);
            if (!fps.IsValid || fps.Value < 1 || fps.Value > 240)
                throw new ArgumentException("PNG dizisinin kare hızı 1–240 arasında olmalı (verilen: " + fps + "). Örnek: \"30\" ya da \"30000/1001\".", "fps");
            ct.ThrowIfCancellationRequested();

            PngSequenceInfo sequence = PngSequence.Detect(framePath);
            if (sequence == null)
                throw new InvalidOperationException("'" + Path.GetFileName(framePath) + "' bir PNG dizisinin parçası değil: aynı klasörde aynı önekli ve aynı basamak "
                    + "sayılı en az 2 dosya gerekir (ör. kare_0001.png, kare_0002.png). Tek resim olarak ekleyebilirsiniz.");
            PngHeader header = sequence.CheckSameSize();

            var sw = Stopwatch.StartNew();
            string key = SequenceCacheKey(sequence, fps);
            Directory.CreateDirectory(CacheDirectory);
            string finalPath = Path.Combine(CacheDirectory, key + AlphaSuffix);
            string sidecarPath = Path.Combine(CacheDirectory, key + ".alpha.json");
            string partPath = Path.Combine(CacheDirectory, key + ".part" + AlphaSuffix);

            ImportResult result = TryLoadCached(sequence.Files[0], finalPath, sidecarPath);
            if (result != null)
            {
                result.Elapsed = sw.Elapsed;
                if (progress != null) progress.Report(1.0);
            }
            else
            {
                // Boyut videolarla aynı kurala uyar: en fazla 1920x1080 (dikeyde 1080x1920), çift sayı
                int w = VideoInfo.RoundToEven(header.Width), h = VideoInfo.RoundToEven(header.Height);
                FrameSize size = h > w ? VideoInfo.Fit(w, h, 1080, 1920) : VideoInfo.Fit(w, h, 1920, 1080);
                string reason = "PNG dizisi " + sequence.RangeText + " (" + sequence.Count + " kare, " + fps + " fps); şeffaflık (alfa) korunuyor";
                var plan = new ImportPlan(fps, size.Width, size.Height, false, false, reason, true);

                string args = "-nostdin -v error -y -framerate " + fps + " -start_number " + sequence.FirstNumber.ToString(CultureInfo.InvariantCulture)
                    + " -pattern_type sequence -i " + FfmpegProcess.Quote(sequence.Pattern)
                    + " -frames:v " + FfmpegProcess.Inv(sequence.Count)
                    + AlphaOutputArguments(partPath, plan, header.Width != size.Width || header.Height != size.Height, "");
                double seconds = fps.TimeOfFrame(sequence.Count);
                result = Produce(sequence.Files[0], args, partPath, finalPath, sidecarPath, plan, true, seconds, sequence.Count, 0, sw, progress, ct);
            }
            if (sequence.Warning != null) result.Warnings.Add(sequence.Warning);
            return result;
        }

        // Dizinin anahtarı: herhangi bir karesi değişirse (boyut/zaman), kare eklenir/silinirse ya da fps değişirse yeni kopya
        private static string SequenceCacheKey(PngSequenceInfo sequence, FrameRate fps)
        {
            var sb = new StringBuilder("png-dizisi|").Append(Path.GetFullPath(sequence.Files[0]).ToLowerInvariant())
                .Append('|').Append(fps.ToString()).Append('|').Append(PipelineVersion.ToString(CultureInfo.InvariantCulture));
            foreach (string file in sequence.Files)
            {
                var fi = new FileInfo(file);
                sb.Append('|').Append(fi.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(fi.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture));
            }
            return Hash(sb.ToString());
        }

        // ffmpeg → .part → doğrula → taşı → sidecar. Hata/iptalde yarım dosya kalmaz.
        private static ImportResult Produce(string sourcePath, string args, string partPath, string finalPath, string sidecarPath, ImportPlan plan, bool sourceHasAlpha,
            double totalSeconds, double expectedFrames, int frameTolerance, Stopwatch sw, IProgress<double> progress, CancellationToken ct)
        {
            // 3) .part dosyasına yaz; hata/iptalde sil
            bool moved = false;
            try
            {
                if (File.Exists(partPath)) File.Delete(partPath);
                string stderr = RunFfmpeg(args, totalSeconds, progress, ct);
                string ffmpegTail = FrameReadOutcome.TailLines(stderr, 3);

                // 4) Doğrula, sonra taşı, en son sidecar (önbellekte yarım dosya olmaz).
                // ÖLÇÜM (G39): kesik kaynakta ffmpeg 0 ile çıkar; kopyayı yakalayan kare sayısı kontrolüdür (Validate, ±2 kare).
                VideoInfo work = VideoInfo.Probe(partPath);
                string problem = Validate(work, plan, expectedFrames, frameTolerance);
                if (problem != null)
                    throw new InvalidDataException("Çalışma kopyası doğrulamadan geçemedi: " + problem + " (kaynak: " + sourcePath + ")."
                        + (ffmpegTail.Length > 0 ? " ffmpeg: " + ffmpegTail + "." : "") + " İpucu: " + SourceHint + ".");

                if (File.Exists(finalPath)) File.Delete(finalPath);
                File.Move(partPath, finalPath);
                moved = true;
                WriteSidecar(sidecarPath, sourcePath, plan, new FileInfo(finalPath).Length, sourceHasAlpha);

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
        private static string RunFfmpeg(string args, double totalSeconds, IProgress<double> progress, CancellationToken ct)
        {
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
            if (plan.HasAlpha) return BuildAlphaArguments(sourcePath, partPath, source, plan);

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

        // G83: alfalı kaynak → FFV1 bgra (kayıpsız RGB + alfa). Ses alfasız yolla aynı.
        private static string BuildAlphaArguments(string sourcePath, string partPath, VideoInfo source, ImportPlan plan)
        {
            string decoder = AlphaDecoderArguments(source, FfmpegCapabilities.HasDecoder);
            bool swap = source.Rotation == 90 || source.Rotation == 270;
            bool resize = plan.Width != (swap ? source.Height : source.Width) || plan.Height != (swap ? source.Width : source.Height);
            // Etiketsiz YUV: BT.709 (alfasız yolla aynı kural). VP8 istisna: biçim tanımı gereği hep BT.601'dir; çözücü kareyi
            // öyle etiketler, BT.709 zorlamak renkleri kaydırır (yeşil 255 → 215).
            string matrix = source.ColorSpace == null && source.VideoCodec != "vp8" ? ":in_color_matrix=bt709" : "";
            string audio = plan.HasAudio ? " -c:a aac -b:a 192k -ar 48000 -ac 2" : " -an";

            return "-nostdin -v error -y " + decoder + "-i " + FfmpegProcess.Quote(sourcePath) + " -map 0:v:0 -map 0:a:0?"
                + AlphaOutputArguments(partPath, plan, resize, matrix, "fps=" + plan.TargetFps + ",", audio);
        }

        // Alfalı kopyanın ortak çıkış argümanları (video ve PNG dizisi)
        private static string AlphaOutputArguments(string partPath, ImportPlan plan, bool resize, string matrix, string prefilter = "", string audio = " -an")
        {
            string scale = "scale=" + FfmpegProcess.Inv(plan.Width) + ":" + FfmpegProcess.Inv(plan.Height) + ":flags=bicubic";
            // Küçültme/büyütme DÜZ alfayla yapılırsa saydam piksellerin (çoğu siyah) rengi kenara karışır: koyu saçak.
            // Önce renk alfa ile çarpılır, ölçeklenir, sonra geri bölünür (çalışma kopyası yine düz alfa saklar).
            string chain = resize
                ? (matrix.Length > 0 ? "scale=in_color_matrix=bt709," : "") + "format=gbrap,premultiply=inplace=1," + scale + ",unpremultiply=inplace=1"
                : scale + matrix;
            // -g 1: her kare anahtar (atlama anında); -slices 16: çok çekirdekte hızlı okuma; -slicecrc 1: bozulma fark edilir
            return " -vf " + FfmpegProcess.Quote(prefilter + chain + ",setsar=1,format=bgra")
                + " -fps_mode cfr -c:v ffv1 -level 3 -g 1 -slices 16 -slicecrc 1 -pix_fmt bgra" + audio
                + " -progress pipe:1 -nostats -stats_period 0.1 " + FfmpegProcess.Quote(partPath);
        }

        /// <summary>
        /// G83: alfalı WebM için girişten ÖNCE zorlanacak çözücü ("-c:v libvpx-vp9 " / "-c:v libvpx "), gerekmiyorsa "".
        /// ffmpeg'in kendi VP8/VP9 çözücüsü alfayı sessizce ATAR. Çözücü yoksa kurulum önerili hata.
        /// </summary>
        public static string AlphaDecoderArguments(VideoInfo source, Func<string, bool> hasDecoder)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (!source.HasAlpha) return "";
            string decoder = source.VideoCodec == "vp9" ? "libvpx-vp9" : source.VideoCodec == "vp8" ? "libvpx" : null;
            if (decoder == null) return "";
            if (!hasDecoder(decoder))
                throw new InvalidOperationException("Bu video şeffaf WebM (" + source.VideoCodec.ToUpperInvariant() + "); kurulu ffmpeg'de '" + decoder
                    + "' çözücüsü olmadığı için şeffaflık okunamıyor. ffmpeg'in 'full' derlemesini kurun: winget install Gyan.FFmpeg");
            return "-c:v " + decoder + " ";
        }

        // ---------- Doğrulama ----------

        /// <summary>Kopya plana uyuyor mu? Uymayan kontrolü yazar; her şey uyuyorsa null.</summary>
        private static string Validate(VideoInfo work, ImportPlan plan, double expected, int tolerance)
        {
            if (work.IsVariableFrameRate) return "kare hızı hâlâ değişken (VFR)";
            if (work.Fps != plan.TargetFps) return "kare hızı " + work.Fps + ", beklenen " + plan.TargetFps;
            if (work.Rotation != 0) return "döndürme " + work.Rotation + "°, beklenen 0°";
            if (work.SampleAspectRatio != "1:1") return "SAR " + work.SampleAspectRatio + ", beklenen 1:1";
            if (work.IsHdr) return "kopya hâlâ HDR";
            if (work.DisplayWidth != plan.Width || work.DisplayHeight != plan.Height)
                return "boyut " + work.DisplayWidth + "x" + work.DisplayHeight + ", beklenen " + plan.Width + "x" + plan.Height;

            if (plan.HasAlpha && !work.HasAlpha) return "kopyada alfa kanalı yok (pix_fmt " + work.PixelFormat + ")";
            long frames = work.FrameCount.HasValue ? work.FrameCount.Value : (long)Math.Round(work.Duration.TotalSeconds * plan.TargetFps.Value);
            if (Math.Abs(frames - expected) > tolerance)
                return "kare sayısı " + frames + ", beklenen yaklaşık " + expected.ToString("F1", CultureInfo.InvariantCulture) + " (±" + tolerance.ToString(CultureInfo.InvariantCulture) + ")";

            if (work.HasAudio != plan.HasAudio) return "ses " + (work.HasAudio ? "var" : "yok") + ", beklenen " + (plan.HasAudio ? "var" : "yok");
            return null;
        }

        // ---------- Önbellek ----------

        // Bu uzantılar alfa taşıyabilir
        private static readonly string[] AlphaCapableExtensions = { ".webm", ".mov", ".mkv", ".avi" };

        // Alfasız (.mp4) önbellek. G83'ten ÖNCE içe aktarılmış şeffaf bir video burada alfasız duruyor olabilir (anahtar ve
        // PipelineVersion aynı): sidecar eskiyse ve uzantı alfa taşıyabiliyorsa kaynak bir kez yoklanır; şeffafsa yeniden üretilir.
        private static ImportResult TryLoadOpaqueCached(string sourcePath, string finalPath, string sidecarPath)
        {
            ImportResult cached = TryLoadCached(sourcePath, finalPath, sidecarPath);
            if (cached == null) return null;
            if (Array.IndexOf(AlphaCapableExtensions, Path.GetExtension(sourcePath).ToLowerInvariant()) < 0) return cached;
            if (JObject.Parse(File.ReadAllText(sidecarPath, Encoding.UTF8))["sourceHasAlpha"] != null) return cached;
            VideoInfo source = VideoInfo.Probe(sourcePath);
            return source.HasAlpha && !source.IsHdr ? null : cached;
        }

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
                var plan = new ImportPlan(fps, w, h, (bool)sidecar["plan"]["toneMap"], (bool)sidecar["plan"]["hasAudio"], (string)sidecar["plan"]["reason"],
                    IsAlphaWorkingCopy(finalPath));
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

        private static void WriteSidecar(string sidecarPath, string sourcePath, ImportPlan plan, long workingSizeBytes, bool sourceHasAlpha)
        {
            var json = new JObject
            {
                { "schemaVersion", 1 },
                { "pipelineVersion", PipelineVersion },
                // G39: kopya sonradan kesilirse (disk doldu, yarım kopyalandı) boyut tutmaz ve kopya yeniden üretilir
                { "workingSizeBytes", workingSizeBytes },
                { "sourcePath", Path.GetFullPath(sourcePath) },
                // G83: bu alan varsa kaynak alfa yoklamasından geçmiştir (TryLoadOpaqueCached)
                { "sourceHasAlpha", sourceHasAlpha },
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
