using System;
using System.Collections.Generic;
using MyProject.Engine.Audio.Sfx;
using MyProject.Video.Analysis;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("EngineSandbox")]   // T5-1: ses dalgaları ve sidechain kontrolleri

namespace MyProject.Engine.Audio.Music
{
    /// <summary>Üretilen parça: beste + araya geçmeli stereo örnekler (L,R,L,R…, 48 kHz) + son ölçüm.</summary>
    public sealed class MusicTrack
    {
        public MusicScore Score { get; internal set; }
        public float[] Samples { get; internal set; }
        /// <summary>Entegre ses yüksekliği (LUFS) ve gerçek tepe (dBTP) — sınırlayıcıdan sonraki ölçüm.</summary>
        public double IntegratedLufs { get; internal set; }
        public double TruePeakDbtp { get; internal set; }
    }

    /// <summary>
    /// T5-1: KODLA müzik üretici. Beste (<see cref="MusicScore"/>) → sesler (<see cref="MusicVoices"/>) → miks ve son işlem:
    /// sidechain (kick vurunca bas/melodi kısılır), bas mono, DC süzgeci, −14 LUFS'a ayar ve gerçek tepe ≤ −1 dBTP sınırlayıcı.
    /// BELİRLENİMLİ: tek iş parçacığı, rastgelelik yalnız tohumlu <see cref="SfxRng"/>; aynı girdi = bayt bayt aynı WAV.
    /// </summary>
    public static class MusicSynth
    {
        public const double TargetLufs = -14.0;
        public const double TruePeakLimitDb = -1.0;
        private const int Rate = MusicScore.SampleRate;

        public static MusicTrack Render(string style, IDictionary<string, double> prms, int seed)
        {
            MusicScore score = MusicScore.Compose(style, prms, seed);
            var buses = new MusicBuses(score.TotalSamples);
            var kicks = new List<long>();
            PlayNotes(score, buses, kicks);
            float[] mix = Mix(score, buses, kicks);
            return Master(score, mix);
        }

        // ---------------------------------------------------------------- Notaları çal

        /// <summary>Dalgayı hatta, start örneğinden başlayarak gain ile ekler (taşan kısım atılır).</summary>
        private static void Add(float[] bus, float[] wave, long start, double gain)
        {
            int from = start < 0 ? (int)-start : 0;
            int to = (int)Math.Min(wave.Length, bus.Length - start);
            float g = (float)gain;
            for (int i = from; i < to; i++) bus[start + i] += wave[i] * g;
        }

        private static void AddStereo(float[] left, float[] right, float[] wave, long start, double gain, double pan)
        {
            double gl, gr;
            SfxMath.PanGains(pan, out gl, out gr);
            Add(left, wave, start, gain * gl);
            Add(right, wave, start, gain * gr);
        }

