using System;
using System.Collections.Generic;

namespace MyProject.Video.Analysis
{
    /// <summary>
    /// G77: müziğin yapısı — intro / build (yükseliş) / drop / break (kırılma) / outro / verse bölümleri ve drop anları.
    /// SAF C#, belirlenimli (ffmpeg, rastgelelik yok): girdi yalnız mevcut analizdir (10 ms'lik düzey zarfları + vuruşlar + onset'ler); ses yeniden çözülmez.
    ///
    /// Fikir (grafikte ne arıyoruz): müziği ÖLÇÜ (4 vuruş) ölçü kesip her ölçüye bir "özet" çıkarırız — ortalama toplam düzey (E), bas düzeyi (B),
    /// tiz düzey (H), orta bant (M) ve onset yoğunluğu (D). Bu beş sayıyı ölçü ölçü çizersek bölümler basamak gibi görünür:
    ///   intro   : düşük çizgi, düz            build : yükselen eğim (riser, davul rulosu)
    ///   drop    : eğri bir ölçü içinde ani ve yüksek basamak, bas da sıçrar          break : drop'tan sonra düşen çizgi
    /// Yöntem üç adım: (1) drop = bir ölçü başında önceki iki ölçünün ortalamasına göre toplam düzey + bas sıçraması; (2) build = drop'tan geriye
    /// doğru "her ölçü bir öncekinden yüksek" olduğu sürece yürüyüp yükselişin başını bulmak; (3) geri kalan sınırlar yenilik (novelty) eğrisinden:
    /// bir ölçü başının solundaki iki ölçü ile sağındaki iki ölçünün özetleri ne kadar farklıysa o kadar "yeni bölüm başlıyor" demektir; tepe noktaları sınır olur.
    /// Bütün sınırlar ölçü başına oturur (müzik ölçü ölçü değişir). Sonra her bölüm enerjisine ve komşularına göre adlandırılır.
    /// </summary>
    public static class MusicStructureAnalyzer
    {
        // ----- Ayarlar (sandbox'ta senaryolarla ayarlandı; docs\ANALIZ.md'de açıklı)
        private const int NoveltyWindowBars = 2;          // yenilik eğrisinde sol/sağ pencere (ölçü)
        private const double MinNovelty = 0.28;           // bundan zayıf yenilik sınır sayılmaz (düz parçada sahte bölüm çıkmasın)
        private const double RelativeNovelty = 0.40;      // ... ve parçanın en güçlü yeniliğinin bu oranından da zayıf olmasın
        private const double MinDropJump = 0.15;          // drop: toplam düzey sıçraması en az bu kadar
        private const double MinDropLevel = 0.35;         // drop'tan sonraki düzey en az bu kadar (sessizden hafife çıkış drop değildir)
        private const double MinDropStrength = 0.30;      // bundan zayıf drop listeye girmez
        private const double RiseStep = 0.005;            // build: ölçüden ölçüye en az bu kadar yükselmeli
        private const int MinBars = 2;                    // bundan kısa bölüm olmaz (build hariç değil: o da en az 2 ölçü)

