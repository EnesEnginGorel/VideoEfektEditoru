using System;
using MyProject.Engine.Audio.Sfx;

namespace MyProject.Engine.Audio.Music
{
    /// <summary>
    /// Karışım hatları. Davul ayrı, bas MONO, melodi stereo; yankı (reverb) ayrı bir "gönderme" hattından beslenir.
    /// Ayrı tutulmalarının nedeni: kick vurunca yalnız bas ve melodi kısılır (sidechain), davul kısılmaz.
    /// </summary>
    internal sealed class MusicBuses
    {
        public readonly int N;
        public readonly float[] DrumL, DrumR, Bass, MusicL, MusicR, Send;

        public MusicBuses(int n)
        {
            N = n;
            DrumL = new float[n]; DrumR = new float[n];
            Bass = new float[n];
            MusicL = new float[n]; MusicR = new float[n];
            Send = new float[n];
        }
    }

    /// <summary>
    /// T5-1: müziğin sesleri. Her biri "kulağa ne gibi gelir ve hangi matematik" yorumludur; hepsi 0'dan başlayıp 0'a biter
    /// (kısa giriş ve çıkış rampası: hoparlörde "tık" olmaz). Her yöntem TEK notanın dalgasını (vuruş gücü 1 için) döndürür;
    /// <see cref="MusicSynth"/> aynı notayı bir kez üretip istediği yerlere vuruş gücüyle çarparak ekler (hızın kaynağı).
    /// </summary>
    internal static class MusicVoices
    {
        private const int Rate = MusicScore.SampleRate;
        private const double TwoPi = 2 * Math.PI;

        /// <summary>MIDI notası → frekans: 69 = 440 Hz; her yarım ton 2^(1/12) katı.</summary>
        public static double Hz(double midi) { return 440.0 * Math.Pow(2.0, (midi - 69) / 12.0); }

        /// <summary>Sonu yumuşatma: nota biterken son "release" örnekte 1 → 0.</summary>
        private static double Release(int i, int length, int release)
        {
            int left = length - 1 - i;
            return left >= release ? 1.0 : left / (double)release;
        }

        private static double Attack(int i, int attack) { return i >= attack ? 1.0 : i / (double)attack; }

        /// <summary>
        /// PolyBLEP: kare/testere dalgasının sert sıçramasını iki örneklik bir eğriyle yumuşatır; yoksa tiz notalarda
        /// "örtüşme" (aliasing) denen yabancı ıslıklar duyulur. t = faz (0..1), dt = örnek başına faz adımı.
        /// </summary>
        private static double Blep(double t, double dt)
        {
            if (t < dt) { double x = t / dt; return x + x - x * x - 1; }
            if (t > 1 - dt) { double x = (t - 1) / dt; return x * x + x + x + 1; }
            return 0;
        }

        private static double Square(double phase, double dt)
        {
            double v = phase < 0.5 ? 1 : -1;
            v += Blep(phase, dt);
            double half = phase + 0.5; if (half >= 1) half -= 1;
            return v - Blep(half, dt);
        }

        private static double Saw(double phase, double dt) { return 2 * phase - 1 - Blep(phase, dt); }

        /// <summary>
        /// KICK: "güm". Sinüsün frekansı 183 Hz'ten 48 Hz'e çok hızlı iner (perde düşüşü vuruş hissi verir), genlik üstel söner;
        /// başta 3 ms'lik gürültü tıkı (tokmak sesi). Phonk'ta tanh ile sertleştirilir.
        /// </summary>
        public static float[] Kick(bool hard, SfxRng rng)
        {
            int n = Rate * 32 / 100;
            var wave = new float[n];
            double phase = 0, drive = hard ? 3.2 : 1.6, norm = Math.Tanh(drive);
            var lp = new SfxLowPass(Rate, 2500);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate;
                double f = 48 + 135 * Math.Exp(-t / 0.028);
                phase += TwoPi * f / Rate;
                double body = Math.Sin(phase) * Math.Exp(-t / (hard ? 0.13 : 0.11));
                double noise = rng.Next();
                double click = (noise - lp.Step(noise)) * Math.Exp(-t / 0.003) * 0.25;
                wave[i] = (float)((Math.Tanh(drive * body) / norm + click) * Attack(i, 24) * Release(i, n, 960) * 0.9);
            }
            return wave;
        }

