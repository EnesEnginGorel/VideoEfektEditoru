// Kaynak: https://github.com/glslify/glsl-easings, MIT (docs\LISANSLAR.md)
using System;
using System.Collections.Generic;
using System.Linq;

namespace MyProject.Effects
{
    /// <summary>Eğri kataloğunda bir satır (listCurves sorgusu ve galeri kullanır).</summary>
    public sealed class EasingInfo
    {
        public string Name { get; set; }
        /// <summary>classic | sine | quad | cubic | quart | quint | expo | circ | back | elastic | bounce | custom</summary>
        public string Family { get; set; }
        /// <summary>in | out | inOut | classic | custom</summary>
        public string Kind { get; set; }
        public string Description { get; set; }
        /// <summary><see cref="Description"/>, çeviri anahtarlı (G87).</summary>
        public MessageText DescriptionText { get; set; }
    }

    /// <summary>
    /// TEK eğri kütüphanesi: zarfın yükseliş/sönümü ve keyframe parçaları aynı fonksiyonları kullanır.
    /// Eğri = "zamanın şekli": u (0..1, parçada geçen sürenin oranı) → ilerleme (0..1).
    ///   in    = yavaş başlar, hızlı biter (ivmelenir)
    ///   out   = hızlı başlar, yavaş biter (yavaşlar, "vuruş" hissi)
    ///   inOut = yavaş başlar, ortada hızlanır, yavaş biter
    /// Adlar tam eşleşir (büyük/küçük harf duyarlı): inQuad, outBack, inOutElastic… ve cubic-bezier(x1, y1, x2, y2).
    /// back/elastic gibi eğriler 0..1 dışına taşar (hedefi aşıp döner); bu kasıtlıdır.
    /// </summary>
    public static class Easing
    {
        public const string DefaultName = "linear";

        private static readonly string[] ClassicNames = { "linear", "smooth", "exp", "bounce", "step" };
        private static readonly string[] FamilyNames = { "sine", "quad", "cubic", "quart", "quint", "expo", "circ", "back", "elastic", "bounce" };

        private static readonly Dictionary<string, Func<double, double>> Table = new Dictionary<string, Func<double, double>>(StringComparer.Ordinal);
        private static readonly List<EasingInfo> Infos = new List<EasingInfo>();
        private static readonly List<string> NameList = new List<string>();

        // ---------------------------------------------------------------- Klasik (eski) eğriler

        // exp sönümü x=1'de tam 0 olsun diye: E(x) = (e^(-ln100·x) - 0.01) / 0.99
        // x=0 → 1, x=1 → 0; arada hızlı düşüp uzun bir kuyruk bırakır (darbe hissi).
        private static readonly double Ln100 = Math.Log(100.0);

        private static double Exp(double x)
        {
            return (Math.Exp(-Ln100 * x) - 0.01) / 0.99;
        }

        /// <summary>
        /// Eski dört sönüm eğrisinin (exp/linear/smooth/bounce) 1→0 inen DEĞERİ, bugünkü ifadelerle AYNEN.
        /// Zarf bunu doğrudan kullanır (1 − ilerleme diye çift çevirmek son bitte fark yapar). Bilinmeyen ad → exp.
        /// </summary>
        internal static double ClassicDecay(string name, double u)
        {
            switch (name)
            {
                case "linear": return 1.0 - u;                              // düz iniş
                case "smooth": return 1.0 - u * u * (3.0 - 2.0 * u);         // yumuşak başla, yumuşak bit (smoothstep)
                case "bounce": return Exp(u) * Math.Abs(Math.Cos(3.0 * Math.PI * u)); // sönerken iki kez seker
                default: return Exp(u);
            }
        }

        /// <summary>Zarfın sönüm eğrisi olarak "eski dört ad" mı (bit uyumlu yol)?</summary>
        internal static bool IsClassicDecay(string name)
        {
            return name == "exp" || name == "linear" || name == "smooth" || name == "bounce";
        }