        /// <summary>Çok kısa sesde ya da zarf yoksa boş yapı döner.</summary>
        public static MusicStructure Analyze(LevelEnvelope levels, IList<BeatInfo> beats, IList<OnsetInfo> onsets, double bpm, long durationMs)
        {
            var result = new MusicStructure();
            if (levels == null || levels.Count < 100 || durationMs < 4000) return result;

            double beatMs = BeatPeriod(beats, bpm);
            int phase = BarPhase(levels, beats, onsets, beatMs);
            List<long> starts = BarStarts(beats, beatMs, durationMs, phase);
            int n = starts.Count - 1;                      // ölçü sayısı (starts son eleman = süre)
            if (n < 1) return result;

            // --- Ölçü başına özet
            var e = new double[n]; var b = new double[n]; var h = new double[n]; var m = new double[n]; var d = new double[n];
            double maxD = 0;
            for (int i = 0; i < n; i++)
            {
                e[i] = Mean(levels.Full, levels.StepMs, starts[i], starts[i + 1]);
                b[i] = Mean(levels.Bass, levels.StepMs, starts[i], starts[i + 1]);
                m[i] = Mean(levels.Mid, levels.StepMs, starts[i], starts[i + 1]);
                h[i] = Mean(levels.High, levels.StepMs, starts[i], starts[i + 1]);
                d[i] = OnsetDensity(onsets, starts[i], starts[i + 1]);
                if (d[i] > maxD) maxD = d[i];
            }
            if (maxD > 0) for (int i = 0; i < n; i++) d[i] /= maxD;

            // --- (1) Drop'lar
            var dropBar = new List<int>();
            var dropStrength = new Dictionary<int, double>();
            FindDrops(e, b, dropBar, dropStrength);

            // --- (2) Build'ler: her drop'tan geriye
            var boundary = new SortedDictionary<int, bool>();   // ölçü numarası → build mi başlıyor
            var buildEnd = new Dictionary<int, int>();          // build başlangıç ölçüsü → bitiş (drop) ölçüsü
            var protectedRange = new List<int[]>();   // yükselişin içi: burada yenilik tepesi sınır olmaz
            foreach (int db in dropBar)
            {
                boundary[db] = false;
                int s = db;
                // Yükseliş = toplam düzey + tiz (riser tizde yükselir) her ölçüde bir öncekinden en az RiseStep fazla
                while (s - 1 >= 0 && (e[s - 1] + h[s - 1]) - (s - 2 >= 0 ? e[s - 2] + h[s - 2] : e[s - 1] + h[s - 1] - 1) >= RiseStep && !dropBar.Contains(s - 1)) s--;
                // s: yükselişin ilk ölçüsü (ondan önceki ölçü yükselmiyor)
                if (db - s >= MinBars && (e[db - 1] + h[db - 1]) - (e[s] + h[s]) >= 0.10)
                {
                    boundary[s] = true;
                    buildEnd[s] = db;
                    protectedRange.Add(new[] { s, db });
                }
            }

            // --- (3) Yenilik eğrisi: kalan sınırlar
            double[] nov = Novelty(e, b, h, m, d);
            double maxNov = 0;
            for (int i = 2; i <= n - 2; i++) if (nov[i] > maxNov) maxNov = nov[i];
            double thr = Math.Max(MinNovelty, RelativeNovelty * maxNov);
            for (int i = 2; i <= n - 2; i++)   // kenara 2 ölçüden yakın sınır olmaz (pencere yarım kalır, kenar etkisi sahte tepe verir)
            {
                if (nov[i] < thr) continue;
                if (i - 1 >= 2 && nov[i - 1] > nov[i]) continue;      // yerel tepe (eşitlikte soldaki kazanır)
                if (i + 1 < n && nov[i + 1] >= nov[i]) continue;
                bool inside = false;
                foreach (int[] r in protectedRange) if (i > r[0] && i < r[1]) inside = true;   // yükselişin ortasında bölüm olmaz
                if (inside) continue;
                bool near = false;
                foreach (int k in boundary.Keys) if (Math.Abs(k - i) < MinBars) near = true;
                if (near) continue;
                boundary[i] = false;
            }

            // --- Bölümleri kur: sınırlar boşluksuz bölümler verir
            var cut = new List<int> { 0 };
            foreach (int k in boundary.Keys) if (k > 0 && k < n) cut.Add(k);
            cut.Add(n);
            // 2 ölçüden kısa bölümü bir öncekine kat (drop/build başlangıcı korunur: onlar zaten yukarıda süzüldü)
            for (int i = 1; i < cut.Count - 1;)
            {
                bool keep = boundary.ContainsKey(cut[i]) && (boundary[cut[i]] || dropBar.Contains(cut[i]));
                if (cut[i + 1] - cut[i] < MinBars && !keep) cut.RemoveAt(i); else i++;
            }

            var sections = new List<MusicSection>();
            var secBars = new List<int[]>();
            for (int i = 0; i + 1 < cut.Count; i++)
            {
                var sec = new MusicSection { StartMs = starts[cut[i]], EndMs = starts[cut[i + 1]] };
                double sum = 0;
                for (int k = cut[i]; k < cut[i + 1]; k++) sum += e[k];
                sec.Energy = Math.Round(sum / Math.Max(1, cut[i + 1] - cut[i]), 3);
                sections.Add(sec);
                secBars.Add(new[] { cut[i], cut[i + 1] });
            }
            sections[0].StartMs = 0;
            sections[sections.Count - 1].EndMs = durationMs;

            // --- Adlandır
            double emax = 0;
            foreach (MusicSection s in sections) if (s.Energy > emax) emax = s.Energy;
            for (int i = 0; i < sections.Count; i++)
            {
                MusicSection s = sections[i];
                int startBar = secBars[i][0];
                bool isDrop = dropBar.Contains(startBar);
                bool isBuild = buildEnd.ContainsKey(startBar);
                string prev = i > 0 ? sections[i - 1].Kind : null;
                double prevE = i > 0 ? sections[i - 1].Energy : 0;
                if (isDrop) s.Kind = "drop";
                else if (isBuild) s.Kind = "build";
                else if (i == 0) s.Kind = s.Energy < 0.5 * emax && sections.Count > 1 ? "intro" : "verse";
                else if (i == sections.Count - 1 && s.Energy < 0.6 * prevE && prev != "build") s.Kind = "outro";
                else if ((prev == "drop" || prev == "verse") && s.Energy < 0.55 * prevE) s.Kind = "break";
                else s.Kind = "verse";
            }

            result.Sections.AddRange(sections);
            foreach (int db in dropBar)
                result.Drops.Add(new MusicDrop { AtMs = RefineDrop(levels, beats, starts[db], beatMs), Strength = Math.Round(dropStrength[db], 3) });
            // Drop bölümünün başlangıcı, inceltilmiş drop anıyla aynı olsun (komşu bölümün sonu da)
            for (int i = 0; i < sections.Count; i++)
            {
                int idx = dropBar.IndexOf(secBars[i][0]);
                if (idx < 0 || i == 0 || sections[i].Kind != "drop") continue;
                long at = result.Drops[idx].AtMs;
                if (at > sections[i - 1].StartMs && at < sections[i].EndMs) { sections[i].StartMs = at; sections[i - 1].EndMs = at; }
            }
            return result;
        }

