using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G86 (T6-1 B): ölçülen flaş.
    internal static partial class Program
    {
        // ---------------------------------------------------------------- B: flaş ölçümü

        private const int G86W = 320, G86H = 180;

        /// <summary>3 sn, 30 fps sentetik kare dizisi: paint(kare, x, y) → (r, g, b).</summary>
        private static FlashMeter G86Meter(Func<int, int, int, int[]> paint)
        {
            var meter = new FlashMeter(G86W, G86H);
            var buf = new byte[G86W * G86H * 4];
            for (int f = 0; f < 90; f++)
            {
                for (int y = 0; y < G86H; y++)
                    for (int x = 0; x < G86W; x++)
                    {
                        int[] c = paint(f, x, y);
                        int i = (y * G86W + x) * 4;
                        buf[i] = (byte)c[2]; buf[i + 1] = (byte)c[1]; buf[i + 2] = (byte)c[0]; buf[i + 3] = 255;
                    }
                meter.Add((long)Math.Round(f * 1000.0 / 30), buf);
            }
            return meter;
        }

        /// <summary>hz frekanslı kare dalga: her periyodun ilk yarısı true.</summary>
        private static bool G86On(int frame, double hz)
        {
            return (int)Math.Floor(frame * 2 * hz / 30.0 + 1e-9) % 2 == 0;
        }

        private static readonly int[] G86Black = { 0, 0, 0 }, G86White = { 255, 255, 255 }, G86Red = { 255, 0, 0 };

        static partial void G86_Flash()
        {
            Section("G86-2 flaş ölçümü (karenin > %25'i, saniyede > 3 flaş; doygun kırmızı ayrı)");
            FlashMeter m2 = G86Meter((f, x, y) => G86On(f, 2) ? G86White : G86Black);
            Check("G86 2 Hz tam ekran GEÇER (saniyede 2 flaş)", m2.General().Count == 0 && m2.Red().Count == 0);
            Check("G86 3 Hz tam ekran GEÇER (sınır 'fazla')", G86Meter((f, x, y) => G86On(f, 3) ? G86White : G86Black).General().Count == 0);
            FlashMeter m5 = G86Meter((f, x, y) => G86On(f, 5) ? G86White : G86Black);
            List<FlashEpisode> g5 = m5.General();
            Check("bilerek-boz: 5 Hz tam ekran siyah-beyaz YAKALANIR (saniyede 5, tek dönem, baştan sona)", g5.Count == 1 && g5[0].FlashesPerSecond == 5 && g5[0].StartMs <= 134 && g5[0].EndMs >= 2800 && m5.Red().Count == 0,
                g5.Count == 0 ? "yok" : g5[0].StartMs + "-" + g5[0].EndMs + " x" + g5[0].FlashesPerSecond);
            FlashMeter r5 = G86Meter((f, x, y) => G86On(f, 5) ? G86Red : G86Black);
            Check("bilerek-boz: 5 Hz tam ekran KIRMIZI yakalanır (kırmızı kanalında)", r5.Red().Count == 1 && r5.Red()[0].FlashesPerSecond == 5, r5.Red().Count + "");
            Check("G86 2 Hz kırmızı GEÇER", G86Meter((f, x, y) => G86On(f, 2) ? G86Red : G86Black).Red().Count == 0);
            // %10 alan: 320x180'in ortasında 101x57'lik kutu
            FlashMeter a10 = G86Meter((f, x, y) => x >= 100 && x < 201 && y >= 60 && y < 117 && G86On(f, 5) ? G86White : G86Black);
            Check("G86 5 Hz ama alanın %10'u GEÇER", a10.General().Count == 0);
            FlashMeter a10r = G86Meter((f, x, y) => x >= 100 && x < 201 && y >= 60 && y < 117 && G86On(f, 5) ? G86Red : G86Black);
            Check("G86 5 Hz kırmızı, alanın %10'u GEÇER", a10r.Red().Count == 0 && a10r.General().Count == 0);
            Check("bilerek-boz: 5 Hz alanın %35'i yakalanır", G86Meter((f, x, y) => x < 112 && G86On(f, 5) ? G86White : G86Black).General().Count == 1);
            Check("G86 kaydırılan şeritler (yarısı açılıp yarısı kararır) flaş sayılmaz", G86Meter((f, x, y) => (x + f * 20) % 80 < 40 ? G86White : G86Black).General().Count == 0);
            int[] mid = { 128, 128, 128 }, mid2 = { 140, 140, 140 }, hi = { 242, 242, 242 };
            Check("G86 zayıf titreşim (parlaklık farkı < 0,10) sayılmaz", G86Meter((f, x, y) => G86On(f, 5) ? mid : mid2).General().Count == 0);
            Check("G86 iki yanı da parlak değişim (koyu taraf ≥ 0,80) sayılmaz", G86Meter((f, x, y) => G86On(f, 5) ? G86White : hi).General().Count == 0);

            // uçtan uca: proje render edilirken ölçülür
            string white = G86Png("beyaz", "white"), black = G86Png("siyah", "black"), red = G86Png("kirmizi", "red"), color = G45Png();
            Func<string, int, List<LintFinding>> strobeClips = (onPng, halfMs) =>
            {
                EditorSession s = G45Videoless(2000);
                for (int k = 0; k * halfMs < 2000; k++) G86Clip(s, k % 2 == 0 ? onPng : black, k * halfMs, halfMs);
                return ProjectLint.CheckRendered(s.Document, G45Effects);
            };
            List<LintFinding> e5 = strobeClips(white, 100);
            LintFinding fm = e5.FirstOrDefault(x => x.Kind == "flash_measured");
            Check("G86 render: 5 Hz beyaz/siyah klipler → flash_measured (an + sayı + 'resmî uygunluk testi değildir'), karanlık yarılar black_span olarak tekrarlanmaz",
                fm != null && fm.Severity == "warning" && fm.AtMs <= 134 && fm.Message.Contains("5 flaş") && fm.Message.Contains("resmî uygunluk testi değildir") && !G45Has(e5, "black_span") && !G45Has(e5, "flash_red"), G86Kinds(e5));
            List<LintFinding> er = strobeClips(red, 100);
            Check("G86 render: 5 Hz kırmızı/siyah → yalnız flash_red (aynı an iki bulgu olmaz)", er.Count(x => x.Kind == "flash_red") == 1 && !G45Has(er, "flash_measured"), G86Kinds(er));
            List<LintFinding> e2 = strobeClips(white, 250);
            Check("G86 render: 2 Hz beyaz/siyah → flaş bulgusu YOK", !G45Has(e2, "flash_measured") && !G45Has(e2, "flash_red"), G86Kinds(e2));

            EditorSession fx = G45Videoless(2000);
            G86Clip(fx, color, 0, 2000);
            for (int k = 0; k < 8; k++)
            {
                CommandResult r = fx.Execute("addEffect", new JObject { ["effect"] = "flash", ["startMs"] = k * 200, ["envelope"] = new JObject { ["attackMs"] = 0, ["holdMs"] = 67, ["decayMs"] = 33 } });
                if (!r.Ok) throw new InvalidOperationException("flash: " + r.Errors[0]);
            }
            JObject full = AnalysisReports.LintReport(fx.Document, G45Effects, false, null, null, System.Threading.CancellationToken.None);
            JObject fast = AnalysisReports.LintReport(fx.Document, G45Effects, true, null, null, System.Threading.CancellationToken.None);
            Func<JObject, string, int> count = (o, kind) => ((JArray)o["findings"]).Count(x => (string)x["kind"] == kind);
            Check("G86 render'sız lint 'flash_rate' (efekt sayımı) aynen çalışır", count(fast, "flash_rate") >= 1 && count(fast, "flash_measured") == 0);
            Check("G86 render'lı lint: ölçülen flaş aynı andaki flash_rate'in yerine geçer (tek bulgu)", count(full, "flash_measured") == 1 && count(full, "flash_rate") == 0,
                "ölçülen " + count(full, "flash_measured") + ", sayım " + count(full, "flash_rate"));
        }
    }
}
