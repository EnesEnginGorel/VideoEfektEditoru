using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Effects;

namespace MyProject.Engine
{
    /// <summary>Bir sayının zaman çizgisindeki bir noktası: "tMs anında değer v; buradan sonraki parça 'ease' eğrisiyle ilerler".</summary>
    public sealed class Keyframe
    {
        /// <summary>Öğenin KENDİ başlangıcına göre ms (kamera için proje başından).</summary>
        public long TMs { get; set; }
        public double V { get; set; }
        /// <summary>Bu anahtardan SONRAKİ parçanın eğrisi: Easing adı (linear, smooth, exp, step, bounce, inQuad … outElastic …) ya da cubic-bezier(x1, y1, x2, y2).</summary>
        public string Ease { get; set; } = Animatable.DefaultEase;

        public Keyframe Clone()
        {
            return new Keyframe { TMs = TMs, V = V, Ease = Ease };
        }
    }

    /// <summary>
    /// Keyframe taşıyabilen öğe (efekt, klip, yazı, kamera). Taban değer öğenin kendi özelliğinde durur (tip değişmez);
    /// anahtarlar ayrı sözlükte: yol ("intensity", "params.amplitude", "transform.x") → sıralı anahtar listesi.
    /// </summary>
    public interface IAnimatable
    {
        Dictionary<string, List<Keyframe>> Animations { get; }
        /// <summary>G60: bu öğenin sayılarına eklenen zamanla değişen sinyaller (boşsa JSON'a yazılmaz; hedef başına en fazla bir tane).</summary>
        List<ModulatorSpec> Modulators { get; }
    }

    /// <summary>
    /// Keyframe değerlendirici ve hız integrali. SAF ve belirlenimli: aynı girdi → aynı sayı (System.Random yok, saat yok).
    /// </summary>
    public static class Animatable
    {
        public const string DefaultEase = "linear";
        /// <summary>Eski beş ad (geri uyum). Geçerli eğri kümesi daha geniştir: Easing.IsValid / Easing.Names.</summary>
        public static readonly string[] Eases = { "linear", "smooth", "exp", "step", "bounce" };

        // Eğriler TEK kütüphanededir (MyProject.Effects\Easing): zarfın yükseliş/sönümü ve keyframe parçaları aynı fonksiyonları kullanır.
        // Eski beş ad (linear, smooth, exp, step, bounce) aynı sonucu verir; yanına 30 Penner eğrisi ve cubic-bezier(...) gelir.

        /// <summary>Hız (speed) yolunda hız integrali "hız ≥ 0,1" varsayar; aşmalı eğri (back/elastic) bunu bozmasın diye şeritlerde bu alt sınır uygulanır.</summary>
        public const double MinSpeed = 0.1;

        /// <summary>
        /// İki anahtar arasında 0..1 ilerleme (u = parçada geçen sürenin oranı); back/elastic gibi eğriler 0..1 dışına taşabilir. Gözle:
        /// linear = sabit hızla kayar; smooth = yavaş kalkar, ortada hızlanır, yavaş iner (orta noktada tam 0,5);
        /// exp = hızlı başlar, hedefe yaklaştıkça yavaşlar; bounce = hedefe varıp iki kez geri seker;
        /// step = parça boyunca eski değerde durur, sonraki anahtarda birden atlar; in/out/inOut ailesi için Easing.Describe.
        /// </summary>
        public static double Progress(string ease, double u)
        {
            return Easing.Progress(ease ?? DefaultEase, u);
        }

        /// <summary>
        /// localMs anındaki değer. Anahtar yoksa taban değer; ilk anahtardan önce ilk değer, sondan sonra son değer;
        /// arada: önceki anahtarın eğrisiyle iki değer arasında ara değer (v = v0 + (v1 − v0) · ilerleme).
        /// </summary>
        public static double Evaluate(double baseValue, List<Keyframe> keys, long localMs)
        {
            return Evaluate(baseValue, keys, (double)localMs);
        }

        public static double Evaluate(double baseValue, IList<Keyframe> keys, double localMs)
        {
            if (keys == null || keys.Count == 0) return baseValue;
            if (localMs <= keys[0].TMs) return keys[0].V;
            Keyframe last = keys[keys.Count - 1];
            if (localMs >= last.TMs) return last.V;
            int i = SegmentIndex(keys, localMs);
            Keyframe a = keys[i], b = keys[i + 1];
            double u = (localMs - a.TMs) / (double)(b.TMs - a.TMs);
            return a.V + (b.V - a.V) * Progress(a.Ease, u);
        }

