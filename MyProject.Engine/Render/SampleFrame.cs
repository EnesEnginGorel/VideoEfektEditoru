using System;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// Videosuz yerlerde (preset kartları, shader editörü) efektleri göstermek için matematikle çizilen sabit örnek kare.
    /// Skia kullanmaz (her iş parçacığında çağrılabilir); aynı boyut = bayt bayt aynı kare (belirlenimli).
    /// Gökyüzü geçişi + güneş (parlaklık/renk efektleri görünsün), dama zemin (bozma efektleri görünsün),
    /// sol üstte kırmızı/yeşil/mavi şeritler (renk kayması görünsün).
    /// </summary>
    public static class SampleFrame
    {
        /// <summary>BGRA, satır satır, opak. Çağıran tamponu verir (en az width*height*4 bayt).</summary>
        public static void Fill(byte[] bgra, int width, int height)
        {
            if (bgra == null) throw new ArgumentNullException("bgra");
            if (width <= 0 || height <= 0 || bgra.Length < width * height * 4)
                throw new ArgumentException("Tampon en az " + width + "x" + height + "x4 bayt olmalı.", "bgra");

            float sunX = 0.72f * width, sunY = 0.32f * height, sunR = 0.13f * height;
            float cell = height / 9f;
            int i = 0;
            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height;
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float r, g, b;
                    if (v < 0.62f)
                    {
                        // Gökyüzü: tepede koyu mavi (#1E3A6E), ufukta turuncu (#F2A65A) — dikey doğrusal geçiş
                        float t = v / 0.62f;
                        r = Lerp(30, 242, t); g = Lerp(58, 166, t); b = Lerp(110, 90, t);
                        // Güneş: yarıçapı karenin %13'ü, kenarı ~1.5 px yumuşak daire (#FFE08A)
                        float dx = x + 0.5f - sunX, dy = y + 0.5f - sunY;
                        float s = Clamp01((sunR - (float)Math.Sqrt(dx * dx + dy * dy)) / 1.5f + 0.5f);
                        r = Lerp(r, 255, s); g = Lerp(g, 224, s); b = Lerp(b, 138, s);
                        // Sol üstte üç dikey şerit: kırmızı, yeşil, mavi (her biri genişliğin %6'sı)
                        if (u >= 0.06f && u < 0.24f && v >= 0.12f && v < 0.48f)
                        {
                            int k = Math.Min(2, (int)((u - 0.06f) / 0.06f));
                            r = k == 0 ? 230 : 20; g = k == 1 ? 210 : 20; b = k == 2 ? 230 : 20;
                        }
                    }
                    else
                    {
                        // Zemin: koyu yeşil (#2E5E3A) dama tahtası; kare kenarı = yüksekliğin 1/9'u, açık kareler %25 parlak
                        bool light = (((int)(x / cell) + (int)(y / cell)) & 1) == 0;
                        float m = light ? 1.25f : 1f;
                        r = 46 * m; g = 94 * m; b = 58 * m;
                    }
                    bgra[i++] = (byte)(b + 0.5f);
                    bgra[i++] = (byte)(g + 0.5f);
                    bgra[i++] = (byte)(r + 0.5f);
                    bgra[i++] = 255;
                }
            }
        }

        private static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
        private static float Clamp01(float x) { return x < 0f ? 0f : (x > 1f ? 1f : x); }
    }
}
