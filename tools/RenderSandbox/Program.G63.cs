using System;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace RenderSandbox
{
    // G63 renk anahtarı (colorkey) — iki katmanlı proje: alt = çizgili desenli foto, üst = yeşil perdeli foto + colorkey.
    // Altın kareler: g63_key_composite.png (zeminde alt katman görünür, nesne üstte), g63_key_mask.png (Maske görünümü). Belirlenimli, GPU paritesi (varsa).
    internal static partial class Program
    {
        private const int KW = 320, KH = 180;

        private static string G63Png(string name, Action<SKCanvas> draw)
        {
            string path = Path.Combine(Path.GetTempPath(), "RenderSandbox", name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var bmp = new SKBitmap(new SKImageInfo(KW, KH, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                using (var c = new SKCanvas(bmp)) draw(c);
                using (var img = SKImage.FromBitmap(bmp))
                using (var data = img.Encode(SKEncodedImageFormat.Png, 100))
                using (var fs = File.Create(path)) data.SaveTo(fs);
            }
            return path;
        }

        /// <summary>Alt katman: yatay renk şeritleri (zeminin "altındaki görüntü" gözle ayırt edilsin).</summary>
        private static string G63Bottom()
        {
            return G63Png("g63_alt.png", c =>
            {
                SKColor[] stripes = { new SKColor(230, 160, 30), new SKColor(40, 120, 200), new SKColor(200, 60, 160), new SKColor(60, 180, 90) };
                int h = KH / stripes.Length;
                for (int i = 0; i < stripes.Length; i++)
                    using (var p = new SKPaint { Color = stripes[i] }) c.DrawRect(new SKRect(0, i * h, KW, (i + 1) * h), p);
            });
        }

        /// <summary>Üst katman: yeşil perde #00B140 + ortada kırmızı daire (kenarı yumuşatılmış çizim: gerçek kenar gibi).</summary>
        private static string G63Top()
        {
            return G63Png("g63_ust.png", c =>
            {
                c.Clear(new SKColor(0x00, 0xB1, 0x40));
                using (var p = new SKPaint { Color = new SKColor(220, 20, 20), IsAntialias = true }) c.DrawCircle(KW / 2f, KH / 2f, 50f, p);
            });
        }

        private static EditorSession G63Session(string keyParams, string blend = null, double mix = 1.0)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"width\":" + KW + ",\"height\":" + KH + ",\"background\":\"#000000\"}");
            string[] files = { G63Bottom(), G63Top() };
            for (int i = 0; i < 2; i++)
            {
                Cmd(s, "addMedia", "{\"path\":\"" + files[i].Replace("\\", "\\\\") + "\",\"width\":" + KW + ",\"height\":" + KH + "}");
                Cmd(s, "addClip", "{\"media\":\"md_" + (i + 1) + "\",\"startMs\":0,\"durationMs\":1000}");
            }
            string top = s.Document.Tracks.SelectMany(t => t.Clips).Last().Id;
            if (keyParams != null)
                Cmd(s, "addEffect", "{\"effect\":\"colorkey\",\"clip\":\"" + top + "\",\"startMs\":0,\"durationMs\":1000" + (mix < 1.0 ? ",\"mix\":" + mix.ToString(System.Globalization.CultureInfo.InvariantCulture) : "")
                    + (keyParams.Length > 0 ? ",\"params\":{" + keyParams + "}" : "") + "}");
            return s;
        }

        private static byte[] G63Render(EditorSession s, bool gpu = false, GpuDevice dev = null)
        {
            using (Compositor c = gpu ? new Compositor(Effects, dev) : new Compositor(Effects))
            {
                RenderPrepareResult r = c.Prepare(s.Snapshot(), KW, KH);
                if (r.Errors.Count > 0) throw new InvalidOperationException("Prepare: " + string.Join("; ", r.Errors));
                var buf = new byte[KW * KH * 4];
                c.RenderFrame(buf, 0);
                if (gpu && !c.IsGpu) throw new InvalidOperationException("GPU yok: " + c.BackendInfo);
                return buf;
            }
        }

        private static int[] G63Px(byte[] f, int x, int y) { int i = (y * KW + x) * 4; return new[] { (int)f[i + 2], (int)f[i + 1], (int)f[i] }; }

        private static bool G63Near(int[] a, int[] b, int tol) { return Math.Abs(a[0] - b[0]) <= tol && Math.Abs(a[1] - b[1]) <= tol && Math.Abs(a[2] - b[2]) <= tol; }

        private static void T_G63_Key()
        {
            Section("G63) renk anahtarı: iki katmanlı proje, altın kareler, belirlenimlilik, Mix < 1, GPU paritesi");
            byte[] bottomOnly;
            {
                var sb = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
                Cmd(sb, "setCanvas", "{\"width\":" + KW + ",\"height\":" + KH + ",\"background\":\"#000000\"}");
                Cmd(sb, "addMedia", "{\"path\":\"" + G63Bottom().Replace("\\", "\\\\") + "\",\"width\":" + KW + ",\"height\":" + KH + "}");
                Cmd(sb, "addClip", "{\"media\":\"md_1\",\"startMs\":0,\"durationMs\":1000}");
                bottomOnly = G63Render(sb);
            }
            EditorSession keyed = G63Session("");
            byte[] frame = G63Render(keyed);
            Check("zeminde ALT katman görünür: (10,10) = alt katmanın şeridi (±2/255)", G63Near(G63Px(frame, 10, 10), G63Px(bottomOnly, 10, 10), 2), string.Join(",", G63Px(frame, 10, 10)) + " vs " + string.Join(",", G63Px(bottomOnly, 10, 10)));
            Check("zeminde alt katmanın DİĞER şeritleri de görünür: (300,170), (10,100), (300,60)",
                G63Near(G63Px(frame, 300, 170), G63Px(bottomOnly, 300, 170), 2) && G63Near(G63Px(frame, 10, 100), G63Px(bottomOnly, 10, 100), 2) && G63Near(G63Px(frame, 300, 60), G63Px(bottomOnly, 300, 60), 2));
            Check("nesne üstte: daire merkezi kırmızı (220,20,20; ±2)", G63Near(G63Px(frame, KW / 2, KH / 2), new[] { 220, 20, 20 }, 2), string.Join(",", G63Px(frame, KW / 2, KH / 2)));
            // kenarda yeşil hale yok: dairenin 3 piksel DIŞINDA (kenar yumuşatma kuşağının ötesi) zemin tamamen saydam olmalı → alt katman bozulmadan görünür.
            // (Yumuşatılmış çizimin kendi kenar pikselleri kırmızı-yeşil karışımıdır; renk anahtarı onları silemez, yalnız zemin tarafını temizler.)
            int halo = 0;
            for (int y = 0; y < KH; y++)
                for (int x = 0; x < KW; x++)
                {
                    double dd = Math.Sqrt((x - KW / 2.0) * (x - KW / 2.0) + (y - KH / 2.0) * (y - KH / 2.0));
                    if (dd < 53 || dd > 70) continue;
                    if (!G63Near(G63Px(frame, x, y), G63Px(bottomOnly, x, y), 2)) halo++;
                }
            Check("kenar dışı kuşakta (r 53–70) hale yok: zemin tamamen saydam, alt katman bozulmamış — " + halo + " sapmalı piksel", halo == 0);
            G44Golden("g63_key_composite", frame, KW, KH);

            byte[] again = G63Render(G63Session(""));
            Check("belirlenimli: iki render bayt bayt aynı", again.SequenceEqual(frame));

            // maske görünümü
            byte[] mask = G63Render(G63Session("\"view\":1"));
            int[] m1 = G63Px(mask, 10, 10), m2 = G63Px(mask, KW / 2, KH / 2);
            Check("Maske görünümü: zemin siyah, daire içi beyaz (opak gri tonlar)", m1[0] <= 2 && m1[1] <= 2 && m2[0] >= 253 && m2[1] >= 253 && m2[2] >= 253, string.Join(",", m1) + " / " + string.Join(",", m2));
            G44Golden("g63_key_mask", mask, KW, KH);

            // bilerek-boz: colorkey YOKSA üst klip (yeşil) örter; anahtarlı kareden FARKLI
            byte[] noKey = G63Render(G63Session(null));
            Check("bilerek-boz: colorkey yokken zemin yeşil kalır (alt katman örtülü), anahtarlı kareden farklı", G63Near(G63Px(noKey, 10, 10), new[] { 0, 177, 64 }, 2) && !noKey.SequenceEqual(frame), string.Join(",", G63Px(noKey, 10, 10)));
            // bilerek-boz: yanlış anahtar rengi (mavi) yeşil zemini silmez
            byte[] wrongKey = G63Render(G63Session("\"keyColor\":\"#0047BB\""));
            Check("bilerek-boz: yanlış anahtar rengi → zemin silinmez (yeşil kalır)", G63Near(G63Px(wrongKey, 10, 10), new[] { 0, 177, 64 }, 2), string.Join(",", G63Px(wrongKey, 10, 10)));
            // ters çevir: zemin kalır, daire silinir (altındaki şerit görünür)
            byte[] inv = G63Render(G63Session("\"invert\":1"));
            Check("ters çevir: zemin yeşil görünür, daire yerinde alt katman görünür", G63Near(G63Px(inv, 10, 10), new[] { 0, 177, 64 }, 2) && G63Near(G63Px(inv, KW / 2, KH / 2), G63Px(bottomOnly, KW / 2, KH / 2), 2));

            // Mix < 1 davranışı (belgelenmiş sınır): EffectChain önce girdiyi opak çizer, efekt çıktısını Mix opaklığıyla bindirir → alfa kaybolur, zemin YEŞİL kalır
            byte[] half = G63Render(G63Session("", null, 0.5));
            Check("Mix %50: anahtar etkisiz (zemin yeşil kalır; alfa yolu Mix < 1'de kaybolur — ProjectLint COLORKEY_MIX uyarır)", G63Near(G63Px(half, 10, 10), new[] { 0, 177, 64 }, 2), string.Join(",", G63Px(half, 10, 10)));

            // eski altın kareler bu dosyada değişmez: colorkey'siz iki klipli proje, G63'ten önceki kodla aynı sonucu verir (üst klip örter)
            Check("colorkey'siz iki klipli proje: üst klip tuvali tamamen örter (zemin yeşil, daire kırmızı)", G63Near(G63Px(noKey, KW / 2, KH / 2), new[] { 220, 20, 20 }, 2));

            // GPU paritesi (varsa): alfa yolu CPU ile aynı mı? (BM notu)
            string reason;
            GpuDevice dev = GpuDevice.TryCreate(RenderBackend.Gpu, out reason);
            if (dev == null) { Console.WriteLine("   BİLGİ: GPU yok (" + reason + "): alfa yolu GPU paritesi bu makinede ölçülemedi — BM elle bir kez bakmalı."); return; }
            try
            {
                byte[] gpu = G63Render(G63Session(""), true, dev);
                int maxDiff = 0;
                for (int i = 0; i < gpu.Length; i++) maxDiff = Math.Max(maxDiff, Math.Abs(gpu[i] - frame[i]));
                Check("GPU paritesi: alfa yolu GPU'da CPU ile aynı (en büyük fark " + maxDiff + " ≤ 3/255)", maxDiff <= 3, maxDiff + "");
            }
            catch (Exception ex) { Console.WriteLine("   BİLGİ: GPU paritesi ölçülemedi: " + ex.Message); }
            finally { dev.Dispose(); }
        }
    }
}
