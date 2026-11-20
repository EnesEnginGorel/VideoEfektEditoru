using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MyProject.Video;
using MyProject.Video.Analysis;

namespace VideoSandbox
{
    /// <summary>
    /// G45: analiz katmanı (FFT, onset, tempo + vuruş ızgarası, sessizlik, ses yüksekliği). Test sesleri C# ile üretilir (belirlenimli WAV; rastgelelik yerine
    /// sabit tohumlu xorshift): tık izi, beyaz gürültü, ton+sessizlik, sinüs, "müzik" (davul + hi-hat + bas).
    /// Bilerek-boz kuralı: her grupta bilinen KÖTÜ girdi kontrolden düşmeli, bilinen İYİ geçmeli.
    /// </summary>
    internal static partial class Program
    {
        private static string _g45;

        private static void StepG45()
        {
            _g45 = Path.Combine(_work, "G45");
            Directory.CreateDirectory(_g45);

            G45Fft();
            G45Clicks();
            G45Downbeats();
            G45Noise();
            G45Silence();
            G45Loudness();
            G45NoAudio();
            G45MusicSpeedMemoryDeterminism();
        }

        // ------------------------------------------------------------------ Sentetik ses üretimi

        private sealed class Xorshift
        {
            private uint _s;
            public Xorshift(uint seed) { _s = seed == 0 ? 2463534242u : seed; }
            /// <summary>-1..1 arası düzgün sayı.</summary>
            public double Next()
            {
                _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5;
                return _s / 2147483648.0 - 1.0;
            }
        }

