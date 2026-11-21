using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace RenderSandbox
{
    // G54 · GPU çizim (Skia OpenGL). Testler CPU'da kalır (bayt aynılık); GPU yalnız burada, "CPU ile ≤ 2/255" ölçütüyle sınanır.
    // GPU yoksa bu gruptaki GPU kontrolleri "ATLANDI (neden)" yazar, KALDI değil. Çıktılar: %TEMP%\RenderSandbox\g54_*.
    internal static partial class Program
    {
        private const int PW = 1920, PH = 1080;
        private static GpuDevice _gpu;          // ana iş parçacığında kurulan paylaşımlı cihaz (yoksa null)
        private static string _gpuReason;

        private static void Skip(string name, string reason)
        {
            Console.WriteLine("ATLANDI " + name + " (" + reason + ")");
        }

        private static void T28_G54()
        {
            Section("28) G54 · GPU çizim: arka uç seçimi, düşüş, parite");
            T28_Defaults();
            string reason;
            _gpu = GpuDevice.TryCreate(RenderBackend.Gpu, out reason);
            _gpuReason = reason;
            if (_gpu == null) Console.WriteLine("   GPU YOK: " + reason + " — GPU kontrolleri ATLANDI (bu makinede GPU bekleniyordu: nedeni raporla)");
            else Console.WriteLine("   GL_RENDERER: " + _gpu.Renderer + " | " + _gpu.Version);
            try
            {
                T28_Parity();
                T41_Hash();      // G41: hashI12 GPU=CPU bit eşit + dağılım (Program.G41.cs)
                T41_Parity();    // G41: 5 ışık efektinin parite kapısı (istisnasız)
                T_G57_Parity();  // G57-A: yeni çeşitlerin parite kapısı (Program.G57.cs)
                T28_Compositor();
                T28_Fallback();
                T28_Threads();
                T28_Memory();
                T28_ExportBackend();
            }
            finally
            {
                if (_gpu != null) { _gpu.Dispose(); _gpu = null; }
            }
        }

        // ---------------------------------------------------------------- Varsayılan arka uç

        /// <summary>Altın kare yolu CPU'da mı: BackendInfo tam olarak "CPU" (GPU denenmedi, düşüş de değil).</summary>
        private static bool IsPlainCpu(string backendInfo) { return backendInfo == "CPU"; }

        private static void T28_Defaults()
        {
            Environment.SetEnvironmentVariable("VFX_GPU", null);
            using (var r = new Renderer(Effects)) Check("kütüphane varsayılanı Cpu: Renderer.BackendInfo = \"" + r.BackendInfo + "\"", IsPlainCpu(r.BackendInfo) && !r.IsGpu);
            using (var c = new Compositor(Effects)) Check("kütüphane varsayılanı Cpu: Compositor.BackendInfo = \"" + c.BackendInfo + "\"", IsPlainCpu(c.BackendInfo) && !c.IsGpu);
            using (var p = new PreviewPlayer(Effects, null)) Check("kütüphane varsayılanı Cpu: PreviewPlayer.BackendInfo = \"" + p.BackendInfo + "\"", IsPlainCpu(p.BackendInfo) && !p.IsGpu);
            Check("kütüphane varsayılanı Cpu: ExportOptions.Backend = " + new ExportOptions().Backend, new ExportOptions().Backend == RenderBackend.Cpu);

            // Altın kare yardımcıları (Render / RenderAt) varsayılan kurucuyla çalışır: CPU
            using (var c = new Compositor(Effects))
                Check("altın kareler CPU'da: RenderAt yolundaki Compositor CPU", IsPlainCpu(c.BackendInfo));
            // bilerek-boz: testler bilerek Auto'ya çevrilirse "altın kareler CPU'da" denetimi DÜŞMELİ
            using (var c = new Compositor(Effects, RenderBackend.Auto))
                Check("bilerek-boz: Auto seçilince \"altın kareler CPU'da\" denetimi düşer (BackendInfo = \"" + c.BackendInfo + "\")", !IsPlainCpu(c.BackendInfo));
        }

        // ---------------------------------------------------------------- CPU / GPU parite (her yerleşik efekt, 1080p, zarf tepesi)

        /// <summary>
        /// Belirlenimli test karesi. detailed=true: renk geçişleri + ince xor deseni (BM denemesiyle aynı; her piksel komşusundan çok farklı:
        /// örnekleme noktası 1 piksel kayarsa fark 255'e çıkar → "stres" girdisi, yalnız rapor). detailed=false: yumuşak renk geçişi
        /// (komşu piksel farkı ≤ 1/255): 1 piksellik örnekleme kayması en çok ~1/255 fark verir → kapı bu girdi ile ölçülür.
        /// </summary>
        private static byte[] ParityInput(bool detailed)
        {
            var px = new byte[PW * PH * 4];
            for (int y = 0; y < PH; y++)
                for (int x = 0; x < PW; x++)
                {
                    int i = (y * PW + x) * 4;
                    px[i] = (byte)((x * 255) / PW); px[i + 1] = (byte)((y * 255) / PH);
                    px[i + 2] = detailed ? (byte)(((x ^ y) & 31) * 8) : (byte)(((x + y) * 255) / (PW + PH));
                    px[i + 3] = 255;
                }
            return px;
        }

        private struct DiffStats { public int Max; public double Mean, OverPct; }

        private static DiffStats Diff(byte[] a, byte[] b)
        {
            int max = 0; long sum = 0, over = 0, n = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if ((i & 3) == 3) continue;   // alfa opak
                int d = Math.Abs(a[i] - b[i]);
                sum += d; n++;
                if (d > max) max = d;
                if (d > 2) over++;
            }
            return new DiffStats { Max = max, Mean = (double)sum / n, OverPct = over * 100.0 / n };
        }

        private static bool ParityOk(byte[] cpu, byte[] gpu) { return Diff(cpu, gpu).Max <= 2; }

        private static bool UsesHash(string code)
        {
            string text;
            return G51ParityReportOnly.Contains(code) || (TryGetSksl(code, out text) && (text.Contains("hash12") || text.Contains("noise2")));
        }

        private static bool TryGetSksl(string code, out string text)
        {
            text = null;
            foreach (BuiltInEffect e in BuiltInEffects.LoadAll())
                if (e.Code == code) { text = e.Sksl; return true; }
            return false;
        }

        private static ProjectDocument SingleEffectDoc(string code)
        {
            EditorSession s = NewSession();
            EffectOn(s, code);   // 1 / 2000 / 1 ms zarf: 1000 ms'de uEnv = 1 (tepe)
            return s.Snapshot();
        }

        private static readonly HashSet<string> Quantizers = new HashSet<string>(StringComparer.Ordinal) { "dither", "halftone" };

        private sealed class ParityRow
        {
            public string Code;
            public bool Hash;
            public DiffStats Smooth, Detailed;
            public byte[] CpuDetailed, GpuDetailed;
        }

        private static void RenderBoth(string code, byte[] input, byte[] cpuOut, byte[] gpuOut, out bool gpuOk, out string info)
        {
            ProjectDocument doc = SingleEffectDoc(code);
            using (var rc = new Renderer(Effects)) { rc.Prepare(doc); rc.RenderFrame(input, cpuOut, PW, PH, 30); }
            using (var rg = new Renderer(Effects, _gpu))
            {
                rg.Prepare(doc);
                rg.RenderFrame(input, gpuOut, PW, PH, 30);
                gpuOk = rg.IsGpu;
                info = rg.BackendInfo;
            }
        }

        private static void T28_Parity()
        {
            Section("28a) CPU / GPU parite: her yerleşik efekt tek başına, 1080p, zarf tepesi (kare 30 = 1000 ms)");
            if (_gpu == null) { Skip("parite", _gpuReason); return; }
            byte[] smooth = ParityInput(false), detailed = ParityInput(true);
            var cpuOut = new byte[smooth.Length];
            var gpuOut = new byte[smooth.Length];
            var rows = new List<ParityRow>();
            int gated = 0, gatedFailed = 0;

            foreach (string code in Effects.Codes.OrderBy(c => c, StringComparer.Ordinal))
            {
                bool ok1, ok2; string info1, info2;
                var row = new ParityRow { Code = code, Hash = UsesHash(code) };
                RenderBoth(code, smooth, cpuOut, gpuOut, out ok1, out info1);
                row.Smooth = Diff(cpuOut, gpuOut);
                RenderBoth(code, detailed, cpuOut, gpuOut, out ok2, out info2);
                row.Detailed = Diff(cpuOut, gpuOut);
                row.CpuDetailed = (byte[])cpuOut.Clone();
                row.GpuDetailed = (byte[])gpuOut.Clone();
                if (!ok1 || !ok2) { Check("parite " + code + ": GPU'da çizildi", false, info1 + " / " + info2); continue; }
                rows.Add(row);
                if (!row.Hash)
                {
                    gated++;
                    // Kuantize eden efektler (dither, halftone): renk bir eşiği geçince basamak atlar; GPU'nun kayan nokta farkı eşik yakınındaki
                    // piksellerde bütün basamağı (1/n) çevirir → "en büyük fark" doğası gereği büyüktür. Bunlar için kapı: ortalama ≤ 1,5 ve >2 olan ≤ %15.
                    bool quant = Quantizers.Contains(code);
                    bool ok = quant ? row.Smooth.Mean <= 1.5 && row.Smooth.OverPct <= 15 : row.Smooth.Max <= 2;
                    if (!ok) gatedFailed++;
                    Check("parite " + code + " (hash'siz" + (quant ? ", kuantize: ort ≤ 1,5 ve >2 ≤ %15" : "") + ", yumuşak girdi): en büyük kanal farkı " + row.Smooth.Max
                        + (quant ? "" : " ≤ 2/255") + " (ort " + row.Smooth.Mean.ToString("0.000", CultureInfo.InvariantCulture) + ", >2 %" + row.Smooth.OverPct.ToString("0.00", CultureInfo.InvariantCulture)
                        + "; ayrıntılı girdide en büyük " + row.Detailed.Max + ")", ok);
                }
            }

            var sb = new StringBuilder();
            sb.AppendLine("G54 CPU/GPU parite (1080p, kare 30, zarf tepesi). GL_RENDERER: " + _gpu.Renderer);
            sb.AppendLine("YUMUŞAK girdi = kapı (hash'siz ≤ 2/255); AYRINTILI girdi (xor deseni) = stres, yalnız rapor.");
            sb.AppendLine("efekt          hash?  | yumuşak: en büyük  ort    >2 %  | ayrıntılı: en büyük  ort    >2 %");
            foreach (ParityRow r in rows.OrderByDescending(x => x.Detailed.Max))
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-14} {1,-5}  | {2,17} {3,6:F3} {4,7:F3} | {5,18} {6,6:F3} {7,7:F3}",
                    r.Code, r.Hash ? "evet" : "hayır", r.Smooth.Max, r.Smooth.Mean, r.Smooth.OverPct, r.Detailed.Max, r.Detailed.Mean, r.Detailed.OverPct));
            string table = Path.Combine(_dir, "g54_gpu_cpu_fark.txt");
            File.WriteAllText(table, sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine("   TABLO: " + table);
            foreach (ParityRow r in rows.Where(x => x.Hash))
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "   rapor (hash'li) {0,-12} yumuşak: en büyük {1,3} ort {2:F3} >2 %{3:F2} | ayrıntılı: en büyük {4,3} ort {5:F3} >2 %{6:F2}",
                    r.Code, r.Smooth.Max, r.Smooth.Mean, r.Smooth.OverPct, r.Detailed.Max, r.Detailed.Mean, r.Detailed.OverPct));
            int strict = rows.Count(r => !r.Hash && r.Smooth.Max <= 2);
            Check("parite: hash'siz " + gated + " efektten " + strict + " tanesi katı ≤ 2/255 (yumuşak girdi); kalanlar kuantize: " + string.Join(", ", Quantizers), gated > 0 && gatedFailed == 0);

            // PNG şeridi: ayrıntılı girdide en büyük farklı 4 efekt (CPU | GPU | fark ×8)
            var top = rows.OrderByDescending(x => x.Detailed.Max).ThenByDescending(x => x.Detailed.Mean).Take(4)
                .Select(x => Tuple.Create(x.Code, x.Hash, x.Detailed, x.CpuDetailed, x.GpuDetailed)).ToList();
            SaveParityStrip("g54_gpu_cpu_serit.png", top);

            // bilerek-boz (a): indirmede R ve B yer değiştirirse parite kontrolü DÜŞMELİ
            ParityRow pick = rows.FirstOrDefault(r => r.Code == "tint") ?? rows.First(r => !r.Hash);
            byte[] swapped = (byte[])pick.GpuDetailed.Clone();
            for (int i = 0; i < swapped.Length; i += 4) { byte t = swapped[i]; swapped[i] = swapped[i + 2]; swapped[i + 2] = t; }
            Check("bilerek-boz: R/B yer değişince parite kontrolü düşer (" + pick.Code + ": en büyük fark " + Diff(pick.CpuDetailed, swapped).Max + ")", !ParityOk(pick.CpuDetailed, swapped));
            Check("parite kontrolü iyi girdiyi geçirir (" + pick.Code + ": en büyük fark " + Diff(pick.CpuDetailed, pick.GpuDetailed).Max + ")", ParityOk(pick.CpuDetailed, pick.GpuDetailed));
        }

        private static void SaveParityStrip(string name, List<Tuple<string, bool, DiffStats, byte[], byte[]>> items)
        {
            if (items.Count == 0) return;
            const int pw = 640, ph = 360, gap = 6;
            int sw = 3 * pw + 2 * gap, sh = items.Count * ph + (items.Count - 1) * gap;
            var strip = new byte[sw * sh * 4];
            for (int i = 3; i < strip.Length; i += 4) strip[i] = 255;
            for (int row = 0; row < items.Count; row++)
            {
                byte[] cpu = items[row].Item4, gpu = items[row].Item5;
                for (int y = 0; y < ph; y++)
                    for (int x = 0; x < pw; x++)
                    {
                        int[] avgC = new int[3], avgG = new int[3];
                        int mx = 0;
                        for (int dy = 0; dy < 3; dy++)
                            for (int dx = 0; dx < 3; dx++)
                            {
                                int si = ((y * 3 + dy) * PW + (x * 3 + dx)) * 4;
                                for (int c = 0; c < 3; c++)
                                {
                                    avgC[c] += cpu[si + c]; avgG[c] += gpu[si + c];
                                    mx = Math.Max(mx, Math.Abs(cpu[si + c] - gpu[si + c]));
                                }
                            }
                        int oy = row * (ph + gap) + y;
                        for (int c = 0; c < 3; c++)
                        {
                            strip[(oy * sw + x) * 4 + c] = (byte)(avgC[c] / 9);
                            strip[(oy * sw + pw + gap + x) * 4 + c] = (byte)(avgG[c] / 9);
                            strip[(oy * sw + 2 * (pw + gap) + x) * 4 + c] = (byte)Math.Min(255, mx * 8);
                        }
                    }
            }
            string path = System.IO.Path.Combine(_dir, name);
            RenderService.WritePng(strip, sw, sh, path);
            Console.WriteLine("   PNG: " + path + "  (satırlar: " + string.Join(", ", items.Select(i => i.Item1)) + "; sütunlar: CPU | GPU | fark ×8)");
        }

        // ---------------------------------------------------------------- Compositor GPU = CPU (G40'ın sentetik projelerinden)

        private static byte[] ComposeRender(ProjectDocument doc, long ms, GpuDevice dev, out string info)
        {
            using (var c = dev != null ? new Compositor(Effects, dev) : new Compositor(Effects))
            {
                RenderPrepareResult prep = c.Prepare(doc, CW, CH);
                if (!prep.Ok) throw new InvalidOperationException("Prepare: " + string.Join("; ", prep.Errors));
                var buf = new byte[CW * CH * 4];
                c.RenderFrame(buf, TimeMap.FrameAtMs(new FrameRate(30, 1), ms));
                if (c.ReadErrors.Count > 0) throw new InvalidOperationException("okuma: " + string.Join("; ", c.ReadErrors));
                info = c.BackendInfo;
                return buf;
            }
        }

        private static void CompareScene(string name, ProjectDocument doc, long ms)
        {
            string ci, gi;
            byte[] cpu = ComposeRender(doc, ms, null, out ci);
            byte[] gpu = ComposeRender(doc, ms, _gpu, out gi);
            DiffStats d = Diff(cpu, gpu);
            bool onGpu = gi.StartsWith("GPU", StringComparison.Ordinal);
            // Geometri kenarı (döndürülmüş klip kenarı, bilineer örnekleme sınırı): piksel merkezi kenara çok yakınsa CPU ve GPU farklı yana düşebilir;
            // bu birkaç ayrık piksel "en büyük fark"ı büyütür. Kapı: >2 olan piksel ≤ %3 ve ortalama ≤ 0,5 (bilineer büyütmede CPU sabit nokta, GPU kayan nokta: kontrastlı kenarda ≤ ~16/255); en büyük fark rapor (katı ≤2: ✅/❌).
            bool gate = onGpu && d.OverPct <= 3 && d.Mean <= 0.5;
            Check("Compositor GPU = CPU: " + name + " (GPU'da çizildi: " + (onGpu ? "evet" : gi) + "; en büyük fark " + d.Max + ", ort " + d.Mean.ToString("0.000", CultureInfo.InvariantCulture)
                + ", >2 %" + d.OverPct.ToString("0.000", CultureInfo.InvariantCulture) + "; katı ≤ 2/255: " + (d.Max <= 2 ? "✅" : "❌ kenar pikselleri") + ")", gate);
            SaveStrip("g54_comp_" + name.Split(' ')[0] + ".png", CW, CH, cpu, gpu, DiffImage(cpu, gpu));
        }

        private static byte[] DiffImage(byte[] a, byte[] b)
        {
            var o = new byte[a.Length];
            for (int i = 0; i < a.Length; i += 4)
            {
                for (int c = 0; c < 3; c++) o[i + c] = (byte)Math.Min(255, Math.Abs(a[i + c] - b[i + c]) * 8);
                o[i + 3] = 255;
            }
            return o;
        }

        private static void T28_Compositor()
        {
            Section("28b) Compositor GPU = CPU: PiP + dönüşüm, yarı saydam görsel, maske feather, kamera zoom + sarsıntı (hash'siz efektlerle)");
            if (_gpu == null) { Skip("Compositor parite", _gpuReason); return; }

            Media detail = MakeMedia("g54_detail", "testsrc2=size=320x180:rate=30:duration=2", false);
            Media red = ColorMedia("g54_red", "red");

            // A) PiP + dönüşüm (ölçek, döndürme, konum) + ayar katmanında vignette
            {
                EditorSession s = NewSession();
                AddClipCmd(s, AddMediaCmd(s, detail), 0, 0, 2000);
                string pip = AddClipCmd(s, AddMediaCmd(s, red), 0, 0, 2000);
                Cmd(s, "setTransform", "{\"id\":\"" + pip + "\",\"scale\":0.5,\"rotationDeg\":20,\"x\":0.65,\"y\":0.4}");
                EffectOn(s, "vignette");
                CompareScene("A-pip-donusum", s.Snapshot(), 500);
            }

            // B) Yarı saydam görsel klibi
            {
                string png = System.IO.Path.Combine(_dir, "g54_alpha.png");
                using (var bmp = new SKBitmap(new SKImageInfo(200, 100, SKColorType.Bgra8888, SKAlphaType.Premul)))
                using (var canvas = new SKCanvas(bmp))
                using (var paint = new SKPaint { Color = new SKColor(255, 40, 40, 255) })
                {
                    canvas.Clear(SKColors.Transparent);
                    canvas.DrawCircle(100, 50, 45, paint);
                    paint.Color = new SKColor(40, 40, 255, 128);
                    canvas.DrawRect(0, 0, 100, 100, paint);   // yarı saydam mavi yarım
                    using (SKImage img = SKImage.FromBitmap(bmp))
                    using (SKData data = img.Encode(SKEncodedImageFormat.Png, 100))
                    using (FileStream fs = File.Create(png)) data.SaveTo(fs);
                }
                EditorSession s = NewSession();
                AddClipCmd(s, AddMediaCmd(s, detail), 0, 0, 2000);
                string imgMedia = Cmd(s, "addMedia", new JObject { ["path"] = png, ["kind"] = "image", ["width"] = 200, ["height"] = 100 }.ToString());
                string ic = Cmd(s, "addClip", "{\"media\":\"" + imgMedia + "\",\"startMs\":0,\"durationMs\":2000}");
                Cmd(s, "setTransform", "{\"id\":\"" + ic + "\",\"scale\":0.8,\"opacity\":0.6,\"rotationDeg\":-15}");
                CompareScene("B-gorsel-yari-saydam", s.Snapshot(), 500);
            }

            // C) Maske feather: efekt maskesi (invert, dikdörtgen, yumuşak kenar) ve klip maskesi (elips)
            {
                EditorSession s = NewSession();
                AddClipCmd(s, AddMediaCmd(s, detail), 0, 0, 2000);
                string fx = Cmd(s, "addEffect", "{\"effect\":\"invert\",\"startMs\":0,\"envelope\":{\"attackMs\":1,\"holdMs\":2000,\"decayMs\":1,\"curve\":\"linear\"}}");
                Cmd(s, "setMask", "{\"id\":\"" + fx + "\",\"mask\":{\"shape\":\"rect\",\"x\":0.5,\"y\":0.5,\"w\":0.5,\"h\":1,\"feather\":0.1}}");
                string pip = AddClipCmd(s, AddMediaCmd(s, red), 0, 0, 2000);
                Cmd(s, "setTransform", "{\"id\":\"" + pip + "\",\"scale\":0.5,\"x\":0.3,\"y\":0.5}");
                Cmd(s, "setMask", "{\"id\":\"" + pip + "\",\"mask\":{\"shape\":\"ellipse\",\"x\":0.5,\"y\":0.5,\"w\":0.8,\"h\":0.8,\"feather\":0.05}}");
                CompareScene("C-maske-feather", s.Snapshot(), 500);
            }

            // D) Kamera: yakınlaştırma + tohumlu sarsıntı (klip efektiyle: rgbsplit)
            {
                EditorSession s = NewSession();
                string c = AddClipCmd(s, AddMediaCmd(s, detail), 0, 0, 2000);
                Cmd(s, "addEffect", "{\"effect\":\"rgbsplit\",\"startMs\":0,\"clip\":\"" + c + "\",\"envelope\":{\"attackMs\":1,\"holdMs\":2000,\"decayMs\":1,\"curve\":\"linear\"}}");
                Cmd(s, "setCamera", "{\"zoom\":1.5,\"shake\":{\"amp\":0.03,\"freq\":8,\"seed\":7}}");
                CompareScene("D-kamera-zoom-sarsinti", s.Snapshot(), 500);
            }
        }

        // ---------------------------------------------------------------- Düşüş

        private static bool FellBackToCpu(Compositor c) { return !c.IsGpu && c.BackendInfo.StartsWith("CPU", StringComparison.Ordinal); }

        private static void T28_Fallback()
        {
            Section("28c) Düşüş: VFX_GPU=fail / off, bağlam kapanınca, günlük satırı");
            string logPath = System.IO.Path.Combine(_dir, "g54_render.log");
            RenderLog.PathOverride = logPath;
            try
            {
                Media detail = MakeMedia("g54_fb", "testsrc2=size=320x180:rate=30:duration=2", false);
                EditorSession s = NewSession();
                AddClipCmd(s, AddMediaCmd(s, detail), 0, 0, 2000);
                EffectOn(s, "vignette");
                EffectOn(s, "shake");
                ProjectDocument doc = s.Snapshot();
                string ci;
                byte[] cpuRef = ComposeRender(doc, 500, null, out ci);

                // VFX_GPU=fail: çökme yok, çıktı CPU ile bayt aynı, BackendInfo CPU(neden), günlükte neden satırı
                Environment.SetEnvironmentVariable("VFX_GPU", "fail");
                try
                {
                    byte[] buf = new byte[CW * CH * 4];
                    string info;
                    using (var c = new Compositor(Effects, RenderBackend.Auto))
                    {
                        RenderPrepareResult prep = c.Prepare(doc, CW, CH);
                        Check("VFX_GPU=fail: hazırlık başarılı", prep.Ok);
                        c.RenderFrame(buf, TimeMap.FrameAtMs(new FrameRate(30, 1), 500));
                        info = c.BackendInfo;
                    }
                    Check("VFX_GPU=fail: BackendInfo CPU(...) (\"" + info + "\")", info.StartsWith("CPU (", StringComparison.Ordinal) && info.Contains("VFX_GPU=fail"));
                    Check("VFX_GPU=fail: çıktı CPU ile bayt bayt aynı", Same(cpuRef, buf));
                    string log = File.Exists(logPath) ? File.ReadAllText(logPath) : "";
                    Check("VFX_GPU=fail: günlükte neden satırı var", log.Contains("VFX_GPU=fail") && log.Contains("| CPU |"));
                    using (var r = new Renderer(Effects, RenderBackend.Auto))
                        Check("VFX_GPU=fail: Renderer de CPU(...)", r.BackendInfo.StartsWith("CPU (", StringComparison.Ordinal) && !r.IsGpu);
                }
                finally { Environment.SetEnvironmentVariable("VFX_GPU", null); }

                // VFX_GPU=off: Auto → CPU
                Environment.SetEnvironmentVariable("VFX_GPU", "off");
                try
                {
                    using (var c = new Compositor(Effects, RenderBackend.Auto))
                        Check("VFX_GPU=off: Auto CPU'da kalır (\"" + c.BackendInfo + "\")", !c.IsGpu && c.BackendInfo.StartsWith("CPU (", StringComparison.Ordinal) && c.BackendInfo.Contains("VFX_GPU=off"));
                }
                finally { Environment.SetEnvironmentVariable("VFX_GPU", null); }

                if (_gpu == null) { Skip("GPU günlük satırı, bağlam kapanınca düşüş, hata düşüşü", _gpuReason); return; }
                // Bağlam kurulumları birbirine karışmasın: paylaşımlı cihaz kapatılır, her alt sınama kendi cihazını açar/kapatır
                _gpu.Dispose();
                _gpu = null;

                // Günlük: GPU açılışında TEK satır (tarih | vendor | renderer | version | GPU)
                File.Delete(logPath);
                using (var c = new Compositor(Effects, RenderBackend.Gpu))
                {
                    string[] lines = File.Exists(logPath) ? File.ReadAllLines(logPath) : new string[0];
                    Check("GPU açılışı günlüğe TEK satır yazar (\"" + (lines.Length > 0 ? lines[0] : "") + "\")",
                        lines.Length == 1 && lines[0].Contains("| GPU") && lines[0].Contains(c.BackendInfo.Replace("GPU: ", "")));
                }

                // Bağlam kapanınca (GPU'da bir kare çizildikten sonra): sonraki kare CPU'da, bayt aynı, çökme yok
                string r1;
                GpuDevice dev = GpuDevice.TryCreate(RenderBackend.Gpu, out r1);
                using (var c = new Compositor(Effects, dev))
                {
                    c.Prepare(doc, CW, CH);
                    var tmp = new byte[CW * CH * 4];
                    c.RenderFrame(tmp, 15);
                    bool gpuBefore = c.IsGpu;
                    dev.Dispose();   // bağlam bilerek kapatıldı
                    var after = new byte[CW * CH * 4];
                    c.RenderFrame(after, 15);
                    Check("bağlam kapanınca düşüş: önce GPU'ydu, sonraki kare CPU'da (\"" + c.BackendInfo + "\")", gpuBefore && FellBackToCpu(c));
                    Check("bağlam kapanınca düşüş: çıktı CPU ile bayt bayt aynı", Same(cpuRef, after));
                }

                // bilerek-boz (c): bağlamı kapatılmamış (sağlıklı GPU) Compositor için "CPU'ya geçti" denetimi DÜŞMELİ
                GpuDevice dev1 = GpuDevice.TryCreate(RenderBackend.Gpu, out r1);
                using (var healthy = new Compositor(Effects, dev1))
                {
                    healthy.Prepare(doc, CW, CH);
                    var tmp = new byte[CW * CH * 4];
                    healthy.RenderFrame(tmp, 15);
                    Check("bilerek-boz: düşmemiş GPU yolu için \"CPU'ya geçti\" denetimi düşer (BackendInfo = \"" + healthy.BackendInfo + "\")", !FellBackToCpu(healthy));
                }
                dev1.Dispose();

                // Çizim sırasında GPU hata verirse (Fail): kare CPU'da yeniden çizilir
                GpuDevice dev2 = GpuDevice.TryCreate(RenderBackend.Gpu, out r1);
                using (var c = new Compositor(Effects, dev2))
                {
                    c.Prepare(doc, CW, CH);
                    var tmp = new byte[CW * CH * 4];
                    c.RenderFrame(tmp, 15);
                    dev2.Fail("test: bilerek hata", null);
                    c.RenderFrame(tmp, 15);
                    Check("GPU hata verince (Fail): kare CPU'da yeniden çizilir, bayt aynı (\"" + c.BackendInfo + "\")", FellBackToCpu(c) && Same(cpuRef, tmp));
                }
                dev2.Dispose();

                // Renderer (basit yol) için de aynı düşüş
                byte[] input = ReadFrame(detail.Path, detail.Width, detail.Height, detail.Fps, 15);
                ProjectDocument simple = MakeDoc(detail, Add("vignette", 0, "\"envelope\":{\"attackMs\":1,\"holdMs\":1900,\"decayMs\":1,\"curve\":\"linear\"}"));
                var refOut = new byte[input.Length];
                using (var rc = new Renderer(Effects)) { rc.Prepare(simple); rc.RenderFrame(input, refOut, detail.Width, detail.Height, 15); }
                GpuDevice dev3 = GpuDevice.TryCreate(RenderBackend.Gpu, out r1);
                using (var rr = new Renderer(Effects, dev3))
                {
                    rr.Prepare(simple);
                    var o = new byte[input.Length];
                    rr.RenderFrame(input, o, detail.Width, detail.Height, 15);
                    bool wasGpu = rr.IsGpu;
                    dev3.Dispose();
                    rr.RenderFrame(input, o, detail.Width, detail.Height, 15);
                    Check("Renderer: bağlam kapanınca CPU'ya düşer, çıktı CPU ile bayt aynı (önce GPU: " + wasGpu + ", sonra \"" + rr.BackendInfo + "\")",
                        wasGpu && !rr.IsGpu && Same(refOut, o));
                }

                // _gpu yeniden: sonraki testler onu kullanır
                _gpu = GpuDevice.TryCreate(RenderBackend.Gpu, out _gpuReason);
            }
            finally { RenderLog.PathOverride = null; }
        }

        // ---------------------------------------------------------------- İş parçacığı

        private static void T28_Threads()
        {
            Section("28d) GPU nesnesine başka iş parçacığından erişim açık hata verir");
            if (_gpu == null) { Skip("iş parçacığı", _gpuReason); return; }
            RenderTarget t = _gpu.CreateTarget(64, 64);
            try
            {
                Exception e1 = null, e2 = null, e3 = null;
                var th = new Thread(() =>
                {
                    try { t.Clear(SKColors.Red); } catch (Exception ex) { e1 = ex; }
                    try { using (t.Snapshot()) { } } catch (Exception ex) { e2 = ex; }
                    try { _gpu.CreateTarget(8, 8).Dispose(); } catch (Exception ex) { e3 = ex; }
                });
                th.Start();
                th.Join();
                Check("başka iş parçacığından Clear → GpuThreadException (" + (e1 == null ? "hata YOK" : e1.GetType().Name) + ")", e1 is GpuThreadException);
                Check("başka iş parçacığından Snapshot → GpuThreadException (" + (e2 == null ? "hata YOK" : e2.GetType().Name) + ")", e2 is GpuThreadException);
                Check("başka iş parçacığından CreateTarget → GpuThreadException (" + (e3 == null ? "hata YOK" : e3.GetType().Name) + ")", e3 is GpuThreadException);
                // Aynı iş parçacığı sorunsuz
                bool same = true;
                try { t.Clear(SKColors.Blue); using (t.Snapshot()) { } } catch (Exception) { same = false; }
                Check("bilerek-boz: iş parçacığı denetimi yaratan iş parçacığını engellemez", same);
            }
            finally { t.Dispose(); }
        }

        // ---------------------------------------------------------------- Bellek

        private static void T28_Memory()
        {
            Section("28e) Bellek: 300 karelik GPU çizimde yönetilen bellek artışı < 50 MB, yüzey sayısı kare başına artmıyor");
            if (_gpu == null) { Skip("bellek", _gpuReason); return; }
            Media m = MakeMedia("g54_mem", "testsrc2=size=640x360:rate=30:duration=10", false);
            EditorSession s = NewSession();
            Cmd(s, "setCanvas", "{\"width\":640,\"height\":360,\"background\":\"#000000\"}");
            string clip = AddClipCmd(s, AddMediaCmd(s, m), 0, 0, 10000);
            Cmd(s, "setTransform", "{\"id\":\"" + clip + "\",\"scale\":0.9}");
            Cmd(s, "addEffect", "{\"effect\":\"vignette\",\"startMs\":0,\"envelope\":{\"attackMs\":1,\"holdMs\":9990,\"decayMs\":1,\"curve\":\"linear\"}}");
            Cmd(s, "addEffect", "{\"effect\":\"rgbsplit\",\"startMs\":0,\"envelope\":{\"attackMs\":1,\"holdMs\":9990,\"decayMs\":1,\"curve\":\"linear\"}}");
            ProjectDocument doc = s.Snapshot();

            using (var c = new Compositor(Effects, _gpu))
            {
                RenderPrepareResult prep = c.Prepare(doc, 640, 360);
                Check("bellek testi hazırlığı", prep.Ok);
                var buf = new byte[640 * 360 * 4];
                for (int f = 0; f < 20; f++) c.RenderFrame(buf, f);   // ısınma: havuz ve dokular oluşur
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                long before = GC.GetTotalMemory(true);
                int created0 = RenderTarget.GpuCreatedCount, live0 = RenderTarget.GpuLiveCount;
                for (int f = 20; f < 300; f++) c.RenderFrame(buf, f);
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                long after = GC.GetTotalMemory(true);
                int created1 = RenderTarget.GpuCreatedCount, live1 = RenderTarget.GpuLiveCount;
                double deltaMb = (after - before) / (1024.0 * 1024.0);
                Check("300 kare GPU: hâlâ GPU'da (" + c.BackendInfo + ")", c.IsGpu);
                Check("300 kare GPU: yönetilen bellek artışı " + deltaMb.ToString("0.0", CultureInfo.InvariantCulture) + " MB < 50", deltaMb < 50);
                Check("300 kare GPU: yüzey sayısı kare başına artmıyor (yaratılan " + created0 + " → " + created1 + ", yaşayan " + live0 + " → " + live1 + ")", created1 == created0 && live1 == live0);
                // bilerek-boz: sayaç gerçekten sayıyor mu (yeni yüzey yaratınca artar)
                using (RenderTarget extra = _gpu.CreateTarget(8, 8))
                    Check("bilerek-boz: yüzey sayacı yeni yüzeyde artar (" + created1 + " → " + RenderTarget.GpuCreatedCount + ")", RenderTarget.GpuCreatedCount == created1 + 1);
            }
        }

        // ---------------------------------------------------------------- Dışa aktarma

        private static void T28_ExportBackend()
        {
            Section("28f) Dışa aktarma: arka uç seçeneği ve sonuçta kullanılan arka uç");
            Media m = MakeMedia("g54_exp", "testsrc2=size=640x360:rate=30:duration=2", false);
            ProjectDocument doc = MakeDoc(m, Add("vignette", 0, "\"envelope\":{\"attackMs\":1,\"holdMs\":1900,\"decayMs\":1,\"curve\":\"linear\"}"));
            string cpuOut = System.IO.Path.Combine(_dir, "g54_exp_cpu.mp4");
            ExportResult rc = RenderService.Export(doc, Effects, new ExportOptions { OutputPath = cpuOut, IncludeAudio = false }, null, CancellationToken.None);
            Check("Export (eski imza/varsayılan) CPU: BackendInfo = \"" + rc.BackendInfo + "\"", rc.Ok && IsPlainCpu(rc.BackendInfo));
            if (_gpu == null) { Skip("GPU dışa aktarma", _gpuReason); return; }
            string gpuOut = System.IO.Path.Combine(_dir, "g54_exp_gpu.mp4");
            ExportResult rg = RenderService.Export(doc, Effects, new ExportOptions { OutputPath = gpuOut, IncludeAudio = false, Backend = RenderBackend.Auto }, null, CancellationToken.None);
            Check("Export Auto: GPU'da (\"" + rg.BackendInfo + "\"), " + rg.FramesWritten + " kare", rg.Ok && rg.BackendInfo.StartsWith("GPU", StringComparison.Ordinal) && rg.FramesWritten == rc.FramesWritten);

            // Çok klipli (Compositor) dışa aktarma da GPU
            Media a = MakeMedia("g54_exp_a", "testsrc2=size=320x180:rate=30:duration=2", false);
            EditorSession s = NewSession();
            AddClipCmd(s, AddMediaCmd(s, a), 0, 0, 2000);
            EffectOn(s, "vignette");
            Cmd(s, "setCamera", "{\"zoom\":1.2}");
            string comp = System.IO.Path.Combine(_dir, "g54_exp_comp.mp4");
            ExportResult rk = RenderService.Export(s.Snapshot(), Effects, new ExportOptions { OutputPath = comp, IncludeAudio = false, Backend = RenderBackend.Auto }, null, CancellationToken.None);
            Check("Export (Compositor) Auto: GPU'da (\"" + rk.BackendInfo + "\"), " + rk.FramesWritten + " kare", rk.Ok && rk.BackendInfo.StartsWith("GPU", StringComparison.Ordinal) && rk.FramesWritten == 60);

            Environment.SetEnvironmentVariable("VFX_GPU", "fail");
            try
            {
                string failOut = System.IO.Path.Combine(_dir, "g54_exp_fail.mp4");
                ExportResult rf = RenderService.Export(doc, Effects, new ExportOptions { OutputPath = failOut, IncludeAudio = false, Backend = RenderBackend.Auto }, null, CancellationToken.None);
                Check("Export VFX_GPU=fail: başarılı, CPU(...) (\"" + rf.BackendInfo + "\"), CPU çıktısıyla aynı kare sayısı",
                    rf.Ok && rf.BackendInfo.StartsWith("CPU (", StringComparison.Ordinal) && rf.FramesWritten == rc.FramesWritten);
                Check("Export VFX_GPU=fail: mp4 bayt bayt CPU çıktısıyla aynı", File.ReadAllBytes(cpuOut).SequenceEqual(File.ReadAllBytes(failOut)));
            }
            finally { Environment.SetEnvironmentVariable("VFX_GPU", null); }
        }
    }
}
