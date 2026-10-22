using System;
using System.Globalization;

namespace MyProject.Video
{
    /// <summary>
    /// Kare hızı, HER ZAMAN kesir olarak tutulur. 29.97 aslında 30000/1001'dir; double (29.97) saklarsak
    /// her karede küçük hata birikir ve bir saatlik videoda ses-görüntü 3,6 sn kayar.
    /// </summary>
    public struct FrameRate : IEquatable<FrameRate>
    {
        // Yaygın sabit kare hızları. NTSC ailesi (kesirli olanlar) ayrı tutulur, çünkü yalnız çok yakınsa seçilir.
        private static readonly FrameRate[] NtscRates =
        {
            new FrameRate(24000, 1001), new FrameRate(30000, 1001), new FrameRate(60000, 1001)
        };
        private static readonly FrameRate[] WholeRates =
        {
            new FrameRate(24, 1), new FrameRate(25, 1), new FrameRate(30, 1), new FrameRate(50, 1), new FrameRate(60, 1)
        };

        public int Num { get; private set; }
        public int Den { get; private set; }

        public FrameRate(int num, int den)
        {
            Num = num;
            Den = den;
        }

        /// <summary>Pay ve payda pozitif mi? (ffprobe bilinmeyen hızı "0/0" diye verir.)</summary>
        public bool IsValid { get { return Num > 0 && Den > 0; } }

        public double Value { get { return Den == 0 ? 0.0 : (double)Num / Den; } }

        /// <summary>ffmpeg'e doğrudan verilen biçim: "30000/1001".</summary>
        public override string ToString()
        {
            return Num.ToString(CultureInfo.InvariantCulture) + "/" + Den.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>"30000/1001", "30" ya da "29.97" biçimini ayrıştırır. Geçersizse FormatException.</summary>
        public static FrameRate Parse(string text)
        {
            FrameRate rate;
            if (!TryParse(text, out rate) || !rate.IsValid)
                throw new FormatException("Kare hızı anlaşılamadı: \"" + text + "\". Geçerli biçimler: \"30\", \"30000/1001\", \"29.97\" (sıfırdan büyük olmalı).");
            return rate;
        }

        /// <summary>Hata fırlatmaz. "0/0" gibi değerler ayrıştırılır ama IsValid false olur.</summary>
        public static bool TryParse(string text, out FrameRate rate)
        {
            rate = default(FrameRate);
            if (string.IsNullOrWhiteSpace(text)) return false;
            text = text.Trim();

            int slash = text.IndexOf('/');
            if (slash >= 0)
            {
                int num, den;
                if (!int.TryParse(text.Substring(0, slash), NumberStyles.Integer, CultureInfo.InvariantCulture, out num)) return false;
                if (!int.TryParse(text.Substring(slash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out den)) return false;
                rate = new FrameRate(num, den);
                return true;
            }

            int whole;
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out whole))
            {
                rate = new FrameRate(whole, 1);
                return true;
            }

            double d;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0 && d < 100000)
            {
                // Ondalık: binde bir hassasiyetle kesre çevir ve sadeleştir (29.97 -> 2997/100)
                long n = (long)Math.Round(d * 1000.0);
                long g = Gcd(n, 1000);
                rate = new FrameRate((int)(n / g), (int)(1000 / g));
                return true;
            }
            return false;
        }

        /// <summary>
        /// Ölçülen (ör. değişken kare hızlı videonun ortalaması) hızı yaygın bir sabit hıza yaklaştırır.
        /// NTSC kesirleri (23.976, 29.97, 59.94) yalnız 0.05 fps içindeyse seçilir; yoksa en yakın tam sayılı hız:
        /// 29.87 -> 30/1 (29.97'ye 0.10 uzak, NTSC sayılmaz), 23.98 -> 24000/1001.
        /// </summary>
        public static FrameRate NearestStandard(double fps)
        {
            foreach (FrameRate ntsc in NtscRates)
                if (Math.Abs(ntsc.Value - fps) <= 0.05) return ntsc;

            FrameRate best = WholeRates[0];
            double bestDist = Math.Abs(best.Value - fps);
            for (int i = 1; i < WholeRates.Length; i++)
            {
                double dist = Math.Abs(WholeRates[i].Value - fps);
                if (dist < bestDist) { best = WholeRates[i]; bestDist = dist; }
            }
            return best;
        }

        /// <summary>Saniyeye en yakın kare numarası (yarım karede yukarı yuvarlar).</summary>
        public long FrameIndexAt(double seconds)
        {
            return (long)Math.Floor(seconds * Num / Den + 0.5);
        }

        /// <summary>i. karenin saniyesi: i * Den / Num (kesirle hesaplandığı için kayma yok).</summary>
        public double TimeOfFrame(long frameIndex)
        {
            return frameIndex * (double)Den / Num;
        }

        private static long Gcd(long a, long b)
        {
            while (b != 0) { long t = a % b; a = b; b = t; }
            return a == 0 ? 1 : a;
        }

        // Eşitlik değere göre: 30/1 == 60/2
        public bool Equals(FrameRate other)
        {
            return (long)Num * other.Den == (long)other.Num * Den;
        }

        public override bool Equals(object obj)
        {
            return obj is FrameRate && Equals((FrameRate)obj);
        }

        public override int GetHashCode()
        {
            return Den == 0 ? 0 : Value.GetHashCode();
        }

        public static bool operator ==(FrameRate a, FrameRate b) { return a.Equals(b); }
        public static bool operator !=(FrameRate a, FrameRate b) { return !a.Equals(b); }
    }
}
