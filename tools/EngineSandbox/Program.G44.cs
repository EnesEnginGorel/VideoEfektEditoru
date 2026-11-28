using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G44 · yazı izi: stil şeması, kelime listesi, splitWords/setWord/importSrt/applyTextStyle/setTextStyle, Türkçe büyük harf.
    internal static partial class Program
    {
        private static EditorSession G44Session(out string id)
        {
            EditorSession s = NewSession();
            CommandResult r = Run(s, "addText", "{\"text\":\"Merhaba güzel dünya bugün\",\"startMs\":0,\"durationMs\":2000}");
            id = r.CreatedIds[0];
            return s;
        }

        private static void T_G44_Commands()
        {
            Section("G44) yazı stili şeması");
            string id;
            EditorSession s = G44Session(out id);
            string emptyJson = s.Document.ToJson();
            Check("eski yazı: boş style {} yazılır, words alanı YOK", emptyJson.Contains("\"style\": {}") && !emptyJson.Contains("\"words\""));
            Check("eski boş style {} belge aç-kaydet bayt bayt aynı", ProjectDocument.Parse(emptyJson).Success && ProjectDocument.Parse(emptyJson).Document.ToJson() == emptyJson);

            // geçerli tam stil
            string full = "{\"font\":\"Anton\",\"weight\":\"regular\",\"sizePx\":90,\"color\":\"#FFD400\",\"stroke\":{\"color\":\"#000000\",\"widthPx\":6},"
                + "\"shadow\":{\"color\":\"#000000\",\"opacity\":0.5,\"blurPx\":10,\"dxPx\":2,\"dyPx\":4},\"box\":{\"color\":\"#000000\",\"opacity\":0.6,\"paddingPx\":10,\"radiusPx\":12,\"perLine\":false},"
                + "\"align\":\"left\",\"maxWidth\":0.7,\"lineHeight\":1.3,\"letterSpacingPx\":2,\"case\":\"upper\","
                + "\"in\":{\"kind\":\"pop\",\"ms\":400,\"curve\":\"outBack\"},\"out\":{\"kind\":\"fade\",\"ms\":200},"
                + "\"highlight\":{\"color\":\"#FF0000\",\"scale\":1.2,\"box\":{\"color\":\"#222222\"}},\"upcomingOpacity\":0.4}";
            Check("geçerli tam stil kabul edilir", Run(s, "setTextStyle", "{\"id\":\"" + id + "\",\"style\":" + full + "}").Ok);

            // her alanın aralık/tür hatası (kod + ipucu)
            string[][] bad =
            {
                new[] { "font bilinmeyen", "{\"font\":\"Inter2\"}", "INVALID_VALUE", "Inter" },
                new[] { "font yazım hatası önerisi", "{\"font\":\"Antonn\"}", "INVALID_VALUE", "bunu mu demek istediniz: 'Anton'" },
                new[] { "weight", "{\"weight\":\"heavy\"}", "INVALID_VALUE", "regular" },
                new[] { "sizePx 3", "{\"sizePx\":3}", "OUT_OF_RANGE", "4..1000" },
                new[] { "sizePx 1001", "{\"sizePx\":1001}", "OUT_OF_RANGE", "4..1000" },
                new[] { "sizePx metin", "{\"sizePx\":\"büyük\"}", "BAD_TYPE", "4..1000" },
                new[] { "color", "{\"color\":\"#FFF\"}", "INVALID_COLOR", "#FFFFFF" },
                new[] { "stroke.widthPx 101", "{\"stroke\":{\"widthPx\":101}}", "OUT_OF_RANGE", "0..100" },
                new[] { "stroke.color", "{\"stroke\":{\"color\":\"kırmızı\"}}", "INVALID_COLOR", "#FFFFFF" },
                new[] { "shadow.opacity 2", "{\"shadow\":{\"opacity\":2}}", "OUT_OF_RANGE", "0..1" },
                new[] { "shadow.blurPx -1", "{\"shadow\":{\"blurPx\":-1}}", "OUT_OF_RANGE", "0..200" },
                new[] { "shadow.dxPx 301", "{\"shadow\":{\"dxPx\":301}}", "OUT_OF_RANGE", "-300..300" },
                new[] { "box.paddingPx 201", "{\"box\":{\"paddingPx\":201}}", "OUT_OF_RANGE", "0..200" },
                new[] { "box.radiusPx -2", "{\"box\":{\"radiusPx\":-2}}", "OUT_OF_RANGE", "0..200" },
                new[] { "box.perLine tür", "{\"box\":{\"perLine\":\"evet\"}}", "BAD_TYPE", "true" },
                new[] { "align", "{\"align\":\"orta\"}", "INVALID_VALUE", "center" },
                new[] { "maxWidth 0", "{\"maxWidth\":0}", "OUT_OF_RANGE", "0.05..1" },
                new[] { "maxWidth 1.5", "{\"maxWidth\":1.5}", "OUT_OF_RANGE", "0.05..1" },
                new[] { "lineHeight 4", "{\"lineHeight\":4}", "OUT_OF_RANGE", "0.5..3" },
                new[] { "letterSpacingPx 201", "{\"letterSpacingPx\":201}", "OUT_OF_RANGE", "-20..200" },
                new[] { "case", "{\"case\":\"title\"}", "INVALID_VALUE", "upper" },
                new[] { "upcomingOpacity 1.1", "{\"upcomingOpacity\":1.1}", "OUT_OF_RANGE", "0..1" },
                new[] { "in.kind", "{\"in\":{\"kind\":\"zoom\"}}", "INVALID_VALUE", "typewriter" },
                new[] { "in.ms 10001", "{\"in\":{\"kind\":\"fade\",\"ms\":10001}}", "OUT_OF_RANGE", "0..10000" },
                new[] { "in.curve bilinmeyen", "{\"in\":{\"kind\":\"fade\",\"curve\":\"outBakc\"}}", "INVALID_VALUE", "outBack" },
                new[] { "out.kind wordPop çıkışta yok", "{\"out\":{\"kind\":\"wordPop\"}}", "INVALID_VALUE", "fade" },
                new[] { "highlight.scale 3.1", "{\"highlight\":{\"scale\":3.1}}", "OUT_OF_RANGE", "0.5..3" },
                new[] { "highlight.box.opacity", "{\"highlight\":{\"box\":{\"opacity\":-0.1}}}", "OUT_OF_RANGE", "0..1" },
                new[] { "bilinmeyen alan önerisi", "{\"sizePX\":60}", "UNKNOWN_ARG", "sizePx" },
                new[] { "stroke bilinmeyen alt alan", "{\"stroke\":{\"width\":3}}", "UNKNOWN_ARG", "widthPx" }
            };
            foreach (string[] b in bad)
                ExpectError(s, "setTextStyle " + b[0] + " → " + b[2], "setTextStyle", "{\"id\":\"" + id + "\",\"style\":" + b[1] + "}", b[2], b[3]);
            ExpectError(s, "bilerek-boz: addText bozuk stil reddedilir (belge değişmez)", "addText", "{\"text\":\"x\",\"startMs\":5000,\"durationMs\":500,\"style\":{\"sizePx\":-5}}", "OUT_OF_RANGE", "4..1000");
            ExpectError(s, "setText bozuk stil reddedilir", "setText", "{\"id\":\"" + id + "\",\"style\":{\"color\":\"mavi\"}}", "INVALID_COLOR", "#FFFFFF");

            // hatalı stil JSON'dan açılmaz
            JObject badDoc = JObject.Parse(s.Document.ToJson());
            ((JObject)badDoc["tracks"].Last["items"][0])["style"] = JObject.Parse("{\"sizePx\":5000}");
            ProjectLoadResult lr = ProjectDocument.Parse(badDoc.ToString());
            Check("belge açılışında stil denetlenir: sizePx 5000 → açılmaz, yolu söyler", !lr.Success && lr.Errors.Any(e => e.Code == "OUT_OF_RANGE" && e.Path != null && e.Path.EndsWith(".style.sizePx")),
                string.Join("; ", lr.Errors.Select(e => e.ToString())));

            // ---- birleştirme
            Section("G44) setTextStyle birleştirme + geri al + Batch");
            s = G44Session(out id);
            Run(s, "setTextStyle", "{\"id\":\"" + id + "\",\"style\":{\"color\":\"#FF0000\",\"stroke\":{\"color\":\"#00FF00\",\"widthPx\":4}}}");
            Tick(2000);
            Run(s, "setTextStyle", "{\"id\":\"" + id + "\",\"style\":{\"stroke\":{\"widthPx\":8}}}");
            JObject st = s.Document.FindText(id).Style;
            Check("iç içe birleşme: stroke.widthPx 8 oldu, stroke.color #00FF00 korundu, color korundu",
                (double)st["stroke"]["widthPx"] == 8 && (string)st["stroke"]["color"] == "#00FF00" && (string)st["color"] == "#FF0000");
            Run(s, "setTextStyle", "{\"id\":\"" + id + "\",\"style\":{\"color\":null,\"stroke\":null}}");
            Check("null alanı varsayılana döndürür (siler)", st != s.Document.FindText(id).Style && s.Document.FindText(id).Style["color"] == null && s.Document.FindText(id).Style["stroke"] == null);
            s.Undo();
            Check("geri al: color/stroke geri geldi", s.Document.FindText(id).Style["stroke"] != null && (string)s.Document.FindText(id).Style["color"] == "#FF0000");
            s.Redo();
            // kaydırıcı sürüklemesi tek adım
            Tick(2000);
            for (int v = 50; v <= 70; v += 5) { Tick(100); Run(s, "setTextStyle", "{\"id\":\"" + id + "\",\"style\":{\"sizePx\":" + v + "}}"); }
            s.Undo();
            Check("kaydırıcı sürüklemesi (sizePx 50→70) TEK geri al adımı: boyut sürüklemeden önceye döndü", s.Document.FindText(id).Style["sizePx"] == null);
            CommandResult br = s.Execute("[{\"command\":\"setTextStyle\",\"args\":{\"id\":\"" + id + "\",\"style\":{\"sizePx\":80}}},{\"command\":\"splitWords\",\"args\":{\"id\":\"" + id + "\"}}]");
            Check("Batch (stil + kelimelere böl) kabul", br.Ok && s.Document.FindText(id).Words != null);
            s.Undo();
            Check("Batch tek geri al: ikisi de geri alındı", s.Document.FindText(id).Words == null && s.Document.FindText(id).Style["sizePx"] == null);

            // ---- Türkçe büyük harf
            Section("G44) case: Türkçe kural");
            string up = TextStyleSpec.ApplyCase("istanbul ılık", "upper");
            Check("upper: \"istanbul ılık\" → \"İSTANBUL ILIK\"", up == "İSTANBUL ILIK", up);
            Check("lower: \"IŞIK İNCE\" → \"ışık ince\"", TextStyleSpec.ApplyCase("IŞIK İNCE", "lower") == "ışık ince");
            Check("none: metin olduğu gibi", TextStyleSpec.ApplyCase("Iı İi", "none") == "Iı İi");
            Check("bilerek-boz: Invariant büyütme ISTANBUL verir, Türkçe kuralı (İSTANBUL) sağlamaz", "istanbul".ToUpperInvariant() == "ISTANBUL" && "istanbul".ToUpperInvariant() != TextStyleSpec.ApplyCase("istanbul", "upper"));

            // ---- hazır stiller
            Section("G44) hazır stiller (applyTextStyle, listTextStyles)");
            string[] names = { "Altyazı", "Başlık", "Kelime vurgusu", "Kutulu", "Neon", "Alt bant" };
            Check("7 hazır stil, adlar sırayla", TextStyles.All.Select(x => x.Name).SequenceEqual(names.Concat(new[] { "Çizgi roman" })));
            JObject list = CommandRegistry.ListTextStyles();
            Check("listTextStyles: 7 stil, 4 yazı tipi, her stil description + style", ((JArray)list["styles"]).Count == 7 &&((JArray)list["fonts"]).Count == 4 && ((JArray)list["styles"]).All(x => (string)x["description"] != null && x["style"] is JObject));
            Check("hazır stillerin hepsi şemadan geçer", TextStyles.All.All(x => { var errs = new System.Collections.Generic.List<EngineError>(); return TextStyleSpec.Parse(x.Style, "style", errs) != null && errs.Count == 0; }));
            s = G44Session(out id);
            foreach (string n in names)
            {
                CommandResult ar = Run(s, "applyTextStyle", "{\"id\":\"" + id + "\",\"style\":\"" + n + "\"}");
                Check("applyTextStyle '" + n + "' uygulandı", ar.Ok && JToken.DeepEquals(s.Document.FindText(id).Style, TextStyles.Find(n).Style));
            }
            Check("Başlık: Anton 120, büyük harf", JToken.DeepEquals(TextStyles.Find("başlık").Style, TextStyles.Find("Başlık").Style) && (string)TextStyles.Find("Başlık").Style["font"] == "Anton" && (double)TextStyles.Find("Başlık").Style["sizePx"] == 120 && (string)TextStyles.Find("Başlık").Style["case"] == "upper");
            Check("Kelime vurgusu: sarı #FFD400, ölçek 1.15, wordPop", (string)TextStyles.Find("Kelime vurgusu").Style["highlight"]["color"] == "#FFD400" && (double)TextStyles.Find("Kelime vurgusu").Style["highlight"]["scale"] == 1.15 && (string)TextStyles.Find("Kelime vurgusu").Style["in"]["kind"] == "wordPop");
            s.Undo();
            Check("applyTextStyle tek geri al adımı", JToken.DeepEquals(s.Document.FindText(id).Style, TextStyles.Find("Neon").Style));
            ExpectError(s, "applyTextStyle bilinmeyen ad → NOT_FOUND + öneri", "applyTextStyle", "{\"id\":\"" + id + "\",\"style\":\"Altyazi\"}", "NOT_FOUND", "Altyazı");
            ExpectError(s, "bilerek-boz: applyTextStyle olmayan yazı → NOT_FOUND", "applyTextStyle", "{\"id\":\"tx_99\",\"style\":\"Neon\"}", "NOT_FOUND", "tx_1");
            CommandResult kv = Run(s, "applyTextStyle", "{\"id\":\"" + id + "\",\"style\":\"Kelime vurgusu\"}");
            Check("Kelime vurgusu kelime zamansızsa uyarı verir (splitWords önerisi)", kv.Ok && kv.Warnings.Any(wr => wr.Contains("splitWords")));

            // ---- splitWords / setWord
            Section("G44) kelime listesi: splitWords, setWord, doğrulama");
            s = G44Session(out id);   // 4 kelime, 2000 ms
            Check("splitWords even Ok", Run(s, "splitWords", "{\"id\":\"" + id + "\",\"mode\":\"even\"}").Ok);
            var w = s.Document.FindText(id).Words;
            Check("even: 4 kelime, her biri 500 ms, kesintisiz, toplam 2000", w.Count == 4 && w.All(x => x.DurationMs == 500) && w[0].StartMs == 0 && w.Zip(w.Skip(1), (a, b) => a.StartMs + a.DurationMs == b.StartMs).All(x => x) && w.Last().StartMs + w.Last().DurationMs == 2000);
            Run(s, "splitWords", "{\"id\":\"" + id + "\",\"mode\":\"chars\"}");
            w = s.Document.FindText(id).Words;
            // harf sayıları 7 + 5 + 5 + 4 = 21
            Check("chars: süre harf sayısıyla orantılı (Merhaba en uzun), toplam 2000 korunur", w.Count == 4 && w[0].DurationMs > w[3].DurationMs && w.Sum(x => x.DurationMs) == 2000 && w.Last().StartMs + w.Last().DurationMs == 2000, string.Join(",", w.Select(x => x.DurationMs)));
            foreach (long dur in new long[] { 7, 1000, 1999, 2001 })
            {
                var ww = TextCommands_Split("a bb ccc dddd eeeee", dur, "chars");
                Check("splitWords chars süre " + dur + " ms: toplam korunur, her kelime ≥ 1 ms", ww.Sum(x => x.DurationMs) == dur && ww.All(x => x.DurationMs >= 1));
            }
            // JSON gidiş-dönüş
            string wj = s.Document.ToJson();
            Check("words JSON'a yazılır ve aç-kaydet bayt bayt aynı", wj.Contains("\"words\"") && ProjectDocument.Parse(wj).Success && ProjectDocument.Parse(wj).Document.ToJson() == wj);

            Check("setWord startMs/durationMs/text", Run(s, "setWord", "{\"id\":\"" + id + "\",\"index\":3,\"startMs\":1700,\"durationMs\":300,\"text\":\"bugün!\"}").Ok && s.Document.FindText(id).Words[3].Text == "bugün!" && s.Document.FindText(id).Words[3].StartMs == 1700);
            s.Undo();
            Check("setWord geri al", s.Document.FindText(id).Words[3].Text == "bugün");
            ExpectError(s, "setWord örtüşme → OVERLAP (önceki kelimeyle)", "setWord", "{\"id\":\"" + id + "\",\"index\":2,\"startMs\":10}", "OVERLAP", "en erken");
            ExpectError(s, "setWord süre dışına taşma → OUT_OF_RANGE", "setWord", "{\"id\":\"" + id + "\",\"index\":3,\"durationMs\":5000}", "OUT_OF_RANGE", "setText");
            ExpectError(s, "setWord sıra aralık dışı → OUT_OF_RANGE", "setWord", "{\"id\":\"" + id + "\",\"index\":9,\"startMs\":10}", "OUT_OF_RANGE", "0..3");
            ExpectError(s, "setWord alan yok → MISSING_ARG", "setWord", "{\"id\":\"" + id + "\",\"index\":1}", "MISSING_ARG", "startMs");
            ExpectError(s, "setWord kelime listesi yokken → NOT_FOUND", "setWord", "{\"id\":\"" + G44Other(s) + "\",\"index\":0,\"startMs\":1}", "NOT_FOUND", "splitWords");
            ExpectError(s, "setText süreyi kelimelerin altına kısaltmak reddedilir", "setText", "{\"id\":\"" + id + "\",\"durationMs\":1000}", "OUT_OF_RANGE", "kısaltın");
            CommandResult chg = Run(s, "setText", "{\"id\":\"" + id + "\",\"text\":\"yeni metin\"}");
            Check("setText metni değiştirince eski kelime listesi silinir (uyarı verir)", chg.Ok && s.Document.FindText(id).Words == null && chg.Warnings.Any(x => x.Contains("splitWords")));

            // doğrulama (belge açılışı)
            s = G44Session(out id);
            Run(s, "splitWords", "{\"id\":\"" + id + "\"}");
            Func<Action<JArray>, ProjectLoadResult> mutate = f =>
            {
                JObject d = JObject.Parse(s.Document.ToJson());
                JObject item = (JObject)((JArray)d["tracks"].Last["items"])[0];
                f((JArray)item["words"]);
                return ProjectDocument.Parse(d.ToString());
            };
            ProjectLoadResult good = mutate(ws => { });
            Check("bilerek-boz: değişmemiş kelime listesi açılır (iyi örnek GEÇER)", good.Success, string.Join("; ", good.Errors.Select(e => e.ToString())));
            ProjectLoadResult ov = mutate(ws => { ws[1]["startMs"] = 400; });
            Check("örtüşen kelime → belge açılmaz (OVERLAP, hangi kelime söylenir)", !ov.Success && ov.Errors.Any(e => e.Code == "OVERLAP" && e.Message.Contains("Kelime 1")), string.Join("; ", ov.Errors.Select(e => e.ToString())));
            ProjectLoadResult unsorted = mutate(ws => { ws[2]["startMs"] = 100; ws[2]["durationMs"] = 50; });
            Check("sırasız kelime → belge açılmaz", !unsorted.Success && unsorted.Errors.Any(e => e.Code == "OVERLAP"));
            ProjectLoadResult past = mutate(ws => { ws[3]["durationMs"] = 900; });
            Check("öğe süresini aşan kelime → belge açılmaz (OUT_OF_RANGE)", !past.Success && past.Errors.Any(e => e.Code == "OUT_OF_RANGE" && e.Message.Contains("süresini aşıyor")));
            ProjectLoadResult empty = mutate(ws => { ws[0]["text"] = ""; });
            Check("boş kelime yazısı → belge açılmaz", !empty.Success);

            // ---- importSrt
            Section("G44) importSrt");
            s = NewSession();
            string srtDir = Path.Combine(_outDir, "srt");
            Directory.CreateDirectory(srtDir);
            string srt1 = Path.Combine(srtDir, "a.srt");
            File.WriteAllBytes(srt1, new UTF8Encoding(true).GetPreamble().Concat(new UTF8Encoding(false).GetBytes(
                "1\r\n00:00:01,500 --> 00:00:03,000\r\nMerhaba <i>dünya</i>\r\n\r\n2\r\n00:00:03.250 --> 00:00:04.000\r\nİkinci satır\r\nüç kelime\r\n\r\n3\r\n00:00:05,5 --> 00:00:06,0\r\nTamam\r\n").ToArray()).ToArray());
            CommandResult ir = Run(s, "importSrt", "{\"path\":\"" + srt1.Replace("\\", "\\\\") + "\"}");
            var tx = s.Document.Tracks.SelectMany(t => t.Texts).ToList();
            Check("SRT (BOM + CRLF, virgül ve nokta): 3 altyazı, kimlikler createdIds'te", ir.Ok && tx.Count == 3 && ir.CreatedIds.Count == 3, string.Join("; ", ir.Errors.Select(e => e.ToString())));
            Check("1. altyazı: 1500 ms, süre 1500, <i> etiketi atıldı", tx[0].StartMs == 1500 && tx[0].DurationMs == 1500 && tx[0].Text == "Merhaba dünya", tx[0].Text);
            Check("2. altyazı: nokta ayracı 3250 ms; çok satırlı metin \\n ile", tx[1].StartMs == 3250 && tx[1].Text == "İkinci satır\nüç kelime");
            Check("3. altyazı: ',5' = 500 ms (5500)", tx[2].StartMs == 5500 && tx[2].DurationMs == 500);
            Check("yeni yazı izi açıldı (uyarı)", ir.Warnings.Any(x => x.Contains("Yeni iz")));
            s.Undo();
            Check("importSrt TEK geri al adımı: hiç yazı kalmadı", !s.Document.Tracks.SelectMany(t => t.Texts).Any());
            s.Redo();
            string srtBad = Path.Combine(srtDir, "bad.srt");
            File.WriteAllText(srtBad, "1\n00:00:01,500 --> 00:00:03,000\nA\n\n2\n00:00:0x,000 --> 00:00:04,000\nB\n", new UTF8Encoding(false));
            long rev = s.Revision;
            CommandResult bad2 = Run(s, "importSrt", "{\"path\":\"" + srtBad.Replace("\\", "\\\\") + "\"}");
            Check("bozuk SRT: kaçıncı satır olduğu söylenir (satır 6), belge değişmedi", !bad2.Ok && bad2.Errors[0].Message.Contains("satır 6") && s.Revision == rev, bad2.Errors.FirstOrDefault() == null ? "" : bad2.Errors[0].ToString());
            ExpectError(s, "SRT bitiş ≤ başlangıç → OUT_OF_RANGE", "importSrt", "{\"path\":\"" + WriteSrt(srtDir, "rev.srt", "1\n00:00:05,000 --> 00:00:04,000\nA\n") + "\"}", "OUT_OF_RANGE", "düzeltin");
            ExpectError(s, "bilerek-boz: olmayan dosya → NOT_FOUND", "importSrt", "{\"path\":\"" + srtDir.Replace("\\", "\\\\") + "\\\\yok.srt\"}", "NOT_FOUND", ".srt");
            ExpectError(s, "SRT'de hiç altyazı yok → INVALID_VALUE", "importSrt", "{\"path\":\"" + WriteSrt(srtDir, "empty.srt", "\n\n") + "\"}", "INVALID_VALUE", "biçim");
            // stil + kelimeler + örtüşme
            string srt2 = WriteSrt(srtDir, "o.srt", "1\n00:00:00,000 --> 00:00:02,000\nbir iki üç\n\n2\n00:00:01,500 --> 00:00:03,000\ndört beş\n");
            s = NewSession();
            CommandResult ir2 = Run(s, "importSrt", "{\"path\":\"" + srt2 + "\",\"style\":{\"sizePx\":40},\"words\":\"even\"}");
            tx = s.Document.Tracks.SelectMany(t => t.Texts).ToList();
            Check("örtüşen altyazı: önceki 1500'e kısaltıldı + uyarı; stil ve even kelimeler verildi", ir2.Ok && tx[0].DurationMs == 1500 && ir2.Warnings.Any(x => x.Contains("kısaltıldı")) && (double)tx[0].Style["sizePx"] == 40 && tx[0].Words.Count == 3 && tx[1].Words.Count == 2 && tx[0].Words.Sum(x => x.DurationMs) == 1500);
            ExpectError(s, "SRT'ye bozuk stil → OUT_OF_RANGE", "importSrt", "{\"path\":\"" + srt2 + "\",\"style\":{\"sizePx\":2}}", "OUT_OF_RANGE", "4..1000");
            // mevcut ize, dolu yere → OVERLAP
            string existing = s.Document.Tracks.First(t => t.Kind == "text").Id;
            ExpectError(s, "SRT dolu yazı izine → OVERLAP", "importSrt", "{\"path\":\"" + srt2 + "\",\"track\":\"" + existing + "\"}", "OVERLAP", null);
            // 200 satır, hız
            var sb = new StringBuilder();
            for (int i = 0; i < 200; i++)
                sb.Append(i + 1).Append("\n").Append(Srt(i * 2000)).Append(" --> ").Append(Srt(i * 2000 + 1500)).Append("\nAltyazı numara ").Append(i).Append(" burada\n\n");
            string big = WriteSrt(srtDir, "big.srt", sb.ToString());
            s = NewSession();
            var sw = Stopwatch.StartNew();
            CommandResult br2 = Run(s, "importSrt", "{\"path\":\"" + big + "\",\"words\":\"even\"}");
            sw.Stop();
            Check("200 satırlık SRT: 200 yazı, ≤ 1 sn (" + sw.ElapsedMilliseconds + " ms, paralel yükte)", br2.Ok && s.Document.Tracks.SelectMany(t => t.Texts).Count() == 200 && sw.ElapsedMilliseconds <= 1000, string.Join("; ", br2.Errors.Select(e => e.ToString())));
            s.Undo();
            Check("200 satır tek geri al", !s.Document.Tracks.SelectMany(t => t.Texts).Any());

            // ---- komut kataloğu
            Section("G44) komut kataloğu");
            string[] cmds = { "setTextStyle", "applyTextStyle", "splitWords", "setWord", "importSrt" };
            Check("5 yeni komut kayıtlı, açıklama ve şema dolu", cmds.All(c => CommandRegistry.All.Any(i => i.Name == c && !string.IsNullOrWhiteSpace(i.Description) && i.ArgsSchema != null && i.ArgsSchema.Count > 0)));
            Check("bilerek-boz: olmayan komut katalogda yok", !CommandRegistry.All.Any(i => i.Name == "setTextStil"));
        }

        private static string G44Other(EditorSession s)
        {
            return Run(s, "addText", "{\"text\":\"diğer\",\"startMs\":4000,\"durationMs\":500}").CreatedIds[0];
        }

        private static System.Collections.Generic.List<TextWord> TextCommands_Split(string text, long dur, string mode)
        {
            // TextCommands.SplitWords internal: komut üzerinden dolaylı denetle (geçici oturum)
            EditorSession s = NewSession();
            string id = Run(s, "addText", "{\"text\":\"" + text + "\",\"startMs\":0,\"durationMs\":" + dur + "}").CreatedIds[0];
            CommandResult r = Run(s, "splitWords", "{\"id\":\"" + id + "\",\"mode\":\"" + mode + "\"}");
            return r.Ok ? s.Document.FindText(id).Words : new System.Collections.Generic.List<TextWord>();
        }

        private static string WriteSrt(string dir, string name, string content)
        {
            string p = Path.Combine(dir, name);
            File.WriteAllText(p, content, new UTF8Encoding(false));
            return p.Replace("\\", "\\\\");
        }

        private static string Srt(long ms)
        {
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00},{3:000}", ms / 3600000, ms / 60000 % 60, ms / 1000 % 60, ms % 1000);
        }
    }
}
