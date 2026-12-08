using System;
using System.Collections.Generic;

namespace MyProject.Video.Analysis
{
    /// <summary>
    /// G75: EBU R128 / ITU-R BS.1770-4 ses yüksekliği ölçümü, ffmpeg'siz (saf C#; telefonda ffmpeg süreci olmayacak).
    ///
    /// LUFS = "kulağa göre ses yüksekliği". Düz genlik ölçmek yetmez: kulak basları (düşük frekans) az, 2–4 kHz'i çok duyar.
    /// Bu yüzden ses önce <b>K-ağırlıklama</b>dan geçer: iki süzgeç — (1) yüksek raf: 2 kHz üstünü yaklaşık +4 dB yükseltir (kafa/kulak etkisi),
    /// (2) 38 Hz yüksek geçiren: çok derin basları keser. Sonra 400 ms'lik bloklarda ortalama enerji alınır:
    ///   LUFS = −0,691 + 10·log10( Σ kanal ağırlığı · ortalama(örnek²) ).
    /// Yüksek raf süzgecinin katsayıları örnek hızından HESAPLANIR (standardın 48 kHz tablosu yazılmadı): bilinen "analog" süzgeç tasarımı
    /// çift doğrusal dönüşümle (tan(π·f0/fs)) sayısala çevrilir.
    ///
    /// Entegre değer (tüm parça) KAPILI ortalamadır; kapı = "sessiz boşluklar ve çok kısık yerler ortalamayı aşağı çekmesin":
    ///   mutlak kapı −70 LUFS'un altındaki bloklar atılır; sonra kalanların ortalamasının 10 LU altı göreli kapı olur, onun altı da atılır.
    /// LRA (ses yüksekliği aralığı): 3 sn'lik pencerelerin yüksekliği; mutlak kapı −70, göreli kapı −20 LU; kalanların %95'lik ile %10'luk dilimi arası fark.
    /// Gerçek tepe (dBTP): örnekler arasında DA sinyal örneklerden yüksek çıkabilir (DAC'ta kırpılma); 4 kat aşırı örnekleme (polifaz FIR) ile bulunur.
    ///
    /// Kanallar: 1–2 kanal ağırlığı 1,0 (stereo: sol + sağ toplanır); 5.1 düzeni için (6 kanal) arka kanallar 1,41, LFE (bas kanalı) 0.
    /// </summary>
    public sealed class EbuR128Meter
    {
        /// <summary>Anlık / kısa dönem "ses yok" değeri.</summary>
        public const double Floor = -120.0;
        private const double AbsoluteGate = -70.0;

        private readonly int _channels;
        private readonly int _sampleRate;
        private readonly bool _kWeighting;
        private readonly double[] _weights;
        private readonly Biquad[] _shelf;
        private readonly Biquad[] _highpass;

        // 100 ms'lik alt blokların enerjisi (Σ kanal ağırlığı · örnek²); 400 ms blok = 4 alt blok, 3 sn pencere = 30 alt blok
        private readonly int _subFrames;
        private readonly List<double> _sub = new List<double>();
        private double _subAcc;
        private int _subCount;
        private long _frames;

        // Gerçek tepe
        private readonly TruePeak[] _peaks;

        public EbuR128Meter(int sampleRate, int channels, bool kWeighting = true)
        {
            if (sampleRate < 8000 || sampleRate > 384000) throw new ArgumentOutOfRangeException("sampleRate", "Örnek hızı 8000–384000 Hz olmalı (verilen: " + sampleRate + ").");
            if (channels < 1 || channels > 16) throw new ArgumentOutOfRangeException("channels", "Kanal sayısı 1–16 olmalı (verilen: " + channels + ").");
            _sampleRate = sampleRate;
            _channels = channels;
            _kWeighting = kWeighting;
            _subFrames = Math.Max(1, (int)Math.Round(sampleRate / 10.0));
            _weights = new double[channels];
            for (int c = 0; c < channels; c++) _weights[c] = 1.0;
            if (channels == 6) { _weights[3] = 0.0; _weights[4] = 1.41; _weights[5] = 1.41; }   // 5.1: L R C LFE Ls Rs

            _shelf = new Biquad[channels];
            _highpass = new Biquad[channels];
            _peaks = new TruePeak[channels];
            for (int c = 0; c < channels; c++)
            {
                _shelf[c] = Biquad.HighShelf(sampleRate);
                _highpass[c] = Biquad.HighPass(sampleRate);
                _peaks[c] = new TruePeak();
            }
        }

