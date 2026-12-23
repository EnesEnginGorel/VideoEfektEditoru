using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace MyProject.Video
{
    /// <summary>
    /// Bir TERS ÇALIŞMA KOPYASI isteği: kaynağın [FirstFrame, FirstFrame + FrameCount) kareleri, sondan başa. Kare numaraları
    /// Fps ızgarasındadır. Kopyanın 0. karesi = kaynağın son karesi (FirstFrame + FrameCount − 1).
    /// </summary>
    public sealed class ReverseRequest
    {
        public string SourcePath { get; set; }
        public FrameRate Fps { get; set; }
        public long FirstFrame { get; set; }
        public long FrameCount { get; set; }
        /// <summary>Görüntü boyutu (görünen yön). Yalnız sesli (görüntüsüz) kaynakta 0.</summary>
        public int Width { get; set; }
        public int Height { get; set; }
        /// <summary>false = yalnız ses kaynağı (ses klibinin tersi).</summary>
        public bool HasVideo { get; set; } = true;
        public bool HasAudio { get; set; }
    }

    /// <summary>
    /// G68 TERS ÇALIŞMA KOPYASI. ffmpeg'in <c>reverse</c> süzgeci, ters çevireceği BÜTÜN kareleri bellekte tutar (1080p'de saniyede ~90 MB);
    /// uzun bir klibi tek seferde vermek belleği bitirir. Çözüm: klibi 2 saniyelik parçalara böl, her parçayı kendi içinde ters çevir,
    /// sonra parçaları SONDAN başlayarak birleştir. Bir anda bellekte en çok bir parça (≈ 190 MB) durur.
    ///
    ///   kaynak:  [A][B][C]          her parçanın tersi: A' B' C'          birleştirme: C' B' A' = klibin tamamen tersi
    ///
    /// Ses de aynı parçalarda <c>areverse</c> ile çevrilir; parçalar sıkıştırılmamış (PCM) yazılıp en sonda bir kez AAC'ye kodlanır
    /// (parça parça AAC, her parça başında küçük boşluk/çıtırtı bırakırdı). Önbellek dosyası kaynağın yanındadır; adı kaynak yolu,
    /// dosya boyutu/zamanı, kare aralığı ve boyuttan türetilir. Dosya önce ".part"a yazılır, kare sayısı doğrulanır, sonra adı değiştirilir:
    /// yarım dosya hiçbir zaman gerçek adıyla kalmaz.
    /// </summary>
    public static class ReverseProxy
    {
        /// <summary>Kopyalama kuralları değişirse artırılır (ada girer, eski kopyalar kullanılmaz).</summary>
        public const int PipelineVersion = 1;

        /// <summary>Parça uzunluğu, saniye.</summary>
        public const double ChunkSeconds = 2.0;

        private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

        /// <summary>İsteğin önbellek dosyasının yolu (dosya var olmayabilir). Kaynak dosya yoksa da yol döner (boyut/zaman 0 sayılır).</summary>
        public static string PathFor(ReverseRequest r)
        {
            Check(r);
            string full = Path.GetFullPath(r.SourcePath);
            long length = 0, ticks = 0;
            var fi = new FileInfo(full);
            if (fi.Exists) { length = fi.Length; ticks = fi.LastWriteTimeUtc.Ticks; }
            string text = full.ToUpperInvariant() + "|" + Inv(length) + "|" + Inv(ticks) + "|" + r.Fps + "|" + Inv(r.FirstFrame) + "|" + Inv(r.FrameCount)
                + "|" + Inv(r.Width) + "x" + Inv(r.Height) + "|" + (r.HasVideo ? "v" : "") + (r.HasAudio ? "a" : "") + "|" + Inv(PipelineVersion);
            string hash;
            using (SHA1 sha = SHA1.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                var sb = new StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(h[i].ToString("x2", CultureInfo.InvariantCulture));
                hash = sb.ToString();
            }
            return Path.Combine(Path.GetDirectoryName(full), Path.GetFileNameWithoutExtension(full) + ".rev_" + hash
                + (r.HasVideo ? (IsAlpha(r) ? MediaImporter.AlphaSuffix : ".mp4") : ".m4a"));
        }

        // G83: kaynak alfalı çalışma kopyasıysa parçalar ve sonuç da FFV1 bgra (.alpha.mov): ters oynatınca şeffaflık kalır
        private static bool IsAlpha(ReverseRequest r)
        {
            return r.HasVideo && MediaImporter.IsAlphaWorkingCopy(r.SourcePath);
        }

        /// <summary>Hazır mı? (Dosya yalnız doğrulandıktan sonra bu adı aldığı için varlığı yeterlidir.)</summary>
        public static bool IsReady(ReverseRequest r)
        {
            return File.Exists(PathFor(r));
        }

        /// <summary>
        /// Kopyayı hazırlar (varsa hemen döner). Aynı kopyayı iki iş parçacığı isterse biri üretir, öteki bekler. İptalde
        /// OperationCanceledException; yarım dosyalar silinir. Kaynak okunamazsa InvalidOperationException / InvalidDataException (Türkçe).
        /// </summary>
        /// <returns>Kopyanın yolu.</returns>
        public static string Ensure(ReverseRequest r, IProgress<double> progress = null, CancellationToken ct = default(CancellationToken))
        {
            string final = PathFor(r);
            if (File.Exists(final)) { if (progress != null) progress.Report(1.0); return final; }
            if (!File.Exists(r.SourcePath)) throw new FileNotFoundException("Ters oynatılacak dosya bulunamadı: " + r.SourcePath, r.SourcePath);

            SemaphoreSlim gate = Locks.GetOrAdd(final, k => new SemaphoreSlim(1, 1));
            gate.Wait(ct);
            try
            {
                if (File.Exists(final)) { if (progress != null) progress.Report(1.0); return final; }
                Build(r, final, progress, ct);
                return final;
            }
            finally { gate.Release(); }
        }

        /// <summary>Parça başına kare: 2 saniye (en az 1).</summary>
        public static long ChunkFrames(FrameRate fps)
        {
            return Math.Max(1, (long)Math.Round(ChunkSeconds * fps.Value));
        }

        private static void Build(ReverseRequest r, string final, IProgress<double> progress, CancellationToken ct)
        {
            bool alpha = IsAlpha(r);
            string ext = r.HasVideo ? (alpha ? MediaImporter.AlphaSuffix : ".mp4") : ".m4a";
            string chunkExt = alpha ? ".mov" : ".mp4";
            string work = final + ".parts_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string part = final + ".part" + ext;
            try
            {
                Directory.CreateDirectory(work);
                // Alfalı parçada kare başına 4 bayt/piksel (yuv420p'nin 2,7 katı): bellek için parça yarıya iner
                long chunk = alpha ? Math.Max(1, ChunkFrames(r.Fps) / 2) : ChunkFrames(r.Fps);
                // Sonda kalan küçük artık (parçanın çeyreğinden az) bir önceki parçaya katılır: tek başına birkaç karelik parça olmasın
                long chunks = r.FrameCount / chunk;
                if (r.FrameCount - chunks * chunk > chunk / 4 || chunks == 0) chunks++;
                var videoList = new StringBuilder();
                var audioList = new StringBuilder();
                if (progress != null) progress.Report(0.0);

                // Parçalar sondan başa üretilir ve listeye bu sırayla yazılır: birleştirilince bütün klip ters olur
                for (long n = 0; n < chunks; n++)
                {
                    ct.ThrowIfCancellationRequested();
                    long i = chunks - 1 - n;
                    long a = r.FirstFrame + i * chunk;
                    long b = i == chunks - 1 ? r.FirstFrame + r.FrameCount : a + chunk;
                    string name = "c" + i.ToString("00000", CultureInfo.InvariantCulture);
                    if (r.HasVideo)
                    {
                        Run(VideoChunkArguments(r, a, b - a, Path.Combine(work, name + chunkExt)), ct);
                        videoList.Append("file '").Append(name).Append(chunkExt).Append("'\n");
                    }
                    if (r.HasAudio)
                    {
                        Run(AudioChunkArguments(r, a, b, Path.Combine(work, name + ".wav")), ct);
                        audioList.Append("file '").Append(name).Append(".wav'\n");
                    }
                    if (progress != null) progress.Report((double)(n + 1) / (chunks + 1));
                }

                // Birleştirme: görüntü yeniden kodlanmadan kopyalanır, ses bir kez AAC'ye kodlanır
                var utf8 = new UTF8Encoding(false);
                var args = new StringBuilder("-nostdin -v error -y");
                if (r.HasVideo)
                {
                    string list = Path.Combine(work, "video.txt");
                    File.WriteAllText(list, videoList.ToString(), utf8);
                    args.Append(" -f concat -safe 0 -i ").Append(FfmpegProcess.Quote(list));
                }
                if (r.HasAudio)
                {
                    string list = Path.Combine(work, "audio.txt");
                    File.WriteAllText(list, audioList.ToString(), utf8);
                    args.Append(" -f concat -safe 0 -i ").Append(FfmpegProcess.Quote(list));
                }
                if (r.HasVideo) args.Append(" -map 0:v:0 -c:v copy -video_track_timescale ").Append(Inv(Timescale(r.Fps)));
                if (r.HasAudio) args.Append(" -map ").Append(r.HasVideo ? "1" : "0").Append(":a:0 -c:a aac -b:a 192k -ar 48000 -ac 2");
                args.Append(" -movflags +faststart ").Append(FfmpegProcess.Quote(part));
                Run(args.ToString(), ct);

                Verify(r, part);
                ct.ThrowIfCancellationRequested();
                if (File.Exists(final)) File.Delete(final);
                File.Move(part, final);
                if (progress != null) progress.Report(1.0);
            }
            finally
            {
                DeleteQuietly(part);
                DeleteDirectoryQuietly(work);
            }
        }

        /// <summary>Okumaya parçanın bu kadar kare gerisinden başlanır (kaynağın sonu eksikse tekrarlanacak bir kare elde olsun).</summary>
        private const long LeadFrames = 4;

        /// <summary>
        /// Tek parçanın görüntüsü. Okuma birkaç kare geriden başlar; -ss yarım kare erken verilir: "pts ≥ ss" olan ilk kare tam olarak
        /// istenen karedir (yuvarlama bir kare kaydırmaz). tpad: kaynak süre yuvarlaması yüzünden son 1–3 kare yoksa son kare tekrarlanır.
        /// trim=start_frame/end_frame, reverse'e yalnız bu parçanın karelerini verir (bellek sınırı). setpts kareleri yeniden eşit aralığa dizer.
        /// </summary>
        private static string VideoChunkArguments(ReverseRequest r, long firstFrame, long count, string output)
        {
            long from = Math.Max(0, firstFrame - LeadFrames), skip = firstFrame - from;
            double seek = (from - 0.5) * r.Fps.Den / r.Fps.Num;
            bool alpha = IsAlpha(r);
            string matrix = alpha ? "format=bgra" : "format=yuv420p,setparams=colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv";
            string filter = "tpad=stop_mode=clone:stop=3,trim=start_frame=" + Inv(skip) + ":end_frame=" + Inv(skip + count) + ",reverse,setpts=N*" + Inv(r.Fps.Den) + "/" + Inv(r.Fps.Num) + "/TB,"
                + "scale=" + Inv(r.Width) + ":" + Inv(r.Height) + ":flags=bicubic,setsar=1," + matrix;
            int gop = Math.Max(1, (int)Math.Floor(r.Fps.Value / 2.0));   // çalışma kopyasıyla aynı: yarım saniyede bir anahtar kare (hızlı atlama)
            return "-nostdin -v error -y " + (from > 0 ? "-ss " + Seconds(seek) + " " : "") + "-i " + FfmpegProcess.Quote(r.SourcePath)
                + " -map 0:v:0 -an -sn -dn -vf " + FfmpegProcess.Quote(filter) + " -frames:v " + Inv(count) + " -fps_mode passthrough"
                + (alpha
                    ? " -c:v ffv1 -level 3 -g 1 -slices 16 -slicecrc 1 -pix_fmt bgra"
                    : " -c:v libx264 -preset veryfast -crf 10 -g " + Inv(gop) + " -bf 0 -pix_fmt yuv420p"
                        + " -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv")
                + " -video_track_timescale " + Inv(Timescale(r.Fps)) + " "
                + FfmpegProcess.Quote(output);
        }

        /// <summary>Tek parçanın sesi: tam [a, b) kare aralığının örnekleri (eksikse sessizlikle tamamlanır), ters çevrilmiş PCM.</summary>
        private static string AudioChunkArguments(ReverseRequest r, long a, long b, string output)
        {
            long first = SampleOfFrame(r.Fps, a), last = SampleOfFrame(r.Fps, b);
            // 0,25 sn geriden okunur (ses parçanın başında bitmiş olsa da süzgece örnek gelsin); fazlası atrim ile atılır
            long from = Math.Max(0, first - 12000), skip = first - from;
            string filter = "aresample=48000,apad,atrim=start_sample=" + Inv(skip) + ":end_sample=" + Inv(skip + last - first) + ",asetpts=N/SR/TB,areverse";
            return "-nostdin -v error -y " + (from > 0 ? "-ss " + Seconds(from / 48000.0) + " " : "") + "-t " + Seconds((double)(last - from) / 48000.0 + 1.0) + " -i " + FfmpegProcess.Quote(r.SourcePath)
                + " -map 0:a:0 -vn -sn -dn -af " + FfmpegProcess.Quote(filter) + " -ac 2 -ar 48000 -c:a pcm_s16le " + FfmpegProcess.Quote(output);
        }

        private static long SampleOfFrame(FrameRate fps, long frame)
        {
            return (frame * 48000L * fps.Den + fps.Num / 2) / fps.Num;
        }

        private static int Timescale(FrameRate fps)
        {
            return checked(fps.Num * 10);   // kare süresi tam sayı tik olur (30000/1001 → 10010 tik): birleştirmede kayma birikmez
        }

        private static void Run(string arguments, CancellationToken ct)
        {
            using (FfmpegProcess ff = FfmpegProcess.Start(FfmpegLocator.FfmpegPath, arguments, false, false))
            using (ct.Register(() => ff.Kill()))
            {
                ff.Process.WaitForExit();
                ct.ThrowIfCancellationRequested();
                if (ff.Process.ExitCode != 0)
                    throw new InvalidOperationException("Ters çalışma kopyası hazırlanamadı (ffmpeg çıkış kodu " + ff.Process.ExitCode + "): "
                        + FrameReadOutcome.TailLines(ff.Stderr, 3) + " İpucu: " + MediaImporter.SourceHint + ".");
            }
        }

        private static void Verify(ReverseRequest r, string path)
        {
            if (!File.Exists(path) || new FileInfo(path).Length == 0)
                throw new InvalidDataException("Ters çalışma kopyası boş çıktı. İpucu: " + MediaImporter.SourceHint + ".");
            if (!r.HasVideo) return;
            VideoInfo info = VideoInfo.Probe(path);
            long frames = info.FrameCount ?? (long)Math.Round(info.Duration.TotalSeconds * r.Fps.Value);
            if (frames != r.FrameCount)
                throw new InvalidDataException("Ters çalışma kopyası doğrulamadan geçemedi: kare sayısı " + frames + ", beklenen " + r.FrameCount
                    + " (kaynak: " + r.SourcePath + "). İpucu: " + MediaImporter.SourceHint + ".");
            if (IsAlpha(r) && !info.HasAlpha)
                throw new InvalidDataException("Ters çalışma kopyasında alfa kanalı yok (pix_fmt " + info.PixelFormat + ", kaynak: " + r.SourcePath + ").");
            if (info.DisplayWidth != r.Width || info.DisplayHeight != r.Height)
                throw new InvalidDataException("Ters çalışma kopyasının boyutu " + info.DisplayWidth + "x" + info.DisplayHeight + ", beklenen " + r.Width + "x" + r.Height + ".");
        }

        private static void Check(ReverseRequest r)
        {
            if (r == null) throw new ArgumentNullException("r");
            if (string.IsNullOrWhiteSpace(r.SourcePath)) throw new ArgumentException("Kaynak yolu boş olamaz.", "r");
            if (!r.Fps.IsValid) throw new ArgumentException("Kare hızı geçersiz (" + r.Fps + ").", "r");
            if (r.FirstFrame < 0 || r.FrameCount < 1) throw new ArgumentException("Kare aralığı geçersiz: ilk " + r.FirstFrame + ", sayı " + r.FrameCount + ".", "r");
            if (r.HasVideo && (r.Width < 2 || r.Height < 2)) throw new ArgumentException("Boyut geçersiz: " + r.Width + "x" + r.Height + ".", "r");
            if (!r.HasVideo && !r.HasAudio) throw new ArgumentException("Görüntüsü de sesi de olmayan kaynak ters çevrilemez.", "r");
        }

        private static string Seconds(double s)
        {
            return Math.Max(0.0, s).ToString("0.######", CultureInfo.InvariantCulture);
        }

        private static string Inv(long v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }

        private static void DeleteQuietly(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void DeleteDirectoryQuietly(string path)
        {
            // İptalde öldürülen ffmpeg dosyayı bir an daha tutabilir: birkaç kez dene
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    if (Directory.Exists(path)) Directory.Delete(path, true);
                    return;
                }
                catch (IOException) { Thread.Sleep(50); }
                catch (UnauthorizedAccessException) { Thread.Sleep(50); }
            }
        }
    }
}