        // Eski keyframe motoru eğriyi 1 000 000 ms'lik bir zarfın sönümü olarak hesaplıyordu: u önce ms'ye çarpılıp geri
        // bölünüyordu (son bitte 1 ulp fark yapabilir). Bit uyumu için aynı yuvarlamayı koruruz.
        private const double LegacySpan = 1000000.0;

        private static double ClassicProgress(string name, double u)
        {
            double uu = (u * LegacySpan) / LegacySpan;
            return 1.0 - ClassicDecay(name, uu);
        }

        // ---------------------------------------------------------------- Penner aileleri
        // Her aile: in (yavaş başla), out (yavaş bit), inOut (ikisi). in(u) = 1 − out(1 − u).

        private static void AddFamily(string family, Func<double, double> inF, Func<double, double> outF, Func<double, double> inOutF)
        {
            string cap = char.ToUpperInvariant(family[0]) + family.Substring(1);
            Table["in" + cap] = inF;
            Table["out" + cap] = outF;
            Table["inOut" + cap] = inOutF;
        }

        // Kuvvet ailesi (quad n=2, cubic 3, quart 4, quint 5): in = uⁿ — n arttıkça başlangıç daha uzun yatar, sonu daha sert.
        private static void AddPower(string family, int n)
        {
            Func<double, double> pow = x => { double r = 1.0; for (int i = 0; i < n; i++) r *= x; return r; };
            double half = Math.Pow(2.0, n - 1);   // inOut'ta ilk yarının çarpanı: 2^(n-1) · uⁿ
            AddFamily(family,
                u => pow(u),
                u => 1.0 - pow(1.0 - u),
                u => u < 0.5 ? half * pow(u) : 1.0 - pow(-2.0 * u + 2.0) / 2.0);
        }

        private const double BackS = 1.70158;   // back'in "geri çekilme" miktarı: hedefi ~%10 aşar
        private static readonly double ElasticC4 = 2.0 * Math.PI / 3.0;
        private static readonly double ElasticC5 = 2.0 * Math.PI / 4.5;

        private static double BounceOut(double u)
        {
            // Üç sekme: parçalı parabol; her sekme öncekinin ~%25'i kadar yükselir (top zıplayıp durur)
            const double n1 = 7.5625, d1 = 2.75;
            if (u < 1.0 / d1) return n1 * u * u;
            if (u < 2.0 / d1) { u -= 1.5 / d1; return n1 * u * u + 0.75; }
            if (u < 2.5 / d1) { u -= 2.25 / d1; return n1 * u * u + 0.9375; }
            u -= 2.625 / d1; return n1 * u * u + 0.984375;
        }

