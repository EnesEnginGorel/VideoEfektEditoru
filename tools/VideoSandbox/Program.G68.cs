using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Video;

namespace VideoSandbox
{
    // G68 ters çalışma kopyası (ReverseProxy): parça parça ters kodlama, parça sınırları, sessiz video, yalnız ses, önbellek anahtarı, bozuk girdi.
    // Görüntü içeriğinin Compositor'la karşılaştırması RenderSandbox'ta.
    internal static partial class Program
    {
        private static void StepG68()
        {
            const int w = 160, h = 90;
            var fps = new FrameRate(30, 1);
            // Her kare tek düz gri: kare numarası = parlaklık (komşu kareler 4 birim farklı), 150 kare = 3 parça (60 + 60 + 30). Ses yok.
            string silent = Path.Combine(_work, "g68_sessiz.mp4");
            Ffmpeg("-y -f lavfi -i \"nullsrc=s=" + w + "x" + h + ":r=30:d=5,geq=lum='16+mod(N*4,208)':cb=128:cr=128\" -c:v libx264 -crf 10 -g 15 -bf 0 -pix_fmt yuv420p " + Q(silent));
            var request = new ReverseRequest { SourcePath = silent, Fps = fps, FirstFrame = 7, FrameCount = 131, Width = w, Height = h, HasAudio = false };
            string path = ReverseProxy.PathFor(request);
            Check("kopya yolu kaynağın yanında, adı '<kaynak>.rev_<16 hex>.mp4', henüz yok",
                Path.GetDirectoryName(path) == Path.GetDirectoryName(silent) && Path.GetFileName(path).StartsWith("g68_sessiz.rev_", StringComparison.Ordinal) && path.EndsWith(".mp4", StringComparison.Ordinal)
                && Path.GetFileName(path).Length == "g68_sessiz.rev_".Length + 16 + ".mp4".Length && !ReverseProxy.IsReady(request), path);
            Check("2 saniyelik parça: 30 fps'te 60 kare", ReverseProxy.ChunkFrames(fps) == 60);

            var values = new List<double>();
            var sw = Stopwatch.StartNew();
            string made = ReverseProxy.Ensure(request, new Collect(values));
            Console.WriteLine("         BİLGİ: 131 karelik kopya " + sw.ElapsedMilliseconds + " ms");
            VideoInfo info = VideoInfo.Probe(made);
            Check("kopya: 131 kare, boyut aynı, sessiz kaynakta ses akışı yok, ilerleme 0 → 1 artarak",
                made == path && info.FrameCount == 131 && info.DisplayWidth == w && info.DisplayHeight == h && !info.HasAudio && values.First() == 0 && values.Last() == 1.0 && values.SequenceEqual(values.OrderBy(v => v)),
                info.FrameCount + " kare, ilerleme " + string.Join(" ", values));

            List<double> source = G68Lumas(silent, w, h, fps);
            List<double> reversed = G68Lumas(made, w, h, fps);
            double worst = reversed.Count == 131 ? Enumerable.Range(0, 131).Max(k => Math.Abs(reversed[k] - source[7 + 130 - k])) : 999;
            Check("her karede (3 parça, 2 sınır) kopyanın k. karesi = kaynağın (7+130−k). karesi (en kötü parlaklık farkı " + worst.ToString("0.00") + " ≤ 1,5)", worst <= 1.5);
            Check("bilerek-boz: parçalar yanlış sırada birleşseydi (düz sıra) fark büyük olurdu", Enumerable.Range(0, 131).Count(k => Math.Abs(reversed[k] - source[7 + k]) > 1.5) > 120);
            Check("zaman damgaları eşit aralıklı: okunan kare sayısı = istenen (yineleme/atlama yok)", reversed.Count == 131 && Enumerable.Range(0, 130).All(k => Math.Abs(reversed[k] - reversed[k + 1]) > 1.5));

            // Önbellek anahtarı: aralık / boyut / kaynak değişince başka dosya
            Func<Action<ReverseRequest>, string> variant = change =>
            {
                var r = new ReverseRequest { SourcePath = silent, Fps = fps, FirstFrame = 7, FrameCount = 131, Width = w, Height = h, HasAudio = false };
                change(r);
                return ReverseProxy.PathFor(r);
            };
            Check("anahtar: ilk kare, kare sayısı, boyut, fps değişince yol değişir; aynı istekte aynı",
                variant(r => { }) == path && variant(r => r.FirstFrame = 8) != path && variant(r => r.FrameCount = 130) != path && variant(r => r.Width = 80) != path && variant(r => r.Fps = new FrameRate(25, 1)) != path);
            File.SetLastWriteTimeUtc(silent, DateTime.UtcNow.AddMinutes(1));
            Check("kaynak dosya değişince (zaman damgası) eski kopya kullanılmaz", ReverseProxy.PathFor(request) != path && !ReverseProxy.IsReady(request));

            // Süre yuvarlaması: aralık kaynaktan 1 kare uzun ve sondaki artık küçük (gerçek hata: "map 0:v:0" ile hazırlanamıyordu)
            Func<long, long, string, bool> tailCase = (first, count, file) =>
            {
                var r = new ReverseRequest { SourcePath = file, Fps = fps, FirstFrame = first, FrameCount = count, Width = w, Height = h, HasAudio = file != silent };
                string p = ReverseProxy.Ensure(r);
                List<double> got = G68Lumas(p, w, h, fps), all = G68Lumas(file, w, h, fps);
                return got.Count == count && Enumerable.Range(0, (int)count).All(k => Math.Abs(got[k] - all[(int)Math.Min(all.Count - 1, first + count - 1 - k)]) <= 1.5);
            };
            Check("kaynaktan 1 kare taşan aralık, son parça 1 kare olacakken (90 + 61): son kare tekrarlanır, her kare doğru", tailCase(90, 61, silent));
            Check("kaynaktan 3 kare taşan 5 karelik aralık (148 + 5) da hazırlanır", tailCase(148, 5, silent));
            Check("aralığın TAMAMI taşan küçük istek (151 + 2): son kare tekrarlanır", tailCase(151, 2, silent));
            string sounded = Path.Combine(_work, "g68_sesli.mp4");
            Ffmpeg("-y -f lavfi -i \"nullsrc=s=" + w + "x" + h + ":r=30:d=4,geq=lum='16+mod(N*4,208)':cb=128:cr=128\" -f lavfi -i \"sine=frequency=440:duration=3.9\" -c:v libx264 -crf 10 -bf 0 -pix_fmt yuv420p -c:a aac " + Q(sounded));
            Check("sesli kaynakta sondan taşan aralık (60 + 61; ses görüntüden kısa) hazırlanır", tailCase(60, 61, sounded) && VideoInfo.Probe(ReverseProxy.PathFor(new ReverseRequest { SourcePath = sounded, Fps = fps, FirstFrame = 60, FrameCount = 61, Width = w, Height = h, HasAudio = true })).HasAudio);

            // Yalnız ses: 3 sn yükselen ton → .m4a, ters
            string tone = Path.Combine(_work, "g68_ses.wav");
            Ffmpeg("-y -f lavfi -i \"aevalsrc=0.9*sin(2*PI*440*t)*t/3:d=3:s=48000\" -ac 2 " + Q(tone));
            var audio = new ReverseRequest { SourcePath = tone, Fps = fps, FirstFrame = 0, FrameCount = 90, HasVideo = false, HasAudio = true };
            string m4a = ReverseProxy.Ensure(audio);
            double head = G68Rms(m4a, 0.1), tail = G68Rms(m4a, 2.6);
            Check("ses kaynağı: .m4a, ters (baş güçlü " + head.ToString("0.000") + ", son zayıf " + tail.ToString("0.000") + ")", m4a.EndsWith(".m4a", StringComparison.Ordinal) && head > tail * 3);

            // İptal ve bozuk girdi: yarım dosya yok
            var cancel = new ReverseRequest { SourcePath = silent, Fps = fps, FirstFrame = 0, FrameCount = 150, Width = w, Height = h };
            var cts = new CancellationTokenSource();
            cts.Cancel();
            Check("baştan iptalli istek: OperationCanceledException, dosya yok", Throws<OperationCanceledException>(() => ReverseProxy.Ensure(cancel, null, cts.Token)) && !ReverseProxy.IsReady(cancel));
            var tooLong = new ReverseRequest { SourcePath = silent, Fps = fps, FirstFrame = 100, FrameCount = 200, Width = w, Height = h };
            Check("bilerek-boz: kaynaktan uzun aralık (150 karelik videodan 100+200) doğrulamadan geçemez, kopya kalmaz",
                Throws<Exception>(() => ReverseProxy.Ensure(tooLong)) && !ReverseProxy.IsReady(tooLong));
            Check("geçersiz istek (0 kare) anlaşılır hata", Throws<ArgumentException>(() => ReverseProxy.PathFor(new ReverseRequest { SourcePath = silent, Fps = fps, FrameCount = 0, Width = w, Height = h })));
            string[] left = Directory.GetFileSystemEntries(_work).Where(p => p.Contains(".parts_") || p.Contains(".part.")).ToArray();
            Check("yarım dosya ve parça klasörü kalmadı", left.Length == 0, string.Join(", ", left));
        }

