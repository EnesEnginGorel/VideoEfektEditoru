using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MyProject.Engine.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G86 (T6-1 D): klip an puanı (netlik, pozlama, hareket, ivme tepesi) ve analysis.json'daki sürümlü "clipScore" bölümü.
    internal static partial class Program
    {
        /// <summary>Tohumlu gürültü karoları (8×8 piksellik gri kareler): her yerinde tutunacak desen olan bir "manzara".</summary>
        private static byte[] G86Noise(int w, int h, uint seed)
        {
            var tiles = new byte[(w / 8 + 1) * (h / 8 + 1)];
            uint s = seed;
            for (int i = 0; i < tiles.Length; i++) { s ^= s << 13; s ^= s >> 17; s ^= s << 5; tiles[i] = (byte)(50 + s % 150); }
            var g = new byte[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) g[y * w + x] = tiles[(y / 8) * (w / 8 + 1) + x / 8];
            return g;
        }

        private static byte[] G86Blur(byte[] g, int w, int h, int radius)
        {
            var d = new byte[g.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int sum = 0, n = 0;
                    for (int dy = -radius; dy <= radius; dy++)
                        for (int dx = -radius; dx <= radius; dx++)
                        {
                            int xx = Math.Min(w - 1, Math.Max(0, x + dx)), yy = Math.Min(h - 1, Math.Max(0, y + dy));
                            sum += g[yy * w + xx]; n++;
                        }
                    d[y * w + x] = (byte)(sum / n);
                }
            return d;
        }

        /// <summary>w×h penceresi: büyük desenin (bw genişlik) (x0, y0) noktasından kesilir.</summary>
        private static byte[] G86Window(byte[] big, int bw, int x0, int y0, int w, int h)
        {
            var g = new byte[w * h];
            for (int y = 0; y < h; y++) Array.Copy(big, (y0 + y) * bw + x0, g, y * w, w);
            return g;
        }

        /// <summary>Gri karelerden mp4 (30 fps).</summary>
        private static string G86Video(string name, int frames, Func<int, byte[]> frame)
        {
            string raw = Path.Combine(_g45Dir, name + ".gray"), mp4 = Path.Combine(_g45Dir, name + ".mp4");
            using (var fs = new FileStream(raw, FileMode.Create))
                for (int i = 0; i < frames; i++) { byte[] g = frame(i); fs.Write(g, 0, g.Length); }
            G45Ffmpeg("-f rawvideo -pix_fmt gray -s 320x180 -r 30 -i \"" + raw + "\" -c:v libx264 -preset veryfast -crf 12 -pix_fmt yuv420p \"" + mp4 + "\"");
            File.Delete(raw);
            return mp4;
        }

        static partial void G86_ClipScore()
        {
            Section("G86-4 klip an puanı: netlik, pozlama, hareket (küçük karede blok eşleme), ivme tepesi");
            const int w = 160, h = 90;
            byte[] sharp = G86Noise(w, h, 7);
            double s0 = ClipScorer.LaplacianVariance(sharp, w, h), s1 = ClipScorer.LaplacianVariance(G86Blur(sharp, w, h, 1), w, h), s2 = ClipScorer.LaplacianVariance(G86Blur(sharp, w, h, 3), w, h);
            Check("G86 bulanıklık arttıkça netlik düşer (" + s0.ToString("0") + " > " + s1.ToString("0") + " > " + s2.ToString("0") + ")", s0 > s1 * 1.5 && s1 > s2 * 1.5);
            var black = new byte[w * h];
            byte[] white = Enumerable.Repeat((byte)255, w * h).ToArray();
            Check("G86 siyah ve beyaz karede pozlama 0, netlik 0; desenli karede ikisi de büyük", ClipScorer.Exposure(black) == 0 && ClipScorer.Exposure(white) == 0
                && ClipScorer.LaplacianVariance(black, w, h) == 0 && ClipScorer.LaplacianVariance(white, w, h) == 0 && ClipScorer.Exposure(sharp) > 0.7);

            byte[] big = G86Noise(320, 200, 11);
            byte[] start = G86Window(big, 320, 80, 60, w, h);
            var shifts = new[] { new[] { 0, 0 }, new[] { 1, 0 }, new[] { 7, -3 }, new[] { -18, 5 }, new[] { 22, 14 } };
            var wrong = new List<string>();
            foreach (int[] sh in shifts)
            {
                // görüntü sağa/aşağı (dx, dy) gitti = pencere sola/yukarı kaydı
                byte[] moved = G86Window(big, 320, 80 - sh[0], 60 - sh[1], w, h);
                double dx, dy;
                double m = ClipScorer.Motion(start, moved, w, h, out dx, out dy);
                if (Math.Abs(dx - sh[0]) > 1 || Math.Abs(dy - sh[1]) > 1 || Math.Abs(m - Math.Sqrt(sh[0] * sh[0] + sh[1] * sh[1])) > 1.5)
                    wrong.Add(sh[0] + "," + sh[1] + " → " + dx + "," + dy + " (" + m.ToString("0.0") + ")");
            }
            Check("G86 bilinen kaydırma ≤ 1 px hatayla ölçülür (0 … 22 piksel, iki yön)", wrong.Count == 0, string.Join(" | ", wrong));
            double fx, fy;
            Check("G86 düz (desensiz) karede hareket 0 sayılır", ClipScorer.Motion(black, white, w, h, out fx, out fy) == 0);

            // video 1: desen 2 sn boyunca sağa kayar (saniyede 80 px), sonra ANİDEN durur
            byte[] pan = G86Noise(640, 180, 23);
            string stopVideo = G86Video("ani_durus", 120, i => G86Window(pan, 640, 240 - (int)Math.Round(80 * Math.Min(i, 60) / 30.0), 0, 320, 180));
            ClipScores st = ClipScorer.Compute(stopVideo);
            Check("G86 5 örnek/sn: 4 sn → 20 örnek, küçük kare 160×90", st.Samples.Count == 20 && st.Width == 160 && st.Height == 90 && st.Samples[5].AtMs == 1000, st.Samples.Count + " " + st.Width + "x" + st.Height);
            Check("G86 hareketli kısımda sağa 8 px/örnek, durunca 0", Math.Abs(st.Samples[5].Dx - 8) <= 1 && Math.Abs(st.Samples[5].Motion - 8) <= 1.5 && st.Samples[15].Motion < 0.5,
                st.Samples[5].Dx + " " + st.Samples[5].Motion + " " + st.Samples[15].Motion);
            Check("G86 ani duruş anı ≤ 1 örnek (200 ms) hatayla bulunur, ivme eksi (" + st.AccelPeakMs + " ms, " + st.AccelPeak.ToString("0.0", CultureInfo.InvariantCulture) + ")",
                Math.Abs(st.AccelPeakMs - 2000) <= 200 && st.AccelPeak < -2);
            Check("G86 belirlenimli: iki hesap bayt bayt aynı", ClipScorer.Compute(stopVideo).ToJObject().ToString() == st.ToJObject().ToString());

            // video 2: 1 sn siyah, 1 sn beyaz, 1 sn keskin, 1 sn bulanık
            byte[] tex = G86Noise(320, 180, 31), soft = G86Blur(tex, 320, 180, 6);
            byte[] b0 = new byte[320 * 180], w0 = Enumerable.Repeat((byte)255, 320 * 180).ToArray();
            string mixed = G86Video("karisik", 120, i => i < 30 ? b0 : i < 60 ? w0 : i < 90 ? tex : soft);
            ClipScores q = ClipScorer.Compute(mixed);
            double black1 = q.Samples[2].Score, white1 = q.Samples[7].Score, sharp1 = q.Samples[12].Score, soft1 = q.Samples[17].Score;
            Check("bilerek-boz: siyah ve beyaz kare en altta, keskin > bulanık", black1 == 0 && white1 == 0 && soft1 > 0 && sharp1 > soft1 * 1.3 && q.Samples.Min(x => x.Score) == 0,
                black1 + " " + white1 + " " + sharp1 + " " + soft1);
            Check("G86 hareketsiz videoda ivme tepesi yok sayılabilir ya da kesme anındadır", q.AccelPeakMs == -1 || q.AccelPeakMs % 1000 >= 800 || q.AccelPeakMs % 1000 <= 200, q.AccelPeakMs + "");

            // önbellek: eski (puansız) analysis.json geçerli kalır; puanlar sürümlü bölüm olarak eklenir
            MediaAnalysis plain = AnalysisCache.Compute(stopVideo, true);
            AnalysisCache.Save(stopVideo, plain);
            MediaAnalysis old = AnalysisCache.TryLoad(stopVideo);
            Check("G86 puansız (eski) analysis.json geçerli: ClipScore null", old != null && old.ClipScore == null && File.ReadAllText(MediaAnalysis.SidecarPath(stopVideo)).IndexOf("clipScore", StringComparison.Ordinal) < 0);
            ClipScores first = ClipScorer.GetOrCompute(stopVideo, false);
            MediaAnalysis after = AnalysisCache.TryLoad(stopVideo);
            Check("G86 puanlar analysis.json'a eklenir (version 1), analizin kalanı aynı", after != null && after.ClipScore != null && after.ClipScore.Samples.Count == first.Samples.Count
                && after.ClipScore.AccelPeakMs == st.AccelPeakMs && after.SceneCuts.Count == plain.SceneCuts.Count && after.AnalyzerVersion == plain.AnalyzerVersion);
            DateTime stamp = File.GetLastWriteTimeUtc(MediaAnalysis.SidecarPath(stopVideo));
            System.Threading.Thread.Sleep(30);
            ClipScorer.GetOrCompute(stopVideo, false);
            Check("G86 ikinci istek önbellekten (dosya yeniden yazılmaz)", File.GetLastWriteTimeUtc(MediaAnalysis.SidecarPath(stopVideo)) == stamp);
            JObject json = JObject.Parse(File.ReadAllText(MediaAnalysis.SidecarPath(stopVideo)));
            json["clipScore"]["version"] = 999;
            File.WriteAllText(MediaAnalysis.SidecarPath(stopVideo), json.ToString());
            MediaAnalysis stale = AnalysisCache.TryLoad(stopVideo);
            Check("bilerek-boz: puan sürümü tutmuyorsa yalnız puanlar geçersiz, analiz geçerli", stale != null && stale.ClipScore == null);
        }
    }
}
