using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace TimelineSandbox
{
    /// <summary>
    /// G39 bilerek-boz: kesik videoda zaman çizgisi yarım şerit göstermemeli ve kısa şeridi önbelleğe yazmamalı
    /// (yazsaydı sonraki açılışta hep kısa görünürdü). Sağlam video 16. testte yükleniyor (bilinen iyi).
    /// </summary>
    internal static partial class Program
    {
        private static void Test17CorruptStrips()
        {
            Section("17) G39 bilerek-boz: kesik videoda şerit hatası, önbellek temiz");
            string good = StripVideo();
            string faststart = Path.Combine(_dir, "strips_faststart.mp4");
            RunFfmpeg("-nostdin -v error -y -i \"" + good + "\" -c copy -movflags +faststart \"" + faststart + "\"");
            byte[] bytes = File.ReadAllBytes(faststart);
            string cut = Path.Combine(_dir, "strips_kesik60.mp4");
            File.WriteAllBytes(cut, bytes.Take((int)(bytes.Length * 0.6)).ToArray());   // moov başta: dosya açılır, veri yarım

            string cache = MediaStrips.CacheDirectory;
            int before = Directory.Exists(cache) ? Directory.GetFiles(cache, "*.bin").Length : 0;
            using (var w = new World(1000, 320))
            {
                w.AddThree();
                w.Timeline.PixelsPerSecond = 100;
                bool loaded = false;
                w.Timeline.StripsLoaded += (s, e) => loaded = true;
                Must(w.Session.Execute("setMedia", new JObject
                {
                    ["path"] = cut, ["fps"] = "30/1", ["durationMs"] = StripVideoMs, ["width"] = 640, ["height"] = 360
                }));
                var sw = Stopwatch.StartNew();
                while (!loaded && sw.ElapsedMilliseconds < 30000) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                string error = w.Timeline.StripsError;
                Console.WriteLine("    kesik video: yüklendi=" + loaded + ", küçük resim " + w.Timeline.ThumbnailCount + ", hata: " + (error ?? "(yok)"));
                Check("bilerek-boz: kesik videoda şerit HATA veriyor, yarım şerit gösterilmiyor (küçük resim " + w.Timeline.ThumbnailCount + ")",
                    loaded && error != null && error.Contains("eksik") && w.Timeline.ThumbnailCount == 0);
                w.Timeline.Refresh();   // hata durumunda çizim de hatasız
            }
            int after = Directory.Exists(cache) ? Directory.GetFiles(cache, "*.bin").Length : 0;
            Check("bilerek-boz: kesik videonun kısa şeridi önbelleğe YAZILMADI (önbellek dosyası " + before + " → " + after + ")", after == before);

            // Bilinen iyi: aynı videonun sağlam (faststart) hâli yüklenir
            using (var w = new World(1000, 320))
            {
                bool loaded = false;
                w.Timeline.StripsLoaded += (s, e) => loaded = true;
                Must(w.Session.Execute("setMedia", new JObject
                {
                    ["path"] = faststart, ["fps"] = "30/1", ["durationMs"] = StripVideoMs, ["width"] = 640, ["height"] = 360
                }));
                var sw = Stopwatch.StartNew();
                while (!loaded && sw.ElapsedMilliseconds < 30000) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                Check("bilerek-boz: sağlam videoda şerit yüklendi, hata yok (küçük resim " + w.Timeline.ThumbnailCount + ")",
                    loaded && w.Timeline.StripsError == null && Math.Abs(w.Timeline.ThumbnailCount - 20) <= 1);
            }
        }
    }
}
