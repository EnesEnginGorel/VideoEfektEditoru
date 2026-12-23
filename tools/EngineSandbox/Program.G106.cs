using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G106: exe'den önceki motor eksikleri (elle tempo + setMedia, son vuruşta ses efekti, yazı bölme, replaceClipMedia, removeMedia).
    internal static partial class Program
    {
        private static void T_G106()
        {
            _g46Dir = Path.Combine(_outDir, "G106");
            Directory.CreateDirectory(_g46Dir);
            _g45Dir = _g46Dir;
            G106_RelinkKeepsTempo();
            G106_SfxLastBeat();
            G106_SplitText();
            G106_ReplaceClipMedia();
            G106_RemoveMedia();
        }

        private static void G106_SfxLastBeat()
        {
            Section("G106-2 placeSfxOnCuts on=beats: tam bitişteki vuruşa ses konmaz, proje uzamaz");
            Func<EditorSession, List<long>> sounds = s => s.Document.Tracks.SelectMany(t => t.Clips).Where(c => { MediaRef m = s.Document.FindMedia(c.Media); return m != null && m.Synth != null; }).Select(c => c.StartMs).OrderBy(x => x).ToList();
            foreach (int offset in new[] { -40, 0, 30 })
            {
                EditorSession s = G99TwelveSeconds();
                List<long> effects = s.PlanBeats(JObject.Parse("{\"effect\":\"flash\",\"every\":2,\"offsetMs\":" + offset + "}")).Places.Select(x => x.StartMs).ToList();
                CommandResult r = G94Ok(s, "placeSfxOnCuts", "{\"kind\":\"impact\",\"on\":\"beats\",\"every\":2,\"params\":{\"durationMs\":300},\"offsetMs\":" + offset + "}");
                List<long> at = sounds(s);
                int first = offset < 0 ? 1 : 0;   // 0'dan önceye düşen ilk ses eskiden beri atlanır
                Check("G106 kaydırma " + offset + ": son ses 11,00'daki vuruşta, 12,00 atlandı ve söylendi, proje 12.000 ms", Timeline.ProjectDurationMs(s.Document) == 12000 && at.Count == 12 - first && at.Last() == 11000 + offset
                    && r.Warnings.Any(w => w.StartsWith("1 vuruş atlandı", StringComparison.Ordinal)), Timeline.ProjectDurationMs(s.Document) + " ms, " + at.Count + " ses, son " + at.Last() + " | " + string.Join(" | ", r.Warnings));
                Check("G106 kaydırma " + offset + ": placeOnBeats ile aynı yerler", effects.Skip(first).SequenceEqual(at));
            }
            Func<long, List<long>> lastBeat = beat => { EditorSession s = G99TwelveSeconds(beat); G94Ok(s, "placeSfxOnCuts", "{\"kind\":\"impact\",\"on\":\"beats\",\"params\":{\"durationMs\":300}}"); return sounds(s); };
            Check("G106 son karedeki vuruş (11.980) atlanır, bir kareden erkeni (11.960) konur", lastBeat(480).Last() == 11480 && lastBeat(460).Last() == 11960);
            EditorSession only = G99TwelveSeconds();
            string before = only.Document.ToJson();
            int steps = only.History.Count;
            CommandResult none = G94Ok(only, "placeSfxOnCuts", "{\"kind\":\"impact\",\"on\":\"beats\",\"fromMs\":11900}");
            Check("G106 bilerek-boz: yalnız son vuruş seçilince ses yok, belge ve geçmiş değişmez", only.Document.ToJson() == before && only.History.Count == steps && none.CreatedIds.Count == 0 && none.Warnings.Count == 2, string.Join(" | ", none.Warnings));
        }

        private static TextItem G106Text(EditorSession s, string id) { return s.Document.Tracks.SelectMany(t => t.Texts).Single(x => x.Id == id); }

        private static void G106_SplitText()
        {
            Section("G106-3 splitAt yazıda");
            EditorSession s = G45Videoless(6000);
            G94Ok(s, "addText", "{\"text\":\"MERHABA\",\"startMs\":1000,\"durationMs\":4000,\"style\":{\"sizePx\":160,\"color\":\"#FFD400\",\"in\":{\"kind\":\"fade\",\"ms\":300},\"out\":{\"kind\":\"fade\",\"ms\":300}},\"transform\":{\"y\":0.4,\"scale\":1.2}}");
            G94Ok(s, "setText", "{\"id\":\"tx_1\",\"blend\":\"screen\"}");
            G94Ok(s, "setKeyframes", "{\"id\":\"tx_1\",\"keys\":[{\"path\":\"transform.x\",\"tMs\":500,\"v\":0.2},{\"path\":\"transform.x\",\"tMs\":3500,\"v\":0.8}]}");
            G94Ok(s, "setModulator", "{\"id\":\"tx_1\",\"target\":\"transform.y\",\"source\":\"lfo\",\"amount\":0.1}");
            string fx = G94Ok(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":0}").CreatedIds[0];
            G94Ok(s, "groupItems", "{\"ids\":[\"tx_1\",\"" + fx + "\"],\"label\":\"kombo\"}");
            long[] moments = { 900, 1100, 1500, 2966, 3000, 3033, 4000, 4850, 5100 };
            List<byte[]> pixels = moments.Select(m => G94Frame(s.Document, m)).ToList();
            string before = s.Document.ToJson();
            int steps = s.History.Count;

            CommandResult r = G94Ok(s, "splitAt", "{\"id\":\"tx_1\",\"atMs\":3000}");
            TextItem a = G106Text(s, "tx_1"), b = G106Text(s, "tx_2");
            Check("G106 iki parça: 1000–3000 ve 3000–5000, sağ yeni kimlik, aynı izde art arda", r.CreatedIds.SequenceEqual(new[] { "tx_2" }) && a.StartMs == 1000 && a.DurationMs == 2000 && b.StartMs == 3000 && b.DurationMs == 2000
                && s.Document.Tracks.Single(t => t.Texts.Count > 0).Texts.SequenceEqual(new[] { a, b }));
            Check("G106 metin, stil, karışım, dönüşüm ve modülatör iki parçada da var; giriş yalnız solda, çıkış yalnız sağda", a.Text == "MERHABA" && b.Text == "MERHABA" && (int)b.Style["sizePx"] == 160 && (string)b.Style["color"] == "#FFD400"
                && b.Blend == "screen" && b.Transform.Y == 0.4 && b.Transform.Scale == 1.2 && a.Modulators.Count == 1 && b.Modulators.Count == 1 && a.Style["in"] != null && a.Style["out"] == null && b.Style["in"] == null && b.Style["out"] != null);
            Check("G106 anahtarlar bölündü: kesimde iki parça da 0,5", Animatable.ValueAt(a, "transform.x", 2000) == 0.5 && Animatable.ValueAt(b, "transform.x", 0) == 0.5 && b.Animations["transform.x"].Last().TMs == 1500);
            List<long> changed = moments.Where((m, i) => !G94Same(pixels[i], G94Frame(s.Document, m))).ToList();
            Check("G106 görüntü bölmeden önceki ile aynı (" + moments.Length + " an; kesimin iki yanı ve giriş/çıkış dahil)", changed.Count == 0 && !G94Same(pixels[0], pixels[4]), "farklı: " + string.Join(",", changed));
            ItemGroup g = s.Document.GroupOf("tx_1");
            Check("G106 sağ parça aynı grupta, solun hemen ardında", g.Items.SequenceEqual(new[] { "tx_1", "tx_2", fx }));
            string after = s.Document.ToJson();
            Check("G106 kaydet-aç bayt bayt aynı; tek geri al ilk belge, yinele", ProjectDocument.Parse(after).Document.ToJson() == after && s.History.Count == steps + 1 && s.Undo() && s.Document.ToJson() == before && s.Redo() && s.Document.ToJson() == after);
            G94Ok(s, "setMotionBlur", "{\"id\":\"tx_2\",\"amount\":0.4}");
            string third = G94Ok(s, "splitAt", "{\"id\":\"tx_2\",\"atMs\":4000}").CreatedIds[0];
            Check("G106 hareket bulanıklığı da taşınır; üçüncü parça", third == "tx_3" && G106Text(s, third).MotionBlur == 0.4 && G106Text(s, "tx_2").MotionBlur == 0.4);

            EditorSession w = G45Videoless(6000);
            string words = "[{\"text\":\"bir\",\"startMs\":0,\"durationMs\":500},{\"text\":\"iki\",\"startMs\":500,\"durationMs\":800},{\"text\":\"üç\",\"startMs\":1500,\"durationMs\":500}]";
            G94Ok(w, "addText", "{\"text\":\"bir iki üç\",\"startMs\":1000,\"durationMs\":3000,\"style\":{\"in\":{\"kind\":\"wordPop\",\"ms\":150}},\"words\":" + words + "}");
            Func<TextItem, string> show = x => x.Text + " = " + (x.Words == null ? "-" : string.Join(" ", x.Words.Select(n => n.Text + ":" + n.StartMs + "+" + n.DurationMs)));
            Func<long, string> cut = at => { EditorSession x = G45Reopen(w); G94Ok(x, "splitAt", new JObject { ["id"] = "tx_1", ["atMs"] = at }); return show(G106Text(x, "tx_1")) + " / " + show(G106Text(x, "tx_2")) + (G106Text(x, "tx_2").Style["in"] != null ? " / in" : ""); };
            Check("G106 kesime denk gelen kelime ('iki') solda kalır, kesimde biter", cut(1900) == "bir iki = bir:0+500 iki:500+400 / üç = üç:600+500 / in", cut(1900));
            Check("G106 kelime tam kesimde başlıyorsa sağa gider", cut(2500) == "bir iki = bir:0+500 iki:500+800 / üç = üç:0+500 / in", cut(2500));
            Check("G106 sağa kelime düşmezse metin boş kalmaz", cut(3500) == "bir iki üç = bir:0+500 iki:500+800 üç:1500+500 / bir iki üç = -", cut(3500));

            ExpectError(w, "G106 bilerek-boz: kesim yazının başında", "splitAt", "{\"id\":\"tx_1\",\"atMs\":1000}", ErrorCodes.OutOfRange, "1001..3999", "atMs");
            ExpectError(w, "G106 bilerek-boz: olmayan yazı", "splitAt", "{\"id\":\"tx_9\",\"atMs\":2000}", ErrorCodes.NotFound, "tx_1", "id");
            ExpectError(w, "G106 bilerek-boz: kesim yazının sonunda", "splitAt", "{\"id\":\"tx_1\",\"atMs\":4000}", ErrorCodes.OutOfRange, "1001..3999", "atMs");
            G94Ok(w, "setTrack", new JObject { ["id"] = w.Document.Tracks.Single(t => t.Texts.Count > 0).Id, ["locked"] = true });
            ExpectError(w, "G106 bilerek-boz: kilitli izde yazı bölünmez", "splitAt", "{\"id\":\"tx_1\",\"atMs\":2000}", ErrorCodes.TrackLocked, "locked");

            EditorSession k = G45Videoless(8000);
            ComboExtract combo = ComboContent.FromSelection(s.Document, new[] { "tx_1", "tx_2", fx });
            CommandResult put = k.Execute("placeCombo", new JObject { ["atMs"] = 500, ["content"] = combo.Content });
            Check("G106 bölünmüş yazıdan kombo kurulur ve konur", put.Ok && k.Document.Tracks.SelectMany(t => t.Texts).Count() == 2, put.ToJson());
            G94Ok(k, "splitAt", "{\"id\":\"tx_1\",\"atMs\":2000}");
            Check("G106 konmuş kombonun yazısı bölününce parça kombonun grubunda", k.Document.Groups.Single().Items.Count == 4 && k.Undo() && k.Document.Groups.Single().Items.Count == 3);
        }

        /// <summary>Üç bitişik klip (3 + 3 + 3 sn; ortadaki kaynağın 2–8 sn'si, 2 kat hızlı), iki geçiş, klip efektleri, grup. md_2 uzun, md_3 kısa video; md_4 görüntü; md_5 ses.</summary>
        private static EditorSession G106Three()
        {
            EditorSession s = G45Videoless(12000);
            G94Ok(s, "addMedia", "{\"path\":\"a.mp4\",\"durationMs\":10000,\"width\":1920,\"height\":1080}");
            G94Ok(s, "addMedia", "{\"path\":\"uzun.mp4\",\"durationMs\":20000,\"width\":1080,\"height\":1920}");
            G94Ok(s, "addMedia", "{\"path\":\"kisa.mp4\",\"durationMs\":4000,\"width\":1920,\"height\":1080}");
            G94Ok(s, "addMedia", "{\"path\":\"r.png\",\"width\":100,\"height\":100}");
            G94Ok(s, "addMedia", "{\"path\":\"m.wav\",\"durationMs\":9000}");
            string track = null;
            foreach (string args in new[] { "\"startMs\":0,\"inMs\":0,\"outMs\":3000", "\"startMs\":6000,\"inMs\":2000,\"outMs\":8000", "\"startMs\":20000,\"inMs\":0,\"outMs\":3000" })
            {
                G94Ok(s, "addClip", "{\"media\":\"md_1\"," + (track == null ? "" : "\"track\":\"" + track + "\",") + args + "}");
                track = s.Document.Tracks.Single(t => t.Clips.Count > 0).Id;
            }
            G94Ok(s, "setClip", "{\"id\":\"cl_2\",\"speed\":2,\"volume\":0.5,\"fadeInMs\":2500,\"fadeOutMs\":2800,\"blend\":\"screen\",\"reverse\":true}");
            G94Ok(s, "moveClip", "{\"id\":\"cl_2\",\"startMs\":3000}");
            G94Ok(s, "moveClip", "{\"id\":\"cl_3\",\"startMs\":6000}");
            G94Ok(s, "addTransition", "{\"transition\":\"fade\",\"fromClip\":\"cl_1\",\"toClip\":\"cl_2\",\"durationMs\":400}");
            G94Ok(s, "addTransition", "{\"transition\":\"fade\",\"fromClip\":\"cl_2\",\"toClip\":\"cl_3\",\"durationMs\":400}");
            G94Ok(s, "addEffect", "{\"effect\":\"flash\",\"clip\":\"cl_2\",\"startMs\":500}");
            G94Ok(s, "addEffect", "{\"effect\":\"flash\",\"clip\":\"cl_2\",\"startMs\":2500}");
            G94Ok(s, "setKeyframes", "{\"id\":\"cl_2\",\"keys\":[{\"path\":\"transform.scale\",\"tMs\":0,\"v\":1.4},{\"path\":\"transform.scale\",\"tMs\":900,\"v\":1}]}");
            G94Ok(s, "groupItems", "{\"ids\":[\"cl_1\",\"cl_2\"]}");
            return s;
        }

        private static void G106_ReplaceClipMedia()
        {
            Section("G106-4 replaceClipMedia");
            EditorSession origin = G106Three();
            string before = origin.Document.ToJson();
            Func<EditorSession, string> transitions = s => string.Join(",", s.Document.Tracks.SelectMany(t => t.Transitions).Select(t => t.Id));
            CommandResult r = null;
            Func<string, EditorSession> run = args => { EditorSession s = G45Reopen(origin); r = G94Ok(s, "replaceClipMedia", args); return s; };

            EditorSession x = run("{\"id\":\"cl_2\",\"media\":\"md_2\"}");
            ClipItem was = origin.Document.FindClip("cl_2"), now = x.Document.FindClip("cl_2");
            ProjectDocument model = origin.Document.Clone();
            ClipItem mc = model.FindClip("cl_2");
            mc.Media = "md_2"; mc.InMs = 0; mc.OutMs = 6000;
            Check("G106 uzun dosya: yalnız medya ve kaynak aralığı değişti, belgenin geri kalanı bayt bayt aynı, uyarı yok", x.Document.ToJson() == model.ToJson() && r.Warnings.Count == 0 && transitions(x) == "tr_1,tr_2", string.Join(" | ", r.Warnings));
            JToken json = JObject.Parse(r.ToJson())["replacedClips"][0];
            Check("G106 sonuç eski ve yeni süreyi döner; geçmiş 'cl_2 → md_2'; geri al ilk belge", (string)json["clip"] == "cl_2" && (string)json["oldMedia"] == "md_1" && (long)json["oldDurationMs"] == 3000 && (long)json["newDurationMs"] == 3000 && !(bool)json["shortened"]
                && x.History.Last().Label == "replaceClipMedia · cl_2 → md_2" && x.Undo() && x.Document.ToJson() == before, r.ToJson());
            x = run("{\"id\":\"cl_2\",\"media\":\"md_2\",\"keepRange\":true}");
            Check("G106 keepRange: kaynak aralığı 2000–8000 kalır", x.Document.FindClip("cl_2").InMs == 2000 && x.Document.FindClip("cl_2").OutMs == 8000);

            foreach (bool keep in new[] { false, true })
            {
                x = run("{\"id\":\"cl_2\",\"media\":\"md_3\",\"keepRange\":" + (keep ? "true" : "false") + "}");
                now = x.Document.FindClip("cl_2");
                Check("G106 kısa dosya" + (keep ? " (keepRange)" : "") + ": klip 2000 ms, solma kısaldı, dışarıdaki efekt ve sonundaki geçiş kalktı, arkadaki kaymadı; hepsi uyarıda", now.InMs == 0 && now.OutMs == 4000 && Timeline.ClipLengthMs(now) == 2000 && now.StartMs == 3000
                    && now.FadeInMs == 2000 && now.FadeOutMs == 2000 && now.Effects.Single().Id == was.Effects[0].Id && now.Speed == 2 && now.Reverse && transitions(x) == "tr_1" && x.Document.FindClip("cl_3").StartMs == 6000
                    && x.Document.GroupOf("cl_2") != null && r.ReplacedClips.Single().Shortened && r.Warnings.Count == 3, r.ToJson());
            }
            x = run("{\"id\":\"cl_2\",\"media\":\"md_4\"}");
            now = x.Document.FindClip("cl_2");
            Check("G106 görüntüye: süre 3000 kalır; hız, ters, ses düşer; efekt, geçiş, karışım, keyframe kalır", now.IsImage && now.DurationMs == 3000 && now.Speed == 1 && !now.Reverse && now.Volume == 1 && now.FadeInMs == 0 && now.FadeOutMs == 0
                && now.Effects.Count == 2 && now.Blend == "screen" && now.Animations["transform.scale"].Count == 2 && transitions(x) == "tr_1,tr_2" && r.Warnings.Count == 0, r.ToJson());
            r = G94Ok(x, "replaceClipMedia", "{\"id\":\"cl_2\",\"media\":\"md_3\"}");
            now = x.Document.FindClip("cl_2");
            Check("G106 görüntüden videoya: baştan 3000 ms", !now.IsImage && now.InMs == 0 && now.OutMs == 3000 && Timeline.ClipLengthMs(now) == 3000 && ProjectDocument.Parse(x.Document.ToJson()).Document.ToJson() == x.Document.ToJson());

            EditorSession keyed = G45Reopen(origin);
            G94Ok(keyed, "setClip", "{\"id\":\"cl_3\",\"volume\":0.5}");
            G94Ok(keyed, "setKeyframes", "{\"id\":\"cl_3\",\"keys\":[{\"path\":\"volume\",\"tMs\":0,\"v\":0.2},{\"path\":\"speed\",\"tMs\":0,\"v\":1.5}]}");
            long length = Timeline.ClipLengthMs(keyed.Document.FindClip("cl_3"));
            G94Ok(keyed, "replaceClipMedia", "{\"id\":\"cl_3\",\"media\":\"md_4\"}");
            Check("G106 anahtarlı hız ve ses görüntüde kalmaz, süre korunur (" + length + " ms)", keyed.Document.FindClip("cl_3").Animations.Count == 0 && keyed.Document.FindClip("cl_3").DurationMs == length);
            EditorSession frozen = G45Reopen(origin);
            string ice = G94Ok(frozen, "freezeFrame", "{\"id\":\"cl_1\",\"atMs\":2500,\"durationMs\":1000}").CreatedIds[0];
            G94Ok(frozen, "addMedia", "{\"path\":\"cokkisa.mp4\",\"durationMs\":1200,\"width\":1920,\"height\":1080}");
            G94Ok(frozen, "replaceClipMedia", "{\"id\":\"" + ice + "\",\"media\":\"md_6\"}");
            Check("G106 donmuş parça donmuş ve 1000 ms kalır, an dosyaya sığar", frozen.Document.FindClip(ice).FreezeAtMs == 1199 && frozen.Document.FindClip(ice).DurationMs == 1000);

            EditorSession same = G45Reopen(origin);
            G94Ok(same, "replaceClipMedia", "{\"id\":\"cl_2\",\"media\":\"md_1\",\"keepRange\":true}");
            Check("G106 aynı dosya, aynı aralık: geri al adımı açılmaz", same.History.Count == 0 && same.Document.ToJson() == before);
            EditorSession batch = G45Reopen(origin);
            CommandResult br = batch.ExecuteBatch(JArray.Parse("[{\"command\":\"addMedia\",\"as\":\"y\",\"args\":{\"path\":\"y.mp4\",\"durationMs\":7000,\"width\":1920,\"height\":1080}},{\"command\":\"replaceClipMedia\",\"args\":{\"id\":\"cl_1\",\"media\":\"$y\"}},{\"command\":\"replaceClipMedia\",\"args\":{\"id\":\"cl_3\",\"media\":\"$y\"}}]"));
            Check("G106 toplu: ekle + iki klipte değiştir, tek geri al", br.Ok && br.ReplacedClips.Select(k => k.Clip).SequenceEqual(new[] { "cl_1", "cl_3" }) && batch.History.Count == 1 && transitions(batch) == "tr_1,tr_2" && batch.Undo() && batch.Document.ToJson() == before, br.ToJson());

            ExpectError(origin, "G106 bilerek-boz: olmayan klip", "replaceClipMedia", "{\"id\":\"cl_9\",\"media\":\"md_2\"}", ErrorCodes.NotFound, "cl_1", "id");
            ExpectError(origin, "G106 bilerek-boz: olmayan medya", "replaceClipMedia", "{\"id\":\"cl_2\",\"media\":\"md_9\"}", ErrorCodes.NotFound, "md_1", "media");
            ExpectError(origin, "G106 bilerek-boz: video klibine ses dosyası", "replaceClipMedia", "{\"id\":\"cl_2\",\"media\":\"md_5\"}", ErrorCodes.InvalidValue, "video ya da görüntü", "media");
            EditorSession gen = G45Reopen(origin);
            string made = G94Ok(gen, "addGenerator", "{\"generator\":\"gradient\"}").CreatedIds[0];
            ExpectError(gen, "G106 bilerek-boz: üretici klibi", "replaceClipMedia", "{\"id\":\"" + made + "\",\"media\":\"md_2\"}", ErrorCodes.InvalidValue, "setGenerator", "id");
            G94Ok(gen, "setTrack", new JObject { ["id"] = gen.Document.Tracks.Single(t => t.Clips.Any(k => k.Id == "cl_2")).Id, ["locked"] = true });
            ExpectError(gen, "G106 bilerek-boz: kilitli iz", "replaceClipMedia", "{\"id\":\"cl_2\",\"media\":\"md_2\"}", ErrorCodes.TrackLocked, "locked");
        }

        private static void G106_RemoveMedia()
        {
            Section("G106-5 removeMedia");
            EditorSession s = G106Three();
            string file = Path.Combine(_g46Dir, "kullanilmayan.wav");
            G45WriteWav(file, new float[4800]);
            string id = G94Ok(s, "addMedia", new JObject { ["path"] = file, ["durationMs"] = 5000 }).CreatedIds[0], before = s.Document.ToJson();
            G94Ok(s, "removeMedia", new JObject { ["id"] = id });
            Check("G106 kullanılmayan medya çıkar, dosya diskte durur, geri al getirir", s.Document.FindMedia(id) == null && s.Document.MediaPool.Count == 5 && File.Exists(file) && s.History.Last().Label == "removeMedia · " + id && s.Undo() && s.Document.ToJson() == before);
            CommandResult used = s.Execute("removeMedia", new JObject { ["id"] = "md_1" });
            Check("G106 bilerek-boz: kullanılan medya reddedilir, üç klibin adı yazar, belge değişmez", !used.Ok && used.Errors[0].Message.Contains("cl_1, cl_2, cl_3") && used.Errors[0].Hint.Contains("replaceClipMedia") && s.Document.ToJson() == before, used.ToJson());
            ExpectError(s, "G106 bilerek-boz: olmayan medya", "removeMedia", "{\"id\":\"md_99\"}", ErrorCodes.NotFound, "md_", "id");
            foreach (string clip in new[] { "cl_1", "cl_2", "cl_3" }) G94Ok(s, "replaceClipMedia", new JObject { ["id"] = clip, ["media"] = "md_2" });
            G94Ok(s, "removeMedia", "{\"id\":\"md_1\"}");
            string next = G94Ok(s, "addMedia", "{\"path\":\"z.mp4\",\"durationMs\":1000,\"width\":100,\"height\":100}").CreatedIds[0];
            Check("G106 dosyası değişen kliplerin eski medyası (ana video) çıkar; ana video sıradaki olur, kimlik yeniden kullanılmaz", s.Document.Media.Id == "md_2" && next == "md_7" && ProjectDocument.Parse(s.Document.ToJson()).Document.ToJson() == s.Document.ToJson(), next);
        }

        private static JObject G106Media(long durationMs, string path = "yeni.mp4")
        {
            return new JObject { ["path"] = path, ["fps"] = "30/1", ["durationMs"] = durationMs, ["width"] = 1920, ["height"] = 1080 };
        }

        private static void G106_RelinkKeepsTempo()
        {
            Section("G106-1 setMedia: aynı süreli dosyada elle tempo kalır");
            string video = G46FakeAudio("ana", 10000, 0.9, 0, 500);   // ses dosyası; ana video yerine geçer (analizi yanında)
            EditorSession s = NewSession();
            G94Ok(s, "setMedia", G106Media(10000, video));
            G94Ok(s, "setTempo", "{\"media\":\"md_1\",\"bpm\":128,\"firstBeatMs\":250}");
            foreach (long length in new[] { 10000L, 9967L, 10034L })
            {
                EditorSession x = G45Reopen(s);
                CommandResult r = G94Ok(x, "setMedia", G106Media(length));
                Check("G106 yeni dosya " + length + " ms (en çok bir kare fark): tempo aynen, uyarı yok", x.Document.Media.Path == "yeni.mp4" && x.Document.Media.Tempo != null && x.Document.Media.Tempo.Bpm == 128
                    && x.Document.Media.Tempo.FirstBeatMs == 250 && r.Warnings.Count == 0, string.Join(" | ", r.Warnings));
            }
            foreach (long length in new[] { 9930L, 10070L, 5000L })
            {
                EditorSession x = G45Reopen(s);
                CommandResult r = G94Ok(x, "setMedia", G106Media(length));
                Check("G106 bilerek-boz: süre farklı (" + length + " ms): tempo düşer ve söylenir; geri al getirir", x.Document.Media.Tempo == null && r.Warnings.Count(w => w.Contains("128 BPM") && w.Contains("setTempo")) == 1
                    && x.Undo() && x.Document.Media.Tempo.Bpm == 128, string.Join(" | ", r.Warnings));
            }
            EditorSession plain = NewSession();
            G94Ok(plain, "setMedia", G106Media(10000, video));
            Check("G106 elle tempo yokken süre değişse de uyarı yok", G94Ok(plain, "setMedia", G106Media(5000)).Warnings.Count == 0 && !plain.Document.ToJson().Contains("\"tempo\""));
        }
    }
}