        /// <summary>Çözümleyici sonucundan yapı çıkarır.</summary>
        public static MusicStructure Analyze(AudioAnalysisResult r)
        {
            return Analyze(r.Levels, r.Beats, r.Onsets, r.Bpm, r.DurationMs);
        }

        // ------------------------------------------------------------------ Ölçü ızgarası

        /// <summary>Vuruş aralığı (ms): vuruşların ortanca aralığı; vuruş yoksa BPM'den; o da yoksa 500 ms. 250–1000 ms (60–240 BPM) dışı 500'e düşer.</summary>
        private static double BeatPeriod(IList<BeatInfo> beats, double bpm)
        {
            double p = 0;
            if (beats != null && beats.Count >= 4)
            {
                var gaps = new List<double>();
                for (int i = 1; i < beats.Count; i++) gaps.Add(beats[i].AtMs - beats[i - 1].AtMs);
                gaps.Sort();
                p = gaps[gaps.Count / 2];
            }
            else if (bpm > 0) p = 60000.0 / bpm;
            if (p < 250 || p > 1000) p = 500;
            return p;
        }

        /// <summary>Ölçü başlangıçları (ms), sonuna süre eklenir. Çözümleyicinin ölçü başı (Downbeat) işaretleri esas; yoksa her 4. vuruş. Baş ve son tam ölçüyle doldurulur.</summary>
        private static List<long> BarStarts(IList<BeatInfo> beats, double beatMs, long durationMs, int phase)
        {
            double bar = 4 * beatMs;
            var anchors = new List<long>();
            if (beats != null && beats.Count > 0)
            {
                for (int i = phase; i < beats.Count; i += 4) anchors.Add(beats[i].AtMs);
            }
            var list = new List<long>();
            if (anchors.Count == 0)
            {
                for (double t = 0; t < durationMs; t += bar) list.Add((long)Math.Round(t));
            }
            else
            {
                // Baş: ilk ölçü başından geriye tam ölçülerle 0'a
                var head = new List<long>();
                for (double t = anchors[0] - bar; t > bar * 0.5; t -= bar) head.Add((long)Math.Round(t));
                head.Reverse();
                list.Add(0);
                foreach (long t in head) list.Add(t);
                for (int i = 0; i < anchors.Count; i++)
                {
                    if (anchors[i] <= list[list.Count - 1] + bar * 0.5 && list.Count > 1) continue;
                    // iki ölçü başı arası çok uzunsa (vuruşsuz boşluk) tam ölçülerle doldur
                    if (list.Count > 0 && anchors[i] - list[list.Count - 1] > bar * 1.6 && i > 0)
                        for (double t = list[list.Count - 1] + bar; t < anchors[i] - bar * 0.5; t += bar) list.Add((long)Math.Round(t));
                    if (anchors[i] > list[list.Count - 1]) list.Add(anchors[i]);
                }
                for (double t = list[list.Count - 1] + bar; t < durationMs - bar * 0.5; t += bar) list.Add((long)Math.Round(t));
                // ilk bölük ölçü (0 ile ilk tam başlangıç arası yarım ölçüden kısa) bir sonrakine katılır
                if (list.Count > 2 && list[1] - list[0] < bar * 0.5) list.RemoveAt(1);
            }
            // son bölük ölçü öncekine katılır
            while (list.Count > 1 && durationMs - list[list.Count - 1] < bar * 0.5) list.RemoveAt(list.Count - 1);
            list.Add(durationMs);
            return list;
        }

