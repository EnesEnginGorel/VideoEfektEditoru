using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace RenderSandbox
{
    /// <summary>
    /// G39 (EKSİKLER A2): ffmpeg kaynak okuması bozulunca dışa aktarma "Tamamlandı" DEMEMELİ.
    /// Çalışma kopyasından üç bozuk kopya: (a) %60'ta kesik, (b) ortasında 64 KB sıfır, (c) okurken okuyucu ffmpeg öldürülür.
    /// Bilerek-boz: kötü girdi düşmeli (Export başarısız, çıktı dosyası yok), iyi girdi geçmeli.
    /// </summary>
    internal static partial class Program
    {
        private static void T19_ReadFailures(Media m)
        {
            Section("19) G39 bozuk kaynak: Export / RenderFrameToPng / vfxcli (bilerek-boz)");
            byte[] bytes = File.ReadAllBytes(m.Path);   // çalışma kopyası faststart'lıdır (moov başta): kesilince yine açılır
            string cutPath = System.IO.Path.Combine(_dir, "g39_a_kesik60.mp4");
            File.WriteAllBytes(cutPath, bytes.Take((int)(bytes.Length * 0.6)).ToArray());
            string zeroPath = System.IO.Path.Combine(_dir, "g39_b_sifir64k.mp4");
            byte[] zero = (byte[])bytes.Clone();
            Array.Clear(zero, zero.Length / 2, 64 * 1024);
            File.WriteAllBytes(zeroPath, zero);

            Media cut = CopyMedia(m, cutPath), zeroed = CopyMedia(m, zeroPath);
            string fx = Shake30(1000);

            Console.WriteLine("   ÖLÇÜM (Export, 360p, beklenen " + TimeMap.FrameAtMs(m.Fps, m.DurationMs) + " kare):");
            Console.WriteLine("   durum | Ok | kod | çıkış kodu | okunan/beklenen | çıktı dosyası");

            // Sağlam
            string goodOut = System.IO.Path.Combine(_dir, "g39_saglam.mp4");
            ExportResult good = Export360(MakeDoc(m, fx), goodOut, null);
            Row("sağlam", good, goodOut);
            Check("bilerek-boz: sağlam kaynak → Export Ok, uyarı yok, dosya var",
                good.Ok && good.Warnings.Count == 0 && File.Exists(goodOut) && good.ReadOutcome != null && !good.ReadOutcome.HasDecodeErrors, Errors(good));

            // (a) kesik
            string cutOut = System.IO.Path.Combine(_dir, "g39_a.mp4");
            ExportResult a = Export360(MakeDoc(cut, fx), cutOut, null);
            Row("(a) %60 kesik", a, cutOut);
            Check("bilerek-boz: (a) kesik kaynak → Export BAŞARISIZ, MEDIA_DECODE_FAILED", !a.Ok && a.Errors.Count == 1 && a.Errors[0].Code == ErrorCodes.MediaDecodeFailed, Errors(a));
            Check("bilerek-boz: (a) yarım çıktı dosyası SİLİNDİ", !File.Exists(cutOut));
            string msg = a.Errors.Count > 0 ? a.Errors[0].Message : "";
            Console.WriteLine("   (a) mesaj: " + msg);
            Console.WriteLine("   (a) ipucu: " + (a.Errors.Count > 0 ? a.Errors[0].Hint : ""));
            Check("(a) mesaj: ne oldu + kare sayısı + ffmpeg'in son satırları; ipucu yeniden içe aktarma",
                msg.Contains("kare eksik") && msg.Contains("ffmpeg:") && a.Errors[0].Hint.Contains("yeniden içe aktar"), msg);

            // (b) içi bozuk: kareler tam (fps filtresi boşluğu doldurur) → başarılı + uyarı
            string zeroOut = System.IO.Path.Combine(_dir, "g39_b.mp4");
            ExportResult b = Export360(MakeDoc(zeroed, fx), zeroOut, null);
            Row("(b) 64 KB sıfır", b, zeroOut);
            Check("bilerek-boz: (b) içi bozuk kaynak → Export Ok + Warnings'te MEDIA_DECODE_WARNING",
                b.Ok && File.Exists(zeroOut) && b.Warnings.Count == 1 && b.Warnings[0].Code == ErrorCodes.MediaDecodeWarning, Errors(b) + " / " + string.Join("; ", b.Warnings));

            // (c) okurken okuyucu ffmpeg öldürülür
            string killOut = System.IO.Path.Combine(_dir, "g39_c.mp4");
            int killed = 0;
            ExportResult c = Export360(MakeDoc(m, fx), killOut, v => { if (v >= 0.3 && killed == 0) killed = KillReaderFfmpeg(); });
            Row("(c) okuyucu öldürüldü", c, killOut);
            Check("(c) okuyucu ffmpeg bulundu ve öldürüldü (" + killed + ")", killed == 1);
            Check("bilerek-boz: (c) öldürülen okuyucu → Export BAŞARISIZ, dosya yok",
                !c.Ok && c.Errors.Count == 1 && c.Errors[0].Code == ErrorCodes.MediaDecodeFailed && !File.Exists(killOut), Errors(c));
            int orphans = -1;
            for (int i = 0; i < 30; i++) { orphans = MyFfmpegChildren(); if (orphans == 0) break; Thread.Sleep(100); }
            Check("(c) sonrası yetim ffmpeg yok (" + orphans + ")", orphans == 0);

            // Tek kare: kesik bölgedeki an → anlaşılır hata; sağlam dosyada aynı an çalışır
            long atMs = m.DurationMs - 500;
            RenderFrameResult fa = RenderService.RenderFrameToPng(MakeDoc(cut, fx), Effects, atMs, System.IO.Path.Combine(_dir, "g39_a_kare.png"), 360);
            Console.WriteLine("   RenderFrameToPng (a) " + atMs + " ms: " + Errors(fa.Errors));
            Check("bilerek-boz: kesik dosyada kopuk bölgedeki kare → MEDIA_DECODE_FAILED",
                !fa.Ok && fa.Errors[0].Code == ErrorCodes.MediaDecodeFailed && fa.Errors[0].Message.Contains("ffmpeg"), Errors(fa.Errors));
            RenderFrameResult fg = RenderService.RenderFrameToPng(MakeDoc(m, fx), Effects, atMs, System.IO.Path.Combine(_dir, "g39_saglam_kare.png"), 360);
            Check("bilerek-boz: sağlam dosyada aynı an → Ok", fg.Ok, Errors(fg.Errors));

            T19_Cli(m, cut, cutPath);
        }

        /// <summary>vfxcli: başarısız render çıkış 1 + stderr'de hata JSON'u; bozuk kaynağı import → MEDIA_DECODE_FAILED.</summary>
        private static void T19_Cli(Media m, Media cut, string cutPath)
        {
            string proj = System.IO.Path.Combine(_dir, "g39_kesik.vfxproj");
            File.WriteAllText(proj, MakeDoc(cut, Add("flash", 1000)).ToJson(), new UTF8Encoding(false));
            string outMp4 = System.IO.Path.Combine(_dir, "g39_cli.mp4");
            CliResult r = Cli("render " + Q(proj) + " --out " + Q(outMp4) + " --height 360");
            JObject stderrJson = LastJsonLine(r.Err);
            Console.WriteLine("   vfxcli render (kesik) çıkış " + r.Code + ", stderr JSON: " + (stderrJson == null ? "(yok)" : stderrJson.ToString(Newtonsoft.Json.Formatting.None)));
            Check("bilerek-boz: vfxcli render kesik kaynak → çıkış 1, dosya yok", r.Code == 1 && !File.Exists(outMp4), r.Out + r.Err);
            Check("vfxcli render hata → stderr'de hata JSON'u (ok=false, code MEDIA_DECODE_FAILED)",
                stderrJson != null && (bool?)stderrJson["ok"] == false && (string)stderrJson.SelectToken("errors[0].code") == ErrorCodes.MediaDecodeFailed, r.Err);
            JObject outJson = SafeParse(r.Out);
            Check("vfxcli render hata → stdout JSON'u da aynı kod (eski biçim korunur)",
                outJson != null && (string)outJson.SelectToken("errors[0].code") == ErrorCodes.MediaDecodeFailed, r.Out);

            string gif = System.IO.Path.Combine(_dir, "g39_cli.gif");
            CliResult rg = Cli("render " + Q(proj) + " --out " + Q(gif) + " --width 160");
            Check("bilerek-boz: vfxcli render .gif kesik kaynak → çıkış 1, GIF yok", rg.Code == 1 && !File.Exists(gif), rg.Out + rg.Err);

            // Bozuk KAYNAĞI içe aktarma: kesik bir faststart kaynak (moov başta) üret
            string src = System.IO.Path.Combine(_dir, "g39_kaynak_kesik.mp4");
            byte[] whole = File.ReadAllBytes(m.Path);
            File.WriteAllBytes(src, whole.Take((int)(whole.Length * 0.6)).ToArray());
            string cache = System.IO.Path.Combine(_dir, "cache_g39_cli");
            CliResult ri = Cli("import " + Q(src) + " --cache-dir " + Q(cache));
            JObject ij = LastJsonLine(ri.Err);
            Console.WriteLine("   vfxcli import (kesik) çıkış " + ri.Code + ": " + (ij == null ? ri.Err : (string)ij.SelectToken("errors[0].message")));
            Check("bilerek-boz: vfxcli import kesik kaynak → çıkış 1, MEDIA_DECODE_FAILED (stderr JSON)",
                ri.Code == 1 && ij != null && (string)ij.SelectToken("errors[0].code") == ErrorCodes.MediaDecodeFailed, ri.Out + ri.Err);
            string[] left = Directory.Exists(cache) ? Directory.GetFiles(cache) : new string[0];
            Check("bilerek-boz: vfxcli import kesik kaynak → önbellekte dosya kalmadı", left.Length == 0, string.Join(", ", left));
        }

        // ---------------------------------------------------------------- yardımcılar

        private static Media CopyMedia(Media m, string path)
        {
            return new Media { Path = path, Width = m.Width, Height = m.Height, DurationMs = m.DurationMs, Fps = m.Fps, HasAudio = m.HasAudio };
        }

        private static ExportResult Export360(ProjectDocument doc, string outPath, Action<double> onProgress)
        {
            var progress = new ListProgress { OnReport = onProgress };
            return RenderService.Export(doc, Effects, new ExportOptions { OutputPath = outPath, MaxHeight = 360 }, progress, CancellationToken.None);
        }

        private static void Row(string name, ExportResult r, string outPath)
        {
            FrameReadOutcome o = r.ReadOutcome;
            string code = r.Errors.Count > 0 ? r.Errors[0].Code : r.Warnings.Count > 0 ? r.Warnings[0].Code : "-";
            Console.WriteLine("   " + name + " | " + r.Ok + " | " + code + " | " + (o == null ? "?" : o.ExitCode.ToString(CultureInfo.InvariantCulture))
                + " | " + (o == null ? "?" : o.FramesRead + "/" + o.ExpectedFrames) + " | " + (File.Exists(outPath) ? "VAR" : "yok"));
        }

        private static string Errors(ExportResult r) { return Errors(r.Errors); }

        private static string Errors(IEnumerable<EngineError> errors) { return string.Join("; ", errors.Select(e => e.ToString())); }

        /// <summary>Bu sürecin okuyucu ffmpeg çocuğunu (ham kareyi stdout'a yazan: "pipe:1") öldürür; öldürülen sayısını döndürür.</summary>
        private static int KillReaderFfmpeg()
        {
            int me = System.Diagnostics.Process.GetCurrentProcess().Id;
            int n = 0;
            using (var searcher = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name='ffmpeg.exe' AND ParentProcessId=" + me.ToString(CultureInfo.InvariantCulture)))
            using (ManagementObjectCollection c = searcher.Get())
            {
                foreach (ManagementObject o in c)
                {
                    string cmd = (string)o["CommandLine"] ?? "";
                    if (cmd.IndexOf("pipe:1", StringComparison.Ordinal) < 0) continue;
                    using (var p = System.Diagnostics.Process.GetProcessById(Convert.ToInt32(o["ProcessId"], CultureInfo.InvariantCulture)))
                    {
                        p.Kill();
                        p.WaitForExit(5000);
                    }
                    n++;
                }
            }
            return n;
        }

        /// <summary>stderr'deki son JSON satırı (ilerleme satırları arasında); yoksa null.</summary>
        private static JObject LastJsonLine(string text)
        {
            foreach (string line in (text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Reverse())
            {
                string t = line.Trim();
                if (!t.StartsWith("{", StringComparison.Ordinal)) continue;
                JObject o = SafeParse(t);
                if (o != null) return o;
            }
            return null;
        }
    }
}