        /// <summary>
        /// 808 BAS: uzun, derin "bommm". Sinüs; faz birikerek ilerler, böylece frekans kayarken (glide) ses kopmaz. tanh ile doyurulunca
        /// 3., 5. harmonikler eklenir: küçük hoparlörde de duyulur (phonk'ta belirgin distorsiyon). Alçak geçiren süzgeç cızırtıyı alır.
        /// </summary>
        public static float[] Bass808(int length, MusicNote note, bool phonk, double energy)
        {
            var wave = new float[length];
            double drive = phonk ? 3.0 + 4.0 * energy : 1.2 + 1.6 * energy, norm = Math.Tanh(drive);
            double decay = Math.Exp(-1.0 / ((phonk ? 0.9 : 1.5) * Rate)), env = 1.0;
            var lp = new SfxLowPass(Rate, phonk ? 1100 : 900);
            double phase = 0, total = length / (double)Rate;
            double midi = note.Midi, hz = Hz(midi);
            for (int i = 0; i < length; i++)
            {
                if (note.GlideFrom > 0 || note.OctaveSlide)
                {
                    double t = i / (double)Rate;
                    double m = note.Midi;
                    if (note.GlideFrom > 0) m = note.GlideFrom + (note.Midi - note.GlideFrom) * SfxMath.Smooth(t / 0.11);
                    if (note.OctaveSlide) m += 12 * SfxMath.Smooth((t - total * 0.6) / 0.09);
                    if (m != midi) { midi = m; hz = Hz(m); }
                }
                phase += TwoPi * hz / Rate;
                double s = lp.Step(Math.Tanh(drive * Math.Sin(phase)) / norm);
                wave[i] = (float)(s * env * Attack(i, 192) * Release(i, length, 480) * 0.62);
                env *= decay;
            }
            return wave;
        }

        /// <summary>
        /// COWBELL (çan): iki kare dalga, frekans oranı 1,48 (uyumsuz oran = metalik ses), bant geçiren süzgeç; önce hızlı, sonra yavaş sönen
        /// iki katlı zarf ("tok" + kuyruk).
        /// </summary>
        public static float[] Cowbell(double midi, double cutoff)
        {
            int n = Rate * 38 / 100;
            var wave = new float[n];
            double f1 = Hz(midi), f2 = f1 * 1.4815, d1 = f1 / Rate, d2 = f2 / Rate, p1 = 0, p2 = 0;
            var bp = new SfxBandPass(Rate);
            bp.Set(f1 * 1.45, 1.4);
            var lpA = new SfxLowPass(Rate, cutoff > 0 ? cutoff : 9000);
            var lpB = new SfxLowPass(Rate, cutoff > 0 ? cutoff : 9000);
            double fast = 0.7, slow = 0.3;
            double fastDecay = Math.Exp(-1.0 / (0.055 * Rate)), slowDecay = Math.Exp(-1.0 / (0.22 * Rate));
            for (int i = 0; i < n; i++)
            {
                p1 += d1; if (p1 >= 1) p1 -= 1;
                p2 += d2; if (p2 >= 1) p2 -= 1;
                double sq = 0.5 * (Square(p1, d1) + Square(p2, d2));
                double s = 0.8 * bp.Step(sq) + 0.25 * sq;
                s = lpB.Step(lpA.Step(s));
                wave[i] = (float)(Math.Tanh(1.7 * s) * (fast + slow) * Attack(i, 48) * Release(i, n, 1200) * 0.42);
                fast *= fastDecay;
                slow *= slowDecay;
            }
            return wave;
        }

