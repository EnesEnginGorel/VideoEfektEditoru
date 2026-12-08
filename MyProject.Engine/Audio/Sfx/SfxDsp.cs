using System;

namespace MyProject.Engine.Audio.Sfx
{
    // G76: ses efektlerinin yapı taşları. Hepsi saf C# (ffmpeg, System.Random, WinForms yok) ve belirlenimlidir:
    // aynı tohum + aynı ayar = aynı örnekler. Her sınıfın yorumunda "kulağa ne gibi gelir ve hangi matematik bunu yapar" yazar.

    /// <summary>
    /// Tohumlu rastgele sayı üreteci (xorshift32): her adımda 32 bitlik sayıyı üç kez kaydırıp kendisiyle XOR'lar.
    /// Kulağa "beyaz gürültü" (fışıltı) gibi gelir: her örnek bir öncekinden bağımsızdır, bütün frekanslar eşit güçtedir.
    /// System.Random yerine bu kullanılır, çünkü aynı tohum her makinede ve her sürümde aynı diziyi verir.
    /// </summary>
    internal sealed class SfxRng
    {
        private uint _s;

        public SfxRng(uint seed, uint layer)
        {
            // Katman numarası tohumla karıştırılır: aynı tohumlu iki katman (ör. sağ ve sol gürültü) farklı dizi üretir
            _s = unchecked(seed * 2654435761u + layer * 40503u + 12345u);
            if (_s == 0) _s = 2463534242u;
            for (int i = 0; i < 16; i++) Next();   // yakın tohumların ilk sayıları birbirine benzemesin
        }

        /// <summary>−1..+1 arası düzgün dağılımlı sayı.</summary>
        public double Next()
        {
            _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5;
            return _s / 2147483648.0 - 1.0;
        }

        /// <summary>[lo, hi) arası düzgün sayı.</summary>
        public double Range(double lo, double hi) { return lo + (hi - lo) * (Next() + 1.0) * 0.5; }

        /// <summary>[0, count) arası tamsayı.</summary>
        public int Int(int count) { return Math.Min(count - 1, (int)((Next() + 1.0) * 0.5 * count)); }
    }

    /// <summary>
    /// Durum değişkenli (TPT) süzgeç: gelen sesin yalnız merkez frekansı çevresindeki bandı geçirir.
    /// Kulağa "gürültünün tonunu seçmek" gibi gelir: merkez düşükken boğuk uğultu, yüksekken tiz fışıltı; Q büyüdükçe bant daralır ve ıslığa benzer.
    /// Süzgecin frekansı her örnekte değiştirilebilir (süpürme = whoosh'un temeli) ve bu yapı frekans değişirken de patlamaz (kararlıdır).
    /// Matematik: g = tan(π·fc/fs) dijital integratörün kazancıdır; k = 1/Q sönümleme; çıkış = k·(band) → merkezde kazanç 1.
    /// </summary>
    internal sealed class SfxBandPass
    {
        private double _g = 0.1, _k = 1, _a1, _a2, _a3, _ic1, _ic2;
        private readonly int _rate;

        public SfxBandPass(int rate) { _rate = rate; Set(1000, 1); }

        public void Set(double hz, double q)
        {
            if (hz < 20) hz = 20;
            double max = _rate * 0.45;
            if (hz > max) hz = max;
            _g = Math.Tan(Math.PI * hz / _rate);
            _k = 1.0 / q;
            _a1 = 1.0 / (1.0 + _g * (_g + _k));
            _a2 = _g * _a1;
            _a3 = _g * _a2;
        }

        public double Step(double x)
        {
            double v3 = x - _ic2;
            double v1 = _a1 * _ic1 + _a2 * v3;
            double v2 = _ic2 + _a2 * _ic1 + _a3 * v3;
            _ic1 = 2 * v1 - _ic1;
            _ic2 = 2 * v2 - _ic2;
            return _k * v1;
        }
    }

    /// <summary>
    /// Tek kutuplu alçak geçiren süzgeç: y += a·(x − y). Hızlı titreşimleri yumuşatır; kulağa "boğuk, perdeli" gelir.
    /// Gürültüden geçirilince tiz fışıltı gider, alçak "uğultu/gümleme" kalır (darbenin kuyruğu böyle yapılır).
    /// </summary>
    internal sealed class SfxLowPass
    {
        private double _y, _a;
        private readonly int _rate;

        public SfxLowPass(int rate, double hz) { _rate = rate; Set(hz); }

        public void Set(double hz) { _a = 1.0 - Math.Exp(-2 * Math.PI * hz / _rate); }

        public double Step(double x) { _y += _a * (x - _y); return _y; }
    }

    internal static class SfxMath
    {
        /// <summary>Yarım ton → frekans çarpanı: 12 yarım ton = bir oktav = frekans iki katı.</summary>
        public static double Semitones(double st) { return Math.Pow(2.0, st / 12.0); }

        /// <summary>Eşit güçlü kaydırma: konum −1 (sol) .. +1 (sağ). Ortada iki kanal da √½ ≈ 0,707 (toplam güç sabit, ses yer değiştirirken kısılmaz).</summary>
        public static void PanGains(double pos, out double left, out double right)
        {
            if (pos < -1) pos = -1;
            if (pos > 1) pos = 1;
            double angle = (pos + 1.0) * Math.PI / 4.0;
            left = Math.Cos(angle);
            right = Math.Sin(angle);
        }

        public static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }

        /// <summary>Kübik yumuşatma: 0..1 → 0..1, uçlarda yatay (hızlanıp yavaşlayan geçiş).</summary>
        public static double Smooth(double t)
        {
            t = Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }
    }
}