        public long TotalFrames { get { return _frames; } }

        /// <summary>interleaved: kanallar iç içe (L,R,L,R…), −1..1; frames kare.</summary>
        public void Push(float[] interleaved, int frames)
        {
            int ch = _channels;
            int idx = 0;
            for (int f = 0; f < frames; f++, idx += ch)
            {
                double energy = 0;
                for (int c = 0; c < ch; c++)
                {
                    double x = interleaved[idx + c];
                    _peaks[c].Add(x);
                    double y = x;
                    if (_kWeighting) y = _highpass[c].Process(_shelf[c].Process(x));   // K-ağırlıklama: önce yüksek raf, sonra 38 Hz yüksek geçiren
                    energy += _weights[c] * y * y;
                }
                _subAcc += energy;
                if (++_subCount == _subFrames)
                {
                    _sub.Add(_subAcc);
                    _subAcc = 0;
                    _subCount = 0;
                }
            }
            _frames += frames;
        }

        /// <summary>Ölçümü bitirir. Eski ffmpeg yolundaki gibi 0,1 yuvarlamalı, Floor tabanlı sonuç.</summary>
        /// <param name="truePeakOffsetDb">Gerçek tepeye eklenecek dB: ffmpeg mono kaynağı iki kanala −3,01 dB ile yaydığı için, mono dosyada ffmpeg'in
        /// ebur128'i kanalın KENDİ tepesini bildirir; çağıran mono kaynakta +3,01 verir. LUFS bundan etkilenmez (toplam enerji korunur).</param>
        public LoudnessResult Finish(double truePeakOffsetDb = 0.0)
        {
            var result = new LoudnessResult();

            // Anlık (momentary) seri: "k. saniye" noktası = k·1000 ms'den sonraki İLK 100 ms'lik adımın sonunda biten 400 ms pencere.
            // Neden +100 ms: ffmpeg ebur128 satırlarının zamanı 0,0999792; 0,1999…; …; 0,9999792 (bir örnek eksik) biçiminde yazılır ve eski ayrıştırıcı
            // "t ≥ k sn" şartıyla ilk satırı alıyordu → 1,0999792'deki değer. Önbellekteki/raporlardaki seri bu hizayı taşıdığı için aynen korundu
            // (10 sn'lik dosyada 9 nokta). Tam saniyeye hizalamak istenirse tek satır: last = k * subPerSecond - 1.
            int subPerSecond = (int)Math.Round(_sampleRate / (double)_subFrames);   // 10
            for (int k = 1; k * subPerSecond < _sub.Count; k++)
            {
                int last = k * subPerSecond;
                double lufs = ToLufs(WindowEnergy(last, 4));
                result.ShortTerm.Add(new LoudnessPoint { AtMs = k * 1000L, Lufs = Math.Round(Math.Max(Floor, lufs), 1) });
            }

            // Entegre: 400 ms bloklar, 100 ms adım (%75 bindirme)
            var blocks = new List<double>();
            for (int i = 3; i < _sub.Count; i++) blocks.Add(WindowEnergy(i, 4));
            result.IntegratedLufs = Math.Round(Math.Max(Floor, GatedLoudness(blocks, 10.0)), 1);

            // LRA: 3 sn pencereler, 100 ms adım
            var windows = new List<double>();
            for (int i = 29; i < _sub.Count; i++) windows.Add(WindowEnergy(i, 30));
            result.Lra = Math.Round(Math.Max(0, LoudnessRange(windows)), 1);

            double peak = 0;
            foreach (TruePeak p in _peaks) peak = Math.Max(peak, p.Peak);
            double dbtp = peak > 0 ? 20.0 * Math.Log10(peak) + truePeakOffsetDb : Floor;
            result.TruePeakDbtp = Math.Round(Math.Max(Floor, dbtp), 1);
            return result;
        }

