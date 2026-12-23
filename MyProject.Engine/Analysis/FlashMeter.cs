using System;
using System.Collections.Generic;

namespace MyProject.Engine.Analysis
{
    /// <summary>Saniyede sınırı aşan bir flaş dönemi.</summary>
    public sealed class FlashEpisode
    {
        public long StartMs { get; set; }
        public long EndMs { get; set; }
        /// <summary>Dönemdeki en yoğun 1 saniyelik pencerede ölçülen flaş sayısı.</summary>
        public int FlashesPerSecond { get; set; }
    }

    /// <summary>
    /// G86: ışığa duyarlılık ölçümü (WCAG 2.3.1 / ITU-R BT.1702'deki "genel flaş" ve "kırmızı flaş" kuralının sadeleştirilmiş hali; resmî uygunluk testi DEĞİLDİR).
    /// Gözle: ekranı 32×18 küçük kareye böl; her karenin ışığı belirgin biçimde (göreli parlaklık ≥ 0,10, koyu taraf &lt; 0,80) açılıp kapanıyor mu izle.
    /// Ekranın %25'inden fazlası aynı anda aynı yöne değişirse bir "geçiş" sayılır; art arda iki karşıt geçiş = 1 flaş; 1 saniyede 3'ten fazlası risktir.
    /// Ölçü "aynı yöne net değişim"dir (açılanlar − kararanlar &gt; %25): sarsıntı/kaydırmada karelerin yarısı açılıp yarısı kararır ve sayılmaz
    /// (bunun bedeli: ekranın iki yarısı ZIT fazda yanıp sönerse de sayılmaz).
    /// Kırmızı flaş aynı yöntemle, parlaklık yerine "doygun kırmızılık" ((R−G−B)·320, fark &gt; 20; R/(R+G+B) ≥ 0,8) ölçülür.
    /// Kareler zaman sırasıyla verilir; belirlenimlidir.
    /// </summary>
    public sealed class FlashMeter
    {
        public const int Columns = 32, Rows = 18, Cells = Columns * Rows;
        public const double AreaLimit = 0.25;
        public const int FlashesPerSecondLimit = 3;
        public const double LuminanceStep = 0.10, DarkLimit = 0.80, RedStep = 20.0, RedRatio = 0.8;
        /// <summary>Geçişin bütün karelerde aynı karede bitmesi beklenmez: bu süre içindeki değişimler birlikte sayılır (ms).</summary>
        public const long SpreadMs = 100;
        private const long Never = long.MinValue / 2;

        private static readonly double[] Linear = BuildLinear();

        private readonly int _width, _height;
        private readonly double[] _r = new double[Cells], _g = new double[Cells], _b = new double[Cells];
        private readonly int[] _count = new int[Cells];
        private readonly Channel _light = new Channel(), _red = new Channel();
        private bool _first = true;

        /// <summary>Bir ölçülen büyüklüğün (parlaklık ya da kırmızılık) hücre başına gidiş-dönüş takibi ve ekran geneli geçişleri.</summary>
        private sealed class Channel
        {
            public readonly double[] Low = new double[Cells], High = new double[Cells];
            public readonly bool[] LowSaturated = new bool[Cells], HighSaturated = new bool[Cells];
            public readonly int[] Direction = new int[Cells];   // son geçiş: +1 açıldı, −1 karardı, 0 henüz yok
            public readonly long[] UpAt = new long[Cells], DownAt = new long[Cells];
            public readonly List<long> Events = new List<long>();
            public int LastDirection;
        }

        public FlashMeter(int width, int height)
        {
            if (width < Columns || height < Rows) throw new ArgumentOutOfRangeException("width", "Flaş ölçümü için kare en az " + Columns + "x" + Rows + " olmalı, verilen " + width + "x" + height + ".");
            _width = width;
            _height = height;
        }

        private static double[] BuildLinear()
        {
            // sRGB baytı → doğrusal ışık: ekrandan göze giden gerçek ışık miktarı (bayt değeri göze göre sıkıştırılmıştır)
            var t = new double[256];
            for (int i = 0; i < 256; i++)
            {
                double v = i / 255.0;
                t[i] = v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }
            return t;
        }

