using System;
using System.Collections.Generic;
using System.Linq;

namespace MyProject.Video.Analysis
{
    /// <summary>
    /// G99: tempoyu KULLANICI söyleyince vuruş ızgarası. Otomatik bulmadan (<see cref="BeatTracker"/>) farkı: tempo aranmaz, yalnız ızgaranın nereye
    /// oturacağı bulunur. Ses yeniden çözülmez; analizdeki onsetler ve düzey zarfları yeter. Belirlenimli (rastgelelik yok).
    /// </summary>
    public static class TempoGrid
    {
        public const double MinBpm = 30, MaxBpm = 400;

        /// <summary>Verilen BPM en çok bu oranda düzeltilir: yazılan sayı yuvarlaktır (128,6 = 128,571), uzun parçada fark birikir.</summary>
        private const double MaxCorrection = 0.005;
        /// <summary>Düzeltme ancak ızgara belirgin daha iyi oturuyorsa ve parça boyunca birikecek kayma bundan (ms) büyükse yapılır.</summary>
        private const double MinGain = 1.03, MinDriftMs = 10;
        /// <summary>Arama için en güçlü bu kadar onset yeter (10 dakikalık parçada da hızlı kalsın).</summary>
        private const int MaxOnsets = 1500;
        private const double Width = 30.0, Near = 25.0;
        /// <summary>İki başlangıcın puanı %5'ten yakınsa berabere (analizin kendi vuruşları seçer); %10'dan yakınsa öteki de söylenir.</summary>
        private const double Tie = 0.95, Close = 0.90;

        /// <summary>Bulunan oturuş.</summary>
        public sealed class Fit
        {
            /// <summary>Verilen BPM ya da onun ince ayarlanmış hâli (3 basamak).</summary>
            public double Bpm { get; internal set; }
            /// <summary>Izgaranın ses duyulan ilk noktası, ms.</summary>
            public long FirstBeatMs { get; internal set; }
            /// <summary>Onset gücünün ne kadarı ızgaraya (±25 ms) oturuyor, 0–1. Rastgele ızgarada yaklaşık 50 / vuruş aralığı.</summary>
            public double Share { get; internal set; }
            /// <summary>
            /// Neredeyse aynı derecede iyi oturan ikinci başlangıç (çoğu kez yarım vuruş sonrası); yoksa null. Vuruş arası sesleri vuruşlar kadar güçlü
            /// müzikte hangisinin "bir" olduğu yalnız sesten anlaşılmaz: kullanıcı dinleyip seçer.
            /// </summary>
            public long? AlternativeMs { get; internal set; }
        }

