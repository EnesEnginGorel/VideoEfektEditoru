using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using SkiaSharp;

namespace RenderSandbox
{
    // G41 · GPU/CPU tutarlı hash (hashI12) + 5 ışık efektinin CPU/GPU paritesi.
    // T28_G54 (Program.G54.cs) bu sınıftaki T41_Hash ve T41_Parity'yi çağırır; GPU yoksa kontroller "ATLANDI" yazar.
    internal static partial class Program
    {
        private const int HW = 1920, HH = 1080;

        /// <summary>Verilen SkSL'i (prelude + gövde) CPU ve GPU yüzeyine tam ekran çizer; iki bayt dizisi döner (BGRA/RGBA fark etmez, aynı biçim).</summary>
        private static bool DrawHashField(string body, out byte[] cpu, out byte[] gpu, out string error)
        {
            cpu = gpu = null; error = null;
            string err;
            SKRuntimeEffect effect = SKRuntimeEffect.CreateShader(EffectCompiler.Prelude + body, out err);
            if (effect == null) { error = err; return false; }
            var builder = new SKRuntimeShaderBuilder(effect);   // ömür boyu: dispose'u en sonda (SkiaSharp 3.116.1 tuzağı)
            try
            {
                var info = new SKImageInfo(HW, HH, SKColorType.Rgba8888, SKAlphaType.Premul);
                using (var shader = builder.Build())
                using (var paint = new SKPaint { Shader = shader })
                {
                    using (var surf = SKSurface.Create(info))
                    {
                        surf.Canvas.DrawRect(0, 0, HW, HH, paint);
                        cpu = ReadAll(surf, info);
                    }
                    using (var surf = SKSurface.Create(_gpu.Context, false, info))
                    {
                        if (surf == null) { error = "GPU yüzeyi oluşturulamadı"; return false; }
                        surf.Canvas.DrawRect(0, 0, HW, HH, paint);
                        surf.Canvas.Flush();
                        gpu = ReadAll(surf, info);
                    }
                }
                return true;
            }
            finally { builder.Dispose(); }
        }

        private static byte[] ReadAll(SKSurface surf, SKImageInfo info)
        {
            var bytes = new byte[info.Width * info.Height * 4];
            var h = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                using (var img = surf.Snapshot())
                    if (!img.ReadPixels(info, h.AddrOfPinnedObject(), info.RowBytes, 0, 0)) throw new InvalidOperationException("ReadPixels başarısız");
            }
            finally { h.Free(); }
            return bytes;
        }

        private static long CountDiff(byte[] a, byte[] b, out int max)
        {
            long n = 0; max = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if ((i & 3) == 3) continue;
                int d = Math.Abs(a[i] - b[i]);
                if (d != 0) n++;
                if (d > max) max = d;
            }
            return n;
        }

        // hash alanı: 12 bitlik tamsayı değeri iki kanala yazılır (R = alt 8 bit, G = üst 4 bit) → 1 birimlik fark bile görünür
        private const string HashI12Body = @"
half4 main(float2 p) {
    float h = hashI12(floor(p));
    float v = floor(h * 4093.0);
    return half4(half(mod(v, 256.0) / 255.0), half(floor(v / 256.0) / 255.0), 0.0, 1.0);
}";

        private const string HashI11uBody = @"
half4 main(float2 p) {
    float v = hashI11u(floor(p.x) + 64.0 * floor(p.y / 8.0));
    return half4(half(mod(v, 256.0) / 255.0), half(floor(v / 256.0) / 255.0), 0.0, 1.0);
}";

        // BİLEREK BOZUK: eski tarz fract(sin(...)·büyük) hash'i — GPU ve CPU'da sin farklı → alan farklı çıkmalı
        private const string SinHashBody = @"
