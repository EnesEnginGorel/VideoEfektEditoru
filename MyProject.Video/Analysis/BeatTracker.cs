using System;
using System.Collections.Generic;
using System.Globalization;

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
        /// <summary>G73: sonuç geçerli ama bilinmesi gereken bir şey var (tempo parça içinde değişiyor).</summary>
        public string Note { get; set; }
        /// <summary>Izgaranın başlangıcı: k'ıncı ızgara noktası = PhaseMs + k·PeriodMs (parçalara bölerken kullanılır).</summary>
        internal double PhaseMs { get; set; }
    }

    /// <summary>
    /// Onset listesinden tempo ve vuruş ızgarası bulur:
    ///  1) Her onset 1 ms çözünürlüklü bir "vuruş sinyaline" küçük bir tepecik (Gauss) olarak konur.
    ///  2) Öz-ilinti (autocorrelation): sinyali kendi kaydırılmışıyla çarparız. Müzik tekrarlıdır: sinyal bir vuruş süresi kadar kayınca
    ///     tepecikler yeniden üst üste biner ve çarpım büyür. En yüksek kaydırma = vuruş aralığı (60–200 BPM arası, 120'ye hafif öncelikli).
    ///  3) Faz + hafif tempo araması: ızgaranın (başlangıç + k·aralık) onsetlere en çok oturduğu başlangıç ve aralık seçilir.
    ///  4) Her ızgara noktası yakındaki onsete yapıştırılır; yapışanlara doğru çizgi uydurulur (tempo ince ayarı).
    ///  G73, G99: (2)'de seçilenden daha sık olduğu halde onun kadar dolu olan ve sesin daha çoğunu açıklayan aday varsa o alınır (senkoplu ritim);
    ///  parçanın başı ile sonu farklı tempodaysa parça bölünür ve her bölüme kendi ızgarası kurulur (tempo değişimi).
    /// </summary>
    public static class BeatTracker
    {
        public const double MinBpm = 60, MaxBpm = 200, PreferredBpm = 120;
        private const double GaussSigmaMs = 8;

        /// <summary>
        /// G73 + G99: "daha dolu ızgara" kuralının sayıları. Ölçüt GÖRELİ: aday, seçilen ızgara kadar doluysa ve onset gücünün belirgin daha çoğunu
        /// açıklıyorsa kazanır. (Eski mutlak "en az %90 dolu" eşiği, arasında davulun sustuğu gerçek müziği eliyordu: orada doğru ızgara da %81–88 dolu.)
        /// 55 parçada ölçüldü: pay 0,02–0,08, oran 1,22–1,45 ve puan 0,57–0,63 aralığında hiçbir sonuç değişmiyor; değerler bu düzlüğün ortasında.
        /// </summary>
        internal sealed class FillRule
        {
            public static readonly FillRule Default = new FillRule();
            /// <summary>Adayın doluluğu seçileninkinden en çok bu kadar düşük olabilir.</summary>
            public double CoverageSlack = 0.05;
            /// <summary>Aday, seçilenin açıkladığı onset gücünün en az bu katını açıklamalı.</summary>
            public double MinShareRatio = 1.25;
            /// <summary>Adayın öz-ilinti puanı, en yüksek puanın en az bu kadarı olmalı.</summary>
            public double MinScoreRatio = 0.60;
            /// <summary>Aday ile seçilenin oranı nota oranına (6/4, 5/4, 7/4…) en çok bu kadar uzak olabilir; başka tempodaki bölüm elenir.</summary>
            public double RatioTolerance = 0.015;
        }

        // G73: tempo değişimi — bölüm en az 8 sn; baş/son 10 sn'lik yoklama; bölmek onset gücünün en az %15'ini daha açıklamalı
        private const long MinSegmentMs = 8000, ProbeMs = 10000;
        private const double MinTempoChange = 0.04, MinSplitGain = 0.15;
        private const int MaxSplitDepth = 3;

        public static TempoResult Estimate(IList<OnsetInfo> onsets, long durationMs)
        {
            return Estimate(onsets, durationMs, FillRule.Default);
        }

        internal static TempoResult Estimate(IList<OnsetInfo> onsets, long durationMs, FillRule rule)
        {
            TempoResult whole = EstimateSingle(onsets, durationMs, rule);
            if (whole.BeatTimesMs.Count == 0) return whole;
            var parts = new List<Segment>();
            SplitByTempo(onsets, new Segment { FromMs = 0, ToMs = durationMs, Fit = whole }, durationMs, 0, rule, parts);
            return parts.Count < 2 ? whole : Merge(parts);
        }

        /// <summary>Verilen onsetlerin TAMAMINA tek tempolu tek ızgara kurar.</summary>
        private static TempoResult EstimateSingle(IList<OnsetInfo> onsets, long durationMs, FillRule rule)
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

            int count = onsets.Count;
            var ot = new double[count];
            var os = new double[count];
            for (int i = 0; i < count; i++) { ot[i] = onsets[i].AtMs; os[i] = onsets[i].Strength; }

            int best = -1;
            double bestScore = double.MinValue;
            int lagLo = (int)(60000.0 / MaxBpm), lagHi = Math.Min(maxLag - 1, (int)(60000.0 / MinBpm));
            for (int lag = lagLo; lag <= lagHi; lag++)
            {
                double score = LagScore(acf, lag);
                if (score > bestScore) { bestScore = score; best = lag; }
            }
            if (best < 0 || acf[best] <= 0)
            {
                result.Warning = "Tempo bulunamadı: vuruş sinyalinde tekrar yok (öz-ilinti sıfır).";
                return result;
            }
            best = PreferFilledGrid(acf, lagLo, lagHi, best, ot, os, rule);
            // Parabolle ms altı ince ayar
            double period0 = best;
            double a0 = acf[best - 1], a1 = acf[best], a2 = acf[best + 1];
            double denom = a0 - 2 * a1 + a2;
            if (denom < -1e-12) period0 = best + 0.5 * (a0 - a2) / denom;
            double acfPeak = Math.Max(0, Math.Min(1, a1));

            // ---- 3) Izgara: başlangıç (faz) + aralık araması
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
            result.PhaseMs = phase0;
            result.Bpm = Math.Round(60000.0 / period, 1);
            result.Confidence = Math.Round(Math.Max(0, Math.Min(1, conf)), 3);
            return result;
        }

        // ------------------------------------------------------------------ G73: aday tempo seçimi

        /// <summary>Öz-ilinti puanı + 120 BPM civarına hafif öncelik (yarım/çift tempo karışmasın).</summary>
        private static double LagScore(double[] acf, int lag)
        {
            double octaves = Math.Log(60000.0 / lag / PreferredBpm, 2.0) / 0.6;
            return acf[lag] * (1.0 + 0.12 * Math.Exp(-0.5 * octaves * octaves));
        }

        /// <summary>
        /// Senkoplu ritimde (vuruş arasına giren yüksek bas) öz-ilinti "noktalı" aralığı (1,5 vuruş) seçebilir: o kalıp gerçekten tekrar eder ama
        /// ızgarası vuruşların yarısını kaçırır. Gerçek tempo daha sık nokta koyduğu HALDE noktaları en az o kadar doludur ve müziğin gücünün çok daha
        /// fazlası ızgaraya oturur. Öteki tepe adaylarından aynı nota ızgarasında olup (<see cref="IsSyncopation"/>) bu iki koşulu sağlayan en yüksek puanlısı alınır.
        /// </summary>
        private static int PreferFilledGrid(double[] acf, int lagLo, int lagHi, int best, double[] t, double[] s, FillRule rule)
        {
            double coverage, share;
            MeasureGrid(t, s, best, out coverage, out share);
            double minScore = rule.MinScoreRatio * LagScore(acf, best), chosenScore = double.MinValue;
            int chosen = best;
            for (int lag = lagLo; lag <= lagHi; lag++)
            {
                if (acf[lag] <= 0 || acf[lag] < acf[lag - 1] || acf[lag] <= acf[lag + 1]) continue;   // yalnız öz-ilinti tepeleri
                double score = LagScore(acf, lag);
                if (score < minScore || score <= chosenScore || !IsSyncopation(lag, best, rule.RatioTolerance)) continue;
                double c, sh;
                MeasureGrid(t, s, lag, out c, out sh);
                if (c >= coverage - rule.CoverageSlack && sh >= share * rule.MinShareRatio) { chosen = lag; chosenScore = score; }
            }
            return chosen;
        }

        /// <summary>
        /// Seçilen aralık, adayın temposunda onaltılık notaların tam sayısı mı (3, 5, 6, 7… onaltılık; 4'ün katları vuruşun kendisi ya da yarım/çift
        /// tempodur)? Senkop kalıbı aynı nota ızgarasında durur: noktalı sekizlik çifti = 6 onaltılık = 1,5 vuruş. Tutmuyorsa aday bu ritmin
        /// vuruşu değil, parçanın BAŞKA tempodaki bölümüdür; onu tempo değişimi araması bulur.
        /// </summary>
        private static bool IsSyncopation(int candidate, int chosen, double tolerance)
        {
            foreach (int beat in new[] { 4, 8 })   // aday bir vuruş ya da (yarı tempoda) iki vuruş
            {
                double steps = beat * (double)chosen / candidate;
                double whole = Math.Round(steps);
                if (whole >= 3 && whole <= 9 && whole != 4 && whole != 8 && Math.Abs(steps / whole - 1) <= tolerance) return true;
            }
            return false;
        }

        /// <summary>
        /// En iyi fazdaki ızgara için: doluluk = ilk ile son onset arasındaki ızgara noktalarının kaçında onset var; pay = onset gücünün
        /// ne kadarı ızgaraya (±25 ms) oturuyor.
        /// </summary>
        private static void MeasureGrid(double[] t, double[] s, double period, out double coverage, out double share)
        {
            double bestPhase = 0, bestScore = -1;
            for (double phase = 0; phase < period; phase += 4.0)
            {
                double score = GridScore(t, s, period, phase, 30.0);
                if (score > bestScore + 1e-12) { bestScore = score; bestPhase = phase; }
            }
            double tol = Math.Min(60.0, 0.15 * period);
            double first = t[0], last = t[t.Length - 1];
            int total = 0, hit = 0, j = 0;
            for (double g = bestPhase + Math.Ceiling((first - tol - bestPhase) / period) * period; g <= last + tol; g += period)
            {
                total++;
                while (j < t.Length && t[j] < g - tol) j++;
                if (j < t.Length && t[j] <= g + tol) hit++;
            }
            coverage = total == 0 ? 0 : hit / (double)total;
            double sum = 0, near = 0;
            for (int i = 0; i < t.Length; i++)
            {
                sum += s[i];
                if (Math.Abs(Fold(t[i] - bestPhase, period)) <= 25.0) near += s[i];
            }
            share = sum > 0 ? near / sum : 0;
        }

        /// <summary>İki aralık yarım/çift tempo ilişkisinde mi (±%4)?</summary>
        private static bool IsOctave(double ratio)
        {
            return Math.Abs(ratio / 2.0 - 1) <= MinTempoChange || Math.Abs(ratio * 2.0 - 1) <= MinTempoChange;
        }

        // ------------------------------------------------------------------ G73: tempo değişimi (parça parça ızgara)

        private sealed class Segment
        {
            public long FromMs, ToMs;
            public TempoResult Fit;   // zamanlar parçanın başından (mutlak) ölçülür
        }

        /// <summary>
        /// Bölümün ilk 10 sn'si ile son 10 sn'si farklı tempo veriyorsa sınırı ara: her onset için "ilk ızgaraya mı, son ızgaraya mı oturuyor"
        /// bakılır ve solu ilk, sağı son ızgarayla en çok onset gücü açıklayan an seçilir. İki yan kendi ızgarasıyla tek ızgaradan belirgin
        /// daha çok şey açıklıyorsa bölünür (sonra her yan aynı yolla yeniden bakılır). Başı ve sonu aynı tempoda olan A-B-A parçası bölünmez.
        /// </summary>
        private static void SplitByTempo(IList<OnsetInfo> onsets, Segment whole, long durationMs, int depth, FillRule rule, List<Segment> output)
        {
            Segment left, right;
            if (depth < MaxSplitDepth && TrySplit(onsets, whole, durationMs, rule, out left, out right))
            {
                SplitByTempo(onsets, left, durationMs, depth + 1, rule, output);
                SplitByTempo(onsets, right, durationMs, depth + 1, rule, output);
            }
            else output.Add(whole);
        }

        private static bool TrySplit(IList<OnsetInfo> onsets, Segment whole, long durationMs, FillRule rule, out Segment left, out Segment right)
        {
            left = right = null;
            long from = whole.FromMs, to = whole.ToMs;
            if (to - from < 2 * MinSegmentMs) return false;
            TempoResult head = FitRange(onsets, from, Math.Min(to, from + ProbeMs), durationMs, rule).Fit;
            TempoResult tail = FitRange(onsets, Math.Max(from, to - ProbeMs), to, durationMs, rule).Fit;
            if (!IsTempoChange(head, tail)) return false;

            var inside = new List<OnsetInfo>();
            foreach (OnsetInfo o in onsets) if (o.AtMs >= from && o.AtMs < to) inside.Add(o);
            double total = 0, tailRest = 0;
            foreach (OnsetInfo o in inside) { total += o.Strength; tailRest += Explained(o, tail); }
            double headSum = 0, bestSum = -1;
            long cut = -1;
            foreach (OnsetInfo o in inside)
            {
                if (o.AtMs - from >= MinSegmentMs && to - o.AtMs >= MinSegmentMs && headSum + tailRest > bestSum + 1e-12)
                {
                    bestSum = headSum + tailRest;
                    cut = o.AtMs;
                }
                headSum += Explained(o, head);
                tailRest -= Explained(o, tail);
            }
            if (cut < 0 || total <= 0) return false;

            Segment a = FitRange(onsets, from, cut, durationMs, rule), b = FitRange(onsets, cut, to, durationMs, rule);
            if (!IsTempoChange(a.Fit, b.Fit)) return false;
            if (a.Fit.Confidence < AudioAnalyzer.LowConfidence || b.Fit.Confidence < AudioAnalyzer.LowConfidence) return false;
            double split = 0, single = 0;
            foreach (OnsetInfo o in inside)
            {
                split += Explained(o, o.AtMs < cut ? a.Fit : b.Fit);
                single += Explained(o, whole.Fit);
            }
            if ((split - single) / total < MinSplitGain) return false;
            left = a;
            right = b;
            return true;
        }

        /// <summary>İki ızgara da bulundu mu ve tempoları gerçekten farklı mı (%4'ten çok, yarım/çift tempo değil)?</summary>
        private static bool IsTempoChange(TempoResult a, TempoResult b)
        {
            if (a.BeatTimesMs.Count == 0 || b.BeatTimesMs.Count == 0) return false;
            double ratio = b.PeriodMs / a.PeriodMs;
            return Math.Abs(ratio - 1) > MinTempoChange && !IsOctave(ratio);
        }

        /// <summary>Onset ızgaraya (±25 ms) oturuyorsa gücü, yoksa 0.</summary>
        private static double Explained(OnsetInfo o, TempoResult grid)
        {
            return Math.Abs(Fold(o.AtMs - grid.PhaseMs, grid.PeriodMs)) <= 25.0 ? o.Strength : 0;
        }

        /// <summary>
        /// [fromMs, toMs) aralığındaki onsetlere ızgara kur. Hesap, aralığın 100 ms öncesi sıfır kabul edilerek yapılır (ilk vuruş sınırda
        /// kaybolmasın), sonuç yeniden parça zamanına kaydırılır. Parçanın içindeki bir sınırı aşan (30 ms'den yakın) vuruşlar atılır.
        /// </summary>
        private static Segment FitRange(IList<OnsetInfo> onsets, long fromMs, long toMs, long durationMs, FillRule rule)
        {
            long origin = Math.Max(0, fromMs - 100);
            var shifted = new List<OnsetInfo>();
            foreach (OnsetInfo o in onsets)
                if (o.AtMs >= fromMs && (o.AtMs < toMs || toMs >= durationMs)) shifted.Add(new OnsetInfo { AtMs = o.AtMs - origin, Strength = o.Strength });
            TempoResult local = EstimateSingle(shifted, toMs - origin, rule);
            var fit = new TempoResult
            {
                Bpm = local.Bpm, PeriodMs = local.PeriodMs, Confidence = local.Confidence, Warning = local.Warning, PhaseMs = local.PhaseMs + origin
            };
            foreach (long beat in local.BeatTimesMs)
            {
                long at = beat + origin;
                if (fromMs > 0 && at < fromMs - 30) continue;
                if (toMs < durationMs && at >= toMs - 30) continue;
                fit.BeatTimesMs.Add(at);
            }
            return new Segment { FromMs = fromMs, ToMs = toMs, Fit = fit };
        }

        /// <summary>Bölümleri tek sonuca birleştirir: vuruşlar art arda; bpm = en uzun bölümünki; güven = süreyle ağırlıklı ortalama.</summary>
        private static TempoResult Merge(List<Segment> parts)
        {
            Segment longest = parts[0];
            double weighted = 0, time = 0;
            foreach (Segment p in parts)
            {
                if (p.ToMs - p.FromMs > longest.ToMs - longest.FromMs) longest = p;
                weighted += p.Fit.Confidence * (p.ToMs - p.FromMs);
                time += p.ToMs - p.FromMs;
            }
            var result = new TempoResult
            {
                Bpm = longest.Fit.Bpm, PeriodMs = longest.Fit.PeriodMs, PhaseMs = longest.Fit.PhaseMs, Confidence = Math.Round(weighted / time, 3)
            };
            var descriptions = new List<string>();
            foreach (Segment p in parts)
            {
                foreach (long at in p.Fit.BeatTimesMs)
                {
                    // sınırda iki ızgaranın aynı vuruşu iki kez yazmasın: öncekine yarım vuruştan yakın olan atlanır
                    int n = result.BeatTimesMs.Count;
                    if (n > 0 && at - result.BeatTimesMs[n - 1] < 0.5 * p.Fit.PeriodMs) continue;
                    result.BeatTimesMs.Add(at);
                }
                descriptions.Add(Seconds(p.FromMs) + "–" + Seconds(p.ToMs) + " sn: " + p.Fit.Bpm.ToString("0.0", CultureInfo.InvariantCulture) + " BPM");
            }
            result.Note = "Tempo parça içinde değişiyor (" + string.Join("; ", descriptions) + "). 'bpm' alanı en uzun bölümün temposudur; vuruş listesi her bölüm için ayrı hesaplandı.";
            return result;
        }

        private static string Seconds(long ms) { return (ms / 1000.0).ToString("0.0", CultureInfo.InvariantCulture); }

        /// <summary>Izgaranın onsetlere oturma puanı: her onsetin gücü × (ızgara noktasına yakınlığı; üçgen çekirdek).</summary>
        internal static double GridScore(double[] t, double[] s, double period, double phase, double width)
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
        internal static double Fold(double x, double period)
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