        /// <summary>16 bit stereo 48 kHz WAV yazar (örnekler -1..1; her iki kanalda aynı).</summary>
        private static void WriteWav(string path, float[] mono)
        {
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int dataBytes = mono.Length * 4;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataBytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(48000); w.Write(48000 * 4); w.Write((short)4); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataBytes);
                foreach (float f in mono)
                {
                    short s = (short)Math.Max(-32768, Math.Min(32767, Math.Round(f * 32767.0)));
                    w.Write(s); w.Write(s);
                }
            }
        }

        /// <summary>
        /// Tık izi: her vuruşta 10 ms'lik geniş bantlı (beyaz gürültü) patlama, doğrusal sönümlü. accentEvery>0 ise her accentEvery'inci tık 2× güçlü
        /// (ilk tık = sayım 0 = güçlü). Gerçek vuruş anları (ms) truth'a yazılır. İlk tık 300 ms'de.
        /// </summary>
        private static float[] ClickTrack(double bpm, double seconds, int accentEvery, List<long> truth)
        {
            var x = new float[(int)(seconds * 48000)];
            var rng = new Xorshift(12345);
            double period = 60000.0 / bpm;
            int index = 0;
            for (double t = 300; t < seconds * 1000 - 100; t += period, index++)
            {
                long ms = (long)Math.Round(t);
                if (truth != null) truth.Add(ms);
                double amp = (accentEvery > 0 && index % accentEvery == 0) ? 0.8 : (accentEvery > 0 ? 0.35 : 0.5);
                int start = (int)Math.Round(t * 48.0);
                for (int i = 0; i < 480 && start + i < x.Length; i++)
                    x[start + i] += (float)(amp * rng.Next() * (1.0 - i / 480.0));
            }
            return x;
        }

        private static float[] WhiteNoise(double seconds, double amp)
        {
            var x = new float[(int)(seconds * 48000)];
            var rng = new Xorshift(777);
            for (int i = 0; i < x.Length; i++) x[i] = (float)(amp * rng.Next());
            return x;
        }

        private static float[] Tone(double seconds, double hz, double dbfs)
        {
            var x = new float[(int)(seconds * 48000)];
            double amp = Math.Pow(10, dbfs / 20.0);
            for (int i = 0; i < x.Length; i++) x[i] = (float)(amp * Math.Sin(2 * Math.PI * hz * i / 48000.0));
            return x;
        }

        /// <summary>"Müzik": her vuruşta bas davul (80→45 Hz süpürme), 2. ve 4. vuruşta zil/trampet (gürültü), vuruş arası hi-hat, sürekli düşük bas.</summary>
        private static float[] Music(double bpm, double seconds)
        {
            var x = new float[(int)(seconds * 48000)];
            var rng = new Xorshift(99);
            double period = 60000.0 / bpm;
            int beat = 0;
            for (double t = 200; t < seconds * 1000 - 400; t += period, beat++)
            {
                int s = (int)Math.Round(t * 48.0);
                for (int i = 0; i < 9600 && s + i < x.Length; i++)   // kick 200 ms
                {
                    double env = Math.Exp(-i / 2400.0);
                    double f = 45 + 35 * Math.Exp(-i / 1200.0);
                    x[s + i] += (float)(0.6 * env * Math.Sin(2 * Math.PI * f * i / 48000.0));
                }
                if (beat % 2 == 1)
                    for (int i = 0; i < 7200 && s + i < x.Length; i++) x[s + i] += (float)(0.3 * Math.Exp(-i / 1800.0) * rng.Next());   // trampet
                int h = s + (int)(period * 24);   // yarım vuruş sonra hi-hat
                for (int i = 0; i < 1200 && h + i < x.Length; i++) x[h + i] += (float)(0.12 * Math.Exp(-i / 300.0) * rng.Next());
            }
            for (int i = 0; i < x.Length; i++) x[i] += (float)(0.06 * Math.Sin(2 * Math.PI * 55.0 * i / 48000.0));
            return x;
        }

        private static string G45Wav(string name, float[] samples)
        {
            string p = Path.Combine(_g45, name + ".wav");
            WriteWav(p, samples);
            return p;
        }

        // ------------------------------------------------------------------ Gruplar

        private static void G45Fft()
        {
            Console.WriteLine("  -- G45 FFT");
            var fft = new Fft(2048);
            var re = new double[2048]; var im = new double[2048];
            int bin = 100;
            for (int i = 0; i < 2048; i++) re[i] = Math.Sin(2 * Math.PI * bin * i / 2048.0);
            fft.Transform(re, im);
            int peak = 0; double peakMag = 0, other = 0;
            for (int k = 0; k < 1024; k++)
            {
                double m = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
                if (m > peakMag) { peakMag = m; peak = k; }
            }
            for (int k = 0; k < 1024; k++) if (Math.Abs(k - bin) > 2) other = Math.Max(other, Math.Sqrt(re[k] * re[k] + im[k] * im[k]));
            Check("G45 FFT: 100. binlik sinüs 100. binde tepe verir, genlik N/2 = 1024 (" + peak + ", " + peakMag.ToString("F1", CultureInfo.InvariantCulture) + ")",
                peak == bin && Math.Abs(peakMag - 1024) < 1e-6 && other < 1e-6);
            Check("bilerek-boz: FFT boyutu 2'nin kuvveti değilse (1000) ArgumentException", Throws<ArgumentException>(() => new Fft(1000)));
            Check("bilerek-boz: yanlış uzunlukta dizi ArgumentException", Throws<ArgumentException>(() => fft.Transform(new double[100], new double[100])));
        }

        private static void G45Clicks()
        {
            Console.WriteLine("  -- G45 tık izi: tempo + vuruş ızgarası");
            foreach (double bpm in new[] { 120.0, 90.0, 150.0 })
            {
                var truth = new List<long>();
                string wav = G45Wav("click" + (int)bpm, ClickTrack(bpm, 30, 0, truth));
                var sw = Stopwatch.StartNew();
                AudioAnalysisResult r = AudioAnalyzer.Analyze(wav);
                sw.Stop();
                int hit = 0;
                long worst = 0;
                foreach (long t in truth)
                {
                    long best = long.MaxValue;
                    foreach (BeatInfo b in r.Beats) best = Math.Min(best, Math.Abs(b.AtMs - t));
                    if (best <= 20) hit++;
                    worst = Math.Max(worst, best == long.MaxValue ? 99999 : best);
                }
                double frac = truth.Count == 0 ? 0 : hit / (double)truth.Count;
                Console.WriteLine("    " + bpm + " BPM: bulunan " + r.Bpm.ToString("F1", CultureInfo.InvariantCulture) + ", güven " + r.Confidence.ToString("F2", CultureInfo.InvariantCulture)
                    + ", onset " + r.Onsets.Count + ", vuruş " + r.Beats.Count + "/" + truth.Count + ", ±20 ms içinde %" + (frac * 100).ToString("F0", CultureInfo.InvariantCulture)
                    + ", en kötü sapma " + worst + " ms, " + sw.ElapsedMilliseconds + " ms");
                Check("G45 " + bpm + " BPM tık izi: bpm ±1 (" + r.Bpm.ToString("F1", CultureInfo.InvariantCulture) + ")", Math.Abs(r.Bpm - bpm) <= 1.0);
                Check("G45 " + bpm + " BPM: vuruşların %95'i gerçeğe ±20 ms (%" + (frac * 100).ToString("F0", CultureInfo.InvariantCulture) + ")", frac >= 0.95);
                if (bpm == 120.0)
                {
                    Check("G45 120 BPM: güven ≥ 0,7 (" + r.Confidence.ToString("F2", CultureInfo.InvariantCulture) + ")", r.Confidence >= 0.7);
                    Check("G45 120 BPM: uyarı yok (güven yeterli)", r.Warnings.Count == 0, string.Join(" | ", r.Warnings));
                    Console.WriteLine("    düz tık izi şiddet aralığı: " + r.Beats.Min(b => b.Strength).ToString("F3", CultureInfo.InvariantCulture) + " – " + r.Beats.Max(b => b.Strength).ToString("F3", CultureInfo.InvariantCulture));
                    Check("G45 vuruş şiddetleri 0–1 arası, düz tık izinde (gürültü patlamaları birbirinden %30 farklı olsa da) en çok 2 accent", r.Beats.All(b => b.Strength >= 0 && b.Strength <= 1) && r.Beats.Count(b => b.Accent) <= 2,
                        "accent: " + r.Beats.Count(b => b.Accent));
                    // bilerek-boz: yanlış gerçekle kıyas düşmeli (kontrolün kendisi sınanır)
                    Check("bilerek-boz: 120 BPM izine 100 BPM demek ±1 sınamasından DÜŞER", !(Math.Abs(r.Bpm - 100.0) <= 1.0));
                    Check("bilerek-boz: vuruş zamanları 250 ms kaydırılırsa ±20 ms isabeti %95'in altına DÜŞER",
                        truth.Count(t => r.Beats.Any(b => Math.Abs(b.AtMs - (t + 250)) <= 20)) / (double)truth.Count < 0.95);
                }
            }
        }

        private static void G45Downbeats()
        {
            Console.WriteLine("  -- G45 downbeat (her 4. tık 2× güçlü)");
            var truth = new List<long>();
            string wav = G45Wav("click_accent4", ClickTrack(120, 30, 4, truth));
            AudioAnalysisResult r = AudioAnalyzer.Analyze(wav);
            int strongTruth = 0, correct = 0;
            for (int i = 0; i < truth.Count; i += 4)
            {
                strongTruth++;
                BeatInfo near = r.Beats.OrderBy(b => Math.Abs(b.AtMs - truth[i])).FirstOrDefault();
                if (near != null && Math.Abs(near.AtMs - truth[i]) <= 30 && near.Downbeat) correct++;
            }
            int downbeats = r.Beats.Count(b => b.Downbeat);
            double frac = strongTruth == 0 ? 0 : correct / (double)strongTruth;
            Console.WriteLine("    downbeat: " + downbeats + " işaretli, güçlü tıkların " + correct + "/" + strongTruth + "'i downbeat; accent " + r.Beats.Count(b => b.Accent));
            Check("G45 downbeat'ler güçlü tıklara denk (≥ %90: %" + (frac * 100).ToString("F0", CultureInfo.InvariantCulture) + ")", frac >= 0.9);
            Check("G45 downbeat sayısı ≈ vuruşların dörtte biri", Math.Abs(downbeats - r.Beats.Count / 4.0) <= 2, downbeats + " / " + r.Beats.Count);
            // bilerek-boz: güçlü tık değil, ondan 1 sonraki tıkla kıyas yapan kontrol düşmeli
            int wrong = 0;
            for (int i = 1; i < truth.Count; i += 4)
            {
                BeatInfo near = r.Beats.OrderBy(b => Math.Abs(b.AtMs - truth[i])).FirstOrDefault();
                if (near != null && Math.Abs(near.AtMs - truth[i]) <= 30 && near.Downbeat) wrong++;
            }
            Check("bilerek-boz: zayıf tıklar (güçlüden bir sonraki) downbeat DEĞİL (" + wrong + " yanlış)", wrong == 0);
            // MarkAccents saf kontrol: bir tane belirgin güçlü vuruş accent olur, eşitler olmaz
            var flat = Enumerable.Range(0, 20).Select(i => new BeatInfo { AtMs = i * 500, Strength = 0.5 }).ToList();
            var spike = Enumerable.Range(0, 20).Select(i => new BeatInfo { AtMs = i * 500, Strength = i == 7 ? 0.95 : 0.5 }).ToList();
            AudioAnalyzer.MarkAccents(flat); AudioAnalyzer.MarkAccents(spike);
            Check("G45 accent: bir güçlü vuruş accent, hepsi eşitse hiçbiri (en güçlü %10 + ortanca üstü şartı)",
                spike.Count(b => b.Accent) == 2 - 1 && spike[7].Accent && flat.Count(b => b.Accent) == 0, "spike " + spike.Count(b => b.Accent) + ", flat " + flat.Count(b => b.Accent));
        }

        private static void G45Noise()
        {
            Console.WriteLine("  -- G45 beyaz gürültü (vuruşsuz) → düşük güven");
            string wav = G45Wav("noise", WhiteNoise(30, 0.2));
            AudioAnalysisResult r = AudioAnalyzer.Analyze(wav);
            Console.WriteLine("    gürültü: bpm " + r.Bpm.ToString("F1", CultureInfo.InvariantCulture) + ", güven " + r.Confidence.ToString("F2", CultureInfo.InvariantCulture)
                + ", onset " + r.Onsets.Count + ", uyarı: " + string.Join(" | ", r.Warnings));
            Check("G45 beyaz gürültü: güven ≤ 0,3 (" + r.Confidence.ToString("F2", CultureInfo.InvariantCulture) + ")", r.Confidence <= 0.3);
            Check("G45 beyaz gürültü: uyarı metni var", r.Warnings.Count > 0);
            // bilerek-boz: düzenli tık izi AYNI eşikten düşmeli (güven > 0,3 ve uyarısız)
            AudioAnalysisResult clicks = AudioAnalyzer.Analyze(Path.Combine(_g45, "click120.wav"));
            Check("bilerek-boz: tık izi gürültü eşiğini AŞAR (güven " + clicks.Confidence.ToString("F2", CultureInfo.InvariantCulture) + " > 0,3, uyarı yok)", clicks.Confidence > 0.3 && clicks.Warnings.Count == 0);
        }

        private static void G45Silence()
        {
            Console.WriteLine("  -- G45 sessizlik");
            var x = new List<float>();
            x.AddRange(Tone(3, 440, -20)); x.AddRange(new float[2 * 48000]); x.AddRange(Tone(3, 440, -20));
            string wav = G45Wav("tone_gap_tone", x.ToArray());
            List<SilenceSpan> s = SilenceDetector.Detect(wav);
            Console.WriteLine("    sessizlikler: " + string.Join("; ", s.Select(v => "[" + v.StartMs + ", " + v.EndMs + "]")));
            Check("G45 3 sn ton + 2 sn sessizlik + 3 sn ton → tek aralık [3000±50, 5000±50]",
                s.Count == 1 && Math.Abs(s[0].StartMs - 3000) <= 50 && Math.Abs(s[0].EndMs - 5000) <= 50);
            // sessizlikle biten dosya: son aralık kapanır
            var y = new List<float>(); y.AddRange(Tone(2, 440, -20)); y.AddRange(new float[2 * 48000]);
            List<SilenceSpan> tail = SilenceDetector.Detect(G45Wav("tone_then_silence", y.ToArray()));
            Check("G45 sessizlikle biten dosyada son aralık dosya sonuna kadar kapanır", tail.Count == 1 && Math.Abs(tail[0].StartMs - 2000) <= 50 && Math.Abs(tail[0].EndMs - 4000) <= 60,
                string.Join("; ", tail.Select(v => v.StartMs + "-" + v.EndMs)));
            // seçenek: 3 sn eşik 2 sn aralığı yakalamamalı
            Check("G45 en kısa süre 3000 ms verilince 2 sn'lik sessizlik listelenmez", SilenceDetector.Detect(wav, -35, 3000).Count == 0);
            // bilerek-boz
            Check("bilerek-boz: kesintisiz ton → sessizlik yok", SilenceDetector.Detect(G45Wav("tone8", Tone(8, 440, -20))).Count == 0);
            Check("bilerek-boz: geçersiz eşik (+5 dB) ArgumentException", Throws<ArgumentException>(() => SilenceDetector.Detect(wav, 5, 400)));
            Check("bilerek-boz: geçersiz en kısa süre (10 ms) ArgumentException", Throws<ArgumentException>(() => SilenceDetector.Detect(wav, -35, 10)));
            Check("bilerek-boz: olmayan dosya FileNotFoundException", Throws<FileNotFoundException>(() => SilenceDetector.Detect(Path.Combine(_g45, "yok.wav"))));
        }

        private static void G45Loudness()
        {
            Console.WriteLine("  -- G45 ses yüksekliği (ebur128)");
            string wav = G45Wav("sine1k_m20", Tone(10, 1000, -20));
            LoudnessResult r = LoudnessMeter.Measure(wav);
            // Gerçek değer: ffmpeg'in kendi çıktısı (Summary'deki I: ve Peak:) — ayrıştırmamız aynı sayıyı vermeli
            string text = FfmpegText("-hide_banner -i " + Q(wav) + " -af ebur128=peak=true -f null -");
            double refI = ParseSummary(text, "I:", "LUFS"), refPeak = ParseSummary(text, "Peak:", "dBFS");
            Console.WriteLine("    ölçülen: I " + r.IntegratedLufs.ToString("F1", CultureInfo.InvariantCulture) + " LUFS, LRA " + r.Lra.ToString("F1", CultureInfo.InvariantCulture)
                + ", tepe " + r.TruePeakDbtp.ToString("F1", CultureInfo.InvariantCulture) + " dBTP; ffmpeg: I " + refI.ToString("F1", CultureInfo.InvariantCulture) + ", Peak " + refPeak.ToString("F1", CultureInfo.InvariantCulture)
                + "; seri " + r.ShortTerm.Count + " nokta");
            Check("G45 entegre LUFS ffmpeg ebur128'in kendi değeriyle aynı (±0,1)", Math.Abs(r.IntegratedLufs - refI) <= 0.1);
            Check("G45 gerçek tepe ≈ -20 dBTP (±0,5): " + r.TruePeakDbtp.ToString("F1", CultureInfo.InvariantCulture), Math.Abs(r.TruePeakDbtp - (-20.0)) <= 0.5);
            Check("G45 kısa dönem seri ~1 sn adımlı (10 sn → 9–10 nokta, atMs 1000'in katı)", r.ShortTerm.Count >= 9 && r.ShortTerm.Count <= 10 && r.ShortTerm.All(p => p.AtMs % 1000 == 0),
                r.ShortTerm.Count.ToString());
            Check("G45 sabit sinüste LRA ≈ 0", r.Lra <= 0.5);
            LoudnessResult quiet = LoudnessMeter.Measure(G45Wav("sine1k_m40", Tone(10, 1000, -40)));
            Check("bilerek-boz: 20 dB daha sessiz sinüs ~20 LU daha düşük ölçülür (" + quiet.IntegratedLufs.ToString("F1", CultureInfo.InvariantCulture) + " vs " + r.IntegratedLufs.ToString("F1", CultureInfo.InvariantCulture) + ")",
                Math.Abs((r.IntegratedLufs - quiet.IntegratedLufs) - 20.0) <= 0.5);
            Check("bilerek-boz: yanlış beklenen değer (-14 LUFS) ±0,1 sınamasından DÜŞER", !(Math.Abs(r.IntegratedLufs - (-14.0)) <= 0.1));
            LoudnessResult loud = LoudnessMeter.Measure(G45Wav("sine1k_m1", Tone(5, 1000, -0.5)));
            Check("G45 -0,5 dBFS sinüsün gerçek tepesi > -1 dBTP (uyarı eşiği aşılır: " + loud.TruePeakDbtp.ToString("F1", CultureInfo.InvariantCulture) + ")", loud.TruePeakDbtp > -1.0);
            Check("bilerek-boz: olmayan dosya FileNotFoundException", Throws<FileNotFoundException>(() => LoudnessMeter.Measure(Path.Combine(_g45, "yok.wav"))));
        }

        private static double ParseSummary(string text, string key, string unit)
        {
            int summary = text.LastIndexOf("Summary:", StringComparison.Ordinal);
            foreach (string raw in text.Substring(summary).Split('\n'))
            {
                string line = raw.Trim();
                if (!line.StartsWith(key, StringComparison.Ordinal)) continue;
                string v = line.Substring(key.Length).Replace(unit, "").Trim();
                return double.Parse(v, CultureInfo.InvariantCulture);
            }
            return double.NaN;
        }

        private static void G45NoAudio()
        {
            Console.WriteLine("  -- G45 ses izi yok (hata değil, anlaşılır sonuç)");
            string mute = Path.Combine(_g45, "sessiz_video.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=320x180:rate=15 -t 2 -c:v libx264 -pix_fmt yuv420p -an " + Q(mute));
            AudioAnalysisResult r = AudioAnalyzer.Analyze(mute);
            Check("G45 ses izsiz video: HasAudio=false, istisna yok, vuruş yok", !r.HasAudio && r.Beats.Count == 0 && r.Onsets.Count == 0);
            Check("G45 ses izsiz video: sessizlik listesi boş, ses yüksekliği null", SilenceDetector.Detect(mute).Count == 0 && LoudnessMeter.Measure(mute) == null);
            Check("bilerek-boz: sesli dosya HasAudio=true", AudioAnalyzer.Analyze(Path.Combine(_g45, "click120.wav")).HasAudio);
        }

        private static void G45MusicSpeedMemoryDeterminism()
        {
            Console.WriteLine("  -- G45 3 dk müzik: hız, bellek, belirlenimlilik");
            string wav = G45Wav("music128_3min", Music(128, 180));
            var sw = Stopwatch.StartNew();
            AudioAnalysisResult a = AudioAnalyzer.Analyze(wav);
            sw.Stop();
            long ms = sw.ElapsedMilliseconds;
            Console.WriteLine("    müzik 128 BPM: bulunan " + a.Bpm.ToString("F1", CultureInfo.InvariantCulture) + ", güven " + a.Confidence.ToString("F2", CultureInfo.InvariantCulture)
                + ", onset " + a.Onsets.Count + ", vuruş " + a.Beats.Count + ", accent " + a.Beats.Count(b => b.Accent) + ", " + ms + " ms (paralel yükte olabilir)");
            Check("G45 müzik: bpm 128 ±1 (" + a.Bpm.ToString("F1", CultureInfo.InvariantCulture) + ")", Math.Abs(a.Bpm - 128.0) <= 1.0);
            Check("G45 müzik: güven ≥ 0,5 (" + a.Confidence.ToString("F2", CultureInfo.InvariantCulture) + ")", a.Confidence >= 0.5);
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            if (strict) Check("G45 3 dk müzik analizi ≤ 15 sn (" + ms + " ms)", ms <= 15000);
            else Console.WriteLine("  BİLGİ  3 dk müzik analizi " + ms + " ms (hedef ≤ 15000; kapı yalnız VFX_PERF_STRICT=1)");

            AudioAnalysisResult again = AudioAnalyzer.Analyze(wav);
            Check("G45 belirlenimli: aynı dosya iki kez → aynı onset/vuruş/bpm/güven", Digest(a) == Digest(again));
            Check("bilerek-boz: farklı dosyanın özeti farklıdır", Digest(a) != Digest(AudioAnalyzer.Analyze(Path.Combine(_g45, "click120.wav"))));

            // Bellek: 9 dk (3 dk × 3) ses; tepe çalışma kümesi kaba üst sınırın altında kalmalı (dosya boyutuna orantılı ayırma yok)
            string nine = Path.Combine(_g45, "music128_9min.wav");
            Ffmpeg("-y -stream_loop 2 -i " + Q(wav) + " -c copy " + Q(nine));
            long before = Process.GetCurrentProcess().PeakWorkingSet64;
            var sw2 = Stopwatch.StartNew();
            AudioAnalysisResult c = AudioAnalyzer.Analyze(nine);
            sw2.Stop();
            Process.GetCurrentProcess().Refresh();
            long peakMb = Process.GetCurrentProcess().PeakWorkingSet64 / (1024 * 1024);
            Console.WriteLine("    9 dk müzik: " + sw2.ElapsedMilliseconds + " ms, tepe çalışma kümesi " + peakMb + " MB (önceki " + before / (1024 * 1024) + " MB), vuruş " + c.Beats.Count);
            Check("G45 9 dk müzik: tepe bellek ≤ 200 MB (" + peakMb + " MB)", peakMb <= 200);
            Check("G45 9 dk müzik: süre ≈ 540 sn, bpm 128 ±1", Math.Abs(c.DurationMs - 540000) <= 200 && Math.Abs(c.Bpm - 128.0) <= 1.0, c.DurationMs + " ms, " + c.Bpm);
        }

        private static string Digest(AudioAnalysisResult r)
        {
            var sb = new StringBuilder();
            sb.Append(r.Bpm.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(r.Confidence.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(r.DurationMs);
            foreach (OnsetInfo o in r.Onsets) sb.Append(';').Append(o.AtMs).Append(':').Append(o.Strength.ToString("R", CultureInfo.InvariantCulture));
            foreach (BeatInfo b in r.Beats) sb.Append(';').Append(b.AtMs).Append(':').Append(b.Strength.ToString("R", CultureInfo.InvariantCulture)).Append(b.Downbeat ? "D" : "").Append(b.Accent ? "A" : "");
            return sb.ToString();
        }
    }
}