        /// <summary>
        /// G100: aynı hesap, ama anahtarların zamanı ayrı verilir (kareye oturmuş zamanlar, FrameGrid). times[i] = keys[i]'nin zamanı, azalmayan sırada;
        /// iki anahtar aynı kareye oturduysa o kareden sonrası için sonuncusu geçerlidir.
        /// </summary>
        internal static double Evaluate(double baseValue, IList<Keyframe> keys, double[] times, double localMs)
        {
            if (keys == null || keys.Count == 0) return baseValue;
            if (localMs <= times[0]) return keys[0].V;
            int n = keys.Count;
            if (localMs >= times[n - 1]) return keys[n - 1].V;
            int lo = 0, hi = n - 2;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (times[mid] <= localMs) lo = mid; else hi = mid - 1;
            }
            double u = (localMs - times[lo]) / (times[lo + 1] - times[lo]);
            return keys[lo].V + (keys[lo + 1].V - keys[lo].V) * Progress(keys[lo].Ease, u);
        }

        /// <summary>Kolaylık: öğenin bir yolundaki değer (anahtar varsa onlardan, yoksa taban değer).</summary>
        public static double ValueAt(IAnimatable owner, string path, long localMs)
        {
            double baseValue;
            if (!AnimPaths.TryGetBase(owner, path, out baseValue))
                throw new ArgumentException("'" + path + "' bu öğede keyframe'lenebilir bir alan değil.", "path");
            List<Keyframe> keys;
            owner.Animations.TryGetValue(path, out keys);
            return Evaluate(baseValue, keys, localMs);
        }

        /// <summary>Anahtar listesi kurallı mı? Değilse Türkçe açıklama, kurallıysa null. (tMs ≥ 0, artan, tekrar yok, eğri adı geçerli.)</summary>
        public static string Validate(IList<Keyframe> keys)
        {
            if (keys == null || keys.Count == 0) return "en az bir anahtar gerekir";
            for (int i = 0; i < keys.Count; i++)
            {
                if (keys[i].TMs < 0) return "anahtar " + i + ": tMs 0 ya da büyük olmalı, verilen " + keys[i].TMs;
                string easeErr;
                if (!Easing.IsValid(keys[i].Ease, out easeErr)) return "anahtar " + i + ": " + easeErr;
                if (double.IsNaN(keys[i].V) || double.IsInfinity(keys[i].V)) return "anahtar " + i + ": v sonlu bir sayı olmalı";
                if (i > 0 && keys[i].TMs == keys[i - 1].TMs) return "aynı tMs (" + keys[i].TMs + ") iki kez var";
                if (i > 0 && keys[i].TMs < keys[i - 1].TMs) return "anahtarlar tMs'e göre artan sırada olmalı (" + keys[i - 1].TMs + " → " + keys[i].TMs + ")";
            }
            return null;
        }

        // ---------------------------------------------------------------- Hız integrali

        // Hız eğrisinin ALTINDAKİ ALAN = kaynakta kat edilen süre. Hız 2 iken 1000 ms'lik zaman çizgisi parçası
        // kaynağın 2000 ms'ini tüketir (alan = 2 × 1000). Hız değişiyorsa alanı parça parça toplarız:
        // doğrusal ve basamak parçalarda alan kesin (yamuk / dikdörtgen), diğer eğrilerde 1 ms'lik şeritlerin toplamı.

        /// <summary>∫₀^toMs hız(τ) dτ. Anahtar yoksa baseValue · toMs.</summary>
        public static double Integrate(double baseValue, IList<Keyframe> keys, double toMs)
        {
            if (toMs <= 0) return 0.0;
            if (keys == null || keys.Count == 0) return baseValue * toMs;
            double area = 0.0;
            foreach (Segment s in Segments(keys))
            {
                if (s.From >= toMs) break;
                area += SegmentArea(keys, s, s.From, Math.Min(s.To, toMs));
            }
            return area;
        }

        /// <summary>Alanın 'area'ya ulaştığı en küçük t (∫₀^t hız = area). Hız ≥ 0,1 olduğu için her zaman biter.</summary>
        public static double SolveTime(double baseValue, IList<Keyframe> keys, double area)
        {
            if (area <= 0) return 0.0;
            if (keys == null || keys.Count == 0) return area / baseValue;
            double done = 0.0;
            foreach (Segment s in Segments(keys))
            {
                double full = double.IsPositiveInfinity(s.To) ? double.PositiveInfinity : SegmentArea(keys, s, s.From, s.To);
                if (done + full < area) { done += full; continue; }
                return s.From + SolveInside(keys, s, area - done);
            }
            return double.PositiveInfinity;   // erişilmez: son parça sonsuza uzanır
        }

        private struct Segment
        {
            public double From, To;
            /// <summary>-1 = ilk anahtardan önce, keys.Count-1 = sondan sonra (sabit); aksi hâlde [Index, Index+1] parçası.</summary>
            public int Index;
            public bool Constant;
            public double Value;   // sabit parçanın değeri
        }