        /// <summary>
        /// Izgarayı onsetlere en iyi oturtan başlangıcı bulur. Yazılan BPM yuvarlaksa binde 5 içinde ince ayar yapar: 140 yerine 139,9 yazmak 3 dakikada
        /// vuruşu 130 ms kaydırır. Tam sayı zaten oturuyorsa verilen BPM aynen kalır.
        /// </summary>
        /// <param name="detected">Otomatik bulunan vuruşlar (ms); yalnız beraberlikte bakılır. null olabilir.</param>
        public static Fit FindFirstBeat(IList<OnsetInfo> onsets, double bpm, IList<long> detected = null)
        {
            if (!(bpm >= MinBpm && bpm <= MaxBpm)) throw new ArgumentOutOfRangeException("bpm");
            var fit = new Fit { Bpm = bpm };
            if (onsets == null || onsets.Count == 0) return fit;
            List<OnsetInfo> used = onsets.Count <= MaxOnsets ? onsets.ToList()
                : onsets.OrderByDescending(o => o.Strength).ThenBy(o => o.AtMs).Take(MaxOnsets).OrderBy(o => o.AtMs).ToList();
            double[] t = used.Select(o => (double)o.AtMs).ToArray(), s = used.Select(o => o.Strength).ToArray();

            double given = 60000.0 / bpm, period = given, phase;
            double beats = (t[t.Length - 1] - t[0]) / given;   // ızgara parça boyunca kaç vuruş sürüyor
            double score = BestPhase(t, s, given, out phase), best = score;
            // Adım: komşu iki aralık parçanın sonunda en çok 10 ms ayrışsın (daha ince aramak bir şey kazandırmaz)
            int steps = beats < 1 ? 0 : (int)Math.Ceiling(MaxCorrection * given * beats / 10.0);
            for (int j = -steps; j <= steps; j++)
            {
                if (j == 0) continue;
                double candidate = given * (1 + MaxCorrection * j / steps), at;
                double v = BestPhase(t, s, candidate, out at);
                if (v > best + 1e-12) { best = v; period = candidate; phase = at; }
            }
            if (period != given && (best < score * MinGain || Math.Abs(period - given) * beats < MinDriftMs))
            {
                period = given;
                BestPhase(t, s, given, out phase);
            }

            double other;
            phase = PickPhase(t, s, period, phase, detected, out other);

            // İnce ayar: ızgaraya yakın onsetlere güçle ağırlıklı doğru uydur (aralık değişmediyse yalnız başlangıç kayar)
            double sw = 0, sk = 0, sd = 0;
            var near = new List<double[]>();   // vuruş no, sapma, güç
            for (int i = 0; i < t.Length; i++)
            {
                double d = BeatTracker.Fold(t[i] - phase, period);
                if (Math.Abs(d) > Near) continue;
                double k = Math.Round((t[i] - phase) / period);
                near.Add(new[] { k, d, s[i] });
                sw += s[i]; sk += s[i] * k; sd += s[i] * d;
            }
            if (sw > 0)
            {
                double mk = sk / sw, md = sd / sw, kk = 0, kd = 0;
                foreach (double[] n in near) { kk += n[2] * (n[0] - mk) * (n[0] - mk); kd += n[2] * (n[0] - mk) * (n[1] - md); }
                double slope = period != given && near.Count >= 8 && kk > 0 ? kd / kk : 0;
                phase += md - slope * mk;
                other += md - slope * mk;
                period += slope;
            }
            if (period != given) fit.Bpm = Math.Round(60000.0 / period, 3);
            period = 60000.0 / fit.Bpm;

            // İlk vuruş = yakınında ses olan ilk ızgara noktası (sessiz girişe vuruş konmasın)
            fit.FirstBeatMs = FirstSounding(onsets, phase, period);
            if (!double.IsNaN(other)) fit.AlternativeMs = FirstSounding(onsets, other, period);
            double total = 0, hit = 0;
            for (int i = 0; i < t.Length; i++)
            {
                total += s[i];
                if (Math.Abs(BeatTracker.Fold(t[i] - fit.FirstBeatMs, period)) <= Near) hit += s[i];
            }
            fit.Share = total > 0 ? hit / total : 0;
            return fit;
        }

        /// <summary>
        /// Izgara vuruşa mı, vuruşların arasına mı oturdu? Aynı aralığın çeyrek ve yarım kaydırılmışları karşılaştırılır. Puan yalnız vuruşa değil 2 ve 4
        /// vuruşluk düzene de bakar: trampet 2 vuruşta bir, ölçü başı 4 vuruşta bir gelir; vuruş aralarında böyle bir düzen zayıftır.
        /// </summary>
        private static double PickPhase(double[] t, double[] s, double period, double phase, IList<long> detected, out double other)
        {
            var at = new double[4];
            var score = new double[4];
            for (int q = 0; q < 4; q++) { at[q] = phase + q * period / 4; score[q] = MeterScore(t, s, period, at[q]); }
            int best = 0;
            for (int q = 1; q < 4; q++) if (score[q] > score[best] + 1e-9) best = q;
            int chosen = best;
            if (detected != null && detected.Count > 0)
                for (int q = 0; q < 4; q++)
                    if (score[q] >= Tie * score[best] && Agreement(detected, period, at[q]) > Agreement(detected, period, at[chosen]) + 0.25) chosen = q;
            int second = -1;
            for (int q = 0; q < 4; q++)
                if (q != chosen && score[q] >= Close * score[best] && (second < 0 || score[q] > score[second])) second = q;
            other = second < 0 ? double.NaN : at[second];
            return at[chosen];
        }

        private static double MeterScore(double[] t, double[] s, double period, double phase)
        {
            double sum = BeatTracker.GridScore(t, s, period, phase, Width);
            foreach (int n in new[] { 2, 4 })
            {
                double max = 0;
                for (int j = 0; j < n; j++) max = Math.Max(max, BeatTracker.GridScore(t, s, n * period, phase + j * period, Width));
                sum += n * max;
            }
            return sum;
        }

        /// <summary>Otomatik vuruşların ne kadarı bu ızgarada (0–1).</summary>
        private static double Agreement(IList<long> beats, double period, double phase)
        {
            int on = 0;
            foreach (long b in beats) if (Math.Abs(BeatTracker.Fold(b - phase, period)) <= Width) on++;
            return on / (double)beats.Count;
        }