        /// <summary>Son alt blok last olan, count alt bloklu pencerenin ortalama enerjisi (alt blok başına kare sayısına bölünmüş).</summary>
        private double WindowEnergy(int last, int count)
        {
            double sum = 0;
            for (int i = last - count + 1; i <= last; i++) sum += _sub[i];
            return sum / ((double)count * _subFrames);
        }

        private static double ToLufs(double energy)
        {
            return energy > 0 ? -0.691 + 10.0 * Math.Log10(energy) : double.NegativeInfinity;
        }

        /// <summary>Mutlak kapı (−70) + göreli kapı (ortalamanın relativeLu altı) uygulanmış enerji ortalamasının LUFS'u; blok yoksa Floor.</summary>
        private static double GatedLoudness(List<double> blockEnergies, double relativeLu)
        {
            double sum = 0; int n = 0;
            foreach (double e in blockEnergies) if (ToLufs(e) > AbsoluteGate) { sum += e; n++; }
            if (n == 0) return Floor;
            double relGate = ToLufs(sum / n) - relativeLu;
            double sum2 = 0; int n2 = 0;
            foreach (double e in blockEnergies)
            {
                double l = ToLufs(e);
                if (l > AbsoluteGate && l > relGate) { sum2 += e; n2++; }
            }
            return n2 == 0 ? Floor : ToLufs(sum2 / n2);
        }

        private static double LoudnessRange(List<double> windowEnergies)
        {
            double sum = 0; int n = 0;
            foreach (double e in windowEnergies) if (ToLufs(e) > AbsoluteGate) { sum += e; n++; }
            if (n == 0) return 0;
            double relGate = ToLufs(sum / n) - 20.0;
            var kept = new List<double>();
            foreach (double e in windowEnergies)
            {
                double l = ToLufs(e);
                if (l > AbsoluteGate && l > relGate) kept.Add(l);
            }
            if (kept.Count < 2) return 0;
            kept.Sort();
            double lo = kept[(int)Math.Round(0.10 * (kept.Count - 1))];
            double hi = kept[(int)Math.Round(0.95 * (kept.Count - 1))];
            return hi - lo;
        }

        // ------------------------------------------------------------------ K-ağırlıklama süzgeçleri

        /// <summary>İkinci derece süzgeç (biquad), doğrudan biçim II dönüşümlü: y = b0·x + z1 …; yalnız çift duyarlıklı.</summary>
        private struct Biquad
        {
            private double _b0, _b1, _b2, _a1, _a2, _z1, _z2;

            /// <summary>BS.1770 aşama 1: yüksek raf (2 kHz üstü ≈ +4 dB). Katsayılar örnek hızından hesaplanır.</summary>
            public static Biquad HighShelf(int fs)
            {
                const double f0 = 1681.974450955533, gainDb = 3.999843853973347, q = 0.7071752369554196;
                double k = Math.Tan(Math.PI * f0 / fs);
                double vh = Math.Pow(10.0, gainDb / 20.0);
                double vb = Math.Pow(vh, 0.4996667741545416);
                double a0 = 1.0 + k / q + k * k;
                return new Biquad
                {
                    _b0 = (vh + vb * k / q + k * k) / a0,
                    _b1 = 2.0 * (k * k - vh) / a0,
                    _b2 = (vh - vb * k / q + k * k) / a0,
                    _a1 = 2.0 * (k * k - 1.0) / a0,
                    _a2 = (1.0 - k / q + k * k) / a0
                };
            }

