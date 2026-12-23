using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Render;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace RenderSandbox
{
    // G82-E2: gömülü tiplerde olmayan harfler (Çince, emoji…) için yedek yazı tipi + uyarı. Çıktı: %TEMP%\RenderSandbox\g82_cjk_*.png
    internal static partial class Program
    {
        private const string G82Turkish = "Işık, göğüs ve çiçek: ŞİİR 123!";

        private static byte[] G82Frame(string text, string style, long ms = 2000, int w = 960, int h = 540)
        {
            EditorSession s = G44New(w, h, "#202028");
            G44Text(s, text, 0, 4000, style);
            return G44Render(s, w, h, ms);
        }

        /// <summary>Düzeltmeden ÖNCEKİ çizim: yalnız seçilen gömülü tip, düz DrawText.</summary>
        private static byte[] G82OldDraw(string text, int w = 960, int h = 540)
        {
            using (var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)))
            using (var canvas = new SKCanvas(bmp))
            using (var font = new SKFont(FontLibrary.Get("Inter", true), 150f))
            using (var paint = new SKPaint { Color = SKColors.White, IsAntialias = true })
            {
                canvas.Clear(new SKColor(0x20, 0x20, 0x28));
                canvas.DrawText(text, (w - font.MeasureText(text)) / 2f, h / 2f + 55f, font, paint);
                canvas.Flush();
                return bmp.Bytes;
            }
        }

        private static TextRenderer.Layout G82Layout(string text, string style, out TextStyleSpec spec)
        {
            var renderer = new TextRenderer();
            var item = new TextItem { Id = "tx_1", Text = text, DurationMs = 4000, Style = JObject.Parse(style) };
            TextRenderer.Prepared p = renderer.Prepare(item, "t", new List<EngineError>());
            spec = p.Spec;
            return renderer.GetLayout(p, 1920, 1080);
        }

        private static List<string> G82Warnings(EditorSession s, string command, JObject args)
        {
            CommandResult r = s.Execute(command, args);
            if (!r.Ok) throw new InvalidOperationException(command + ": " + string.Join("; ", r.Errors));
            return r.Warnings;
        }

        // Beyaz mürekkebin yatay genişliği (piksel)
        private static int G82InkWidth(byte[] f, int w, int h)
        {
            int min = w, max = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (f[(y * w + x) * 4 + 1] > 120) { if (x < min) min = x; if (x > max) max = x; }
            return max < min ? 0 : max - min + 1;
        }

        private static void T_G82_Fonts()
        {
            Section("G82-E2) eksik harf");

            // a) Türkçe metin eski yolda kalır (parçalama yok) → bayt bayt eski çizim
            bool noRuns = new[] { "Inter", "NotoSans", "Anton", "BebasNeue" }.All(f =>
                GlyphFallback.Split(f, true, G82Turkish) == null && GlyphFallback.Split(f, true, G82Turkish.ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"))) == null);
            Check("Türkçe metin dört gömülü tipte de eski çizim yolunda (yedek tip yok)", noRuns);
            Check("bilerek-boz: Çince metin eski yolda SAYILMAZ (parça listesi döner)", GlyphFallback.Split("Inter", true, "a你") != null);

            // b) "你好": önce iki AYNI kutu
            byte[] oldFrame = G82OldDraw("你好");
            G44SavePng(Path.Combine(_dir, "g82_cjk_once.png"), oldFrame, 960, 540);
            Check("bilerek-boz: eski çizimde '你好' = '你你' (aynı iki kutu) ve denetim bunu görür", oldFrame.SequenceEqual(G82OldDraw("你你")));

            GlyphFallback.Choice ni = GlyphFallback.Choose("Inter", true, 0x4F60), hao = GlyphFallback.Choose("Inter", true, 0x597D);
            bool cjk = !ni.Missing && !hao.Missing;
            if (!cjk) Console.WriteLine("BİLGİ  bu bilgisayarda CJK yazı tipi yok: Çince çizim kontrolleri atlandı");
            const string big = "{\"sizePx\":300}";
            byte[] after = G82Frame("你好", big);
            G44SavePng(Path.Combine(_dir, "g82_cjk_sonra.png"), after, 960, 540);
            if (cjk)
            {
                using (var a = new SKFont(ni.Face, 16f))
                using (var b = new SKFont(hao.Face, 16f))
                    Check("'你' ve '好' için glif kimliği 0 değil, birbirinden farklı", a.GetGlyph(0x4F60) != 0 && b.GetGlyph(0x597D) != 0 && a.GetGlyph(0x4F60) != b.GetGlyph(0x597D));
                Check("'你好' iki farklı biçim ('你你' karesinden farklı)", !after.SequenceEqual(G82Frame("你你", big)));
            }

            Check("U+E000 gömülü Inter'de tanımlı: yedek/uyarı gerekmez", GlyphFallback.Split("Inter", true, "\uE000") == null);
            if (cjk)
            {
                var families = "你好这们说".Select(ch => GlyphFallback.Choose("Inter", true, ch)).Select(c => c.Face == null ? "?" : c.Face.FamilyName).Distinct().ToList();
                Console.WriteLine("BİLGİ  Çince yedek tip: " + string.Join(", ", families));
                Check("Çince cümlenin Han harfleri TEK sistem ailesinden", families.Count == 1, string.Join(", ", families));
            }

            // c) surrogate çifti: harf aralıklı "a你😀b"
            const string mixed = "a你😀b";
            List<GlyphFallback.Run> runs = GlyphFallback.Split("Inter", true, mixed);
            Check("parçalar metni eksiksiz kaplar ve emoji çiftini bölmez",
                runs != null && runs.Sum(r => r.Length) == mixed.Length && runs.All(r => !char.IsLowSurrogate(mixed[r.Start]) && !char.IsHighSurrogate(mixed[r.Start + r.Length - 1])));
            TextStyleSpec spec;
            TextRenderer.Layout lay = G82Layout(mixed, "{\"letterSpacingPx\":20}", out spec);
            float[] adv = lay.Words[0].Advances;
            Check("harf aralıklı yolda emoji TEK harf: ikinci kod biriminin ilerlemesi 0, ötekiler > 0",
                adv.Length == 5 && adv[0] > 0 && adv[1] > 0 && adv[2] > 0 && adv[3] == 0 && adv[4] > 0, string.Join(" ", adv));
            const string typew = "{\"letterSpacingPx\":20,\"sizePx\":200,\"in\":{\"kind\":\"typewriter\",\"ms\":2000}}";
            // 0..2000 ms daktilo: 5 kod birimi; emojinin ortasına denk gelen an ile emojisiz an aynı kare olmalı
            Check("daktilo emojiyi ortadan bölmez (3 kod birimi görünürken = 2 görünürken)", G82Frame(mixed, typew, 700).SequenceEqual(G82Frame(mixed, typew, 1100)));
            Check("harf aralıklı karma metin iki çizimde bayt bayt aynı", G82Frame(mixed, "{\"letterSpacingPx\":20}").SequenceEqual(G82Frame(mixed, "{\"letterSpacingPx\":20}")));

            // d) kelime konumları = parçaların kendi tipiyle ölçülen genişlik
            lay = G82Layout("Merhaba dünya你好 abc", "{\"sizePx\":80,\"maxWidth\":1.0}", out spec);
            bool positions = lay.Words.Count == 3;
            float space;
            using (SKFont main = TextRenderer.MakeFont(spec)) space = main.MeasureText(" ");
            for (int i = 0; positions && i < lay.Words.Count; i++)
            {
                TextRenderer.WordBox wb = lay.Words[i];
                float measured = 0;
                if (wb.Runs == null) using (SKFont main = TextRenderer.MakeFont(spec)) measured = main.MeasureText(wb.Text);
                else
                    foreach (GlyphFallback.Run r in wb.Runs)
                        using (SKFont f = TextRenderer.MakeFont(spec, r.Face)) measured += f.MeasureText(wb.Text.Substring(r.Start, r.Length));
                positions = Math.Abs(measured - wb.TextW) < 0.01f && (i == 0 || Math.Abs(wb.X - (lay.Words[i - 1].X + lay.Words[i - 1].Width + space)) < 0.01f);
            }
            Check("karma metinde kelime konumları = ölçülen genişlik", positions);
            lay = G82Layout("ab你好cd", "{\"sizePx\":150}", out spec);
            int ink = G82InkWidth(G82Frame("ab你好cd", "{\"sizePx\":150}", 2000, 1920, 1080), 1920, 1080);
            Check("çizilen genişlik ölçülenle uyuşuyor (ölçüm ve çizim aynı yedek kararı)", Math.Abs(ink - lay.Words[0].TextW) < 25, "mürekkep " + ink + " px, ölçüm " + Inv(lay.Words[0].TextW));

            // e) uyarılar
            EditorSession s = G44New(960, 540, "#000000");
            List<string> w1 = G82Warnings(s, "addText", new JObject { ["text"] = "Selam 你好", ["startMs"] = 0, ["durationMs"] = 1000 });
            if (cjk)
                Check("addText uyarısı: harfler + kullanılan aile + 'başka bilgisayarda'",
                    w1.Count(w => w.StartsWith("FONT_")) == 1 && w1.Any(x => x.StartsWith("FONT_FALLBACK: Yazıdaki şu harfler gömülü yazı tiplerinde yok: 你, 好.") && x.Contains("'" + ni.Face.FamilyName + "'") && x.Contains("başka bilgisayarda")),
                    string.Join(" | ", w1));
            string id = s.Document.Tracks.SelectMany(t => t.Texts).First().Id;
            Check("metni etkilemeyen değişiklik uyarıyı tekrarlamaz", G82Warnings(s, "setTextStyle", new JObject { ["id"] = id, ["style"] = new JObject { ["color"] = "#FF0000" } }).Count == 0);
            List<string> w2 = G82Warnings(s, "setText", new JObject { ["id"] = id, ["text"] = "x\uE001" });
            Check("hiçbir tipte olmayan özel alan karakteri U+E001: 'kutu olarak çıkar' uyarısı",
                w2.Count == 1 && w2[0].StartsWith("GLYPH_MISSING: ") && w2[0].Contains("U+E001") && w2[0].Contains("kutu olarak çıkar; başka karakter kullanın."), string.Join(" | ", w2));
            Check("lint: hiçbir tipte olmayan harf bulgusu", ProjectLint.CheckStatic(s.Document).Any(f => f.Kind == "missing_glyph" && f.Message.Contains(id)));
            Check("Türkçe metinde uyarı yok", G82Warnings(s, "setText", new JObject { ["id"] = id, ["text"] = G82Turkish }).Count == 0);
            Check("bilerek-boz: Türkçe yazıda lint harf bulgusu üretmez", !ProjectLint.CheckStatic(s.Document).Any(f => f.Kind == "missing_glyph" || f.Kind == "font_fallback"));
            if (cjk)
            {
                G82Warnings(s, "setText", new JObject { ["id"] = id, ["text"] = "好" });
                Check("lint: sistem yedeği bulgusu", ProjectLint.CheckStatic(s.Document).Any(f => f.Kind == "font_fallback" && f.Message.Contains("好")));
            }

            // f) sıra ve iş parçacığı bağımsız
            byte[] first = G82Frame("好你 😀", "{}");
            var results = new byte[4][];
            System.Threading.Tasks.Parallel.For(0, 4, i => { G82Frame(i % 2 == 0 ? "漢字かな" : "한글", "{}"); results[i] = G82Frame("好你 😀", "{}"); });
            Check("yedek tipli kare: dört iş parçacığında ve farklı sırada bayt bayt aynı", results.All(r => r.SequenceEqual(first)));
        }
    }
}