        /// <summary>
        /// CLAP (el çırpma): gürültü; zarf önce 9 ms arayla üç kısa patlama (birkaç el aynı anda vurmaz), sonra ~90 ms'lik kuyruk;
        /// 1,4 kHz çevresini geçiren süzgeç.
        /// </summary>
        public static float[] Clap(SfxRng rng)
        {
            int n = Rate * 34 / 100;
            var wave = new float[n];
            var bp = new SfxBandPass(Rate);
            bp.Set(1400, 0.9);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate;
                double env;
                if (t < 0.027) env = Math.Exp(-(t % 0.009) / 0.0035) * Attack((int)(t % 0.009 * Rate), 24);
                else env = 0.8 * Math.Exp(-(t - 0.027) / 0.085) * Attack(i - (int)(0.027 * Rate), 24);
                wave[i] = (float)(bp.Step(rng.Next()) * env * Release(i, n, 960) * 1.25);
            }
            return wave;
        }

        /// <summary>TRAMPET: gürültü (tel sesi) + 200 Hz'ten inen kısa sinüs (gövde). Yükseliş rulosunda kullanılır.</summary>
        public static float[] Snare(SfxRng rng)
        {
            int n = Rate * 18 / 100;
            var wave = new float[n];
            var bp = new SfxBandPass(Rate);
            bp.Set(2600, 0.7);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate;
                phase += TwoPi * (170 + 60 * Math.Exp(-t / 0.02)) / Rate;
                double s = bp.Step(rng.Next()) * Math.Exp(-t / 0.055) + 0.55 * Math.Sin(phase) * Math.Exp(-t / 0.04);
                wave[i] = (float)(s * Attack(i, 24) * Release(i, n, 720) * 0.6);
            }
            return wave;
        }

        /// <summary>
        /// HAT (zil "tss"): beyaz gürültünün tiz kısmı (gürültü − alçak geçirilmiş gürültü, iki kat). Kapalı hat ~20 ms, açık hat ~120 ms söner.
        /// </summary>
        public static float[] Hat(bool open, SfxRng rng)
        {
            int n = Rate * (open ? 34 : 9) / 100;
            var wave = new float[n];
            double decay = Math.Exp(-1.0 / ((open ? 0.12 : 0.02) * Rate)), env = 1.0;
            var lp1 = new SfxLowPass(Rate, 7000);
            var lp2 = new SfxLowPass(Rate, 7000);
            for (int i = 0; i < n; i++)
            {
                double x = rng.Next();
                double h = x - lp1.Step(x);
                h -= lp2.Step(h);
                wave[i] = (float)(h * env * Attack(i, 24) * Release(i, n, 480) * 0.42);
                env *= decay;
            }
            return wave;
        }

        /// <summary>
        /// PLUCK (tel/çan arası): FM sentezi — taşıyıcı sinüsün fazını iki kat frekanslı ikinci sinüs oynatır; oynatma miktarı hızla azaldığı için
        /// ses parlak başlayıp yumuşar. (Yankısını <see cref="MusicSynth"/> ekler.)
        /// </summary>
        public static float[] Pluck(double midi, double cutoff)
        {
            int n = Rate * 70 / 100;
            var wave = new float[n];
            double f = Hz(midi), pc = 0, pm = 0;
            var lp = new SfxLowPass(Rate, cutoff > 0 ? cutoff : 9000);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate;
                pc += TwoPi * f / Rate;
                pm += TwoPi * f * 2.0 / Rate;
                double index = 2.2 * Math.Exp(-t / 0.07) + 0.25;
                double s = lp.Step(Math.Sin(pc + index * Math.Sin(pm)));
                wave[i] = (float)(s * Math.Exp(-t / 0.24) * Attack(i, 144) * Release(i, n, 2400) * 0.3);
            }
            return wave;
        }

        /// <summary>
        /// PAD (yaylı zemin): hafif akordu kaymış iki testere dalgası; biri sola, biri sağa (geniş duyulur). Alçak geçiren süzgeç yumuşatır,
        /// yüksek geçiren basını boşaltır (bas yalnız 808'e ait).
        /// </summary>
        public static void Pad(int length, double midi, out float[] left, out float[] right)
        {
            left = new float[length];
            right = new float[length];
            double f = Hz(midi), dl = f * 0.996 / Rate, dr = f * 1.004 / Rate, pl = 0.13, pr = 0.61;
            var lpL = new SfxLowPass(Rate, 1100);
            var lpR = new SfxLowPass(Rate, 1100);
            var hpL = new SfxLowPass(Rate, 180);
            var hpR = new SfxLowPass(Rate, 180);
            int attack = Rate / 4, release = Rate / 4;
            for (int i = 0; i < length; i++)
            {
                pl += dl; if (pl >= 1) pl -= 1;
                pr += dr; if (pr >= 1) pr -= 1;
                double env = Attack(i, attack) * Release(i, length, release) * 0.085;
                double l = lpL.Step(Saw(pl, dl)), r = lpR.Step(Saw(pr, dr));
                left[i] = (float)((l - hpL.Step(l)) * env);
                right[i] = (float)((r - hpR.Step(r)) * env);
            }
        }

        /// <summary>RISER: merkez frekansı 300 → 7000 Hz süpürülen gürültü; ses u² ile yükselir (gerilim), sonunda kısa sürede kesilir.</summary>
        public static float[] Riser(int length, double detune, SfxRng rng)
        {
            var wave = new float[length];
            var bp = new SfxBandPass(Rate);
            for (int i = 0; i < length; i++)
            {
                double u = i / (double)length;
                if (i % 32 == 0) bp.Set(300 * Math.Pow(7000.0 / 300.0, u) * detune, 2.0);
                wave[i] = (float)(bp.Step(rng.Next()) * u * u * Release(i, length, 960) * 0.34);
            }
            return wave;
        }

        /// <summary>
        /// DARBE (drop'un ilk anı): 62 → 36 Hz'e inen gümleme (iki kanalda aynı) + 0,45 sn'de sönen tiz zil gürültüsü (kanal başına ayrı: geniş).
        /// </summary>
        public static float[] Impact(SfxRng rng)
        {
            int n = Rate * 16 / 10;
            var wave = new float[n];
            var lp = new SfxLowPass(Rate, 4500);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate;
                phase += TwoPi * (36 + 26 * Math.Exp(-t / 0.12)) / Rate;
                double boom = Math.Sin(phase) * Math.Exp(-t / 0.3) * 0.35;
                double x = rng.Next();
                x -= lp.Step(x);
                wave[i] = (float)((boom + x * Math.Exp(-t / 0.45) * 0.22) * Attack(i, 48) * Release(i, n, 4800));
            }
            return wave;
        }
    }
}