        /// <summary>
        /// Notaları hatlara yazar. Aynı ayarlı nota (aynı perde, süre, süzgeç…) bir kez üretilir, sonra kopyalanır. Gürültülü davullar
        /// (clap, trampet, hat) dörder çeşit dalgadan sırayla seçilir: makine gibi tıpatıp tekrar etmez, yine de belirlenimlidir.
        /// </summary>
        private static void PlayNotes(MusicScore score, MusicBuses b, List<long> kicks)
        {
            bool phonk = score.Style == "phonk";
            long echo = score.SampleAt(0.75);   // noktalı sekizlik
            var waves = new Dictionary<string, float[]>(StringComparer.Ordinal);
            var pads = new Dictionary<string, float[][]>(StringComparer.Ordinal);
            var rounds = new int[Enum.GetValues(typeof(MusicInstrument)).Length];
            Func<uint, SfxRng> noise = layer => new SfxRng(unchecked((uint)score.Seed), layer);
            Func<string, Func<float[]>, float[]> wave = (key, make) =>
            {
                float[] w;
                if (!waves.TryGetValue(key, out w)) waves[key] = w = make();
                return w;
            };

            for (int index = 0; index < score.Notes.Count; index++)
            {
                MusicNote n = score.Notes[index];
                long start = score.SampleAt(n.Beat);
                int length = (int)(score.SampleAt(n.Beat + n.Beats) - start);
                int turn = rounds[(int)n.Instrument]++;
                int variant = turn % 4;
                double side = turn % 2 == 0 ? -1 : 1;
                switch (n.Instrument)
                {
                    case MusicInstrument.Kick:
                        {
                            float[] w = wave("kick", () => MusicVoices.Kick(phonk, noise(11)));
                            Add(b.DrumL, w, start, n.Velocity);
                            Add(b.DrumR, w, start, n.Velocity);
                            kicks.Add(start);
                            break;
                        }
                    case MusicInstrument.Bass808:
                        {
                            int len = Math.Min(length, b.N - (int)start);
                            string key = "808|" + len + "|" + n.Midi + "|" + n.GlideFrom + "|" + n.OctaveSlide;
                            Add(b.Bass, wave(key, () => MusicVoices.Bass808(len, n, phonk, score.Energy)), start, n.Velocity);
                            break;
                        }
                    case MusicInstrument.Cowbell:
                        {
                            float[] w = wave("cow|" + n.Midi + "|" + n.Cutoff, () => MusicVoices.Cowbell(n.Midi, n.Cutoff));
                            AddStereo(b.MusicL, b.MusicR, w, start, n.Velocity, side * 0.18);
                            Add(b.Send, w, start, n.Velocity * 0.18);
                            break;
                        }
                    case MusicInstrument.Clap:
                        {
                            float[] w = wave("clap" + variant, () => MusicVoices.Clap(noise((uint)(20 + variant))));
                            Add(b.DrumL, w, start, n.Velocity);
                            Add(b.DrumR, w, start, n.Velocity);
                            Add(b.Send, w, start, n.Velocity * 0.35);
                            break;
                        }
                    case MusicInstrument.Snare:
                        {
                            float[] w = wave("snare" + variant, () => MusicVoices.Snare(noise((uint)(30 + variant))));
                            Add(b.DrumL, w, start, n.Velocity);
                            Add(b.DrumR, w, start, n.Velocity);
                            Add(b.Send, w, start, n.Velocity * 0.15);
                            break;
                        }
                    case MusicInstrument.HatClosed:
                        {
                            float[] w = wave("hat" + variant, () => MusicVoices.Hat(false, noise((uint)(40 + variant))));
                            AddStereo(b.DrumL, b.DrumR, w, start, n.Velocity, side * 0.3);
                            break;
                        }
                    case MusicInstrument.HatOpen:
                        {
                            float[] w = wave("open" + variant, () => MusicVoices.Hat(true, noise((uint)(50 + variant))));
                            AddStereo(b.DrumL, b.DrumR, w, start, n.Velocity, 0.2);
                            break;
                        }
                    case MusicInstrument.Pluck:
                        {
                            float[] w = wave("pluck|" + n.Midi + "|" + n.Cutoff, () => MusicVoices.Pluck(n.Midi, n.Cutoff));
                            // kendisi + noktalı sekizlik aralıklı iki yankı (sağa, sola)
                            AddStereo(b.MusicL, b.MusicR, w, start, n.Velocity * 1.3, side * 0.25);
                            AddStereo(b.MusicL, b.MusicR, w, start + echo, n.Velocity * 0.47, 0.7);
                            AddStereo(b.MusicL, b.MusicR, w, start + 2 * echo, n.Velocity * 0.2, -0.7);
                            Add(b.Send, w, start, n.Velocity * 0.3);
                            break;
                        }
                    case MusicInstrument.Pad:
                        {
                            int len = Math.Min(length, b.N - (int)start);
                            string key = len + "|" + n.Midi;
                            float[][] pad;
                            if (!pads.TryGetValue(key, out pad))
                            {
                                float[] l, r;
                                MusicVoices.Pad(len, n.Midi, out l, out r);
                                pads[key] = pad = new[] { l, r };
                            }
                            Add(b.MusicL, pad[0], start, n.Velocity);
                            Add(b.MusicR, pad[1], start, n.Velocity);
                            Add(b.Send, pad[0], start, n.Velocity * 0.2);
                            Add(b.Send, pad[1], start, n.Velocity * 0.2);
                            break;
                        }
                    case MusicInstrument.Riser:
                        Add(b.MusicL, MusicVoices.Riser(length, 1.0, noise(60)), start, n.Velocity);
                        Add(b.MusicR, MusicVoices.Riser(length, 1.07, noise(61)), start, n.Velocity);
                        break;
                    case MusicInstrument.Impact:
                        Add(b.DrumL, wave("impactL", () => MusicVoices.Impact(noise(70))), start, n.Velocity);
                        Add(b.DrumR, wave("impactR", () => MusicVoices.Impact(noise(71))), start, n.Velocity);
                        break;
                }
            }
        }

