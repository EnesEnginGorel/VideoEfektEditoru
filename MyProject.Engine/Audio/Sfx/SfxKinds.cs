using System;

namespace MyProject.Engine.Audio.Sfx
{
    /// <summary>
    /// G76: ses efekti türlerinin formülleri. Her tür sol ve sağ kanal dizilerini doldurur; seviye ayarı, kenar yumuşatma ve sınırlayıcı
    /// <see cref="SfxLibrary"/> içinde ortak yapılır. Burada seviyeler yalnız türün kendi katmanlarının birbirine oranıdır.
    /// </summary>
    internal static class SfxKinds
    {
        private const double TwoPi = 2 * Math.PI;

        // ------------------------------------------------------------------ whoosh

        /// <summary>
        /// WHOOSH — rüzgârın yanından geçişi.
        /// Gürültü her frekansı eşit içerir ("ssss"); bant geçiren süzgeç yalnız merkez çevresini bırakır. Merkezi zamanla 300 → 6000 Hz kaydırınca
        /// (frekans logaritmik: fc = lo·(hi/lo)^t, çünkü kulak oktavla duyar) ses karanlıktan parlağa açılır. Zarf sin²(π·t^1,3) tepeyi %59'a koyar
        /// (gelir, geçer, uzaklaşır). Konum soldan sağa kayar: pos = (2t−1)·(1−|pan|) + pan.
        /// </summary>
        internal static int Whoosh(SfxContext c, double[] L, double[] R)
        {
            SfxRng n1 = c.Stream(1), n2 = c.Stream(2);
            var bp1 = new SfxBandPass(c.Rate);
            var bp2 = new SfxBandPass(c.Rate);
            double lo = 300 * c.Pitch * c.ToneFactor, hi = 6000 * c.Pitch * c.ToneFactor;
            if (hi > 15000) hi = 15000;
            double ratio = hi / lo;
            for (int i = 0; i < c.N; i++)
            {
                double t = i / (double)c.N;
                if ((i & 7) == 0)
                {
                    double fc = lo * Math.Pow(ratio, t);
                    bp1.Set(fc, 2.5);
                    bp2.Set(fc * 2.0, 1.5);   // bir oktav üstte hafif "hava" katmanı
                }
                double env = Math.Sin(Math.PI * Math.Pow(t, 1.3));
                env *= env;
                double v = (bp1.Step(n1.Next()) + 0.35 * bp2.Step(n2.Next())) * env;
                double pos = (2 * t - 1) * (1 - Math.Abs(c.Pan)) + c.Pan;
                double gl, gr;
                SfxMath.PanGains(pos, out gl, out gr);
                L[i] = v * gl; R[i] = v * gr;
            }
            return 0;
        }

        // ------------------------------------------------------------------ impact

        /// <summary>
        /// IMPACT — sinemadaki "dum" darbesi.
        /// (1) Gümleme: sinüsün frekansı f(t) = 35 + 25·e^(−t/0,12) Hz (60'tan 35'e iner; perde düşerken vuruş "oturur"), faz = ∫2π·f dt birikir; zarf e^(−t/0,25).
        /// (2) Çarpma: alçak geçirilmiş gürültü patlaması, zarf e^(−t/0,012) → ilk ~15 ms.
        /// (3) Uğultu: çok alçak (120 Hz) gürültü, zarf e^(−t/0,45) → kuyruk.
        /// </summary>
        internal static int Impact(SfxContext c, double[] L, double[] R)
        {
            SfxRng nz = c.Stream(1), rumble = c.Stream(2);
            var lpHit = new SfxLowPass(c.Rate, 1500 * c.ToneFactor * c.Pitch);
            var lpRumble = new SfxLowPass(c.Rate, 120 * c.Pitch);
            double gl, gr;
            SfxMath.PanGains(c.Pan, out gl, out gr);
            double phase = Math.PI / 2;   // kosinüsle başlar: ilk örnekte tepe (yumuşak kenar zaten 5 ms'de açar)
            for (int i = 0; i < c.N; i++)
            {
                double t = i / (double)c.Rate;
                double f = (35 + 25 * Math.Exp(-t / 0.12)) * c.Pitch;
                phase += TwoPi * f / c.Rate;
                double body = Math.Sin(phase) * Math.Exp(-t / 0.25);
                double hit = lpHit.Step(nz.Next()) * 2.2 * Math.Exp(-t / 0.012);
                double tail = lpRumble.Step(rumble.Next()) * 9.0 * Math.Exp(-t / 0.45) * 0.35;
                double v = body + hit + tail;
                L[i] = v * gl * 1.4142; R[i] = v * gr * 1.4142;
            }
            return 0;
        }