            /// <summary>BS.1770 aşama 2: "RLB" yüksek geçiren (38 Hz altı kesilir).</summary>
            public static Biquad HighPass(int fs)
            {
                const double f0 = 38.13547087602444, q = 0.5003270373238773;
                double k = Math.Tan(Math.PI * f0 / fs);
                double a0 = 1.0 + k / q + k * k;
                return new Biquad
                {
                    _b0 = 1.0, _b1 = -2.0, _b2 = 1.0,
                    _a1 = 2.0 * (k * k - 1.0) / a0,
                    _a2 = (1.0 - k / q + k * k) / a0
                };
            }

            public double Process(double x)
            {
                double y = _b0 * x + _z1;
                _z1 = _b1 * x - _a1 * y + _z2;
                _z2 = _b2 * x - _a2 * y;
                return y;
            }
        }

        // ------------------------------------------------------------------ Gerçek tepe (4× aşırı örnekleme)

        /// <summary>
        /// 4× aşırı örnekleme: her iki örnek arasına 3 yeni örnek, pencereli sinc FIR ile (polifaz: faz başına 24 katsayı).
        /// Faz 0 örneğin kendisidir (sinc'in tam sıfır geçişleri), fazlar 1–3 arası değerlerdir. Tepe = hepsinin en büyük mutlak değeri.
        /// Hızlandırma: son 24 örneğin hepsi (tepe / FIR'ın mutlak katsayı toplamı)'ndan küçükse FIR çıktısı tepeyi geçemez → hesaplanmaz.
        /// </summary>
        private sealed class TruePeak
        {
            private const int Taps = 24;
            private static readonly double[][] Phase = BuildPhases();
            private static readonly double Lebesgue = BuildLebesgue();

            private readonly double[] _hist = new double[Taps * 2];   // çift uzunluk: pencere her zaman bitişik
            private int _pos;
            private int _sinceLoud = int.MaxValue / 2;
            public double Peak;

            private static double[][] BuildPhases()
            {
                const int total = 4 * Taps + 1;   // 97 katsayı, merkez 48
                var h = new double[total];
                for (int n = 0; n < total; n++)
                {
                    double t = (n - 48) / 4.0;
                    double sinc = t == 0 ? 1.0 : Math.Sin(Math.PI * t) / (Math.PI * t);
                    double w = 0.42 - 0.5 * Math.Cos(2 * Math.PI * n / (total - 1)) + 0.08 * Math.Cos(4 * Math.PI * n / (total - 1));   // Blackman penceresi
                    h[n] = sinc * w;
                }
                var ph = new double[4][];
                for (int p = 0; p < 4; p++)
                {
                    ph[p] = new double[Taps];
                    for (int k = 0; k < Taps; k++) ph[p][k] = h[p + 4 * k];
                }
                return ph;
            }

            private static double BuildLebesgue()
            {
                double max = 1.0;
                foreach (double[] ph in Phase)
                {
                    double s = 0;
                    foreach (double v in ph) s += Math.Abs(v);
                    max = Math.Max(max, s);
                }
                return max;
            }

            public void Add(double x)
            {
                double ax = Math.Abs(x);
                if (ax > Peak) Peak = ax;
                // pencereye ekle (en yeni örnek en sonda)
                _hist[_pos] = x;
                _hist[_pos + Taps] = x;
                _pos = _pos + 1 == Taps ? 0 : _pos + 1;
                // _hist[_pos .. _pos+Taps-1] artık en eskiden en yeniye sıralı

                if (ax > Peak / Lebesgue) _sinceLoud = 0; else if (_sinceLoud < int.MaxValue / 2) _sinceLoud++;
                if (_sinceLoud >= Taps) return;   // pencerede tepeyi geçebilecek örnek yok

                for (int p = 1; p < 4; p++)
                {
                    double[] h = Phase[p];
                    double acc = 0;
                    // y = Σ_k h[k] · x[m−k]; en yeni örnek _hist[_pos+Taps−1]
                    int newest = _pos + Taps - 1;
                    for (int k = 0; k < Taps; k++) acc += h[k] * _hist[newest - k];
                    double a = Math.Abs(acc);
                    if (a > Peak) Peak = a;
                }
            }
        }
    }
}