        /// <summary>Sıradaki kare (BGRA). ms = karenin anı.</summary>
        public void Add(long ms, byte[] bgra)
        {
            Array.Clear(_r, 0, Cells); Array.Clear(_g, 0, Cells); Array.Clear(_b, 0, Cells); Array.Clear(_count, 0, Cells);
            for (int y = 0; y < _height; y += 2)
            {
                int row = y * Rows / _height * Columns;
                for (int x = 0; x < _width; x += 2)
                {
                    int i = (y * _width + x) * 4;
                    int c = row + x * Columns / _width;
                    _b[c] += Linear[bgra[i]]; _g[c] += Linear[bgra[i + 1]]; _r[c] += Linear[bgra[i + 2]];
                    _count[c]++;
                }
            }
            for (int c = 0; c < Cells; c++)
            {
                double n = Math.Max(1, _count[c]), r = _r[c] / n, g = _g[c] / n, b = _b[c] / n;
                double light = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                double redness = Math.Max(0, r - g - b) * 320.0;
                bool saturated = r + g + b > 1e-6 && r / (r + g + b) >= RedRatio;
                Track(_light, c, ms, light, false, LuminanceStep - 1e-9, DarkLimit, false);
                Track(_red, c, ms, redness, saturated, RedStep, double.MaxValue, true);
            }
            if (!_first) { Count(_light, ms); Count(_red, ms); }
            _first = false;
        }

        // Tek hücrenin eğrisinde "yeterince büyük" iniş/çıkışları bulur (küçük titreşimler sayılmaz)
        private void Track(Channel ch, int c, long ms, double value, bool saturated, double step, double darkLimit, bool needsSaturated)
        {
            if (_first)
            {
                ch.Low[c] = ch.High[c] = value;
                ch.LowSaturated[c] = ch.HighSaturated[c] = saturated;
                ch.UpAt[c] = ch.DownAt[c] = Never;
                return;
            }
            int d = ch.Direction[c];
            if (d >= 0 && value > ch.High[c]) { ch.High[c] = value; ch.HighSaturated[c] = saturated; }
            if (d <= 0 && value < ch.Low[c]) { ch.Low[c] = value; ch.LowSaturated[c] = saturated; }
            if (d <= 0 && value - ch.Low[c] >= step && ch.Low[c] < darkLimit && (!needsSaturated || saturated || ch.LowSaturated[c]))
            {
                ch.Direction[c] = 1; ch.UpAt[c] = ms;
                ch.High[c] = value; ch.HighSaturated[c] = saturated;
            }
            else if (d >= 0 && ch.High[c] - value >= step && value < darkLimit && (!needsSaturated || saturated || ch.HighSaturated[c]))
            {
                ch.Direction[c] = -1; ch.DownAt[c] = ms;
                ch.Low[c] = value; ch.LowSaturated[c] = saturated;
            }
        }

        // Ekran geneli: son SpreadMs içinde bir yöne NET olarak %25'ten fazla alan değiştiyse ve önceki geçişin tersiyse kaydet
        private static void Count(Channel ch, long ms)
        {
            int up = 0, down = 0;
            for (int c = 0; c < Cells; c++)
            {
                if (ms - ch.UpAt[c] <= SpreadMs) up++;
                if (ms - ch.DownAt[c] <= SpreadMs) down++;
            }
            double net = (up - down) / (double)Cells;
            int direction = net > AreaLimit ? 1 : net < -AreaLimit ? -1 : 0;
            if (direction == 0 || direction == ch.LastDirection) return;
            ch.LastDirection = direction;
            ch.Events.Add(ms);
            // sayılan değişimler tüketilir: aynı hücre geçişi ikinci kez sayılmasın
            for (int c = 0; c < Cells; c++) { ch.UpAt[c] = Never; ch.DownAt[c] = Never; }
        }

        /// <summary>Genel (parlaklık) flaş dönemleri.</summary>
        public List<FlashEpisode> General()
        {
            return Episodes(_light.Events);
        }

        /// <summary>Doygun kırmızı flaş dönemleri.</summary>
        public List<FlashEpisode> Red()
        {
            return Episodes(_red.Events);
        }

        // 1 saniyelik pencereyi her geçişten başlatır; iki karşıt geçiş = 1 flaş; sınırı aşan pencereler üst üste biniyorsa tek dönem olur
        private static List<FlashEpisode> Episodes(List<long> events)
        {
            var list = new List<FlashEpisode>();
            int j = 0;
            for (int i = 0; i < events.Count; i++)
            {
                while (j < events.Count && events[j] < events[i] + 1000) j++;
                int flashes = (j - i) / 2;
                if (flashes <= FlashesPerSecondLimit) continue;
                long end = events[j - 1];
                FlashEpisode last = list.Count > 0 ? list[list.Count - 1] : null;
                if (last != null && events[i] <= last.EndMs)
                {
                    last.EndMs = Math.Max(last.EndMs, end);
                    last.FlashesPerSecond = Math.Max(last.FlashesPerSecond, flashes);
                }
                else list.Add(new FlashEpisode { StartMs = events[i], EndMs = end, FlashesPerSecond = flashes });
            }
            return list;
        }
    }
}