half4 main(float2 p) {
    float h = fract(sin(dot(floor(p), float2(12.9898, 78.233))) * 43758.5453);
    float v = floor(h * 4093.0);
    return half4(half(mod(v, 256.0) / 255.0), half(floor(v / 256.0) / 255.0), 0.0, 1.0);
}";

        // dağılım testi için tek kanallı (8 bit) çıktı
        private const string HashI12ByteBody = @"
half4 main(float2 p) {
    float h = hashI12(floor(p));
    return half4(half(h), half(h), half(h), 1.0);
}";

        private static void T41_Hash()
        {
            Section("28c) G41 · hashI12 / hashI11u: GPU ve CPU'da BİT EŞİT (1080p) + dağılım");
            if (_gpu == null) { Skip("hashI12 GPU=CPU", _gpuReason); }
            else
            {
                byte[] cpu, gpu; string err; int max;
                if (!DrawHashField(HashI12Body, out cpu, out gpu, out err)) Check("hashI12 alanı çizildi", false, err);
                else
                {
                    long diff = CountDiff(cpu, gpu, out max);
                    Check("hashI12: 1920×1080 alanı GPU = CPU, fark " + diff + " kanal değeri (en büyük " + max + ") = 0", diff == 0);
                }
                if (!DrawHashField(HashI11uBody, out cpu, out gpu, out err)) Check("hashI11u alanı çizildi", false, err);
                else
                {
                    long diff = CountDiff(cpu, gpu, out max);
                    Check("hashI11u: GPU = CPU, fark " + diff + " (en büyük " + max + ") = 0", diff == 0);
                }
                // bilerek-boz: fract(sin) hash'i aynı testten DÜŞMELİ
                if (!DrawHashField(SinHashBody, out cpu, out gpu, out err)) Check("bilerek-boz: sin hash alanı çizildi", false, err);
                else
                {
                    long diff = CountDiff(cpu, gpu, out max);
                    Check("bilerek-boz: eski fract(sin) hash'i GPU = CPU testinden DÜŞER (" + diff + " farklı kanal değeri, en büyük " + max + ")", diff != 0);
                }
            }

            // Dağılım (yalnız CPU): 256×256 örnekte ortalama ≈ 0.5, komşu korelasyonu düşük. 1080p çiziminden sol-üst 256×256 alınır.
            {
                string err;
                SKRuntimeEffect effect = SKRuntimeEffect.CreateShader(EffectCompiler.Prelude + HashI12ByteBody, out err);
                if (effect == null) { Check("hashI12 dağılım efekti derlendi", false, err); return; }
                var builder = new SKRuntimeShaderBuilder(effect);
                try
                {
                    var info = new SKImageInfo(256, 256, SKColorType.Rgba8888, SKAlphaType.Premul);
                    byte[] px;
                    using (var shader = builder.Build())
                    using (var paint = new SKPaint { Shader = shader })
                    using (var surf = SKSurface.Create(info))
                    {
                        surf.Canvas.DrawRect(0, 0, 256, 256, paint);
                        px = ReadAll(surf, info);
                    }
                    var v = new double[256 * 256];
                    for (int i = 0; i < v.Length; i++) v[i] = px[i * 4] / 255.0;
                    double mean = v.Average();
                    double var0 = v.Sum(x => (x - mean) * (x - mean));
                    Func<int, int, double> corr = (dx, dy) =>
                    {
                        double num = 0;
                        for (int y = 0; y < 256 - dy; y++)
                            for (int x = 0; x < 256 - dx; x++) num += (v[y * 256 + x] - mean) * (v[(y + dy) * 256 + x + dx] - mean);
                        return num / var0;
                    };
                    double c1 = corr(1, 0), c2 = corr(0, 1), c3 = corr(1, 1);
                    Check("hashI12 dağılımı: ortalama " + mean.ToString("0.0000", CultureInfo.InvariantCulture) + " = 0,5 ± 0,02", Math.Abs(mean - 0.5) <= 0.02);
                    Check("hashI12 komşu korelasyonu: (1,0) " + c1.ToString("0.000", CultureInfo.InvariantCulture) + ", (0,1) " + c2.ToString("0.000", CultureInfo.InvariantCulture)
                        + ", (1,1) " + c3.ToString("0.000", CultureInfo.InvariantCulture) + " (her biri |r| ≤ 0,05)", Math.Abs(c1) <= 0.05 && Math.Abs(c2) <= 0.05 && Math.Abs(c3) <= 0.05);
                    // bilerek-boz: komşu pikseli kopyalayan "hash" (korelasyon 1) aynı ölçütten düşer
                    var bad = new double[256 * 256];
                    for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++) bad[y * 256 + x] = v[y * 256 + (x / 2) * 2];
                    double bm = bad.Average(), bv = bad.Sum(x => (x - bm) * (x - bm)), bn = 0;
                    for (int y = 0; y < 256; y++) for (int x = 0; x < 255; x++) bn += (bad[y * 256 + x] - bm) * (bad[y * 256 + x + 1] - bm);
                    Check("bilerek-boz: komşuyu kopyalayan hash korelasyon ölçütünden DÜŞER (r = " + (bn / bv).ToString("0.00", CultureInfo.InvariantCulture) + " > 0,05)", Math.Abs(bn / bv) > 0.05);
                }
                finally { builder.Dispose(); }
            }
        }

        private static readonly string[] G41Codes = { "flash", "lightleak", "shockring", "sparks", "strobe" };

        private static void T41_Parity()
        {
            Section("28d) G41 · 5 ışık efekti: GPU / CPU parite (yumuşak girdi ≤ 2/255, hash istisnası YOK)");
            if (_gpu == null) { Skip("G41 parite", _gpuReason); return; }
            byte[] smooth = ParityInput(false), detailed = ParityInput(true);
            var cpuOut = new byte[smooth.Length];
            var gpuOut = new byte[smooth.Length];
            var lines = new List<string>();
            foreach (string code in G41Codes)
            {
                bool ok1, ok2; string i1, i2;
                RenderBoth(code, smooth, cpuOut, gpuOut, out ok1, out i1);
                DiffStats s = Diff(cpuOut, gpuOut);
                RenderBoth(code, detailed, cpuOut, gpuOut, out ok2, out i2);
                DiffStats d = Diff(cpuOut, gpuOut);
                Check("G41 parite " + code + ": GPU'da çizildi, yumuşak girdi en büyük fark " + s.Max + " ≤ 2 (ort " + s.Mean.ToString("0.000", CultureInfo.InvariantCulture)
                    + "; ayrıntılı girdide en büyük " + d.Max + ", ort " + d.Mean.ToString("0.000", CultureInfo.InvariantCulture) + ")", ok1 && ok2 && s.Max <= 2);
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0,-10} yumuşak: en büyük {1,3} ort {2:F3} | ayrıntılı: en büyük {3,3} ort {4:F3}", code, s.Max, s.Mean, d.Max, d.Mean));
                if (!UsesHash(code)) { } else Check("G41 " + code + " eski hash12/noise2 kullanmıyor", false);
            }
            System.IO.File.WriteAllLines(System.IO.Path.Combine(_dir, "g41_gpu_cpu_fark.txt"), lines, new System.Text.UTF8Encoding(false));

            // bilerek-boz: R/B yer değişince bu kapı da düşer (kapının kendisi gerçekten bir şey ölçüyor)
            RenderBoth("flash", smooth, cpuOut, gpuOut, out bool _a, out string _b);
            byte[] swapped = (byte[])gpuOut.Clone();
            for (int i = 0; i < swapped.Length; i += 4) { byte t = swapped[i]; swapped[i] = swapped[i + 2]; swapped[i + 2] = t; }
            Check("bilerek-boz: G41 parite kapısı R/B değişmiş GPU çıktısını reddeder (en büyük fark " + Diff(cpuOut, swapped).Max + ")", !ParityOk(cpuOut, swapped));
        }
    }
}
