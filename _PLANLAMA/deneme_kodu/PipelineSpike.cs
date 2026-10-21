using System;
using System.Diagnostics;
using System.IO;
using SkiaSharp;

// Deneme: ffmpeg -> ham kare -> SkSL shader (shake + RGB kayma + flash) -> ffmpeg -> mp4
class Program
{
    const string Sksl = @"
uniform shader image;
uniform float2 res;
uniform float t;        // saniye
uniform float hitT;     // darbe anı
uniform float shakeAmp; // piksel
uniform float shakeFreq;// Hz
uniform float decay;
uniform float rgbShift; // piksel

half4 main(float2 p) {
    float lt = max(t - hitT, 0.0);
    float env = (t >= hitT) ? exp(-decay * lt) : 0.0;
    float2 off = float2(sin(6.2831 * shakeFreq * lt), cos(6.2831 * shakeFreq * 1.3 * lt)) * shakeAmp * env;
    float2 q = p + off;
    float s = rgbShift * env + 1.0;
    half r = image.eval(q + float2(s, 0)).r;
    half4 c = image.eval(q);
    half b = image.eval(q - float2(s, 0)).b;
    half4 col = half4(r, c.g, b, 1);
    // vinyet
    float2 uv = p / res - 0.5;
    col.rgb *= half(1.0 - dot(uv, uv) * 0.8);
    // flash
    col.rgb = mix(col.rgb, half3(1), half(env * 0.8));
    return col;
}";

    static void Main(string[] args)
    {
        // net48 tuzağı: stdin'e varsayılan UTF8 BOM (3 bayt) yazılır, ham video akışını kaydırır
        Console.InputEncoding = new System.Text.UTF8Encoding(false);
        int w = int.Parse(args[0]), h = int.Parse(args[1]);
        int frames = 60;
        string outFile = args[2];

        var effect = SKRuntimeEffect.CreateShader(Sksl, out var err);
        if (effect == null) { Console.WriteLine("SkSL HATA: " + err); return; }

        var reader = Ffmpeg($"-v error -f lavfi -i testsrc2=size={w}x{h}:rate=30 -frames:v {frames} -f rawvideo -pix_fmt bgra pipe:1", false);
        var writer = Ffmpeg($"-v error -y -f rawvideo -pix_fmt bgra -s {w}x{h} -r 30 -i pipe:0 -c:v libx264 -pix_fmt yuv420p \"{outFile}\"", true);

        var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        var src = new SKBitmap(info);
        var dst = new SKBitmap(info);
        var buf = new byte[w * h * 4];
        var input = reader.StandardOutput.BaseStream;
        var output = writer.StandardInput.BaseStream;

        var sw = new Stopwatch();
        double fxMs = 0;
        for (int i = 0; i < frames; i++)
        {
            int read = 0;
            while (read < buf.Length) { int n = input.Read(buf, read, buf.Length - read); if (n <= 0) break; read += n; }
            if (read < buf.Length) break;
            System.Runtime.InteropServices.Marshal.Copy(buf, 0, src.GetPixels(), buf.Length);

            sw.Restart();
            float t = i / 30f;
            var b = new SKRuntimeShaderBuilder(effect);
            b.Uniforms["res"] = new SKPoint(w, h);
            b.Uniforms["t"] = t;
            b.Uniforms["hitT"] = 0.5f;
            b.Uniforms["shakeAmp"] = 25f;
            b.Uniforms["shakeFreq"] = 12f;
            b.Uniforms["decay"] = 5f;
            b.Uniforms["rgbShift"] = 18f;
            using (var img = SKImage.FromBitmap(src))
            using (var imgShader = img.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp))
            {
                b.Children["image"] = imgShader;
                using (var sh = b.Build())
                using (var paint = new SKPaint { Shader = sh })
                using (var canvas = new SKCanvas(dst))
                    canvas.DrawRect(0, 0, w, h, paint);
            }
            fxMs += sw.Elapsed.TotalMilliseconds;

            System.Runtime.InteropServices.Marshal.Copy(dst.GetPixels(), buf, 0, buf.Length);
            output.Write(buf, 0, buf.Length);
            if (i == 20) { using (var f = File.OpenWrite(Path.ChangeExtension(outFile, ".png"))) dst.Encode(f, SKEncodedImageFormat.Png, 90); }
        }
        output.Close();
        writer.WaitForExit();
        Console.WriteLine($"{w}x{h}: efekt ortalama {fxMs / frames:F1} ms/kare (~{1000 / (fxMs / frames):F0} fps)");
    }

    static Process Ffmpeg(string a, bool stdin) => Process.Start(new ProcessStartInfo("ffmpeg", a)
    {
        UseShellExecute = false,
        RedirectStandardOutput = !stdin,
        RedirectStandardInput = stdin,
        CreateNoWindow = true
    });
}
