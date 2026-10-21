using System;
using System.IO;
using SkiaSharp;
class P {
  static SKBitmap TestImage(int w, int h) {
    var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
    using (var c = new SKCanvas(bmp)) {
      float k = w / 854f;
      using (var sh = SKShader.CreateLinearGradient(new SKPoint(0,0), new SKPoint(0,h), new[]{ new SKColor(0x10,0x18,0x40), new SKColor(0x60,0x20,0x80)}, SKShaderTileMode.Clamp))
      using (var p = new SKPaint{ Shader = sh }) c.DrawRect(0,0,w,h,p);
      using (var p = new SKPaint{ Color = new SKColor(220,220,220,90) })
        for (int y=0; y*40*k<h; y++) for (int x=0; x*40*k<w; x++) if (((x+y)&1)==0) c.DrawRect(x*40*k, y*40*k, 40*k, 40*k, p);
      using (var p = new SKPaint{ Color = new SKColor(255,165,0), IsAntialias = true }) c.DrawCircle(w/2f, h/2f, 90*k, p);
    }
    return bmp;
  }
  static SKRuntimeShaderBuilder B;
  static SKBitmap Apply(SKRuntimeEffect eff, SKBitmap src, float amp, float t, float env) {
    var dst = new SKBitmap(src.Width, src.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
    using (var img = SKImage.FromBitmap(src))
    { var b = B ?? (B = new SKRuntimeShaderBuilder(eff));
      b.Children["image"] = img.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
      b.Uniforms["uResolution"] = new float[]{ src.Width, src.Height };
      b.Uniforms["uTime"] = t; b.Uniforms["uEnv"] = env; b.Uniforms["uIntensity"] = 1f;
      b.Uniforms["amplitude"] = amp; b.Uniforms["frequency"] = 14f;
      using (var sh = b.Build()) using (var c = new SKCanvas(dst)) using (var p = new SKPaint{ Shader = sh }) c.DrawRect(0,0,src.Width,src.Height,p);
    }
    return dst;
  }
  static double Diff(SKBitmap a, SKBitmap b) {
    long s = 0; var pa = a.Bytes; var pb = b.Bytes;
    for (int i=0;i<pa.Length;i++) if ((i&3)!=3) s += Math.Abs(pa[i]-pb[i]);
    return s / (pa.Length*0.75);
  }
  static int Main() {
    var prelude = File.ReadAllText("prelude.sksl").Replace("\r\n","\n");
    string err; var eff = SKRuntimeEffect.CreateShader(prelude + File.ReadAllText("shake.sksl"), out err); if (eff == null) { Console.WriteLine(err); return 1; }
    var big = TestImage(1920,1080);
    var small = new SKBitmap(854,480, SKColorType.Bgra8888, SKAlphaType.Premul);
    big.ScalePixels(small, new SKSamplingOptions(SKCubicResampler.Mitchell));
    for (int i=0;i<300;i++){ using (var r = Apply(eff, small, 5f, i/30f, 1f)) {} if (i%100==0) { GC.Collect(); Console.WriteLine("kare "+i+" bellek MB="+(System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64/1048576)); } }
    foreach (var t in new[]{0.03f, 0.05f, 0.08f}) {
      var rBig = Apply(eff, big, 12f, t, 1f);
      var rBigDown = new SKBitmap(854,480, SKColorType.Bgra8888, SKAlphaType.Premul);
      rBig.ScalePixels(rBigDown, new SKSamplingOptions(SKCubicResampler.Mitchell));
      var scaled = Apply(eff, small, 12f*480f/1080f, t, 1f);
      var unscaled = Apply(eff, small, 12f, t, 1f);
      var none = Apply(eff, small, 0f, t, 0f);
      Console.WriteLine($"t={t}: olcekli fark={Diff(rBigDown, scaled):0.00}  olceksiz fark={Diff(rBigDown, unscaled):0.00}  efektsiz fark={Diff(rBigDown, none):0.00}");
    }
    return 0;
  }
}
