using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Audio.Sfx;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G89: kombo içeriği (seçim → JSON → placeCombo), piksel eşitliği, katman/iz kuralları, bozuk ve eksik içerik, canlı kart çizimi.
    internal static partial class Program
    {
        private static string _g89Dir;

        private static void T_G89()
        {
            Section("G89) Kombo içeriği ve placeCombo");
            _g89Dir = Path.Combine(_outDir, "G89");
            Directory.CreateDirectory(_g89Dir);
            string oldCache = SfxFiles.CacheDirectory;
            try
            {
                SfxFiles.CacheDirectory = Path.Combine(_g89Dir, "sfx");
                G89_RoundTripAndPixels();
                G89_Lanes();
                G89_Broken();
                G89_Thumbs();
            }
            finally { SfxFiles.CacheDirectory = oldCache; }
        }

        private static CommandResult G89Ok(EditorSession s, string command, string json)
        {
            CommandResult r = Run(s, command, json);
            if (!r.Ok) Check("G89 hazırlık: " + command, false, r.ToJson());
            return r;
        }

        private static string G89Video()
        {
            string raw = Path.Combine(_g89Dir, "ham.mp4");
            G65Ffmpeg("-y -f lavfi -i \"testsrc2=size=640x360:rate=30:duration=4\" -pix_fmt yuv420p \"" + raw + "\"");
            return raw;
        }

        /// <summary>Zengin özgün proje: maske + keyframe + modülatör + karışımlı efektler, kelimeli/anahtarlı yazı, ses efekti (tarifli), video klibi.</summary>
        private static EditorSession G89Source(MediaInfoLite m, out string[] ids)
        {
            EditorSession s = NewSession();
            G89Media(s, m);
            G89Ok(s, "addEffect", "{\"effect\":\"hitshake\",\"startMs\":900,\"seed\":41,\"intensity\":0.8,\"envelope\":{\"attackMs\":60,\"holdMs\":100,\"decayMs\":400,\"curve\":\"exp\"}}");
            G89Ok(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":800,\"seed\":42,\"mix\":0.9,\"label\":\"Sarsıntı\",\"envelope\":{\"attackMs\":80,\"holdMs\":300,\"decayMs\":500,\"curve\":\"smooth\"}}");
            G89Ok(s, "setKeyframe", "{\"id\":\"fx_2\",\"path\":\"params.amplitude\",\"tMs\":0,\"v\":10,\"ease\":\"outQuad\"}");
            G89Ok(s, "setKeyframe", "{\"id\":\"fx_2\",\"path\":\"params.amplitude\",\"tMs\":500,\"v\":60}");
            G89Ok(s, "setMask", "{\"id\":\"fx_2\",\"mask\":{\"shape\":\"ellipse\",\"x\":0.4,\"y\":0.5,\"w\":0.6,\"h\":0.7,\"feather\":0.1,\"invert\":false}}");
            G89Ok(s, "setModulator", "{\"id\":\"fx_1\",\"target\":\"intensity\",\"source\":\"lfo\",\"amount\":0.2,\"lfo\":{\"hz\":3}}");
            G89Ok(s, "addText", "{\"text\":\"VUR\",\"startMs\":1000,\"durationMs\":700,\"transform\":{\"x\":0.5,\"y\":0.4},\"style\":{\"sizePx\":180,\"color\":\"#FFE000\"}}");
            G89Ok(s, "setKeyframe", "{\"id\":\"tx_1\",\"path\":\"transform.scale\",\"tMs\":0,\"v\":0.6}");
            G89Ok(s, "setKeyframe", "{\"id\":\"tx_1\",\"path\":\"transform.scale\",\"tMs\":300,\"v\":1.2}");
            G89Ok(s, "addSfx", "{\"kind\":\"impact\",\"atMs\":850,\"seed\":77,\"volume\":0.7,\"params\":{\"pitch\":-3,\"durationMs\":600}}");
            string sfx = s.Document.Tracks.First(t => t.Kind == ProjectDocument.AudioKind).Clips[0].Id;
            ids = new[] { sfx, "tx_1", "fx_2", "fx_1" };   // bilerek karışık seçme sırası
            return s;
        }

        private sealed class MediaInfoLite { public string Path; public int W, H; public long Ms; public string Fps; }

        private static void G89Media(EditorSession s, MediaInfoLite m)
        {
            Run(s, "setMedia", new JObject { ["path"] = m.Path, ["fps"] = m.Fps, ["durationMs"] = m.Ms, ["width"] = m.W, ["height"] = m.H }.ToString());
        }

        private static byte[] G89Frame(Compositor c, ProjectDocument doc, long frame)
        {
            RenderPrepareResult prep = c.Prepare(doc, 640, 360);
            if (!prep.Ok) throw new InvalidOperationException(prep.Errors[0].ToString());
            var b = new byte[640 * 360 * 4];
            c.RenderFrame(b, frame);
            return b;
        }

        /// <summary>Öğenin kimlik dışındaki bütün alanları (proje dosyasındaki haliyle).</summary>
        private static string G89Bare(ProjectDocument doc, string id)
        {
            foreach (JObject t in JObject.Parse(doc.ToJson())["tracks"])
                foreach (JObject o in t["items"])
                    if ((string)o["id"] == id) { o.Remove("id"); o.Remove("sourcePackId"); o.Remove("media"); return o.ToString(Formatting.None); }
            return "yok:" + id;
        }

        private static void G89_RoundTripAndPixels()
        {
            var m = new MediaInfoLite { Path = G89Video(), W = 640, H = 360, Ms = 4000, Fps = "30/1" };
            string[] ids;
            EditorSession src = G89Source(m, out ids);
            string clip = src.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[0].Id;
            string before = src.Document.ToJson();
            ComboExtract x = ComboContent.FromSelection(src.Document, ids.Concat(new[] { clip }));
            Check("G89 seçim → içerik: 4 öğe, 1 klip dışarıda, başlangıç 800, belge değişmedi", x.Content != null && x.IncludedCount == 4 && x.SkippedClips == 1 && x.SkippedCount == 1
                && x.StartMs == 800 && src.Document.ToJson() == before, x.Content == null ? "içerik yok" : x.Content.ToString());
            Check("G89 zamanlar göreli, efekt sırası belgedeki sıra (hitshake, shake), süre 900 ms", string.Join(",", x.Content["items"].Select(i => (string)i["type"] + ":" + (string)i["effect"] + ":" + (long)i["startMs"]))
                == "effect:hitshake:100,effect:shake:0,text::200,sfx::50" && (long)x.Content["durationMs"] == 900, x.Content.ToString(Formatting.None));
            Check("G89 içerikte kimlik, medya yolu ve proje medyası yok", !x.Content.ToString().Contains("\"id\"") && !x.Content.ToString().Contains(".wav") && !x.Content.ToString().Contains("\"media\""));

            // YENİ proje + ses önbelleği boş (başka bilgisayar): JSON metninden aynı ana bırak
            File.Copy(src.Document.FindMedia(src.Document.FindClip(ids[0]).Media).Path, Path.Combine(_g89Dir, "ozgun.wav"), true);
            SfxFiles.CacheDirectory = Path.Combine(_g89Dir, "sfx2");
            EditorSession dst = NewSession();
            G89Media(dst, m);
            string clean = dst.Document.ToJson();
            CommandResult r = dst.Execute("placeCombo", new JObject { ["atMs"] = 800, ["label"] = "Sert darbe", ["sourcePackId"] = 5, ["content"] = JObject.Parse(x.Content.ToString(Formatting.None)) });
            Check("G89 placeCombo Ok, uyarısız, 4 kimlik", r.Ok && r.Warnings.Count == 0 && r.CreatedIds.Count == 4, r.ToJson());
            if (!r.Ok) return;
            ProjectDocument d = dst.Document;
            string newText = r.CreatedIds.First(i => i.StartsWith("tx_")), newSfx = r.CreatedIds.First(i => i.StartsWith("cl_"));
            List<string> fx = d.EffectsTrack.Items.Select(e => e.Id).ToList();
            Check("G89 öğeler alan alan aynı (keyframe, maske, modülatör, zarf, tohum, kelime, ses)", G89Bare(d, fx[0]) == G89Bare(src.Document, "fx_1") && G89Bare(d, fx[1]) == G89Bare(src.Document, "fx_2")
                && G89Bare(d, newText) == G89Bare(src.Document, "tx_1") && G89Bare(d, newSfx) == G89Bare(src.Document, ids[0]),
                G89Bare(d, fx[1]) + "\n" + G89Bare(src.Document, "fx_2"));
            string wav = d.FindMedia(d.FindClip(newSfx).Media).Path;
            Check("G89 ses efekti tariften yeniden üretildi: bayt bayt aynı WAV, başka klasörde", wav.StartsWith(SfxFiles.CacheDirectory) && File.ReadAllBytes(wav).SequenceEqual(File.ReadAllBytes(Path.Combine(_g89Dir, "ozgun.wav"))));
            Check("G89 öğeler tek grupta (ad + sourcePackId)", d.Groups.Count == 1 && d.Groups[0].Label == "Sert darbe" && d.Groups[0].SourcePackId == 5 && d.Groups[0].Items.OrderBy(i => i).SequenceEqual(r.CreatedIds.OrderBy(i => i)));

            using (var c = new Compositor(new BuiltInEffectSource()))
            {
                var same = new List<string>();
                byte[] third = null;
                foreach (long f in new long[] { 25, 28, 31, 36, 45 })
                {
                    byte[] a = G89Frame(c, src.Document, f), b = G89Frame(c, d, f);
                    if (f == 31) third = a;
                    if (!a.SequenceEqual(b)) same.Add(f.ToString());
                }
                Check("G89 özgün ile bırakılan kombo: 5 kare piksel piksel aynı", same.Count == 0, "farklı kareler: " + string.Join(",", same));
                Check("G89 (kombo gerçekten görünüyor: 31. kare kombosuz kareden farklı)", !third.SequenceEqual(G89Frame(c, ProjectDocument.Parse(clean).Document, 31)));
                JObject wrong = (JObject)x.Content.DeepClone();
                wrong["items"][0]["seed"] = 43;
                EditorSession broken = NewSession();
                G89Media(broken, m);
                CommandResult br = broken.Execute("placeCombo", new JObject { ["atMs"] = 800, ["content"] = wrong });
                if (!br.Ok) Check("G89 bilerek-boz hazırlık", false, br.ToJson());
                Check("G89 bilerek-boz: tohumu değişen kombo piksel kontrolünden DÜŞER", !third.SequenceEqual(G89Frame(c, broken.Document, 31)));
            }
            Check("G89 tek Geri Al her şeyi siler, Yinele aynısını kurar", dst.Undo() && dst.Document.ToJson() == clean && dst.Redo() && dst.Document.ToJson() == d.ToJson());
            Check("G89 geçmiş satırı kombonun adını yazar", dst.History.Last().Summary == "Sert darbe 0,8 sn'de", dst.History.Last().Summary);
        }

        private static JObject G89Mini(string items, string lanes)
        {
            return JObject.Parse("{\"schemaVersion\":1,\"lanes\":[" + lanes + "],\"items\":[" + items + "]}");
        }

        private const string G89Fx = "{\"type\":\"effect\",\"lane\":LL,\"effect\":\"shake\",\"startMs\":0,\"seed\":5,\"params\":{},\"envelope\":{\"attackMs\":40,\"holdMs\":0,\"decayMs\":300,\"curve\":\"exp\"}}";
        private const string G89Tx = "{\"type\":\"text\",\"lane\":LL,\"text\":\"A\",\"startMs\":0,\"durationMs\":500,\"transform\":{\"x\":0.5,\"y\":0.5},\"style\":{}}";

        private static void G89_Lanes()
        {
            string[] kinds = { "{\"kind\":\"text\"}", "{\"kind\":\"effects\"}" };
            EditorSession s = NewSession();
            G89Ok(s, "addText", "{\"text\":\"eski\",\"startMs\":0,\"durationMs\":5000}");
            string oldText = G89Bare(s.Document, "tx_1");
            string oldTrack = s.Document.Tracks.First(t => t.Kind == ProjectDocument.TextKind).Id;

            JObject above = G89Mini(G89Fx.Replace("LL", "0") + "," + G89Tx.Replace("LL", "1"), kinds[1] + "," + kinds[0]);
            CommandResult r = s.Execute("placeCombo", new JObject { ["atMs"] = 1000, ["content"] = above });
            Track fxT = s.Document.EffectsTrack, txT = s.Document.Tracks.First(t => t.Texts.Any(x => x.Text == "A"));
            Check("G89 dolu yazı izine yazılmaz: yeni iz, efektin üstünde; eski yazı aynı", r.Ok && txT.Id != oldTrack && s.Document.Tracks.IndexOf(txT) > s.Document.Tracks.IndexOf(fxT) && G89Bare(s.Document, "tx_1") == oldText, r.ToJson());
            r = s.Execute("placeCombo", new JObject { ["atMs"] = 3000, ["content"] = above });
            Check("G89 yer varsa var olan ize girer (gereksiz iz açılmaz)", r.Ok && txT.Id == s.Document.Tracks.First(t => t.Texts.Any(x => x.StartMs == 3000)).Id, r.ToJson());

            JObject below = G89Mini(G89Tx.Replace("LL", "0") + "," + G89Fx.Replace("LL", "1"), kinds[0] + "," + kinds[1]);
            r = s.Execute("placeCombo", new JObject { ["atMs"] = 4000, ["content"] = below });
            int ti = s.Document.Tracks.FindIndex(t => t.Texts.Any(x => x.StartMs == 4000)), fi = s.Document.Tracks.FindIndex(t => t.Items.Any(x => x.StartMs == 4000));
            Check("G89 efektin ALTINDAKİ yazı yine altta kalır (efekt yazıyı da etkiler)", r.Ok && ti >= 0 && ti < fi, "yazı " + ti + ", efekt " + fi);

            G89Ok(s, "setTrack", "{\"id\":\"" + s.Document.EffectsTrack.Id + "\",\"locked\":true}");
            int lockedCount = s.Document.EffectsTrack.Items.Count;
            r = s.Execute("placeCombo", new JObject { ["atMs"] = 0, ["content"] = G89Mini(G89Fx.Replace("LL", "0"), kinds[1]) });
            Check("G89 kilitli efekt izine dokunulmaz, yeni efekt izi açılır", r.Ok && s.Document.Tracks.First(t => t.Kind == ProjectDocument.EffectsKind && t.Locked).Items.Count == lockedCount
                && s.Document.Tracks.Any(t => t.Kind == ProjectDocument.EffectsKind && !t.Locked && t.Items.Count == 1), r.ToJson());

            string json = s.Document.ToJson();
            r = s.Execute("placeCombo", new JObject { ["atMs"] = 60000, ["content"] = G89Mini(G89Fx.Replace("LL", "0"), kinds[1]) });
            Check("G89 zaman çizgisinin sonundan sonraya bırakma: OUT_OF_RANGE, belge değişmez", !r.Ok && r.Errors[0].Code == ErrorCodes.OutOfRange && s.Document.ToJson() == json, r.ToJson());
        }

        private static void G89_Broken()
        {
            EditorSession s = NewSession();
            Check("G89 boş seçim ve yalnız klip: içerik null", ComboContent.FromSelection(s.Document, new string[0]).Content == null && ComboContent.FromSelection(s.Document, null).Content == null);
            string lane = "{\"kind\":\"effects\"}", fx = G89Fx.Replace("LL", "0");
            CommandResult r = s.Execute("placeCombo", new JObject { ["atMs"] = 0, ["content"] = G89Mini(fx + "," + fx.Replace("\"shake\"", "\"user/silinmis\""), lane) });
            Check("G89 silinmiş kullanıcı efekti: uyarı onu adıyla söyler, kalanı bırakılır", r.Ok && r.CreatedIds.Count == 1 && r.Warnings.Count == 1 && r.Warnings[0].Contains("user/silinmis"), r.ToJson());
            r = s.Execute("placeCombo", new JObject { ["atMs"] = 0, ["content"] = G89Mini(fx.Replace("\"shake\"", "\"user/silinmis\""), lane) });
            Check("G89 bütün efektleri silinmişse hata, belge değişmez", !r.Ok && r.Errors[0].Code == ErrorCodes.UnknownEffect && s.Document.EffectsTrack.Items.Count == 1, r.ToJson());
            r = s.Execute("placeCombo", new JObject { ["atMs"] = 0, ["content"] = G89Mini(fx + "," + fx.Replace("\"params\":{}", "\"params\":{\"kalkanAyar\":3}"), lane) });
            Check("G89 ayarı kalkmış efekt: yalnız o parça atlanır, nedeni uyarıda", r.Ok && r.CreatedIds.Count == 1 && r.Warnings.Count == 1 && r.Warnings[0].Contains("kalkanAyar") && s.Document.EffectsTrack.Items.Count == 2, r.ToJson());
            r = s.Execute("placeCombo", new JObject { ["atMs"] = 0, ["content"] = G89Mini(fx + ",{\"type\":\"slot\",\"lane\":0}", lane) });
            Check("G89 gelecekteki öğe türü (slot) uyarıyla atlanır", r.Ok && r.CreatedIds.Count == 1 && r.Warnings.Any(w => w.Contains("slot")), r.ToJson());

            Action<string, JObject, string> bad = (name, content, path) =>
            {
                string json = s.Document.ToJson();
                CommandResult e = s.Execute("placeCombo", new JObject { ["atMs"] = 0, ["content"] = content });
                Check("G89 bozuk içerik: " + name + " → " + path, !e.Ok && e.Errors[0].Path == path && s.Document.ToJson() == json, e.ToJson());
            };
            JObject v2 = G89Mini(fx, lane); v2["schemaVersion"] = 2;
            bad("yeni sürüm", v2, "args.content.schemaVersion");
            bad("boş öğe listesi", G89Mini("", lane), "args.content.items");
            bad("yanlış katman", G89Mini(G89Tx.Replace("LL", "0"), lane), "args.content.items[0].lane");
            bad("negatif zaman", G89Mini(fx + "," + fx.Replace("\"startMs\":0", "\"startMs\":-5"), lane), "args.content.items[1].startMs");
            bad("bilinmeyen ses", G89Mini("{\"type\":\"sfx\",\"lane\":0,\"startMs\":0,\"inMs\":0,\"outMs\":500,\"synth\":{\"kind\":\"impakt\",\"params\":{},\"seed\":1}}", "{\"kind\":\"audio\"}"), "args.content.items[0].synth.kind");
        }

        private static void G89_Thumbs()
        {
            string lane = "{\"kind\":\"effects\"}", fx = G89Fx.Replace("LL", "0");
            JObject combo = G89Mini(fx.Replace("\"shake\"", "\"flash\"") + "," + fx.Replace("\"startMs\":0", "\"startMs\":3500") + "," + G89Tx.Replace("LL", "1"), lane + ",{\"kind\":\"text\"}");
            var got = new List<ThumbnailResult>();
            var clock = Stopwatch.StartNew();
            long firstMs = -1;
            using (var t = new ThumbnailRenderer(new BuiltInEffectSource()))
            {
                t.Ready += (sender, r) => { lock (got) { if (r.Loop && firstMs < 0) firstMs = clock.ElapsedMilliseconds; got.Add(r); } };
                Func<Func<bool>, bool> wait = cond => { var sw = Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < 20000) { lock (got) if (cond()) return true; Thread.Sleep(5); } return false; };
                var src = new ThumbnailSource { VideoPath = Path.Combine(_g89Dir, "ham.mp4"), Fps = new FrameRate(30, 1), AtMs = 1000, MediaWidth = 640, MediaHeight = 360 };
                t.Request(new ThumbnailRequest { Key = "k", Combo = combo, Width = 150, Height = 84, Source = src });
                Check("G89 kart: durağan kare gelir", wait(() => got.Count == 1) && got[0].Error == null && got[0].Frames.Count == 1, got.Count == 0 ? "gelmedi" : got[0].Error);
                clock.Restart();
                t.Request(new ThumbnailRequest { Key = "k", Combo = combo, Loop = true, Width = 150, Height = 84, Source = src });
                bool done = wait(() => got.Any(r => r.Loop && !r.Partial));
                ThumbnailResult partial = got.FirstOrDefault(r => r.Partial), full = got.FirstOrDefault(r => r.Loop && !r.Partial);
                Check("G89 döngü: önce ilk kareler, sonra tamamı; en çok 3 sn (45 kare)", done && partial != null && partial.Frames.Count == 4 && full.Frames.Count == 45 && full.Frames[0].SequenceEqual(partial.Frames[0]));
                Check("G89 döngünün ilk karesi ≤ 500 ms (640×360 kaynak): " + firstMs + " ms", firstMs >= 0 && firstMs <= 500);
                Console.WriteLine("       döngünün tamamı " + clock.ElapsedMilliseconds + " ms");
                byte[] sample = new byte[150 * 84 * 4];
                Check("G89 durağan kare flaşın bembeyaz tepesi değil", got[0].Frames[0].Where((b, i) => i % 4 == 1).Average(b => b) < 235, "ort " + got[0].Frames[0].Average(b => b));

                lock (got) got.Clear();
                JObject longCombo = combo;
                t.Request(new ThumbnailRequest { Key = "a", Combo = longCombo, Loop = true, Width = 1920, Height = 1080 });
                wait(() => got.Count > 0);
                t.Request(new ThumbnailRequest { Key = "b", Combo = longCombo, Loop = true, Width = 150, Height = 84 });
                bool bDone = wait(() => got.Any(r => r.Key == "b" && !r.Partial));
                Check("G89 fare başka karta geçince yarım döngü bırakılır (son istek kazanır)", bDone && !got.Any(r => r.Key == "a" && !r.Partial));
                lock (got) got.Clear();
                t.Request(new ThumbnailRequest { Key = "c", Combo = G89Mini(fx.Replace("\"shake\"", "\"user/yok\""), lane), Width = 150, Height = 84 });
                Check("G89 yalnız silinmiş efektli kombo kartı: anlaşılır hata, iş parçacığı yaşar", wait(() => got.Count == 1) && got[0].Error != null && got[0].Error.Contains("user/yok") && !t.IsStopped, got.Count == 0 ? "" : got[0].Error);
            }
        }
    }
}
