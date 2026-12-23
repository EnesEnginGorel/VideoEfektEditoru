using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G89 çökmesi: Build() sırasında toplanan geçici uniform verisi yığını bozuyordu (bkz. RuntimeBuild). Hata yakalanamadığı için çizim ÇOCUK süreçte
    // koşar: arka planda sürekli çöp toplanırken bütün üreticiler çizilir; bozulma olursa çocuk 0 dışında bir kodla ölür.
    // Düzeltmeden önce aynı yük 6 koşunun 5'inde 20 saniye dolmadan çöküyordu.
    internal static partial class Program
    {
        private const string GcChildArg = "--gc-cocuk";
        private const int GcSeconds = 10;

        private static void T_G89Gc()
        {
            Section("G89) Çöp toplama baskısı altında çizim (çocuk süreç, " + GcSeconds + " sn x 2)");
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            Process[] children = Enumerable.Range(0, 2).Select(i => Process.Start(new ProcessStartInfo(exe, GcChildArg)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })).ToArray();
            for (int i = 0; i < children.Length; i++)
                using (Process p = children[i])
                {
                    string output = p.StandardOutput.ReadToEnd();   // bir satır yazar; süreç ölünce akış kapanır
                    p.WaitForExit();
                    Check("G89 GC baskısı " + (i + 1) + ": çizim çökmüyor", p.ExitCode == 0 && output.Contains("BITTI"),
                        "çıkış 0x" + p.ExitCode.ToString("X8") + " " + output.Trim());
                }
        }

        private static int GcChild()
        {
            const int W = 96, H = 54;
            bool stop = false;
            new Thread(() => { while (!Volatile.Read(ref stop)) { GC.Collect(0); GC.WaitForPendingFinalizers(); } }) { IsBackground = true }.Start();
            var fx = new BuiltInEffectSource();
            var all = GeneratorLibrary.Codes.Select(code =>
            {
                ProjectDocument doc;
                var errors = new System.Collections.Generic.List<EngineError>();
                ProjectDocument.TryCreateVideoless(null, W, H, "30", 4000, out doc, errors);
                var s = new EditorSession(doc, fx, null, 1);
                s.Execute("addGenerator", new JObject { ["generator"] = code, ["durationMs"] = 4000, ["seed"] = 1 });
                var c = new Compositor(fx);
                c.Prepare(s.Snapshot(), W, H);
                return c;
            }).ToList();
            var buf = new byte[W * H * 4];
            int rounds = 0;
            var watch = Stopwatch.StartNew();
            using (var blend = new LinearBlend())   // blender yolu (add / screen) da aynı kurucudan geçer
                while (watch.ElapsedMilliseconds < GcSeconds * 1000)
                {
                    foreach (Compositor c in all)
                    {
                        c.RenderFrame(buf, rounds % 100);
                        using (blend.Build(rounds % 2 == 0, 0.5f)) { }
                    }
                    rounds++;
                }
            Volatile.Write(ref stop, true);
            foreach (Compositor c in all) c.Dispose();
            Console.WriteLine(all.Count + " üretici, " + rounds + " tur BITTI");
            return 0;
        }
    }
}
