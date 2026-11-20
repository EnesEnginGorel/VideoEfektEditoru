using System;

namespace MyProject.Video.Analysis
{
    /// <summary>
    /// Kendi yazdığımız radix-2 hızlı Fourier dönüşümü (FFT). Ne yapar: bir ses parçasını (örn. 2048 örnek = 43 ms) "hangi
    /// frekansta ne kadar enerji var" listesine çevirir: bas davul 60 Hz civarında, hi-hat 8 kHz'in üstünde görünür.
    /// Belirlenimlidir: aynı girdi → bayt bayt aynı çıktı (tek iş parçacığı, sabit işlem sırası, <c>System.Random</c> yok).
    /// </summary>
    public sealed class Fft
    {
        private readonly int _n;
        private readonly double[] _cos;      // dönme çarpanları: cos(2πk/N)
        private readonly double[] _sin;      // ve -sin(2πk/N) (ileri dönüşüm)
        private readonly int[] _reverse;     // bit ters çevirme tablosu

        public int Size { get { return _n; } }

        /// <param name="size">2'nin kuvveti (en az 2).</param>
        public Fft(int size)
        {
            if (size < 2 || (size & (size - 1)) != 0)
                throw new ArgumentException("FFT boyutu 2'nin kuvveti olmalı (2, 4, ... 2048); verilen: " + size + ".", "size");
            _n = size;
            _cos = new double[size / 2];
            _sin = new double[size / 2];
            for (int k = 0; k < size / 2; k++)
            {
                double angle = 2.0 * Math.PI * k / size;
                _cos[k] = Math.Cos(angle);
                _sin[k] = -Math.Sin(angle);
            }
            _reverse = new int[size];
            int bits = 0;
            while ((1 << bits) < size) bits++;
            for (int i = 0; i < size; i++)
            {
                int r = 0;
                for (int b = 0; b < bits; b++)
                    if ((i & (1 << b)) != 0) r |= 1 << (bits - 1 - b);
                _reverse[i] = r;
            }
        }

        /// <summary>
        /// Yerinde (in-place) ileri dönüşüm: re/im dizileri girişte gerçek+sanal örnekler, çıkışta frekans bileşenleridir.
        /// k. bileşenin frekansı = k · örnekHızı / N. Büyüklük = sqrt(re² + im²).
        /// </summary>
        public void Transform(double[] re, double[] im)
        {
            if (re == null || im == null || re.Length != _n || im.Length != _n)
                throw new ArgumentException("re ve im dizileri tam " + _n + " uzunlukta olmalı.");

            // 1) Örnekleri bit-ters sıraya diz (kelebek adımlarının yerinde çalışması için)
            for (int i = 0; i < _n; i++)
            {
                int j = _reverse[i];
                if (j > i)
                {
                    double t = re[i]; re[i] = re[j]; re[j] = t;
                    t = im[i]; im[i] = im[j]; im[j] = t;
                }
            }

            // 2) Kelebek adımları: boyut 2, 4, 8 ... N'lik dönüşümleri iki yarıdan birleştir
            for (int size = 2; size <= _n; size <<= 1)
            {
                int half = size >> 1;
                int step = _n / size;
                for (int start = 0; start < _n; start += size)
                {
                    for (int k = 0; k < half; k++)
                    {
                        double wr = _cos[k * step], wi = _sin[k * step];
                        int a = start + k, b = a + half;
                        double tr = re[b] * wr - im[b] * wi;
                        double ti = re[b] * wi + im[b] * wr;
                        re[b] = re[a] - tr; im[b] = im[a] - ti;
                        re[a] += tr; im[a] += ti;
                    }
                }
            }
        }

        /// <summary>Hann penceresi: uçları 0, ortası 1 (çan eğrisi). Parçanın kenarındaki ani kesilme sahte frekans üretmesin diye örneklerle çarpılır.</summary>
        public static double[] HannWindow(int size)
        {
            var w = new double[size];
            for (int i = 0; i < size; i++) w[i] = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / size);
            return w;
        }
    }
}
