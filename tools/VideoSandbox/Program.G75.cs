using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MyProject.Video;
using MyProject.Video.Analysis;
using SharedTools;

namespace VideoSandbox
{
    /// <summary>
    /// G75: sessizlik + LUFS artık saf C#. Kanıt: aynı dosyalarda ffmpeg referansıyla (FfmpegSilenceReference / FfmpegLoudnessReference) karşılaştırma.
    /// Test sesleri kodla üretilir (sinüs, pembe gürültü, konuşma benzeri, tek kanallı, sessiz biten, SynthMusic) → %TEMP%\VideoSandbox\G75.
    /// </summary>
    internal static partial class Program
    {
        private static string _g75;
        private static readonly CultureInfo G75Inv = CultureInfo.InvariantCulture;

        // Ölçülen en kötü sapmalar (saf C# − ffmpeg): rapora yazılır
        private static double _g75WorstI, _g75WorstLra, _g75WorstPeak, _g75WorstSeries, _g75WorstSpan;

        private sealed class G75Audio
        {
            public string Name;
            public float[] L, R;      // R == null → mono kaynak (her iki kanala kopyalanır)
            public string Path;
        }

        private static void StepG75()
        {
            _g75 = Path.Combine(_work, "G75");
            Directory.CreateDirectory(_g75);

            var sine = G75Make("sine1k_m20", Tone(10, 1000, -20), null, true);
            var pink = G75Make("pink_m23", G75ScaleToLufs(G75Pink(20, 4242), -23.0), null, true);
            var speech = G75Make("speech", G75Speech(), null, true);
            float[] leftOnly = Tone(10, 1000, -20);
            var left = G75Make("sol_kanal_sinus", leftOnly, new float[leftOnly.Length], false);
            var tail = G75Make("sessiz_biten", G75Concat(Tone(3, 440, -20), new float[2 * 48000]), null, true);
            SynthTrack n124 = SynthMusic.Create("net_124"), drop = SynthMusic.Create("drop_150");
            var music1 = G75Make("net_124", n124.Samples, null, true);
            var music2 = G75Make("drop_150", drop.Samples, null, true);
            var all = new List<G75Audio> { sine, pink, speech, left, tail, music1, music2 };

            // mp4 (AAC): sıkıştırılmış kapta da aynı yol. −6 dB: AAC kod çözme 0 dBFS'i aşan taşmalar üretir; AudioReader 16 bit tamsayı verdiği için
            // o taşmalar kırpılır (bilinen sınır, raporda) → tepe karşılaştırması taşmasız seviyede yapılır.
            string mp4 = Path.Combine(_g75, "speech.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=160x90:rate=10 -i " + Q(speech.Path) + " -shortest -c:v libx264 -pix_fmt yuv420p -af volume=-6dB -c:a aac -b:a 192k " + Q(mp4));
            all.Add(new G75Audio { Name = "speech_mp4", Path = mp4 });
            // mono dosya (ffmpeg −3 dB ile iki kanala yayar; toplam enerji korunur)
            string mono = Path.Combine(_g75, "sinus_mono.wav");
            Ffmpeg("-y -i " + Q(sine.Path) + " -ac 1 " + Q(mono));
            all.Add(new G75Audio { Name = "sinus_mono", Path = mono });

            G75Silence(all);
            G75Lufs(all, pink, sine, left, mono);
            G75Series(all);
            G75Determinism(speech, pink);
            G75Speed();
            G75Sabotage(pink, speech);
            G75NoFfmpegFilter();
        }

        // ------------------------------------------------------------------ Üretim

        private static G75Audio G75Make(string name, float[] l, float[] r, bool dualMono)
        {
            string p = Path.Combine(_g75, name + ".wav");
            G75WriteWav(p, l, dualMono ? l : r);
            return new G75Audio { Name = name, L = l, R = dualMono ? l : r, Path = p };
        }