        // ---------------------------------------------------------------- Miks

        /// <summary>
        /// Sidechain zarfı: her kick'te 0 → 1 (3 ms'de), sonra ~110 ms'de sıfıra döner. Kazanç = 1 − derinlik·zarf: kick'in yeri açılır,
        /// bas ve melodi "nefes alır" (pompalama hissi).
        /// </summary>
        private static float[] DuckEnvelope(int n, List<long> kicks)
        {
            var env = new float[n];
            int attack = Rate * 3 / 1000, tail = Rate * 45 / 100;
            var shape = new float[tail];
            for (int i = 0; i < tail; i++)
                shape[i] = (float)(i < attack ? i / (double)attack : Math.Exp(-(i - attack) / (0.11 * Rate)) * Math.Min(1.0, (tail - i) / 2400.0));
            foreach (long k in kicks)
                for (int i = 0; i < tail && k + i < n; i++)
                    if (shape[i] > env[k + i]) env[k + i] = shape[i];
            return env;
        }

        /// <summary>
        /// Basit oda yankısı (Schroeder): dört paralel "tarak" gecikme (her turda 0,76 kat zayıflar) + iki "tüm geçiren" (yankıyı yayar).
        /// Sağ kanalın gecikmeleri biraz farklıdır: yankı geniş duyulur.
        /// </summary>
        private static float[] Reverb(float[] input, int spread)
        {
            int n = input.Length;
            var output = new float[n];
            foreach (int delay in new[] { 1557, 1617, 1491, 1422 })
            {
                var line = new float[delay + spread];
                double damp = 0;
                for (int i = 0, p = 0; i < n; i++)
                {
                    float y = line[p];
                    damp += 0.6 * (y - damp);   // yankının tizi her turda biraz söner
                    line[p] = (float)(input[i] + damp * 0.76);
                    output[i] += y * 0.25f;
                    if (++p == line.Length) p = 0;
                }
            }
            foreach (int delay in new[] { 556, 225 })
            {
                var line = new float[delay + spread];
                for (int i = 0, p = 0; i < n; i++)
                {
                    float x = output[i], d = line[p];
                    float y = d - 0.5f * x;
                    line[p] = x + 0.5f * y;
                    output[i] = y;
                    if (++p == line.Length) p = 0;
                }
            }
            return output;
        }

        internal static float[] Mix(MusicScore score, MusicBuses b, List<long> kicks)
        {
            int n = b.N;
            float[] duck = DuckEnvelope(n, kicks);
            float[] wetL = Reverb(b.Send, 0), wetR = Reverb(b.Send, 23);
            var mix = new float[n * 2];
            double bassDepth = score.Style == "phonk" ? 0.65 : 0.75;
            // Bas mono: yan sinyal (sol − sağ) 150 Hz'te iki kat yüksek geçirilir. DC süzgeci: her kanaldan 18 Hz altı atılır.
            var sideA = new SfxLowPass(Rate, 150);
            var sideB = new SfxLowPass(Rate, 150);
            var dcL = new SfxLowPass(Rate, 18);
            var dcR = new SfxLowPass(Rate, 18);
            for (int i = 0; i < n; i++)
            {
                double d = duck[i];
                double bass = b.Bass[i] * (1 - bassDepth * d);
                double gm = 1 - 0.5 * d, gw = 0.3 * (1 - 0.35 * d);
                double l = b.DrumL[i] + bass + b.MusicL[i] * gm + wetL[i] * gw;
                double r = b.DrumR[i] + bass + b.MusicR[i] * gm + wetR[i] * gw;

                double mid = 0.5 * (l + r), side = 0.5 * (l - r);
                side -= sideA.Step(side);
                side -= sideB.Step(side);
                l = mid + side;
                r = mid - side;
                l -= dcL.Step(l);
                r -= dcR.Step(r);
                mix[i * 2] = (float)l;
                mix[i * 2 + 1] = (float)r;
            }
            FadeEdges(mix);
            return mix;
        }

        /// <summary>Baş 3 ms, son 300 ms yarım kosinüs: parça sıfırdan başlayıp sıfırda biter.</summary>
        private static void FadeEdges(float[] st)
        {
            int n = st.Length / 2;
            int head = Math.Min(n / 2, Rate * 3 / 1000), tail = Math.Min(n / 2, Rate * 3 / 10);
            for (int i = 0; i < head; i++)
            {
                float g = (float)(0.5 - 0.5 * Math.Cos(Math.PI * i / head));
                st[i * 2] *= g; st[i * 2 + 1] *= g;
            }
            for (int i = 0; i < tail; i++)
            {
                float g = (float)(0.5 - 0.5 * Math.Cos(Math.PI * i / tail));
                int k = n - 1 - i;
                st[k * 2] *= g; st[k * 2 + 1] *= g;
            }
        }

