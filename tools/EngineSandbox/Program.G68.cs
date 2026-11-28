using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G68 klip zamanı: hız rampaları, kare dondurma, ters oynatma (komut/model düzeyi; görüntü karşılaştırmaları RenderSandbox'ta).
    // Her grupta en az bir "bilerek-boz:" kontrolü.
    internal static partial class Program
    {
        private static void T_G68()
        {
            G68_Ramps();
            G68_RampRangeAndRipple();
            G68_Freeze();
            G68_Reverse();
            G68_CopyAndJson();
            G68_DescribeLint();
        }

        /// <summary>30 fps, 20 sn'lik video medyası (dosya gerekmez), cl_1 = [1000, 5000) kaynak 0 ms'de; cl_2 hemen ardında 2000 ms.</summary>
        private static EditorSession G68Session()
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), G65Effects, null, 1);
            G68Run(s, "addMedia", new JObject { ["path"] = "C:\\yok\\g68.mp4", ["durationMs"] = 20000, ["width"] = 640, ["height"] = 360, ["hasAudio"] = true });
            G68Run(s, "addClip", new JObject { ["media"] = "md_1", ["startMs"] = 0, ["inMs"] = 1000, ["outMs"] = 5000 });
            G68Run(s, "addClip", new JObject { ["media"] = "md_1", ["startMs"] = 4000, ["inMs"] = 8000, ["outMs"] = 10000 });
            return s;
        }

        private static CommandResult G68Run(EditorSession s, string command, JObject args)
        {
            CommandResult r = s.Execute(command, args);
            if (!r.Ok) Check("kurulum komutu " + command, false, string.Join("; ", r.Errors.Select(e => e.ToString())));
            return r;
        }

        private static ClipItem G68Clip(EditorSession s, string id) { return s.Document.FindClip(id); }

        private static string G68Err(CommandResult r) { return r.Errors.Count > 0 ? r.Errors[0].ToString() : "(hata yok)"; }

        private static double G68MinSpeed(ClipItem c)
        {
            long len = Timeline.ClipLengthMs(c);
            double min = double.MaxValue;
            List<Keyframe> keys = c.Animations["speed"];
            for (long t = 0; t < len; t++) min = Math.Min(min, Animatable.Evaluate(c.Speed, keys, t));
            return min;
        }

        // ---------------------------------------------------------------- Rampalar

        private static void G68_Ramps()
        {
            Section("G68 hız rampaları");
            string[] wanted = { "slowFast", "montage", "hero", "flashForward", "slowStop", "speedIn" };
            Check("en az 6 hazır rampa; kodlar ve Türkçe adlar", SpeedRamps.All.Count >= 6 && wanted.All(c => SpeedRamps.Find(c) != null)
                && SpeedRamps.Find("slowFast").Name == "Yavaşla → hızlan" && SpeedRamps.Find("hero").Name == "Kahraman");
            Check("her rampa 0'da başlar, 1'de biter, artan noktalar, geçerli eğriler, hız 0,1..10",
                SpeedRamps.All.All(r => r.Points.First().U == 0 && r.Points.Last().U == 1 && Animatable.Validate(r.BuildKeys(4000)) == null
                    && r.MinSpeed >= 0.1 && r.MaxSpeed <= 10));

            foreach (SpeedRamp ramp in SpeedRamps.All)
            {
                EditorSession s = G68Session();
                string before = s.Document.ToJson();
                CommandResult r = s.Execute("applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = ramp.Code });
                ClipItem c = G68Clip(s, "cl_1");
                long len = r.Ok ? Timeline.ClipLengthMs(c) : -1;
                double expected = 4000 / ramp.AverageSpeed;
                bool monotonic = r.Ok;
                for (long t = 100; monotonic && t <= len; t += 100) monotonic = Timeline.SourceMs(c, t) >= Timeline.SourceMs(c, t - 100);
                Check("'" + ramp.Code + "': süre = 4000 / ortalama hız (" + len + " ≈ " + Math.Round(expected) + "), kaynak 1000→5000, geriye gitmez",
                    r.Ok && Math.Abs(len - expected) <= 3 && Timeline.SourceMs(c, 0) == 1000 && Math.Abs(Timeline.SourceMs(c, len) - 5000) < 1e-6 && monotonic,
                    r.Ok ? "uzunluk " + len : G68Err(r));
                Check("'" + ramp.Code + "': en yavaş an " + ramp.MinSpeed.ToString("0.##") + "× (ölçülen " + (r.Ok ? G68MinSpeed(c).ToString("0.###") : "-") + ")",
                    r.Ok && Math.Abs(G68MinSpeed(c) - ramp.MinSpeed) < 0.01);
                Check("'" + ramp.Code + "': sağdaki klip aynı miktar kaydı (ripple) ve geri al belgeyi BAYT BAYT geri getirir",
                    r.Ok && G68Clip(s, "cl_2").StartMs == len && s.Undo() && s.Document.ToJson() == before);
            }
            EditorSession z = G68Session();
            z.Execute("applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = "slowFast" });
            Check("'Yavaşla → hızlan' 4000 ms'lik klipte en yavaş an 0,25×, klip uzar (zaman çizgisi " + Timeline.ClipLengthMs(G68Clip(z, "cl_1")) + " ms)",
                Math.Abs(G68MinSpeed(G68Clip(z, "cl_1")) - 0.25) < 0.005 && Timeline.ClipLengthMs(G68Clip(z, "cl_1")) > 5000
                && Timeline.ProjectDurationMs(z.Document) == Timeline.ClipEndMs(G68Clip(z, "cl_2")));
            // bilerek-boz: hız anahtarları silinmiş (1×) klipte "en yavaş 0,25" ve "süre uzadı" kontrolü düşer
            var plain = new ClipItem { InMs = 1000, OutMs = 5000, Speed = 1.0 };
            plain.Animations["speed"] = new List<Keyframe> { new Keyframe { TMs = 0, V = 1.0 } };
            Check("bilerek-boz: sabit 1× klip 'en yavaş 0,25× ve süre uzar' kontrolünden düşer",
                !(Math.Abs(G68MinSpeed(plain) - 0.25) < 0.005 && Timeline.ClipLengthMs(plain) > 5000));

            CommandResult none = z.Execute("applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = "none" });
            Check("'none' rampayı kaldırır: anahtar yok, hız 1, süre 4000, sağdaki yerine döner",
                none.Ok && !G68Clip(z, "cl_1").Animations.ContainsKey("speed") && G68Clip(z, "cl_1").Speed == 1 && Timeline.ClipLengthMs(G68Clip(z, "cl_1")) == 4000 && G68Clip(z, "cl_2").StartMs == 4000, G68Err(none));
            CommandResult again = z.Execute("applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = "none" });
            Check("rampa yokken 'none' anlaşılır hata", !again.Ok && again.Errors[0].Message.Contains("hız rampası"), G68Err(again));
            CommandResult bad = z.Execute("applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = "slowfast" });
            Check("bilerek-boz: yanlış rampa adı reddedilir, öneri 'slowFast'", !bad.Ok && (bad.Errors[0].Hint ?? "").Contains("slowFast"), G68Err(bad));
            G68Run(z, "addClip", new JObject { ["media"] = "md_1", ["startMs"] = 30000, ["inMs"] = 0, ["outMs"] = 1000 });
            G68Run(z, "addTrack", new JObject { ["kind"] = "audio" });
            string audioTrack = z.Document.Tracks.Last(t => t.Kind == "audio").Id;
            CommandResult au = G68Run(z, "addClip", new JObject { ["media"] = "md_1", ["track"] = audioTrack, ["startMs"] = 0, ["inMs"] = 0, ["outMs"] = 1000 });
            CommandResult onAudio = z.Execute("applySpeedRamp", new JObject { ["id"] = au.CreatedIds[0], ["ramp"] = "montage" });
            Check("ses klibinde rampa reddedilir (sesi sustururdu)", !onAudio.Ok && onAudio.Errors[0].Message.Contains("ses klibi"), G68Err(onAudio));
            CommandResult warn = z.Execute("applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = "montage" });
            Check("sesli videoda rampa uyarır: ses çalınmaz", warn.Ok && warn.Warnings.Any(w => w.Contains("ses")), string.Join(" | ", warn.Warnings));
        }

        private static void G68_RampRangeAndRipple()
        {
            Section("G68 rampa: aralık ve ripple");
            EditorSession s = G68Session();
            CommandResult tight = s.Execute("applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = "slowFast", ["ripple"] = false });
            Check("ripple:false ve üst üste binme → OVERLAP + 'ripple' ipucu; belge değişmez",
                !tight.Ok && tight.Errors[0].Code == "OVERLAP" && tight.Errors[0].Hint.Contains("ripple") && G68Clip(s, "cl_1").Animations.Count == 0, G68Err(tight));
            CommandResult shorter = s.Execute("applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = "flashForward", ["ripple"] = false });
            Check("ripple:false kısalan klipte kabul edilir; sağdaki yerinde kalır (boşluk)", shorter.Ok && Timeline.ClipEndMs(G68Clip(s, "cl_1")) < 4000 && G68Clip(s, "cl_2").StartMs == 4000, G68Err(shorter));
            s.Undo();

            CommandResult part = s.Execute("applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = "slowFast", ["fromMs"] = 1000, ["toMs"] = 3000 });
            ClipItem c = G68Clip(s, "cl_1");
            long len = part.Ok ? Timeline.ClipLengthMs(c) : 0;
            double avg = SpeedRamps.Find("slowFast").AverageSpeed;
            long rampLen = (long)Math.Round(2000 / avg);
            Check("aralık 1000–3000: öncesi 1× (kaynak 2000), aralık sonunda kaynak ≈ 4000, sonrası 1× (süre " + len + " ≈ " + (2000 + rampLen) + ")",
                part.Ok && Timeline.SourceMs(c, 1000) == 2000 && Math.Abs(Timeline.SourceMs(c, 1000 + rampLen) - 4000) <= 5 && Math.Abs(len - (2000 + rampLen)) <= 5
                && Math.Abs(Animatable.Evaluate(c.Speed, c.Animations["speed"], 500) - 1.0) < 1e-9 && Math.Abs(Animatable.Evaluate(c.Speed, c.Animations["speed"], len - 100) - 1.0) < 1e-9,
                part.Ok ? "kaynak(1000)=" + Timeline.SourceMs(c, 1000) + " kaynak(son)=" + Timeline.SourceMs(c, 1000 + rampLen) + " süre " + len : G68Err(part));
            Check("aralıklı rampada da en yavaş an 0,25×", part.Ok && Math.Abs(G68MinSpeed(c) - 0.25) < 0.005);
            CommandResult outOfRange = s.Execute("applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = "hero", ["fromMs"] = 3000, ["toMs"] = 3050 });
            Check("100 ms'den kısa / klip dışı aralık reddedilir", !outOfRange.Ok && outOfRange.Errors[0].Code == "OUT_OF_RANGE", G68Err(outOfRange));
            CommandResult replace = s.Execute("applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = "speedIn" });
            Check("ikinci rampa eskisini DEĞİŞTİRİR (uyarı)", replace.Ok && replace.Warnings.Any(w => w.Contains("önceki hız")) && Math.Abs(G68MinSpeed(G68Clip(s, "cl_1")) - 0.3) < 0.005, G68Err(replace));
        }

        // ---------------------------------------------------------------- Kare dondurma

        private static void G68_Freeze()
        {
            Section("G68 freezeFrame");
            EditorSession s = G68Session();
            G68Run(s, "addTransition", new JObject { ["transition"] = "fade", ["fromClip"] = "cl_1", ["toClip"] = "cl_2" });
            G68Run(s, "addEffect", new JObject { ["effect"] = "colorgrade", ["clip"] = "cl_1", ["startMs"] = 0, ["untilEnd"] = true });
            G68Run(s, "addEffect", new JObject { ["effect"] = "flash", ["clip"] = "cl_1", ["startMs"] = 1900 });
            G68Run(s, "setKeyframe", new JObject { ["id"] = "cl_1", ["path"] = "transform.scale", ["tMs"] = 0, ["v"] = 1.0 });
            G68Run(s, "setKeyframe", new JObject { ["id"] = "cl_1", ["path"] = "transform.scale", ["tMs"] = 4000, ["v"] = 2.0 });
            string before = s.Document.ToJson();
            long revision = s.Revision;

            CommandResult r = s.Execute("freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = 2000, ["durationMs"] = 500 });
            Check("freezeFrame başarılı, TEK adım", r.Ok && s.Revision == revision + 1, G68Err(r));
            if (!r.Ok) return;
            ClipItem left = G68Clip(s, "cl_1"), frozen = G68Clip(s, r.CreatedIds[0]), right = G68Clip(s, r.CreatedIds[1]);
            Check("createdIds = [donmuş, sağ]; donmuş: aynı medya, freezeAtMs 3000, süre 500, start 2000, in/out yok",
                frozen != null && right != null && frozen.FreezeAtMs == 3000 && frozen.DurationMs == 500 && frozen.StartMs == 2000 && frozen.Media == "md_1" && frozen.IsImage && !right.IsImage,
                frozen == null ? "yok" : frozen.FreezeAtMs + " / " + frozen.DurationMs + " / " + frozen.StartMs);
            Func<ProjectDocument, bool> shifted = d => d.FindClip(r.CreatedIds[1]).StartMs == 2500 && d.FindClip("cl_2").StartMs == 4500;
            ProjectDocument stale = s.Document.Clone();
            stale.FindClip("cl_2").StartMs = 4000;   // kaydırmayı unutan yanlış sonuç
            Check("bilerek-boz: sonraki klip kaydırılmamış belge 'durationMs kadar kaydı' kontrolünden düşer", shifted(s.Document) && !shifted(stale));
            Check("sol [1000,3000) 2000 ms; sağ [3000,5000) 2500'de; sonraki klip +500 (4500)",
                left.InMs == 1000 && left.OutMs == 3000 && right.InMs == 3000 && right.OutMs == 5000 && right.StartMs == 2500 && G68Clip(s, "cl_2").StartMs == 4500);
            Check("donmuş parça her anda aynı kaynak anını okur", Timeline.SourceMs(frozen, 2000) == 3000 && Timeline.SourceMs(frozen, 2499) == 3000);
            Check("ölçek anahtarı kesim anındaki değerde sabit (1,5)", Math.Abs(frozen.Transform.Scale - 1.5) < 1e-9 && frozen.Animations.Count == 0, frozen.Transform.Scale.ToString());
            Check("görünüm efekti (colorgrade) donmuş parçaya kopyalandı, flaş KOPYALANMADI",
                frozen.Effects.Count == 1 && frozen.Effects[0].Effect == "colorgrade" && frozen.Effects[0].Envelope.TotalMs == 500 && r.CreatedIds.Contains(frozen.Effects[0].Id),
                string.Join(",", frozen.Effects.Select(e => e.Effect + " " + e.Envelope.TotalMs)));
            Check("sonraki kesmedeki geçiş sağ parçaya geçti ve duruyor", s.Document.Tracks.SelectMany(t => t.Transitions).Count() == 1
                && s.Document.Tracks.SelectMany(t => t.Transitions).First().FromClip == right.Id);
            string json = s.Document.ToJson();
            var parsed = ProjectDocument.Parse(json);
            Check("belgede \"freezeAtMs\": 3000; yeniden okunup yazılınca bayt bayt aynı", json.Contains("\"freezeAtMs\": 3000") && parsed.Success && parsed.Document.ToJson() == json,
                parsed.Success ? "" : parsed.Errors[0].ToString());
            Check("geri al: BAYT BAYT önceki belge", s.Undo() && s.Document.ToJson() == before);

            Func<JObject, CommandResult> fz = args => s.Execute("freezeFrame", args);
            CommandResult atStart = fz(new JObject { ["id"] = "cl_1", ["atMs"] = 4000, ["durationMs"] = 500 });
            CommandResult tooShort = fz(new JObject { ["id"] = "cl_1", ["atMs"] = 1000, ["durationMs"] = 50 });
            CommandResult missing = fz(new JObject { ["id"] = "cl_9", ["atMs"] = 1000, ["durationMs"] = 500 });
            Check("hata: atMs klibin dışında (aralık söylenir)", !atStart.Ok && atStart.Errors[0].Code == "OUT_OF_RANGE" && atStart.Errors[0].Hint.Contains("1..3999"), G68Err(atStart));
            Check("hata: süre 100..10000 dışında", !tooShort.Ok && tooShort.Errors[0].Message.Contains("100"), G68Err(tooShort));
            Check("hata: bilinmeyen klip", !missing.Ok && missing.Errors[0].Code == "NOT_FOUND", G68Err(missing));
            G68Run(s, "addMedia", new JObject { ["path"] = "C:\\yok\\g68.png", ["width"] = 100, ["height"] = 100 });
            string imageClip = G68Run(s, "addClip", new JObject { ["media"] = "md_2", ["startMs"] = 20000 }).CreatedIds[0];
            CommandResult onImage = fz(new JObject { ["id"] = imageClip, ["atMs"] = 20500, ["durationMs"] = 500 });
            Check("hata: görüntü klibi", !onImage.Ok && onImage.Errors[0].Message.Contains("görüntü"), G68Err(onImage));
            G68Run(s, "addTrack", new JObject { ["kind"] = "audio" });
            string audio = G68Run(s, "addClip", new JObject { ["media"] = "md_1", ["track"] = s.Document.Tracks.Last(t => t.Kind == "audio").Id, ["startMs"] = 0, ["inMs"] = 0, ["outMs"] = 2000 }).CreatedIds[0];
            CommandResult onAudio = fz(new JObject { ["id"] = audio, ["atMs"] = 500, ["durationMs"] = 500 });
            Check("hata: ses klibi", !onAudio.Ok && onAudio.Errors[0].Message.Contains("ses klibi"), G68Err(onAudio));

            // Donmuş parça: bölme iki yarıya aynı kareyi verir; hız ve ters yok; süre trimClip ile
            CommandResult f2 = s.Execute("freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = 1000, ["durationMs"] = 1000 });
            string fid = f2.CreatedIds[0];
            CommandResult sp = s.Execute("splitAt", new JObject { ["id"] = fid, ["atMs"] = 1400 });
            Check("donmuş parçayı bölmek: iki parça da aynı freezeAtMs, süre 400 + 600",
                sp.Ok && G68Clip(s, fid).FreezeAtMs == 2000 && G68Clip(s, sp.CreatedIds[0]).FreezeAtMs == 2000 && G68Clip(s, fid).DurationMs == 400 && G68Clip(s, sp.CreatedIds[0]).DurationMs == 600, G68Err(sp));
            CommandResult spd = s.Execute("setClip", new JObject { ["id"] = fid, ["speed"] = 2 });
            CommandResult rev = s.Execute("setClip", new JObject { ["id"] = fid, ["reverse"] = true });
            CommandResult refreeze = s.Execute("freezeFrame", new JObject { ["id"] = fid, ["atMs"] = 1100, ["durationMs"] = 500 });
            Check("donmuş parçada hız / ters / tekrar dondurma reddedilir (anlaşılır)", !spd.Ok && !rev.Ok && !refreeze.Ok && rev.Errors[0].Message.Contains("donmuş") && refreeze.Errors[0].Hint.Contains("trimClip"),
                G68Err(spd) + " | " + G68Err(rev));
            CommandResult trim = s.Execute("trimClip", new JObject { ["id"] = fid, ["durationMs"] = 300 });
            Check("trimClip durationMs donmuş parçayı kısaltır", trim.Ok && G68Clip(s, fid).DurationMs == 300, G68Err(trim));

            // hızlı klipte dondurma: kaynak anı hız hesabıyla
            EditorSession q = G68Session();
            G68Run(q, "setClip", new JObject { ["id"] = "cl_1", ["speed"] = 2 });
            CommandResult fq = q.Execute("freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = 1000, ["durationMs"] = 500 });
            Check("2× klipte 1000 ms'de donan kare kaynağın 3000 ms'i; sağ parça 1500'de, sonraki klip bitişik kalır",
                fq.Ok && G68Clip(q, fq.CreatedIds[0]).FreezeAtMs == 3000 && G68Clip(q, fq.CreatedIds[1]).StartMs == 1500
                && Timeline.ClipEndMs(G68Clip(q, fq.CreatedIds[1])) == 2500 && G68Clip(q, "cl_2").StartMs == 4500, fq.Ok ? G68Clip(q, fq.CreatedIds[0]).FreezeAtMs + " / " + G68Clip(q, "cl_2").StartMs : G68Err(fq));
            // kilitli iz
            G68Run(q, "setTrack", new JObject { ["id"] = q.Document.Tracks.First(t => t.Kind == "video").Id, ["locked"] = true });
            CommandResult locked = q.Execute("freezeFrame", new JObject { ["id"] = "cl_2", ["atMs"] = 5000, ["durationMs"] = 500 });
            Check("kilitli izde freezeFrame TRACK_LOCKED", !locked.Ok && locked.Errors[0].Code == "TRACK_LOCKED", G68Err(locked));
        }

        // ---------------------------------------------------------------- Ters oynatma

        private static void G68_Reverse()
        {
            Section("G68 ters oynatma");
            EditorSession s = G68Session();
            string before = s.Document.ToJson();
            CommandResult on = s.Execute("setClip", new JObject { ["id"] = "cl_1", ["reverse"] = true });
            ClipItem c = G68Clip(s, "cl_1");
            Check("SourceMs aynadır: başta outMs (5000), 1000'de 4000, sonda inMs; süre aynı",
                on.Ok && c.Reverse && Timeline.SourceMs(c, 0) == 5000 && Timeline.SourceMs(c, 1000) == 4000 && Timeline.SourceMs(c, 4000) == 1000 && Timeline.ClipLengthMs(c) == 4000, G68Err(on));
            CommandResult off = s.Execute("setClip", new JObject { ["id"] = "cl_1", ["reverse"] = false });
            Check("aç + kapat İKİ ayrı geri al adımı (birleşmez)", off.Ok && !G68Clip(s, "cl_1").Reverse && s.Undo() && G68Clip(s, "cl_1").Reverse && s.Undo() && s.Document.ToJson() == before);
            G68Run(s, "setClip", new JObject { ["id"] = "cl_1", ["reverse"] = true, ["speed"] = 2 });
            c = G68Clip(s, "cl_1");
            Check("ters + 2×: tek komutta ikisi; 500 ms'de kaynak 4000, süre 2000", c.Reverse && c.Speed == 2 && Timeline.SourceMs(c, 500) == 4000 && Timeline.ClipLengthMs(c) == 2000);
            CommandResult ramp = s.Execute("applySpeedRamp", new JObject { ["id"] = "cl_1", ["ramp"] = "slowFast" });
            c = G68Clip(s, "cl_1");
            long len = Timeline.ClipLengthMs(c);
            Check("ters klipte rampa çalışır: kaynak 5000'den 1000'e azalır", ramp.Ok && Timeline.SourceMs(c, 0) == 5000 && Math.Abs(Timeline.SourceMs(c, len) - 1000) < 1e-6
                && Timeline.SourceMs(c, len / 2) < 5000 && Timeline.SourceMs(c, len / 2) > 1000, G68Err(ramp));

            // bölme: iki parça uç uca aynı görüntü akışını verir
            EditorSession q = G68Session();
            G68Run(q, "setClip", new JObject { ["id"] = "cl_1", ["reverse"] = true });
            ClipItem whole = G68Clip(q, "cl_1");
            var expected = new List<double>();
            for (long t = 0; t < 4000; t += 250) expected.Add(Timeline.SourceMs(whole, t));
            CommandResult sp = q.Execute("splitAt", new JObject { ["id"] = "cl_1", ["atMs"] = 1500 });
            ClipItem l = G68Clip(q, "cl_1"), rr = G68Clip(q, sp.CreatedIds[0]);
            var actual = new List<double>();
            for (long t = 0; t < 4000; t += 250) actual.Add(Timeline.SourceMs(t < 1500 ? l : rr, t));
            Check("ters klibi bölmek: sol [3500,5000), sağ [1000,3500), ikisi de ters; kaynak akışı bölünmemiş klibinkiyle aynı",
                sp.Ok && l.InMs == 3500 && l.OutMs == 5000 && rr.InMs == 1000 && rr.OutMs == 3500 && l.Reverse && rr.Reverse && expected.SequenceEqual(actual), l.InMs + "-" + l.OutMs + " / " + rr.InMs + "-" + rr.OutMs);
            var wrongLeft = new ClipItem { InMs = 1000, OutMs = 2500, Reverse = true };   // ayna unutulup düz klip gibi bölünseydi
            Check("bilerek-boz: düz klip gibi bölünseydi (sol [1000,2500)) kaynak akışı tutmazdı",
                !Enumerable.Range(0, 6).All(i => Timeline.SourceMs(wrongLeft, i * 250) == expected[i]));

            // ters klibin dondurulması: ekrandaki kare
            CommandResult fz = q.Execute("freezeFrame", new JObject { ["id"] = rr.Id, ["atMs"] = 2000, ["durationMs"] = 500 });
            long freezeAt = fz.Ok ? G68Clip(q, fz.CreatedIds[0]).FreezeAtMs.Value : -1;
            Check("ters klipte dondurma ekrandaki kareyi alır (kaynak ≈ 3000 − 1 kare)", fz.Ok && Math.Abs(freezeAt - (3000 - 33)) <= 1, freezeAt.ToString());

            // baş kırpmada animasyon içerikle kalır (ters klipte baş = outMs)
            EditorSession k = G68Session();
            G68Run(k, "setClip", new JObject { ["id"] = "cl_1", ["reverse"] = true });
            G68Run(k, "setKeyframe", new JObject { ["id"] = "cl_1", ["path"] = "transform.x", ["tMs"] = 2000, ["v"] = 0.2 });
            CommandResult tr = k.Execute("trimClip", new JObject { ["id"] = "cl_1", ["outMs"] = 4500, ["keepContentAnimation"] = true });
            Check("ters klipte outMs 5000→4500 (baş kırpma): anahtar 2000→1500'e kayar", tr.Ok && G68Clip(k, "cl_1").Animations["transform.x"][0].TMs == 1500, G68Err(tr));

            G68Run(k, "addMedia", new JObject { ["path"] = "C:\\yok\\g68.png", ["width"] = 100, ["height"] = 100 });
            string img = G68Run(k, "addClip", new JObject { ["media"] = "md_2", ["startMs"] = 20000 }).CreatedIds[0];
            CommandResult onImg = k.Execute("setClip", new JObject { ["id"] = img, ["reverse"] = true });
            string gen = G68Run(k, "addGenerator", new JObject { ["generator"] = "gradient", ["startMs"] = 30000 }).CreatedIds[0];
            CommandResult onGen = k.Execute("setClip", new JObject { ["id"] = gen, ["reverse"] = true });
            CommandResult bogus = k.Execute("setClip", new JObject { ["id"] = "cl_1", ["reverse"] = "evet" });
            Check("görüntü ve üretici klipte ters reddedilir", !onImg.Ok && !onGen.Ok && onImg.Errors[0].Message.Contains("görüntü"), G68Err(onImg) + " | " + G68Err(onGen));
            Check("bilerek-boz: reverse \"evet\" (metin) reddedilir", !bogus.Ok, G68Err(bogus));
            Check("ters klip basit yola (eski Renderer) girmez", RenderService.UsesCompositor(k.Document));
        }

        // ---------------------------------------------------------------- Kopya, JSON, eski projeler

        private static void G68_CopyAndJson()
        {
            Section("G68 addClip ile kopya + JSON");
            EditorSession s = G68Session();
            string plain = s.Document.ToJson();
            Check("yeni alanlar kullanılmayan projede \"reverse\"/\"freezeAtMs\" YAZILMAZ", !plain.Contains("reverse") && !plain.Contains("freezeAtMs"));
            G68Run(s, "setClip", new JObject { ["id"] = "cl_1", ["reverse"] = true });
            G68Run(s, "setClip", new JObject { ["id"] = "cl_1", ["reverse"] = false });
            Check("ters aç-kapat sonrası belge eskisiyle bayt bayt aynı", s.Document.ToJson() == plain);
            CommandResult f = s.Execute("addClip", new JObject { ["media"] = "md_1", ["startMs"] = 10000, ["durationMs"] = 800, ["freezeAtMs"] = 2500 });
            CommandResult r = s.Execute("addClip", new JObject { ["media"] = "md_1", ["startMs"] = 12000, ["inMs"] = 0, ["outMs"] = 1000, ["reverse"] = true });
            Check("addClip donmuş parça (freezeAtMs + durationMs) ve ters klip kurar", f.Ok && r.Ok && G68Clip(s, f.CreatedIds[0]).FreezeAtMs == 2500 && G68Clip(s, f.CreatedIds[0]).DurationMs == 800 && G68Clip(s, r.CreatedIds[0]).Reverse,
                G68Err(f) + " | " + G68Err(r));
            string json = s.Document.ToJson();
            var p = ProjectDocument.Parse(json);
            Check("\"reverse\": true ve donmuş parça gidiş-dönüşte bayt bayt aynı", p.Success && p.Document.ToJson() == json && json.Contains("\"reverse\": true"), p.Success ? "" : p.Errors[0].ToString());
            CommandResult noDur = s.Execute("addClip", new JObject { ["media"] = "md_1", ["startMs"] = 15000, ["freezeAtMs"] = 100 });
            CommandResult beyond = s.Execute("addClip", new JObject { ["media"] = "md_1", ["startMs"] = 15000, ["durationMs"] = 500, ["freezeAtMs"] = 99999 });
            CommandResult withIn = s.Execute("addClip", new JObject { ["media"] = "md_1", ["startMs"] = 15000, ["durationMs"] = 500, ["freezeAtMs"] = 100, ["inMs"] = 0 });
            Check("donmuş addClip hataları: süre eksik, kaynak dışı, inMs", !noDur.Ok && !beyond.Ok && !withIn.Ok);

            JObject o = JObject.Parse(json);
            JObject frozenJson = o.Descendants().OfType<JObject>().First(x => x["freezeAtMs"] != null);
            frozenJson["inMs"] = 5;
            var bad = ProjectDocument.Parse(o.ToString());
            Check("bilerek-boz: donmuş parçaya elle 'inMs' yazılan belge reddedilir", !bad.Success && bad.Errors.Any(e => e.Path != null && e.Path.EndsWith(".inMs")), bad.Success ? "kabul edildi" : bad.Errors[0].ToString());
            frozenJson.Remove("inMs");
            frozenJson["freezeAtMs"] = 50000;
            var bad2 = ProjectDocument.Parse(o.ToString());
            Check("bilerek-boz: medya dışındaki freezeAtMs reddedilir", !bad2.Success);
        }

        private static void G68_DescribeLint()
        {
            Section("G68 describe + lint");
            EditorSession s = G68Session();
            G68Run(s, "setClip", new JObject { ["id"] = "cl_2", ["reverse"] = true });
            string f = G68Run(s, "freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = 2000, ["durationMs"] = 6000 }).CreatedIds[0];
            string d = s.DescribeProject();
            Check("describe: 'ters' ve 'donmuş kare @ kaynak 3.0 sn'", d.Contains(" ters") && d.Contains("donmuş kare @ kaynak"), d);
            List<LintFinding> found = ProjectLint.CheckStatic(s.Document);
            Check("lint: 6 sn'lik dondurma BİLGİ 'uzun dondurma'", found.Any(x => x.Kind == ProjectLint.LongFreeze && x.Severity == LintFinding.Info && x.Message.Contains(f)), string.Join(",", found.Select(x => x.Kind)));
            G68Run(s, "trimClip", new JObject { ["id"] = f, ["durationMs"] = 5000 });
            Check("bilerek-boz: 5000 ms (sınırda) dondurma uyarılmaz", !ProjectLint.CheckStatic(s.Document).Any(x => x.Kind == ProjectLint.LongFreeze));

            // komut listesi: yeni komutlar şemalarıyla
            string all = CommandRegistry.ToJson();
            Check("komut listesinde freezeFrame, applySpeedRamp; setClip şemasında reverse; addClip'te freezeAtMs",
                all.Contains("\"freezeFrame\"") && all.Contains("\"applySpeedRamp\"") && all.Contains("\"reverse\"") && all.Contains("\"freezeAtMs\""));
        }
    }
}
