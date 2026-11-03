using System;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Render;

namespace ExportUiSandbox
{
    /// <summary>
    /// G39 bilerek-boz (EKSİKLER A2): kaynak video kesikse dışa aktarma diyaloğu "Bitti" DEMEMELİ, hata kodunu göstermeli ve
    /// yarım mp4 kalmamalı. Bilinen iyi: aynı belge sağlam kaynakla "Bitti" der (4. test de bunu sınar).
    /// </summary>
    internal static partial class Program
    {
        private static void T13_CorruptSource(Media m)
        {
            Section("13) G39 bilerek-boz: kesik kaynakla dışa aktarma 'Bitti' demez");
            byte[] bytes = File.ReadAllBytes(m.Path);   // çalışma kopyası faststart'lı: kesilince yine açılır, veri yarım
            string cutPath = System.IO.Path.Combine(_dir, "kesik60.mp4");
            File.WriteAllBytes(cutPath, bytes.Take((int)(bytes.Length * 0.6)).ToArray());
            var cut = new Media { Path = cutPath, Width = m.Width, Height = m.Height, DurationMs = m.DurationMs, Fps = m.Fps };

            string bad = System.IO.Path.Combine(_dir, "kesik_cikti.mp4");
            using (var d = new TestDialog(MakeDoc(cut, Add("flash", 1000)), "kesik"))
            {
                d.OutputPath = bad;
                ExportResult r = Pump(Start(d), null);
                Console.WriteLine("   StatusText: " + d.StatusText.Replace("\r\n", " / "));
                Check("bilerek-boz: kesik kaynak → Ok=false, MEDIA_DECODE_FAILED, yarım dosya yok",
                    !r.Ok && r.Errors.Count > 0 && r.Errors[0].Code == ErrorCodes.MediaDecodeFailed && !File.Exists(bad),
                    string.Join("; ", r.Errors.Select(e => e.ToString())));
                Check("bilerek-boz: kesik kaynak → StatusText 'Bitti' DEMİYOR, hata kodunu gösteriyor",
                    !d.StatusText.Contains("Bitti") && d.StatusText.Contains(ErrorCodes.MediaDecodeFailed), d.StatusText);
                Check("kesik kaynak → ilerleme %100'e çıkmadı", d.ProgressFraction < 1.0, d.ProgressText);
            }

            string good = System.IO.Path.Combine(_dir, "saglam_cikti.mp4");
            using (var d = new TestDialog(MakeDoc(m, Add("flash", 1000)), "saglam"))
            {
                d.OutputPath = good;
                d.ResolutionTabs.SelectedIndex = 0;   // 480p: hızlı
                ExportResult r = Pump(Start(d), null);
                Check("bilerek-boz: sağlam kaynak → Ok, StatusText 'Bitti', dosya var",
                    r.Ok && d.StatusText.Contains("Bitti") && File.Exists(good), d.StatusText);
            }
        }
    }
}
