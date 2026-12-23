using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using MyProject.Effects;
using SkiaSharp;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// Kaynak pikseli → hedef pikseli dönüşümü (double, 2×3): hedef = (Ax·x + Bx·y + Tx, Ay·x + By·y + Ty).
    /// </summary>
    internal struct Affine
    {
        public double Ax, Bx, Tx, Ay, By, Ty;

        /// <summary>T(cx, cy) · R(derece, saat yönü) · S(sx, sy) · T(−px, −py): önce (px, py) orijine alınır, ölçeklenir, döner, sonra (cx, cy)'ye taşınır.</summary>
        public static Affine Place(double cx, double cy, double rotDeg, double sx, double sy, double px, double py)
        {
            double r = rotDeg * Math.PI / 180.0, cos = Math.Cos(r), sin = Math.Sin(r);
            var m = new Affine { Ax = cos * sx, Bx = -sin * sy, Ay = sin * sx, By = cos * sy };
            m.Tx = cx - m.Ax * px - m.Bx * py;
            m.Ty = cy - m.Ay * px - m.By * py;
            return m;
        }

        public void Map(double x, double y, out double X, out double Y)
        {
            X = Ax * x + Bx * y + Tx;
            Y = Ay * x + By * y + Ty;
        }

        public Affine Inverse()
        {
            double d = Ax * By - Bx * Ay;
            var m = new Affine { Ax = By / d, Bx = -Bx / d, Ay = -Ay / d, By = Ax / d };
            m.Tx = -(m.Ax * Tx + m.Bx * Ty);
            m.Ty = -(m.Ay * Tx + m.By * Ty);
            return m;
        }
    }

    /// <summary>
    /// G101 hareket bulanıklığı. Gerçek kamerada deklanşör bir süre AÇIK kalır; o sürede hareket eden nesne film üstünde iz bırakır. Burada kare içindeki
    /// yol 5 düğümle verilir (deklanşör açılırken … kapanırken nesnenin yeri), her piksel bu yol boyunca 4–16 yerden okunup ortalanır.
    ///
    /// Neden ayrı kopyalar görünmez: örnekler sabit yerlerde olsaydı hızlı harekette 16 soluk kopya yan yana dururdu. Her piksel örneklerini kendi
    /// payı kadar (0..1 örnek aralığı, "interleaved gradient noise") kaydırır: kopya kenarları ince bir grene dağılır, göz kesintisiz iz görür.
    /// Pay piksel yerinden ve verilen tohumdan hesaplanır: aynı kare her seferinde bayt bayt aynıdır.
    ///
    /// Ortalama LİNEER ışıkta alınır (projenin kuralı: lineer = kodlu², LinearBlend): parlak bir nokta iz boyunca ışığını korur, griye dönmez.
    /// Yalnız dönüşüm yeniden örneklenir; kaynak (klip efektleri uygulanmış kare) bir kez hazırlanır.
    /// </summary>
    internal sealed class MotionBlurRenderer : IDisposable
    {
        public const int Knots = 5;
        /// <summary>Bir karede en çok örnek.</summary>
        public const int MaxSamples = 16;
        // Hedeflenen örnek aralığı (piksel): daha sıkısı gözle ayırt edilmez, yalnız yavaşlatır
        private const double SpacingPx = 3.0;
        /// <summary>Bundan kısa yolda (piksel) bulanıklık görünmez: olağan çizim kullanılır.</summary>
        public const double MinPathPx = 1.0;

        // N = 4 parça × parça başına örnek; döngü sınırları sabit olmalı (SkSL) ve CPU'da boş tur dönmesin diye her sayı ayrı derlenir.
        // COMPOSE = olağan (normal) karışım: her örnek, arkasındaki görüntünün üstüne durağan klipteki gibi bindirilir, ORTALANAN bu bitmiş karelerdir
        // (deklanşörün yaptığı tam olarak budur; yarı saydam klip harekete geçince parlaklığı zıplamaz). Öteki karışımlarda (screen, multiply…)
        // izin kendisi ortalanır, karışımı boya yapar.
        private const string Source = @"
uniform shader image;
uniform float3 uRowX[5];   // hedef piksel → kaynak pikseli (ters dönüşüm), 5 düğümde
uniform float3 uRowY[5];
#CROP uniform float4 uCrop;      // kaynakta görünen dikdörtgen: sol, üst, sağ, alt
uniform float2 uShift;     // tohumdan: gren her karede yer değiştirir
#COMPOSE uniform shader behind;
#COMPOSE uniform float uOpacity;

half4 main(float2 p) {
    // 0..1: bu pikselin örnek kaydırması. Komşu pikseller birbirini tamamlayan değerler alır, gren ince görünür
    float2 g = floor(p) + uShift;
    float j = fract(52.9829189 * fract(0.06711056 * g.x + 0.00583715 * g.y));
    float3 h = float3(p, 1.0);
#COMPOSE     float3 back = float3(behind.eval(p).rgb);
#COMPOSE     float3 sum = float3(0.0);
#LAYER     float4 sum = float4(0.0);
    float2 b = float2(dot(uRowX[0], h), dot(uRowY[0], h));
    for (int k = 0; k < 4; k++) {
        float2 a = b;
        b = float2(dot(uRowX[k + 1], h), dot(uRowY[k + 1], h));
        float2 d = (b - a) * (1.0 / float(PER));
        float2 q = a + d * j;
        for (int i = 0; i < PER; i++) {
            float4 c = float4(image.eval(q));
#CROP             { float2 e = clamp(q - uCrop.xy + 0.5, 0.0, 1.0) * clamp(uCrop.zw - q + 0.5, 0.0, 1.0); c *= e.x * e.y; }
#COMPOSE             float3 v = c.rgb * uOpacity + back * (1.0 - c.a * uOpacity);
#COMPOSE             sum += v * v;      // kodlu² = ışık
            // önceden alfayla çarpılmış kodlu renk → alfayla çarpılmış ışık: (c/a)²·a = c²/a
#LAYER             sum += float4(c.rgb * c.rgb / max(c.a, 0.001), c.a);
            q += d;
        }
    }
#COMPOSE     return half4(half3(sqrt(sum * (1.0 / float(4 * PER)))), 1.0);   // ışığı geri kodla
#LAYER     sum *= 1.0 / float(4 * PER);
#LAYER     return half4(half3(sqrt(sum.rgb * sum.a)), half(sum.a));
}";

        private readonly Dictionary<int, SKRuntimeShaderBuilder> _builders = new Dictionary<int, SKRuntimeShaderBuilder>();
        private readonly HashSet<int> _gpuVerified = new HashSet<int>();
        private readonly float[] _rowX = new float[3 * Knots], _rowY = new float[3 * Knots];

        /// <summary>Yolun uzunluğuna göre örnek sayısı: 4, 8, 12, 16.</summary>
        public static int SamplesFor(double pathPx)
        {
            int perSegment = (int)Math.Ceiling(pathPx / SpacingPx / (Knots - 1));
            return (Knots - 1) * Math.Max(1, Math.Min(perSegment, MaxSamples / (Knots - 1)));
        }

        /// <summary>Kaynak dikdörtgeninin köşelerinin düğümler boyunca aldığı en uzun yol (hedef pikseli).</summary>
        public static double PathLength(Affine[] knots, SKRect box)
        {
            double longest = 0;
            for (int c = 0; c < 4; c++)
            {
                double x = c == 0 || c == 3 ? box.Left : box.Right, y = c < 2 ? box.Top : box.Bottom;
                double px, py, sum = 0;
                knots[0].Map(x, y, out px, out py);
                for (int k = 1; k < Knots; k++)
                {
                    double qx, qy;
                    knots[k].Map(x, y, out qx, out qy);
                    sum += Math.Sqrt((qx - px) * (qx - px) + (qy - py) * (qy - py));
                    px = qx; py = qy;
                }
                longest = Math.Max(longest, sum);
            }
            return longest;
        }

        /// <summary>
        /// source'u knots yolu boyunca bulanıklaştırıp target'a çizer. box: kaynakta görünen dikdörtgen (kırpma).
        /// behind doluysa (target'ın çizimden önceki kopyası; opak): olağan karışım, opacity ile. Boşsa karışım ve opaklık paint'tedir.
        /// Yalnız izin değdiği dikdörtgen çizilir.
        /// </summary>
        public void Draw(RenderTarget source, RenderTarget target, Affine[] knots, SKRect box, int samples, uint seed, SKPaint paint, RenderTarget behind, double opacity)
        {
            SKRect area = Bounds(knots, box);
            if (!area.IntersectsWith(new SKRect(0, 0, target.Width, target.Height))) return;
            area = SKRect.Intersect(area, new SKRect(0, 0, target.Width, target.Height));

            // Kenar payı (uCrop) yalnız çizilen bir piksel kaynağın dışını görebiliyorsa hesaplanır; tuvali kaplayan klipte gerekmez.
            // Kaynak hep "Clamp" ile okunur: "Decal" aynı kenarı verir ama CPU'da birkaç kat yavaştır.
            bool cropped = SeesOutside(knots, area, box);
            int per = samples / (Knots - 1), key = per * 4 + (cropped ? 1 : 0) + (behind != null ? 2 : 0);
            SKRuntimeShaderBuilder b = Builder(key, per, cropped, behind != null);
            for (int k = 0; k < Knots; k++)
            {
                Affine inv = knots[k].Inverse();
                _rowX[3 * k] = (float)inv.Ax; _rowX[3 * k + 1] = (float)inv.Bx; _rowX[3 * k + 2] = (float)inv.Tx;
                _rowY[3 * k] = (float)inv.Ay; _rowY[3 * k + 1] = (float)inv.By; _rowY[3 * k + 2] = (float)inv.Ty;
            }
            b.Uniforms["uRowX"] = _rowX;
            b.Uniforms["uRowY"] = _rowY;
            b.Uniforms["uShift"] = new float[] { seed % 509, seed / 509 % 509 };
            if (cropped) b.Uniforms["uCrop"] = new float[] { box.Left, box.Top, box.Right, box.Bottom };

            if (behind != null) b.Uniforms["uOpacity"] = (float)opacity;

            using (SKImage image = source.Snapshot())
            using (SKImage back = behind != null ? behind.Snapshot() : null)
            using (SKShader backShader = back != null ? back.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None)) : null)
            using (SKShader child = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None)))
            {
                b.Children["image"] = child;
                if (back != null) b.Children["behind"] = backShader;
                try
                {
                    using (SKShader shader = RuntimeBuild.Shader(b))
                    {
                        if (target.IsGpu && _gpuVerified.Add(key)) Probe(shader, target);
                        paint.Shader = shader;
                        if (back != null) paint.BlendMode = SKBlendMode.Src;
                        if (target.IsGpu) using (var scope = target.Draw()) scope.Canvas.DrawRect(area, paint);
                        else DrawBands(target.Bitmap, area, paint);
                        paint.Shader = null;
                    }
                }
                finally { b.Children["image"] = null; if (back != null) b.Children["behind"] = null; }
            }
        }

        /// <summary>
        /// CPU'da 16 örnek 1080p'de yarım saniyeyi bulur: yatay şeritler aynı anda çizilir. Her pikselin sonucu yalnız kendi yerine bağlıdır, yani çıktı
        /// şerit sayısından bağımsız, bayt bayt aynıdır. Shader ve görüntüler kurulduktan sonra DEĞİŞMEZ (Skia bunların aynı anda okunmasına izin verir);
        /// her şeridin tuvali ve boyası kendinindir. Çağıran iş parçacığı hepsi bitene kadar bekler: nesneler dışarı sızmaz.
        /// </summary>
        private static void DrawBands(SKBitmap bitmap, SKRect area, SKPaint paint)
        {
            const int rows = 32;
            int top = (int)Math.Floor(area.Top), count = ((int)Math.Ceiling(area.Bottom) - top + rows - 1) / rows;
            SKImageInfo info = bitmap.Info;
            IntPtr pixels = bitmap.GetPixels();
            int rowBytes = bitmap.RowBytes;
            Parallel.For(0, count, i =>
            {
                using (SKPaint own = paint.Clone())
                using (SKSurface surface = SKSurface.Create(info, pixels, rowBytes))
                {
                    surface.Canvas.ClipRect(new SKRect(0, top + i * rows, info.Width, top + (i + 1) * rows));
                    surface.Canvas.DrawRect(area, own);
                }
            });
            bitmap.NotifyPixelsChanged();
            GC.KeepAlive(bitmap);
            GC.KeepAlive(paint);
        }

        /// <summary>Hedef dikdörtgenindeki bir piksel, yol boyunca kaynak kutusunun dışına (ya da kenar pikseline) denk gelebilir mi? Dönüşüm doğrusal: köşeler yeter.</summary>
        private static bool SeesOutside(Affine[] knots, SKRect area, SKRect box)
        {
            foreach (Affine m in knots)
            {
                Affine inv = m.Inverse();
                for (int c = 0; c < 4; c++)
                {
                    double x, y;
                    inv.Map((c & 1) == 0 ? area.Left : area.Right, (c & 2) == 0 ? area.Top : area.Bottom, out x, out y);
                    if (x < box.Left + 0.5 || y < box.Top + 0.5 || x > box.Right - 0.5 || y > box.Bottom - 0.5) return true;
                }
            }
            return false;
        }

        private static SKRect Bounds(Affine[] knots, SKRect box)
        {
            double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
            foreach (Affine m in knots)
                for (int c = 0; c < 4; c++)
                {
                    double x, y;
                    m.Map((c & 1) == 0 ? box.Left : box.Right, (c & 2) == 0 ? box.Top : box.Bottom, out x, out y);
                    l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y);
                }
            const double far = 1e6;   // dev ölçekte taşma olmasın; tuvalle zaten kesişir
            return new SKRect((float)Math.Floor(Math.Max(l, -far) - 2), (float)Math.Floor(Math.Max(t, -far) - 2), (float)Math.Ceiling(Math.Min(r, far) + 2), (float)Math.Ceiling(Math.Min(b, far) + 2));
        }

        private SKRuntimeShaderBuilder Builder(int key, int per, bool cropped, bool compose)
        {
            SKRuntimeShaderBuilder b;
            if (_builders.TryGetValue(key, out b)) return b;
            string sksl = Source.Replace("PER", per.ToString(CultureInfo.InvariantCulture)).Replace("#CROP", cropped ? "" : "//")
                .Replace("#COMPOSE", compose ? "" : "//").Replace("#LAYER", compose ? "//" : "");
            string error;
            SKRuntimeEffect effect = SKRuntimeEffect.CreateShader(sksl, out error);
            if (effect == null) throw new InvalidOperationException("Hareket bulanıklığı shader'ı derlenemedi: " + error);
            _builders[key] = b = new SKRuntimeShaderBuilder(effect);   // ömür boyu: dispose effect'i de yok eder (SkiaSharp 3.116.1)
            return b;
        }

        /// <summary>GPU'da derlenmeyen shader sessizce hiçbir şey çizmez: ilk kullanımda küçük bir yüzeyde denenir, çizmediyse istisna (çağıran CPU'ya düşer).</summary>
        private static void Probe(SKShader shader, RenderTarget like)
        {
            using (RenderTarget probe = like.CreateSibling(4, 4))
            {
                probe.Clear(new SKColor(255, 0, 255, 255));
                using (var scope = probe.Draw())
                using (var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Src })
                    scope.Canvas.DrawRect(0, 0, 4, 4, paint);
                var px = new byte[4 * 4 * 4];
                probe.ReadBytes(px);
                for (int i = 0; i < px.Length; i += 4)
                    if (px[i] != 255 || px[i + 1] != 0 || px[i + 2] != 255 || px[i + 3] != 255) return;
                throw new GpuException("Hareket bulanıklığı GPU'da çizilemedi (shader GPU'da derlenmemiş olabilir).");
            }
        }

        public void Dispose()
        {
            foreach (SKRuntimeShaderBuilder b in _builders.Values) b.Dispose();
            _builders.Clear();
        }
    }
}