        // ---------------------------------------------------------------- Son işlem: ses yüksekliği + tepe

        private static LoudnessResult Measure(float[] st)
        {
            var meter = new EbuR128Meter(Rate, 2);
            meter.Push(st, st.Length / 2);
            return meter.Finish();
        }

        /// <summary>
        /// Hedefe getirme: (1) karışımın yüksekliği ölçülür, kazanç = hedef − ölçülen; (2) sınırlayıcıdan geçirilip yeniden ölçülür;
        /// sınırlayıcının kıstığı kadar kazanç artırılır (en çok birkaç tur). Gerçek tepe (örnekler ARASI) sınırı aşarsa tavan indirilir.
        /// </summary>
        private static MusicTrack Master(MusicScore score, float[] mix)
        {
            LoudnessResult before = Measure(mix);
            double gainDb = TargetLufs - before.IntegratedLufs;
            double ceilingDb = -1.6;
            var work = new float[mix.Length];
            LoudnessResult after = null;
            for (int round = 0; round < 6; round++)
            {
                Limit(mix, work, Math.Pow(10, gainDb / 20), Math.Pow(10, ceilingDb / 20));
                after = Measure(work);
                bool loudOk = Math.Abs(after.IntegratedLufs - TargetLufs) <= 0.3;
                bool peakOk = after.TruePeakDbtp <= TruePeakLimitDb;
                if (loudOk && peakOk) break;
                if (!peakOk) ceilingDb -= after.TruePeakDbtp - TruePeakLimitDb + 0.15;
                if (!loudOk) gainDb += (TargetLufs - after.IntegratedLufs) * 1.15;
            }
            return new MusicTrack { Score = score, Samples = work, IntegratedLufs = after.IntegratedLufs, TruePeakDbtp = after.TruePeakDbtp };
        }

        /// <summary>
        /// İleriye bakan sınırlayıcı: tepeyi aşacak örnek GELMEDEN 3 ms önce kazanç yumuşakça iner (ani kırpma = çıtırtı olmaz), sonra ~80 ms'de
        /// geri döner. Sol ve sağa aynı kazanç uygulanır (stereo yer değiştirmez). Matematik: her örneğin gereken kazancı g = min(1, tavan/|x|);
        /// önümüzdeki L örneğin en küçüğü alınır, sonra L örneklik ortalamayla yumuşatılır; sonuç hiçbir örnekte g'yi aşmaz.
        /// </summary>
        private static void Limit(float[] src, float[] dst, double gain, double ceiling)
        {
            int n = src.Length / 2;
            const int look = 144;
            var need = new float[n];
            for (int i = 0; i < n; i++)
            {
                double a = Math.Max(Math.Abs(src[i * 2]), Math.Abs(src[i * 2 + 1])) * gain;
                need[i] = a > ceiling ? (float)(ceiling / a) : 1f;
            }
            // kayan en küçük: [i, i+look) penceresi (tek uçlu kuyruk)
            var queue = new int[n];
            var min = new float[n];
            int head = 0, tail = 0, next = 0;
            for (int i = 0; i < n; i++)
            {
                for (; next < n && next < i + look; next++)
                {
                    while (tail > head && need[queue[tail - 1]] >= need[next]) tail--;
                    queue[tail++] = next;
                }
                while (queue[head] < i) head++;
                min[i] = need[queue[head]];
            }
            double release = 1 - Math.Exp(-1.0 / (0.08 * Rate));
            double held = min[0], sum = held * look;
            var ring = new double[look];
            for (int k = 0; k < look; k++) ring[k] = held;
            for (int i = 0, p = 0; i < n; i++)
            {
                held = Math.Min(min[i], held + (1 - held) * release);
                sum += held - ring[p];
                ring[p] = held;
                if (++p == look) p = 0;
                double g = gain * sum / look;
                dst[i * 2] = (float)SfxMath.Clamp(src[i * 2] * g, -ceiling, ceiling);
                dst[i * 2 + 1] = (float)SfxMath.Clamp(src[i * 2 + 1] * g, -ceiling, ceiling);
            }
        }
    }
}