        static Easing()
        {
            // Klasik (eski adlar; sonuçları bugünküyle aynı)
            Table["linear"] = u => ClassicProgress("linear", u);
            Table["smooth"] = u => ClassicProgress("smooth", u);
            Table["exp"] = u => ClassicProgress("exp", u);
            Table["bounce"] = u => ClassicProgress("bounce", u);
            Table["step"] = u => 0.0;   // parça boyunca eski değerde durur, sonda birden atlar

            AddFamily("sine",
                // sine: en yumuşak ivme; neredeyse doğrusal ama uçlarda hafif yatar
                u => 1.0 - Math.Cos(u * Math.PI / 2.0),
                u => Math.Sin(u * Math.PI / 2.0),
                u => -0.5 * (Math.Cos(Math.PI * u) - 1.0));

            // quad (u²): hafif ivme. outQuad = BUGÜNKÜ zarf yükselişi 1−(1−x)² (aynı ifade → bit aynı)
            AddFamily("quad",
                u => u * u,
                u => 1.0 - (1.0 - u) * (1.0 - u),
                u => u < 0.5 ? 2.0 * u * u : 1.0 - (-2.0 * u + 2.0) * (-2.0 * u + 2.0) / 2.0);
            AddPower("cubic", 3);
            AddPower("quart", 4);
            AddPower("quint", 5);

            // expo: 2'nin kuvveti; neredeyse hiç kıpırdamaz, sonra birden fırlar (in) ya da fırlayıp uzun süre yavaşça oturur (out)
            AddFamily("expo",
                u => u <= 0.0 ? 0.0 : Math.Pow(2.0, 10.0 * u - 10.0),
                u => u >= 1.0 ? 1.0 : 1.0 - Math.Pow(2.0, -10.0 * u),
                u => u <= 0.0 ? 0.0 : u >= 1.0 ? 1.0
                    : u < 0.5 ? Math.Pow(2.0, 20.0 * u - 10.0) / 2.0
                    : (2.0 - Math.Pow(2.0, -20.0 * u + 10.0)) / 2.0);

            // circ: çeyrek daire; sonda dikey çıkar (in) ya da başta dikey kalkar (out)
            AddFamily("circ",
                u => 1.0 - Math.Sqrt(1.0 - u * u),
                u => Math.Sqrt(1.0 - (u - 1.0) * (u - 1.0)),
                u => u < 0.5
                    ? (1.0 - Math.Sqrt(1.0 - 4.0 * u * u)) / 2.0
                    : (Math.Sqrt(1.0 - (-2.0 * u + 2.0) * (-2.0 * u + 2.0)) + 1.0) / 2.0);

            // back: hedefi ~%10 aşıp geri döner (out), ya da başlamadan önce biraz geri çekilir (in) — yaylı kapı gibi
            double c1 = BackS, c3 = BackS + 1.0, c2 = BackS * 1.525;
            AddFamily("back",
                u => c3 * u * u * u - c1 * u * u,
                u => 1.0 + c3 * (u - 1.0) * (u - 1.0) * (u - 1.0) + c1 * (u - 1.0) * (u - 1.0),
                u => u < 0.5
                    ? (4.0 * u * u * ((c2 + 1.0) * 2.0 * u - c2)) / 2.0
                    : ((2.0 * u - 2.0) * (2.0 * u - 2.0) * ((c2 + 1.0) * (2.0 * u - 2.0) + c2) + 2.0) / 2.0);

            // elastic: lastik/yay — hedefin iki yanında salınıp sönerek oturur
            AddFamily("elastic",
                u => u <= 0.0 ? 0.0 : u >= 1.0 ? 1.0 : -Math.Pow(2.0, 10.0 * u - 10.0) * Math.Sin((10.0 * u - 10.75) * ElasticC4),
                u => u <= 0.0 ? 0.0 : u >= 1.0 ? 1.0 : Math.Pow(2.0, -10.0 * u) * Math.Sin((10.0 * u - 0.75) * ElasticC4) + 1.0,
                u => u <= 0.0 ? 0.0 : u >= 1.0 ? 1.0
                    : u < 0.5 ? -(Math.Pow(2.0, 20.0 * u - 10.0) * Math.Sin((20.0 * u - 11.125) * ElasticC5)) / 2.0
                    : Math.Pow(2.0, -20.0 * u + 10.0) * Math.Sin((20.0 * u - 11.125) * ElasticC5) / 2.0 + 1.0);

            // bounce (Penner): top yere düşüp üç kez zıplar ve durur (eski "bounce"tan farklı: o sönümde sekerdi)
            AddFamily("bounce",
                u => 1.0 - BounceOut(1.0 - u),
                u => BounceOut(u),
                u => u < 0.5 ? (1.0 - BounceOut(1.0 - 2.0 * u)) / 2.0 : (1.0 + BounceOut(2.0 * u - 1.0)) / 2.0);

            // Katalog (galeri sırası): klasik, sonra her aile in/out/inOut
            foreach (string n in ClassicNames)
            {
                NameList.Add(n);
                Infos.Add(new EasingInfo { Name = n, Family = "classic", Kind = "classic", Description = ClassicDescription(n).Text, DescriptionText = ClassicDescription(n) });
            }
            foreach (string f in FamilyNames)
            {
                string cap = char.ToUpperInvariant(f[0]) + f.Substring(1);
                foreach (string kind in new[] { "in", "out", "inOut" })
                {
                    string n = kind + cap;
                    NameList.Add(n);
                    Infos.Add(new EasingInfo { Name = n, Family = f, Kind = kind, Description = FamilyDescription(f, kind).Text, DescriptionText = FamilyDescription(f, kind) });
                }
            }
        }

