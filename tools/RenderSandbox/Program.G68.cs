using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Audio;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace RenderSandbox
{
    // G68 klip zamanı görüntü/ses doğrulaması: donmuş parça her karede kaynağın aynı karesi; ters klibin k. karesi = düz klibin (n−1−k). karesi;
    // rampalı klip doğru kareyi okur; ters/donmuş seste doğru ses; hız ölçümleri. Test videosu: her karesi KARE NUMARASINA göre farklı renk desenli.
    internal static partial class Program
    {
        private static void T_G68_ClipTime()
        {
            Section("G68) klip zamanı: kare dondurma, ters oynatma, hız rampası");
            Media m = G68Media("g68", 320, 180, "30", 5);
            G68Freeze(m);
            G68Reverse(m, "30 fps", 500, 3900);
            G68Reverse(G68Media("g68ntsc", 320, 180, "30000/1001", 5), "29.97 fps", 0, -1);
            G68RampAndTransitions(m);
            G68Audio(m);
            G68Cancel(m);
            G68Speed();
        }

        /// <summary>Kare numarasını renklere kodlayan test videosu: komşu kareler belirgin farklı (yanlış kare hemen yakalanır). Ses: giderek yükselen ton.</summary>
        private static Media G68Media(string name, int w, int h, string rate, int seconds)
        {
            string src = Path.Combine(_dir, name + "_src.mp4");
            string video = "nullsrc=s=" + w + "x" + h + ":r=" + rate + ":d=" + seconds
                + ",geq=lum='if(lt(X,W/2),mod(N*37,220)+16,X*200/W+16)':cb='if(lt(Y,H/2),mod(N*23,200)+28,128)':cr='mod(N*11,200)+28'";
            Ffmpeg("-f lavfi -i \"" + video + "\" -f lavfi -i \"aevalsrc=0.9*sin(2*PI*440*t)*t/" + seconds + ":d=" + seconds + ":s=48000\""
                + " -c:v libx264 -crf 12 -pix_fmt yuv420p -c:a aac -b:a 192k -shortest \"" + src + "\"");
            return Import(src);
        }

        private static EditorSession G68Session(Media m, long inMs = 0, long outMs = -1)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(m.Fps), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"width\":" + m.Width + ",\"height\":" + m.Height + "}");
            G68Run(s, "addMedia", new JObject { ["path"] = m.Path, ["durationMs"] = m.DurationMs, ["width"] = m.Width, ["height"] = m.Height, ["hasAudio"] = m.HasAudio });
            G68Run(s, "addClip", new JObject { ["media"] = "md_1", ["startMs"] = 0, ["inMs"] = inMs, ["outMs"] = outMs < 0 ? m.DurationMs : outMs });
            return s;
        }

        private static CommandResult G68Run(EditorSession s, string command, JObject args)
        {
            CommandResult r = s.Execute(command, args);
            if (!r.Ok) throw new InvalidOperationException(command + " -> " + string.Join("; ", r.Errors));
            return r;
        }

        private static List<byte[]> G68Frames(ProjectDocument doc, int w, int h, long first, long count, out List<EngineError> errors, out int restarts)
        {
            var list = new List<byte[]>();
            using (var c = new Compositor(Effects))
            {
                RenderPrepareResult prep = c.Prepare(doc, w, h);
                if (!prep.Ok) throw new InvalidOperationException("Prepare: " + string.Join("; ", prep.Errors));
                for (long f = first; f < first + count; f++)
                {
                    var buf = new byte[w * h * 4];
                    c.RenderFrame(buf, f);
                    list.Add(buf);
                }
                errors = c.ReadErrors.ToList();
                restarts = c.ReaderRestarts;
            }
            return list;
        }

        private static List<byte[]> G68Frames(ProjectDocument doc, int w, int h, long first, long count)
        {
            List<EngineError> errors;
            int restarts;
            List<byte[]> r = G68Frames(doc, w, h, first, count, out errors, out restarts);
            if (errors.Count > 0) throw new InvalidOperationException("okuma: " + errors[0]);
            return r;
        }

        // ---------------------------------------------------------------- Kare dondurma

        private static void G68Freeze(Media m)
        {
            EditorSession plain = G68Session(m);
            List<byte[]> straight = G68Frames(plain.Snapshot(), m.Width, m.Height, 0, 90);

            EditorSession s = G68Session(m);
            CommandResult r = G68Run(s, "freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = 2000, ["durationMs"] = 1000 });
            ClipItem frozen = s.Document.FindClip(r.CreatedIds[0]);
            List<EngineError> errors;
            int restarts;
            List<byte[]> held = G68Frames(s.Snapshot(), m.Width, m.Height, 60, 30, out errors, out restarts);   // 2000–3000 ms
            byte[] source = straight[60];                                                                       // kaynağın freezeAtMs (2000) karesi
            Check("donmuş parçanın 30 karesinin HER BİRİ kaynağın " + frozen.FreezeAtMs + " ms karesiyle BAYT BAYT aynı",
                frozen.FreezeAtMs == 2000 && errors.Count == 0 && held.All(f => Same(f, source)), "farklı kare sayısı " + held.Count(f => !Same(f, source)));
            Check("donmuş kare bir kez çözülür: 30 karede okuyucu " + restarts + " kez açıldı", restarts == 1);
            Check("bilerek-boz: komşu kaynak karesi (61.) donmuş kareyle aynı DEĞİL", !Same(straight[61], source), "MAD " + Inv(Mad(straight[61], source)));

            // Sağ parça donmuş parçadan sonra kaldığı kareden sürer
            List<byte[]> after = G68Frames(s.Snapshot(), m.Width, m.Height, 90, 10);
            Check("donmuş parçadan sonra video kaldığı yerden sürer (3000+k = kaynak 2000+k)", Enumerable.Range(0, 10).All(k => Same(after[k], straight[60 + k])));
            List<byte[]> before = G68Frames(s.Snapshot(), m.Width, m.Height, 50, 10);
            Check("donmuş parçadan önceki kareler değişmedi", Enumerable.Range(0, 10).All(k => Same(before[k], straight[50 + k])));

            // Karışık sırada okuma (donmuş ↔ düz) da doğru
            using (var c = new Compositor(Effects))
            {
                c.Prepare(s.Snapshot(), m.Width, m.Height);
                bool ok = true;
                var buf = new byte[m.Width * m.Height * 4];
                foreach (long f in new long[] { 75, 10, 61, 95, 89, 60 })
                {
                    c.RenderFrame(buf, f);
                    byte[] want = f < 60 ? straight[(int)f] : f < 90 ? source : straight[(int)f - 30];
                    ok &= Same(buf, want);
                }
                Check("atlamalı okumada da her kare doğru", ok && c.ReadErrors.Count == 0);
            }

            // Kaynağın son karesinde dondurma (süre yuvarlaması)
            EditorSession tail = G68Session(m);
            long end = Timeline.ClipEndMs(tail.Document.FindClip("cl_1"));
            CommandResult tf = G68Run(tail, "freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = end - 10, ["durationMs"] = 200 });
            List<EngineError> tailErrors;
            List<byte[]> tailFrames = G68Frames(tail.Snapshot(), m.Width, m.Height, TimeMap.FrameAtMs(m.Fps, end) + 1, 3, out tailErrors, out restarts);
            Check("son karede dondurma da görüntü verir (siyah değil)", tailErrors.Count == 0 && MeanLuma(tailFrames[0]) > 10 && Same(tailFrames[0], tailFrames[2]), "luma " + Inv(MeanLuma(tailFrames[0])));

            // PNG yolu ve tam dışa aktarma aynı kareyi verir
            var tap = new Dictionary<long, byte[]>();
            string mp4 = Path.Combine(_dir, "g68_freeze.mp4");
            ExportResult ex = RenderService.Export(s.Snapshot(), Effects, new ExportOptions { OutputPath = mp4, FrameTap = (i, b) => { if (i >= 60 && i < 90) tap[i] = (byte[])b.Clone(); } }, null, CancellationToken.None);
            Check("dışa aktarma: donmuş kareler önizlemeyle aynı, çıktı oluştu", ex.Ok && tap.Count == 30 && tap.Values.All(f => Same(f, source)) && File.Exists(mp4), ex.Ok ? "" : ex.Errors[0].ToString());
        }

        // ---------------------------------------------------------------- Ters oynatma

        private static void G68Reverse(Media m, string label, long inMs, long outMs)
        {
            if (outMs < 0) outMs = m.DurationMs;
            EditorSession plain = G68Session(m, inMs, outMs);
            ClipItem pc = plain.Document.FindClip("cl_1");
            long n = TimeMap.FrameAtMs(m.Fps, outMs) - TimeMap.FrameAtMs(m.Fps, inMs);
            List<byte[]> straight = G68Frames(plain.Snapshot(), m.Width, m.Height, 0, n);

            EditorSession s = G68Session(m, inMs, outMs);
            G68Run(s, "setClip", new JObject { ["id"] = "cl_1", ["reverse"] = true });
            ReverseSource rs = ReverseSources.Describe(s.Document, s.Document.FindClip("cl_1"));
            Check(label + ": ters kopya isteği " + rs.FrameCount + " kare (beklenen " + n + "), kopya kaynağın yanında, henüz yok",
                rs.FrameCount == n && !rs.IsReady && string.Equals(Path.GetDirectoryName(rs.Path), Path.GetDirectoryName(m.Path), StringComparison.OrdinalIgnoreCase));

            // Kopya yokken (önizleme) kareler yine DOĞRU: asıl kaynaktan okunur
            List<byte[]> fallback = G68Frames(s.Snapshot(), m.Width, m.Height, 0, 4);
            Check(label + ": kopya hazır değilken de ters kare doğru (asıl kaynaktan, bayt bayt)", Enumerable.Range(0, 4).All(k => Same(fallback[k], straight[(int)n - 1 - k])),
                "MAD " + string.Join(" ", Enumerable.Range(0, 4).Select(k => Inv(Mad(fallback[k], straight[(int)n - 1 - k])))));

            var progress = new ListProgress();
            var errors = new List<EngineError>();
            var sw = Stopwatch.StartNew();
            bool ok = ReverseSources.EnsureAll(s.Document, progress, CancellationToken.None, errors);
            Console.WriteLine("   BİLGİ: " + label + " ters kopya " + n + " kare " + sw.ElapsedMilliseconds + " ms, " + new FileInfo(rs.Path).Length / 1024 + " KB (parça " + ReverseProxy.ChunkFrames(m.Fps) + " kare)");
            VideoInfo info = VideoInfo.Probe(rs.Path);
            Check(label + ": kopya hazır; kare sayısı " + info.FrameCount + " = " + n + ", ses var, ilerleme artarak 1'e vardı",
                ok && rs.IsReady && info.FrameCount == n && info.HasAudio && progress.Values.Count > 1 && progress.Values.Last() == 1.0 && progress.Values.Zip(progress.Values.Skip(1), (a, b) => b >= a).All(x => x),
                errors.Count > 0 ? errors[0].ToString() : "");
            Check(label + ": yarım dosya / parça klasörü kalmadı", G68Leftovers(m).Length == 0, string.Join(", ", G68Leftovers(m)));

            List<byte[]> reversed = G68Frames(s.Snapshot(), m.Width, m.Height, 0, n);
            double worst = 0, sum = 0;
            for (int k = 0; k < n; k++) { double d = Mad(reversed[k], straight[(int)n - 1 - k]); sum += d; worst = Math.Max(worst, d); }
            Check(label + ": ters klibin k. karesi = düz klibin (n−1−k). karesi, " + n + " karenin HEPSİNDE ortalama fark ≤ 1,5 (en kötü " + Inv(worst) + ", ortalama " + Inv(sum / n) + ")", worst <= 1.5, "en kötü " + Inv(worst));
            double wrong = Enumerable.Range(0, (int)n).Count(k => Mad(reversed[k], straight[k]) > 1.5);
            // Kaynağın son karesi süre yuvarlamasıyla yinelenmiş olabilir (aynı iki kare): "çoğu" yeterli
            int shifted = Enumerable.Range(0, (int)n - 1).Count(k => Mad(reversed[k], straight[(int)n - 2 - k]) > 1.5);
            Check("bilerek-boz: " + label + " düz sırayla ya da 1 kare kaydırılmış karşılaştırma kontrolden düşer", wrong > n * 0.9 && shifted > n * 0.9, "düz sırada farklı " + wrong + ", kaydırılmışta farklı " + shifted);
            List<byte[]> again = G68Frames(s.Snapshot(), m.Width, m.Height, 0, 8);
            Check(label + ": belirlenimli (iki render bayt bayt aynı)", Enumerable.Range(0, 8).All(k => Same(again[k], reversed[k])));

            // İkinci kez istemek yeniden üretmez
            DateTime stamp = File.GetLastWriteTimeUtc(rs.Path);
            ReverseSources.EnsureAll(s.Document, null, CancellationToken.None, errors);
            Check(label + ": ikinci hazırlık önbellekten (dosya değişmedi, eksik yok)", File.GetLastWriteTimeUtc(rs.Path) == stamp && ReverseSources.Missing(s.Document).Count == 0);

            // Bölünen ters klip: iki yarım için ayrı kopya, görüntü akışı aynı
            CommandResult sp = G68Run(s, "splitAt", new JObject { ["id"] = "cl_1", ["atMs"] = 1000 });
            List<byte[]> split = G68Frames(s.Snapshot(), m.Width, m.Height, 0, n);   // kopyalar yok: asıl kaynaktan
            double splitWorst = Enumerable.Range(0, (int)n).Max(k => Mad(split[k], straight[(int)n - 1 - k]));
            Check(label + ": ters klip bölününce kare akışı aynı (en kötü fark " + Inv(splitWorst) + " ≤ 1,5)", splitWorst <= 1.5 && ReverseSources.Missing(s.Document).Count == 2);
        }

        private static string[] G68Leftovers(Media m)
        {
            string dir = Path.GetDirectoryName(m.Path);
            return Directory.GetFileSystemEntries(dir).Where(p => p.IndexOf(".parts_", StringComparison.OrdinalIgnoreCase) >= 0 || p.IndexOf(".part.", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        }

        // ---------------------------------------------------------------- Rampa + geçiş

        private static void G68RampAndTransitions(Media m)
        {
            EditorSession plain = G68Session(m);
            long total = TimeMap.FrameAtMs(m.Fps, m.DurationMs);
            List<byte[]> straight = G68Frames(plain.Snapshot(), m.Width, m.Height, 0, total);
            EditorSession s = G68Session(m, 0, 4000);
            G68Run(s, "applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = "slowFast" });
            ClipItem c = s.Document.FindClip("cl_1");
            long len = Timeline.ClipLengthMs(c), frames = TimeMap.FrameAtMs(m.Fps, len);
            List<byte[]> ramped = G68Frames(s.Snapshot(), m.Width, m.Height, 0, frames);
            int bad = 0;
            for (long f = 0; f < frames; f++)
            {
                long k = TimeMap.FrameAtMs(m.Fps, (long)Math.Round(Timeline.SourceMs(c, (long)Math.Floor(TimeMap.MsOfFrame(m.Fps, f) + 1e-6))));
                if (!Same(ramped[(int)f], straight[(int)Math.Min(total - 1, k)])) bad++;
            }
            // ortada (0,25×) bir kaynak karesi ~4 kare ekranda kalır
            int mid = (int)frames / 2;
            int distinct = Enumerable.Range(mid - 6, 12).Select(i => ramped[i]).Aggregate(new List<byte[]>(), (acc, f) => { if (!acc.Any(a => Same(a, f))) acc.Add(f); return acc; }).Count;
            Check("rampalı klip (" + len + " ms): her kare hız integralinin gösterdiği kaynak karesi; ortada 12 karede yalnız " + distinct + " farklı kare (0,25×)",
                bad == 0 && distinct >= 3 && distinct <= 5, "yanlış kare " + bad);

            // Geçiş: donmuş parça ↔ sağ parça arasında ve ters klipte çizim hatasız
            EditorSession t = G68Session(m, 0, 4000);
            CommandResult f2 = G68Run(t, "freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = 2000, ["durationMs"] = 1000 });
            G68Run(t, "setClip", new JObject { ["id"] = f2.CreatedIds[1], ["reverse"] = true });
            G68Run(t, "addTransition", new JObject { ["transition"] = "fade", ["fromClip"] = f2.CreatedIds[0], ["toClip"] = f2.CreatedIds[1], ["durationMs"] = 600 });
            var errs = new List<EngineError>();
            Check("geçişli donmuş + ters: kopya hazırlandı", ReverseSources.EnsureAll(t.Document, null, CancellationToken.None, errs));
            List<EngineError> read;
            int restarts;
            List<byte[]> across = G68Frames(t.Snapshot(), m.Width, m.Height, 80, 20, out read, out restarts);   // geçiş 2700–3300 ms
            Check("geçiş penceresi hatasız ve önce donmuş kare, sonra ters klibin karesi", read.Count == 0 && Same(across[0], straight[60]) && !Same(across[19], straight[60]) && MeanLuma(across[10]) > 10,
                read.Count > 0 ? read[0].ToString() : "");
            // PNG yolu (kopyayı kendisi hazırlar)
            EditorSession p = G68Session(m, 1000, 3000);
            G68Run(p, "setClip", new JObject { ["id"] = "cl_1", ["reverse"] = true });
            string png = Path.Combine(_dir, "g68_reverse_frame.png");
            RenderFrameResult rf = RenderService.RenderFrameToPng(p.Snapshot(), Effects, 0, png);
            Check("RenderFrameToPng ters projede kopyayı hazırlar ve kare yazar", rf.Ok && File.Exists(png) && ReverseSources.Missing(p.Document).Count == 0, rf.Ok ? "" : rf.Errors[0].ToString());
            EditorSession e = G68Session(m, 0, 2000);
            G68Run(e, "setClip", new JObject { ["id"] = "cl_1", ["reverse"] = true });
            var tap = new List<byte[]>();
            ExportResult ex = RenderService.Export(e.Snapshot(), Effects, new ExportOptions { OutputPath = Path.Combine(_dir, "g68_reverse.mp4"), FrameTap = (i, b) => tap.Add((byte[])b.Clone()) }, null, CancellationToken.None);
            Check("dışa aktarma ters projede: kopya hazırlanır, " + tap.Count + " kare, sıra ters", ex.Ok && tap.Count == 60 && Mad(tap[0], straight[59]) <= 1.5 && Mad(tap[59], straight[0]) <= 1.5,
                ex.Ok ? "MAD " + Inv(tap.Count > 0 ? Mad(tap[0], straight[59]) : -1) : ex.Errors[0].ToString());
        }

        // ---------------------------------------------------------------- Ses

        private static double G68Rms(float[] pcm, long fromMs, long toMs)
        {
            double sum = 0;
            long a = fromMs * 48, b = Math.Min(pcm.Length / 2, toMs * 48);
            for (long i = a; i < b; i++) sum += pcm[i * 2] * (double)pcm[i * 2];
            return Math.Sqrt(sum / Math.Max(1, b - a));
        }

        private static float[] G68Mix(ProjectDocument doc, long ms, out List<EngineError> warnings)
        {
            var all = new float[ms * 48 * 2];
            using (var mixer = new AudioMixer(new FfmpegAudioSource()))
            {
                var block = new float[4800 * 2];
                for (long done = 0; done < ms * 48; done += 4800)
                {
                    int n = (int)Math.Min(4800, ms * 48 - done);
                    mixer.RenderSamples(doc, done, n, block);
                    Array.Copy(block, 0, all, done * 2, n * 2);
                }
                warnings = mixer.GetWarnings();
            }
            return all;
        }

        private static void G68Audio(Media m)
        {
            // Kaynak sesi giderek yükselir: düz klipte son yarım saniye ilkinden güçlü, ters klipte tam tersi
            List<EngineError> warnings;
            EditorSession s = G68Session(m, 500, 4500);
            float[] straight = G68Mix(s.Snapshot(), 4000, out warnings);
            G68Run(s, "setClip", new JObject { ["id"] = "cl_1", ["reverse"] = true });
            float[] early = G68Mix(s.Snapshot(), 500, out warnings);
            bool silentBefore = G68Rms(early, 0, 500) < 1e-4 && warnings.Any(w => w.Message.Contains("ters çalışma kopyası"));
            var errors = new List<EngineError>();
            ReverseSources.EnsureAll(s.Document, null, CancellationToken.None, errors);
            Check("ters klibin sesi kopya hazır değilken sessiz + uyarı", silentBefore || ReverseSources.Missing(G68Session(m, 500, 4500).Document).Count > 0 && silentBefore,
                "rms " + Inv(G68Rms(early, 0, 500)));
            float[] reversed = G68Mix(s.Snapshot(), 4000, out warnings);
            double s0 = G68Rms(straight, 0, 500), s1 = G68Rms(straight, 3500, 4000), r0 = G68Rms(reversed, 0, 500), r1 = G68Rms(reversed, 3500, 4000);
            Check("ters ses: başta güçlü sonda zayıf (düz " + Inv(s0) + "→" + Inv(s1) + ", ters " + Inv(r0) + "→" + Inv(r1) + ") ve genlikler aynalı (±%15)",
                s1 > s0 * 2 && r0 > r1 * 2 && Math.Abs(r0 - s1) < s1 * 0.15 && Math.Abs(r1 - s0) < Math.Max(0.02, s0 * 0.25), warnings.Count > 0 ? warnings[0].Message : "");
            // Örnek düzeyinde hizalama: ters ses, düz sesin zamanda aynası (sinüs → mutlak değer zarfı 10 ms pencerelerle)
            double diff = 0;
            for (int w = 5; w < 395; w++) diff += Math.Abs(G68Rms(reversed, w * 10, w * 10 + 10) - G68Rms(straight, (399 - w) * 10, (399 - w) * 10 + 10));
            Check("ters ses zarfı 10 ms'lik pencerelerde düz sesin aynası (ortalama sapma " + Inv(diff / 390) + " ≤ 0,02)", diff / 390 <= 0.02);

            // Donmuş parça sessizdir
            EditorSession f = G68Session(m, 0, 4000);
            G68Run(f, "freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = 2000, ["durationMs"] = 1000 });
            float[] mix = G68Mix(f.Snapshot(), 4000, out warnings);
            Check("donmuş parça boyunca ses tam sessiz, öncesi ve sonrası sesli", G68Rms(mix, 2010, 2990) == 0 && G68Rms(mix, 1500, 1990) > 0.05 && G68Rms(mix, 3010, 3500) > 0.05,
                Inv(G68Rms(mix, 2010, 2990)) + " / " + Inv(G68Rms(mix, 1500, 1990)));
        }

        // ---------------------------------------------------------------- İptal

        private static void G68Cancel(Media m)
        {
            EditorSession s = G68Session(m, 100, 4700);
            G68Run(s, "setClip", new JObject { ["id"] = "cl_1", ["reverse"] = true });
            ReverseSource rs = ReverseSources.Describe(s.Document, s.Document.FindClip("cl_1"));
            var cts = new CancellationTokenSource();
            var progress = new ListProgress { OnReport = v => { if (v > 0.1) cts.Cancel(); } };
            bool cancelled = false;
            try { ReverseSources.EnsureAll(s.Document, progress, cts.Token, new List<EngineError>()); }
            catch (OperationCanceledException) { cancelled = true; }
            Check("iptal: OperationCanceledException; kopya yok, yarım dosya / parça klasörü yok", cancelled && !rs.IsReady && G68Leftovers(m).Length == 0, string.Join(", ", G68Leftovers(m)));
            var errors = new List<EngineError>();
            Check("iptalden sonra yeniden hazırlanabiliyor", ReverseSources.EnsureAll(s.Document, null, CancellationToken.None, errors) && rs.IsReady);

            // Bozuk kaynak: anlaşılır hata, yarım dosya yok
            string broken = Path.Combine(_dir, "g68_bozuk.mp4");
            File.WriteAllBytes(broken, new byte[4000]);
            EditorSession b = G68Session(m);
            ProjectDocument doc = b.Snapshot();
            doc.MediaPool[0].Path = broken;
            doc.FindClip("cl_1").Reverse = true;
            var brokenErrors = new List<EngineError>();
            bool ok = ReverseSources.EnsureAll(doc, null, CancellationToken.None, brokenErrors);
            Check("bilerek-boz: bozuk kaynakta hazırlık hata döner (ipucu: reverse false)", !ok && brokenErrors.Count == 1 && brokenErrors[0].Hint.Contains("reverse"),
                brokenErrors.Count > 0 ? brokenErrors[0].ToString() : "hata yok");
        }

        // ---------------------------------------------------------------- Hız

        private static void G68Speed()
        {
            Media big = G68Media("g68big", 1920, 1080, "30", 3);
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            const int count = 45;
            Func<ProjectDocument, double> measure = doc =>
            {
                using (var c = new Compositor(Effects))
                {
                    c.Prepare(doc, big.Width, big.Height);
                    var buf = new byte[big.Width * big.Height * 4];
                    c.RenderFrame(buf, 1);   // ilk kare: ffmpeg açılışı ölçüme girmesin
                    var sw = Stopwatch.StartNew();
                    for (int f = 2; f < 2 + count; f++) c.RenderFrame(buf, f);
                    return sw.Elapsed.TotalMilliseconds / count;
                }
            };
            EditorSession plain = G68Session(big);
            EditorSession reversed = G68Session(big);
            G68Run(reversed, "setClip", new JObject { ["id"] = "cl_1", ["reverse"] = true });
            var sw2 = Stopwatch.StartNew();
            ReverseSources.EnsureAll(reversed.Document, null, CancellationToken.None, new List<EngineError>());
            Console.WriteLine("   BİLGİ: 1080p 90 karelik ters kopya " + sw2.ElapsedMilliseconds + " ms");
            EditorSession frozen = G68Session(big);
            G68Run(frozen, "addClip", new JObject { ["media"] = "md_1", ["startMs"] = 10000, ["durationMs"] = 3000, ["freezeAtMs"] = 1000 });
            G68Run(frozen, "removeItem", new JObject { ["id"] = "cl_1" });
            G68Run(frozen, "moveClip", new JObject { ["id"] = "cl_2", ["startMs"] = 0 });
            double a = measure(plain.Snapshot()), b = measure(reversed.Snapshot()), z = measure(frozen.Snapshot());
            string line = "1080p: düz " + Inv(a) + " ms, ters " + Inv(b) + " ms, donmuş " + Inv(z) + " ms/kare";
            Console.WriteLine("   BİLGİ: " + line + (strict ? "" : " (paralel yükte; kapı değil)"));
            Check("hız: donmuş parça ≤ 20 ms/kare" + (strict ? "" : " (BİLGİ)"), !strict || z <= 20, line);
            Check("hız: ters klip düz klip kadar (±%20, en çok +3 ms)" + (strict ? "" : " (BİLGİ)"), !strict || b <= a * 1.2 + 3, line);
        }
    }
}
