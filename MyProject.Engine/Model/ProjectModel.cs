using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // Şema 2'nin yeni parçaları. Biçimin tek tanımı docs\PROJE_BICIMI.md; JSON okuma/yazma ProjectDocument.Json.cs'te.
    // Konum/boyut 0–1 (tuvale oran), zaman tamsayı ms. Sayı alanlarının taban değeri burada; keyframe'ler sahibin Animations sözlüğünde.

    public sealed class CanvasData
    {
        public const int DefaultWidth = 1920;
        public const int DefaultHeight = 1080;
        public const string DefaultBackground = "#000000";

        public int Width { get; set; } = DefaultWidth;
        public int Height { get; set; } = DefaultHeight;
        /// <summary>"#RRGGBB" (büyük harf).</summary>
        public string Background { get; set; } = DefaultBackground;
        /// <summary>
        /// C60: VİDEOSUZ proje süresi, ms (vfxcli new --empty --duration-ms). null = yok (eski projeler; JSON'a yazılmaz).
        /// Proje süresi = bunun ile en geç biten öğenin bitişinden büyük olanı. Doluysa ve videosuzsa proje Compositor ile çizilir (arka plan = Background).
        /// </summary>
        public long? DurationMs { get; set; }
        /// <summary>G101: projenin hareket bulanıklığı varsayılanı, 0–1 (null = yok; JSON'a yazılmaz). Klip, yazı ve kamera kendi değeriyle ezebilir.</summary>
        public double? MotionBlur { get; set; }
    }

    public sealed class CropData
    {
        // Kenarlardan kesilen oran (0–1): l = soldan, t = üstten, r = sağdan, b = alttan
        public double L { get; set; }
        public double T { get; set; }
        public double R { get; set; }
        public double B { get; set; }

        public CropData Clone() { return new CropData { L = L, T = T, R = R, B = B }; }
    }

    /// <summary>Öğenin tuvaldeki yeri. x,y = merkezin tuvaldeki yeri (0–1); scale 1 = tuvale sığacak boy; opacity 0–1.</summary>
    public sealed class TransformData
    {
        public double X { get; set; } = 0.5;
        public double Y { get; set; } = 0.5;
        public double Scale { get; set; } = 1.0;
        public double RotationDeg { get; set; }
        public bool FlipH { get; set; }
        public bool FlipV { get; set; }
        public double Opacity { get; set; } = 1.0;
        /// <summary>
        /// G101 odak noktası (yalnız klip): ölçek ve dönmenin çevresinde olduğu nokta, klibin KENDİ içinde 0–1 (0,5 = merkez; ayna uygulanmışsa odak
        /// görüntüyle birlikte aynalanır). Bu nokta, klip ölçek 1 ve dönmesizken tuvalde nerede duruyorsa hep orada kalır.
        /// </summary>
        public double AnchorX { get; set; } = 0.5;
        public double AnchorY { get; set; } = 0.5;
        /// <summary>Yazı öğesinde null (yazının kırpması/aynalaması yok).</summary>
        public CropData Crop { get; set; } = new CropData();

        public TransformData Clone()
        {
            return new TransformData { X = X, Y = Y, Scale = Scale, RotationDeg = RotationDeg, FlipH = FlipH, FlipV = FlipV, Opacity = Opacity, AnchorX = AnchorX, AnchorY = AnchorY, Crop = Crop != null ? Crop.Clone() : null };
        }

        /// <summary>
        /// Klibin merkezinin (x·W, y·H)'den kayması. d = merkezden odağa vektör (ölçek 1, dönme 0). Odak yerinde kalsın diye merkez d − R·s·d kadar kayar.
        /// Odak ortadaysa tam 0: çizim eskisiyle bayt bayt aynı. fitW/fitH: klibin ölçek 1'deki boyu; sonuç aynı birimde.
        /// </summary>
        public void CenterOffset(double fitW, double fitH, double scale, double rotationDeg, out double dx, out double dy)
        {
            dx = dy = 0;
            if (AnchorX == 0.5 && AnchorY == 0.5) return;
            double ax = (AnchorX - 0.5) * fitW * (FlipH ? -1 : 1), ay = (AnchorY - 0.5) * fitH * (FlipV ? -1 : 1);
            double r = rotationDeg * System.Math.PI / 180.0, cos = System.Math.Cos(r) * scale, sin = System.Math.Sin(r) * scale;
            dx = ax - (ax * cos - ay * sin);
            dy = ay - (ax * sin + ay * cos);
        }

        public static TransformData ForText(double x, double y)
        {
            return new TransformData { X = x, Y = y, Crop = null };
        }
    }

    /// <summary>Efektin ya da klibin yalnız bir bölgeye uygulanması. x,y = merkez, w,h = boyut (0–1); feather = kenar yumuşaklığı 0–0,5.</summary>
    public sealed class MaskData
    {
        public static readonly string[] Shapes = { "rect", "ellipse" };

        public string Shape { get; set; } = "rect";
        public double X { get; set; } = 0.5;
        public double Y { get; set; } = 0.5;
        public double W { get; set; } = 1.0;
        public double H { get; set; } = 1.0;
        public double Feather { get; set; }
        /// <summary>true = bölgenin DIŞINA uygula.</summary>
        public bool Invert { get; set; }

        public MaskData Clone() { return new MaskData { Shape = Shape, X = X, Y = Y, W = W, H = H, Feather = Feather, Invert = Invert }; }
    }

    /// <summary>
    /// Video/ses/görüntü klibi. Kaynağın [InMs, OutMs) aralığını zaman çizgisinde StartMs'ten başlatır.
    /// Görüntü (image) klibinde in/out YOK, DurationMs var. Ses izindeki klipte Transform/Effects/Mask yok (null).
    /// G59: ÜRETİCİ klibinde Media null, <see cref="Generator"/> dolu (kaynak dosya değil formül); görüntü klibi gibi DurationMs dolu.
    /// </summary>
    public sealed class ClipItem : IAnimatable
    {
        public string Id { get; set; }
        /// <summary>Medya havuzundaki kimlik ("md_1"). Üretici klipte null.</summary>
        public string Media { get; set; }
        /// <summary>
        /// G59: üretici (null = eski klip: kaynağı medya). Kendi kalıcı kimliği vardır (fx_N): setParam, setKeyframe, setModulator onu bu kimlikle bulur.
        /// Zarfı yoktur (klip boyunca tam güç): Envelope bellekte klip süresinden türetilir, belgeye yazılmaz; zaman klibin yerel zamanıdır.
        /// </summary>
        public EffectItem Generator { get; set; }
        public long StartMs { get; set; }
        public long InMs { get; set; }
        public long OutMs { get; set; }
        /// <summary>Yalnız görüntü klibinde (ve G68 donmuş parçada, G59 üretici klibinde) dolu; video/ses klibinde null.</summary>
        public long? DurationMs { get; set; }
        /// <summary>
        /// G68 DONMUŞ PARÇA: doluysa klip, video medyasının bu KAYNAK anındaki (ms) tek karesini <see cref="DurationMs"/> boyunca gösterir.
        /// Görüntü klibi gibi davranır: in/out, hız ve ses yoktur. null = normal klip (eski projeler).
        /// </summary>
        public long? FreezeAtMs { get; set; }
        /// <summary>
        /// G68 TERS OYNATMA: kaynak [InMs, OutMs) aralığı sondan başa oynar (SourceMs = OutMs − ∫hız). Hız ve hız rampası aynen çalışır.
        /// false belgeye yazılmaz. Görüntü/üretici/donmuş klipte anlamsızdır.
        /// </summary>
        public bool Reverse { get; set; }
        /// <summary>Oynatma hızı 0,1–10 (keyframe'li olabilir). 2 = iki kat hızlı.</summary>
        public double Speed { get; set; } = 1.0;
        public TransformData Transform { get; set; }
        public double Volume { get; set; } = 1.0;
        public long FadeInMs { get; set; }
        public long FadeOutMs { get; set; }
        /// <summary>Yalnız bu klibe uygulanan efektler. startMs'leri KLİBİN başına göredir (klip taşınınca efektler de gider).</summary>
        public List<EffectItem> Effects { get; set; }
        /// <summary>G57-B: karışım modu (BlendModes.Names); "normal" belgede yazılmaz.</summary>
        public string Blend { get; set; } = BlendModes.Normal;
        /// <summary>G101: klibin kendi hareketinden doğan bulanıklık, 0–1 (1 = 360° deklanşör). null = projenin varsayılanı (Canvas.MotionBlur); belgeye yazılmaz.</summary>
        public double? MotionBlur { get; set; }
        public MaskData Mask { get; set; }
        public Dictionary<string, List<Keyframe>> Animations { get; } = new Dictionary<string, List<Keyframe>>(System.StringComparer.Ordinal);
        public List<ModulatorSpec> Modulators { get; } = new List<ModulatorSpec>();

        /// <summary>
        /// "Süreli klip" mi (kaynak zamanı yok; süre DurationMs): görüntü klibi VE G59 üretici klibi. Hız, in/out, ses gibi video kuralları ikisinde de uygulanmaz.
        /// Medya dosyasına erişecek kod ayrıca <see cref="IsGenerator"/>'a bakmalı (üretici klipte Media null).
        /// </summary>
        public bool IsImage { get { return DurationMs.HasValue; } }
        /// <summary>G59: kaynağı formül olan klip mi.</summary>
        public bool IsGenerator { get { return Generator != null; } }
        public bool IsAudioOnly { get { return Transform == null; } }
    }

    /// <summary>Yazı öğesi. Text düz metindir ("{…}" yer tutucuları olduğu gibi saklanır); Style serbest nesne (sonraki görev doldurur).</summary>
    public sealed class TextItem : IAnimatable
    {
        public string Id { get; set; }
        public string Text { get; set; }
        public long StartMs { get; set; }
        public long DurationMs { get; set; }
        public TransformData Transform { get; set; } = TransformData.ForText(0.5, 0.85);
        public JObject Style { get; set; } = new JObject();
        /// <summary>G57-B: karışım modu (BlendModes.Names); "normal" belgede yazılmaz.</summary>
        public string Blend { get; set; } = BlendModes.Normal;
        /// <summary>G101: yazının kendi hareketinden doğan bulanıklık, 0–1. null = projenin varsayılanı.</summary>
        public double? MotionBlur { get; set; }
        /// <summary>G44: kelime kelime altyazı (isteğe bağlı; null = yok). Zamanlar öğenin başına göre; varsa ekranda Text yerine kelimeler dizilir.</summary>
        public List<TextWord> Words { get; set; }
        public Dictionary<string, List<Keyframe>> Animations { get; } = new Dictionary<string, List<Keyframe>>(System.StringComparer.Ordinal);
        public List<ModulatorSpec> Modulators { get; } = new List<ModulatorSpec>();
    }

    /// <summary>Titreme: amp = tuvalin kısa kenarına oranla en büyük kayma (0–1), freq = saniyedeki salınım (Hz), seed = tohum.</summary>
    public sealed class ShakeData
    {
        public double Amp { get; set; }
        public double Freq { get; set; } = 8.0;
        public int Seed { get; set; } = 1;
    }

    /// <summary>Tüm tuvale uygulanan kamera: x,y = bakılan nokta (0–1), zoom 1 = olduğu gibi. Keyframe tMs'i PROJE başından.</summary>
    public sealed class CameraData : IAnimatable
    {
        public const string Id = "camera";

        public double X { get; set; } = 0.5;
        public double Y { get; set; } = 0.5;
        public double Zoom { get; set; } = 1.0;
        public double RotationDeg { get; set; }
        public ShakeData Shake { get; set; } = new ShakeData();
        /// <summary>G101: kamera hareketinden doğan bulanıklık, 0–1. null = projenin varsayılanı. Duran kamerada etkisizdir (IsDefault'a girmez).</summary>
        public double? MotionBlur { get; set; }
        public Dictionary<string, List<Keyframe>> Animations { get; } = new Dictionary<string, List<Keyframe>>(System.StringComparer.Ordinal);
        public List<ModulatorSpec> Modulators { get; } = new List<ModulatorSpec>();

        public bool IsDefault
        {
            get { return X == 0.5 && Y == 0.5 && Zoom == 1.0 && RotationDeg == 0 && Shake.Amp == 0 && Animations.Count == 0 && Modulators.Count == 0; }
        }
    }

    /// <summary>Kombo grubu: yalnız kimlik listesi (öğeler yerinde durur). Bir öğe en fazla bir gruptadır.</summary>
    public sealed class ItemGroup
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public List<string> Items { get; set; } = new List<string>();
        public int? SourcePackId { get; set; }
        /// <summary>G95: grubu üreten komut (yalnız placeOnBeats "layer":"free"); null = düz grup, JSON'a yazılmaz.</summary>
        public GroupRecipe Recipe { get; set; }
    }

    /// <summary>Timeline.ActiveAt sonucu: o anda etkin olan her şey, iz sırasıyla (alttan üste).</summary>
    public sealed class ActiveSet
    {
        public long AtMs { get; internal set; }
        public List<ActiveClip> Clips { get; } = new List<ActiveClip>();
        /// <summary>Effects izlerindeki etkin efekt öğeleri (iz sırası, sonra zincir sırası).</summary>
        public List<ActiveEffect> Effects { get; } = new List<ActiveEffect>();
        public List<ActiveText> Texts { get; } = new List<ActiveText>();
    }

    public sealed class ActiveClip
    {
        public int TrackIndex { get; internal set; }
        public Track Track { get; internal set; }
        public ClipItem Clip { get; internal set; }
        /// <summary>Klibin yerel zamanı (AtMs − StartMs): keyframe'ler bununla okunur.</summary>
        public long LocalMs { get; internal set; }
        /// <summary>Kaynakta okunacak an (hız dahil); görüntü klibinde LocalMs.</summary>
        public double SourceMs { get; internal set; }
        /// <summary>Bu klibin o anda etkin olan kendi efektleri.</summary>
        public List<EffectItem> Effects { get; } = new List<EffectItem>();
    }

    public sealed class ActiveEffect
    {
        public int TrackIndex { get; internal set; }
        public EffectItem Item { get; internal set; }
        public long LocalMs { get; internal set; }
    }

    public sealed class ActiveText
    {
        public int TrackIndex { get; internal set; }
        public TextItem Item { get; internal set; }
        public long LocalMs { get; internal set; }
    }
}
