using System;
using System.IO;
using System.Linq;
using MyProject.Effects;

namespace EffectsSandbox
{
    /// <summary>
    /// G39 bilerek-boz: kontrolün kendisini sına. Altın kare karşılaştırıcısı bilerek değiştirilmiş bir render'ı YAKALAMALI,
    /// değişmemişi GEÇİRMELİ; sözdizimi hatalı SkSL derlenmemeli ve hata doğru satırı göstermeli. Altın PNG'ler GÜNCELLENMEZ.
    /// </summary>
    internal static partial class Program
    {
        private static void StepG39Sabotage()
        {
            string golden = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "golden", "shake.png");
            if (!File.Exists(golden)) { Check("bilerek-boz: shake altın karesi yok", false, golden); return; }
            byte[] want = LoadPngBytes(golden);

            using (var src = GoldenImage(GW, GH))
            {
                // Bilinen İYİ: aynı ayarlarla yeniden çizilen kare geçmeli
                double same = GoldenMatchRatio(want, RenderGolden("shake", src, GoldenFrame));
                Check("bilerek-boz: değişmemiş shake render'ı altın kareden GEÇİYOR (" + F(same * 100, "0.00") + "%)", same >= GoldenMinRatio);

                // Bilinen KÖTÜ: genlik varsayılandan 1 px fazla (12 → 13; px birimi 1080p referanslı, 180p'de ~0,17 px kayma).
                // Kayma kenarlarda (daire, dama, yarı sınırı) piksel değerini değiştirir: karşılaştırıcı bunu yakalamalı.
                double def = Descriptor("shake").Params.First(p => p.Name == "amplitude").Default;
                string preset = "{\"params\":{\"amplitude\":" + F(def + 1) + "}}";
                byte[] bumped = RenderGoldenWith("shake", src, preset);
                double ratio = GoldenMatchRatio(want, bumped);
                Check("bilerek-boz: shake genliği +1 px (" + F(def) + " → " + F(def + 1) + ") altın karede YAKALANDI (uyum " + F(ratio * 100, "0.00") + "% < 99.9%)",
                    ratio < GoldenMinRatio);
            }

            // Sözdizimi hatası: shake.sksl'nin 21. satırında "* *" → derlenmemeli, hata 21. satırı göstermeli
            string[] lines = Resource("shake").Replace("\r\n", "\n").Split('\n');
            lines[20] = "    float a = amplitude * * 2.0;";
            CompileResult r = EffectCompiler.Compile(string.Join("\n", lines));
            string errs = string.Join(" | ", r.Errors.Select(e => e.ToString()));
            Console.WriteLine("    Sözdizimi hatası → " + errs);
            Check("bilerek-boz: sözdizimi hatalı SkSL derlenmedi ve hata satırı 21", !r.Success && r.Errors.Any(e => e.Line == 21), errs);
            if (r.Success) r.Effect.Dispose();

            // Bilinen İYİ: özgün shake.sksl derlenir
            CompileResult ok = EffectCompiler.Compile(Resource("shake"));
            Check("bilerek-boz: özgün shake.sksl derleniyor", ok.Success, ok.RawError);
            if (ok.Success) ok.Effect.Dispose();
        }

        /// <summary>RenderGolden ile aynı (seed 1234, tepe anı) ama parametreler preset JSON'undan.</summary>
        private static byte[] RenderGoldenWith(string code, SkiaSharp.SKBitmap src, string presetJson)
        {
            var d = Descriptor(code);
            double t = GoldenFrame / 30.0;
            double start = t - d.Meta.Envelope.AttackMs / 1000.0;
            using (var fx = CompileOrThrow(code))
            using (var chain = new EffectChain { Fps = 30 })
            using (var dst = NewBitmap(src.Width, src.Height))
            {
                chain.Items.Add(Instance(fx, code, start, GoldenSeed, presetJson));
                chain.Render(src, dst, t);
                return ToBytes(dst);
            }
        }
    }
}