        // ---------------------------------------------------------------- Genel yüz

        /// <summary>Galeri sırasıyla bütün hazır adlar (5 klasik + 30 Penner). cubic-bezier(...) ayrıca her yerde geçerlidir.</summary>
        public static IList<string> Names { get { return NameList.AsReadOnly(); } }

        public static IList<EasingInfo> Catalog { get { return Infos.AsReadOnly(); } }

        /// <summary>0..1 ilerleme (u ≤ 0 → 0, u ≥ 1 → 1; arada eğriye göre, taşan eğrilerde 0..1 dışına çıkabilir). Bilinmeyen ad → linear.</summary>
        public static double Progress(string name, double u)
        {
            if (u <= 0) return 0.0;
            if (u >= 1) return 1.0;
            if (name == null) name = DefaultName;
            Func<double, double> f;
            if (Table.TryGetValue(name, out f)) return f(u);
            string err;
            CubicBezier b = CubicBezier.TryGet(name, out err);
            if (b != null) return b.Solve(u);
            return Table[DefaultName](u);
        }

        /// <summary>Ad hazır listede ya da geçerli bir cubic-bezier mi? (hata metni üretmez: sıcak yolda kullanılır)</summary>
        internal static bool Exists(string name)
        {
            if (name == null) return false;
            if (Table.ContainsKey(name)) return true;
            string err;
            return name.TrimStart().StartsWith("cubic-bezier", StringComparison.Ordinal) && CubicBezier.TryGet(name, out err) != null;
        }

        public static bool IsValid(string name, out string error)
        {
            MessageText why = Problem(name);
            error = why == null ? null : why.Text;
            return why == null;
        }

        /// <summary>Eğri adı geçerliyse null, değilse açıklaması (çeviri anahtarıyla).</summary>
        public static MessageText Problem(string name)
        {
            if (name != null && Table.ContainsKey(name)) return null;
            if (name != null && name.TrimStart().StartsWith("cubic-bezier", StringComparison.Ordinal))
            {
                MessageText error;
                return CubicBezier.TryParse(name, out error) != null ? null : error;
            }
            string guess = name == null ? null : TextHelp.Closest(name, NameList);
            return Msg.Concat(
                Msg.T("engine.curve.unknownCurve", "bilinmeyen eğri '{0}'.", name),
                guess != null ? Msg.T("engine.curve.didYouMean", " Bunu mu demek istediniz: {0}?", guess) : null,
                Msg.T("engine.curve.validNames", " Geçerli adlar: {0}; ya da özel eğri: cubic-bezier(0.25, 0.1, 0.25, 1)", string.Join(", ", NameList)));
        }

        /// <summary>Eğrinin Türkçe tek cümlelik "gözle ne yapar" açıklaması (özel Bezier için genel bir cümle).</summary>
        public static string Describe(string name)
        {
            return DescribeText(name).Text;
        }

        /// <summary><see cref="Describe"/>, çeviri anahtarlı (G87).</summary>
        public static MessageText DescribeText(string name)
        {
            if (name != null)
            {
                foreach (EasingInfo i in Infos) if (i.Name == name) return i.DescriptionText;
            }
            string err;
            if (name != null && CubicBezier.TryGet(name, out err) != null)
                return Msg.T("engine.curve.describeBezier", "Özel Bezier eğrisi: iki tutamağın çektiği yolu izler (CSS cubic-bezier ile aynı).");
            return Msg.T("engine.curve.describeUnknown", "Bilinmeyen eğri.");
        }