        /// <summary>Videonun her karesinin ortalama parlaklığı (yeşil kanal).</summary>
        private static List<double> G68Lumas(string path, int w, int h, FrameRate fps)
        {
            var list = new List<double>();
            var buf = new byte[w * h * 4];
            using (var reader = new FrameReader(path, w, h, fps, 0, "bt709"))
                while (reader.ReadFrame(buf))
                {
                    long sum = 0;
                    for (int i = 1; i < buf.Length; i += 4) sum += buf[i];
                    list.Add((double)sum / (w * h));
                }
            return list;
        }

        /// <summary>atSeconds'tan başlayan 0,2 saniyelik sesin etkin değeri.</summary>
        private static double G68Rms(string path, double atSeconds)
        {
            var bytes = new byte[9600 * 4];
            int have = 0;
            using (var reader = new AudioReader(path, atSeconds))
            {
                int n;
                while (have < bytes.Length && (n = reader.Read(bytes, have, bytes.Length - have)) > 0) have += n;
            }
            double sum = 0;
            for (int i = 0; i + 1 < have; i += 4) { double v = (short)(bytes[i] | (bytes[i + 1] << 8)) / 32768.0; sum += v * v; }
            return Math.Sqrt(sum / Math.Max(1, have / 4));
        }

        private sealed class Collect : IProgress<double>
        {
            private readonly List<double> _values;
            public Collect(List<double> values) { _values = values; }
            public void Report(double value) { _values.Add(value); }
        }
    }
}
