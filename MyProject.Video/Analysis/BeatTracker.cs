using System;
using System.Collections.Generic;

namespace MyProject.Video.Analysis
{
    /// <summary>Tempo kestirimi sonucu: BPM, güven (0–1) ve vuruş anları (ms). Saf hesap: ses dosyası bilmez, yalnız onset listesi alır.</summary>
    public sealed class TempoResult
    {
        public double Bpm { get; set; }
        public double PeriodMs { get; set; }
        public double Confidence { get; set; }
        public List<long> BeatTimesMs { get; } = new List<long>();
        public string Warning { get; set; }
    }

    /// <summary>
    /// Onset listesinden tempo ve vuruş ızgarası bulur:
    ///  1) Her onset 1 ms çözünürlüklü bir "vuruş sinyaline" küçük bir tepecik (Gauss) olarak konur.
    ///  2) Öz-ilinti (autocorrelation): sinyali kendi kaydırılmışıyla çarparız. Müzik tekrarlıdır: sinyal bir vuruş süresi kadar kayınca
    ///     tepecikler yeniden üst üste biner ve çarpım büyür. En yüksek kaydırma = vuruş aralığı (60–200 BPM arası, 120'ye hafif öncelikli).
    ///  3) Faz + hafif tempo araması: ızgaranın (başlangıç + k·aralık) onsetlere en çok oturduğu başlangıç ve aralık seçilir.
    ///  4) Her ızgara noktası yakındaki onsete yapıştırılır; yapışanlara doğru çizgi uydurulur (tempo ince ayarı).
    /// </summary>
    public static class BeatTracker
    {
        public const double MinBpm = 60, MaxBpm = 200, PreferredBpm = 120;
        private const double GaussSigmaMs = 8;

        public static TempoResult Estimate(IList<OnsetInfo> onsets, long durationMs)
        {
            var result = new TempoResult();
            if (onsets == null || onsets.Count < 4 || durationMs < 2000)
            {
                result.Warning = "Tempo bulunamadı: yeterli ani ses artışı (vuruş) yok (en az 4 onset ve 2 sn ses gerekir).";
                return result;
            }

            // ---- 1) Vuruş sinyali: her onset için ±3σ genişlikte Gauss tepeciği, yüksekliği = güç
            int n = (int)durationMs + 100;
            var sig = new double[n];
            int radius = (int)(3 * GaussSigmaMs);
            foreach (OnsetInfo o in onsets)
            {
                for (int d = -radius; d <= radius; d++)
                {
                    long t = o.AtMs + d;
                    if (t < 0 || t >= n) continue;
                    sig[t] += o.Strength * Math.Exp(-0.5 * d * d / (GaussSigmaMs * GaussSigmaMs));
                }
            }
            double mean = 0;
            for (int i = 0; i < n; i++) mean += sig[i];
            mean /= n;
            double energy = 0;
            for (int i = 0; i < n; i++) { sig[i] -= mean; energy += sig[i] * sig[i]; }
            if (energy <= 1e-12)
            {
                result.Warning = "Tempo bulunamadı: vuruş sinyali düz.";
                return result;
            }

            // ---- 2) Öz-ilinti: lag = vuruş aralığı (ms). 60 BPM = 1000 ms, 200 BPM = 300 ms
            int minLag = (int)Math.Floor(60000.0 / MaxBpm) - 10, maxLag = (int)Math.Ceiling(60000.0 / MinBpm) + 10;
            if (maxLag >= n - 100) maxLag = n - 101;
            if (maxLag <= minLag + 5)
            {
                result.Warning = "Tempo bulunamadı: ses tempo aramak için çok kısa.";
                return result;
            }
            var acf = new double[maxLag + 2];
            for (int lag = minLag; lag <= maxLag; lag++)
            {
                double sum = 0;
                int limit = n - lag;
                for (int t = 0; t < limit; t++) sum += sig[t] * sig[t + lag];
                acf[lag] = sum / energy;
            }

            int best = -1;
            double bestScore = double.MinValue;
            int lagLo = (int)(60000.0 / MaxBpm), lagHi = Math.Min(maxLag - 1, (int)(60000.0 / MinBpm));
            for (int lag = lagLo; lag <= lagHi; lag++)
            {
                double bpm = 60000.0 / lag;
                double octaves = Math.Log(bpm / PreferredBpm, 2.0) / 0.6;
                double score = acf[lag] * (1.0 + 0.12 * Math.Exp(-0.5 * octaves * octaves));   // 120 BPM civarına hafif öncelik: yarım/çift tempo karışmasın
                if (score > bestScore) { bestScore = score; best = lag; }
            }
            if (best < 0 || acf[best] <= 0)
            {
                result.Warning = "Tempo bulunamadı: vuruş sinyalinde tekrar yok (öz-ilinti sıfır).";
                return result;
            }
            // Parabolle ms altı ince ayar
            double period0 = best;
            double a0 = acf[best - 1], a1 = acf[best], a2 = acf[best + 1];
            double denom = a0 - 2 * a1 + a2;
            if (denom < -1e-12) period0 = best + 0.5 * (a0 - a2) / denom;
            double acfPeak = Math.Max(0, Math.Min(1, a1));

            // ---- 3) Izgara: başlangıç (faz) + aralık araması
            int count = onsets.Count;
            var ot = new double[count];
            var os = new double[count];
            for (int i = 0; i < count; i++) { ot[i] = onsets[i].AtMs; os[i] = onsets[i].Strength; }
            double bestT = period0, bestPhase = 0, bestGrid = -1;
            for (int j = -20; j <= 20; j++)
            {
                double T = period0 * (1.0 + 0.001 * j);
                for (double phase = 0; phase < T; phase += 4.0)
                {
                    double score = GridScore(ot, os, T, phase, 30.0);
                    if (score > bestGrid + 1e-12) { bestGrid = score; bestT = T; bestPhase = phase; }
                }
            }

            // ---- 4) Yapıştır + doğru uydur (iki tur)
            double period = bestT, phase0 = bestPhase;
            List<KeyValuePair<int, double>> matched;
            for (int round = 0; round < 2; round++)
            {
                matched = MatchGrid(ot, period, phase0, durationMs);
                if (matched.Count < 4) break;
                double mk = 0, mt = 0;
                foreach (var m in matched) { mk += m.Key; mt += m.Value; }
                mk /= matched.Count; mt /= matched.Count;
                double sxx = 0, sxy = 0;
                foreach (var m in matched) { sxx += (m.Key - mk) * (m.Key - mk); sxy += (m.Key - mk) * (m.Value - mt); }
                if (sxx <= 0) break;
                double slope = sxy / sxx;
                if (Math.Abs(slope - period) / period > 0.03) break;   // uydurma tutarsız: arama sonucunu koru
                period = slope;
                phase0 = mt - slope * mk;
                while (phase0 < 0) phase0 += period;
                while (phase0 >= period) phase0 -= period;
            }
            matched = MatchGrid(ot, period, phase0, durationMs);

            // ---- Güven: ızgara, rastgele bir ızgaranın tutturacağından ne kadar fazla onset gücünü açıklıyor? + öz-ilinti tepesi
            double total = 0, near = 0;
            for (int i = 0; i < count; i++)
            {
                total += os[i];
                double d = Math.Abs(Fold(ot[i] - phase0, period));
                if (d <= 25.0) near += os[i];
            }
            double frac = total > 0 ? near / total : 0;
            double chance = Math.Min(0.9, 50.0 / period);
            double gridConf = Math.Max(0, (frac - chance) / (1 - chance));
            double conf = Math.Sqrt(gridConf * acfPeak);
            if (count < 8) conf *= count / 8.0;

            // ---- Vuruş zamanları: yapışan onsetin kendi zamanı, yoksa ızgara; ±2 vuruş içinde hiç yapışan olmayan bölgeler atılır
            int kmax = (int)Math.Floor((durationMs - phase0) / period);
            var matchedByK = new Dictionary<int, double>();
            foreach (var m in matched) matchedByK[m.Key] = m.Value;
            for (int k = 0; k <= kmax; k++)
            {
                bool ok = false;
                for (int d = -2; d <= 2 && !ok; d++) ok = matchedByK.ContainsKey(k + d);
                if (!ok) continue;
                double t;
                if (!matchedByK.TryGetValue(k, out t)) t = phase0 + k * period;
                result.BeatTimesMs.Add((long)Math.Round(t));
            }

            result.PeriodMs = period;
            result.Bpm = Math.Round(60000.0 / period, 1);
            result.Confidence = Math.Round(Math.Max(0, Math.Min(1, conf)), 3);
            return result;
        }