        /// <summary>
        /// Ölçü başının hangi vuruşta olduğu (0–3). Çözümleyicinin "downbeat" tahmini yalnız vuruş gücüne bakar ve düz davulda şaşabilir; burada
        /// müziğin KENDİ değişimine bakılır: vuruş başına özet çizilir, her vuruşun solundaki 4 ile sağındaki 4 vuruşun farkı (yenilik) hesaplanır;
        /// bölüm değişimleri ölçü başında olur, o hâlde yeniliği en çok toplayan faz ölçü başıdır. Değişim yoksa (düz parça) çözümleyicinin tahmini kalır.
        /// </summary>
        private static int BarPhase(LevelEnvelope lv, IList<BeatInfo> beats, IList<OnsetInfo> onsets, double beatMs)
        {
            int analyzerPhase = 0;
            if (beats == null || beats.Count < 16) return analyzerPhase;
            for (int i = 0; i < beats.Count; i++) if (beats[i].Downbeat) { analyzerPhase = i % 4; break; }
            int n = beats.Count;
            var e = new double[n]; var b = new double[n]; var h = new double[n]; var m = new double[n]; var d = new double[n];
            for (int i = 0; i < n; i++)
            {
                long a = beats[i].AtMs, z = i + 1 < n ? beats[i + 1].AtMs : a + (long)beatMs;
                e[i] = Mean(lv.Full, lv.StepMs, a, z); b[i] = Mean(lv.Bass, lv.StepMs, a, z);
                h[i] = Mean(lv.High, lv.StepMs, a, z); m[i] = Mean(lv.Mid, lv.StepMs, a, z);
                d[i] = 0;   // vuruş başına onset yoğunluğu gürültülü; faz için kullanılmaz
            }
            var score = new double[4];
            for (int i = 4; i <= n - 4; i++)
            {
                double nv = Math.Abs(Avg(e, i, i + 4) - Avg(e, i - 4, i)) + 0.6 * Math.Abs(Avg(b, i, i + 4) - Avg(b, i - 4, i))
                    + 0.2 * Math.Abs(Avg(h, i, i + 4) - Avg(h, i - 4, i)) + 0.2 * Math.Abs(Avg(m, i, i + 4) - Avg(m, i - 4, i));
                if (nv >= MinNovelty) score[i % 4] += nv * nv;   // yalnız belirgin değişimler oy verir (gürültü faz seçmez); karesi: büyük değişim baskın
            }
            int best = analyzerPhase;
            for (int p = 0; p < 4; p++) if (score[p] > score[best] * 1.02) best = p;
            return best;
        }

        // ------------------------------------------------------------------ Ölçü özetleri

        private static double Mean(byte[] band, int stepMs, long fromMs, long toMs)
        {
            int a = (int)Math.Max(0, fromMs / stepMs), z = (int)Math.Min(band.Length, toMs / stepMs);
            if (z <= a) return 0;
            long sum = 0;
            for (int i = a; i < z; i++) sum += band[i];
            return sum / (255.0 * (z - a));
        }

        /// <summary>Saniye başına onset gücü toplamı.</summary>
        private static double OnsetDensity(IList<OnsetInfo> onsets, long fromMs, long toMs)
        {
            if (onsets == null || toMs <= fromMs) return 0;
            double sum = 0;
            foreach (OnsetInfo o in onsets) if (o.AtMs >= fromMs && o.AtMs < toMs) sum += o.Strength;
            return sum * 1000.0 / (toMs - fromMs);
        }

        // ------------------------------------------------------------------ Drop

