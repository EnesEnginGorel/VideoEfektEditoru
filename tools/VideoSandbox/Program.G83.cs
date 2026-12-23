using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace VideoSandbox
{
    // G83 şeffaf video + PNG dizisi: alfa algılama, FFV1 bgra çalışma kopyası, premultiply okuma, dizi tespiti, ters kopya.
    // Bileşik (alttaki video üstüne bindirme) RenderSandbox'ta (Program.G83.cs).
    internal static partial class Program
    {
        private const int G83W = 96, G83H = 54;

        private static void StepG83()
        {
            string previousCache = MediaImporter.CacheDirectory;
            string dir = Path.Combine(_work, "g83");
            Directory.CreateDirectory(dir);
            MediaImporter.CacheDirectory = Path.Combine(dir, "cache");
            try
            {
                G83OpaqueUnchanged(dir);
                G83Premultiply();
                string seqDir = Path.Combine(dir, "dizi");
                G83Frames(seqDir, 10);
                G83FourFormats(dir, seqDir);
                G83Sequences(dir);
                G83Rotation(dir, seqDir);
                G83Downscale(dir);
                G83Reverse(dir);
            }
            finally { MediaImporter.CacheDirectory = previousCache; }
        }

        // ---------------------------------------------------------------- 1) Alfasız video eskisiyle aynı

        private static void G83OpaqueUnchanged(string dir)
        {
            Console.WriteLine("  -- G83-1: alfasız video eski yoldan bayt bayt aynı geçer");
            string src = Path.Combine(dir, "opak.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=640x360:rate=30 -t 1 -c:v libx264 -pix_fmt yuv420p " + Q(src));

            VideoInfo info = VideoInfo.Probe(src);
            ImportPlan plan = MediaImporter.Plan(info);
            string part = Path.Combine(dir, "x.part.mp4");
            // Bu metin G83'ten ÖNCEKİ BuildArguments çıktısının elle yazılmış hali: tek karakter değişirse KALDI
            string expected = "-nostdin -v error -y -i \"" + src + "\""
                + " -map 0:v:0 -map 0:a:0? -vf \"fps=30/1,scale=640:360:flags=bicubic:in_color_matrix=bt709,setsar=1,format=yuv420p,setparams=colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv\""
                + " -fps_mode cfr -c:v libx264 -preset veryfast -crf 16 -g 15 -bf 0 -pix_fmt yuv420p"
                + " -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv "
                + "-an -movflags +faststart -progress pipe:1 -nostats -stats_period 0.1 "
                + "\"" + part + "\"";
            string actual = MediaImporter.BuildArguments(src, part, info, plan);
            Check("alfasız: plan.HasAlpha=false ve ffmpeg komut satırı G83 öncesiyle karakter karakter aynı", !info.HasAlpha && !plan.HasAlpha && actual == expected, "\n    beklenen: " + expected + "\n    gerçek:   " + actual);

            // Önbellek anahtarı ve dosya adı: eski formül elle
            var fi = new FileInfo(src);
            string text = fi.FullName.ToLowerInvariant() + "|" + fi.Length.ToString(CultureInfo.InvariantCulture) + "|" + fi.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture) + "|1";
            string key;
            using (SHA1 sha = SHA1.Create()) key = string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Take(8).Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
            ImportResult r = MediaImporter.Import(src);
            string[] made = Directory.GetFiles(MediaImporter.CacheDirectory).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            Check("alfasız: çalışma kopyası adı eski kuralda '<anahtar>.mp4' + '<anahtar>.json' (PipelineVersion 1, alfalı ek yok)",
                MediaImporter.PipelineVersion == 1 && MediaImporter.CacheKey(src) == key && Path.GetFileName(r.WorkingCopyPath) == key + ".mp4"
                && made.SequenceEqual(new[] { key + ".json", key + ".mp4" }), string.Join(" ", made) + " / anahtar " + key);
        }

        // ---------------------------------------------------------------- Premultiply yuvarlaması

        private static void G83Premultiply()
        {
            Console.WriteLine("  -- G83: premultiply yuvarlaması (bütün 65536 renk×alfa çifti)");
            var px = new byte[256 * 256 * 4];
            for (int c = 0; c < 256; c++)
                for (int a = 0; a < 256; a++)
                {
                    int o = (c * 256 + a) * 4;
                    px[o] = px[o + 1] = px[o + 2] = (byte)c;
                    px[o + 3] = (byte)a;
                }
            FrameReader.Premultiply(px, px.Length);
            int wrong = 0, truncationDiffers = 0;
            for (int c = 0; c < 256; c++)
                for (int a = 0; a < 256; a++)
                {
                    int o = (c * 256 + a) * 4;
                    int expected = (int)Math.Round(c * a / 255.0, MidpointRounding.AwayFromZero);
                    if (px[o] != expected || px[o + 1] != expected || px[o + 2] != expected || px[o + 3] != a) wrong++;
                    if (c * a / 255 != expected) truncationDiffers++;
                }
            Check("premultiply = round(renk×alfa/255), alfa baytı değişmez (65536 çiftin hepsi)", wrong == 0, wrong + " yanlış");
            Check("bilerek-boz: aşağı yuvarlayan (c*a/255) sürüm bu testten geçemezdi (" + truncationDiffers + " çiftte farklı)", truncationDiffers > 1000);
        }

        // ---------------------------------------------------------------- Test dizisi

        // Sol üçte bir: alfa 0 (renk 90,60,30 — saydamın rengi görünmemeli), orta: kırmızı alfa 128, sağ: yeşil alfa 255
        private static void G83Frames(string dir, int count)
        {
            Directory.CreateDirectory(dir);
            Ffmpeg("-y -f lavfi -i \"color=c=black:s=" + G83W + "x" + G83H + ":r=30,format=rgba,geq=r='if(lt(X,32),90,if(lt(X,64),255,0))':g='if(lt(X,32),60,if(lt(X,64),0,255))'"
                + ":b='if(lt(X,32),30,0)':a='if(lt(X,32),0,if(lt(X,64),128,255))'\" -frames:v " + count + " -pix_fmt rgba " + Q(Path.Combine(dir, "kare_%04d.png")));
        }

        private static byte[] G83Read(string path, int w, int h, int frame = 0)
        {
            var buf = new byte[w * h * 4];
            using (var reader = new FrameReader(path, w, h, new FrameRate(30, 1), 0, "bt709"))
            {
                for (int i = 0; i <= frame; i++)
                    if (!reader.ReadFrame(buf)) throw new InvalidOperationException("Kare okunamadı: " + path + " " + reader.LastError.Trim());
            }
            return buf;
        }

        private static int[] G83Px(byte[] bgra, int w, int x, int y)   // R,G,B,A
        {
            int o = (y * w + x) * 4;
            return new int[] { bgra[o + 2], bgra[o + 1], bgra[o], bgra[o + 3] };
        }

        private static bool G83Near(int[] got, int tolerance, params int[] expected)
        {
            return got.Select((v, i) => Math.Abs(v - expected[i])).Max() <= tolerance;
        }

        // Okunan (premultiplied) karede üç bölgenin beklenen değerleri: saydam (0,0,0,0), yarı (128,0,0,128), mat (0,255,0,255)
        private static bool G83Bands(byte[] frame, out string detail)
        {
            int[] left = G83Px(frame, G83W, 16, 27), mid = G83Px(frame, G83W, 48, 27), right = G83Px(frame, G83W, 80, 27);
            detail = "sol " + string.Join(",", left) + " | orta " + string.Join(",", mid) + " | sağ " + string.Join(",", right);
            return G83Near(left, 2, 0, 0, 0, 0) && G83Near(mid, 2, 128, 0, 0, 128) && G83Near(right, 2, 0, 255, 0, 255);
        }

        // ---------------------------------------------------------------- 2) Dört biçim

        private static void G83FourFormats(string dir, string seqDir)
        {
            Console.WriteLine("  -- G83-2: dört şeffaf biçim (R,G,B,A = premultiplied okuma, hoşgörü 2/255)");
            string input = "-framerate 30 -i " + Q(Path.Combine(seqDir, "kare_%04d.png"));
            const string to709 = "-vf \"scale=out_color_matrix=bt709,format=";
            string webm = Path.Combine(dir, "vp9.webm"), prores = Path.Combine(dir, "prores.mov"), qtrle = Path.Combine(dir, "qtrle.mov"), vp8 = Path.Combine(dir, "vp8.webm");
            Ffmpeg("-y " + input + " " + to709 + "yuva420p\" -c:v libvpx-vp9 -lossless 1 -auto-alt-ref 0 -colorspace bt709 " + Q(webm));
            Ffmpeg("-y " + input + " " + to709 + "yuva444p10le\" -c:v prores_ks -profile:v 4444 -colorspace bt709 " + Q(prores));
            Ffmpeg("-y " + input + " -c:v qtrle -pix_fmt argb " + Q(qtrle));
            // VP8 biçim tanımı gereği BT.601'dir ve renk etiketi taşımaz (gerçek dosyalar böyle)
            Ffmpeg("-y " + input + " -c:v libvpx -pix_fmt yuva420p -b:v 2M -crf 4 -auto-alt-ref 0 " + Q(vp8));

            VideoInfo vi = VideoInfo.Probe(webm);
            Check("algılama: VP9 WebM ffprobe'da yuv420p görünür ama alpha_mode=1 → HasAlpha", vi.HasAlpha && vi.PixelFormat == "yuv420p" && vi.VideoCodec == "vp9", vi.PixelFormat + " " + vi.VideoCodec + " " + vi.HasAlpha);
            Check("algılama: ProRes 4444 ve qtrle piksel biçiminden alfalı; opak mp4 değil",
                VideoInfo.Probe(prores).HasAlpha && VideoInfo.Probe(qtrle).HasAlpha && !VideoInfo.Probe(Path.Combine(dir, "opak.mp4")).HasAlpha);

            var sources = new[] { Tuple.Create("WebM VP9", webm), Tuple.Create("ProRes 4444", prores), Tuple.Create("QuickTime Animation (qtrle)", qtrle), Tuple.Create("WebM VP8", vp8),
                Tuple.Create("PNG dizisi", Path.Combine(seqDir, "kare_0007.png")) };
            string firstCopy = null;
            foreach (var s in sources)
            {
                bool sequence = s.Item1 == "PNG dizisi";
                ImportResult r = sequence ? MediaImporter.ImportSequence(s.Item2, new FrameRate(30, 1)) : MediaImporter.Import(s.Item2);
                if (firstCopy == null) firstCopy = r.WorkingCopyPath;
                VideoInfo w = r.WorkingInfo;
                string detail;
                bool bands = G83Bands(G83Read(r.WorkingCopyPath, G83W, G83H), out detail);
                Check(s.Item1 + " → " + Path.GetFileName(r.WorkingCopyPath) + ": alfa 0 / 128 / 255 ve renk ±2; " + w.PixelFormat + ", " + w.FrameCount + " kare (" + detail + ")",
                    bands && r.Plan.HasAlpha && w.HasAlpha && MediaImporter.IsAlphaWorkingCopy(r.WorkingCopyPath) && w.FrameCount == 10 && w.DisplayWidth == G83W && w.DisplayHeight == G83H, detail);
            }
            // Zaman çizgisi küçük resimleri: saydam bölgede saydamın "gizli" rengi (90,60,30) görünmez, siyah kalır
            string previousStrips = MediaStrips.CacheDirectory;
            MediaStrips.CacheDirectory = Path.Combine(dir, "strips");
            try
            {
                ThumbnailStrip strip = MediaStrips.ExtractThumbnails(firstCopy, 54, 100, System.Threading.CancellationToken.None);
                int[] clear = G83Px(strip.Frames[0], strip.Width, strip.Width / 6, strip.Height / 2), green = G83Px(strip.Frames[0], strip.Width, strip.Width * 5 / 6, strip.Height / 2);
                Check("küçük resim şeridi: saydam bölge siyah (" + string.Join(",", clear) + "), mat bölge yeşil (" + string.Join(",", green) + ")",
                    clear[0] <= 3 && clear[1] <= 3 && clear[2] <= 3 && green[1] >= 250 && green[0] <= 4);
            }
            finally { MediaStrips.CacheDirectory = previousStrips; }

            ImportResult again = MediaImporter.Import(webm);
            Check("alfalı kopya ikinci kez önbellekten gelir (aynı dosya)", again.FromCache && again.WorkingCopyPath == firstCopy && again.Plan.HasAlpha);

            // bilerek-boz: aynı kopya alfalı sayılmazsa (adı ek taşımıyor → 6 argümanlı okuyucu premultiply yapmaz) yarı saydam kırmızı 255 kalır
            string renamed = Path.Combine(dir, "premultiplysiz.mov");
            File.Copy(firstCopy, renamed, true);
            string bad;
            bool passes = G83Bands(G83Read(renamed, G83W, G83H), out bad);
            Check("bilerek-boz: premultiply atlayan okuma aynı kontrolden KALIR (" + bad + ")", !passes && G83Px(G83Read(renamed, G83W, G83H), G83W, 48, 27)[0] > 250);

            // bilerek-boz: ffmpeg'in kendi VP9 çözücüsü alfayı atar (bu yüzden libvpx-vp9 zorlanıyor)
            string native = Path.Combine(dir, "native.png");
            Ffmpeg("-y -i " + Q(webm) + " -frames:v 1 -pix_fmt rgba " + Q(native));
            string nat;
            Check("bilerek-boz: libvpx zorlanmadan çözülen WebM'de alfa kaybolur", !G83Bands(G83Read(native, G83W, G83H), out nat) && G83Read(native, G83W, G83H)[(27 * G83W + 16) * 4 + 3] == 255, nat);

            // G83-6: çözücü yoksa anlaşılır hata
            string message = null;
            try { MediaImporter.AlphaDecoderArguments(vi, name => false); }
            catch (InvalidOperationException ex) { message = ex.Message; }
            Check("G83-6 libvpx çözücüsü yoksa: Türkçe hata, çözücü adı + kurulum komutu", message != null && message.Contains("libvpx-vp9") && message.Contains("winget install Gyan.FFmpeg") && message.Contains("şeffaflık okunamıyor"), message);
            Check("çözücü varsa girişten önce '-c:v libvpx-vp9 '; VP8 için '-c:v libvpx '; alfasızda boş",
                MediaImporter.AlphaDecoderArguments(vi, name => true) == "-c:v libvpx-vp9 " && MediaImporter.AlphaDecoderArguments(VideoInfo.Probe(vp8), name => true) == "-c:v libvpx "
                && MediaImporter.AlphaDecoderArguments(VideoInfo.Probe(Path.Combine(dir, "opak.mp4")), name => false) == "");
            Check("kurulu ffmpeg'de çözücü listesi okunuyor (libvpx-vp9 var, uydurma ad yok)", FfmpegCapabilities.HasDecoder("libvpx-vp9") && !FfmpegCapabilities.HasDecoder("yok_boyle_cozucu"));

            // G83 öncesinden kalan alfasız önbellek (sidecar'da sourceHasAlpha yok) bir kez yeniden üretilir
            string old = Path.Combine(dir, "eski_onbellek.webm");
            File.Copy(webm, old, true);
            string oldKey = MediaImporter.CacheKey(old);
            ImportResult opaque = MediaImporter.Import(Path.Combine(dir, "opak.mp4"));
            string oldMp4 = Path.Combine(MediaImporter.CacheDirectory, oldKey + ".mp4");
            File.Copy(opaque.WorkingCopyPath, oldMp4, true);
            JObject sidecar = JObject.Parse(File.ReadAllText(Path.ChangeExtension(opaque.WorkingCopyPath, ".json"), Encoding.UTF8));
            sidecar.Remove("sourceHasAlpha");
            File.WriteAllText(Path.Combine(MediaImporter.CacheDirectory, oldKey + ".json"), sidecar.ToString(), new UTF8Encoding(false));
            ImportResult fresh = MediaImporter.Import(old);
            Check("eski (alfayı atmış) önbellek kopyası kullanılmaz: şeffaf WebM yeniden içe aktarılır; eski mp4 silinmez", !fresh.FromCache && fresh.Plan.HasAlpha && File.Exists(oldMp4), fresh.WorkingCopyPath);
        }

        // ---------------------------------------------------------------- PNG dizisi kuralları

        private static void G83Sequences(string dir)
        {
            Console.WriteLine("  -- G83-7/8/9: PNG dizisi kuralları");
            string one = Path.Combine(dir, "tek.png");
            Ffmpeg("-y -f lavfi -i \"color=c=red@0.5:s=32x18,format=rgba\" -frames:v 1 " + Q(one));

            Func<string, string[], string> folder = (name, files) =>
            {
                string d = Path.Combine(dir, name);
                Directory.CreateDirectory(d);
                foreach (string f in files) File.Copy(one, Path.Combine(d, f), true);
                return d;
            };

            // Herhangi bir kare seçilir, dizi ilk numaradan başlar
            string gap = folder("delik", new[] { "kare_0001.png", "kare_0002.png", "kare_0003.png", "kare_0004.png", "kare_0006.png", "kare_0007.png" });
            PngSequenceInfo s = PngSequence.Detect(Path.Combine(gap, "kare_0006.png"));
            Check("G83-7 delik: dizi ilk delikte durur, uyarı \"kare_0001–kare_0004 alındı; kare_0005 eksik\"",
                s != null && s.Count == 4 && s.FirstNumber == 1 && s.MissingNumber == 5 && s.Warning != null && s.Warning.Contains("kare_0001–kare_0004 alındı; kare_0005 eksik"), s == null ? "null" : s.Warning);
            ImportResult r = MediaImporter.ImportSequence(Path.Combine(gap, "kare_0002.png"), new FrameRate(30, 1));
            Check("G83-7 delikli dizi içe aktarılır: 4 kare, uyarı sonuçta", r.WorkingInfo.FrameCount == 4 && r.Warnings.Any(w => w.Contains("kare_0005 eksik")), r.WorkingInfo.FrameCount + " " + string.Join(" ", r.Warnings));
            ImportResult cachedGap = MediaImporter.ImportSequence(Path.Combine(gap, "kare_0001.png"), new FrameRate(30, 1));
            Check("önbellekten gelen delikli dizide de uyarı var", cachedGap.FromCache && cachedGap.Warnings.Any(w => w.Contains("kare_0005 eksik")));
            ImportResult ntsc = MediaImporter.ImportSequence(Path.Combine(gap, "kare_0001.png"), new FrameRate(30000, 1001));
            Check("fps değişince başka kopya; 30000/1001 kesiri korunur", ntsc.WorkingCopyPath != r.WorkingCopyPath && ntsc.WorkingInfo.Fps.ToString() == "30000/1001" && ntsc.WorkingInfo.FrameCount == 4, ntsc.WorkingInfo.Fps.ToString());

            string sizes = folder("boyut", new[] { "kare_0001.png", "kare_0002.png" });
            Ffmpeg("-y -f lavfi -i \"color=c=blue:s=40x18,format=rgba\" -frames:v 1 " + Q(Path.Combine(sizes, "kare_0003.png")));
            string message = null;
            try { MediaImporter.ImportSequence(Path.Combine(sizes, "kare_0001.png"), new FrameRate(30, 1)); }
            catch (InvalidDataException ex) { message = ex.Message; }
            Check("G83-8 farklı boyutlu kare: hata dosyayı, boyutunu ve beklenen boyutu söyler", message != null && message.Contains("kare_0003.png") && message.Contains("40x18") && message.Contains("beklenen 32x18"), message);

            string digits = folder("basamak", new[] { "kare_1.png", "kare_10.png" });
            Check("G83-9 basamak sayısı farklı (kare_1, kare_10) dizi sayılmaz", PngSequence.Detect(Path.Combine(digits, "kare_1.png")) == null && PngSequence.Detect(Path.Combine(digits, "kare_10.png")) == null);
            File.Copy(one, Path.Combine(digits, "kare_2.png"), true);
            PngSequenceInfo d1 = PngSequence.Detect(Path.Combine(digits, "kare_1.png"));
            Check("G83-9 sıfır dolgusuz numarada yalnız aynı basamaklılar alınır ve bu uyarıyla söylenir", d1 != null && d1.Count == 2 && d1.Warning != null && d1.Warning.Contains("Farklı basamak"), d1 == null ? "null" : d1.Count + " " + d1.Warning);
            Check("numarasız PNG ve tek numaralı PNG dizi sayılmaz", PngSequence.Detect(one) == null && PngSequence.Detect(Path.Combine(folder("yalniz", new[] { "kare_0001.png" }), "kare_0001.png")) == null);
            Check("dizi olmayan dosyada ImportSequence anlaşılır hata verir", Throws<InvalidOperationException>(() => MediaImporter.ImportSequence(one, new FrameRate(30, 1))));
            Check("kare hızı 0 / 300 reddedilir", Throws<ArgumentException>(() => MediaImporter.ImportSequence(Path.Combine(gap, "kare_0001.png"), new FrameRate(0, 1)))
                && Throws<ArgumentException>(() => MediaImporter.ImportSequence(Path.Combine(gap, "kare_0001.png"), new FrameRate(300, 1))));

            // Karışık RGB / RGBA kareler (bazı programlar tamamen mat karede alfa kanalını yazmaz)
            string mixed = Path.Combine(dir, "karisik");
            G83Frames(mixed, 3);
            Ffmpeg("-y -f lavfi -i \"color=c=blue:s=" + G83W + "x" + G83H + ",format=rgb24\" -frames:v 1 -pix_fmt rgb24 " + Q(Path.Combine(mixed, "kare_0002.png")));
            ImportResult m = MediaImporter.ImportSequence(Path.Combine(mixed, "kare_0001.png"), new FrameRate(30, 1));
            int[] second = G83Px(G83Read(m.WorkingCopyPath, G83W, G83H, 1), G83W, 16, 27);
            string third;
            bool thirdOk = G83Bands(G83Read(m.WorkingCopyPath, G83W, G83H, 2), out third);
            Check("karışık rgba / rgb24 dizisi: 3 kare; mat kare mat, sonraki kare yine şeffaf (" + string.Join(",", second) + " | " + third + ")",
                m.WorkingInfo.FrameCount == 3 && G83Near(second, 2, 0, 0, 255, 255) && thirdOk);
        }

        // ---------------------------------------------------------------- 10) Döndürme etiketli alfalı mov

        private static void G83Rotation(string dir, string seqDir)
        {
            string flat = Path.Combine(dir, "qtrle.mov"), rotated = Path.Combine(dir, "donuk.mov");
            Ffmpeg("-y -display_rotation 90 -i " + Q(flat) + " -c copy " + Q(rotated));
            VideoInfo source = VideoInfo.Probe(rotated);
            ImportResult r = MediaImporter.Import(rotated);
            VideoInfo w = r.WorkingInfo;
            var alphas = new List<int>();
            if (w.DisplayWidth == G83H && w.DisplayHeight == G83W)
            {
                byte[] frame = G83Read(r.WorkingCopyPath, G83H, G83W);
                foreach (int y in new[] { 16, 48, 80 }) alphas.Add(G83Px(frame, G83H, 27, y)[3]);
            }
            Check("G83-10 döndürme etiketli alfalı mov: görünen boyut " + source.DisplayWidth + "x" + source.DisplayHeight + " korunur, kopyada döndürme 0, alfa bantları yerinde (" + string.Join(",", alphas) + ")",
                source.Rotation != 0 && source.DisplayWidth == G83H && w.DisplayWidth == source.DisplayWidth && w.DisplayHeight == source.DisplayHeight && w.Rotation == 0
                && alphas.OrderBy(a => a).SequenceEqual(new[] { 0, 128, 255 }), source.Rotation + "° " + w.DisplayWidth + "x" + w.DisplayHeight);
        }

        // ---------------------------------------------------------------- Küçültmede kenar saçağı

        // Yarı saydam kenar pikselinde premultiplied kırmızı = alfa olmalı (düz renk saf kırmızı kalır). Saydamın siyahı karışırsa R < A.
        private static int G83Fringe(byte[] premultiplied, out int edges)
        {
            int worst = 0;
            edges = 0;
            for (int i = 0; i < premultiplied.Length; i += 4)
            {
                int a = premultiplied[i + 3];
                if (a <= 8 || a >= 247) continue;
                edges++;
                worst = Math.Max(worst, Math.Abs(premultiplied[i + 2] - a));
            }
            return worst;
        }

        private static void G83Downscale(string dir)
        {
            string big = Path.Combine(dir, "buyuk");
            Directory.CreateDirectory(big);
            Ffmpeg("-y -f lavfi -i \"color=c=black:s=2000x1200,format=rgba,geq=r='255*between(X,333,1332)*between(Y,201,901)':g=0:b=0:a='255*between(X,333,1332)*between(Y,201,901)'\""
                + " -frames:v 2 -pix_fmt rgba " + Q(Path.Combine(big, "kare_%04d.png")));
            ImportResult r = MediaImporter.ImportSequence(Path.Combine(big, "kare_0001.png"), new FrameRate(30, 1));
            int w = r.WorkingInfo.DisplayWidth, h = r.WorkingInfo.DisplayHeight;
            int edges;
            int worst = G83Fringe(G83Read(r.WorkingCopyPath, w, h), out edges);
            Check("1920x1080'den büyük alfalı kaynak küçültülür (" + w + "x" + h + ") ve kenarda koyu saçak yok (" + edges + " kenar pikseli, |R−A| en fazla " + worst + " ≤ 4)",
                w == 1800 && h == 1080 && edges > 500 && worst <= 4);

            string naive = Path.Combine(dir, "duz_olcek.mov");
            Ffmpeg("-y -i " + Q(Path.Combine(big, "kare_%04d.png")) + " -vf scale=1800:1080:flags=bicubic,format=bgra -c:v ffv1 -pix_fmt bgra " + Q(naive));
            string naiveCopy = Path.Combine(dir, "duz_olcek" + MediaImporter.AlphaSuffix);
            File.Copy(naive, naiveCopy, true);
            int naiveEdges;
            int naiveWorst = G83Fringe(G83Read(naiveCopy, w, h), out naiveEdges);
            Check("bilerek-boz: düz alfayla ölçeklenen aynı kaynak kenar kontrolünden KALIR (|R−A| " + naiveWorst + ")", naiveWorst > 20);

            // Okuyucunun küçük boyutta okuması (önizleme) da saçaksız
            int previewEdges;
            int previewWorst = G83Fringe(G83Read(r.WorkingCopyPath, 640, 384), out previewEdges);
            Check("önizleme boyutunda (640x384) okuma da saçaksız (" + previewEdges + " kenar pikseli, |R−A| en fazla " + previewWorst + " ≤ 4)", previewEdges > 100 && previewWorst <= 4);
        }

        // ---------------------------------------------------------------- Ters kopya

        private static void G83Reverse(string dir)
        {
            string fade = Path.Combine(dir, "solma");
            Directory.CreateDirectory(fade);
            Ffmpeg("-y -f lavfi -i \"color=c=white:s=64x36:r=30,format=rgba,geq=r=255:g=255:b=255:a='10+N*6'\" -frames:v 40 -pix_fmt rgba " + Q(Path.Combine(fade, "kare_%04d.png")));
            ImportResult r = MediaImporter.ImportSequence(Path.Combine(fade, "kare_0001.png"), new FrameRate(30, 1));
            var request = new ReverseRequest { SourcePath = r.WorkingCopyPath, Fps = new FrameRate(30, 1), FirstFrame = 0, FrameCount = 40, Width = 64, Height = 36, HasAudio = false };
            string made = ReverseProxy.Ensure(request);
            var buf = new byte[64 * 36 * 4];
            var alphas = new List<int>();
            using (var reader = new FrameReader(made, 64, 36, new FrameRate(30, 1), 0, "bt709"))
                while (reader.ReadFrame(buf)) alphas.Add(buf[(18 * 64 + 32) * 4 + 3]);
            Check("ters kopya alfalı kalır: " + Path.GetFileName(made) + ", 40 kare, k. karenin alfası = kaynağın (39−k). karesi",
                MediaImporter.IsAlphaWorkingCopy(made) && alphas.Count == 40 && Enumerable.Range(0, 40).All(k => alphas[k] == 10 + (39 - k) * 6), string.Join(",", alphas.Take(6)));
        }
    }
}