        /// <summary>Izgaranın, yakınında onset olan ilk noktası (ms, en az 0).</summary>
        private static long FirstSounding(IList<OnsetInfo> onsets, double phase, double period)
        {
            foreach (OnsetInfo o in onsets)
            {
                double at = phase + Math.Round((o.AtMs - phase) / period) * period;
                if (at >= -0.5 && Math.Abs(o.AtMs - at) <= Width) return Math.Max(0, (long)Math.Round(at));
            }
            return (long)Math.Round(phase - Math.Floor(phase / period) * period);
        }

        /// <summary>Bu aralık için en iyi başlangıç ([0, aralık) içinde) ve puanı.</summary>
        private static double BestPhase(double[] t, double[] s, double period, out double phase)
        {
            phase = 0;
            double best = -1;
            for (double at = 0; at < period; at += 5.0)
            {
                double v = BeatTracker.GridScore(t, s, period, at, Width);
                if (v > best + 1e-12) { best = v; phase = at; }
            }
            return best;
        }

        /// <summary>
        /// Izgaranın vuruşları: firstBeatMs, sonra her 60000/bpm ms'de bir; son onsetten 2 vuruş sonrasına kadar (müzik bitince vuruş da biter).
        /// Vuruş onsete YAPIŞTIRILMAZ: kullanıcı tempoyu söylediyse aralıklar eşit olmalı. İlk vuruş ölçü başıdır; ölçü 4 vuruş sayılır.
        /// Güç: vuruş anındaki onset ve ses düzeyi (otomatik vuruşlardaki ağırlıklarla).
        /// </summary>
        public static List<BeatInfo> Build(double bpm, long firstBeatMs, long durationMs, IList<OnsetInfo> onsets, LevelEnvelope levels)
        {
            if (!(bpm >= MinBpm && bpm <= MaxBpm)) throw new ArgumentOutOfRangeException("bpm");
            double period = 60000.0 / bpm;
            double end = durationMs;
            if (onsets != null && onsets.Count > 0) end = Math.Min(end, onsets[onsets.Count - 1].AtMs + 2 * period);
            var times = new List<long>();
            for (int k = 0; firstBeatMs + k * period <= end; k++) times.Add((long)Math.Round(firstBeatMs + k * period));

            var hit = new double[times.Count];
            var full = new double[times.Count];
            var bass = new double[times.Count];
            int j = 0;
            for (int i = 0; i < times.Count; i++)
            {
                while (onsets != null && j < onsets.Count && onsets[j].AtMs < times[i] - Width) j++;
                for (int q = j; onsets != null && q < onsets.Count && onsets[q].AtMs <= times[i] + Width; q++) hit[i] = Math.Max(hit[i], onsets[q].Strength);
                full[i] = Peak(levels == null ? null : levels.Full, levels, times[i]);
                bass[i] = Peak(levels == null ? null : levels.Bass, levels, times[i]);
            }
            Normalize(hit); Normalize(full); Normalize(bass);
            var beats = new List<BeatInfo>(times.Count);
            for (int i = 0; i < times.Count; i++)
            {
                // Spektral kontrast analizde saklanmıyor; onsetle birlikte yükseldiği için payı onsete eklenir
                double strength = (AudioAnalyzer.WeightOnset + AudioAnalyzer.WeightContrast) * hit[i] + AudioAnalyzer.WeightRms * full[i] + AudioAnalyzer.WeightBass * bass[i];
                beats.Add(new BeatInfo { AtMs = times[i], Strength = Math.Round(Math.Min(1, strength), 3), Downbeat = i % 4 == 0 });
            }
            AudioAnalyzer.MarkAccents(beats);
            return beats;
        }

        /// <summary>Vuruştan sonraki 50 ms'de bandın en yüksek düzeyi (ses vuruşla birlikte yükselir).</summary>
        private static double Peak(byte[] band, LevelEnvelope levels, long atMs)
        {
            double max = 0;
            if (band == null || levels.StepMs <= 0) return max;
            for (long i = atMs / levels.StepMs; i <= (atMs + 50) / levels.StepMs && i < band.Length; i++) max = Math.Max(max, band[i]);
            return max;
        }

        private static void Normalize(double[] v)
        {
            double max = v.Length == 0 ? 0 : v.Max();
            if (max > 0) for (int i = 0; i < v.Length; i++) v[i] /= max;
        }
    }
}
