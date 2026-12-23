using System;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace EngineSandbox
{
    // G83: addMedia sequence/fps komutu, MediaRef hasAlpha + sequence alanları (JSON), eski projeler aynı kalır.
    // Piksel/dönüştürme testleri VideoSandbox ve RenderSandbox'ta.
    internal static partial class Program
    {
        private static void G83Png(string path, int w, int h, byte alpha)
        {
            using (var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul))
            {
                bmp.Erase(new SKColor(255, 0, 0, alpha));
                using (var data = bmp.Encode(SKEncodedImageFormat.Png, 100))
                using (var fs = File.Create(path)) data.SaveTo(fs);
            }
        }

        private static string G83Seq(string root, string name, params int[] numbers)
        {
            string dir = Path.Combine(root, name);
            Directory.CreateDirectory(dir);
            foreach (int n in numbers) G83Png(Path.Combine(dir, "kare_" + n.ToString("0000") + ".png"), 64, 36, 128);
            return dir;
        }

        private static string G83Args(string path, string extra)
        {
            return "{\"path\":\"" + path.Replace("\\", "\\\\") + "\"" + extra + "}";
        }

        private static void T_G83()
        {
            Section("G83) PNG dizisi komutu, hasAlpha / sequence alanları");
            string root = Path.Combine(_outDir, "G83");
            Directory.CreateDirectory(root);
            string previousCache = MediaImporter.CacheDirectory;
            MediaImporter.CacheDirectory = Path.Combine(root, "cache");
            try { G83Commands(root); }
            finally { MediaImporter.CacheDirectory = previousCache; }
        }

        private static void G83Commands(string root)
        {
            string dir = G83Seq(root, "dizi", Enumerable.Range(1, 15).ToArray());
            string first = Path.Combine(dir, "kare_0001.png"), seventh = Path.Combine(dir, "kare_0007.png");

            EditorSession s = NewSession();
            string empty = s.Document.ToJson();
            CommandResult r = Run(s, "addMedia", G83Args(seventh, ",\"sequence\":true"));
            MediaRef m = r.Ok ? s.Document.FindMedia(r.CreatedIds[0]) : null;
            Check("addMedia sequence: true (dizinin 7. karesi verildi, fps yok → 30): video medyası, alfalı kopya, 500 ms, 64x36, ses yok",
                m != null && m.Kind == MediaRef.VideoKind && m.HasAlpha && m.SequenceFps == "30/1" && m.DurationMs == 500 && m.Width == 64 && m.Height == 36 && m.HasAudio == false
                && MediaImporter.IsAlphaWorkingCopy(m.Path) && File.Exists(m.Path) && m.SourcePath == first, r.Ok ? m.Path + " " + m.DurationMs : r.Errors[0].ToString());
            CommandResult clip = Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0}");
            Check("dizi medyası klip olarak konur", clip.Ok, clip.Ok ? null : clip.Errors[0].ToString());

            string json = s.Document.ToJson();
            JObject mo = (JObject)((JArray)JObject.Parse(json)["media"])[0];
            Check("JSON: \"hasAlpha\": true ve \"sequence\": {\"fps\": \"30/1\"} yazılır", (bool?)mo["hasAlpha"] == true && (string)mo["sequence"]?["fps"] == "30/1", mo.ToString());
            ProjectLoadResult back = ProjectDocument.Parse(json);
            Check("JSON gidiş-dönüş: alanlar korunur, bayt bayt aynı", back.Success && back.Document.MediaPool[0].HasAlpha && back.Document.MediaPool[0].SequenceFps == "30/1" && back.Document.ToJson() == json);
            s.Undo();
            s.Undo();
            Check("geri al: dizi medyası havuzdan çıkar, belge başlangıçtaki gibi", s.Document.MediaPool.Count == 0 && s.Document.ToJson() == empty);

            r = Run(s, "addMedia", G83Args(first, ",\"sequence\":true,\"fps\":\"30000/1001\""));
            Check("fps \"30000/1001\" kesir olarak saklanır", r.Ok && s.Document.MediaPool.Last().SequenceFps == "30000/1001", r.Ok ? s.Document.MediaPool.Last().SequenceFps : r.Errors[0].ToString());
            r = Run(s, "addMedia", G83Args(first, ",\"sequence\":true,\"fps\":12.5"));
            Check("fps sayı (12.5) kabul edilir: 15 kare = 1200 ms", r.Ok && s.Document.MediaPool.Last().SequenceFps == "25/2" && s.Document.MediaPool.Last().DurationMs == 1200,
                r.Ok ? s.Document.MediaPool.Last().SequenceFps + " " + s.Document.MediaPool.Last().DurationMs : r.Errors[0].ToString());

            string gap = G83Seq(root, "delik", 1, 2, 3, 4, 6);
            r = Run(s, "addMedia", G83Args(Path.Combine(gap, "kare_0001.png"), ",\"sequence\":true"));
            Check("delikli dizi: komut başarılı, uyarı 'kare_0005 eksik'", r.Ok && r.Warnings.Any(w => w.Contains("kare_0001–kare_0004 alındı; kare_0005 eksik")), string.Join(" ", r.Warnings));

            // Hatalar (belge değişmez)
            ExpectError(s, "fps 'sequence' olmadan verilemez", "addMedia", G83Args(first, ",\"fps\":30"), ErrorCodes.InvalidValue, "sequence");
            ExpectError(s, "fps 0 reddedilir, örnek değer söylenir", "addMedia", G83Args(first, ",\"sequence\":true,\"fps\":0"), ErrorCodes.InvalidValue, "30000/1001", "fps");
            ExpectError(s, "fps metin değilse reddedilir", "addMedia", G83Args(first, ",\"sequence\":true,\"fps\":\"hızlı\""), ErrorCodes.InvalidValue, "30", "fps");
            ExpectError(s, "dizide durationMs verilmez", "addMedia", G83Args(first, ",\"sequence\":true,\"durationMs\":1000"), ErrorCodes.InvalidValue, "kare_0001.png");
            ExpectError(s, "PNG olmayan dosyada sequence reddedilir", "addMedia", G83Args(Path.Combine(root, "x.mp4"), ",\"sequence\":true"), ErrorCodes.InvalidValue, "sequence");
            ExpectError(s, "olmayan dosya", "addMedia", G83Args(Path.Combine(dir, "kare_9999.png"), ",\"sequence\":true"), ErrorCodes.NotFound, "kare_0001.png");

            string single = Path.Combine(root, "tek.png");
            G83Png(single, 64, 36, 128);
            r = Run(s, "addMedia", G83Args(single, ",\"sequence\":true"));
            Check("dizi olmayan PNG: anlaşılır hata (neden + nasıl)", !r.Ok && r.Errors[0].Code == ErrorCodes.MediaDecodeFailed && r.Errors[0].Message.Contains("bir PNG dizisinin parçası değil")
                && r.Errors[0].Message.Contains("kare_0001.png"), r.Ok ? "hata beklenirdi" : r.Errors[0].ToString());

            string sizes = G83Seq(root, "boyut", 1, 2);
            G83Png(Path.Combine(sizes, "kare_0003.png"), 32, 36, 255);
            r = Run(s, "addMedia", G83Args(Path.Combine(sizes, "kare_0001.png"), ",\"sequence\":true"));
            Check("farklı boyutlu kare: hata dosyayı ve beklenen boyutu söyler", !r.Ok && r.Errors[0].Message.Contains("kare_0003.png") && r.Errors[0].Message.Contains("beklenen 64x36"),
                r.Ok ? "hata beklenirdi" : r.Errors[0].ToString());

            // Tek PNG eskisi gibi görüntü medyası; alfasız medyada yeni alanlar hiç yazılmaz
            EditorSession plain = NewSession();
            Run(plain, "setMedia", "{\"path\":\"C:\\\\videolar\\\\klip.mp4\",\"fps\":\"30/1\",\"durationMs\":1000,\"width\":1280,\"height\":720}");
            r = Run(plain, "addMedia", G83Args(single, ",\"width\":64,\"height\":36"));
            string plainJson = plain.Document.ToJson();
            Check("alfasız video + tek PNG: JSON'da 'hasAlpha' ve 'sequence' yok (eski projeler bayt bayt aynı)", !plainJson.Contains("hasAlpha") && !plainJson.Contains("\"sequence\"")
                && r.Ok && plain.Document.MediaPool.Last().Kind == MediaRef.ImageKind, r.Ok ? plainJson : r.Errors[0].ToString());
            ProjectLoadResult old = ProjectDocument.Parse(plainJson);
            Check("bu alanları olmayan proje açılır: hasAlpha=false, sequence yok", old.Success && old.Document.MediaPool.All(x => !x.HasAlpha && x.SequenceFps == null) && old.Document.ToJson() == plainJson);
            JObject broken = JObject.Parse(json);
            ((JArray)broken["media"])[0]["sequence"] = new JObject { ["fps"] = "abc" };
            ProjectLoadResult bad = ProjectDocument.Parse(broken.ToString());
            Check("bozuk 'sequence.fps' anlaşılır hata verir", !bad.Success && bad.Errors.Any(e => e.Path != null && e.Path.Contains("sequence")), string.Join(" ", bad.Errors));

            // setMedia: alfalı kopya yolu → hasAlpha kendiliğinden; dizi ana medya olabilir
            EditorSession main = NewSession();
            r = Run(main, "setMedia", G83Args(m.Path, ",\"sourcePath\":\"" + first.Replace("\\", "\\\\") + "\",\"fps\":\"30/1\",\"durationMs\":500,\"width\":64,\"height\":36,\"sequenceFps\":\"30/1\""));
            Check("setMedia alfalı kopya: hasAlpha=true ve sequence kaydedilir", r.Ok && main.Document.Media.HasAlpha && main.Document.Media.SequenceFps == "30/1", r.Ok ? null : r.Errors[0].ToString());
            ExpectError(main, "setMedia bozuk sequenceFps reddedilir", "setMedia", G83Args(m.Path, ",\"fps\":\"30/1\",\"durationMs\":500,\"width\":64,\"height\":36,\"sequenceFps\":\"abc\""), ErrorCodes.InvalidValue, "30", "sequenceFps");

            JObject schema = (JObject)CommandRegistry.All.First(c => c.Name == "addMedia").ArgsSchema["properties"];
            Check("komut şeması: 'sequence' ve 'fps' açıklamalı (vfxcli / yapay zekâ görür)", schema["sequence"]?["description"] != null && schema["fps"]?["description"] != null, schema.ToString());
        }
    }
}