        // ------------------------------------------------------------------ riser / downlifter

        /// <summary>
        /// YÜKSELİŞ ve ALÇALIŞ (gerilim sesi) — aynı formül; alçalışta ilerleme u = 1−t olur (süzgeç ve perde aşağı iner, seviye sönerek başlar).
        /// Gürültü bandı: fc = 200·(8000/200)^u (log süpürme). Ton: iki sinüs (biri %0,5 detune → hafif "kayma") perdesi 220·2^(2,5u) Hz.
        /// Seviye a(u) = 0,01 + 0,99·u^2,2: yavaş yükselip sonda tepeye varır. Tremolo hızı 3 + 17u Hz: kıpırtı sıklaşınca gerilim artar.
        /// </summary>
        internal static int Riser(SfxContext c, double[] L, double[] R) { return Lift(c, L, R, false); }

        internal static int Downlifter(SfxContext c, double[] L, double[] R) { return Lift(c, L, R, true); }

        private static int Lift(SfxContext c, double[] L, double[] R, bool down)
        {
            SfxRng nl = c.Stream(1), nr = c.Stream(2);
            var bpl = new SfxBandPass(c.Rate);
            var bpr = new SfxBandPass(c.Rate);
            double lo = 200 * c.ToneFactor * c.Pitch, hi = 8000 * c.ToneFactor * c.Pitch;
            if (hi > 15000) hi = 15000;
            double ratio = hi / lo;
            double gl, gr;
            SfxMath.PanGains(c.Pan, out gl, out gr);
            gl *= 1.4142; gr *= 1.4142;
            double ph1 = 0, ph2 = 0, trem = 0;
            for (int i = 0; i < c.N; i++)
            {
                double t = i / (double)c.N;
                double u = down ? 1.0 - t : t;
                if ((i & 7) == 0)
                {
                    double fc = lo * Math.Pow(ratio, u);
                    bpl.Set(fc, 3.0);
                    bpr.Set(fc, 3.0);
                }
                double f = 220 * c.Pitch * Math.Pow(2.0, 2.5 * u);
                ph1 += TwoPi * f / c.Rate;
                ph2 += TwoPi * f * 1.005 / c.Rate;
                trem += TwoPi * (3 + 17 * u) / c.Rate;
                double tone = Math.Sin(ph1) + 0.5 * Math.Sin(ph2);
                double amp = 0.01 + 0.99 * Math.Pow(u, 2.2);
                double tr = 1.0 - 0.3 * (0.5 + 0.5 * Math.Sin(trem));
                // sağ ve sol gürültü ayrı: ses geniş duyulur; ton ortada
                L[i] = (0.8 * bpl.Step(nl.Next()) + 0.35 * tone) * amp * tr * gl;
                R[i] = (0.8 * bpr.Step(nr.Next()) + 0.35 * tone) * amp * tr * gr;
            }
            return 0;
        }

        // ------------------------------------------------------------------ bassdrop

        /// <summary>
        /// BAS DÜŞÜŞÜ (808) — "bom" diye aşağı kayan bas.
        /// Frekans f(t) = 160·(38/160)^(t^0,7) Hz: üstel süzülme (oktavlar eşit sürede iner), baştan hızlı sonra yavaş. Faz her örnekte 2π·f/fs eklenerek birikir
        /// (frekans değişirken dalga kopmaz). tanh(sürüş·sinüs): sinüsün tepeleri yassılır, 3., 5. harmonikler doğar → küçük hoparlörde de duyulur.
        /// Zarf: ilk %10 tam, sonra e^(−1,5·t). Başta 4 ms'lik kısa gürültü tıkı vuruşa "ön" verir.
        /// </summary>
        internal static int BassDrop(SfxContext c, double[] L, double[] R)
        {
            SfxRng nz = c.Stream(1);
            var lp = new SfxLowPass(c.Rate, 4000 * c.ToneFactor);
            double gl, gr;
            SfxMath.PanGains(c.Pan, out gl, out gr);
            gl *= 1.4142; gr *= 1.4142;
            double drive = 1.5 + 2.0 * c.Intensity;
            double norm = Math.Tanh(drive);
            double fStart = 160 * c.Pitch, fEnd = 38 * c.Pitch;
            double phase = 0;
            for (int i = 0; i < c.N; i++)
            {
                double t = i / (double)c.N;
                double f = fStart * Math.Pow(fEnd / fStart, Math.Pow(t, 0.7));
                phase += TwoPi * f / c.Rate;
                double body = Math.Tanh(drive * Math.Sin(phase)) / norm;
                double env = t < 0.1 ? 1.0 : Math.Exp(-1.5 * (t - 0.1));
                double sec = i / (double)c.Rate;
                double click = lp.Step(nz.Next()) * 0.6 * Math.Exp(-sec / 0.004);
                double v = body * env + click;
                L[i] = v * gl; R[i] = v * gr;
            }
            return 0;
        }

