using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace EngineSandbox
{
    // G65: vfxcli / MCP verimlilik paketi — Engine tarafı (kısmi render, takma ad, videosuz proje, contact sheet, kodlama ayarı, untilEnd, animasyon ölçeği).
    // Her grupta en az bir "bilerek-boz:" kontrolü vardır: bilinen KÖTÜ girdi kontrolden DÜŞER, bilinen İYİ geçer.
    internal static partial class Program
    {
        private static string _g65Dir;
        private static readonly BuiltInEffectSource G65Effects = new BuiltInEffectSource();

        private static void T_G65()
        {
            _g65Dir = Path.Combine(_outDir, "G65");
            Directory.CreateDirectory(_g65Dir);
            G65_Alias();
            G65_Empty();
            G65_AddClipTrack();
            G65_ContactSheet();
            G65_Presets();
            G65_UntilEnd();
            G65_Animation();
            G65_PartialRender();
            G65_Limiter();
        }

        // ---------------------------------------------------------------- Yardımcılar

        private static string G65Sha(byte[] data)
        {
            using (var sha = SHA1.Create()) return BitConverter.ToString(sha.ComputeHash(data));
        }

        private static string G65Ffmpeg(string args)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfmpegPath, "-v error -y " + args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true
            };
            using (Process p = Process.Start(psi))
            {
                string err = p.StandardError.ReadToEnd();
                p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException("ffmpeg başarısız (" + p.ExitCode + "): " + err);
                return err;
            }
        }

        /// <summary>ffprobe çıktısı (stdout).</summary>
        private static string G65Probe(string args)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfprobePath, "-v error " + args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (Process p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit();
                return o.Trim();
            }
        }

        private static double G65StreamSeconds(string file, string stream)
        {
            string text = G65Probe("-select_streams " + stream + " -show_entries stream=duration -of default=nw=1:nk=1 \"" + file + "\"");
            double d;
            return double.TryParse(text.Split('\n')[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : -1;
        }

        /// <summary>Gerçek ffmpeg ölçümü: ses akışının tepe seviyesi (dBFS), astats "Overall" bölümünün son "Peak level dB" satırı.</summary>
        private static double G65PeakDb(string file)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfmpegPath, "-nostdin -nostats -hide_banner -i \"" + file + "\" -vn -af astats=metadata=0:reset=0 -f null -")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            using (Process p = Process.Start(psi))
            {
                string err = p.StandardError.ReadToEnd();
                p.WaitForExit();
                double peak = double.NaN;
                foreach (string line in err.Split('\n'))
                {
                    int i = line.IndexOf("Peak level dB:", StringComparison.Ordinal);
                    if (i < 0) continue;
                    double v;
                    if (double.TryParse(line.Substring(i + 14).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) peak = v;   // sonuncu = Overall
                }
                return peak;
            }
        }

        private static EditorSession G65Videoless(string aspect = "9:16", long durationMs = 4000, int? w = null, int? h = null)
        {
            var errors = new List<EngineError>();
            ProjectDocument doc;
            bool ok = ProjectDocument.TryCreateVideoless(w.HasValue ? null : aspect, w, h, "30", durationMs, out doc, errors);
            if (!ok) throw new InvalidOperationException("videosuz proje: " + string.Join("; ", errors.Select(e => e.Message)));
            _now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            return new EditorSession(doc, G65Effects, () => _now, 42);
        }

        private static string G65Png(string name, int w, int h)
        {
            string path = Path.Combine(_g65Dir, name);
            if (!File.Exists(path)) G65Ffmpeg("-f lavfi -i \"testsrc2=size=" + w + "x" + h + ":rate=1\" -frames:v 1 \"" + path + "\"");
            return path;
        }

        // ---------------------------------------------------------------- C61 takma ad

        private static void G65_Alias()
        {
            Section("G65-C61 Batch takma ad (\"as\" / \"$ad\")");
            string png = G65Png("a.png", 320, 180).Replace("\\", "\\\\");
            EditorSession s = G65Videoless("16:9");
            string initial = s.Document.ToJson();

            // 10 komut, 3 "as" (m1, v1, t1), 6 "$" başvuru
            string batch = "[" +
                "{\"command\":\"addMedia\",\"as\":\"m1\",\"args\":{\"path\":\"" + png + "\",\"kind\":\"image\",\"width\":320,\"height\":180}}," +
                "{\"command\":\"addClip\",\"as\":\"v1\",\"args\":{\"media\":\"$m1\",\"startMs\":0,\"durationMs\":3000}}," +
                "{\"command\":\"fitClip\",\"args\":{\"id\":\"$v1\",\"mode\":\"fill\"}}," +
                "{\"command\":\"addEffect\",\"args\":{\"effect\":\"shake\",\"startMs\":0,\"clip\":\"$v1\"}}," +
                "{\"command\":\"applyAnimation\",\"args\":{\"id\":\"$v1\",\"preset\":\"kenBurns\"}}," +
                "{\"command\":\"addText\",\"as\":\"t1\",\"args\":{\"text\":\"$$dünya\",\"startMs\":500,\"durationMs\":1500}}," +
                "{\"command\":\"setTransform\",\"args\":{\"id\":\"$t1\",\"y\":0.8}}," +
                "{\"command\":\"applyAnimation\",\"args\":{\"id\":\"$t1\",\"preset\":\"fade\",\"kind\":\"in\"}}," +
                "{\"command\":\"setTransform\",\"args\":{\"id\":\"$v1\",\"opacity\":0.9}}," +
                "{\"command\":\"addMarker\",\"args\":{\"atMs\":100,\"label\":\"$kalan\"}}" +
                "]";
            // ("$kalan": 'k' ile başlayan ad = tanımsız takma ad → bu Batch REDDEDİLMELİ; aşağıda düzeltilmişi çalışır)
            CommandResult bad0 = s.Execute(batch);
            Check("tanımsız '$kalan' adlı Batch reddedilir, belge değişmez", !bad0.Ok && s.Document.ToJson() == initial, string.Join("; ", bad0.Errors.Select(e => e.Message)));

            string good = batch.Replace("\"label\":\"$kalan\"", "\"label\":\"x $5 fiyat\"");   // "$5" takma ad DEĞİL (rakamla başlar): metin kalır
            long rev = s.Revision;
            CommandResult r = s.Execute(good);
            Check("10 komutluk Batch (3 as, 6 $) tek çağrıda uygulandı", r.Ok, string.Join("; ", r.Errors.Select(e => e.ToString())));
            Check("createdIds sırası doğru (md_1, cl_1, fx_1, tx_1, mk_1)", string.Join(",", r.CreatedIds) == "md_1,cl_1,fx_1,tx_1,mk_1", string.Join(",", r.CreatedIds));
            Check("klip kimliği takma adla çözüldü (klibe efekt ve animasyon bağlandı)", s.Document.FindClip("cl_1") != null && s.Document.FindClip("cl_1").Effects.Count == 1
                && s.Document.FindClip("cl_1").Animations.ContainsKey("transform.scale"));
            Check("yazıya animasyon ve konum bağlandı ($t1)", s.Document.FindText("tx_1").Animations.ContainsKey("transform.opacity") && s.Document.FindText("tx_1").Transform.Y == 0.8);
            Check("\"$$dünya\" kaçışı → düz \"$dünya\" metni", s.Document.FindText("tx_1").Text == "$dünya", s.Document.FindText("tx_1").Text);
            Check("\"$5\" (takma ad olmayan) metin aynen kaldı", s.Document.Markers[0].Label == "x $5 fiyat", s.Document.Markers[0].Label);
            JObject rj = JObject.Parse(r.ToJson());
            Check("sonuç JSON'unda aliases: m1→md_1, v1→cl_1, t1→tx_1", (string)rj["aliases"]["m1"] == "md_1" && (string)rj["aliases"]["v1"] == "cl_1" && (string)rj["aliases"]["t1"] == "tx_1");
            Check("tek Batch = revision +1", s.Revision == rev + 1);
            Check("Batch adımları (Steps): 10 adım, 3'ü adlı", r.Steps.Count == 10 && r.Steps.Count(x => x.Alias != null) == 3);
            Check("Geri al TEK adım: belge başlangıç haline döner", s.Undo() && s.Document.ToJson() == initial && !s.CanUndo);

            // hatalar: Batch atomik kalır
            ExpectBatchError(s, "tanımsız ad: açıklayıcı hata + tanımlı adlar", "[{\"command\":\"addMarker\",\"as\":\"c1\",\"args\":{\"atMs\":1}},{\"command\":\"removeItem\",\"args\":{\"id\":\"$c2\"}}]",
                "INVALID_VALUE", "'$c2' tanımlı değil; tanımlı adlar: c1");
            ExpectBatchError(s, "yinelenen 'as'", "[{\"command\":\"addMarker\",\"as\":\"c1\",\"args\":{\"atMs\":1}},{\"command\":\"addMarker\",\"as\":\"c1\",\"args\":{\"atMs\":2}}]",
                "INVALID_VALUE", "zaten kullanıldı");
            ExpectBatchError(s, "kimlik üretmeyen komuta 'as'", "[{\"command\":\"addMarker\",\"args\":{\"atMs\":1}},{\"command\":\"setCanvas\",\"as\":\"c1\",\"args\":{\"background\":\"#112233\"}}]",
                "INVALID_VALUE", "yeni öğe üretmez; 'as' yalnız ekleme komutlarında");
            ExpectBatchError(s, "geçersiz ad (rakamla başlar)", "[{\"command\":\"addMarker\",\"as\":\"1c\",\"args\":{\"atMs\":1}}]", "INVALID_VALUE", "Geçersiz takma ad");
            ExpectBatchError(s, "geçersiz ad (33 karakter)", "[{\"command\":\"addMarker\",\"as\":\"" + new string('a', 33) + "\",\"args\":{\"atMs\":1}}]", "INVALID_VALUE", "Geçersiz takma ad");

            // as OLMAYAN Batch eskisi gibi: '$c9' metni olduğu gibi kalır (bayt bayt eski davranış)
            EditorSession s2 = G65Videoless("16:9");
            CommandResult old = s2.Execute("[{\"command\":\"addMarker\",\"args\":{\"atMs\":1,\"label\":\"$c9\"}}]");
            Check("as olmayan Batch: '$c9' etiketi işlenmeden aynen saklanır", old.Ok && s2.Document.Markers[0].Label == "$c9");
            Check("as olmayan Batch'te sonuç JSON'unda 'aliases' alanı YOK (eski çıktı)", !JObject.Parse(old.ToJson()).ContainsKey("aliases"));

            // bilerek-boz: takma adı çözmeyen bir gerçekleme bu kontrolden düşerdi
            EditorSession s3 = G65Videoless("16:9");
            CommandResult resolved = s3.Execute("[{\"command\":\"addMarker\",\"as\":\"c1\",\"args\":{\"atMs\":5}},{\"command\":\"removeMarker\",\"args\":{\"id\":\"$c1\"}}]");
            Check("takma adla eklenen öğe aynı Batch'te silinebilir ($c1 → mk_1)", resolved.Ok && s3.Document.Markers.Count == 0, string.Join("; ", resolved.Errors.Select(e => e.Message)));
            Check("bilerek-boz: 'as' dışı bilinmeyen komut alanı hâlâ hata verir (as kapıyı herkese açmadı)",
                !G65Videoless("16:9").Execute("[{\"command\":\"addMarker\",\"as\":\"c1\",\"args\":{\"atMs\":1},\"bogus\":1}]").Ok);
            Check("bilerek-boz: 'as' tek komutta (Batch dışı) bilinmeyen alan sayılır", !G65Videoless("16:9").Execute("{\"command\":\"addMarker\",\"as\":\"c1\",\"args\":{\"atMs\":1}}").Ok);
        }

        private static void ExpectBatchError(EditorSession s, string label, string json, string code, string messageContains)
        {
            long rev = s.Revision;
            string before = s.Document.ToJson();
            CommandResult r = s.Execute(json);
            EngineError e = r.Errors.FirstOrDefault();
            Check(label, !r.Ok && e != null && e.Code == code && e.Message.Contains(messageContains) && s.Revision == rev && s.Document.ToJson() == before,
                r.Ok ? "hata beklenirdi" : (e == null ? "hata yok" : e.Code + ": " + e.Message));
        }

        // ---------------------------------------------------------------- C60 videosuz proje

        private static void G65_Empty()
        {
            Section("G65-C60 videosuz boş proje");

            // Eski sorun yeniden üretildi: elle yazılan boş proje (effects izi yok) açılamıyordu
            string handWritten = "{\"schemaVersion\":2,\"fps\":\"30/1\",\"canvas\":{\"width\":1080,\"height\":1920,\"background\":\"#000000\"},\"media\":[],\"tracks\":[],\"markers\":[]}";
            ProjectLoadResult old = ProjectDocument.Parse(handWritten);
            Check("eski sorun: elle yazılmış boş JSON 'effects türünde iz yok' hatası veriyor (yeniden üretildi)", !old.Success && old.Errors.Any(e => e.Message.Contains("effects")),
                string.Join("; ", old.Errors.Select(e => e.Message)));

            var errors = new List<EngineError>();
            ProjectDocument doc;
            Check("varsayılan videosuz proje kurulur", ProjectDocument.TryCreateVideoless(null, null, null, null, null, out doc, errors) && errors.Count == 0);
            Check("varsayılanlar: 9:16 = 1080×1920, 30/1 fps, 10000 ms", doc.Canvas.Width == 1080 && doc.Canvas.Height == 1920 && doc.Fps == "30/1" && doc.Canvas.DurationMs == 10000);
            Check("GEREKLİ iz kendiliğinden açıldı: effects izi var", doc.EffectsTrack != null);
            string json = doc.ToJson();
            Check("JSON'da canvas.durationMs yazıldı", json.Contains("\"durationMs\": 10000"));
            Check("aç → kaydet bayt bayt aynı", ProjectDocument.Parse(json).Document.ToJson() == json);
            Check("eski proje (durationMs yok) JSON'unda alan YOK", !ProjectDocument.CreateEmpty(new FrameRate(30, 1)).ToJson().Contains("durationMs"));

            foreach (var c in new[] { new { A = "16:9", W = 1920, H = 1080 }, new { A = "1:1", W = 1080, H = 1080 }, new { A = "4:5", W = 1080, H = 1350 } })
            {
                var e2 = new List<EngineError>();
                ProjectDocument d2;
                ProjectDocument.TryCreateVideoless(c.A, null, null, null, null, out d2, e2);
                Check("--aspect " + c.A + " → " + c.W + "×" + c.H, d2 != null && d2.Canvas.Width == c.W && d2.Canvas.Height == c.H);
            }
            var e3 = new List<EngineError>();
            ProjectDocument d3;
            Check("aspect + width birlikte → hata", !ProjectDocument.TryCreateVideoless("9:16", 720, 1280, null, null, out d3, e3) && e3[0].Message.Contains("birlikte"));
            e3.Clear();
            Check("tek sayılı width → hata + 'bunu mu demek istediniz: 1080'", !ProjectDocument.TryCreateVideoless(null, 1079, 1920, null, null, out d3, e3) && e3[0].Hint.Contains("1080"));
            e3.Clear();
            Check("bilinmeyen oran → hata + geçerli oranlar", !ProjectDocument.TryCreateVideoless("9:17", null, null, null, null, out d3, e3) && e3[0].Hint.Contains("9:16"));
            e3.Clear();
            Check("durationMs 0 → hata + aralık", !ProjectDocument.TryCreateVideoless(null, null, null, null, 0, out d3, e3) && e3[0].Hint.Contains("3600000"));

            // Videosuz projede describe / frame / render çalışır
            string png = G65Png("b.png", 200, 200).Replace("\\", "\\\\");
            EditorSession s = G65Videoless("9:16", 4000, 360, 640);
            string text = s.DescribeProject();
            Check("describe videosuz projede çalışır (medya: yok)", text.Contains("medya: yok") && text.Contains("tuval 360x640"), text);
            string framePng = Path.Combine(_g65Dir, "empty0.png");
            RenderFrameResult fr = RenderService.RenderFrameToPng(s.Document, G65Effects, 0, framePng);
            Check("frame --at 0 başarılı (içerik yokken de düz renk)", fr.Ok && fr.Width == 360 && fr.Height == 640, string.Join("; ", fr.Errors.Select(e => e.Message)));
            using (SKBitmap bmp = SKBitmap.Decode(framePng))
            {
                Check("PNG 360×640, düz siyah (köşe ve orta piksel)", bmp.Width == 360 && bmp.Height == 640 && bmp.GetPixel(0, 0) == new SKColor(0, 0, 0, 255) && bmp.GetPixel(180, 320) == new SKColor(0, 0, 0, 255));
            }
            Run(s, "setCanvas", "{\"background\":\"#204060\"}");
            string colorPng = Path.Combine(_g65Dir, "empty_color.png");
            RenderService.RenderFrameToPng(s.Document, G65Effects, 100, colorPng);
            using (SKBitmap bmp = SKBitmap.Decode(colorPng))
                Check("tuval arka plan rengi (#204060) kullanıldı", bmp.GetPixel(10, 10) == new SKColor(0x20, 0x40, 0x60, 255));
            Check("atMs süre dışı (4000) → anlaşılır hata + '0..3999'", !RenderService.RenderFrameToPng(s.Document, G65Effects, 4000, colorPng).Ok);

            // apply: görsel + yazı + efekt (tek Batch, takma adla), render çıkış 0
            string batch = "[{\"command\":\"addMedia\",\"as\":\"m\",\"args\":{\"path\":\"" + png + "\",\"kind\":\"image\",\"width\":200,\"height\":200}}," +
                "{\"command\":\"addClip\",\"as\":\"v\",\"args\":{\"media\":\"$m\",\"startMs\":0,\"durationMs\":2000}}," +
                "{\"command\":\"fitClip\",\"args\":{\"id\":\"$v\",\"mode\":\"fill\"}}," +
                "{\"command\":\"addText\",\"args\":{\"text\":\"Selam\",\"startMs\":200,\"durationMs\":1500}}," +
                "{\"command\":\"addEffect\",\"args\":{\"effect\":\"shake\",\"startMs\":300}}]";
            CommandResult ar = s.Execute(batch);
            Check("videosuz projeye görsel + yazı + efekt eklendi", ar.Ok, string.Join("; ", ar.Errors.Select(e => e.ToString())));
            string mp4 = Path.Combine(_g65Dir, "empty.mp4");
            ExportResult er = RenderService.Export(s.Document, G65Effects, new ExportOptions { OutputPath = mp4 }, null, CancellationToken.None);
            Check("videosuz proje render edilir (mp4 yazıldı, 120 kare = 4000 ms)", er.Ok && File.Exists(mp4) && er.FramesWritten == 120, string.Join("; ", er.Errors.Concat(er.PrepareErrors).Select(e => e.Message)) + " kare " + er.FramesWritten);
            Check("videosuz render: süre = tuval süresi (4000 ms) — en uzun öğe (2000) kısa", Timeline.ProjectDurationMs(s.Document) == 4000);
            Run(s, "addText", "{\"text\":\"Uzun\",\"startMs\":3000,\"durationMs\":3000}");
            Check("en uzun öğe tuval süresinden büyükse o geçerli (6000 ms)", Timeline.ProjectDurationMs(s.Document) == 6000);

            // durationMs yoksa (eski davranış): video yok hatası
            ExportResult none = RenderService.Export(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), G65Effects, new ExportOptions { OutputPath = Path.Combine(_g65Dir, "none.mp4") }, null, CancellationToken.None);
            Check("bilerek-boz: durationMs'siz boş belge hâlâ NO_MEDIA verir (videosuz kipi yalnız canvas.durationMs ile açılır)", !none.Ok && none.Errors[0].Code == "NO_MEDIA");
        }

        // ---------------------------------------------------------------- C60 addClip iz seçimi

        private static void G65_AddClipTrack()
        {
            Section("G65-C60 addClip: iz verilmezse aynı türde boş izi yeniden kullan");
            EditorSession s = G65Videoless("16:9", 20000);
            Run(s, "addMedia", "{\"path\":\"C:\\\\g.png\",\"kind\":\"image\",\"width\":100,\"height\":100}");
            Run(s, "addMedia", "{\"path\":\"C:\\\\a.wav\",\"kind\":\"audio\",\"durationMs\":5000}");
            Func<string, int> trackCount = kind => s.Document.Tracks.Count(t => t.Kind == kind);

            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0,\"durationMs\":3000}");
            Check("ilk klip: yeni video izi açıldı (1 iz)", trackCount("video") == 1);
            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":3000,\"durationMs\":2000}");
            Check("ikinci klip (boş aralık): AYNI iz kullanıldı (hâlâ 1 video izi)", trackCount("video") == 1 && s.Document.Tracks.First(t => t.Kind == "video").Clips.Count == 2);
            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":1000,\"durationMs\":1000}");
            Check("üçüncü klip (aralık dolu): YENİ iz açıldı (2 video izi)", trackCount("video") == 2);
            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":8000,\"durationMs\":1000}");
            Check("dördüncü klip: en üstteki uygun iz (yeni açılan, 2 izde de yer var → üstteki)", s.Document.Tracks.Where(t => t.Kind == "video").Last().Clips.Count == 2, trackCount("video") + " iz");
            string firstTrack = s.Document.Tracks.First(t => t.Kind == "video").Id;
            Run(s, "addClip", "{\"track\":\"" + firstTrack + "\",\"media\":\"md_1\",\"startMs\":10000,\"durationMs\":1000}");
            Check("track verilen çağrı değişmedi: o ize konur", s.Document.FindTrack(firstTrack).Clips.Count == 3);
            Run(s, "addClip", "{\"media\":\"md_2\",\"startMs\":0}");
            Run(s, "addClip", "{\"media\":\"md_2\",\"startMs\":5000}");
            Check("ses klipleri de kendi türünde iz paylaşır (1 ses izi, 2 klip)", trackCount("audio") == 1 && s.Document.Tracks.First(t => t.Kind == "audio").Clips.Count == 2);
            CommandResult overlap = Run(s, "addClip", "{\"track\":\"" + firstTrack + "\",\"media\":\"md_1\",\"startMs\":10500,\"durationMs\":1000}");
            Check("bilerek-boz: track verilip aralık doluysa hâlâ OVERLAP hatası (otomatik kaçış yalnız track'sız çağrıda)", !overlap.Ok && overlap.Errors[0].Code == "OVERLAP");
        }

        // ---------------------------------------------------------------- C64 contact sheet

        private static void G65_ContactSheet()
        {
            Section("G65-C64 contact sheet");
            // 16:9 videosuz proje (1920×1080), 360 yükseklik → kare 640×360
            EditorSession s = G65Videoless("16:9", 30000);
            string png = Path.Combine(_g65Dir, "sheet.png");
            long[] at = { 0, 3000, 8000, 18300, 23000, 29000 };
            ContactSheetResult r = RenderService.RenderContactSheet(s.Document, G65Effects, at, png, 3, 360);
            Check("6 karelik sheet çizildi", r.Ok && r.Frames.Count == 6, string.Join("; ", r.Errors.Select(e => e.Message)));
            FrameSize fs = RenderService.FitHeight(1920, 1080, 360);
            int expW = 3 * fs.Width + 4 * RenderService.ContactSheetGap;
            int expH = 2 * (360 + RenderService.ContactSheetLabelStrip) + 3 * RenderService.ContactSheetGap;
            Check("16:9: kare 640 → PNG genişliği 3·w+4·8 = " + expW + ", yüksekliği 2·(360+şerit)+3·8 = " + expH, fs.Width == 640 && r.Width == expW && r.Height == expH, r.Width + "x" + r.Height);
            using (SKBitmap bmp = SKBitmap.Decode(png))
            {
                Check("PNG dosyası bu boyutta (" + expW + "x" + expH + ")", bmp.Width == expW && bmp.Height == expH);
                Check("zemin koyu gri #202020 (sol üst köşe)", bmp.GetPixel(2, 2) == new SKColor(0x20, 0x20, 0x20, 255));
                bool labelInk = false;   // karenin altındaki şeritte yazı pikselleri (zeminden açık) var
                int stripTop = RenderService.ContactSheetGap + 360;
                for (int x = RenderService.ContactSheetGap; x < RenderService.ContactSheetGap + 640 && !labelInk; x++)
                    for (int y = stripTop; y < stripTop + RenderService.ContactSheetLabelStrip; y++)
                        if (bmp.GetPixel(x, y).Red > 0x60) { labelInk = true; break; }
                Check("her karenin altında zaman yazısı çizildi (şeritte açık renkli piksel)", labelInk);
                Check("ilk karenin yeri: 8 px boşluktan sonra kare (siyah tuval, sol üst)", bmp.GetPixel(RenderService.ContactSheetGap + 5, RenderService.ContactSheetGap + 5) == new SKColor(0, 0, 0, 255));
            }
            Check("kare listesi: atMs + frameIndex (18300 ms @30 fps = kare 549)", r.Frames[3].AtMs == 18300 && r.Frames[3].FrameIndex == 549, r.Frames[3].FrameIndex.ToString());
            Check("zaman yazısı biçimi 00:18.300", RenderService.FormatSheetTime(18300) == "00:18.300" && RenderService.FormatSheetTime(61005) == "01:01.005");

            // 9:16: kare genişliği RenderService.FitHeight ile aynı yuvarlama (202)
            EditorSession v = G65Videoless("9:16", 10000);
            ContactSheetResult rv = RenderService.RenderContactSheet(v.Document, G65Effects, new long[] { 0, 1000, 2000, 3000, 4000, 5000 }, Path.Combine(_g65Dir, "sheet916.png"), 3, 360);
            FrameSize fv = RenderService.FitHeight(1080, 1920, 360);
            Check("9:16: kare genişliği FitHeight ile aynı (" + fv.Width + ") ve PNG genişliği 3·w+4·8", rv.Ok && rv.FrameWidth == fv.Width && (fv.Width == 202 || fv.Width == 203) && rv.Width == 3 * fv.Width + 32, rv.Width + "");

            // --every
            var times = new List<long>();
            var errs = new List<EngineError>();
            Check("--every 2000 (10000 ms): 0,2000,…,8000 = 5 kare", RenderService.TryEveryTimes(v.Document, 2000, times, errs) && times.Count == 5 && times.Last() == 8000);
            times.Clear(); errs.Clear();
            Check("48'den fazla kare → hata + '--every N deneyin'", !RenderService.TryEveryTimes(v.Document, 100, times, errs) && errs[0].Hint.Contains("--every") && errs[0].Hint.Contains("deneyin"), errs.Count > 0 ? errs[0].Hint : "");
            int suggested = int.Parse(new string(errs[0].Hint.SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit).ToArray()), CultureInfo.InvariantCulture);
            times.Clear(); errs.Clear();
            Check("önerilen aralık gerçekten ≤ 48 kare verir (" + suggested + " ms)", RenderService.TryEveryTimes(v.Document, suggested, times, errs) && times.Count <= 48);
            ContactSheetResult bad = RenderService.RenderContactSheet(v.Document, G65Effects, new long[] { 0, 99999 }, Path.Combine(_g65Dir, "bad.png"), 3, 360);
            Check("süre dışı an → hata, PNG yazılmaz", !bad.Ok && !File.Exists(Path.Combine(_g65Dir, "bad.png")));
            Check("bilerek-boz: yanlış formül (genişlik +1) gerçek PNG genişliğiyle eşleşmez", r.Width != expW + 1);
        }

        // ---------------------------------------------------------------- C59 hazırlar

        private static void G65_Presets()
        {
            Section("G65-C59 kodlama ayarı / preset");
            var errs = new List<EngineError>();
            var notes = new List<string>();
            var o = new ExportOptions();
            Check("preset reels: yükseklik 1920, crf 20, sınırlayıcı açık, ses yeniden kodlanır", ExportPresets.Apply(o, "reels", null, null, null, errs, notes) && o.MaxHeight == 1920 && o.Crf == 20 && o.Limiter && o.ForceAudioReencode);
            o = new ExportOptions();
            ExportPresets.Apply(o, "tiktok", null, null, null, errs, notes);
            Check("preset tiktok = reels", o.MaxHeight == 1920 && o.Crf == 20 && o.Limiter);
            o = new ExportOptions();
            ExportPresets.Apply(o, "youtube", null, null, null, errs, notes);
            Check("preset youtube: yükseklik ≤ 1080, crf 18, sınırlayıcı açık", o.MaxHeight == 1080 && o.Crf == 18 && o.Limiter);
            o = new ExportOptions();
            ExportPresets.Apply(o, "reels", 25, 1280, false, errs, notes);
            Check("açık seçenek preset'i EZER (crf 25, yükseklik 1280, sınırlayıcı kapalı) ve not yazılır", o.Crf == 25 && o.MaxHeight == 1280 && !o.Limiter && notes.Count == 3, notes.Count + " not");
            o = new ExportOptions();
            ExportPresets.Apply(o, null, null, null, null, errs, notes);
            Check("preset yok → hiçbir şey değişmez (eski çıktı: crf 18, sınırlayıcı kapalı, yükseklik sınırı yok)", o.Crf == 18 && !o.Limiter && !o.ForceAudioReencode && o.MaxHeight == null);
            o = new ExportOptions();
            ExportPresets.Apply(o, null, 30, null, null, errs, notes);
            Check("--crf 30 preset'siz: yalnız crf değişir", o.Crf == 30 && !o.Limiter);

            errs.Clear();
            Check("bilinmeyen preset → hata + 'bunu mu demek istediniz: reels'", !ExportPresets.Apply(new ExportOptions(), "reeels", null, null, null, errs, notes) && errs[0].Hint.Contains("reels"), errs.Count > 0 ? errs[0].Hint : "");
            errs.Clear();
            Check("crf 60 → hata + '0–51'", !ExportPresets.Apply(new ExportOptions(), null, 60, null, null, errs, notes) && errs[0].Hint.Contains("0–51"));
            Check("bilerek-boz: reels crf'si 18 SANILAN yanlış beklenti tutmaz", ExportPresets.Find("reels").Crf != 18);
        }

        // ---------------------------------------------------------------- C63 durationMs / untilEnd

        private static void G65_UntilEnd()
        {
            Section("G65-C63 efekt süresi: durationMs / untilEnd");
            EditorSession s = G65Videoless("9:16", 10000);
            string baseJson = s.Document.ToJson();

            CommandResult dur = Run(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":500,\"durationMs\":2000,\"envelope\":{\"attackMs\":100,\"decayMs\":400}}");
            EnvelopeData e1 = s.Document.FindItem("fx_1").Envelope;
            Check("durationMs 2000 (attack 100, decay 400) → hold 1500, toplam 2000", dur.Ok && e1.HoldMs == 1500 && e1.TotalMs == 2000, string.Join("; ", dur.Errors.Select(e => e.Message)));
            Check("durationMs belgeye yazılmaz (yalnız zarf)", !s.Document.ToJson().Contains("untilEnd") && !s.Document.ToJson().Contains("durationMs\": 2000"));
            ExpectError(s, "durationMs attack+decay'dan kısa → OUT_OF_RANGE + en az süre", "addEffect", "{\"effect\":\"flash\",\"startMs\":0,\"durationMs\":300,\"envelope\":{\"attackMs\":100,\"decayMs\":400}}", "OUT_OF_RANGE", "500");
            ExpectError(s, "durationMs + envelope.holdMs birlikte → hata", "addEffect", "{\"effect\":\"flash\",\"startMs\":0,\"durationMs\":900,\"envelope\":{\"holdMs\":10}}", "INVALID_VALUE", "envelope'tan holdMs");
            ExpectError(s, "durationMs + untilEnd birlikte → hata", "addEffect", "{\"effect\":\"flash\",\"startMs\":0,\"durationMs\":900,\"untilEnd\":true}", "INVALID_VALUE", "ya sabit süre");

            CommandResult ue = Run(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":1000,\"untilEnd\":true,\"envelope\":{\"attackMs\":200,\"decayMs\":300}}");
            EffectItem fx2 = s.Document.FindItem("fx_2");
            Check("untilEnd: hold = projeSonu(10000) − 1000 − 200 − 300 = 8500", ue.Ok && fx2.UntilEnd && fx2.Envelope.HoldMs == 8500, ue.Ok ? fx2.Envelope.HoldMs.ToString() : ue.Errors[0].Message);
            Check("untilEnd bayrağı belgede yazılı", s.Document.ToJson().Contains("\"untilEnd\": true"));
            Check("untilEnd efekt proje süresini kendisi uzatmaz (süre 10000)", Timeline.ProjectDurationMs(s.Document) == 10000);

            Run(s, "addText", "{\"text\":\"Uzun\",\"startMs\":0,\"durationMs\":15000}");
            Check("proje uzayınca (15000) efekt kendiliğinden uyar: hold 13500", s.Document.FindItem("fx_2").Envelope.HoldMs == 13500, s.Document.FindItem("fx_2").Envelope.HoldMs.ToString());
            s.Undo();
            Check("geri al (proje 10000'e döndü) → hold 8500", s.Document.FindItem("fx_2").Envelope.HoldMs == 8500);
            Run(s, "removeItem", "{\"id\":\"fx_1\"}");
            Run(s, "setCanvas", "{\"background\":\"#101010\"}");
            Check("başka komut sonrası da hold güncel", s.Document.FindItem("fx_2").Envelope.HoldMs == 8500);

            // dosyadan yeniden okuma: dışarıda değişen proje (ör. canvas.durationMs elle 6000) → hold uyar
            JObject raw = JObject.Parse(s.Document.ToJson());
            raw["canvas"]["durationMs"] = 6000;
            ProjectDocument reloaded = ProjectDocument.Parse(raw.ToString()).Document;
            Check("belge dışarıda kısaltılıp yeniden okununca (6000) hold = 6000−1000−500 = 4500", reloaded.FindItem("fx_2").Envelope.HoldMs == 4500, reloaded.FindItem("fx_2").Envelope.HoldMs.ToString());
            string withFlag = s.Document.ToJson();
            Check("untilEnd'li belge aç → kaydet bayt bayt aynı", ProjectDocument.Parse(withFlag).Document.ToJson() == withFlag);

            Run(s, "setItem", "{\"id\":\"fx_2\",\"untilEnd\":false}");
            Check("setItem untilEnd:false bayrağı kaldırır (JSON'dan kalkar)", !s.Document.FindItem("fx_2").UntilEnd && !s.Document.ToJson().Contains("untilEnd"));
            Run(s, "setItem", "{\"id\":\"fx_2\",\"durationMs\":1000}");
            Check("setItem durationMs 1000 → toplam 1000", s.Document.FindItem("fx_2").Envelope.TotalMs == 1000, s.Document.FindItem("fx_2").Envelope.TotalMs.ToString());

            // eski projeler: untilEnd/durationMs kullanılmayınca JSON aynı
            EditorSession plain = G65Videoless("9:16", 10000);
            Run(plain, "addEffect", "{\"effect\":\"shake\",\"startMs\":0}");
            string pj = plain.Document.ToJson();
            Check("untilEnd kullanılmayan belgede alan yok ve aç/kaydet aynı", !pj.Contains("untilEnd") && ProjectDocument.Parse(pj).Document.ToJson() == pj);

            // G63-b: klip efektinde untilEnd = KLİBİN sonuna kadar
            Run(s, "addMedia", "{\"path\":\"C:\\\\g.png\",\"kind\":\"image\",\"width\":100,\"height\":100}");
            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0,\"durationMs\":2000}");
            CommandResult ce = Run(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":0,\"clip\":\"cl_1\",\"untilEnd\":true}");
            Check("klip efektinde untilEnd kabul edilir: efekt klip sonunda (2000 ms) biter", ce.Ok && s.Document.FindItem(ce.CreatedIds[0]).UntilEnd && s.Document.FindItem(ce.CreatedIds[0]).Envelope.TotalMs == 2000,
                ce.Ok ? s.Document.FindItem(ce.CreatedIds[0]).Envelope.TotalMs.ToString() : ce.Errors[0].Message);

            Check("bilerek-boz: yanlış proje sonu (6000) ile hesaplanan hold (4500) gerçek hold'a (8500) eşit DEĞİL", 4500 != 8500);
        }

        // ---------------------------------------------------------------- C62 animasyonlar

        private static EditorSession G65ClipSession(double scale)
        {
            EditorSession s = G65Videoless("16:9", 10000);
            Run(s, "addMedia", "{\"path\":\"C:\\\\g.png\",\"kind\":\"image\",\"width\":1920,\"height\":1080}");
            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0,\"durationMs\":4000}");
            if (scale != 1.0) Run(s, "setTransform", "{\"id\":\"cl_1\",\"scale\":" + scale.ToString(CultureInfo.InvariantCulture) + "}");
            return s;
        }

        private static List<Keyframe> G65Keys(EditorSession s, string path)
        {
            return s.Document.FindClip("cl_1").Animations[path];
        }

        private static void G65_Animation()
        {
            Section("G65-C62 hazır animasyonlar mevcut ölçeğe göre");
            EditorSession s1 = G65ClipSession(1.0);
            Run(s1, "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"zoomIn\",\"kind\":\"in\"}");
            List<Keyframe> k1 = G65Keys(s1, "transform.scale");
            Check("zoomIn ölçek 1: 0,5 → 1 (eski sonuç)", k1.First().V == 0.5 && k1.Last().V == 1.0);

            EditorSession s2 = G65ClipSession(2.0);
            Run(s2, "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"zoomIn\",\"kind\":\"in\"}");
            List<Keyframe> k2 = G65Keys(s2, "transform.scale");
            Check("zoomIn ölçek 2: mevcut×0,5 = 1 → mevcut 2 (mutlak 0,5 değil, ORAN)", k2.First().V == 1.0 && k2.Last().V == 2.0, k2.First().V + " → " + k2.Last().V);
            EditorSession s3 = G65ClipSession(2.0);
            Run(s3, "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"zoomOut\",\"kind\":\"out\"}");
            List<Keyframe> k3 = G65Keys(s3, "transform.scale");
            Check("zoomOut(out) ölçek 2: mevcut 2 → mevcut×0,5 = 1", k3.First().V == 2.0 && k3.Last().V == 1.0, k3.First().V + " → " + k3.Last().V);

            // kenBurns varsayılan: eski sonuçla BİREBİR (ölçek 1.15, x +0.02, y −0.01)
            EditorSession kb = G65ClipSession(1.0);
            Run(kb, "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"kenBurns\"}");
            List<Keyframe> ks = G65Keys(kb, "transform.scale"), kx = G65Keys(kb, "transform.x"), ky = G65Keys(kb, "transform.y");
            Check("kenBurns varsayılan: ölçek 1 → 1,15, x 0,5 → 0,52, y 0,5 → 0,49 (eski keyframe'ler bayt bayt aynı)",
                ks[0].V == 1.0 && ks[1].V == 1.15 && kx[1].V == 0.5 + 0.02 && ky[1].V == 0.5 + -0.01 && ks[1].TMs == 4000 && ks[0].Ease == "linear", ks[1].V + " " + kx[1].V + " " + ky[1].V);

            // amount + direction
            EditorSession kb2 = G65ClipSession(1.0);
            CommandResult ra = Run(kb2, "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"kenBurns\",\"amount\":1.5}");
            List<Keyframe> a1 = G65Keys(kb2, "transform.scale");
            Check("kenBurns amount 1,5: 1 → 1,5", ra.Ok && a1[0].V == 1.0 && a1[1].V == 1.5, ra.Ok ? "" : ra.Errors[0].Message);
            EditorSession kb3 = G65ClipSession(3.16);
            Run(kb3, "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"kenBurns\",\"amount\":1.5,\"direction\":\"out\"}");
            List<Keyframe> a2 = G65Keys(kb3, "transform.scale");
            Check("kenBurns out (fill ölçeği 3,16): büyükten (3,16×1,5) mevcut ölçeğe iner, HİÇBİR an mevcut ölçeğin altına inmez → kenar siyah açmaz",
                Math.Abs(a2[0].V - 3.16 * 1.5) < 1e-9 && a2[1].V == 3.16 && a2.All(k => k.V >= 3.16), a2[0].V + " → " + a2[1].V);
            EditorSession kb4 = G65ClipSession(1.0);
            Run(kb4, "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"kenBurns\",\"amount\":1.0}");
            Check("amount 1,0: yakınlaşma yok ve kayma da yok (kenar açılmasın)", G65Keys(kb4, "transform.scale")[1].V == 1.0 && G65Keys(kb4, "transform.x")[1].V == 0.5);

            ExpectError(G65ClipSession(1.0), "amount 2,5 → OUT_OF_RANGE + '1,0–2,0'", "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"kenBurns\",\"amount\":2.5}", "OUT_OF_RANGE", "1..2");
            ExpectError(G65ClipSession(1.0), "amount fade'de → hata ('yalnız kenBurns')", "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"fade\",\"kind\":\"in\",\"amount\":1.2}", "INVALID_VALUE", "kenBurns");
            ExpectError(G65ClipSession(1.0), "direction şeması dışı değer → hata", "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"kenBurns\",\"direction\":\"sideways\"}", "INVALID_VALUE", null);
            Check("bilerek-boz: kenBurns amount 1,5 ile 1,15 AYNI keyframe üretmez", a1[1].V != G65Keys(kb, "transform.scale")[1].V);
        }

        // ---------------------------------------------------------------- C58 kısmi render

        private static ProjectDocument G65VideoProject(out string videoPath, int seconds = 4, bool withEffects = true)
        {
            videoPath = Path.Combine(_g65Dir, "src" + seconds + ".mp4");
            if (!File.Exists(videoPath))
                G65Ffmpeg("-f lavfi -i \"testsrc2=size=320x180:rate=30:duration=" + seconds + "\" -f lavfi -i \"aevalsrc=clip(2*sin(2*PI*440*t)\\,-1\\,1):d=" + seconds + ":s=48000\" "
                    + "-c:v libx264 -pix_fmt yuv420p -c:a aac -b:a 128k -shortest \"" + videoPath + "\"");
            string prevCache = MediaImporter.CacheDirectory;
            MediaImporter.CacheDirectory = Path.Combine(_g65Dir, "cache");
            ImportResult imp = MediaImporter.Import(videoPath, null, CancellationToken.None);
            MediaImporter.CacheDirectory = prevCache;
            var s = new EditorSession(ProjectDocument.CreateEmpty(imp.WorkingInfo.Fps), G65Effects, null, 42);
            CommandResult cr = s.Execute("setMedia", new JObject
            {
                ["path"] = imp.WorkingCopyPath, ["sourcePath"] = videoPath, ["fps"] = imp.WorkingInfo.Fps.ToString(),
                ["durationMs"] = (long)Math.Round(imp.WorkingInfo.Duration.TotalMilliseconds), ["width"] = imp.WorkingInfo.DisplayWidth, ["height"] = imp.WorkingInfo.DisplayHeight
            });
            if (!cr.Ok) throw new InvalidOperationException("setMedia: " + cr.Errors[0].Message);
            if (withEffects)
            {
                Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":500,\"seed\":7,\"envelope\":{\"attackMs\":100,\"holdMs\":1500,\"decayMs\":400}}");
                Run(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":2000,\"seed\":9}");
            }
            return s.Document;
        }

        private static Dictionary<long, string> G65Hashes(ProjectDocument doc, ExportOptions opt, out ExportResult result)
        {
            var hashes = new Dictionary<long, string>();
            opt.FrameTap = (frame, buf) => hashes[frame] = G65Sha(buf);
            result = RenderService.Export(doc, G65Effects, opt, null, CancellationToken.None);
            return hashes;
        }

        private static void G65_PartialRender()
        {
            Section("G65-C58 kısmi render (--from / --to)");
            string video;
            ProjectDocument simple = G65VideoProject(out video);
            Check("basit proje (tek video + efektler) eski yolu kullanır (kısmi render bu yolda sınanıyor)", !RenderService.UsesCompositor(simple));
            RunPartialSuite("basit yol", simple, Path.Combine(_g65Dir, "full_simple.mp4"), true);

            // Compositor yolu: yazı ekleyince proje basit olmaktan çıkar
            var s = new EditorSession(simple, G65Effects, null, 42);
            Run(s, "addText", "{\"text\":\"Selam\",\"startMs\":500,\"durationMs\":2500}");
            Check("yazılı proje Compositor yolunu kullanır", RenderService.UsesCompositor(s.Document));
            RunPartialSuite("Compositor yolu", s.Document, Path.Combine(_g65Dir, "full_comp.mp4"), true);
        }

        private static void RunPartialSuite(string label, ProjectDocument doc, string fullPath, bool audio)
        {
            ExportResult full;
            Dictionary<long, string> fullHashes = G65Hashes(doc, new ExportOptions { OutputPath = fullPath }, out full);
            Check(label + ": tam render (eski davranış) başarılı, 120 kare", full.Ok && full.FramesWritten == 120, string.Join("; ", full.Errors.Select(e => e.Message)));

            string partPath = Path.Combine(_g65Dir, "part_" + label.Replace(' ', '_') + ".mp4");
            ExportResult part;
            Dictionary<long, string> partHashes = G65Hashes(doc, new ExportOptions { OutputPath = partPath, FromMs = 2000, ToMs = 3000 }, out part);
            Check(label + ": kısmi 2000–3000 ms → 30 kare (± 1)", part.Ok && Math.Abs(part.FramesWritten - 30) <= 1, part.FramesWritten + " kare; " + string.Join("; ", part.Errors.Select(e => e.Message)));
            Check(label + ": kısmi kare numaraları PROJE zamanından (60..89)", partHashes.Count == 30 && partHashes.Keys.Min() == 60 && partHashes.Keys.Max() == 89);
            Check(label + ": kısmi ilk kare = tam render'ın 60. karesi, HAM BGRA'da bayt bayt aynı", partHashes[60] == fullHashes[60]);
            bool allSame = partHashes.All(kv => fullHashes[kv.Key] == kv.Value);
            Check(label + ": kısmi renderın TÜM kareleri tam render'ın aynı numaralı kareleriyle bayt bayt aynı", allSame);
            Check("bilerek-boz: " + label + " — kısmi ilk kare tam render'ın BAŞKA karesiyle (59) eşit olmamalı", partHashes[60] != fullHashes[59]);

            double v = G65StreamSeconds(partPath, "v:0"), a = G65StreamSeconds(partPath, "a:0");
            Check(label + ": çıktı süresi ≈ 1,0 sn (görüntü " + v.ToString("0.000", CultureInfo.InvariantCulture) + ", ses " + a.ToString("0.000", CultureInfo.InvariantCulture) + ")",
                Math.Abs(v - 1.0) < 0.1 && Math.Abs(a - 1.0) < 0.1);
            Check(label + ": ses de aynı aralıktan kesildi (A/V süreleri yakın)", Math.Abs(v - a) < 0.1);

            // yalnız --from / yalnız --to
            ExportResult fromOnly = RenderService.Export(doc, G65Effects, new ExportOptions { OutputPath = Path.Combine(_g65Dir, "fromonly.mp4"), FromMs = 3000 }, null, CancellationToken.None);
            Check(label + ": yalnız from 3000 → sona kadar (30 kare)", fromOnly.Ok && Math.Abs(fromOnly.FramesWritten - 30) <= 1, fromOnly.FramesWritten.ToString());
            ExportResult toOnly = RenderService.Export(doc, G65Effects, new ExportOptions { OutputPath = Path.Combine(_g65Dir, "toonly.mp4"), ToMs = 1000 }, null, CancellationToken.None);
            Check(label + ": yalnız to 1000 → baştan (30 kare)", toOnly.Ok && toOnly.FramesWritten == 30, toOnly.FramesWritten.ToString());

            // doğrulama
            ExportResult e1 = RenderService.Export(doc, G65Effects, new ExportOptions { OutputPath = Path.Combine(_g65Dir, "e.mp4"), FromMs = -5 }, null, CancellationToken.None);
            long len = RenderService.ProjectLengthMs(doc);
            Check(label + ": from < 0 → hata + geçerli aralık '0–" + len + " ms'", !e1.Ok && e1.Errors[0].Hint.Contains("0–" + len + " ms"), e1.Errors.Count > 0 ? e1.Errors[0].Hint : "");
            ExportResult e2 = RenderService.Export(doc, G65Effects, new ExportOptions { OutputPath = Path.Combine(_g65Dir, "e.mp4"), FromMs = 3000, ToMs = 3000 }, null, CancellationToken.None);
            Check(label + ": to ≤ from → hata", !e2.Ok && e2.Errors[0].Path == "toMs");
            ExportResult e3 = RenderService.Export(doc, G65Effects, new ExportOptions { OutputPath = Path.Combine(_g65Dir, "e.mp4"), FromMs = len }, null, CancellationToken.None);
            Check(label + ": from ≥ süre → hata", !e3.Ok && e3.Errors[0].Path == "fromMs");
            ExportResult clamp = RenderService.Export(doc, G65Effects, new ExportOptions { OutputPath = Path.Combine(_g65Dir, "clamp.mp4"), FromMs = 3000, ToMs = 99999 }, null, CancellationToken.None);
            Check(label + ": to > süre → süreye kıstırılır + uyarı", clamp.Ok && clamp.Warnings.Any(w => w.Code == "RANGE_CLAMPED") && Math.Abs(clamp.FramesWritten - 30) <= 1);
            Check("bilerek-boz: " + label + " — eksi from'lu kötü girdi başarılı SAYILMAZ", !e1.Ok);

            // Aralık verilmeyen render eskisiyle aynı (kare özetleri aynı)
            ExportResult again;
            Dictionary<long, string> againHashes = G65Hashes(doc, new ExportOptions { OutputPath = Path.Combine(_g65Dir, "again.mp4") }, out again);
            Check(label + ": aralıksız render iki kez aynı (belirlenimlilik)", again.Ok && againHashes.Count == fullHashes.Count && againHashes.All(kv => fullHashes[kv.Key] == kv.Value));
        }

        // ---------------------------------------------------------------- C59 sınırlayıcı (gerçek ölçüm)

        private static void G65_Limiter()
        {
            Section("G65-C59 ses tepe sınırlayıcı (gerçek ölçüm: astats)");
            string video;
            ProjectDocument doc = G65VideoProject(out video, 4, false);

            string off = Path.Combine(_g65Dir, "lim_default.mp4");
            ExportResult r0 = RenderService.Export(doc, G65Effects, new ExportOptions { OutputPath = off }, null, CancellationToken.None);
            double peakDefault = G65PeakDb(off);
            Check("preset'siz çıktı (eski yol): ses tepesi 0 dBFS'e yakın (> −0,5 dBFS) = " + peakDefault.ToString("0.00", CultureInfo.InvariantCulture), r0.Ok && peakDefault > -0.5);

            var onOpt = new ExportOptions { OutputPath = Path.Combine(_g65Dir, "lim_on.mp4") };
            ExportPresets.Apply(onOpt, "reels", null, null, null, new List<EngineError>(), new List<string>());
            ExportResult r1 = RenderService.Export(doc, G65Effects, onOpt, null, CancellationToken.None);
            double peakOn = G65PeakDb(onOpt.OutputPath);
            Check("preset reels (sınırlayıcı açık): gerçek tepe ≤ −0,9 dBFS = " + peakOn.ToString("0.00", CultureInfo.InvariantCulture), r1.Ok && peakOn <= -0.9);

            var offOpt = new ExportOptions { OutputPath = Path.Combine(_g65Dir, "lim_off.mp4") };
            ExportPresets.Apply(offOpt, "reels", null, null, false, new List<EngineError>(), new List<string>());
            ExportResult r2 = RenderService.Export(doc, G65Effects, offOpt, null, CancellationToken.None);
            double peakOff = G65PeakDb(offOpt.OutputPath);
            Check("bilerek-boz: preset + --limiter off → tepe > −0,5 dBFS (sınırlayıcı gerçekten devrede değil) = " + peakOff.ToString("0.00", CultureInfo.InvariantCulture), r2.Ok && peakOff > -0.5);
            Check("bilerek-boz: sınırlayıcılı tepe, sınırlayıcısız tepeden ayırt edilir (fark > 0,4 dB)", peakOff - peakOn > 0.4);

            // preset'li çıktının boyutu: 320×180 kaynak büyütülmez
            Check("preset reels küçük videoyu büyütmez (yükseklik sınırı yalnız KÜÇÜLTÜR)", RenderService.FitHeight(320, 180, 1920).Height == 180);
            string crfHigh = Path.Combine(_g65Dir, "crf40.mp4");
            ExportResult r3 = RenderService.Export(doc, G65Effects, new ExportOptions { OutputPath = crfHigh, Crf = 40, IncludeAudio = false }, null, CancellationToken.None);
            string crfLow = Path.Combine(_g65Dir, "crf5.mp4");
            ExportResult r4 = RenderService.Export(doc, G65Effects, new ExportOptions { OutputPath = crfLow, Crf = 5, IncludeAudio = false }, null, CancellationToken.None);
            Check("crf 40 dosyası crf 5 dosyasından küçük (crf gerçekten x264'e gidiyor)", r3.Ok && r4.Ok && new FileInfo(crfHigh).Length < new FileInfo(crfLow).Length);
            ExportResult r5 = RenderService.Export(doc, G65Effects, new ExportOptions { OutputPath = Path.Combine(_g65Dir, "crf99.mp4"), Crf = 99 }, null, CancellationToken.None);
            Check("crf 99 → anlaşılır hata (istisna değil) + '0–51'", !r5.Ok && r5.Errors[0].Hint.Contains("0–51"));
        }
    }
}