        private static MessageText ClassicDescription(string n)
        {
            switch (n)
            {
                case "linear": return Msg.T("engine.curve.linear", "Sabit hızla ilerler; ne ivmelenir ne yavaşlar.");
                case "smooth": return Msg.T("engine.curve.smooth", "Yavaş kalkar, ortada hızlanır, yavaş oturur (smoothstep); orta noktada tam 0,5.");
                case "exp": return Msg.T("engine.curve.exp", "Hızlı başlar, hedefe yaklaştıkça uzun bir kuyrukla yavaşlar (darbe/sönüm hissi).");
                case "bounce": return Msg.T("engine.curve.bounceClassic", "Hedefe giderken iki kez geri seker (eski sönüm eğrisi); Penner outBounce'tan farklıdır.");
                default: return Msg.T("engine.curve.step", "Parça boyunca eski değerde durur, sonda birden atlar (basamak).");
            }
        }

        private static MessageText FamilyDescription(string family, string kind)
        {
            MessageText how = kind == "in" ? Msg.T("engine.curve.howIn", "yavaş başlar, sona doğru hızlanır")
                       : kind == "out" ? Msg.T("engine.curve.howOut", "hızlı başlar, sona doğru yavaşlar")
                       : Msg.T("engine.curve.howInOut", "yavaş başlar, ortada hızlanır, yavaş biter");
            switch (family)
            {
                case "sine": return Msg.T("engine.curve.sine", "Sinüs dalgası: çok yumuşak {0}.", how);
                case "quad": return Msg.T("engine.curve.quad", "İkinci derece (u²): hafifçe {0}.", how);
                case "cubic": return Msg.T("engine.curve.cubic", "Üçüncü derece (u³): belirgin biçimde {0}.", how);
                case "quart": return Msg.T("engine.curve.quart", "Dördüncü derece (u⁴): sert biçimde {0}.", how);
                case "quint": return Msg.T("engine.curve.quint", "Beşinci derece (u⁵): çok sert biçimde {0}.", how);
                case "expo": return Msg.T("engine.curve.expo", "Üstel (2'nin kuvveti): uçlardan biri neredeyse durağan, öteki fırlar — {0}.", how);
                case "circ": return Msg.T("engine.curve.circ", "Çeyrek daire: {0}; dik bir köşeyle.", how);
                case "back":
                    return kind == "in" ? Msg.T("engine.curve.backIn", "Başlamadan önce biraz geri çekilir (yay gerer), sonra fırlar.")
                         : kind == "out" ? Msg.T("engine.curve.backOut", "Hedefi yaklaşık %10 aşıp geri döner (yaylı kapı gibi).")
                         : Msg.T("engine.curve.backInOut", "Önce geri çekilir, hedefi aşar, sonra yerine oturur.");
                case "elastic":
                    return kind == "in" ? Msg.T("engine.curve.elasticIn", "Lastik gerer gibi küçük salınımlarla başlar, sonra fırlar.")
                         : kind == "out" ? Msg.T("engine.curve.elasticOut", "Hedefi aşıp lastik gibi salınarak sönerek oturur.")
                         : Msg.T("engine.curve.elasticInOut", "Başta ve sonda salınır, ortada hızla geçer.");
                default:
                    return kind == "in" ? Msg.T("engine.curve.bounceIn", "Top zıplamadan önce küçük sekmelerle başlar, sonra iner.")
                         : kind == "out" ? Msg.T("engine.curve.bounceOut", "Hedefe düşüp üç kez zıplayarak durur (top gibi).")
                         : Msg.T("engine.curve.bounceInOut", "Başta ve sonda sekerek, ortada hızla geçer.");
            }
        }
    }
}
