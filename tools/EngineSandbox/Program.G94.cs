using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Render;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G94: efektler ve her öğe katmanlara gider. A = iki motor hatası, B = "layer":"free", C = moveToLayer.
    // Piksel kontrolleri ham karede (RenderService.RenderFrameCore): önizleme ve dışa aktarmayla aynı çizim yolu.
    internal static partial class Program
    {
        private static string _g94Dir, _g94A, _g94B, _g94Wav;

        private static void T_G94()
        {
            _g94Dir = Path.Combine(_outDir, "G94");
            Directory.CreateDirectory(_g94Dir);
            _g46Dir = _g94Dir;
            _g94A = Path.Combine(_g94Dir, "a.mp4");
            _g94B = Path.Combine(_g94Dir, "b.mp4");
            G65Ffmpeg("-y -f lavfi -i \"testsrc2=size=320x180:rate=30:duration=6\" -pix_fmt yuv420p \"" + _g94A + "\"");
            G65Ffmpeg("-y -f lavfi -i \"smptebars=size=320x180:rate=30:duration=6\" -pix_fmt yuv420p \"" + _g94B + "\"");
            G94_SecondEffectsTrack();
            G94_BeatsOnSecondVideo();
            G94_FreeLayer();
            _g94Wav = G46FakeAudio("g94_ses", 6000, 0.9, 500, 500);
            G94_MoveKinds();
            G94_Pixels();
            G94_MoveRules();
            G94_MoveErrors();
            G94_Random();
        }

        // ---------------------------------------------------------------- Yardımcılar

        /// <summary>6 sn'lik tek videolu proje: [trk_v2 video(cl_1), trk_1 effects].</summary>
        private static EditorSession G94Session()
        {
            EditorSession s = NewSession();
            G94Ok(s, "setMedia", new JObject { ["path"] = _g94A, ["fps"] = "30/1", ["durationMs"] = 6000, ["width"] = 320, ["height"] = 180 });
            return s;
        }

        private static CommandResult G94Ok(EditorSession s, string command, JObject args)
        {
            CommandResult r = s.Execute(command, args);
            if (!r.Ok) throw new InvalidOperationException("G94 hazırlık: " + command + ": " + r.Errors[0]);
            return r;
        }

        private static CommandResult G94Ok(EditorSession s, string command, string args) { return G94Ok(s, command, JObject.Parse(args)); }

        private static byte[] G94Frame(ProjectDocument doc, long ms)
        {
            byte[] copy = null;
            RenderFrameResult r = RenderService.RenderFrameCore(doc, G45Effects, ms, null, null, (b, w, h) => copy = b.Take(w * h * 4).ToArray());
            if (!r.Ok) throw new InvalidOperationException("G94 kare: " + r.Errors[0]);
            return copy;
        }

        private static bool G94Same(byte[] a, byte[] b) { return a.Length == b.Length && a.SequenceEqual(b); }

        /// <summary>İzler alttan üste, içindeki öğelerle: "trk_v2:cl_1 | trk_1:fx_1,fx_2".</summary>
        private static string G94Map(EditorSession s)
        {
            return string.Join(" | ", s.Document.Tracks.Select(t => t.Id + ":" + string.Join(",", t.Items.Select(i => i.Id).Concat(t.Clips.Select(i => i.Id)).Concat(t.Texts.Select(i => i.Id)))));
        }

        // ---------------------------------------------------------------- A

        private static void G94_SecondEffectsTrack()
        {
            Section("G94-A1 ikinci effects izindeki efekt çizilir");
            EditorSession s = G94Session();
            byte[] plain = G94Frame(s.Snapshot(), 1000);
            G94Ok(s, "addTrack", "{\"kind\":\"effects\"}");
            string second = s.Document.Tracks.Last().Id;
            G94Ok(s, "addEffect", "{\"effect\":\"mono\",\"startMs\":500,\"seed\":3,\"durationMs\":2000,\"track\":\"" + second + "\"}");
            byte[] inSecond = G94Frame(s.Snapshot(), 1000);
            Check("G94 ilk effects izi boş, efekt ikinci izde: kare değişir", Compositor.IsSimple(s.Document) && !G94Same(plain, inSecond));
            EditorSession first = G94Session();
            G94Ok(first, "addEffect", "{\"effect\":\"mono\",\"startMs\":500,\"seed\":3,\"durationMs\":2000}");
            Check("G94 aynı efekt ilk izdeyken çıkan kareyle bayt bayt aynı", G94Same(inSecond, G94Frame(first.Snapshot(), 1000)));
            Check("G94 efektin dışındaki an efektsiz kareyle aynı", G94Same(G94Frame(s.Snapshot(), 4000), G94Frame(G94Session().Snapshot(), 4000)));
        }

        private static void G94_BeatsOnSecondVideo()
        {
            Section("G94-A2 arka arkaya iki video: ikinci videonun vuruşları");
            string wavB = G46FakeAudio("g94_b", 6000, 0.9, 500, 500);
            EditorSession s = G94Session();
            // md_2: vuruşları bilinen ikinci "video" (sahte analiz, ffmpeg gerekmez); zaman çizgisinde 6000–12000
            G94Ok(s, "addMedia", new JObject { ["path"] = wavB, ["kind"] = "video", ["durationMs"] = 6000, ["width"] = 320, ["height"] = 180 });
            G94Ok(s, "addClip", "{\"media\":\"md_2\",\"startMs\":6000}");
            CommandResult r = s.Execute("placeOnBeats", JObject.Parse("{\"effect\":\"flash\",\"every\":2,\"media\":\"md_2\"}"));
            List<EffectItem> fx = s.Document.AllItems().ToList();
            Check("G94 ikinci videonun vuruşlarına efekt konur, hiçbiri 'dışında' diye atlanmaz (" + fx.Count + " efekt)", r.Ok && fx.Count >= 4 && fx.All(e => e.StartMs >= 6000 && e.StartMs < 12000)
                && !r.Warnings.Any(w => w.Contains("dışında")), r.Ok ? fx.Count + " · " + string.Join("|", r.Warnings) : r.Errors[0].ToString());
            Check("G94 sınır tek yerden: son klibin bitişi (12000)", Timeline.EffectStartLimitMs(s.Document) == 12000);
            CommandResult late = s.Execute("addEffect", JObject.Parse("{\"effect\":\"flash\",\"startMs\":12000}"));
            Check("bilerek-boz: sınırın kendisi (12000) hâlâ reddedilir", !late.Ok && late.Errors[0].Code == ErrorCodes.OutOfRange);
        }

        // ---------------------------------------------------------------- B

        private static JObject G94Fx(string effect, long start, long duration, string extra = null)
        {
            var a = new JObject { ["effect"] = effect, ["startMs"] = start, ["seed"] = 3, ["durationMs"] = duration };
            if (extra != null) a.Merge(JObject.Parse(extra));
            return a;
        }

        private const string G94Free = "{\"layer\":\"free\"}";

        private static JObject G94Combo(bool free)
        {
            JObject a = JObject.Parse("{\"atMs\":1000,\"label\":\"K\",\"content\":{\"schemaVersion\":1,\"lanes\":[{\"kind\":\"effects\"},{\"kind\":\"text\"}],\"items\":["
                + "{\"type\":\"effect\",\"lane\":0,\"startMs\":0,\"effect\":\"flash\",\"seed\":9,\"intensity\":1,\"mix\":1,\"params\":{},\"envelope\":{\"attackMs\":50,\"holdMs\":300,\"decayMs\":200,\"curve\":\"exp\"}},"
                + "{\"type\":\"effect\",\"lane\":0,\"startMs\":100,\"effect\":\"mono\",\"seed\":9,\"intensity\":1,\"mix\":1,\"params\":{},\"envelope\":{\"attackMs\":50,\"holdMs\":300,\"decayMs\":200,\"curve\":\"exp\"}},"
                + "{\"type\":\"text\",\"lane\":1,\"startMs\":0,\"durationMs\":800,\"text\":\"VUR\"}]}}");
            if (free) a["layer"] = "free";
            return a;
        }

        private static void G94_FreeLayer()
        {
            Section("G94-B \"layer\":\"free\"");
            EditorSession s = G94Session();
            CommandResult r = s.Execute("addEffect", G94Fx("mono", 1000, 1000, G94Free));
            Check("G94 boş ize oturur (yeni iz açılmaz)", r.Ok && G94Map(s) == "trk_v2:cl_1 | trk_1:fx_1" && r.Warnings.Count == 0, G94Map(s));
            r = s.Execute("addEffect", G94Fx("mono", 1500, 1000, G94Free));
            Check("G94 yer doluysa üstüne yeni iz (+ uyarı), tek geri al", r.Ok && G94Map(s) == "trk_v2:cl_1 | trk_1:fx_1 | trk_3:fx_2" && r.Warnings.Any(w => w.Contains("trk_3")), G94Map(s));
            r = s.Execute("addEffect", G94Fx("mono", 2500, 500, G94Free));
            Check("G94 birden çok iz uygunsa en alttaki", r.Ok && G94Map(s) == "trk_v2:cl_1 | trk_1:fx_1,fx_3 | trk_3:fx_2", G94Map(s));
            s.Undo(); s.Undo();
            Check("G94 geri al yeni izi de kaldırır", G94Map(s) == "trk_v2:cl_1 | trk_1:fx_1");

            // yazının altında kalır
            s = G94Session();
            G94Ok(s, "addText", "{\"text\":\"A\",\"startMs\":0,\"durationMs\":3000}");
            G94Ok(s, "addTrack", "{\"kind\":\"effects\"}");   // yazının ÜSTÜNDE boş effects izi: orada kalıp seçilmemeli (yazıyı da etkilerdi), yazının altına taşınmalı
            G94Ok(s, "addEffect", G94Fx("mono", 0, 3000));
            G94Ok(s, "addEffect", G94Fx("mono", 0, 3000, G94Free));
            Check("G94 efekt yazının altında; yazının üstünde boş duran iz oraya taşınır, yeni iz açılmaz", G94Map(s) == "trk_v2:cl_1 | trk_1:fx_1 | trk_4:fx_2 | trk_t3:tx_1", G94Map(s));

            // en üstteki videonun üstü
            s = G94Session();
            G94Ok(s, "addMedia", new JObject { ["path"] = _g94B, ["durationMs"] = 6000, ["width"] = 320, ["height"] = 180 });
            G94Ok(s, "addTrack", "{\"kind\":\"video\"}");
            G94Ok(s, "moveTrack", "{\"id\":\"trk_v3\",\"index\":2}");
            G94Ok(s, "addEffect", G94Fx("mono", 0, 1000, G94Free));
            Check("G94 en üstteki videonun üstüne: alttaki boş effects izi yukarı taşınır, ortada boş iz kalmaz", G94Map(s) == "trk_v2:cl_1 | trk_v3: | trk_1:fx_1", G94Map(s));

            // kilitli ve gizli iz atlanır, varsayılan yol eskisi gibi reddeder
            foreach (string flag in new[] { "locked", "hidden" })
            {
                s = G94Session();
                G94Ok(s, "setTrack", "{\"id\":\"trk_1\",\"" + flag + "\":true}");
                r = s.Execute("addEffect", G94Fx("mono", 0, 1000, G94Free));
                CommandResult pack = s.Execute("placePack", JObject.Parse("{\"atMs\":2000,\"layer\":\"free\",\"items\":[{\"effect\":\"flash\",\"offsetMs\":0}]}"));
                Check("G94 " + flag + " izi atlar (addEffect, placePack)", r.Ok && pack.Ok && G94Map(s) == "trk_v2:cl_1 | trk_1: | trk_3:fx_1,fx_2", G94Map(s) + (r.Ok ? "" : r.Errors[0].ToString()));
            }
            s = G94Session();
            G94Ok(s, "setTrack", "{\"id\":\"trk_1\",\"locked\":true}");
            Check("bilerek-boz: 'layer' yokken kilitli ilk iz eskisi gibi TRACK_LOCKED", s.Execute("addEffect", G94Fx("mono", 0, 1000)).Errors.Any(e => e.Code == ErrorCodes.TrackLocked));

            // "sona kadar" efekt kendinden sonrasını doldurur
            s = G94Session();
            G94Ok(s, "addEffect", "{\"effect\":\"mono\",\"startMs\":2000,\"untilEnd\":true,\"layer\":\"free\"}");
            G94Ok(s, "addEffect", G94Fx("mono", 5000, 500, G94Free));
            G94Ok(s, "addEffect", G94Fx("mono", 500, 1000, G94Free));
            G94Ok(s, "addEffect", "{\"effect\":\"mono\",\"startMs\":100,\"untilEnd\":true,\"layer\":\"free\"}");
            Check("G94 sona kadar efekt dolu sayılır; öncesi boştur; yeni 'sona kadar' da sonrası boş iz ister",
                G94Map(s) == "trk_v2:cl_1 | trk_1:fx_1,fx_3 | trk_3:fx_2 | trk_4:fx_4", G94Map(s));

            // paket ve kombo: tek izde, birbirine binebilir, var olana binmez
            const string items = "\"items\":[{\"effect\":\"flash\",\"offsetMs\":0,\"seed\":1},{\"effect\":\"mono\",\"offsetMs\":50,\"seed\":2}]}";
            s = G94Session();
            G94Ok(s, "placePack", "{\"atMs\":1000,\"layer\":\"free\"," + items);
            G94Ok(s, "placePack", "{\"atMs\":1000,\"layer\":\"free\"," + items);
            Check("G94 placePack: öğeler tek izde, ikinci paket yeni ize, iki grup", G94Map(s) == "trk_v2:cl_1 | trk_1:fx_1,fx_2 | trk_3:fx_3,fx_4" && s.Document.Groups.Count == 2, G94Map(s));
            s = G94Session();
            G94Ok(s, "placeCombo", G94Combo(true));
            G94Ok(s, "placeCombo", G94Combo(true));
            Check("G94 placeCombo: ikinci kombonun efektleri kendi izinde ve yazıların altında, yazısı üstte",
                G94Map(s) == "trk_v2:cl_1 | trk_1:fx_1,fx_2 | trk_4:fx_3,fx_4 | trk_t3:tx_1 | trk_t5:tx_2", G94Map(s));
            EditorSession old = G94Session();
            G94Ok(old, "placeCombo", G94Combo(false));
            G94Ok(old, "placeCombo", G94Combo(false));
            Check("G94 'layer' yokken placeCombo eskisi gibi ilk ize biner", G94Map(old) == "trk_v2:cl_1 | trk_1:fx_1,fx_2,fx_3,fx_4 | trk_t3:tx_1 | trk_t4:tx_2", G94Map(old));

            // hatalar
            s = G94Session();
            ExpectError(s, "bilerek-boz: layer + track", "addEffect", "{\"effect\":\"mono\",\"startMs\":0,\"layer\":\"free\",\"track\":\"trk_1\"}", ErrorCodes.InvalidValue, "layer", ".layer");
            ExpectError(s, "bilerek-boz: layer + clip", "addEffect", "{\"effect\":\"mono\",\"startMs\":0,\"layer\":\"free\",\"clip\":\"cl_1\"}", ErrorCodes.InvalidValue, "layer", ".layer");
            Check("bilerek-boz: layer'ın başka değeri reddedilir", !s.Execute("addEffect", G94Fx("mono", 0, 500, "{\"layer\":\"top\"}")).Ok && !s.Document.AllItems().Any());
        }

        // ---------------------------------------------------------------- C

        /// <summary>Dört türün hepsi: v2:cl_1 (0–6 sn) | v3:cl_2 (küçük, 0–2) | 1:fx_1 (0–1), fx_2 (3–4) | t4:tx_1, tx_2 | a5:cl_3, cl_4.</summary>
        private static EditorSession G94Rich()
        {
            EditorSession s = G94Session();
            G94Ok(s, "addMedia", new JObject { ["path"] = _g94B, ["durationMs"] = 6000, ["width"] = 320, ["height"] = 180 });
            G94Ok(s, "addMedia", new JObject { ["path"] = _g94Wav, ["durationMs"] = 6000 });
            G94Ok(s, "addTrack", "{\"kind\":\"video\"}");
            G94Ok(s, "addClip", "{\"media\":\"md_2\",\"track\":\"trk_v3\",\"startMs\":0,\"outMs\":2000}");
            G94Ok(s, "setTransform", "{\"id\":\"cl_2\",\"scale\":0.4}");
            G94Ok(s, "addEffect", G94Fx("mono", 0, 1000));
            G94Ok(s, "addEffect", G94Fx("flash", 3000, 1000));
            G94Ok(s, "addText", "{\"text\":\"A\",\"startMs\":0,\"durationMs\":1000,\"transform\":{\"y\":0.1}}");
            G94Ok(s, "addText", "{\"text\":\"B\",\"startMs\":3000,\"durationMs\":1000,\"track\":\"trk_t4\"}");
            G94Ok(s, "addClip", "{\"media\":\"md_3\",\"startMs\":0,\"outMs\":1000}");
            G94Ok(s, "addClip", "{\"media\":\"md_3\",\"startMs\":3000,\"outMs\":1000,\"track\":\"trk_a5\"}");
            return s;
        }

        private static CommandResult G94Move(EditorSession s, string args) { return s.Execute("moveToLayer", JObject.Parse(args)); }

        private static List<string> G94Ids(ProjectDocument d)
        {
            return d.Tracks.SelectMany(t => t.Items.Select(i => i.Id).Concat(t.Clips.Select(i => i.Id)).Concat(t.Texts.Select(i => i.Id))).OrderBy(i => i, StringComparer.Ordinal).ToList();
        }

        /// <summary>Öğelerin izden bağımsız bütün içeriği (keyframe, maske, modülatör, tohum… dahil).</summary>
        private static string G94Contents(ProjectDocument d) { return string.Join("\n", G94Ids(d).Select(i => i + " " + G89Bare(d, i))); }

        /// <summary>Tek taşıma: beklenen iz haritası, içerik aynı, tek geri al + yinele bayt bayt, kaydet-aç aynı kare.</summary>
        private static void G94Case(string label, string[] prep, string args, string expected)
        {
            EditorSession s = G94Rich();
            foreach (string line in prep) { CommandResult pr = s.ExecuteLine(line); if (!pr.Ok) throw new InvalidOperationException(label + ": " + pr.Errors[0]); }
            string before = s.Document.ToJson(), contents = G94Contents(s.Document);
            int steps = s.HistoryPosition;
            CommandResult r = G94Move(s, args);
            string map = G94Map(s), after = s.Document.ToJson();
            bool ok = r.Ok && map == expected && G94Contents(s.Document) == contents && s.HistoryPosition == steps + 1;
            string file = Path.Combine(_g94Dir, "kayit.vfxproj");
            ProjectFile.Save(file, s.Document);
            bool frame = ok && G94Same(G94Frame(s.Snapshot(), 500), G94Frame(ProjectFile.Load(file).Document, 500));
            s.Undo();
            bool undo = s.Document.ToJson() == before;
            s.Redo();
            bool redo = s.Document.ToJson() == after;
            Check("G94 " + label, ok && frame && undo && redo, r.Ok ? map + " · kare " + frame + " geri " + undo + " yinele " + redo + " adım " + (s.HistoryPosition - steps) : r.Errors[0].ToString());
        }

        private static void G94_MoveKinds()
        {
            Section("G94-C1 moveToLayer: dört tür × var olan iz, dolu yer, yeni iz, yukarı, aşağı");
            string[] no = { };
            const string v = "trk_v2:cl_1 | trk_v3:cl_2", t = "trk_t4:tx_1,tx_2", au = "trk_a5:cl_3,cl_4", fx = "trk_1:fx_1,fx_2";
            string[] e = { "addTrack {\"kind\":\"effects\"}" }, eFull = { e[0], "addEffect {\"effect\":\"flash\",\"startMs\":500,\"seed\":1,\"track\":\"trk_6\"}" };
            G94Case("efekt → var olan boş iz", e, "{\"ids\":[\"fx_1\"],\"track\":\"trk_6\"}", v + " | trk_1:fx_2 | " + t + " | " + au + " | trk_6:fx_1");
            G94Case("efekt → dolu yer: hemen üstüne yeni iz", eFull, "{\"ids\":[\"fx_1\"],\"track\":\"trk_6\"}", v + " | trk_1:fx_2 | " + t + " | " + au + " | trk_6:fx_3 | trk_7:fx_1");
            G94Case("efekt → yeni iz (sıra 1)", no, "{\"ids\":[\"fx_1\"],\"newTrackAt\":1}", "trk_v2:cl_1 | trk_6:fx_1 | trk_v3:cl_2 | trk_1:fx_2 | " + t + " | " + au);
            G94Case("efekt yukarı: yazının üstüne", no, "{\"ids\":[\"fx_1\"],\"direction\":\"up\"}", v + " | trk_1:fx_2 | " + t + " | trk_6:fx_1 | " + au);
            G94Case("efekt aşağı: üst videonun altına", no, "{\"ids\":[\"fx_1\"],\"direction\":\"down\"}", "trk_v2:cl_1 | trk_6:fx_1 | trk_v3:cl_2 | trk_1:fx_2 | " + t + " | " + au);

            string[] vt = { "addTrack {\"kind\":\"video\"}" };
            G94Case("klip → var olan boş iz (boşalan iz kalkar)", vt, "{\"ids\":[\"cl_2\"],\"track\":\"trk_v6\"}", "trk_v2:cl_1 | trk_v6:cl_2 | " + fx + " | " + t + " | " + au);
            G94Case("klip → dolu yer", no, "{\"ids\":[\"cl_2\"],\"track\":\"trk_v2\"}", "trk_v2:cl_1 | trk_v6:cl_2 | " + fx + " | " + t + " | " + au);
            G94Case("klip → yeni iz (en üst)", no, "{\"ids\":[\"cl_2\"],\"newTrackAt\":5}", "trk_v2:cl_1 | " + fx + " | " + t + " | " + au + " | trk_v6:cl_2");
            G94Case("klip yukarı: efektin üstüne", no, "{\"ids\":[\"cl_2\"],\"direction\":\"up\"}", "trk_v2:cl_1 | " + fx + " | trk_v6:cl_2 | " + t + " | " + au);
            G94Case("klip aşağı: aynı tür ama dolu → altına yeni iz", no, "{\"ids\":[\"cl_2\"],\"direction\":\"down\"}", "trk_v6:cl_2 | trk_v2:cl_1 | " + fx + " | " + t + " | " + au);

            string[] tt = { "addTrack {\"kind\":\"text\"}" }, tFull = { tt[0], "addText {\"text\":\"C\",\"startMs\":500,\"durationMs\":500,\"track\":\"trk_t6\"}" };
            G94Case("yazı → var olan boş iz", tt, "{\"ids\":[\"tx_1\"],\"track\":\"trk_t6\"}", v + " | " + fx + " | trk_t4:tx_2 | " + au + " | trk_t6:tx_1");
            G94Case("yazı → dolu yer", tFull, "{\"ids\":[\"tx_1\"],\"track\":\"trk_t6\"}", v + " | " + fx + " | trk_t4:tx_2 | " + au + " | trk_t6:tx_3 | trk_t7:tx_1");
            G94Case("yazı → yeni iz (en alt)", no, "{\"ids\":[\"tx_1\"],\"newTrackAt\":0}", "trk_t6:tx_1 | " + v + " | " + fx + " | trk_t4:tx_2 | " + au);
            G94Case("yazı yukarı: en üstte ama izinde tek değil → kendi katmanı", no, "{\"ids\":[\"tx_1\"],\"direction\":\"up\"}", v + " | " + fx + " | trk_t4:tx_2 | trk_t6:tx_1 | " + au);
            G94Case("yazı aşağı: efektin altına", no, "{\"ids\":[\"tx_1\"],\"direction\":\"down\"}", v + " | trk_t6:tx_1 | " + fx + " | trk_t4:tx_2 | " + au);

            string[] at = { "addTrack {\"kind\":\"audio\"}" }, aFull = { at[0], "addClip {\"media\":\"md_3\",\"startMs\":500,\"outMs\":500,\"track\":\"trk_a6\"}" };
            G94Case("ses → var olan boş iz", at, "{\"ids\":[\"cl_3\"],\"track\":\"trk_a6\"}", v + " | " + fx + " | " + t + " | trk_a5:cl_4 | trk_a6:cl_3");
            G94Case("ses → dolu yer", aFull, "{\"ids\":[\"cl_3\"],\"track\":\"trk_a6\"}", v + " | " + fx + " | " + t + " | trk_a5:cl_4 | trk_a6:cl_5 | trk_a7:cl_3");
            G94Case("ses → yeni iz", no, "{\"ids\":[\"cl_3\"],\"newTrackAt\":4}", v + " | " + fx + " | " + t + " | trk_a6:cl_3 | trk_a5:cl_4");
            G94Case("ses yukarı", no, "{\"ids\":[\"cl_3\"],\"direction\":\"up\"}", v + " | " + fx + " | " + t + " | trk_a5:cl_4 | trk_a6:cl_3");
            G94Case("ses aşağı: yalnız ses izleri arasında", no, "{\"ids\":[\"cl_3\"],\"direction\":\"down\"}", v + " | " + fx + " | " + t + " | trk_a6:cl_3 | trk_a5:cl_4");
        }

        /// <summary>Üstteki küçük videonun (ölçek 0,4, ortada) içindeki ve dışındaki pikseller iki karede aynı mı?</summary>
        private static bool G94RegionSame(byte[] a, byte[] b, bool inside)
        {
            for (int y = 0; y < 180; y++)
                for (int x = 0; x < 320; x++)
                {
                    bool deep = x >= 100 && x < 220 && y >= 58 && y < 122, far = x < 92 || x >= 228 || y < 50 || y >= 130;
                    if (inside ? !deep : !far) continue;
                    int i = (y * 320 + x) * 4;
                    if (a[i] != b[i] || a[i + 1] != b[i + 1] || a[i + 2] != b[i + 2]) return false;
                }
            return true;
        }

        private static void G94_Pixels()
        {
            Section("G94-C2 üstteki video etkilenmez (ham kare)");
            EditorSession s = G94Rich();
            G94Ok(s, "removeItem", "{\"id\":\"tx_1\"}");
            G94Ok(s, "moveToLayer", "{\"ids\":[\"fx_1\"],\"direction\":\"down\"}");   // iki videonun arası
            byte[] between = G94Frame(s.Snapshot(), 500);
            string doc = s.Document.ToJson();
            EditorSession none = new EditorSession(s.Snapshot(), G45Effects, () => _now, 42);
            G94Ok(none, "removeItem", "{\"id\":\"fx_1\"}");
            byte[] plain = G94Frame(none.Snapshot(), 500);
            Check("G94 efekt arada: üst videonun pikselleri efektsiz kareyle aynı, alt video değişmiş", G94RegionSame(between, plain, true) && !G94RegionSame(between, plain, false));
            G94Ok(s, "moveToLayer", "{\"ids\":[\"fx_1\"],\"direction\":\"up\"}");
            byte[] above = G94Frame(s.Snapshot(), 500);
            Check("G94 yukarı alınca üst video da değişir, alt video aynı kalır (" + G94Map(s) + ")", !G94RegionSame(above, plain, true) && G94RegionSame(above, between, false));
            s.Undo();
            Check("G94 geri al: belge ve kare ilk hâliyle aynı", s.Document.ToJson() == doc && G94Same(G94Frame(s.Snapshot(), 500), between));
        }

        private static void G94_MoveRules()
        {
            Section("G94-C3 moveToLayer kuralları");
            // Boşalan iz ve istisnaları
            EditorSession s = G94Session();
            G94Ok(s, "addEffect", G94Fx("mono", 0, 1000));
            string before = s.Document.ToJson();
            int steps = s.HistoryPosition;
            CommandResult r = G94Move(s, "{\"ids\":[\"fx_1\"],\"direction\":\"up\"}");
            Check("G94 en üstte ve izinde tek: belge değişmez, geri al adımı açılmaz, uyarı yazılır", r.Ok && s.Document.ToJson() == before && s.HistoryPosition == steps && r.Warnings.Any(w => w.Contains("en üst")), string.Join("|", r.Warnings));
            r = G94Move(s, "{\"ids\":[\"cl_1\"],\"direction\":\"down\"}");
            Check("G94 en altta ve izinde tek: aynı", r.Ok && s.Document.ToJson() == before && r.Warnings.Any(w => w.Contains("en alt")));
            r = G94Move(s, "{\"ids\":[\"fx_1\"],\"track\":\"trk_1\"}");
            Check("G94 zaten o izde: belge değişmez + uyarı", r.Ok && s.Document.ToJson() == before && r.Warnings.Any(w => w.Contains("zaten")));

            foreach (string flag in new[] { "hidden" })
            {
                s = G94Rich();
                G94Ok(s, "setTrack", "{\"id\":\"trk_v3\",\"" + flag + "\":true}");
                G94Ok(s, "moveToLayer", "{\"ids\":[\"cl_2\"],\"newTrackAt\":5}");
                Check("G94 istisna: boşalan gizli iz kalır", G94Map(s).Contains("trk_v3: |"), G94Map(s));
            }
            foreach (string audio in new[] { "\"volume\":0.5", "\"muted\":true", "\"solo\":true" })
            {
                s = G94Rich();
                G94Ok(s, "setTrack", "{\"id\":\"trk_v3\"," + audio + "}");
                G94Ok(s, "moveToLayer", "{\"ids\":[\"cl_2\"],\"newTrackAt\":5}");
                Check("G94 istisna: ses ayarı değişmiş iz kalır (" + audio + ")", G94Map(s).Contains("trk_v3: |"), G94Map(s));
            }
            s = G94Rich();
            G94Ok(s, "addTrack", "{\"kind\":\"text\"}");
            G94Ok(s, "moveToLayer", "{\"ids\":[\"tx_1\",\"tx_2\"],\"newTrackAt\":0}");
            Check("G94 taşımadan önce de boş olan başka ize dokunulmaz, boşalan yazı izi kalkar", G94Map(s).EndsWith("| trk_t6:") && !G94Map(s).Contains("trk_t4"), G94Map(s));
            // Son effects/video izi: tek effects izi kendi sırasında kalınca (yalnız zaman kayar) kaynak yaşar; yeni ize gidince eski kalkabilir (artık son değil)
            s = G94Session();
            G94Ok(s, "addEffect", G94Fx("mono", 0, 1000));
            G94Ok(s, "moveToLayer", "{\"ids\":[\"fx_1\"],\"newTrackAt\":0}");
            G94Ok(s, "moveToLayer", "{\"ids\":[\"cl_1\"],\"newTrackAt\":2}");
            Check("G94 her zaman en az bir effects ve bir video izi kalır", G94Map(s) == "trk_3:fx_1 | trk_v4:cl_1", G94Map(s));

            // Seçimin iç düzeni
            s = G94Rich();
            G94Ok(s, "moveToLayer", "{\"ids\":[\"fx_1\",\"fx_2\"],\"direction\":\"down\",\"deltaMs\":500}");
            Check("G94 aynı izden gelenler birlikte kalır, araları (3000 ms) aynı, birlikte kayar", G94Map(s).StartsWith("trk_v2:cl_1 | trk_6:fx_1,fx_2 | trk_v3:cl_2 | trk_t4")
                && s.Document.FindItem("fx_1").StartMs == 500 && s.Document.FindItem("fx_2").StartMs == 3500, G94Map(s));
            s = G94Rich();
            G94Ok(s, "moveToLayer", "{\"ids\":[\"cl_2\",\"fx_1\",\"fx_2\"],\"direction\":\"up\"}");
            Check("G94 iki izden seçim yukarı: ikisi de yazıyı geçer, klip efektin altında kalır", G94Map(s) == "trk_v2:cl_1 | trk_t4:tx_1,tx_2 | trk_v7:cl_2 | trk_6:fx_1,fx_2 | trk_a5:cl_3,cl_4", G94Map(s));
            s = G94Rich();
            r = G94Move(s, "{\"ids\":[\"fx_1\",\"fx_2\",\"tx_1\",\"tx_2\"],\"direction\":\"up\"}");
            Check("G94 seçimin üstü zaten en uçtaysa sıra bozulmaz, belge değişmez", r.Ok && G94Map(s) == G94Map(G94Rich()), G94Map(s));
            s = G94Rich();
            G94Ok(s, "groupItems", "{\"ids\":[\"fx_1\",\"tx_2\"],\"label\":\"g\"}");
            r = G94Move(s, "{\"ids\":[\"gr_1\"],\"newTrackAt\":0}");
            Check("G94 grup kimliği üyelerine açılır; grup aynen kalır", r.Ok && G94Map(s).StartsWith("trk_6:fx_1 | trk_t7:tx_2 | trk_v2") && s.Document.GroupOf("fx_1").Items.Count == 2, G94Map(s));
            Check("G94 açılan izler createdIds'te", string.Join(",", r.CreatedIds) == "trk_6,trk_t7", string.Join(",", r.CreatedIds));

            // Keyframe, maske, modülatör, klip efekti
            s = G94Rich();
            foreach (string line in new[] { "setKeyframe {\"id\":\"fx_1\",\"path\":\"mix\",\"tMs\":0,\"v\":0.2}", "setKeyframe {\"id\":\"fx_1\",\"path\":\"mix\",\"tMs\":400,\"v\":1}",
                "setMask {\"id\":\"fx_1\",\"mask\":{\"shape\":\"ellipse\",\"w\":0.5,\"h\":0.5}}", "setModulator {\"id\":\"fx_1\",\"target\":\"intensity\",\"source\":\"lfo\",\"amount\":0.2,\"lfo\":{\"hz\":3}}",
                "addEffect {\"effect\":\"shake\",\"clip\":\"cl_2\",\"startMs\":100,\"seed\":4}", "groupItems {\"ids\":[\"fx_1\",\"cl_2\",\"fx_3\"]}" })
            { CommandResult pr = s.ExecuteLine(line); if (!pr.Ok) throw new InvalidOperationException(line + ": " + pr.Errors[0]); }
            string contents = G94Contents(s.Document), groups = JObject.Parse(s.Document.ToJson())["groups"].ToString();
            r = G94Move(s, "{\"ids\":[\"gr_1\"],\"direction\":\"up\"}");
            Check("G94 keyframe, maske, modülatör, tohum, klip efekti, grup aynen kalır (gruptaki klip efekti klibiyle gider)", r.Ok && G94Contents(s.Document) == contents
                && JObject.Parse(s.Document.ToJson())["groups"].ToString() == groups && s.Document.FindClip("cl_2").Effects.Count == 1, r.Ok ? G94Map(s) : r.Errors[0].ToString());

            // Kayma sınırları
            s = G94Rich();
            r = G94Move(s, "{\"ids\":[\"fx_2\"],\"track\":\"trk_1\",\"deltaMs\":-9000}");
            Check("G94 deltaMs 0'ın altına inmez: hedef dolu (fx_1) → yeni iz, başlangıç 0, uyarı", r.Ok && s.Document.FindItem("fx_2").StartMs == 0 && G94Map(s).Contains("trk_1:fx_1 | trk_6:fx_2") && r.Warnings.Any(w => w.Contains("-3000")), G94Map(s) + string.Join("|", r.Warnings));
            r = G94Move(s, "{\"ids\":[\"fx_2\"],\"track\":\"trk_1\",\"deltaMs\":90000}");
            Check("G94 efekt başlangıcı proje süresini aşmaz (5999)", r.Ok && s.Document.FindItem("fx_2").StartMs == 5999, s.Document.FindItem("fx_2").StartMs.ToString());
            s = G94Rich();
            G94Ok(s, "moveToLayer", "{\"ids\":[\"cl_1\",\"fx_2\"],\"newTrackAt\":5,\"deltaMs\":20000}");
            Check("G94 klip ve efekt birlikte kayınca sınır da kayar", s.Document.FindClip("cl_1").StartMs == 20000 && s.Document.FindItem("fx_2").StartMs == 23000);

            // Kilitli/gizli izin üstünden geçme
            foreach (string flag in new[] { "locked", "hidden" })
            {
                s = G94Rich();
                G94Ok(s, "addTrack", "{\"kind\":\"video\",\"index\":2}");   // v2 | v3 | v6(boş) | fx
                G94Ok(s, "setTrack", "{\"id\":\"trk_v6\",\"" + flag + "\":true}");
                G94Ok(s, "moveToLayer", "{\"ids\":[\"cl_2\"],\"direction\":\"up\"}");
                Check("G94 yukarı: " + flag + " izin içine koymaz, üstünden geçer", G94Map(s).StartsWith("trk_v2:cl_1 | trk_v6: | trk_v7:cl_2 | trk_1:"), G94Map(s));
            }
            s = G94Rich();
            G94Ok(s, "addTrack", "{\"kind\":\"video\",\"index\":3}");   // v2 | v3 | fx | v6(boş) | t4
            r = G94Move(s, "{\"ids\":[\"cl_2\"],\"direction\":\"up\"}");
            Check("G94 başka türü geçince hemen üstündeki aynı tür boş ize girer (yeni iz açmaz)", r.Ok && r.CreatedIds.Count == 0 && G94Map(s).StartsWith("trk_v2:cl_1 | trk_1:fx_1,fx_2 | trk_v6:cl_2 | trk_t4"), G94Map(s));

            // Geçişler
            s = G94Rich();
            G94Ok(s, "splitAt", "{\"id\":\"cl_1\",\"atMs\":3000}");
            G94Ok(s, "addTransition", "{\"fromClip\":\"cl_1\",\"toClip\":\"cl_5\",\"transition\":\"fade\"}");
            r = G94Move(s, "{\"ids\":[\"cl_1\",\"cl_5\"],\"newTrackAt\":5}");
            Check("G94 iki klip birlikte taşınınca geçiş de gider", r.Ok && s.Document.Tracks.Last().Transitions.Count == 1 && !r.Warnings.Any(w => w.Contains("kaldırıldı")), string.Join("|", r.Warnings));
            r = G94Move(s, "{\"ids\":[\"cl_5\"],\"direction\":\"up\"}");
            Check("G94 yalnız biri taşınınca geçiş kalkar ve uyarıda yazar; yetim geçiş yok", r.Ok && !TransitionRules.Any(s.Document) && r.Warnings.Any(w => w.Contains("tr_1") && w.Contains("kaldırıldı")), string.Join("|", r.Warnings));

            // Geçmiş adı, takma ad, addTrack index
            Check("G94 geçmiş satırı: 'moveToLayer · cl_5 bir üst katmana'", s.History.Last().Label == "moveToLayer · cl_5 bir üst katmana", s.History.Last().Label);
            s = G94Rich();
            r = s.ExecuteBatch(JArray.Parse("[{\"command\":\"addEffect\",\"as\":\"f\",\"args\":{\"effect\":\"mono\",\"startMs\":0,\"seed\":1}},{\"command\":\"moveToLayer\",\"args\":{\"ids\":[\"$f\"],\"direction\":\"down\"}}]"));
            Check("G94 Batch takma adı ids içinde çalışır", r.Ok && G94Map(s).StartsWith("trk_v2:cl_1 | trk_6:fx_3 | trk_v3"), G94Map(s));
            s = G94Session();
            G94Ok(s, "addTrack", "{\"kind\":\"effects\",\"index\":0}");
            G94Ok(s, "addTrack", "{\"kind\":\"effects\"}");
            Check("G94 addTrack index: istenen sıra; verilmezse eski yer (en üst)", G94Map(s) == "trk_3: | trk_v2:cl_1 | trk_1: | trk_4:", G94Map(s));
            ExpectError(s, "bilerek-boz: addTrack index aralık dışı", "addTrack", "{\"kind\":\"video\",\"index\":5}", ErrorCodes.OutOfRange, "0..4", ".index");
        }

        private static void G94_MoveErrors()
        {
            Section("G94-C4 bilerek-boz: moveToLayer hataları (belge değişmez)");
            EditorSession s = G94Rich();
            G94Ok(s, "addEffect", "{\"effect\":\"shake\",\"clip\":\"cl_2\",\"startMs\":100,\"seed\":4}");   // fx_3
            G94Ok(s, "addGenerator", "{\"generator\":\"gradient\",\"startMs\":0,\"seed\":1}");
            ClipItem gen = s.Document.Tracks.SelectMany(t => t.Clips).First(k => k.Generator != null);
            const string cmd = "moveToLayer";
            ExpectError(s, "başka türde iz", cmd, "{\"ids\":[\"fx_1\"],\"track\":\"trk_v2\"}", ErrorCodes.InvalidValue, "trk_1", ".track");
            ExpectError(s, "karışık türler tek ize", cmd, "{\"ids\":[\"fx_1\",\"tx_1\"],\"track\":\"trk_t4\"}", ErrorCodes.InvalidValue, "newTrackAt", ".track");
            ExpectError(s, "ses klibi video izine", cmd, "{\"ids\":[\"cl_3\"],\"track\":\"trk_v2\"}", ErrorCodes.InvalidValue, "trk_a5", ".track");
            ExpectError(s, "olmayan öğe", cmd, "{\"ids\":[\"fx_99\"],\"direction\":\"up\"}", ErrorCodes.NotFound, "fx_", ".ids[0]");
            ExpectError(s, "olmayan iz", cmd, "{\"ids\":[\"fx_1\"],\"track\":\"trk_99\"}", ErrorCodes.NotFound, "trk_", ".track");
            ExpectError(s, "iki hedef birden", cmd, "{\"ids\":[\"fx_1\"],\"track\":\"trk_1\",\"direction\":\"up\"}", ErrorCodes.InvalidValue, "tam birini", null);
            ExpectError(s, "hiç hedef yok", cmd, "{\"ids\":[\"fx_1\"]}", ErrorCodes.MissingArg, "direction", null);
            ExpectError(s, "klip içi efekt", cmd, "{\"ids\":[\"fx_3\"],\"direction\":\"up\"}", ErrorCodes.InvalidValue, "cl_2", ".ids[0]");
            ExpectError(s, "üretici öğesi", cmd, "{\"ids\":[\"" + gen.Generator.Id + "\"],\"direction\":\"up\"}", ErrorCodes.InvalidValue, gen.Id, ".ids[0]");
            ExpectError(s, "aynı kimlik iki kez", cmd, "{\"ids\":[\"fx_1\",\"fx_1\"],\"direction\":\"up\"}", ErrorCodes.InvalidValue, "bir kez", ".ids[1]");
            ExpectError(s, "newTrackAt aralık dışı", cmd, "{\"ids\":[\"fx_1\"],\"newTrackAt\":99}", ErrorCodes.OutOfRange, "geçerli aralık", ".newTrackAt");
            foreach (string bad in new[] { "{\"ids\":[],\"direction\":\"up\"}", "{\"direction\":\"up\"}", "{\"ids\":[\"fx_1\"],\"direction\":\"left\"}", "{\"ids\":[\"fx_1\"],\"newTrackAt\":-1}", "{\"ids\":[\"fx_1\"],\"direction\":\"up\",\"deltaMs\":\"beat:2\"}" })
            {
                string json = s.Document.ToJson();
                CommandResult r = G94Move(s, bad);
                Check("şema: " + bad, !r.Ok && s.Document.ToJson() == json && r.Errors[0].Message.Length > 10, r.Ok ? "hata beklenirdi" : r.Errors[0].ToString());
            }
            G94Ok(s, "groupItems", "{\"ids\":[\"fx_1\",\"tx_1\"]}");
            G94Ok(s, "setTrack", "{\"id\":\"trk_1\",\"locked\":true}");
            ExpectError(s, "kilitli kaynak", cmd, "{\"ids\":[\"fx_2\"],\"direction\":\"up\"}", ErrorCodes.TrackLocked, "setTrack");
            ExpectError(s, "kilitli kaynak (grup üyesi)", cmd, "{\"ids\":[\"gr_1\"],\"newTrackAt\":0}", ErrorCodes.TrackLocked, "setTrack");
            G94Ok(s, "setTrack", "{\"id\":\"trk_v2\",\"locked\":true}");
            ExpectError(s, "kilitli hedef", cmd, "{\"ids\":[\"cl_2\"],\"track\":\"trk_v2\"}", ErrorCodes.TrackLocked, "setTrack");
        }

        private static void G94_Random()
        {
            Section("G94-C5 rastgele 500 adım (sabit tohum)");
            EditorSession s = G94Rich();
            G94Ok(s, "splitAt", "{\"id\":\"cl_1\",\"atMs\":3000}");
            G94Ok(s, "addTransition", "{\"fromClip\":\"cl_1\",\"toClip\":\"cl_5\",\"transition\":\"fade\"}");
            G94Ok(s, "addEffect", "{\"effect\":\"mono\",\"startMs\":2000,\"seed\":1,\"untilEnd\":true}");
            G94Ok(s, "groupItems", "{\"ids\":[\"fx_1\",\"cl_2\",\"tx_2\"]}");
            List<string> ids = G94Ids(s.Document);
            // Zaman ve 'sona kadar' tutması dışında içerik hiç değişmemeli
            Func<ProjectDocument, string> body = d => System.Text.RegularExpressions.Regex.Replace(G94Contents(d), "\"(startMs|holdMs)\":\\d+", "");
            string contents = body(s.Document);
            var rnd = new Random(94);
            var stack = new Stack<string>();
            int moved = 0, undone = 0, unchanged = 0;
            string fail = null;
            for (int i = 0; i < 500 && fail == null; i++)
            {
                string before = s.Document.ToJson();
                if (stack.Count > 0 && rnd.Next(4) == 0)
                {
                    s.Undo();
                    undone++;
                    if (s.Document.ToJson() != stack.Pop()) fail = "geri al bayt bayt dönmedi, adım " + i;
                    continue;
                }
                List<string> pick = ids.OrderBy(x => rnd.Next()).Take(1 + rnd.Next(4)).ToList();
                var a = new JObject { ["ids"] = new JArray(pick) };
                if (rnd.Next(3) == 0) a["deltaMs"] = rnd.Next(-3000, 3000);
                switch (rnd.Next(4))
                {
                    case 0: a["newTrackAt"] = rnd.Next(s.Document.Tracks.Count + 1); break;
                    case 1:
                        Track home = s.Document.Tracks.First(t => G94TrackIds(t).Contains(pick[0]));
                        a["ids"] = new JArray(pick.Where(x => s.Document.Tracks.First(t => G94TrackIds(t).Contains(x)).Kind == home.Kind));
                        List<Track> same = s.Document.Tracks.Where(t => t.Kind == home.Kind).ToList();
                        a["track"] = same[rnd.Next(same.Count)].Id;
                        break;
                    default: a["direction"] = rnd.Next(2) == 0 ? "up" : "down"; break;
                }
                int steps = s.HistoryPosition;
                CommandResult r = s.Execute("moveToLayer", a);
                string now = s.Document.ToJson();
                if (!r.Ok) { fail = "adım " + i + " " + a.ToString(Newtonsoft.Json.Formatting.None) + ": " + r.Errors[0]; break; }
                if (now == before) { unchanged++; if (s.HistoryPosition != steps) fail = "değişmeyen adım geçmişe girdi " + i; }
                else { moved++; stack.Push(before); }
                ProjectLoadResult check = ProjectDocument.Parse(now);
                if (!check.Success) fail = "belge geçersiz, adım " + i + ": " + check.Errors[0];
                else if (!G94Ids(s.Document).SequenceEqual(ids)) fail = "öğe kayboldu, adım " + i;
                else if (body(s.Document) != contents) fail = "içerik değişti, adım " + i;
                else if (s.Document.Tracks.Any(t => t.Clips.Any(k => Timeline.OverlapWith(t, k.StartMs, Timeline.ClipLengthMs(k), k.Id) != null) || t.Texts.Any(x => Timeline.OverlapWith(t, x.StartMs, x.DurationMs, x.Id) != null)))
                    fail = "klip/yazı bindi, adım " + i;
                else if (!s.Document.Tracks.Any(t => t.Kind == "effects") || !s.Document.Tracks.Any(t => t.Kind == "video")) fail = "son effects/video izi kalktı, adım " + i;
                else if (s.Document.Tracks.Any(t => t.Transitions.Any(x => TransitionRules.Window(t, x) == null))) fail = "yetim geçiş, adım " + i;
            }
            Check("G94 500 adım: " + moved + " taşıma, " + undone + " geri al, " + unchanged + " değişmeyen; belge hep geçerli, öğe kaybı ve binme yok", fail == null && moved > 200 && undone > 50, fail);
        }

        private static IEnumerable<string> G94TrackIds(Track t) { return t.Items.Select(i => i.Id).Concat(t.Clips.Select(i => i.Id)).Concat(t.Texts.Select(i => i.Id)); }
    }
}