        private static IEnumerable<Segment> Segments(IList<Keyframe> keys)
        {
            if (keys[0].TMs > 0) yield return new Segment { From = 0, To = keys[0].TMs, Index = -1, Constant = true, Value = keys[0].V };
            for (int i = 0; i + 1 < keys.Count; i++)
            {
                bool step = keys[i].Ease == "step";
                yield return new Segment { From = keys[i].TMs, To = keys[i + 1].TMs, Index = i, Constant = step, Value = keys[i].V };
            }
            Keyframe last = keys[keys.Count - 1];
            yield return new Segment { From = last.TMs, To = double.PositiveInfinity, Index = keys.Count - 1, Constant = true, Value = last.V };
        }

        private static double SegmentArea(IList<Keyframe> keys, Segment s, double from, double to)
        {
            if (to <= from) return 0.0;
            if (s.Constant) return s.Value * (to - from);                                     // dikdörtgen
            if (keys[s.Index].Ease == "linear")
                return (Evaluate(0, keys, from) + Evaluate(0, keys, to)) * 0.5 * (to - from);  // yamuk (doğrusalda kesin)
            // Diğer eğriler: 1 ms'lik şeritler, her şeridin ortasındaki hızla (belirlenimli sayısal toplam)
            double area = 0.0;
            for (double t = from; t < to; t += 1.0)
            {
                double w = Math.Min(1.0, to - t);
                area += Math.Max(MinSpeed, Evaluate(0, keys, t + w * 0.5)) * w;
            }
            return area;
        }

        private static double SolveInside(IList<Keyframe> keys, Segment s, double rest)
        {
            if (s.Constant) return rest / s.Value;
            if (keys[s.Index].Ease == "linear")
            {
                // hız(x) = v0 + k·x → alan = v0·x + k·x²/2 = rest → ikinci derece denklemin pozitif kökü
                double v0 = keys[s.Index].V;
                double k = (keys[s.Index + 1].V - v0) / (s.To - s.From);
                if (Math.Abs(k) < 1e-12) return rest / v0;
                return (-v0 + Math.Sqrt(v0 * v0 + 2.0 * k * rest)) / k;
            }
            double done = 0.0;
            for (double t = s.From; t < s.To; t += 1.0)
            {
                double w = Math.Min(1.0, s.To - t);
                double v = Math.Max(MinSpeed, Evaluate(0, keys, t + w * 0.5));
                if (done + v * w >= rest) return (t - s.From) + (rest - done) / v;
                done += v * w;
            }
            return s.To - s.From;
        }

        private static int SegmentIndex(IList<Keyframe> keys, double localMs)
        {
            // İkili arama: keys[i].TMs ≤ localMs < keys[i+1].TMs
            int lo = 0, hi = keys.Count - 2;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (keys[mid].TMs <= localMs) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        // ---------------------------------------------------------------- Anahtar düzenleme (komutlar ve bölme kullanır)

        /// <summary>Anahtarı sıralı yerine koyar; aynı tMs varsa değerini/eğrisini değiştirir.</summary>
        internal static void Upsert(List<Keyframe> keys, Keyframe k)
        {
            int i = keys.FindIndex(x => x.TMs >= k.TMs);
            if (i < 0) keys.Add(k);
            else if (keys[i].TMs == k.TMs) keys[i] = k;
            else keys.Insert(i, k);
        }

        /// <summary>
        /// Anahtarları atMs'te ikiye böler. Sol: atMs'ten önceki anahtarlar + atMs'te o anki değer; sağ: atMs'teki değer (0'da) +
        /// sonraki anahtarlar (atMs kadar sola kaydırılmış). Böylece iki parça kesim anında AYNI değeri gösterir.
        /// </summary>
        internal static void Split(List<Keyframe> keys, long atMs, out List<Keyframe> left, out List<Keyframe> right)
        {
            double v = Evaluate(0, keys, atMs);
            Keyframe before = keys.LastOrDefault(k => k.TMs <= atMs);
            string ease = before != null ? before.Ease : DefaultEase;
            left = keys.Where(k => k.TMs < atMs).Select(k => k.Clone()).ToList();
            left.Add(new Keyframe { TMs = atMs, V = v, Ease = ease });
            right = new List<Keyframe> { new Keyframe { TMs = 0, V = v, Ease = ease } };
            right.AddRange(keys.Where(k => k.TMs > atMs).Select(k => new Keyframe { TMs = k.TMs - atMs, V = k.V, Ease = k.Ease }));
        }

        internal static string KeysText(IEnumerable<Keyframe> keys)
        {
            return string.Join(", ", keys.Select(k => k.TMs.ToString(CultureInfo.InvariantCulture)));
        }
    }
}