        // ------------------------------------------------------------------ glitch

        /// <summary>
        /// GLITCH — bozuk dijital kekeleme.
        /// 1) Malzeme: testere dalgası (2·frac(faz)−1: tiz, vızıltılı), perdesi her 25-60 ms'de bir rastgele bir oran seçer (0,75; 1; 1,25; 1,5; 2; 3) + biraz gürültü.
        /// 2) Dilimleme: 15-50 ms'lik dilimler alınır, her biri 1-4 kez art arda yazılır (kekeleme); %15'i susturulur; her dilimin konumu rastgele sağa/sola atılır.
        /// 3) Bit azaltma: örnek yuvarlanır → round(x·2^(b−1))/2^(b−1), b = 8 − 4·şiddet (kaba, cızırtılı); örnek tutma: her N. örnek tekrarlanır (demir gibi tizlik).
        /// </summary>
        internal static int Glitch(SfxContext c, double[] L, double[] R)
        {
            SfxRng mat = c.Stream(1), cut = c.Stream(2), pan = c.Stream(3);
            int n = c.N;
            var material = new double[n];
            double ph = 0;
            int left = 0;
            double ratio = 1;
            double[] ratios = { 0.75, 1.0, 1.25, 1.5, 2.0, 3.0 };
            for (int i = 0; i < n; i++)
            {
                if (left <= 0)
                {
                    ratio = ratios[mat.Int(ratios.Length)];
                    left = (int)(mat.Range(25, 60) * c.Rate / 1000.0);
                }
                left--;
                ph += 220 * c.Pitch * ratio / c.Rate;
                ph -= Math.Floor(ph);
                material[i] = 0.7 * (2 * ph - 1) + 0.3 * mat.Next();
            }

            var mono = new double[n];
            var posAt = new double[n];
            int src = 0, dst = 0;
            int edge = Math.Max(1, c.Rate / 2000);   // 0,5 ms
            while (dst < n)
            {
                int len = Math.Max(8, (int)(cut.Range(15, 50) * c.Rate / 1000.0));
                int repeats = 1 + cut.Int(4);
                bool silent = cut.Range(0, 1) < 0.15;
                double pos = SfxMath.Clamp(c.Pan + 0.6 * pan.Next(), -1, 1);
                for (int r = 0; r < repeats && dst < n; r++)
                {
                    for (int k = 0; k < len && dst < n; k++, dst++)
                    {
                        int s = src + k;
                        double v = s < n ? material[s] : 0;
                        double w = k < edge ? (double)k / edge : (len - 1 - k < edge ? (double)(len - 1 - k) / edge : 1.0);
                        mono[dst] = silent ? 0 : v * w;
                        posAt[dst] = pos;
                    }
                }
                src += len;
                if (src >= n) src = 0;
            }

            int bits = 8 - (int)Math.Round(4 * c.Intensity);
            double levels = Math.Pow(2, bits - 1);
            int hold = 1 + (int)(c.Intensity * 4);
            double held = 0;
            for (int i = 0; i < n; i++)
            {
                if (i % hold == 0) held = Math.Round(mono[i] * levels) / levels;
                double gl, gr;
                SfxMath.PanGains(posAt[i], out gl, out gr);
                L[i] = held * gl * 1.4142; R[i] = held * gr * 1.4142;
            }
            return 0;
        }

        // ------------------------------------------------------------------ shutter