        /// <summary>
        /// Drop adayı = ölçü başı i'de: sonraki iki ölçünün ortalama düzeyi öncekilerden belirgin yüksek (toplam + bas), sıçrama tam bu ölçü başında
        /// (bir önceki ölçüden farkı, sıçramanın en az yarısı), ve sıçramadan sonra düzey yeterince yüksek. Güç = toplam ve bas sıçramasının karışımı.
        /// En az 2 ölçü arayla yerel tepeler alınır.
        /// </summary>
        private static void FindDrops(double[] e, double[] b, List<int> dropBar, Dictionary<int, double> strength)
        {
            int n = e.Length;
            var score = new double[n];
            for (int i = 2; i < n; i++)
            {
                double pre = Avg(e, Math.Max(0, i - 2), i), post = Avg(e, i, Math.Min(n, i + 2));
                double preB = Avg(b, Math.Max(0, i - 2), i), postB = Avg(b, i, Math.Min(n, i + 2));
                double jump = post - pre, jumpB = postB - preB;
                if (jump < MinDropJump || post < MinDropLevel) continue;
                // Puan: toplam düzey (%40) + bas (%60) sıçraması. Bas ağırlıklı: yükselişteki davul rulosu/riser toplam düzeyi basamak basamak
                // artırır ama bası artırmaz; drop'ta ise bas bir anda gelir ("drop = bas düşer" kulağın duyduğu şey).
                double raw = 0.4 * jump + 0.6 * Math.Max(0, jumpB);
                double step = 0.4 * (e[i] - e[i - 1]) + 0.6 * Math.Max(0, b[i] - b[i - 1]);   // sıçrama tam bu ölçü başında mı
                if (step < 0.5 * raw) continue;
                score[i] = Math.Min(1.0, raw / 0.5);
            }
            for (int i = 2; i < n; i++)
            {
                if (score[i] < MinDropStrength) continue;
                if (i - 1 >= 2 && score[i - 1] > score[i]) continue;
                if (i + 1 < n && score[i + 1] >= score[i]) continue;
                dropBar.Add(i);
                strength[i] = score[i];
            }
        }

        private static double Avg(double[] v, int from, int to)
        {
            if (to <= from) return 0;
            double s = 0;
            for (int i = from; i < to; i++) s += v[i];
            return s / (to - from);
        }

        /// <summary>
        /// Drop anını ölçü başından inceltir: ölçü başının ±yarım ölçü çevresinde toplam düzeyin "önce–sonra ortası"nı geçtiği ilk an,
        /// ona en yakın vuruşa oturtulur (vuruş yoksa geçiş anının kendisi).
        /// </summary>
        private static long RefineDrop(LevelEnvelope lv, IList<BeatInfo> beats, long barStartMs, double beatMs)
        {
            int step = lv.StepMs;
            int c = (int)(barStartMs / step), r = (int)(beatMs * 2 / step);
            int a = Math.Max(1, c - r), z = Math.Min(lv.Count - 1, c + r);
            if (z - a < 4) return barStartMs;
            // Bas bandı belirgin sıçrıyorsa ona bak (yükselişteki davul rulosu toplam düzeyi çoktan yükseltmiştir, bas ise drop'ta gelir); yoksa toplam düzey
            double lo = 255, hi = 0, loF = 255, hiF = 0;
            for (int i = a; i <= z; i++)
            {
                lo = Math.Min(lo, lv.Bass[i]); hi = Math.Max(hi, lv.Bass[i]);
                loF = Math.Min(loF, lv.Full[i]); hiF = Math.Max(hiF, lv.Full[i]);
            }
            byte[] band = lv.Bass;
            if (hi - lo < 60) { band = lv.Full; lo = loF; hi = hiF; }
            double mid = lo + 0.5 * (hi - lo);
            long at = barStartMs;
            for (int i = a; i <= z; i++)
            {
                if (band[i] >= mid) { at = (long)i * step; break; }
            }
            if (beats == null || beats.Count == 0) return at;
            long best = at; long bestD = long.MaxValue;
            foreach (BeatInfo be in beats)
            {
                long dd = Math.Abs(be.AtMs - at);
                if (dd < bestD) { bestD = dd; best = be.AtMs; }
            }
            return bestD <= beatMs ? best : at;
        }

        // ------------------------------------------------------------------ Yenilik

        private static double[] Novelty(double[] e, double[] b, double[] h, double[] m, double[] d)
        {
            int n = e.Length;
            var nov = new double[n];
            for (int i = 1; i < n; i++)
            {
                int l0 = Math.Max(0, i - NoveltyWindowBars), r1 = Math.Min(n, i + NoveltyWindowBars);
                nov[i] = Math.Abs(Avg(e, i, r1) - Avg(e, l0, i))
                    + 0.6 * Math.Abs(Avg(b, i, r1) - Avg(b, l0, i))
                    + 0.2 * Math.Abs(Avg(h, i, r1) - Avg(h, l0, i))
                    + 0.2 * Math.Abs(Avg(m, i, r1) - Avg(m, l0, i))
                    + 0.15 * Math.Abs(Avg(d, i, r1) - Avg(d, l0, i));
            }
            return nov;
        }
    }
}
