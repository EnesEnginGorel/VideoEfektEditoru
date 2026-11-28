using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Render;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G69: "Çizgi roman" yazı stili (halo, tiltDeg, popShake), niyet komutları hitFrame ve placeTransitionsOnBeats.
    // Her grupta en az bir "bilerek-boz:" kontrolü vardır: bilinen KÖTÜ girdi reddedilmeli, bilinen İYİ geçmeli.
    internal static partial class Program
    {
        private static void T_G69()
        {
            _g46Dir = Path.Combine(_outDir, "G69");
            Directory.CreateDirectory(_g46Dir);
            _g45Dir = _g46Dir;
            G69_Style();
            G69_HitNoFreeze();
            G69_HitFreeze();
            G69_HitErrors();
            G69_BeatTransitions();
            G69_BeatTransitionErrors();
        }

        // ---------------------------------------------------------------- yardımcılar

        /// <summary>20 sn'lik video klibi (sahte dosya: komutlar dosyayı açmaz) + istenirse vuruşları bilinen sahte ses (periodMs aralıklı, ilk vuruş 500 ms).</summary>
        private static EditorSession G69Session(out string clipId, long periodMs = 500, double confidence = 0.9, bool audio = true)
        {
            EditorSession s = G45Videoless(20000);
            CommandResult m = s.Execute("addMedia", new JObject { ["path"] = Path.Combine(_g46Dir, "video.mp4"), ["durationMs"] = 20000, ["width"] = 1920, ["height"] = 1080 });
            if (!m.Ok) throw new InvalidOperationException("addMedia: " + m.Errors[0]);
            CommandResult c = s.Execute("addClip", new JObject { ["media"] = m.CreatedIds[0], ["startMs"] = 0 });
            if (!c.Ok) throw new InvalidOperationException("addClip: " + c.Errors[0]);
            clipId = c.CreatedIds[0];
            if (audio)
            {
                string wav = G46FakeAudio("vurus_" + periodMs + "_" + (int)(confidence * 100), 20000, confidence, 500, periodMs);
                CommandResult am = s.Execute("addMedia", new JObject { ["path"] = wav, ["durationMs"] = 20000 });
                if (!am.Ok) throw new InvalidOperationException("addMedia (ses): " + am.Errors[0]);
                CommandResult ac = s.Execute("addClip", new JObject { ["media"] = am.CreatedIds[0], ["startMs"] = 0 });
                if (!ac.Ok) throw new InvalidOperationException("addClip (ses): " + ac.Errors[0]);
            }
            Tick(5000);
            return s;
        }

        private static Track G69Video(EditorSession s) { return s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind); }

        private static List<ClipItem> G69Clips(EditorSession s) { return G69Video(s).Clips.OrderBy(c => c.StartMs).ToList(); }

        private static string G69Err(CommandResult r) { return r.Ok ? "" : r.Errors[0].ToString(); }

        private static string G69Env(EffectItem e) { return e.Envelope.AttackMs + "/" + e.Envelope.HoldMs + "/" + e.Envelope.DecayMs; }

        // ---------------------------------------------------------------- 1. yazı stili

        private static void G69_Style()
        {
            Section("G69-1 'Çizgi roman' yazı stili: halo, tiltDeg, popShake");
            TextStyles.Preset p = TextStyles.Find("Çizgi roman");
            Check("G69 hazır stil 'Çizgi roman' listede SONDA (eski 6 sırasıyla önde)",
                p != null && TextStyles.All.Last() == p && TextStyles.All.Take(6).Select(x => x.Name).SequenceEqual(new[] { "Altyazı", "Başlık", "Kelime vurgusu", "Kutulu", "Neon", "Alt bant" }),
                string.Join(", ", TextStyles.Names));
            Check("G69 takma ad 'comic' (büyük/küçük harf duyarsız) aynı stil", TextStyles.Find("comic") == p && TextStyles.Find("COMIC") == p);
            var errs = new List<EngineError>();
            TextStyleSpec st = TextStyleSpec.Parse(p.Style, "style", errs);
            Check("G69 stil değerleri: Anton, BÜYÜK, #FFD400, siyah kontur 8, beyaz hale, −8°, giriş popShake",
                errs.Count == 0 && st.Font == "Anton" && st.Case == "upper" && st.Rgb == 0xFFD400 && st.Stroke.Rgb == 0 && st.Stroke.WidthPx == 8
                && st.Halo != null && st.Halo.Rgb == 0xFFFFFF && st.Halo.WidthPx > 0 && st.TiltDeg == -8 && st.In.Kind == "popShake" && st.In.Ms == 220 && st.In.Curve == "outBack",
                string.Join("; ", errs.Select(e => e.Message)));
            string id;
            EditorSession s = G69Session(out id, audio: false);
            string tx = s.Execute("addText", new JObject { ["text"] = "pow", ["startMs"] = 0, ["durationMs"] = 1000 }).CreatedIds[0];
            CommandResult ap = s.Execute("applyTextStyle", new JObject { ["id"] = tx, ["style"] = "comic" });
            Check("G69 applyTextStyle comic → stil hazır stile eşit", ap.Ok && JToken.DeepEquals(s.Document.FindText(tx).Style, p.Style), G69Err(ap));
            CommandResult set = s.Execute("setTextStyle", new JObject { ["id"] = tx, ["style"] = new JObject { ["halo"] = new JObject { ["widthPx"] = 12 }, ["tiltDeg"] = 5 } });
            Check("G69 setTextStyle halo/tiltDeg birleşir (renk korunur)", set.Ok && (double)s.Document.FindText(tx).Style["halo"]["widthPx"] == 12 && (string)s.Document.FindText(tx).Style["halo"]["color"] == "#FFFFFF"
                && (double)s.Document.FindText(tx).Style["tiltDeg"] == 5, G69Err(set));
            string json = s.Document.ToJson();
            string proj = Path.Combine(_g46Dir, "stil.vfxproj");
            ProjectFile.Save(proj, s.Document);
            ProjectLoadResult back = ProjectFile.Load(proj);
            Check("G69 belge aç-kaydet aynı (halo/tiltDeg/popShake korunur)", back.Success && JToken.DeepEquals(back.Document.FindText(tx).Style, s.Document.FindText(tx).Style));
            ExpectError(s, "bilerek-boz: tiltDeg 90 → aralık hatası", "setTextStyle", "{\"id\":\"" + tx + "\",\"style\":{\"tiltDeg\":90}}", "OUT_OF_RANGE", "-45..45");
            ExpectError(s, "bilerek-boz: halo widthPx 200 → aralık hatası", "setTextStyle", "{\"id\":\"" + tx + "\",\"style\":{\"halo\":{\"widthPx\":200}}}", "OUT_OF_RANGE", "0..100");
            ExpectError(s, "bilerek-boz: çıkışta popShake yok → geçerli değerler", "setTextStyle", "{\"id\":\"" + tx + "\",\"style\":{\"out\":{\"kind\":\"popShake\"}}}", "INVALID_VALUE", "fade");

            double dx0, dy0, r0, dx1, dy1, r1, dxa, dya, ra, ox, oy, or_;
            TextRendererShake("tx_1", 5, out dx0, out dy0, out r0);
            TextRendererShake("tx_1", 40, out dx1, out dy1, out r1);
            TextRendererShake("tx_1", 5, out dxa, out dya, out ra);
            Check("G69 titreme: iki karede iki farklı, sıfırdan büyük kayma; aynı girdi aynı sonuç",
                Math.Abs(Math.Sqrt(dx0 * dx0 + dy0 * dy0) - 14) < 0.01 && Math.Sqrt((dx0 - dx1) * (dx0 - dx1) + (dy0 - dy1) * (dy0 - dy1)) > 14 && r0 != r1 && dx0 == dxa && dy0 == dya && r0 == ra);
            TextRendererShake("tx_1", -1, out ox, out oy, out or_);
            bool before = ox == 0 && oy == 0 && or_ == 0;
            TextRendererShake("tx_1", 70, out ox, out oy, out or_);
            Check("G69 titreme yalnız pop'tan sonraki 2 karede (öncesi ve 66,7 ms sonrası 0)", before && ox == 0 && oy == 0 && or_ == 0);
            TextRendererShake("tx_2", 5, out ox, out oy, out or_);
            Check("G69 titreme yönü yazı kimliğinden: tx_1 ≠ tx_2", ox != dx0 || oy != dy0);
        }

        /// <summary>TextRenderer.Shake internal'dır: yansıma ile çağrılır.</summary>
        private static void TextRendererShake(string id, double sinceMs, out double dx, out double dy, out double deg)
        {
            var type = typeof(RenderService).Assembly.GetType("MyProject.Engine.Render.TextRenderer", true);
            var m = type.GetMethod("Shake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var args = new object[] { id, sinceMs, 0.0, 0.0, 0.0 };
            m.Invoke(null, args);
            dx = (double)args[2]; dy = (double)args[3]; deg = (double)args[4];
        }

        // ---------------------------------------------------------------- 2. hitFrame (dondurmasız)

        private static void G69_HitNoFreeze()
        {
            Section("G69-2 hitFrame freeze:false (dondurmadan)");
            string cl;
            EditorSession s = G69Session(out cl, audio: false);
            string before = s.Document.ToJson();
            int hist = s.History.Count;
            CommandResult r = s.Execute("hitFrame", new JObject { ["atMs"] = 3200, ["freeze"] = false });
            ClipItem clip = s.Document.FindClip(cl);
            Check("G69 hitFrame Ok; zaman çizgisi kaymadı (tek klip, 0–20000)", r.Ok && G69Clips(s).Count == 1 && Timeline.ClipEndMs(clip) == 20000, G69Err(r));
            var fx = clip.Effects.ToList();
            Check("G69 klip efektleri sırayla posterize → zoompunch → radialburst → flash, hepsi 3200 ms'de",
                fx.Select(e => e.Effect).SequenceEqual(new[] { "posterize", "zoompunch", "radialburst", "flash" }) && fx.All(e => e.StartMs == 3200),
                string.Join(",", fx.Select(e => e.Effect + "@" + e.StartMs)));
            Check("G69 zarflar 400 ms'lik darbeye sığar: posterize 0/400/0, zoom 40/0/260, patlama 60/170/170, flaş 30/0/180",
                fx.Count == 4 && G69Env(fx[0]) == "0/400/0" && G69Env(fx[1]) == "40/0/260" && G69Env(fx[2]) == "60/170/170" && G69Env(fx[3]) == "30/0/180" && Math.Abs(fx[3].Intensity - 0.8) < 1e-9,
                string.Join(" ", fx.Select(e => G69Env(e))));
            TextItem t = s.Document.Tracks.SelectMany(x => x.Texts).SingleOrDefault();
            Check("G69 yazı 'POW!' 3200–3600, ortada, Çizgi roman stilinde, videonun üstündeki izde",
                t != null && t.Text == "POW!" && t.StartMs == 3200 && t.DurationMs == 400 && t.Transform.X == 0.5 && t.Transform.Y == 0.5 && JToken.DeepEquals(t.Style, TextStyles.Find("comic").Style)
                && s.Document.Tracks.FindIndex(x => x.Texts.Contains(t)) > s.Document.Tracks.IndexOf(G69Video(s)));
            Check("G69 createdIds 4 efekt + yazı; geçmiş tek adım 'hitFrame · darbe karesi 3,2 sn'",
                r.CreatedIds.Count == 5 && s.History.Count == hist + 1 && s.History.Last().Label == "hitFrame · darbe karesi 3,2 sn", string.Join(",", r.CreatedIds) + " | " + s.History.Last().Label);
            s.Undo();
            Check("G69 tek geri al: belge bayt bayt önceki (efektler, yazı, yazı izi gider)", s.Document.ToJson() == before);

            CommandResult h = s.Execute("hitFrame", new JObject { ["atMs"] = 5000, ["freeze"] = false, ["look"] = "halftone", ["text"] = "", ["freezeMs"] = 100 });
            var f2 = s.Document.FindClip(cl).Effects;
            Check("G69 look halftone + boş yazı + 100 ms: halftone var, yazı yok, zarflar geçerli (toplam ≤ 100)",
                h.Ok && f2.Any(e => e.Effect == "halftone") && !f2.Any(e => e.Effect == "posterize") && !s.Document.Tracks.SelectMany(x => x.Texts).Any() && f2.All(e => e.Envelope.TotalMs <= 100 && e.Envelope.TotalMs > 0),
                G69Err(h) + " " + string.Join(" ", f2.Select(e => e.Effect + " " + G69Env(e))));
            s.Undo();
            CommandResult h2 = s.Execute("hitFrame", new JObject { ["atMs"] = 1000, ["freeze"] = false, ["text"] = "bam", ["style"] = "Neon", ["freezeMs"] = 10000 });
            Check("G69 özel yazı + stil 'Neon' + 10 sn: Ok", h2.Ok && s.Document.Tracks.SelectMany(x => x.Texts).Single().Text == "bam" && JToken.DeepEquals(s.Document.Tracks.SelectMany(x => x.Texts).Single().Style, TextStyles.Find("Neon").Style), G69Err(h2));
            CommandResult h3 = s.Execute("hitFrame", new JObject { ["atMs"] = 12000, ["freeze"] = false });
            Check("G69 ikinci darbe aynı boş yazı izini kullanır (yeni iz açmaz)", h3.Ok && s.Document.Tracks.Count(x => x.Kind == ProjectDocument.TextKind) == 1 && s.Document.Tracks.SelectMany(x => x.Texts).Count() == 2, G69Err(h3));

            // en üstteki video klibi: ikinci video izine bindirme klibi
            string md = s.Document.MediaPool.First(x => x.Kind == MediaRef.VideoKind).Id;
            string topTrack = s.Execute("addTrack", new JObject { ["kind"] = "video" }).CreatedIds[0];
            string top = s.Execute("addClip", new JObject { ["media"] = md, ["startMs"] = 15000, ["inMs"] = 0, ["outMs"] = 2000, ["track"] = topTrack }).CreatedIds[0];
            CommandResult h4 = s.Execute("hitFrame", new JObject { ["atMs"] = 16000, ["freeze"] = false });
            Check("G69 clip verilmezse atMs'teki EN ÜSTTEKİ video klibi", h4.Ok && s.Document.FindClip(top).Effects.Count == 4 && s.Document.FindClip(top).Effects[0].StartMs == 1000, G69Err(h4));
            CommandResult h5 = s.Execute("hitFrame", new JObject { ["atMs"] = 16000, ["freeze"] = false, ["clip"] = cl, ["text"] = "" });
            Check("G69 clip verilirse o klip (alttaki)", h5.Ok && s.Document.FindClip(cl).Effects.Any(e => e.StartMs == 16000), G69Err(h5));
        }

        // ---------------------------------------------------------------- 3. hitFrame (donmuş)

        private static void G69_HitFreeze()
        {
            Section("G69-3 hitFrame (G68 freezeFrame ile donmuş parça)");
            string cl;
            EditorSession s = G69Session(out cl, audio: false);
            string before = s.Document.ToJson();
            int hist = s.History.Count;
            CommandResult r = s.Execute("hitFrame", new JObject { ["atMs"] = 3200 });
            var clips = G69Clips(s);
            Check("G69 400 ms'lik donmuş parça: 0–3200 · donmuş 3200–3600 · sağ 3600–20400",
                r.Ok && clips.Count == 3 && Timeline.ClipEndMs(clips[0]) == 3200 && clips[1].FreezeAtMs.HasValue && clips[1].StartMs == 3200 && Timeline.ClipLengthMs(clips[1]) == 400
                && clips[2].StartMs == 3600 && Timeline.ClipEndMs(clips[2]) == 20400, G69Err(r) + " " + string.Join(" ", clips.Select(c => c.StartMs + "–" + Timeline.ClipEndMs(c))));
            if (!r.Ok || clips.Count != 3) return;
            ClipItem frozen = clips[1];
            Check("G69 donmuş kare darbe anının karesi (3200 ms ±34)", Math.Abs(frozen.FreezeAtMs.Value - 3200) <= 34, frozen.FreezeAtMs + "");
            Check("G69 efektler DONMUŞ parçada, 0'da; öteki parçalarda efekt yok",
                frozen.Effects.Select(e => e.Effect).SequenceEqual(new[] { "posterize", "zoompunch", "radialburst", "flash" }) && frozen.Effects.All(e => e.StartMs == 0) && clips[0].Effects.Count == 0 && clips[2].Effects.Count == 0);
            TextItem t = s.Document.Tracks.SelectMany(x => x.Texts).Single();
            Check("G69 yazı donmuş parça boyunca (3200, 400 ms)", t.StartMs == 3200 && t.DurationMs == 400);
            Check("G69 createdIds[0] = donmuş parça, [1] = sağ parça; geçmiş tek adım", r.CreatedIds[0] == frozen.Id && r.CreatedIds[1] == clips[2].Id && s.History.Count == hist + 1, string.Join(",", r.CreatedIds));
            s.Undo();
            Check("G69 tek geri al: donmuş parça + efektler + yazı tamamen kalkar (belge bayt bayt önceki)", s.Document.ToJson() == before);
            s.Redo();
            Check("G69 yinele: aynı belge geri", G69Clips(s).Count == 3);
            s.Undo();

            CommandResult edge = s.Execute("hitFrame", new JObject { ["atMs"] = 0 });
            var ec = G69Clips(s);
            Check("G69 klibin ilk anında (vuruş = kesme): dondurma bir kare içeri alınır + uyarı",
                edge.Ok && ec.Count == 3 && ec[1].FreezeAtMs.HasValue && ec[1].StartMs == 34 && edge.Warnings.Any(w => w.Contains("ucunda")), G69Err(edge) + " " + string.Join("|", edge.Warnings));
            s.Undo();
            // bilerek-boz: dondurmalı sonuç ile dondurmasız sonuç aynı OLAMAZ
            s.Execute("hitFrame", new JObject { ["atMs"] = 3200, ["freeze"] = false });
            Check("bilerek-boz: freeze:false donmuş parça üretmez", G69Clips(s).Count == 1 && !G69Clips(s).Any(c => c.FreezeAtMs.HasValue));
            s.Undo();

            // görüntü klibi: zaten sabit → dondurulmaz, uyarı
            string track = s.Execute("addTrack", new JObject { ["kind"] = "video" }).CreatedIds[0];
            CommandResult am = s.Execute("addMedia", new JObject { ["path"] = G45Png(), ["kind"] = "image", ["width"] = 320, ["height"] = 180 });
            string img = s.Execute("addClip", new JObject { ["media"] = am.CreatedIds[0], ["startMs"] = 8000, ["durationMs"] = 2000, ["track"] = track }).CreatedIds[0];
            CommandResult ri = s.Execute("hitFrame", new JObject { ["atMs"] = 9000 });
            Check("G69 görüntü klibi dondurulmaz (uyarı), efektler ona konur, süre değişmez",
                ri.Ok && ri.Warnings.Any(w => w.Contains("dondurulmadı")) && s.Document.FindClip(img).Effects.Count == 4 && Timeline.ClipLengthMs(s.Document.FindClip(img)) == 2000, G69Err(ri));
        }

        private static void G69_HitErrors()
        {
            Section("G69-4 hitFrame hataları (anlaşılır + belge değişmez)");
            string cl;
            EditorSession s = G69Session(out cl, audio: false);
            ExpectError(s, "bilerek-boz: atMs'te video klibi yok → klip listesi", "hitFrame", "{\"atMs\":25000}", "NOT_FOUND", cl, "atMs");
            ExpectError(s, "bilerek-boz: olmayan klip → öneri", "hitFrame", "{\"atMs\":1000,\"clip\":\"cl_99\"}", "NOT_FOUND", cl, "clip");
            ExpectError(s, "bilerek-boz: atMs klibin dışında", "hitFrame", "{\"atMs\":20000,\"clip\":\"" + cl + "\"}", "OUT_OF_RANGE", cl, "atMs");
            ExpectError(s, "bilerek-boz: bilinmeyen yazı stili → comic önerilir", "hitFrame", "{\"atMs\":1000,\"style\":\"komik\"}", "NOT_FOUND", "comic", "style");
            ExpectError(s, "bilerek-boz: freezeMs 50 → aralık", "hitFrame", "{\"atMs\":1000,\"freezeMs\":50}", "OUT_OF_RANGE", "100", "freezeMs");
            ExpectError(s, "bilerek-boz: look 'sketch' → geçerli değerler", "hitFrame", "{\"atMs\":1000,\"look\":\"sketch\"}", "INVALID_VALUE", "posterize", "look");
            ExpectError(s, "bilerek-boz: atMs yok", "hitFrame", "{}", "MISSING_ARG", null, "atMs");
            s.Execute("setTrack", new JObject { ["id"] = G69Video(s).Id, ["locked"] = true });
            string before = s.Document.ToJson();
            CommandResult locked = s.Execute("hitFrame", new JObject { ["atMs"] = 1000 });
            Check("bilerek-boz: kilitli iz → reddedilir, belge aynı", !locked.Ok && s.Document.ToJson() == before, locked.Ok ? "hata beklenirdi" : locked.Errors[0].ToString());
        }

        // ---------------------------------------------------------------- 5. placeTransitionsOnBeats

        private static void G69_BeatTransitions()
        {
            Section("G69-5 placeTransitionsOnBeats: böl + geçiş");
            string cl;
            EditorSession s = G69Session(out cl);   // 120 BPM: 500, 1000, …; ölçü başları 500, 2500, … 18500
            string before = s.Document.ToJson();
            int hist = s.History.Count;
            CommandResult r = s.Execute("placeTransitionsOnBeats", new JObject { ["transition"] = "push", ["every"] = 4 });
            var clips = G69Clips(s);
            var trs = G69Video(s).Transitions;
            Check("G69 every 4: 10 ölçü başında bölme → 11 klip, 10 'push' geçişi", r.Ok && clips.Count == 11 && trs.Count == 10 && trs.All(x => x.Transition == "push"), G69Err(r) + " klip " + clips.Count + ", geçiş " + trs.Count);
            long[] want = Enumerable.Range(0, 10).Select(i => 500L + i * 2000).ToArray();
            Check("G69 kesimler tam vuruşlarda ve klipler bitişik", clips.Skip(1).Select(c => c.StartMs).SequenceEqual(want) && clips.Zip(clips.Skip(1), (a, b) => Timeline.ClipEndMs(a) == b.StartMs).All(x => x),
                string.Join(",", clips.Select(c => c.StartMs)));
            Check("G69 kaynak süreklidir: toplam süre aynı, sağ parçanın inMs'i sol parçanın outMs'i", Timeline.ClipEndMs(clips.Last()) == 20000 && clips.Zip(clips.Skip(1), (a, b) => a.OutMs == b.InMs).All(x => x));
            Check("G69 createdIds = 10 klip + 10 geçiş; geçmiş tek adım", r.CreatedIds.Count == 20 && s.History.Count == hist + 1 && s.History.Last().Label == "placeTransitionsOnBeats · 10 geçiş (10 bölme)", s.History.Last().Label);
            Check("G69 varsayılan süre kısa ilk parçaya göre (500 ms parça → 400), diğerleri geçişin varsayılanı; 'kısa' uyarısı yok",
                trs.First(x => x.FromClip == cl).DurationMs == 400 && trs.Skip(1).All(x => x.DurationMs == TransitionLibrary.Resolve("push").Meta.DurationMs) && !r.Warnings.Any(w => w.Contains("kısa klipler")),
                string.Join(",", trs.Select(x => x.DurationMs)) + " | " + string.Join("|", r.Warnings));
            CommandResult again = s.Execute("placeTransitionsOnBeats", new JObject { ["transition"] = "push" });
            Check("G69 ikinci kez: yeni bölme yok, geçiş eklenmez, geçmişe adım yok, 'zaten geçiş' uyarısı", again.Ok && G69Clips(s).Count == 11 && s.History.Count == hist + 1 && again.Warnings.Any(w => w.Contains("zaten geçiş")), G69Err(again));
            s.Undo();
            Check("G69 tek geri al: belge bayt bayt ilk hâl", s.Document.ToJson() == before);

            CommandResult def = s.Execute("placeTransitionsOnBeats", new JObject { ["transition"] = "whip" });
            Check("G69 every verilmezse 4 (ölçü başı)", def.Ok && G69Clips(s).Count == 11, G69Err(def));
            s.Undo();
            CommandResult range = s.Execute("placeTransitionsOnBeats", new JObject { ["transition"] = "dipwhite", ["every"] = 4, ["fromMs"] = 4000, ["toMs"] = 9000, ["durationMs"] = 200 });
            Check("G69 fromMs/toMs: yalnız 4500, 6500, 8500; verilen süre uygulanır", range.Ok && G69Clips(s).Skip(1).Select(c => c.StartMs).SequenceEqual(new long[] { 4500, 6500, 8500 }) && G69Video(s).Transitions.All(x => x.DurationMs == 200), G69Err(range));
            s.Undo();
            CommandResult all = s.Execute("placeTransitionsOnBeats", new JObject { ["transition"] = "zoomin", ["every"] = 1 });
            Check("G69 every 1: 39 vuruş → 40 klip, süreler parçaya sığar (≤ 400)", all.Ok && G69Clips(s).Count == 40 && G69Video(s).Transitions.Count == 39 && G69Video(s).Transitions.All(x => x.DurationMs <= 400) && !all.Warnings.Any(w => w.Contains("kısa klipler")), G69Err(all));
            s.Undo();
            CommandResult fade = s.Execute("placeTransitionsOnBeats", new JObject { ["transition"] = "fade", ["every"] = 8 });
            Check("G69 every 8 + fade: aynı klibin parçaları arasında görünmez uyarısı", fade.Ok && fade.Warnings.Any(w => w.Contains("gözle görünmez")), string.Join("|", fade.Warnings));
            s.Undo();

            // hazır kesme 100 ms içinde: yeniden bölünmez, o kesmeye geçiş konur
            s.Execute("splitAt", new JObject { ["id"] = cl, ["atMs"] = 2560 });
            CommandResult near = s.Execute("placeTransitionsOnBeats", new JObject { ["transition"] = "push", ["every"] = 4, ["toMs"] = 5000 });
            var nc = G69Clips(s);
            Check("G69 vuruşa 60 ms uzaktaki hazır kesme kullanılır (2500'de ikinci bölme yok)", near.Ok && nc.Select(c => c.StartMs).SequenceEqual(new long[] { 0, 500, 2560, 4500 }) && G69Video(s).Transitions.Count == 3, G69Err(near) + " " + string.Join(",", nc.Select(c => c.StartMs)));
            s.Undo(); s.Undo();

            // klibin sonundaki geçiş bölünce sağ parçaya taşınır
            string right = s.Execute("splitAt", new JObject { ["id"] = cl, ["atMs"] = 10000 }).CreatedIds[0];
            string oldTr = s.Execute("addTransition", new JObject { ["fromClip"] = cl, ["toClip"] = right, ["transition"] = "circle" }).CreatedIds[0];
            CommandResult keep = s.Execute("placeTransitionsOnBeats", new JObject { ["transition"] = "push", ["every"] = 4 });
            TransitionItem kept = G69Video(s).Transitions.FirstOrDefault(x => x.Id == oldTr);
            ClipItem keptFrom = kept == null ? null : s.Document.FindClip(kept.FromClip);
            Check("G69 var olan geçiş korunur: bölünen klibin son parçasına bağlanır (8500–10000), 'kaldırıldı' uyarısı yok",
                keep.Ok && kept != null && kept.Transition == "circle" && kept.ToClip == right && keptFrom.StartMs == 8500 && Timeline.ClipEndMs(keptFrom) == 10000 && !keep.Warnings.Any(w => w.Contains("kaldırıldı")),
                G69Err(keep) + " " + string.Join("|", keep.Warnings));
            s.Undo();

            // Batch: geçiş + darbe karesi tek geri al
            string whole = s.Document.ToJson();
            CommandResult bt = s.ExecuteBatch(new JArray(
                new JObject { ["command"] = "placeTransitionsOnBeats", ["args"] = new JObject { ["transition"] = "push" } },
                new JObject { ["command"] = "hitFrame", ["args"] = new JObject { ["atMs"] = 4500 } }));
            Check("G69 Batch (geçişler + darbe karesi vuruşta) Ok", bt.Ok, G69Err(bt));
            s.Undo();
            Check("G69 Batch tek geri al: bayt bayt ilk hâl", s.Document.ToJson() == whole);
        }

        private static void G69_BeatTransitionErrors()
        {
            Section("G69-6 placeTransitionsOnBeats hataları");
            string cl;
            EditorSession s = G69Session(out cl);
            ExpectError(s, "bilerek-boz: bilinmeyen geçiş → öneri", "placeTransitionsOnBeats", "{\"transition\":\"pus\"}", "UNKNOWN_EFFECT", "push", "transition");
            ExpectError(s, "bilerek-boz: every 3 → 1/2/4/8", "placeTransitionsOnBeats", "{\"transition\":\"push\",\"every\":3}", "INVALID_VALUE", "4", "every");
            ExpectError(s, "bilerek-boz: toMs ≤ fromMs", "placeTransitionsOnBeats", "{\"transition\":\"push\",\"fromMs\":5000,\"toMs\":4000}", "OUT_OF_RANGE", "fromMs", "toMs");
            ExpectError(s, "bilerek-boz: olmayan iz", "placeTransitionsOnBeats", "{\"transition\":\"push\",\"track\":\"trk_v9\"}", "NOT_FOUND", null, "track");
            string none;
            EditorSession silent = G69Session(out none, audio: false);
            CommandResult na = silent.Execute("placeTransitionsOnBeats", new JObject { ["transition"] = "push" });
            Check("bilerek-boz: vuruş analizi yok → anlaşılır hata, belge aynı", !na.Ok && na.Errors[0].Message.Length > 0 && G69Clips(silent).Count == 1, na.Ok ? "hata beklenirdi" : na.Errors[0].ToString());
            EditorSession low = G69Session(out none, 500, 0.1);
            ExpectError(low, "bilerek-boz: güven 0,1 → hata (minConfidence ipucu)", "placeTransitionsOnBeats", "{\"transition\":\"push\"}", AnalysisReports.LowConfidenceCode, "minConfidence", "minConfidence");
            Check("G69 minConfidence 0 ile aynı proje kesilir", low.Execute("placeTransitionsOnBeats", new JObject { ["transition"] = "push", ["minConfidence"] = 0 }).Ok && G69Clips(low).Count > 1);
            EditorSession dense = G69Session(out none, 50);   // 20 sn'de ≈ 388 vuruş
            ExpectError(dense, "bilerek-boz: 200'den çok kesim → hata + öneri", "placeTransitionsOnBeats", "{\"transition\":\"push\",\"every\":1}", "OUT_OF_RANGE", "every 2", "every");
            Check("G69 aynı yoğun seste every 4 (≤ 200) çalışır", dense.Execute("placeTransitionsOnBeats", new JObject { ["transition"] = "push", ["every"] = 4 }).Ok);
            s.Execute("setTrack", new JObject { ["id"] = G69Video(s).Id, ["locked"] = true });
            string before = s.Document.ToJson();
            CommandResult locked = s.Execute("placeTransitionsOnBeats", new JObject { ["transition"] = "push" });
            Check("bilerek-boz: kilitli video izi → reddedilir, belge aynı", !locked.Ok && s.Document.ToJson() == before, locked.Ok ? "hata beklenirdi" : locked.Errors[0].ToString());
        }
    }
}
