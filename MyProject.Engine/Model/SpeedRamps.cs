using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Linq;

namespace MyProject.Engine
{
    /// <summary>Hız rampasının bir noktası: klibin yerel süresinin U oranında (0–1) hız V; buradan sonraki parça Ease eğrisiyle ilerler.</summary>
    public sealed class SpeedRampPoint
    {
        public double U { get; private set; }
        public double V { get; private set; }
        public string Ease { get; private set; }

        public SpeedRampPoint(double u, double v, string ease)
        {
            U = u;
            V = v;
            Ease = ease;
        }
    }

    /// <summary>
    /// G68 hazır hız rampası (AMV'nin "yavaşla – hızlan" hareketi). Hız eğrisi klibin süresine ORANLA tanımlıdır, böylece 1 saniyelik de
    /// 20 saniyelik klipte de aynı şekli verir. Uygulayan komut: applySpeedRamp.
    ///
    /// Formülün gözle yaptığı: hız eğrisinin ALTINDAKİ ALAN = kaynakta kat edilen süre. Rampa kaynağın aynı parçasını gösterir, yalnız
    /// zamanı eğip büker: ortalama hız 0,5 ise klip iki kat uzar (alan sabit, taban kısalınca yükseklik artar; yükseklik azalınca taban uzar).
    /// Bu yüzden yeni süre = kaynak süresi / ortalama hız.
    /// </summary>
    public sealed class SpeedRamp
    {
        public string Code { get; private set; }
        public string Name { get { return NameText.Text; } }
        /// <summary>Ad ve açıklama, çeviri anahtarlı (G87).</summary>
        public MessageText NameText { get; private set; }
        public MessageText SummaryText { get; private set; }
        /// <summary>Kısa açıklama (hız değerleriyle).</summary>
        public string Summary { get { return SummaryText.Text; } }
        public IReadOnlyList<SpeedRampPoint> Points { get; private set; }

        internal SpeedRamp(string code, MessageText name, MessageText summary, params SpeedRampPoint[] points)
        {
            Code = code;
            NameText = name;
            SummaryText = summary;
            Points = points;
        }

        /// <summary>Rampanın en yavaş ve en hızlı değeri.</summary>
        public double MinSpeed { get { return Points.Min(p => p.V); } }
        public double MaxSpeed { get { return Points.Max(p => p.V); } }

        /// <summary>lengthMs süreli bir parçaya yayılmış hız anahtarları (yerel ms, başı 0 + offsetMs).</summary>
        public List<Keyframe> BuildKeys(long lengthMs, long offsetMs = 0)
        {
            var keys = new List<Keyframe>();
            foreach (SpeedRampPoint p in Points)
            {
                long t = offsetMs + (long)Math.Round(p.U * lengthMs, MidpointRounding.AwayFromZero);
                if (keys.Count > 0 && t <= keys[keys.Count - 1].TMs) t = keys[keys.Count - 1].TMs + 1;   // çok kısa parçada iki nokta çakışmasın
                keys.Add(new Keyframe { TMs = t, V = p.V, Ease = p.Ease });
            }
            return keys;
        }

        private double _average;

        /// <summary>Eğrinin altındaki alanın genişliğe oranı (ortalama hız). Bir kez sayısal olarak hesaplanır.</summary>
        public double AverageSpeed
        {
            get
            {
                if (_average == 0)
                {
                    const long span = 10000;
                    _average = Animatable.Integrate(1.0, BuildKeys(span), span) / span;
                }
                return _average;
            }
        }

        /// <summary>u (0–1) noktasındaki hız: arayüzdeki küçük eğri resmi bununla çizilir.</summary>
        public double Sample(double u)
        {
            const long span = 10000;
            return Animatable.Evaluate(1.0, BuildKeys(span), (double)Math.Max(0.0, Math.Min(1.0, u)) * span);
        }
    }

    /// <summary>G68: hazır rampaların listesi (komut, arayüz menüsü ve belgeler aynı listeyi okur).</summary>
    public static class SpeedRamps
    {
        /// <summary>Rampayı kaldıran özel kod: hız anahtarları silinir, klip 1× olur.</summary>
        public const string None = "none";

        private static readonly SpeedRamp[] List =
        {
            new SpeedRamp("slowFast", Msg.T("engine.ramp.slowFast", "Yavaşla → hızlan"), Msg.T("engine.ramp.slowFastSummary", "1× → 0,25× → 1×"),
                new SpeedRampPoint(0.0, 1.0, "smooth"), new SpeedRampPoint(0.5, 0.25, "smooth"), new SpeedRampPoint(1.0, 1.0, "linear")),
            new SpeedRamp("montage", Msg.T("engine.ramp.montage", "Montaj"), Msg.T("engine.ramp.montageSummary", "1× → 3× → 0,3× → 1×"),
                new SpeedRampPoint(0.0, 1.0, "smooth"), new SpeedRampPoint(0.28, 3.0, "smooth"), new SpeedRampPoint(0.65, 0.3, "smooth"),
                new SpeedRampPoint(1.0, 1.0, "linear")),
            new SpeedRamp("hero", Msg.T("engine.ramp.hero", "Kahraman"), Msg.T("engine.ramp.heroSummary", "1× → 0,2× (uzun tut) → 1×"),
                new SpeedRampPoint(0.0, 1.0, "smooth"), new SpeedRampPoint(0.2, 0.2, "linear"), new SpeedRampPoint(0.8, 0.2, "smooth"),
                new SpeedRampPoint(1.0, 1.0, "linear")),
            new SpeedRamp("flashForward", Msg.T("engine.ramp.flashForward", "Flaş ileri"), Msg.T("engine.ramp.flashForwardSummary", "1× → 4× → 1×"),
                new SpeedRampPoint(0.0, 1.0, "inCubic"), new SpeedRampPoint(0.5, 4.0, "outCubic"), new SpeedRampPoint(1.0, 1.0, "linear")),
            new SpeedRamp("slowStop", Msg.T("engine.ramp.slowStop", "Yavaşça dur"), Msg.T("engine.ramp.slowStopSummary", "1× → 0,15×"),
                new SpeedRampPoint(0.0, 1.0, "smooth"), new SpeedRampPoint(1.0, 0.15, "linear")),
            new SpeedRamp("speedIn", Msg.T("engine.ramp.speedIn", "Hızlanarak gir"), Msg.T("engine.ramp.speedInSummary", "0,3× → 1×"),
                new SpeedRampPoint(0.0, 0.3, "smooth"), new SpeedRampPoint(0.7, 1.0, "linear"), new SpeedRampPoint(1.0, 1.0, "linear"))
        };

        public static IReadOnlyList<SpeedRamp> All { get { return List; } }

        public static IEnumerable<string> Codes { get { return List.Select(r => r.Code); } }

        public static SpeedRamp Find(string code)
        {
            return List.FirstOrDefault(r => r.Code == code);
        }
    }
}
