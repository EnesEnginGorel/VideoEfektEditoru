using System;
using System.IO;
using System.Linq;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace RenderSandbox
{
    // G52 shaders.com taşıması (render): proje düzeyinde (Compositor) 3 efekt + 2 geçiş için altın kare golden\g52_*.png, iki render bayt aynı,
    // yeni geçişlerde CPU ↔ GPU paritesi (efektlerin paritesi zaten 28a'da: bütün yerleşik efektler). Her grupta "bilerek-boz:".
    internal static partial class Program
    {
        private static readonly string[] G52GoldenEffects = { "sc_kutupsal", "sc_suluboya", "sc_ascii" };
        private static readonly string[] G52GoldenTransitions = { "sc_sayfa", "sc_gurultu" };
        private static readonly string[] G52AllTransitions =
        {
            "sc_kapi", "sc_jaluzi", "sc_dilim", "sc_saat", "sc_halka", "sc_elmas", "sc_dama", "sc_blok", "sc_cubuk", "sc_gurultu", "sc_sayfa"
        };

        /// <summary>Desenli foto klibi (G53 test karesi) + efekt izinde tek efekt; 1000 ms'deki kare. code null ise efektsiz.</summary>
        private static byte[] G52EffectFrame(string code, string photo)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"width\":" + G53W + ",\"height\":" + G53H + ",\"background\":\"#000000\"}");
            string media = Cmd(s, "addMedia", new JObject { ["path"] = photo, ["kind"] = "image", ["width"] = G53W, ["height"] = G53H }.ToString());
            Cmd(s, "addClip", "{\"media\":\"" + media + "\",\"startMs\":0,\"durationMs\":3000}");
            if (code != null) Cmd(s, "addEffect", "{\"effect\":\"" + code + "\",\"startMs\":0,\"seed\":1234,\"durationMs\":3000}");
            return G53Frame(s.Document, 1000);
        }

        /// <summary>İki desenli klip, aralarında 1000 ms ortalı geçiş; kesme anının (3000 ms) karesi. code null ise geçişsiz.</summary>
        private static byte[] G52TransitionFrame(string code, string photoA, string photoB)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"width\":" + G53W + ",\"height\":" + G53H + ",\"background\":\"#000000\"}");
            string a = Cmd(s, "addMedia", new JObject { ["path"] = photoA, ["kind"] = "image", ["width"] = G53W, ["height"] = G53H }.ToString());
            string b = Cmd(s, "addMedia", new JObject { ["path"] = photoB, ["kind"] = "image", ["width"] = G53W, ["height"] = G53H }.ToString());
            string clipA = Cmd(s, "addClip", "{\"media\":\"" + a + "\",\"startMs\":0,\"durationMs\":3000}");
            string clipB = Cmd(s, "addClip", "{\"media\":\"" + b + "\",\"startMs\":3000,\"durationMs\":3000}");
            if (code != null) Cmd(s, "addTransition", "{\"fromClip\":\"" + clipA + "\",\"toClip\":\"" + clipB + "\",\"transition\":\"" + code + "\",\"durationMs\":1000}");
            return G53Frame(s.Document, 3000);
        }

        private static void T_G52_Port()
        {
            Section("G52) shaders.com taşıması: 3 efekt + 2 geçiş altın kare, belirlenimlilik, geçişlerde CPU ↔ GPU paritesi");
            string dir = Path.Combine(_dir, "G52");
            Directory.CreateDirectory(dir);
            byte[] fa = G53Frame(G53W, G53H, true), fb = G53Frame(G53W, G53H, false);
            string photoA = Path.Combine(dir, "a.png"), photoB = Path.Combine(dir, "b.png");
            G44SavePng(photoA, fa, G53W, G53H);
            G44SavePng(photoB, fb, G53W, G53H);

            byte[] plain = G52EffectFrame(null, photoA);
            foreach (string code in G52GoldenEffects)
            {
                byte[] x = G52EffectFrame(code, photoA), y = G52EffectFrame(code, photoA);
                Check("g52 " + code + ": iki render bayt bayt aynı", x.SequenceEqual(y));
                Check("g52 " + code + ": efektsiz kareden farklı (efekt projede çizildi)", !x.SequenceEqual(plain));
                G44Golden("g52_" + code, x, G53W, G53H);
            }
            byte[] noTr = G52TransitionFrame(null, photoA, photoB);
            foreach (string code in G52GoldenTransitions)
            {
                byte[] x = G52TransitionFrame(code, photoA, photoB), y = G52TransitionFrame(code, photoA, photoB);
                Check("g52 " + code + ": iki render bayt bayt aynı", x.SequenceEqual(y));
                Check("g52 " + code + ": geçişsiz kareden farklı (geçiş projede çizildi)", !x.SequenceEqual(noTr));
                G44Golden("g52_" + code, x, G53W, G53H);
            }
            {
                byte[] good = G52EffectFrame("sc_kutupsal", photoA);
                byte[] bad = (byte[])good.Clone();
                bad[(G53H / 2 * G53W + G53W / 2) * 4 + 1] ^= 0x10;
                Check("bilerek-boz: g52 tek piksel bozulursa kare, bozulmamış kareden farklı sayılır", !bad.SequenceEqual(good));
            }

            string reason;
            GpuDevice dev = GpuDevice.TryCreate(RenderBackend.Gpu, out reason);
            if (dev == null) { Skip("g52 geçiş CPU↔GPU paritesi", "GPU yok: " + reason); return; }
            try
            {
                byte[] first = null;
                foreach (string code in G52AllTransitions)
                {
                    bool onGpu;
                    byte[] cpu = G53Render(code, fa, fb, G53W, G53H, 0.5, null, out onGpu);
                    byte[] gpu;
                    try { gpu = G53Render(code, fa, fb, G53W, G53H, 0.5, dev, out onGpu); }
                    catch (GpuException ex) { Check("g52 " + code + ": GPU'da çizildi", false, ex.Message); continue; }
                    DiffStats d = Diff(cpu, gpu);
                    Check("g52 " + code + ": CPU ↔ GPU ortalama fark " + Inv(d.Mean) + " ≤ 2/255 (en büyük " + d.Max + "; GPU'da: " + (onGpu ? "evet" : "hayır") + ")", onGpu && d.Mean <= 2.0);
                    if (first == null) first = cpu;
                }
                if (first != null)
                {
                    byte[] shifted = (byte[])first.Clone();
                    for (int i = 0; i < shifted.Length; i += 4) shifted[i + 1] = (byte)(shifted[i + 1] < 128 ? shifted[i + 1] + 12 : shifted[i + 1] - 12);
                    Check("bilerek-boz: g52 yeşil kanal 12 kaydırılınca parite kapısı (ortalama ≤ 2) DÜŞER", Diff(first, shifted).Mean > 2.0);
                }
            }
            finally { dev.Dispose(); }
        }
    }
}
