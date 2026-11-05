using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;

namespace RenderSandbox
{
    // G57-A · efekt biçimi v3: yeni çeşitlerin (sparks 5, shockring 3, flash 3, lightleak hareket/kaynak) GPU / CPU paritesi.
    // Kapı: yumuşak girdide en büyük kanal farkı ≤ 2/255 (G54 ile aynı ölçüt). GPU yoksa ATLANDI.
    internal static partial class Program
    {
        private static void T_G57_Parity()
        {
            Section("28e) G57-A · yeni çeşitler: GPU / CPU parite (yumuşak girdi ≤ 2/255)");
            if (_gpu == null) { Skip("G57-A parite", _gpuReason); return; }
            byte[] smooth = ParityInput(false);
            var cpuOut = new byte[smooth.Length];
            var gpuOut = new byte[smooth.Length];

            // etiket, efekt, params JSON parçası (zarf EffectOn'dan: 1 ms çıkış, 2 sn tutma → kare 30'da uEnv = 1; yerel zaman 1 sn)
            var cases = new List<Tuple<string, string, string>>();
            string[] kinds = { "Kıvılcım", "Konfeti", "Yıldız", "Kar", "Kor" };
            for (int i = 0; i < 5; i++) cases.Add(Tuple.Create("sparks " + kinds[i], "sparks", "\"params\":{\"kind\":" + i + ",\"count\":64,\"size\":6}"));
            cases.Add(Tuple.Create("sparks huzme 90°", "sparks", "\"params\":{\"spread\":90,\"dir\":270,\"count\":24,\"cy\":0.8}"));
            string[] rings = { "Tek", "Çift", "Dalgalı" };
            for (int i = 0; i < 3; i++) cases.Add(Tuple.Create("shockring " + rings[i], "shockring", "\"params\":{\"kind\":" + i + "}"));
            string[] shapes = { "Tam ekran", "Işınsal", "Yatay şerit" };
            for (int i = 0; i < 3; i++) cases.Add(Tuple.Create("flash " + shapes[i], "flash", "\"params\":{\"shape\":" + i + ",\"cx\":0.35,\"cy\":0.6,\"strength\":0.7}"));
            string[] motions = { "Kay", "Sabit", "Nefes al" };
            for (int i = 0; i < 3; i++) cases.Add(Tuple.Create("lightleak " + motions[i], "lightleak", "\"params\":{\"motion\":" + i + ",\"origin\":1,\"sx\":0.1,\"sy\":0.4,\"dir\":20,\"blobs\":3}"));
            cases.Add(Tuple.Create("lightleak otomatik 4 leke", "lightleak", "\"params\":{\"blobs\":4}"));

            int failed = 0;
            var lines = new List<string>();
            foreach (var cs in cases)
            {
                EditorSession s = NewSession();
                EffectOn(s, cs.Item2, cs.Item3);
                ProjectDocument doc = s.Snapshot();
                using (var rc = new Renderer(Effects)) { rc.Prepare(doc); rc.RenderFrame(smooth, cpuOut, PW, PH, 30); }
                bool gpuOk; string info;
                using (var rg = new Renderer(Effects, _gpu))
                {
                    rg.Prepare(doc);
                    rg.RenderFrame(smooth, gpuOut, PW, PH, 30);
                    gpuOk = rg.IsGpu; info = rg.BackendInfo;
                }
                DiffStats d = Diff(cpuOut, gpuOut);
                bool ok = gpuOk && d.Max <= 2;
                if (!ok) failed++;
                Check("G57-A parite " + cs.Item1 + ": GPU'da çizildi, en büyük fark " + d.Max + " ≤ 2 (ort " + d.Mean.ToString("0.000", CultureInfo.InvariantCulture) + ", >2 %" + d.OverPct.ToString("0.00", CultureInfo.InvariantCulture) + ")", ok, gpuOk ? null : info);
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0,-28} en büyük {1,3} ort {2:F3} >2 %{3:F2}", cs.Item1, d.Max, d.Mean, d.OverPct));
            }
            System.IO.File.WriteAllLines(System.IO.Path.Combine(_dir, "g57a_gpu_cpu_fark.txt"), lines, new System.Text.UTF8Encoding(false));
            Console.WriteLine("   TABLO: " + System.IO.Path.Combine(_dir, "g57a_gpu_cpu_fark.txt"));

            // bilerek-boz: R/B yer değişirse bu kapı da düşer
            byte[] swapped = (byte[])gpuOut.Clone();
            for (int i = 0; i < swapped.Length; i += 4) { byte t = swapped[i]; swapped[i] = swapped[i + 2]; swapped[i + 2] = t; }
            Check("bilerek-boz: G57-A parite kapısı R/B değişmiş GPU çıktısını reddeder (en büyük fark " + Diff(cpuOut, swapped).Max + ")", !ParityOk(cpuOut, swapped));
        }
    }
}