        /// <summary>Izgaranın onsetlere oturma puanı: her onsetin gücü × (ızgara noktasına yakınlığı; üçgen çekirdek).</summary>
        private static double GridScore(double[] t, double[] s, double period, double phase, double width)
        {
            double sum = 0;
            for (int i = 0; i < t.Length; i++)
            {
                double d = Math.Abs(Fold(t[i] - phase, period));
                if (d < width) sum += s[i] * (1.0 - d / width);
            }
            return sum;
        }

        /// <summary>x'i [-period/2, period/2) aralığına katla: en yakın ızgara noktasına işaretli uzaklık.</summary>
        private static double Fold(double x, double period)
        {
            double r = x - Math.Floor(x / period) * period;   // [0, period)
            return r >= period / 2 ? r - period : r;
        }

        /// <summary>Her ızgara noktası k (phase + k·period) için tolerans içindeki en yakın onseti bul: (k, onset zamanı).</summary>
        private static List<KeyValuePair<int, double>> MatchGrid(double[] t, double period, double phase, long durationMs)
        {
            double tol = Math.Min(60.0, 0.15 * period);
            var list = new List<KeyValuePair<int, double>>();
            int kmax = (int)Math.Floor((durationMs - phase) / period);
            int j = 0;
            for (int k = 0; k <= kmax; k++)
            {
                double g = phase + k * period;
                while (j < t.Length && t[j] < g - tol) j++;
                double bestD = tol + 1;
                double bestT = 0;
                for (int q = j; q < t.Length && t[q] <= g + tol; q++)
                {
                    double d = Math.Abs(t[q] - g);
                    if (d < bestD) { bestD = d; bestT = t[q]; }
                }
                if (bestD <= tol) list.Add(new KeyValuePair<int, double>(k, bestT));
            }
            return list;
        }
    }
}