        private static void G75WriteWav(string path, float[] l, float[] r)
        {
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int dataBytes = l.Length * 4;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataBytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(48000); w.Write(48000 * 4); w.Write((short)4); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataBytes);
                for (int i = 0; i < l.Length; i++)
                {
                    w.Write((short)Math.Max(-32768, Math.Min(32767, Math.Round(l[i] * 32767.0))));
                    w.Write((short)Math.Max(-32768, Math.Min(32767, Math.Round(r[i] * 32767.0))));
                }
            }
        }

        private static float[] G75Concat(params float[][] parts)
        {
            var x = new List<float>();
            foreach (float[] p in parts) x.AddRange(p);
            return x.ToArray();
        }

        /// <summary>Pembe gürültü (Paul Kellet süzgeci): her oktavda eşit enerji — bas ağırlıklı, bu yüzden K-ağırlıklama farkı belirgin.</summary>
        private static float[] G75Pink(double seconds, uint seed)
        {
            var x = new float[(int)(seconds * 48000)];
            var rng = new Xorshift(seed);
            double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double white = rng.Next();
                b0 = 0.99886 * b0 + white * 0.0555179; b1 = 0.99332 * b1 + white * 0.0750759; b2 = 0.96900 * b2 + white * 0.1538520;
                b3 = 0.86650 * b3 + white * 0.3104856; b4 = 0.55000 * b4 + white * 0.5329522; b5 = -0.7616 * b5 - white * 0.0168980;
                double pink = b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362;
                b6 = white * 0.115926;
                x[i] = (float)(pink * 0.1);
            }
            return x;
        }

        /// <summary>Genliği, bizim ölçerimizle istenen entegre LUFS'a gelecek şekilde ayarlar (ffmpeg ile ayrıca karşılaştırılır).</summary>
        private static float[] G75ScaleToLufs(float[] x, double targetLufs)
        {
            var m = new EbuR128Meter(48000, 2);
            m.Push(G75Interleave(x, x), x.Length);
            double gain = Math.Pow(10.0, (targetLufs - m.Finish().IntegratedLufs) / 20.0);
            var y = new float[x.Length];
            for (int i = 0; i < x.Length; i++) y[i] = (float)(x[i] * gain);
            return y;
        }

        private static float[] G75Interleave(float[] l, float[] r)
        {
            var z = new float[l.Length * 2];
            for (int i = 0; i < l.Length; i++) { z[2 * i] = l[i]; z[2 * i + 1] = r[i]; }
            return z;
        }

        /// <summary>
        /// Konuşma benzeri: ses / sessizlik dönüşümlü. Boşluklar bilerek farklı: tam sıfır, −45 dB fon gürültüsü, −30 dB fon gürültüsü
        /// (eşik −35'te sessizlik sayılmaz, −25'te sayılır), kısa 0,3 sn boşluk, sonda uzun sessizlik.
        /// </summary>
        private static float[] G75Speech()
        {
            var pinkVoice = G75Pink(40, 99);
            int pv = 0;
            Func<double, float[]> voice = sec =>
            {
                var v = new float[(int)(sec * 48000)];
                for (int i = 0; i < v.Length; i++)
                {
                    double env = 0.55 + 0.45 * Math.Sin(2 * Math.PI * 3.7 * i / 48000.0);   // hece ritmi
                    v[i] = (float)(pinkVoice[pv++] * env * 2.5);
                }
                return v;
            };
            var rng = new Xorshift(31337);
            Func<double, double, float[]> noise = (sec, db) =>
            {
                var v = new float[(int)(sec * 48000)];
                double amp = Math.Pow(10.0, db / 20.0);
                for (int i = 0; i < v.Length; i++) v[i] = (float)(amp * rng.Next());
                return v;
            };
            return G75Concat(voice(2.0), new float[(int)(0.8 * 48000)], voice(1.5), new float[(int)(0.3 * 48000)], voice(3.0),
                noise(1.2, -45), voice(2.0), noise(1.0, -30), voice(1.5), new float[(int)(2.5 * 48000)]);
        }

        // ------------------------------------------------------------------ Kontroller

        private static void G75Silence(List<G75Audio> all)
        {
            Console.WriteLine("  -- G75 1. sessizlik: saf C# ≈ ffmpeg silencedetect");
            double[] thresholds = { -35, -50 };
            long[] mins = { 200, 400, 1000 };
            foreach (G75Audio a in all)
            {
                int combos = 0, bad = 0; string firstBad = null; int spanCount = 0;
                foreach (double th in thresholds)
                    foreach (long min in mins)
                    {
                        combos++;
                        List<SilenceSpan> mine = SilenceDetector.Detect(a.Path, th, min);
                        List<SilenceSpan> theirs = FfmpegSilenceReference.Detect(a.Path, th, min);
                        spanCount += mine.Count;
                        string tag = th.ToString("0", G75Inv) + " dB/" + min + " ms";
                        if (mine.Count != theirs.Count)
                        {
                            bad++; if (firstBad == null) firstBad = tag + " sayı " + mine.Count + " ≠ " + theirs.Count + " [" + G75Spans(mine) + "] vs [" + G75Spans(theirs) + "]";
                            continue;
                        }
                        for (int i = 0; i < mine.Count; i++)
                        {
                            double d = Math.Max(Math.Abs(mine[i].StartMs - theirs[i].StartMs), Math.Abs(mine[i].EndMs - theirs[i].EndMs));
                            _g75WorstSpan = Math.Max(_g75WorstSpan, d);
                            if (d > 25) { bad++; if (firstBad == null) firstBad = tag + " aralık " + i + " fark " + d + " ms [" + G75Spans(mine) + "] vs [" + G75Spans(theirs) + "]"; break; }
                        }
                    }
                Check("G75 sessizlik " + a.Name + ": 6 ayarda (eşik −35/−50 × en kısa 200/400/1000) aralık sayısı aynı, uçlar ±25 ms (" + spanCount + " aralık)", bad == 0, firstBad);
            }
            // Bilinen doğru cevap (ffmpeg'den bağımsız): konuşma dosyasında −35/400 → 3 sessizlik (0,8 sn, −45 dB'lik 1,2 sn, sondaki 2,5 sn)
            List<SilenceSpan> sp = SilenceDetector.Detect(all[2].Path, -35, 400);
            Check("G75 konuşma dosyası −35 dB/400 ms: tam 3 sessizlik, ilki [2000, 2800] ±25", sp.Count == 3 && Math.Abs(sp[0].StartMs - 2000) <= 25 && Math.Abs(sp[0].EndMs - 2800) <= 25, G75Spans(sp));
            Check("G75 yalnız sol kanalda ses olan dosyada sessizlik YOK (tüm kanallar sessiz olmalı)", SilenceDetector.Detect(all[3].Path, -35, 400).Count == 0);
            List<SilenceSpan> tl = SilenceDetector.Detect(all[4].Path, -35, 400, 5000);
            Check("G75 sessizlikle biten dosya: son aralık durationHint'e (5000) kapanır", tl.Count == 1 && tl[0].EndMs == 5000 && Math.Abs(tl[0].StartMs - 3000) <= 25, G75Spans(tl));
            Console.WriteLine("    sessizlik en kötü uç farkı: " + _g75WorstSpan.ToString("0", G75Inv) + " ms");
        }

        private static string G75Spans(List<SilenceSpan> s)
        {
            return string.Join(" ", s.Select(v => v.StartMs + "-" + v.EndMs));
        }

        private static void G75Lufs(List<G75Audio> all, G75Audio pink, G75Audio sine, G75Audio left, string monoPath)
        {
            Console.WriteLine("  -- G75 2. LUFS: saf C# ≈ ffmpeg ebur128 (entegre ±0,3 LU, LRA ±1,0 LU, gerçek tepe ±0,5 dB)");
            foreach (G75Audio a in all)
            {
                LoudnessResult m = LoudnessMeter.Measure(a.Path), f = FfmpegLoudnessReference.Measure(a.Path);
                double dI = m.IntegratedLufs - f.IntegratedLufs, dL = m.Lra - f.Lra, dP = m.TruePeakDbtp - f.TruePeakDbtp;
                _g75WorstI = Math.Max(_g75WorstI, Math.Abs(dI)); _g75WorstLra = Math.Max(_g75WorstLra, Math.Abs(dL)); _g75WorstPeak = Math.Max(_g75WorstPeak, Math.Abs(dP));
                Console.WriteLine("    " + a.Name.PadRight(16) + " saf C#: I " + m.IntegratedLufs.ToString("F1", G75Inv) + " LRA " + m.Lra.ToString("F1", G75Inv) + " tepe " + m.TruePeakDbtp.ToString("F1", G75Inv)
                    + " | ffmpeg: I " + f.IntegratedLufs.ToString("F1", G75Inv) + " LRA " + f.Lra.ToString("F1", G75Inv) + " tepe " + f.TruePeakDbtp.ToString("F1", G75Inv)
                    + " | fark I " + dI.ToString("+0.0;-0.0;0.0", G75Inv) + " LRA " + dL.ToString("+0.0;-0.0;0.0", G75Inv) + " tepe " + dP.ToString("+0.0;-0.0;0.0", G75Inv));
                Check("G75 LUFS " + a.Name + ": entegre ±0,3, LRA ±1,0, tepe ±0,5", Math.Abs(dI) <= 0.3 && Math.Abs(dL) <= 1.0 && Math.Abs(dP) <= 0.5,
                    "ΔI " + dI.ToString("F2", G75Inv) + " ΔLRA " + dL.ToString("F2", G75Inv) + " Δtepe " + dP.ToString("F2", G75Inv));
            }
            // Standardın kendi doğrulama sinyali: BS.1770'te "1 kHz (997 Hz), TEK kanalda −20 dBFS sinüs = −23,0 LUFS".
            // Neden: tek kanalın enerjisi toplanır (A²/2 = 0,005 → 10·log10 = −23,01) ve 1 kHz'de K-ağırlıklama ≈ +0,7 dB ile −0,691 sabiti birbirini götürür.
            LoudnessResult l = LoudnessMeter.Measure(left.Path), mo = LoudnessMeter.Measure(monoPath), both = LoudnessMeter.Measure(sine.Path);
            Check("G75 standart doğrulama sinyali: 1 kHz −20 dBFS yalnız sol kanalda = −23,0 LUFS ±0,2 (" + l.IntegratedLufs.ToString("F1", G75Inv) + ")", Math.Abs(l.IntegratedLufs - (-23.0)) <= 0.2);
            Check("G75 aynı sinyal MONO dosyada da −23,0 ±0,2 (mono → stereo −3 dB'lik yayılımda toplam enerji korunur: " + mo.IntegratedLufs.ToString("F1", G75Inv) + ")", Math.Abs(mo.IntegratedLufs - (-23.0)) <= 0.2);
            Check("G75 iki kanalda da −20 dBFS sinüs ≈ −20,0 LUFS ±0,2 (iki kanal toplanır: +3 LU; " + both.IntegratedLufs.ToString("F1", G75Inv) + ")", Math.Abs(both.IntegratedLufs - (-20.0)) <= 0.2);
            LoudnessResult pk = LoudnessMeter.Measure(pink.Path);
            Check("G75 −23 LUFS'a ayarlı pembe gürültü ≈ −23,0 ±0,3 (" + pk.IntegratedLufs.ToString("F1", G75Inv) + ")", Math.Abs(pk.IntegratedLufs - (-23.0)) <= 0.3);
            Console.WriteLine("    LUFS en kötü sapma: I " + _g75WorstI.ToString("F2", G75Inv) + " LU, LRA " + _g75WorstLra.ToString("F2", G75Inv) + " LU, tepe " + _g75WorstPeak.ToString("F2", G75Inv) + " dB");
        }

        private static void G75Series(List<G75Audio> all)
        {
            Console.WriteLine("  -- G75 3. anlık (momentary) seri: nokta sayısı aynı, değerler ±0,5 LU");
            foreach (G75Audio a in all)
            {
                LoudnessResult m = LoudnessMeter.Measure(a.Path), f = FfmpegLoudnessReference.Measure(a.Path);
                double worst = 0; int countDiff = m.ShortTerm.Count - f.ShortTerm.Count; string at = "";
                int n = Math.Min(m.ShortTerm.Count, f.ShortTerm.Count);
                for (int i = 0; i < n; i++)
                {
                    // ffmpeg −∞ → −120 tabanı; ikisi de tabanda ise fark 0. Tabanla gerçek değer arası fark sapma sayılmaz sadece değer < −70 ise (kapı altı, ölçü anlamsız)
                    double d = Math.Abs(m.ShortTerm[i].Lufs - f.ShortTerm[i].Lufs);
                    if (m.ShortTerm[i].Lufs < -70 && f.ShortTerm[i].Lufs < -70) d = 0;
                    if (m.ShortTerm[i].AtMs != f.ShortTerm[i].AtMs) d = 99;
                    if (d > worst) { worst = d; at = m.ShortTerm[i].AtMs + " ms: " + m.ShortTerm[i].Lufs.ToString("F1", G75Inv) + " vs " + f.ShortTerm[i].Lufs.ToString("F1", G75Inv); }
                }
                _g75WorstSeries = Math.Max(_g75WorstSeries, worst);
                Check("G75 seri " + a.Name + ": " + m.ShortTerm.Count + " nokta (ffmpeg " + f.ShortTerm.Count + "), en kötü fark " + worst.ToString("F2", G75Inv) + " LU", countDiff == 0 && worst <= 0.5, at);
            }
        }

        private static void G75Determinism(G75Audio speech, G75Audio pink)
        {
            Console.WriteLine("  -- G75 4. belirlenimlilik");
            string a1 = G75Dump(LoudnessMeter.Measure(speech.Path)), a2 = G75Dump(LoudnessMeter.Measure(speech.Path));
            string b1 = G75Dump(LoudnessMeter.Measure(pink.Path)), b2 = G75Dump(LoudnessMeter.Measure(pink.Path));
            Check("G75 aynı dosya iki kez → LUFS sonucu bayt bayt aynı", a1 == a2 && b1 == b2);
            string s1 = G75Spans(SilenceDetector.Detect(speech.Path)), s2 = G75Spans(SilenceDetector.Detect(speech.Path));
            Check("G75 aynı dosya iki kez → sessizlik listesi aynı", s1 == s2 && s1.Length > 0);
        }

        private static string G75Dump(LoudnessResult r)
        {
            return r.IntegratedLufs.ToString("R", G75Inv) + "|" + r.Lra.ToString("R", G75Inv) + "|" + r.TruePeakDbtp.ToString("R", G75Inv) + "|" + string.Join(",", r.ShortTerm.Select(p => p.AtMs + ":" + p.Lufs.ToString("R", G75Inv)));
        }

        private static void G75Speed()
        {
            Console.WriteLine("  -- G75 5. hız (BİLGİ)");
            var x = G75Pink(60, 5);
            string p = Path.Combine(_g75, "hiz_60sn.wav");
            G75WriteWav(p, x, x);
            var sw = Stopwatch.StartNew(); SilenceDetector.Detect(p); LoudnessMeter.Measure(p); double mine = sw.Elapsed.TotalSeconds;
            sw.Restart(); FfmpegSilenceReference.Detect(p); FfmpegLoudnessReference.Measure(p); double theirs = sw.Elapsed.TotalSeconds;
            Console.WriteLine("    BİLGİ: 60 sn stereo ses, sessizlik + LUFS: saf C# " + mine.ToString("F2", G75Inv) + " sn (ffmpeg ses çözme dahil) | ffmpeg süzgeçleri " + theirs.ToString("F2", G75Inv) + " sn");
            // Yalnız ölçüm kodu (çözme hariç): bellekteki diziye
            var il = G75Interleave(x, x);
            sw.Restart(); var m = new EbuR128Meter(48000, 2); m.Push(il, x.Length); m.Finish(); double pure = sw.Elapsed.TotalSeconds;
            sw.Restart(); PcmSilence.Detect(il, 48000, -35, 400, null, 2); double pureS = sw.Elapsed.TotalSeconds;
            Console.WriteLine("    BİLGİ: yalnız hesap (bellekte): LUFS " + pure.ToString("F2", G75Inv) + " sn, sessizlik " + pureS.ToString("F3", G75Inv) + " sn");
        }

        private static void G75Sabotage(G75Audio pink, G75Audio speech)
        {
            Console.WriteLine("  -- G75 6. bilerek-boz");
            // (a) K-ağırlıklama kapalı: pembe gürültüde (bas ağırlıklı) ffmpeg'den belirgin sapmalı → test gerçekten ağırlığı ölçüyor
            var off = new EbuR128Meter(48000, 2, false);
            off.Push(G75Interleave(pink.L, pink.R), pink.L.Length);
            double offI = off.Finish().IntegratedLufs;
            double refI = FfmpegLoudnessReference.Measure(pink.Path).IntegratedLufs;
            Check("bilerek-boz: K-ağırlıklama kapatılınca pembe gürültüde ffmpeg'den > 0,3 LU sapar (" + offI.ToString("F1", G75Inv) + " vs ffmpeg " + refI.ToString("F1", G75Inv) + ")", Math.Abs(offI - refI) > 0.3);
            var on = new EbuR128Meter(48000, 2, true);
            on.Push(G75Interleave(pink.L, pink.R), pink.L.Length);
            Check("bilerek-boz: K-ağırlıklama AÇIKKEN aynı dosya ffmpeg'e ±0,3 içinde (" + on.Finish().IntegratedLufs.ToString("F1", G75Inv) + ")", Math.Abs(on.Finish().IntegratedLufs - refI) <= 0.3);

            // (b) eşik 10 dB yanlış → sessizlik sayısı değişir (−30 dB'lik fon gürültülü boşluk −25'te sessizlik olur)
            int right = SilenceDetector.Detect(speech.Path, -35, 400).Count;
            int wrong = SilenceDetector.Detect(speech.Path, -25, 400).Count;
            Check("bilerek-boz: eşik 10 dB yanlış (−25 yerine −35) sessizlik sayısını değiştirir (" + right + " → " + wrong + ")", right != wrong);
            // (c) bilerek yanlış beklenen aralık sayısı (ffmpeg'e göre 3 iken 4 beklemek) testten DÜŞER
            Check("bilerek-boz: yanlış beklenen aralık sayısı (4) kontrolden düşer", !(right == 4));
        }

        /// <summary>Varsayılan yol artık ffmpeg süzgeci çalıştırmıyor: yalnız AudioReader'ın PCM okuması (-f s16le, -af YOK) süreç başlatır.</summary>
        private static void G75NoFfmpegFilter()
        {
            Console.WriteLine("  -- G75 7. ffmpeg süzgeci kullanılmıyor");
            string src = File.ReadAllText(FindRepoFile(Path.Combine("MyProject.Video", "Analysis", "FfmpegAudioFilters.cs")), Encoding.UTF8);
            int a = src.IndexOf("public static class SilenceDetector", StringComparison.Ordinal);
            int b = src.IndexOf("internal static class PcmFileScan", StringComparison.Ordinal);
            string product = a >= 0 && b > a ? src.Substring(a, b - a) : "?";
            Check("G75 SilenceDetector + LoudnessMeter kodunda AudioFilterRunner / silencedetect / ebur128 geçmiyor",
                a >= 0 && b > a && product.IndexOf("AudioFilterRunner", StringComparison.Ordinal) < 0 && product.IndexOf("silencedetect=", StringComparison.Ordinal) < 0
                && product.IndexOf("ebur128=", StringComparison.Ordinal) < 0);
        }

        private static string FindRepoFile(string relative)
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 8 && dir != null; i++)
            {
                string p = Path.Combine(dir, relative);
                if (File.Exists(p)) return p;
                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            }
            return Path.Combine(Directory.GetCurrentDirectory(), relative);
        }
    }
}
