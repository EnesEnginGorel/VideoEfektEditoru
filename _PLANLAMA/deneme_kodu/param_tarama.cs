using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using MyProject.Effects;
using SkiaSharp;

// BM ölçümü: her yerleşik efekt/üreticinin her sayı parametresi min..max arasında 11 adımda taranır (öteki ayarlar varsayılan, Güç 1, uEnv = 1).
// Ardışık adımların kareleri arasındaki ortalama mutlak fark ölçülür. Sondaki adımlarda fark 0 (ya da ~0) ise parametre o değerden sonra ÖLÜ.
static class P
{
    const int W = 320, H = 180;
    static readonly double[] Times = { 0.15, 0.9, 2.1 };
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static byte[] TestImage()
    {
        var info = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var bmp = new SKBitmap(info))
        using (var c = new SKCanvas(bmp))
        {
            using (var sh = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(W, H), new[] { new SKColor(30, 40, 90), new SKColor(220, 120, 60) }, SKShaderTileMode.Clamp))
            using (var p = new SKPaint { Shader = sh }) c.DrawRect(0, 0, W, H, p);
            using (var p = new SKPaint { Color = SKColors.White, IsAntialias = true }) c.DrawCircle(90, 80, 40, p);
            using (var p = new SKPaint { Color = new SKColor(20, 200, 80), IsAntialias = true }) c.DrawRect(180, 30, 90, 60, p);
            using (var p = new SKPaint { Color = SKColors.Black, StrokeWidth = 3 })
                for (int x = 0; x < W; x += 12) c.DrawLine(x, 130, x + 6, 175, p);
            using (var p = new SKPaint { Color = new SKColor(250, 230, 40), IsAntialias = true }) c.DrawCircle(250, 140, 18, p);
            byte[] b = new byte[W * H * 4];
            System.Runtime.InteropServices.Marshal.Copy(bmp.GetPixels(), b, 0, b.Length);
            return b;
        }
    }

    static int Main()
    {
        byte[] input = TestImage(), blank = new byte[W * H * 4];
        var outA = new byte[W * H * 4];
        var all = BuiltInEffects.LoadAll().Concat(BuiltInGenerators.LoadAll()).ToList();
        var sb = new StringBuilder();
        sb.AppendLine("kod\tparam\tetiket\tmin\tmax\tvarsayılan\tdurum\tölüBaşlangıç\tfarklar");
        foreach (var e in all)
        {
            EffectDescriptor d = e.Descriptor;
            CompileResult cr = EffectCompiler.Compile(d.Sksl);
            if (!cr.Success) { Console.Error.WriteLine("derlenemedi " + e.Code); continue; }
            using (var fx = cr.Effect)
            using (var chain = new EffectChain { Fps = 30 })
            {
                byte[] src = d.IsGenerator ? blank : input;
                foreach (EffectParam prm in d.Params)
                {
                    if (prm.Type != "float" || prm.Choices != null || prm.Max <= prm.Min) continue;
                    int n = 11;
                    var frames = new List<byte[]>();
                    var vals = new List<double>();
                    for (int i = 0; i < n; i++)
                    {
                        double v = prm.Min + (prm.Max - prm.Min) * i / (n - 1);
                        if (prm.IsInt) v = Math.Round(v);
                        vals.Add(v);
                        var all3 = new byte[W * H * 4 * Times.Length];
                        for (int t = 0; t < Times.Length; t++)
                        {
                            PresetValues pv = PresetValues.FromDefaults(d);
                            pv.Envelope = new EnvelopeSpec { AttackMs = 0, HoldMs = 3000, DecayMs = 0, Curve = "linear" };
                            pv.Floats[prm.Name] = (float)v;
                            chain.Items.Clear();
                            chain.Items.Add(new EffectInstance { Effect = fx, Descriptor = d, Values = pv, StartSeconds = 0, Seed = 1234, Intensity = 1f, BlendOverride = d.IsGenerator ? "normal" : null });
                            chain.Render(src, outA, W, H, Times[t]);
                            Buffer.BlockCopy(outA, 0, all3, t * outA.Length, outA.Length);
                        }
                        frames.Add(all3);
                    }
                    var diffs = new double[n - 1];
                    for (int i = 0; i < n - 1; i++)
                    {
                        long s = 0; byte[] a = frames[i], b = frames[i + 1];
                        for (int k = 0; k < a.Length; k++) s += Math.Abs(a[k] - b[k]);
                        diffs[i] = (double)s / a.Length;
                    }
                    double mx = diffs.Max();
                    string state; double deadFrom = double.NaN;
                    if (mx == 0) state = "HİÇ ETKİSİZ";
                    else
                    {
                        // sondaki ölü adımlar: fark < maksimumun %2'si
                        int k = n - 2;
                        while (k >= 0 && diffs[k] < mx * 0.02) k--;
                        int deadSteps = n - 2 - k;
                        if (deadSteps >= 2) { state = "SONU ÖLÜ"; deadFrom = vals[k + 1]; }
                        else
                        {
                            int j = 0;
                            while (j < n - 1 && diffs[j] < mx * 0.02) j++;
                            state = j >= 2 ? "BAŞI ÖLÜ" : "tamam";
                            if (j >= 2) deadFrom = vals[j];
                        }
                    }
                    sb.AppendLine(string.Join("\t", e.Code, prm.Name, prm.Label, prm.Min.ToString(Inv), prm.Max.ToString(Inv), prm.Default.ToString(Inv), state,
                        double.IsNaN(deadFrom) ? "" : deadFrom.ToString("0.###", Inv), string.Join(" ", diffs.Select(x => x.ToString("0.00", Inv)))));
                }
            }
        }
        System.IO.File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sweep.tsv"), sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine("bitti");
        return 0;
    }
}