        /// <summary>
        /// DEKLANŞÖR — fotoğraf makinesi "tık-tık".
        /// Her tık üç kısa parçanın toplamı: (a) bant geçirilmiş gürültü patlaması, zarf e^(−τ/5 ms) (mekanik "tak"); (b) 190 Hz sinüs, zarf e^(−τ/18 ms) (gövde "tok");
        /// (c) 3,4 ve 5,1 kHz sinüsler, zarf e^(−τ/8 ms) (metal çınlama). İlk tık ayna kalkması (6 ms), ikincisi 95 ms sonra perde kapanması (daha tiz, %70 güç).
        /// </summary>
        internal static int Shutter(SfxContext c, double[] L, double[] R)
        {
            SfxRng nz = c.Stream(1);
            var bp1 = new SfxBandPass(c.Rate);
            var bp2 = new SfxBandPass(c.Rate);
            bp1.Set(3000 * c.ToneFactor * c.Pitch, 2.5);
            bp2.Set(4200 * c.ToneFactor * c.Pitch, 2.5);
            double gl, gr;
            SfxMath.PanGains(c.Pan, out gl, out gr);
            gl *= 1.4142; gr *= 1.4142;
            int t1 = c.Rate * 6 / 1000, t2 = t1 + c.Rate * 95 / 1000;
            for (int i = 0; i < c.N; i++)
            {
                double v = 0;
                double x = nz.Next();
                double a = bp1.Step(x), b = bp2.Step(x);
                if (i >= t1)
                {
                    double tau = (i - t1) / (double)c.Rate;
                    v += 1.0 * (a * Math.Exp(-tau / 0.005) * 1.6
                        + Math.Sin(TwoPi * 190 * c.Pitch * tau) * Math.Exp(-tau / 0.018) * 0.8
                        + (Math.Sin(TwoPi * 3400 * c.Pitch * tau) + 0.6 * Math.Sin(TwoPi * 5100 * c.Pitch * tau)) * Math.Exp(-tau / 0.008) * 0.25);
                }
                if (i >= t2)
                {
                    double tau = (i - t2) / (double)c.Rate;
                    v += 0.7 * (b * Math.Exp(-tau / 0.005) * 1.6
                        + Math.Sin(TwoPi * 230 * c.Pitch * tau) * Math.Exp(-tau / 0.014) * 0.8
                        + (Math.Sin(TwoPi * 4200 * c.Pitch * tau) + 0.6 * Math.Sin(TwoPi * 6100 * c.Pitch * tau)) * Math.Exp(-tau / 0.008) * 0.25);
                }
                L[i] = v * gl; R[i] = v * gr;
            }
            return 0;
        }

        // ------------------------------------------------------------------ swoosh_rev

        /// <summary>
        /// TERS SES — sessizlikten yükselip birden kesilen "ssshh-t" (ters çalınan zil gibi).
        /// Geniş bantlı (Q 0,8) gürültü, merkezi 1200 → 8000 Hz süpürülen süzgeçten geçer. Zarf u³: başta neredeyse sessiz, sonda hızla tepeye çıkar,
        /// tepedeyken kesilir (zili tersine çalmak: önce sessiz, en sonda vuruş). Sol ve sağ gürültü ayrı: ses geniş duyulur.
        /// </summary>
        internal static int SwooshRev(SfxContext c, double[] L, double[] R)
        {
            SfxRng nl = c.Stream(1), nr = c.Stream(2);
            var bpl = new SfxBandPass(c.Rate);
            var bpr = new SfxBandPass(c.Rate);
            double lo = 1200 * c.ToneFactor * c.Pitch, hi = 8000 * c.ToneFactor * c.Pitch;
            if (hi > 15000) hi = 15000;
            double ratio = hi / lo;
            double gl, gr;
            SfxMath.PanGains(c.Pan, out gl, out gr);
            gl *= 1.4142; gr *= 1.4142;
            for (int i = 0; i < c.N; i++)
            {
                double u = i / (double)c.N;
                if ((i & 7) == 0)
                {
                    double fc = lo * Math.Pow(ratio, u);
                    bpl.Set(fc, 0.8);
                    bpr.Set(fc, 0.8);
                }
                double env = u * u * u;
                L[i] = bpl.Step(nl.Next()) * env * gl;
                R[i] = bpr.Step(nr.Next()) * env * gr;
            }
            return 0;
        }
    }
}
