using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G71: freezeFrame / hitFrame "ripple" argümanı (kaydırmadan kare dondurma) ve setTextStyle açıklamasındaki çizgi roman alanları.
    // Görsel arayüz testleri EditorUiSandbox\G71Tests.cs'tedir.
    internal static partial class Program
    {
        private static void T_G71()
        {
            G71_FreezeNoRipple();
            G71_FreezeNoRippleEdges();
            G71_HitFrame();
            G71_Schema();
        }

        private static string G71Layout(EditorSession s)
        {
            return string.Join(" ", s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.OrderBy(c => c.StartMs)
                .Select(c => c.Id + "[" + c.StartMs + "-" + Timeline.ClipEndMs(c) + (c.FreezeAtMs.HasValue ? " ❄" + c.FreezeAtMs : " " + c.InMs + ".." + c.OutMs) + "]"));
        }

        private static List<ClipItem> G71Clips(EditorSession s)
        {
            return s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.OrderBy(c => c.StartMs).ToList();
        }

        private static void G71_FreezeNoRipple()
        {
            Section("G71-1 freezeFrame ripple:false (üstüne yazar, hiçbir şey kaymaz)");
            EditorSession s = G68Session();   // cl_1 = [0,4000) kaynak 1000..5000; cl_2 = [4000,6000)
            G68Run(s, "addTransition", new JObject { ["transition"] = "fade", ["fromClip"] = "cl_1", ["toClip"] = "cl_2", ["durationMs"] = 200 });
            G68Run(s, "addEffect", new JObject { ["effect"] = "colorgrade", ["clip"] = "cl_1", ["startMs"] = 0, ["untilEnd"] = true });
            string tx = G68Run(s, "addText", new JObject { ["text"] = "yazı", ["startMs"] = 4500, ["durationMs"] = 500 }).CreatedIds[0];
            G68Run(s, "groupItems", new JObject { ["ids"] = new JArray("cl_1", tx) });
            string before = s.Document.ToJson();
            long duration = Timeline.ProjectDurationMs(s.Document);
            ClipItem original = s.Document.Clone().FindClip("cl_1");
            long revision = s.Revision;

            CommandResult r = s.Execute("freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = 2000, ["durationMs"] = 500, ["ripple"] = false });
            Check("G71 ripple:false başarılı, TEK adım, uyarısız", r.Ok && s.Revision == revision + 1 && r.Warnings.Count == 0, G68Err(r) + string.Join("|", r.Warnings));
            if (!r.Ok) return;
            List<ClipItem> c = G71Clips(s);
            Check("G71 proje süresi DEĞİŞMEDİ (" + duration + " ms); sonraki klip (4000) ve yazı (4500) yerinde",
                Timeline.ProjectDurationMs(s.Document) == duration && s.Document.FindClip("cl_2").StartMs == 4000 && s.Document.FindText(tx).StartMs == 4500, G71Layout(s));
            Check("G71 düzen: sol [0,2000) · donmuş [2000,2500) kaynak 3000 · kuyruk [2500,4000) kaynak 3500..5000 · cl_2",
                c.Count == 4 && c[0].Id == "cl_1" && Timeline.ClipEndMs(c[0]) == 2000 && c[1].FreezeAtMs == 3000 && c[1].StartMs == 2000 && c[1].DurationMs == 500
                && c[2].StartMs == 2500 && Timeline.ClipEndMs(c[2]) == 4000 && c[2].InMs == 3500 && c[2].OutMs == 5000, G71Layout(s));
            Check("G71 kuyruk aynı anda aynı kaynağı gösterir (2500 / 3000 / 3999 ms)",
                c.Count == 4 && new long[] { 2500, 3000, 3999 }.All(t => Math.Abs(Timeline.SourceMs(c[2], t) - Timeline.SourceMs(original, t)) < 1.5));
            Check("G71 createdIds = [donmuş, kuyruk, …efektler]; hepsi belgede var (atılan dilimin kimliği listede yok)",
                r.CreatedIds.Count >= 2 && r.CreatedIds[0] == c[1].Id && r.CreatedIds[1] == c[2].Id
                && r.CreatedIds.All(id => s.Document.FindClip(id) != null || s.Document.AllEffectItems().Any(e => e.Id == id)), string.Join(",", r.CreatedIds));
            Check("G71 görünüm efekti donmuş parçada ve kuyrukta da var", c.Count == 4 && c[1].Effects.Any(e => e.Effect == "colorgrade") && c[2].Effects.Any(e => e.Effect == "colorgrade"));
            Check("G71 sonraki kesmedeki geçiş kuyruğa geçti", s.Document.Tracks.SelectMany(t => t.Transitions).Count() == 1 && s.Document.Tracks.SelectMany(t => t.Transitions).First().FromClip == c[2].Id);
            ItemGroup g = s.Document.GroupOf("cl_1");
            Check("G71 kombo dağılmadı: sol, donmuş, kuyruk ve yazı aynı grupta", g != null && new[] { "cl_1", c[1].Id, c[2].Id, tx }.All(id => g.Items.Contains(id)), g == null ? "grup yok" : string.Join(",", g.Items));
            string json = s.Document.ToJson();
            ProjectLoadResult parsed = ProjectDocument.Parse(json);
            Check("G71 belge geçerli; okunup yazılınca bayt bayt aynı", parsed.Success && parsed.Document.ToJson() == json, parsed.Success ? "" : parsed.Errors[0].ToString());
            Check("G71 tek geri al: BAYT BAYT önceki belge", s.Undo() && s.Document.ToJson() == before);

            // ripple:true (ve argümansız) eski davranış: süre durationMs kadar uzar
            CommandResult yes = s.Execute("freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = 2000, ["durationMs"] = 500, ["ripple"] = true });
            string withTrue = s.Document.ToJson();
            Check("G71 ripple:true → proje süresi 500 ms uzar, sonraki klip 4500", yes.Ok && Timeline.ProjectDurationMs(s.Document) == duration + 500 && s.Document.FindClip("cl_2").StartMs == 4500, G71Layout(s));
            Check("bilerek-boz: kaydırmalı sonuç 'süre değişmez' kontrolünden düşer", Timeline.ProjectDurationMs(s.Document) != duration);
            EditorSession twin = G68Session();
            G68Run(twin, "addTransition", new JObject { ["transition"] = "fade", ["fromClip"] = "cl_1", ["toClip"] = "cl_2", ["durationMs"] = 200 });
            G68Run(twin, "addEffect", new JObject { ["effect"] = "colorgrade", ["clip"] = "cl_1", ["startMs"] = 0, ["untilEnd"] = true });
            string tx2 = G68Run(twin, "addText", new JObject { ["text"] = "yazı", ["startMs"] = 4500, ["durationMs"] = 500 }).CreatedIds[0];
            G68Run(twin, "groupItems", new JObject { ["ids"] = new JArray("cl_1", tx2) });
            G68Run(twin, "freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = 2000, ["durationMs"] = 500 });
            Check("G71 ripple:true çıktısı argümansız komutla BAYT BAYT aynı", twin.Document.ToJson() == withTrue);
        }

        private static void G71_FreezeNoRippleEdges()
        {
            Section("G71-2 ripple:false uç durumlar: klip sonu, hız, ters oynatma");
            EditorSession s = G68Session();
            G68Run(s, "addTransition", new JObject { ["transition"] = "fade", ["fromClip"] = "cl_1", ["toClip"] = "cl_2", ["durationMs"] = 200 });
            string before = s.Document.ToJson();
            CommandResult r = s.Execute("freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = 3600, ["durationMs"] = 1000, ["ripple"] = false });
            List<ClipItem> c = G71Clips(s);
            Check("G71 donma klibin kalanından uzun: donmuş parça klibin sonunda biter (400 ms), kuyruk yok, uyarı",
                r.Ok && c.Count == 3 && c[1].FreezeAtMs.HasValue && c[1].StartMs == 3600 && c[1].DurationMs == 400 && c[2].Id == "cl_2" && c[2].StartMs == 4000
                && r.Warnings.Any(w => w.Contains("400")), G68Err(r) + " " + G71Layout(s) + " | " + string.Join("|", r.Warnings));
            Check("G71 createdIds yalnız donmuş parça; geçiş donmuş parçadan başlıyor", r.Ok && r.CreatedIds.Count == 1 && r.CreatedIds[0] == c[1].Id
                && s.Document.Tracks.SelectMany(t => t.Transitions).All(t => t.FromClip == c[1].Id), string.Join(",", r.CreatedIds));
            s.Undo();
            Check("G71 tek geri al", s.Document.ToJson() == before);

            string untouched = s.Document.ToJson();
            ExpectError(s, "bilerek-boz: ripple:false ve klipte 100 ms'den az kaldı → aralık hatası", "freezeFrame",
                "{\"id\":\"cl_1\",\"atMs\":3950,\"durationMs\":500,\"ripple\":false}", "OUT_OF_RANGE", "3900", "atMs");
            Check("G71 hatada belge değişmez", s.Document.ToJson() == untouched);

            foreach (string kind in new[] { "hizli", "ters" })
            {
                EditorSession q = G68Session();
                if (kind == "hizli") G68Run(q, "setClip", new JObject { ["id"] = "cl_1", ["speed"] = 1.7 });
                else G68Run(q, "setClip", new JObject { ["id"] = "cl_1", ["reverse"] = true });
                ClipItem old = q.Document.Clone().FindClip("cl_1");
                long end = Timeline.ClipEndMs(old);
                long total = Timeline.ProjectDurationMs(q.Document);
                CommandResult f = q.Execute("freezeFrame", new JObject { ["id"] = "cl_1", ["atMs"] = 777, ["durationMs"] = 333, ["ripple"] = false });
                List<ClipItem> parts = G71Clips(q);
                bool shape = f.Ok && parts.Count == 4 && Timeline.ClipEndMs(parts[2]) == end && parts[1].StartMs == Timeline.ClipEndMs(parts[0]) && parts[2].StartMs == Timeline.ClipEndMs(parts[1]);
                Check("G71 " + (kind == "hizli" ? "1,7× hızlı" : "ters") + " klipte de süre sabit, boşluk/binme yok, kuyruk tam eski bitişte (" + end + ")",
                    shape && Timeline.ProjectDurationMs(q.Document) == total, G68Err(f) + " " + G71Layout(q));
                Check("G71 " + kind + ": kuyruk aynı anda aynı kaynağı gösterir (±3 ms)",
                    shape && new[] { parts[2].StartMs + 5, end - 5 }.All(t => Math.Abs(Timeline.SourceMs(parts[2], t) - Timeline.SourceMs(old, t)) <= 3));
            }
        }

        private static void G71_HitFrame()
        {
            Section("G71-3 hitFrame ripple:false");
            string cl;
            EditorSession s = G69Session(out cl, audio: false);
            string before = s.Document.ToJson();
            int hist = s.History.Count;
            CommandResult r = s.Execute("hitFrame", new JObject { ["atMs"] = 3200, ["ripple"] = false });
            List<ClipItem> c = G71Clips(s);
            Check("G71 hitFrame ripple:false: donmuş 3200–3600, kuyruk 3600–20000, proje süresi 20000, tek geçmiş adımı",
                r.Ok && c.Count == 3 && c[1].FreezeAtMs.HasValue && c[1].StartMs == 3200 && c[1].DurationMs == 400 && c[2].StartMs == 3600 && Timeline.ClipEndMs(c[2]) == 20000
                && Timeline.ProjectDurationMs(s.Document) == 20000 && s.History.Count == hist + 1, G69Err(r) + " " + G71Layout(s));
            Check("G71 efektler donmuş parçada, yazı 3200'de 400 ms", r.Ok && c[1].Effects.Count == 4 && s.Document.Tracks.SelectMany(t => t.Texts).Single().DurationMs == 400);
            s.Undo();
            Check("G71 tek geri al", s.Document.ToJson() == before);
            CommandResult tail = s.Execute("hitFrame", new JObject { ["atMs"] = 19800, ["ripple"] = false });
            c = G71Clips(s);
            Check("G71 klibin sonuna 200 ms kala: donmuş parça 200 ms, efektler ve yazı ona uyar, süre sabit",
                tail.Ok && c.Count == 2 && c[1].DurationMs == 200 && c[1].Effects.All(e => e.Envelope.TotalMs <= 200)
                && s.Document.Tracks.SelectMany(t => t.Texts).Single().DurationMs == 200 && Timeline.ProjectDurationMs(s.Document) == 20000, G69Err(tail) + " " + G71Layout(s));
            s.Undo();
            s.Execute("hitFrame", new JObject { ["atMs"] = 3200 });
            Check("bilerek-boz: ripple verilmeyen darbe karesi projeyi 400 ms uzatır", Timeline.ProjectDurationMs(s.Document) == 20400);
        }

        private static void G71_Schema()
        {
            Section("G71-4 komut şemaları ve açıklamalar");
            CommandInfo freeze = CommandRegistry.All.First(x => x.Name == "freezeFrame"), hit = CommandRegistry.All.First(x => x.Name == "hitFrame"), style = CommandRegistry.All.First(x => x.Name == "setTextStyle");
            Check("G71 freezeFrame ve hitFrame şemasında boolean 'ripple' (zorunlu değil)",
                (string)freeze.ArgsSchema["properties"]["ripple"]["type"] == "boolean" && (string)hit.ArgsSchema["properties"]["ripple"]["type"] == "boolean"
                && !((JArray)freeze.ArgsSchema["required"]).Any(x => (string)x == "ripple"));
            Check("G71 setTextStyle açıklaması halo, tiltDeg ve popShake'i anlatıyor", style.Description.Contains("halo") && style.Description.Contains("tiltDeg") && style.Description.Contains("popShake"));
        }
    }
}
