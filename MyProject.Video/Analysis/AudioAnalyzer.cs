using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace MyProject.Video.Analysis
{
    /// <summary>
    /// Sesi bir kez okuyup "kulakla duyulan" olayları sayılara çevirir: ani ses artışları (onset), tempo ve vuruşlar.
    /// Skia ve efekt bilmez. BELİRLENİMLİ: aynı dosya → aynı sonuç (tek iş parçacığı, sabit toplama sırası, rastgelelik yok).
    /// Bellek: ses blok blok (1 sn) işlenir; saklanan tek şey kare başına birkaç sayıdır (10 dk müzik ≈ birkaç MB).
    ///
    /// Akış: 48 kHz stereo → mono → 2048 örneklik Hann pencereleri, 512 örnek (10,7 ms) adımla → FFT →
    /// 20 frekans bandında logaritmik genlik → bir önceki pencereye göre POZİTİF artışların toplamı (spectral flux) → yerel eşikli tepe seçimi.
    /// </summary>
    public static class AudioAnalyzer
    {
        public const int SampleRate = AudioReader.SampleRate;
        public const int Window = 2048;
        public const int Hop = 512;
        private const int BlockSamples = SampleRate / 1000;   // 1 ms'lik ince zarf bloğu
        private const int BandCount = 20;
        private const int MaxBin = 700;                       // 16,4 kHz'e kadar bak (üstü gürültü)

        // Vuruş şiddeti ağırlıkları (docs\ANALIZ.md'de yazılı; sabit)
        public const double WeightOnset = 0.45, WeightContrast = 0.25, WeightRms = 0.20, WeightBass = 0.10;

        /// <summary>Analiz sürümü; algoritma değişince artırılır (önbellekteki analysis.json bununla eşleşmezse yeniden hesaplanır).</summary>
        public const int Version = 6;   // 2: G60 — 10 ms adımlı ses düzeyi zarfları (levels); 3: G73 — senkopta dolu ızgara, tempo değişiminde bölüm bölüm ızgara; 4: G75 — saf C# sessizlik/LUFS; 5: G77 — bölümler ve drop'lar; 6: G99 — senkopta göreli doluluk ölçütü

        public static AudioAnalysisResult Analyze(string path, IProgress<double> progress = null, CancellationToken ct = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Ses/video yolu boş olamaz.", "path");
            if (!File.Exists(path)) throw new FileNotFoundException("Dosya bulunamadı: " + path, path);
            ct.ThrowIfCancellationRequested();

            var result = new AudioAnalysisResult();
            if (!AudioReader.HasAudioStream(path)) { result.HasAudio = false; return result; }
            result.HasAudio = true;

            double? probed = VideoInfo.ProbeAudioDuration(path);
            var fx = new FrameFeatures();
            using (var reader = new AudioReader(path, 0.0))
            {
                var raw = new byte[AudioReader.BytesPerFrame * SampleRate];   // 1 sn
                var mono = new float[SampleRate];
                int have = 0;
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    int n = reader.Read(raw, have, raw.Length - have);
                    if (n <= 0) break;
                    have += n;
                    int frames = have / AudioReader.BytesPerFrame;
                    for (int i = 0; i < frames; i++)
                    {
                        int o = i * AudioReader.BytesPerFrame;
                        short l = (short)(raw[o] | (raw[o + 1] << 8));
                        short r = (short)(raw[o + 2] | (raw[o + 3] << 8));
                        mono[i] = (l + r) * (0.5f / 32768f);   // iki kanalın ortalaması, -1..1
                    }
                    fx.Push(mono, frames);
                    int used = frames * AudioReader.BytesPerFrame;
                    have -= used;
                    if (have > 0) Buffer.BlockCopy(raw, used, raw, 0, have);
                    if (progress != null && probed.HasValue && probed.Value > 0)
                        progress.Report(Math.Min(1.0, fx.TotalSamples / (double)SampleRate / probed.Value));
                }
                string problem = reader.FinishProblem();
                if (problem != null) result.Warnings.Add(problem);
            }

            result.DurationMs = (long)Math.Round(fx.TotalSamples * 1000.0 / SampleRate);
            Finish(fx, result);
            result.Structure = MusicStructureAnalyzer.Analyze(result);   // G77: bölümler + drop'lar (vuruşlar ve zarflar hazır olunca)
            if (progress != null) progress.Report(1.0);
            return result;
        }

        /// <summary>
        /// Bellekteki sesten (48 kHz, araya geçmeli stereo) yalnız düzey zarflarını üretir: vuruşları zaten KESİN bilinen ses için
        /// (kodla üretilen müzik); dosya analizindekiyle aynı hesap.
        /// </summary>
        public static LevelEnvelope LevelsOf(float[] interleavedStereo)
        {
            if (interleavedStereo == null) throw new ArgumentNullException("interleavedStereo");
            var fx = new FrameFeatures();
            var mono = new float[SampleRate];
            int total = interleavedStereo.Length / 2;
            for (int at = 0; at < total; at += mono.Length)
            {
                int n = Math.Min(mono.Length, total - at);
                for (int i = 0; i < n; i++) mono[i] = (interleavedStereo[(at + i) * 2] + interleavedStereo[(at + i) * 2 + 1]) * 0.5f;
                fx.Push(mono, n);
            }
            return BuildLevels(fx, (long)Math.Round(total * 1000.0 / SampleRate));
        }

        /// <summary>Öznitelikleri onset → tempo → vuruş listesine çevirir.</summary>
        private static void Finish(FrameFeatures fx, AudioAnalysisResult result)
        {
            result.Levels = BuildLevels(fx, result.DurationMs);   // G60: kısa sesde de zarf olsun (onset/tempo atlansa bile)
            if (result.DurationMs < 1000)
            {
                result.Warnings.Add("Ses çok kısa (" + result.DurationMs + " ms); onset/tempo analizi yapılmadı.");
                return;
            }
            List<OnsetInfo> onsets = PickOnsets(fx);
            result.Onsets.AddRange(onsets);

            TempoResult tempo = BeatTracker.Estimate(onsets, result.DurationMs);
            result.Bpm = tempo.Bpm;
            result.Confidence = tempo.Confidence;
            if (tempo.Warning != null) result.Warnings.Add(tempo.Warning);
            else if (tempo.Confidence < LowConfidence)
                result.Warnings.Add("Düşük güven (" + tempo.Confidence.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    + "): bu sesin düzenli bir vuruşu yok ya da belirsiz (konuşma, ambiyans, serbest tempo). BPM " + tempo.Bpm.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + " ve vuruşlar tahmindir; her vuruşa efekt koymadan önce onsets listesine ya da kulakla bakın.");
            if (tempo.Note != null) result.Warnings.Add(tempo.Note);   // G73: tempo değişimi bilgisi
            if (tempo.BeatTimesMs.Count == 0) return;
            BuildBeats(fx, tempo.BeatTimesMs, result.Beats);
        }

        /// <summary>Bu değerin altındaki tempo güveni uyarı üretir (vfxcli --place bu eşikte durur).</summary>
        public const double LowConfidence = 0.3;

        // ------------------------------------------------------------------ Onset seçimi

        /// <summary>
        /// Spectral flux zarfında tepe seç: bir kare, (1) çevresindeki ±3 karenin (±32 ms) en yükseğiyse, (2) yerel ortalama + 0,8 standart sapmayı aşıyorsa,
        /// (3) genel en yüksek değerin %8'inin altında değilse onsettir. Sonra zamanı ince zarftan (1 ms) düzeltilir: flux tepesi pencerenin
        /// BİR yerinde çıkar, gerçek vuruşun başladığı an ses şiddetinin en sert yükseldiği milisaniyedir.
        /// </summary>
        internal static List<OnsetInfo> PickOnsets(FrameFeatures fx)
        {
            var flux = fx.Flux;
            int n = flux.Count;
            var found = new List<OnsetInfo>();
            if (n < 8) return found;

            double max = 0;
            for (int i = 0; i < n; i++) if (flux[i] > max) max = flux[i];
            if (max <= 1e-6) return found;

            // Yerel ortalama / varyans için önek toplamları (sabit sırayla → belirlenimli)
            var pre = new double[n + 1];
            var pre2 = new double[n + 1];
            for (int i = 0; i < n; i++) { pre[i + 1] = pre[i] + flux[i]; pre2[i + 1] = pre2[i] + (double)flux[i] * flux[i]; }
            const int W = 47;   // ±0,5 sn
            double floor = Math.Max(0.08 * max, 0.05);

            var peakIdx = new List<int>();
            for (int i = 0; i < n; i++)
            {
                double v = flux[i];
                if (v < floor) continue;
                bool isMax = true;
                for (int d = 1; d <= 3 && isMax; d++)
                {
                    if (i - d >= 0 && flux[i - d] >= v) isMax = false;     // soldaki eşit değerlerde ilk olan kazanır
                    if (i + d < n && flux[i + d] > v) isMax = false;
                }
                if (!isMax) continue;
                int lo = Math.Max(0, i - W), hi = Math.Min(n - 1, i + W);
                int cnt = hi - lo + 1;
                double mean = (pre[hi + 1] - pre[lo]) / cnt;
                double variance = Math.Max(0, (pre2[hi + 1] - pre2[lo]) / cnt - mean * mean);
                if (v > mean + 0.8 * Math.Sqrt(variance)) peakIdx.Add(i);
            }

            double peakMax = 0;
            foreach (int i in peakIdx) if (flux[i] > peakMax) peakMax = flux[i];
            foreach (int i in peakIdx)
            {
                long ms = RefineOnsetMs(fx, i);
                found.Add(new OnsetInfo { AtMs = ms, Strength = Math.Round(flux[i] / peakMax, 3) });
            }

            // Çok yakın (< 30 ms) iki onsetten güçlüsü kalır
            found.Sort((a, b) => a.AtMs.CompareTo(b.AtMs));
            var kept = new List<OnsetInfo>();
            foreach (OnsetInfo o in found)
            {
                if (kept.Count > 0 && o.AtMs - kept[kept.Count - 1].AtMs < 30)
                {
                    if (o.Strength > kept[kept.Count - 1].Strength) kept[kept.Count - 1] = o;
                    continue;
                }
                kept.Add(o);
            }
            return kept;
        }

        /// <summary>
        /// Flux tepesi çıkan pencerenin çevresinde ses şiddetinin en sert yükseldiği 1 ms'yi bul. Şiddet = ardışık örnek farklarının kareleri toplamı
        /// (kısa, keskin sesleri vurgular; yavaş bas dalgasını bastırır). Yükselme = bu ms − önceki 8 ms'nin ortalaması.
        /// Yükselme belirgin değilse (enerji 3 katına çıkmadıysa) pencerenin ortası kullanılır.
        /// </summary>
        private static long RefineOnsetMs(FrameFeatures fx, int frame)
        {
            var fine = fx.Fine;
            long frameStart = (long)frame * Hop;
            long fallback = (frameStart + Window / 2) / BlockSamples;
            int b0 = (int)Math.Max(9, (frameStart - Hop) / BlockSamples);
            int b1 = (int)Math.Min(fine.Count - 1, (frameStart + Window + Hop) / BlockSamples);
            double bestRise = 0;
            int bestK = -1;
            double bestPrev = 0;
            for (int k = b0; k <= b1; k++)
            {
                double prev = 0;
                for (int q = 1; q <= 8; q++) prev += fine[k - q];
                prev /= 8.0;
                double rise = fine[k] - prev;
                if (rise > bestRise) { bestRise = rise; bestK = k; bestPrev = prev; }
            }
            if (bestK >= 0 && fine[bestK] > 1e-7 && fine[bestK] >= 3.0 * bestPrev) return bestK;
            return fallback;
        }

        // ------------------------------------------------------------------ Ses düzeyi zarfları (G60)

        /// <summary>Sınır frekansları (Hz): bass ≤ 150, mid 150–2000, high &gt; 2000. FFT kutusu genişliği = 48000/2048 ≈ 23,4 Hz.</summary>
        internal const double BassMaxHz = 150.0, MidMaxHz = 2000.0;

        /// <summary>
        /// Kare özniteliklerinden (her biri 42 ms'lik pencere, 10,7 ms adım) 10 ms'lik ızgarada dört bant zarfı üretir.
        /// Her ızgara anı, çevresindeki iki pencerenin merkezleri arasında DOĞRUSAL ara değerle okunur. Sonra bant başına %95'lik dilime bölünüp
        /// 0–255'e çevrilir. Belirlenimli: toplama/sıralama sabit, rastgelelik yok.
        /// </summary>
        internal static LevelEnvelope BuildLevels(FrameFeatures fx, long durationMs)
        {
            var env = new LevelEnvelope();
            int frames = fx.Rms.Count;
            if (frames == 0) return env;
            int steps = (int)Math.Max(1, durationMs / env.StepMs + 1);
            env.Full = Resample(fx.Rms, steps, env.StepMs);
            env.Bass = Resample(fx.Bass, steps, env.StepMs);
            env.Mid = Resample(fx.Mid, steps, env.StepMs);
            env.High = Resample(fx.High, steps, env.StepMs);
            return env;
        }

        private static byte[] Resample(List<float> perFrame, int steps, int stepMs)
        {
            int n = perFrame.Count;
            var raw = new double[steps];
            for (int k = 0; k < steps; k++)
            {
                // 10 ms'lik k'ıncı anın örnek numarası; pencere f'nin merkezi = f·Hop + Window/2
                double pos = ((double)k * stepMs * (SampleRate / 1000) - Window / 2.0) / Hop;
                if (pos <= 0) raw[k] = perFrame[0];
                else if (pos >= n - 1) raw[k] = perFrame[n - 1];
                else
                {
                    int i = (int)pos;
                    double f = pos - i;
                    raw[k] = perFrame[i] + (perFrame[i + 1] - perFrame[i]) * f;
                }
            }
            // %95'lik dilim: sıralı kopyadan
            var sorted = (double[])raw.Clone();
            Array.Sort(sorted);
            double p95 = sorted[(int)Math.Min(steps - 1, Math.Floor(0.95 * (steps - 1)))];
            var result = new byte[steps];
            if (p95 <= 1e-6) return result;   // sessiz bant: hepsi 0
            for (int k = 0; k < steps; k++)
                result[k] = (byte)Math.Round(Math.Max(0.0, Math.Min(1.0, raw[k] / p95)) * 255.0);
            return result;
        }

        // ------------------------------------------------------------------ Vuruşlar

        private static void BuildBeats(FrameFeatures fx, List<long> times, List<BeatInfo> beats)
        {
            int count = times.Count;
            var onsetV = new double[count];
            var contrastV = new double[count];
            var rmsV = new double[count];
            var bassV = new double[count];
            int frames = fx.Flux.Count;
            for (int b = 0; b < count; b++)
            {
                long s = times[b] * BlockSamples;
                int lo = (int)Math.Max(0, (s - Window + 1 + Hop - 1) / Hop);   // vuruşu içeren pencereler
                int hi = (int)Math.Min(frames - 1, s / Hop);
                if (hi < lo) { lo = Math.Max(0, Math.Min(frames - 1, lo)); hi = lo; }
                for (int i = lo; i <= hi; i++)
                {
                    onsetV[b] = Math.Max(onsetV[b], fx.Flux[i]);
                    contrastV[b] = Math.Max(contrastV[b], fx.Contrast[i]);
                    rmsV[b] = Math.Max(rmsV[b], fx.Rms[i]);
                    bassV[b] = Math.Max(bassV[b], fx.Bass[i]);
                }
            }
            Normalize(onsetV); Normalize(contrastV); Normalize(rmsV); Normalize(bassV);

            for (int b = 0; b < count; b++)
            {
                double strength = WeightOnset * onsetV[b] + WeightContrast * contrastV[b] + WeightRms * rmsV[b] + WeightBass * bassV[b];
                beats.Add(new BeatInfo { AtMs = times[b], Strength = Math.Round(Math.Max(0, Math.Min(1, strength)), 3) });
            }

            // Ölçünün ilk vuruşu (4/4 varsayımı): 4 olası fazdan, vuruşlarının güçleri toplamı en büyük olan
            double bestSum = -1; int bestPhase = 0;
            for (int phase = 0; phase < 4; phase++)
            {
                double sum = 0;
                for (int b = phase; b < count; b += 4) sum += beats[b].Strength;
                if (sum > bestSum + 1e-9) { bestSum = sum; bestPhase = phase; }
            }
            for (int b = bestPhase; b < count; b += 4) beats[b].Downbeat = true;

            MarkAccents(beats);
        }

        /// <summary>
        /// En güçlü %10 vuruş "accent" olur (en az 1; 10'dan az vuruşta yalnız en güçlü). Hepsi aynı güçteyse (düz tık izi) hiçbiri accent değildir:
        /// accent = ortancanın belirgin (en az 0,15) üstünde olmak.
        /// </summary>
        internal static void MarkAccents(List<BeatInfo> beats)
        {
            int n = beats.Count;
            if (n == 0) return;
            var order = new List<int>();
            for (int i = 0; i < n; i++) order.Add(i);
            order.Sort((a, b) =>
            {
                int c = beats[b].Strength.CompareTo(beats[a].Strength);
                return c != 0 ? c : a.CompareTo(b);
            });
            var sorted = new List<double>();
            foreach (BeatInfo b in beats) sorted.Add(b.Strength);
            sorted.Sort();
            double median = sorted[n / 2];
            int take = Math.Max(1, (int)Math.Round(n * 0.10));
            for (int r = 0; r < take; r++)
                if (beats[order[r]].Strength >= median + 0.15) beats[order[r]].Accent = true;
        }

        private static void Normalize(double[] v)
        {
            double max = 0;
            foreach (double x in v) if (x > max) max = x;
            if (max <= 0) return;
            for (int i = 0; i < v.Length; i++) v[i] = Math.Min(1.0, v[i] / max);
        }

        // ------------------------------------------------------------------ Kare öznitelikleri (akışla biriktirilir)

        /// <summary>Kare başına öznitelikler + 1 ms'lik ince zarf. Push ile sese örnek örnek beslenir.</summary>
        internal sealed class FrameFeatures
        {
            public readonly List<float> Flux = new List<float>();
            public readonly List<float> Rms = new List<float>();
            public readonly List<float> Bass = new List<float>();
            /// <summary>G60: orta (150 Hz–2 kHz) ve tiz (2 kHz üstü) bant genliği (kare başına).</summary>
            public readonly List<float> Mid = new List<float>();
            public readonly List<float> High = new List<float>();
            public readonly List<float> Contrast = new List<float>();
            /// <summary>Her 1 ms için ardışık örnek farklarının kareleri toplamı.</summary>
            public readonly List<float> Fine = new List<float>();
            public long TotalSamples;

            private readonly Fft _fft = new Fft(Window);
            private readonly double[] _hann = Fft.HannWindow(Window);
            private readonly double[] _re = new double[Window], _im = new double[Window];
            private readonly double[] _mag = new double[Window / 2];
            private readonly float[] _buf = new float[Window];
            private int _filled;
            private readonly int[] _bandEdge = MakeBandEdges();
            private readonly double[] _prevL = new double[BandCount];
            private bool _havePrev;
            private float _prevSample;
            private double _fineAcc;
            private int _fineCount;
            private static readonly int[] ContrastEdges = { 1, 8, 24, 64, 150, 350, MaxBin };

            private static int[] MakeBandEdges()
            {
                // bin 1..MaxBin arası geometrik (düşük frekanslarda dar, yüksekte geniş): kulak frekansı oransal duyar
                var e = new int[BandCount + 1];
                e[0] = 1;
                for (int b = 1; b <= BandCount; b++)
                {
                    int v = (int)Math.Round(Math.Pow(MaxBin, (double)b / BandCount));
                    e[b] = Math.Max(e[b - 1] + 1, v);
                }
                e[BandCount] = Math.Max(e[BandCount], MaxBin);
                return e;
            }

            public void Push(float[] x, int n)
            {
                for (int i = 0; i < n; i++)
                {
                    float s = x[i];
                    float d = s - _prevSample;
                    _prevSample = s;
                    _fineAcc += d * d;
                    if (++_fineCount == BlockSamples) { Fine.Add((float)_fineAcc); _fineAcc = 0; _fineCount = 0; }

                    _buf[_filled++] = s;
                    if (_filled == Window)
                    {
                        ProcessFrame();
                        Array.Copy(_buf, Hop, _buf, 0, Window - Hop);
                        _filled = Window - Hop;
                    }
                }
                TotalSamples += n;
            }

            private void ProcessFrame()
            {
                double sq = 0;
                for (int k = 0; k < Window; k++)
                {
                    double s = _buf[k];
                    sq += s * s;
                    _re[k] = s * _hann[k];
                    _im[k] = 0;
                }
                Rms.Add((float)Math.Sqrt(sq / Window));
                _fft.Transform(_re, _im);
                // Genlik: tam ölçekli saf sinüs ≈ 1 olsun diye N/4'e böl (Hann ortalaması 0,5)
                const double norm = 1.0 / (Window / 4.0);
                for (int k = 0; k < Window / 2; k++) _mag[k] = Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]) * norm;

                // Spectral flux: her bantta logaritmik genlik, bir önceki kareye göre yalnız ARTIŞLAR toplanır
                double flux = 0;
                for (int b = 0; b < BandCount; b++)
                {
                    double sum = 0;
                    int lo = _bandEdge[b], hi = _bandEdge[b + 1];
                    for (int k = lo; k < hi; k++) sum += _mag[k] * _mag[k];
                    double energy = Math.Sqrt(sum / (hi - lo));
                    double l = Math.Log(1.0 + 100.0 * energy);
                    if (_havePrev && l > _prevL[b]) flux += l - _prevL[b];
                    _prevL[b] = l;
                }
                _havePrev = true;
                Flux.Add((float)flux);

                // Bas enerjisi: 23–140 Hz (bin 1..6)
                double bass = 0;
                for (int k = 1; k <= 6; k++) bass += _mag[k] * _mag[k];
                Bass.Add((float)Math.Sqrt(bass));

                // G60 bant zarfları: bass = bin 1..6 (≤ 140 Hz; yukarıda), mid = 150 Hz–2 kHz, high = 2 kHz üstü (MaxBin'e kadar)
                int midLo = (int)Math.Ceiling(BassMaxHz / (SampleRate / (double)Window));    // 7
                int highLo = (int)Math.Ceiling(MidMaxHz / (SampleRate / (double)Window));    // 86
                double midE = 0, highE = 0;
                for (int k = midLo; k < highLo; k++) midE += _mag[k] * _mag[k];
                for (int k = highLo; k <= MaxBin; k++) highE += _mag[k] * _mag[k];
                Mid.Add((float)Math.Sqrt(midE));
                High.Add((float)Math.Sqrt(highE));

                // Spektral kontrast: 6 frekans grubunda tepe ile çukur arasındaki fark (tonlu/vurmalı sesler yüksek, düz gürültü düşük)
                double contrast = 0;
                for (int g = 0; g < ContrastEdges.Length - 1; g++)
                {
                    double peak = 0, valley = double.MaxValue;
                    for (int k = ContrastEdges[g]; k < ContrastEdges[g + 1]; k++)
                    {
                        if (_mag[k] > peak) peak = _mag[k];
                        if (_mag[k] < valley) valley = _mag[k];
                    }
                    contrast += Math.Log((peak + 1e-4) / (valley + 1e-4));
                }
                Contrast.Add((float)(contrast / (ContrastEdges.Length - 1)));
            }
        }
    }
}
