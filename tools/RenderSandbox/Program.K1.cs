using System.Collections.Generic;
using System.Globalization;
using MyProject.Engine;
using MyProject.Effects;
using MyProject.Engine.Render;
using MyProject.Video;

namespace RenderSandbox
{
    /// <summary>
    /// K1-1: pürüzsüz geçişlerin (whip_smooth, zoom_smooth, push_smooth) CPU ↔ GPU paritesi; G53 kalıbı (aynı kare, ortalama fark ≤ 2/255).
    /// hitshake ve zoomhit yerleşik efekt olduğundan 28 (tüm efektler) parite taramasında zaten sınanır.
    /// </summary>
    internal static partial class Program
    {
        private static void T_K1_TransitionParity()
        {
            Section("K1) pürüzsüz geçişler: CPU ↔ GPU parite");
            string reason;
            GpuDevice dev = GpuDevice.TryCreate(RenderBackend.Gpu, out reason);
            if (dev == null) { Skip("K1 CPU↔GPU parite", "GPU yok: " + reason); return; }
            try
            {
                byte[] fa = G53Frame(G53W, G53H, true), fb = G53Frame(G53W, G53H, false);
                foreach (string code in new[] { "whip_smooth", "zoom_smooth", "push_smooth", "lightsweep" })
                    foreach (double pr in new[] { 0.3, 0.47, 0.53 })
                    {
                        bool onGpu, onCpu;
                        byte[] c = G53Render(code, fa, fb, G53W, G53H, pr, null, out onCpu);
                        byte[] g = G53Render(code, fa, fb, G53W, G53H, pr, dev, out onGpu);
                        DiffStats d = Diff(c, g);
                        Check("K1 " + code + " %" + (pr * 100).ToString("0", CultureInfo.InvariantCulture) + ": CPU ↔ GPU ortalama fark " + d.Mean.ToString("0.000", CultureInfo.InvariantCulture) +
                              " ≤ 2/255 (en büyük " + d.Max + ", >2 %" + d.OverPct.ToString("0.00", CultureInfo.InvariantCulture) + "; GPU'da: " + (onGpu ? "evet" : "hayır") + ")", onGpu && d.Mean <= 2.0);
                    }
            }
            finally { dev.Dispose(); }
        }
    }
}
