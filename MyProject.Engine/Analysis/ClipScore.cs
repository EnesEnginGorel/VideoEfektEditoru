using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Analysis
{
    /// <summary>Videonun bir anının puanları. Piksel ölçüleri küçük çözümleme karesinin (uzun kenar 160) pikselidir.</summary>
    public sealed class ClipSample
    {
        /// <summary>KAYNAK zamanı (ms).</summary>
        public long AtMs { get; set; }
        /// <summary>Netlik: Laplacian varyansı (keskin kenar çok → büyük; bulanık ya da düz → küçük).</summary>
        public double Sharpness { get; set; }
        /// <summary>Pozlama 0–1: orta parlaklık 1; kapkara ya da patlamış beyaz 0.</summary>
        public double Exposure { get; set; }
        /// <summary>Önceki örneğe göre hareket (piksel; blokların ortalama kayması). İlk örnekte 0.</summary>
        public double Motion { get; set; }
        /// <summary>Genel kayma (blokların ortancası): görüntü sağa/aşağı gittiyse artı.</summary>
        public double Dx { get; set; }
        public double Dy { get; set; }
        /// <summary>Toplam görüntü kalitesi 0–1 = pozlama × netlik / (netlik + 200).</summary>
        public double Score { get; set; }
    }

    /// <summary>Bir videonun an puanları (analysis.json'da isteğe bağlı "clipScore" bölümü; kendi sürümü vardır).</summary>
    public sealed class ClipScores
    {
        /// <summary>Puanlama algoritmasının sürümü; değişince yalnız bu bölüm yeniden hesaplanır (analizin geri kalanı geçerli kalır).</summary>
        public const int CurrentVersion = 1;
        public const int SamplesPerSecond = 5;

        public int Width { get; set; }
        public int Height { get; set; }
        public List<ClipSample> Samples { get; } = new List<ClipSample>();
        /// <summary>Hareketin en sert hızlandığı ya da durduğu an (ms); hareket yoksa -1.</summary>
        public long AccelPeakMs { get; set; } = -1;
        /// <summary>O andaki ivme (piksel/örnek): artı = ani hızlanma, eksi = ani duruş.</summary>
        public double AccelPeak { get; set; }

        public JObject ToJObject()
        {
            var samples = new JArray();
            foreach (ClipSample s in Samples)
                samples.Add(new JObject
                {
                    ["atMs"] = s.AtMs, ["sharpness"] = s.Sharpness, ["exposure"] = s.Exposure, ["motion"] = s.Motion,
                    ["dx"] = s.Dx, ["dy"] = s.Dy, ["score"] = s.Score
                });
            var o = new JObject { ["version"] = CurrentVersion, ["samplesPerSecond"] = SamplesPerSecond, ["width"] = Width, ["height"] = Height, ["samples"] = samples };
            if (AccelPeakMs >= 0) { o["accelPeakMs"] = AccelPeakMs; o["accelPeak"] = AccelPeak; }
            return o;
        }

        /// <summary>Sürümü bu koda uymuyorsa null (yeniden hesaplanır).</summary>
        public static ClipScores FromJObject(JObject o)
        {
            if (o == null || (int)o["version"] != CurrentVersion) return null;
            var c = new ClipScores { Width = (int)o["width"], Height = (int)o["height"] };
            foreach (JObject s in (JArray)o["samples"])
                c.Samples.Add(new ClipSample
                {
                    AtMs = (long)s["atMs"], Sharpness = (double)s["sharpness"], Exposure = (double)s["exposure"], Motion = (double)s["motion"],
                    Dx = (double)s["dx"], Dy = (double)s["dy"], Score = (double)s["score"]
                });
            if (o["accelPeakMs"] != null) { c.AccelPeakMs = (long)o["accelPeakMs"]; c.AccelPeak = (double)o["accelPeak"]; }
            return c;
        }
    }

    /// <summary>
    /// G86: "en iyi an" için görüntü ölçüleri (arayüzsüz): saniyede 5 küçük gri kare alınır; her birinde netlik, pozlama ve bir öncekine göre hareket ölçülür.
    /// Belirlenimlidir (aynı dosya → aynı sayılar). Sesi ve anlamı bilmez: "gol oldu" anını değil, keskin/iyi ışıklı ve hareketin sertçe değiştiği anı bulur.
    /// </summary>
    public static class ClipScorer
    {
        public const int LongSide = 160;
        private const int BlocksX = 4, BlocksY = 3;
        private const int CoarseRadius = 12;   // yarı çözünürlükte ±12 → tam küçük karede ±24 piksel
        private const double TextureMin = 4.0;   // bundan düz blokta (gökyüzü, duvar) kayma ölçülemez

        /// <summary>
        /// Önbellekteki puanları verir; yoksa hesaplayıp analysis.json'a ekler (ses/sahne analizi yoksa önce o hesaplanır).
        /// Eski (puansız) analysis.json geçerli kalır: yalnız "clipScore" bölümü eklenir.
        /// </summary>
        public static ClipScores GetOrCompute(string videoPath, bool force, CancellationToken ct = default(CancellationToken), IMediaBackend media = null)
        {
            bool cached;
            MediaAnalysis a = AnalysisCache.GetOrCompute(videoPath, true, false, out cached, null, ct, media);
            if (!force && a.ClipScore != null) return a.ClipScore;
            a.ClipScore = Compute(videoPath, ct, media);
            try { AnalysisCache.Save(videoPath, a); }
            catch (IOException) { a.Warnings.Add("Puanlar önbelleğe yazılamadı (klasör salt okunur olabilir); bir dahaki sefer yeniden hesaplanır."); }
            catch (UnauthorizedAccessException) { a.Warnings.Add("Puanlar önbelleğe yazılamadı (klasör salt okunur olabilir); bir dahaki sefer yeniden hesaplanır."); }
            return a.ClipScore;
        }

        public static ClipScores Compute(string videoPath, CancellationToken ct = default(CancellationToken), IMediaBackend media = null)
        {
            IMediaBackend backend = media ?? MediaBackends.Default;
            VideoInfo info = backend.Probe.Probe(videoPath);
            double scale = LongSide / (double)Math.Max(1, Math.Max(info.DisplayWidth, info.DisplayHeight));
            int w = Math.Max(16, (int)Math.Round(info.DisplayWidth * scale / 2) * 2), h = Math.Max(16, (int)Math.Round(info.DisplayHeight * scale / 2) * 2);
            var result = new ClipScores { Width = w, Height = h };

            var bgra = new byte[w * h * 4];
            var prev = new byte[w * h];
            var cur = new byte[w * h];
            var motion = new List<double>();
            using (IFrameSource reader = backend.OpenReader(videoPath, w, h, new FrameRate(ClipScores.SamplesPerSecond, 1), 0, "bt709"))
            {
                while (reader.ReadFrame(bgra))
                {
                    ct.ThrowIfCancellationRequested();
                    ToGray(bgra, cur);
                    double sharp = LaplacianVariance(cur, w, h), exposure = Exposure(cur);
                    double m = 0, dx = 0, dy = 0;
                    if (result.Samples.Count > 0) m = Motion(prev, cur, w, h, out dx, out dy);
                    motion.Add(m);
                    result.Samples.Add(new ClipSample
                    {
                        AtMs = result.Samples.Count * 1000L / ClipScores.SamplesPerSecond,
                        Sharpness = Math.Round(sharp, 2), Exposure = Math.Round(exposure, 4), Motion = Math.Round(m, 3),
                        Dx = dx, Dy = dy, Score = Math.Round(exposure * sharp / (sharp + 200.0), 4)
                    });
                    byte[] t = prev; prev = cur; cur = t;
                }
                FrameReadOutcome outcome = reader.Finish(-1);
                if (result.Samples.Count == 0) throw new InvalidDataException("Videodan kare okunamadı: " + videoPath + (outcome.Failed ? " (" + outcome.ExitCode + ")" : ""));
            }
            AccelPeak(motion, result);
            return result;
        }

        // İvme = hareketin bir örnekten ötekine değişimi. motion[i], (i−1 → i) kaymasıdır; değişim i−1. örneğin anındadır.
        private static void AccelPeak(IList<double> motion, ClipScores result)
        {
            double best = 0.5;   // yarım pikselden küçük oynama "ivme" sayılmaz
            for (int i = 2; i < motion.Count; i++)
            {
                double a = motion[i] - motion[i - 1];
                if (Math.Abs(a) <= best) continue;
                best = Math.Abs(a);
                result.AccelPeakMs = result.Samples[i - 1].AtMs;
                result.AccelPeak = Math.Round(a, 3);
            }
        }

        public static void ToGray(byte[] bgra, byte[] gray)
        {
            for (int i = 0; i < gray.Length; i++)
                gray[i] = (byte)((29 * bgra[i * 4] + 150 * bgra[i * 4 + 1] + 77 * bgra[i * 4 + 2] + 128) >> 8);   // 0,114·B + 0,587·G + 0,299·R
        }

        /// <summary>
        /// Netlik: her pikselden dört komşusunun ortalamasını çıkar (Laplacian): düz alanda 0, keskin kenarda büyük. Bu farkların ne kadar
        /// yayıldığı (varyans) netliktir; bulanıklaştırmak kenarları yumuşatır ve sayıyı düşürür.
        /// </summary>
        public static double LaplacianVariance(byte[] gray, int w, int h)
        {
            double sum = 0, sum2 = 0;
            long n = 0;
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    int i = y * w + x;
                    int l = 4 * gray[i] - gray[i - 1] - gray[i + 1] - gray[i - w] - gray[i + w];
                    sum += l; sum2 += (double)l * l; n++;
                }
            if (n == 0) return 0;
            double mean = sum / n;
            return Math.Max(0, sum2 / n - mean * mean);
        }

        /// <summary>Ortalama parlaklık ortaya (118) yakınsa 1; kırpılmış (≤ 8 ya da ≥ 247) piksel oranı kadar düşer.</summary>
        public static double Exposure(byte[] gray)
        {
            long sum = 0, clipped = 0;
            foreach (byte g in gray) { sum += g; if (g <= 8 || g >= 247) clipped++; }
            double mean = sum / (double)gray.Length;
            return Math.Max(0, 1 - Math.Abs(mean - 118) / 118.0) * (1 - clipped / (double)gray.Length);
        }

        /// <summary>
        /// Blok eşleme: kare 4×3 bloğa bölünür; her blok için "önceki karede nereden gelmiş?" aranır (önce yarı çözünürlükte geniş,
        /// sonra ince). Dönüş: blok kaymalarının ortalama uzunluğu; dx/dy ortancası (genel kayma, ör. kamera).
        /// </summary>
        public static double Motion(byte[] prev, byte[] cur, int w, int h, out double dx, out double dy)
        {
            int hw = w / 2, hh = h / 2;
            byte[] p2 = Half(prev, w, h), c2 = Half(cur, w, h);
            var xs = new List<int>();
            var ys = new List<int>();
            double total = 0;
            for (int by = 0; by < BlocksY; by++)
                for (int bx = 0; bx < BlocksX; bx++)
                {
                    int x0 = bx * w / BlocksX, x1 = (bx + 1) * w / BlocksX, y0 = by * h / BlocksY, y1 = (by + 1) * h / BlocksY;
                    if (Texture(cur, w, x0, y0, x1, y1) < TextureMin) continue;
                    int cx, cy, fx, fy;
                    Search(p2, c2, hw, hh, x0 / 2, y0 / 2, x1 / 2, y1 / 2, 0, 0, CoarseRadius, out cx, out cy);
                    Search(prev, cur, w, h, x0, y0, x1, y1, cx * 2, cy * 2, 2, out fx, out fy);
                    xs.Add(fx); ys.Add(fy);
                    total += Math.Sqrt(fx * fx + fy * fy);
                }
            if (xs.Count == 0) { dx = dy = 0; return 0; }
            xs.Sort(); ys.Sort();
            dx = (xs[(xs.Count - 1) / 2] + xs[xs.Count / 2]) / 2.0;
            dy = (ys[(ys.Count - 1) / 2] + ys[ys.Count / 2]) / 2.0;
            return total / xs.Count;
        }

        private static byte[] Half(byte[] src, int w, int h)
        {
            var d = new byte[(w / 2) * (h / 2)];
            for (int y = 0; y < h / 2; y++)
                for (int x = 0; x < w / 2; x++)
                {
                    int i = 2 * y * w + 2 * x;
                    d[y * (w / 2) + x] = (byte)((src[i] + src[i + 1] + src[i + w] + src[i + w + 1] + 2) >> 2);
                }
            return d;
        }

        // Ortalama komşu farkı: blokta tutunacak desen var mı
        private static double Texture(byte[] g, int w, int x0, int y0, int x1, int y1)
        {
            long sum = 0, n = 0;
            for (int y = y0; y < y1 - 1; y++)
                for (int x = x0; x < x1 - 1; x++)
                {
                    int i = y * w + x;
                    sum += Math.Abs(g[i + 1] - g[i]) + Math.Abs(g[i + w] - g[i]); n++;
                }
            return n == 0 ? 0 : sum / (double)n;
        }

        // cur'daki blok (x0..x1, y0..y1), prev'de (x−dx, y−dy)'de aranır; ortalama mutlak farkı en küçük kayma. Eşitlikte küçük kayma kazanır.
        private static void Search(byte[] prev, byte[] cur, int w, int h, int x0, int y0, int x1, int y1, int startDx, int startDy, int radius, out int bestDx, out int bestDy)
        {
            bestDx = 0; bestDy = 0;
            double best = double.MaxValue;
            int bestLen = int.MaxValue;
            int need = Math.Max(1, (x1 - x0) * (y1 - y0) / 2);   // karenin dışına taşan aday: bloğun en az yarısı örtüşmeli
            for (int dy = startDy - radius; dy <= startDy + radius; dy++)
                for (int dx = startDx - radius; dx <= startDx + radius; dx++)
                {
                    int ax = Math.Max(x0, dx), bx = Math.Min(x1, w + dx), ay = Math.Max(y0, dy), by = Math.Min(y1, h + dy);
                    int area = Math.Max(0, bx - ax) * Math.Max(0, by - ay);
                    if (area < need) continue;
                    long sum = 0;
                    for (int y = ay; y < by; y++)
                    {
                        int c = y * w + ax, p = (y - dy) * w + ax - dx;
                        for (int x = ax; x < bx; x++, c++, p++) sum += Math.Abs(cur[c] - prev[p]);
                    }
                    double mad = sum / (double)area;
                    int len = dx * dx + dy * dy;
                    if (mad < best - 1e-9 || (mad < best + 1e-9 && len < bestLen)) { best = mad; bestLen = len; bestDx = dx; bestDy = dy; }
                }
        }
    }
}
