using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G95: vuruşa konan şey tek grup + tek iz, tarifini bilir, yeniden dizilir; plan = konan.
    internal static partial class Program
    {
        private const string G95Flash2 = "{\"effect\":\"flash\",\"every\":2,\"layer\":\"free\"}";

        private static void T_G95()
        {
            Section("G95 'layer' yokken placeOnBeats eskisi gibi (G95 öncesi motorun dökümü)");
            string[] was = G87Resource("g95.baseline").Replace("\r", "").Split('\n'), now = G95LegacyDump().Split('\n');
            int diff = Enumerable.Range(0, Math.Min(was.Length, now.Length)).FirstOrDefault(i => was[i] != now[i]);
            Check("G95 komut çıktısı, geçmiş ve belge özeti " + was.Count(l => l.StartsWith("###")) + " durumda bayt bayt aynı", was.SequenceEqual(now),
                "ilk fark satır " + (diff + 1) + ": '" + was[Math.Min(diff, was.Length - 1)] + "' → '" + now[Math.Min(diff, now.Length - 1)] + "'");

            _g46Dir = Path.Combine(_outDir, "G95");
            Directory.CreateDirectory(_g46Dir);
            G95_Group();
            G95_PlanEqualsPlaced();
            G95_Relayout();
            G95_Edits();
            G95_SharedSettings();
            G95_SaveOpen();
            G95_Copies();
            G95_LongAndTwoVideos();
            G95_Errors();
            G95_CreatedIds();
            G95_Speed();
        }

        // ---------------------------------------------------------------- Yardımcılar

        private static ItemGroup G95G(EditorSession s) { return s.Document.Groups.Single(); }

        private static List<EffectItem> G95Items(EditorSession s, string groupId = null)
        {
            ItemGroup g = groupId == null ? G95G(s) : s.Document.FindGroup(groupId);
            return g.Items.Select(id => s.Document.FindItem(id)).ToList();
        }

        /// <summary>Belgenin fx kimlikleri ve sayaçlar çıkarılmış hâli: "aynı içerik mi" karşılaştırması için (öğeler sıra numarasıyla anılır).</summary>
        private static string G95Content(EditorSession s)
        {
            JObject o = JObject.Parse(s.Document.ToJson());
            o.Remove("idCounters");
            string text = o.ToString();
            int n = 0;
            foreach (EffectItem e in s.Document.AllItems()) text = text.Replace("\"" + e.Id + "\"", "\"#" + n++ + "\"");
            return text;
        }

        private static JObject G95Args(string json) { return JObject.Parse(json); }

        private static CommandResult G95Place(EditorSession s, string json) { return G94Ok(s, "placeOnBeats", json); }

        // ---------------------------------------------------------------- A

        private static void G95_Group()
        {
            Section("G95-A tek grup, tek iz");
            EditorSession s = G95Session();
            string before = s.Document.ToJson();
            int steps = s.History.Count;
            CommandResult r = G95Place(s, G95Flash2);
            ItemGroup g = G95G(s);
            Check("G95 120 BPM, 12 sn, her 2. vuruş: tek grup, tek iz, 12 öğe (var olan boş iz)", g.Items.Count == 12 && s.Document.Tracks.Count(t => t.Items.Count > 0) == 1
                && s.Document.FindTrack("trk_1").Items.Count == 12 && r.CreatedIds.SequenceEqual(g.Items), G94Map(s));
            Check("G95 parçalar vuruş − 40 ms'de (ilk vuruş 0'a kısılır)", G95Items(s).Select(e => e.StartMs).SequenceEqual(Enumerable.Range(0, 12).Select(i => Math.Max(0L, i * 1000 - 40))));
            Check("G95 etiket verilmedi: grubun adı boş", g.Label == null);
            Check("G95 sonuçta plan: grup, iz, 12 yer", r.BeatPlans.Count == 1 && r.BeatPlans[0].Count == 12 && r.BeatPlans[0].GroupId == g.Id && r.BeatPlans[0].TrackId == "trk_1"
                && (int)JObject.Parse(r.ToJson())["beatPlans"][0]["count"] == 12);
            Check("G95 tek geçmiş satırı 'placeOnBeats · 12 efekt', tek geri al ilk belge", s.History.Count == steps + 1 && s.History.Last().Label == "placeOnBeats · 12 efekt" && s.Undo() && s.Document.ToJson() == before);
            s.Redo();
            Check("G95 yinele: grup ve tarif geri gelir", G95G(s).Recipe != null && G95G(s).Items.Count == 12);

            // aralıkta başka efekt varsa (boşluğa sığsa bile) yeni iz
            s = G95Session();
            G94Ok(s, "addEffect", G94Fx("mono", 500, 400));   // 0 ve 960'taki flaşların arasında
            r = G95Place(s, "{\"effect\":\"flash\",\"every\":2,\"layer\":\"free\",\"label\":\"Flaşlar\"}");
            Check("G95 aralık tamamen boş değilse yeni iz (araya karışmaz) + uyarı", s.Document.FindTrack("trk_1").Items.Count == 1 && G95Items(s).Count == 12
                && s.Document.Tracks.Single(t => t.Items.Count == 12).Id != "trk_1" && r.Warnings.Any(w => w.Contains("Yeni iz")), G94Map(s));
            Check("G95 verilen etiket grubun adı", G95G(s).Label == "Flaşlar");
            s = G95Session();
            G94Ok(s, "addEffect", G94Fx("mono", 500, 400));
            G95Place(s, "{\"effect\":\"flash\",\"fromMs\":4000,\"toMs\":8000,\"layer\":\"free\"}");
            Check("G95 aralığın dışındaki efekt engel değil: aynı iz", s.Document.Tracks.Count(t => t.Items.Count > 0) == 1, G94Map(s));

            // paket: her vuruşa ayrı grup değil, tek grup
            s = G95Session();
            r = G95Place(s, "{\"pack\":{\"label\":\"K\",\"items\":[{\"effect\":\"flash\",\"offsetMs\":0},{\"effect\":\"shake\",\"offsetMs\":60,\"seed\":5}]},\"every\":2,\"layer\":\"free\"}");
            Check("G95 paket: tek grup (24 öğe), tek iz, ad paketten, 'placeOnBeats · 12 kombo'", G95G(s).Items.Count == 24 && G95G(s).Label == "K" && s.Document.Tracks.Count(t => t.Items.Count > 0) == 1
                && s.History.Last().Label == "placeOnBeats · 12 kombo" && r.BeatPlans[0].ItemsPerPlace == 2, G94Map(s));
            Check("G95 paketteki tohum korunur, verilmeyen her vuruşta farklı", G95Items(s).Where(e => e.Effect == "shake").All(e => e.Seed == 5)
                && G95Items(s).Where(e => e.Effect == "flash").Select(e => e.Seed).Distinct().Count() == 12);

            // içerik addEffect ile kurulanla aynı (tohum dışında)
            EditorSession a = G95Session(), b = G95Session();
            const string full = "\"effect\":\"shake\",\"every\":2,\"intensityByStrength\":true,\"intensity\":1.5,\"mix\":0.7,\"label\":\"S\",\"params\":{\"amplitude\":40},\"envelope\":{\"decayMs\":300}";
            CommandResult ra = G95Place(a, "{" + full + "}"), rb = G95Place(b, "{" + full + ",\"layer\":\"free\"}");
            Func<EditorSession, string> bare = x =>
            {
                var items = (JArray)JObject.Parse(x.Document.ToJson())["tracks"].Single(t => (string)t["kind"] == "effects")["items"];
                foreach (JObject e in items) e.Remove("seed");
                return items.ToString();
            };
            Check("G95 parçaların içeriği eski yoldakiyle aynı (yalnız tohum farklı)", bare(a) == bare(b));
            Check("G95 efekt uyarısı her parça için değil bir kez yazılır", rb.Warnings.Distinct().Count() == rb.Warnings.Count && ra.Warnings.Distinct().SequenceEqual(rb.Warnings), string.Join("|", rb.Warnings));

            // kilitli/gizli iz atlanır; yazının altında kalır
            s = G95Session();
            G94Ok(s, "setTrack", "{\"id\":\"trk_1\",\"locked\":true}");
            G94Ok(s, "addText", "{\"text\":\"A\",\"startMs\":0,\"durationMs\":3000}");
            G95Place(s, G95Flash2);
            int fx = s.Document.Tracks.FindIndex(t => t.Items.Count > 0), text = s.Document.Tracks.FindIndex(t => t.Kind == "text");
            Check("G95 kilitli iz atlanır, yeni iz yazının altında", s.Document.FindTrack("trk_1").Items.Count == 0 && fx >= 0 && fx < text, G94Map(s));
            Check("G95 describe grubu yeniden dizilebilir diye gösterir", s.DescribeProject().Contains("replaceGroup"));
        }

        // ---------------------------------------------------------------- D

        private static void G95_PlanEqualsPlaced()
        {
            Section("G95-D plan sayısı = konan sayı");
            string[] cases =
            {
                "{\"effect\":\"flash\"}", "{\"effect\":\"flash\",\"every\":2}", "{\"effect\":\"flash\",\"every\":4}", "{\"effect\":\"flash\",\"accentsOnly\":true}",
                "{\"effect\":\"flash\",\"minStrength\":0.6}", "{\"effect\":\"flash\",\"fromMs\":2000,\"toMs\":7000}", "{\"effect\":\"flash\",\"offsetMs\":700}",
                "{\"effect\":\"flash\",\"offsetMs\":-300,\"every\":2,\"minStrength\":0.5}", "{\"preset\":{\"effect\":\"shake\",\"durationMs\":900},\"every\":2}",
                "{\"pack\":{\"items\":[{\"effect\":\"flash\",\"offsetMs\":0},{\"effect\":\"shake\",\"offsetMs\":900}]}}", "{\"effect\":\"flash\",\"minStrength\":0.99}",
                "{\"effect\":\"flash\",\"fromMs\":\"beat:4\",\"toMs\":\"beat:9\"}"
            };
            var bad = new List<string>();
            int combos = 0, skipped = 0;
            foreach (bool busy in new[] { false, true })
                foreach (bool free in new[] { true, false })
                    foreach (string json in cases)
                    {
                        if (!free && json.Contains("\"pack\"")) continue;   // "layer"sız taşan paket eskiden beri hata verir (aşağıda ayrıca)
                        EditorSession s = G95Session();
                        if (busy) { G94Ok(s, "addEffect", G94Fx("flash", 3000, 800)); G94Ok(s, "addEffect", G94Fx("shake", 6100, 400)); }
                        JObject args = G95Args(json);
                        if (free) args["layer"] = "free";
                        string before = s.Document.ToJson();
                        int had = s.Document.AllItems().Count();
                        BeatPlan plan = s.PlanBeats(args);
                        var dryArgs = (JObject)args.DeepClone();
                        dryArgs["dryRun"] = true;
                        long rev = s.Revision;
                        CommandResult dry = s.Execute("placeOnBeats", dryArgs);
                        bool untouched = s.Document.ToJson() == before && s.Revision == rev;
                        CommandResult r = s.Execute("placeOnBeats", args);
                        List<EffectItem> added = s.Document.AllItems().Where(e => r.CreatedIds.Contains(e.Id)).ToList();
                        bool same = plan.Ok && r.Ok && untouched && added.Count == plan.Count * plan.ItemsPerPlace && s.Document.AllItems().Count() - had == added.Count
                            && dry.BeatPlans.Single().ToJson().ToString() == plan.ToJson().ToString() && plan.Count + plan.Skipped.Count == plan.SelectedCount
                            && plan.Places.All(x => added.Any(e => e.StartMs == x.StartMs));
                        combos++;
                        skipped += plan.Skipped.Count;
                        if (!same) bad.Add(json + (free ? " free" : "") + (busy ? " dolu" : "") + " plan " + plan.Count + " konan " + added.Count + (r.Ok ? "" : " " + r.Errors[0]));
                    }
            Check("G95 " + combos + " birleşimde plan = dryRun = konan; dryRun belgeyi ve geçmişi değiştirmez (" + skipped + " atlama)", bad.Count == 0 && skipped > 20, string.Join(" | ", bad.Take(3)));

            EditorSession q = G95Session();
            G94Ok(q, "addEffect", G94Fx("flash", 3000, 800));
            BeatPlan p = q.PlanBeats(G95Args("{\"effect\":\"flash\",\"offsetMs\":700,\"layer\":\"free\"}"));
            Check("G95 atlama nedenleri: aynı efekt ve proje dışı", p.Skipped.Any(x => x.Reason == BeatSkip.SameEffect && x.StartMs < 3800) && p.Skipped.Any(x => x.Reason == BeatSkip.Outside && x.StartMs >= 12000)
                && p.Skipped.All(x => x.StartMs == x.BeatMs + 700), p.ToJson().ToString(Newtonsoft.Json.Formatting.None));

            // hatada da aynı: planın hatası = komutun hatası
            var errors = new List<string>();
            foreach (string json in new[]
            {
                "{}", "{\"effect\":\"flash\",\"every\":3}", "{\"effect\":\"flash\",\"every\":9}", "{\"effect\":\"flashh\"}", "{\"effect\":\"flash\",\"media\":\"md_9\"}", "{\"effect\":\"flash\",\"yok\":1}",
                "{\"effect\":\"flash\",\"replaceGroup\":\"gr_9\"}", "{\"preset\":{\"effect\":\"flash\",\"track\":\"trk_1\"},\"layer\":\"free\"}", "{\"effect\":\"flash\",\"fromMs\":\"beat:999\"}",
                "{\"pack\":{\"items\":[{\"effect\":\"flash\",\"offsetMs\":0},{\"effect\":\"shake\",\"offsetMs\":900}]}}"
            })
            {
                EditorSession s = G95Session();
                BeatPlan plan = s.PlanBeats(G95Args(json));
                CommandResult r = s.Execute("placeOnBeats", G95Args(json));
                if (plan.Ok || r.Ok || plan.Errors[0].ToString() != r.Errors[0].ToString()) errors.Add(json + ": " + plan.Errors.FirstOrDefault() + " ≠ " + r.Errors.FirstOrDefault());
            }
            Check("G95 hatalı 10 girdide planın hatası komutunkiyle aynı", errors.Count == 0, string.Join(" | ", errors.Take(2)));
        }

        // ---------------------------------------------------------------- C

        private static void G95_Relayout()
        {
            Section("G95-C yeniden dizme: 2 → 4 → 2");
            EditorSession s = G95Session();
            G94Ok(s, "addEffect", G94Fx("mono", 500, 400));
            G95Place(s, "{\"effect\":\"shake\",\"every\":2,\"layer\":\"free\",\"label\":\"S\"}");
            G94Ok(s, "addTrack", "{\"kind\":\"effects\"}");
            string id = G95G(s).Id, order = string.Join(",", s.Document.Tracks.Select(t => t.Id)), track = s.Document.Tracks.Single(t => t.Items.Count == 12).Id;
            // aynı izde grubun önünde ve arkasında kullanıcının efektleri: zincirdeki yer korunmalı
            G94Ok(s, "addEffect", G94Fx("mono", 100, 400, "{\"track\":\"" + track + "\",\"index\":0}"));
            G94Ok(s, "addEffect", G94Fx("mono", 11500, 400, "{\"track\":\"" + track + "\"}"));
            string first = G95Content(s), firstJson = s.Document.ToJson();
            var oldIds = G95G(s).Items.ToList();

            CommandResult r = G95Place(s, "{\"replaceGroup\":\"" + id + "\",\"every\":4}");
            Check("G95 {replaceGroup, every 4} yeter: 6 parça, tarif güncel", G95Items(s).Count == 6 && (int)G95G(s).Recipe.Args["every"] == 4 && (string)G95G(s).Recipe.Args["effect"] == "shake");
            Check("G95 grup kimliği, adı, iz ve iz sırası aynı; eski parçalar yok, kimlikleri yeniden verilmedi", G95G(s).Id == id && G95G(s).Label == "S" && string.Join(",", s.Document.Tracks.Select(t => t.Id)) == order
                && G95G(s).Items.All(x => s.Document.FindTrack(track).Items.Any(e => e.Id == x)) && !G95G(s).Items.Intersect(oldIds).Any() && oldIds.All(x => s.Document.FindItem(x) == null), G94Map(s));
            Check("G95 elle değişen yokken uyarı yok", r.Warnings.Count == 0 && r.BeatPlans.Single().EditedCount == 0, string.Join("|", r.Warnings));
            s.Undo();
            Check("G95 tek geri al: bayt bayt önceki belge", s.Document.ToJson() == firstJson);
            s.Redo();
            G95Place(s, "{\"replaceGroup\":\"" + id + "\",\"every\":2}");
            Check("G95 2 → 4 → 2: ilk ve son belge aynı içerik (tohumlar dahil; kimlik ve parmak izi hariç)", G95NoHash(first) == G95NoHash(G95Content(s)));
            Check("G95 parmak izleri de aynı (içerikten hesaplanır)", first == G95Content(s));

            G95Place(s, "{\"replaceGroup\":\"" + id + "\"}");
            Check("G95 aynı ayarla yeniden dizme içeriği değiştirmez", first == G95Content(s));

            // Batch'te ve takma adla
            CommandResult b = s.Execute("[{\"command\":\"placeOnBeats\",\"args\":{\"replaceGroup\":\"" + id + "\",\"every\":4}},{\"command\":\"placeOnBeats\",\"args\":{\"replaceGroup\":\"" + id + "\",\"offsetMs\":0}}]");
            Check("G95 toplu komutta art arda: iki plan, ikinci tarif birincinin üstüne", b.Ok && b.BeatPlans.Count == 2 && G95Items(s).Count == 6 && G95Items(s)[1].StartMs == 2000);
        }

        private static string G95NoHash(string content)
        {
            return System.Text.RegularExpressions.Regex.Replace(content, "\"[0-9a-f]{16}\"", "\"h\"");
        }

        private static void G95_Edits()
        {
            Section("G95-C elle değişen parçalar");
            Func<string, int> edited = null;
            EditorSession s = null;
            Action start = () => { s = G95Session(); G95Place(s, G95Flash2); };
            edited = args => s.PlanBeats(G95Args("{\"replaceGroup\":\"" + G95G(s).Id + "\",\"every\":4}")).EditedCount;
            start();
            Check("G95 değişmemişken 0", edited(null) == 0);
            var edits = new Dictionary<string, Func<string, string>>
            {
                { "setItem", x => "{\"command\":\"setItem\",\"args\":{\"id\":\"" + x + "\",\"intensity\":0.5}}" },
                { "zaman", x => "{\"command\":\"setItem\",\"args\":{\"id\":\"" + x + "\",\"startMs\":77}}" },
                { "parametre", x => "{\"command\":\"setParam\",\"args\":{\"id\":\"" + x + "\",\"name\":\"strength\",\"value\":0.123}}" },
                { "keyframe", x => "{\"command\":\"setKeyframe\",\"args\":{\"id\":\"" + x + "\",\"path\":\"mix\",\"tMs\":0,\"v\":0.4}}" },
                { "silme", x => "{\"command\":\"removeItem\",\"args\":{\"id\":\"" + x + "\"}}" },
                { "başka katman", x => "{\"command\":\"moveToLayer\",\"args\":{\"ids\":[\"" + x + "\"],\"direction\":\"up\"}}" }
            };
            foreach (var e in edits)
            {
                start();
                List<string> ids = G95G(s).Items.ToList();
                foreach (string x in ids.Skip(3).Take(2)) { CommandResult er = s.Execute(e.Value(x)); if (!er.Ok) throw new InvalidOperationException(e.Key + ": " + er.Errors[0]); }
                int planned = edited(null);
                CommandResult r = G95Place(s, "{\"replaceGroup\":\"" + G95G(s).Id + "\",\"every\":4}");
                Check("G95 " + e.Key + ": 2 parça → planda 2, uyarıda 2, sonuç temiz 6 parça tek izde", planned == 2 && r.Warnings.Any(w => w.StartsWith("2 parçadaki elle yapılan değişiklik silindi"))
                    && G95Items(s).Count == 6 && s.Document.AllItems().Count() == 6 && s.Document.Tracks.Count(t => t.Kind == "effects") == 1 && edited(null) == 0, planned + " · " + string.Join("|", r.Warnings) + " · " + G94Map(s));
            }

            // Elle değişiklik OLMAYANLAR
            start();
            G94Ok(s, "moveToLayer", "{\"ids\":[\"" + G95G(s).Id + "\"],\"newTrackAt\":0}");
            Check("G95 grubun tamamı başka katmana alınınca 0", edited(null) == 0);
            G94Ok(s, "moveClip", "{\"id\":\"cl_1\",\"startMs\":130}");
            Check("G95 müzik kaydırılınca (parçalara dokunulmadı) 0", edited(null) == 0);
            s = G95Session();
            G95Place(s, "{\"preset\":{\"effect\":\"mono\",\"untilEnd\":true},\"every\":4,\"layer\":\"free\"}");
            G94Ok(s, "addText", "{\"text\":\"A\",\"startMs\":11000,\"durationMs\":9000}");
            Check("G95 'sona kadar' efekt proje uzayınca kendiliğinden uzar: 0", edited(null) == 0 && G95Items(s)[0].Envelope.TotalMs == 20000, G95Items(s)[0].Envelope.TotalMs.ToString());
            start();
            CommandResult dry = s.Execute("placeOnBeats", G95Args("{\"replaceGroup\":\"" + G95G(s).Id + "\",\"dryRun\":true}"));
            Check("G95 dryRun + replaceGroup: editedCount JSON'da, grup yerinde", (int)JObject.Parse(dry.ToJson())["beatPlans"][0]["editedCount"] == 0 && G95G(s).Items.Count == 12);
        }

        private static void G95_SharedSettings()
        {
            Section("G95-C hepsini birden ayarla");
            EditorSession s = G95Session();
            G95Place(s, "{\"effect\":\"flash\",\"every\":2,\"layer\":\"free\",\"params\":{\"strength\":0.5},\"envelope\":{\"decayMs\":300}}");
            string id = G95G(s).Id;
            G95Place(s, "{\"replaceGroup\":\"" + id + "\",\"intensity\":0.6,\"params\":{\"color\":\"#FF0000\"},\"envelope\":{\"attackMs\":11}}");
            JObject args = G95G(s).Recipe.Args;
            Check("G95 ortak ayar bütün parçalara ve tarife yazılır; params/envelope alan alan birleşir", G95Items(s).Count == 12 && G95Items(s).All(e => e.Intensity == 0.6 && (double)e.Params["strength"] == 0.5
                && (string)e.Params["color"] == "#FF0000" && e.Envelope.AttackMs == 11 && e.Envelope.DecayMs == 300) && (double)args["intensity"] == 0.6 && (double)args["params"]["strength"] == 0.5
                && args["replaceGroup"] == null && args["dryRun"] == null && (string)args["layer"] == "free", args.ToString(Newtonsoft.Json.Formatting.None));
            G95Place(s, "{\"replaceGroup\":\"" + id + "\",\"effect\":\"shake\"}");
            Check("G95 başka efekte geçince eski efektin params/envelope'u düşer, vuruş seçimi kalır", G95Items(s).Count == 12 && G95Items(s).All(e => e.Effect == "shake") && G95G(s).Recipe.Args["params"] == null && (int)G95G(s).Recipe.Args["every"] == 2);
            G95Place(s, "{\"replaceGroup\":\"" + id + "\",\"pack\":{\"items\":[{\"effect\":\"flash\",\"offsetMs\":0},{\"effect\":\"mono\",\"offsetMs\":20}]}}");
            Check("G95 pakete geçilir (şiddet düşer)", G95Items(s).Count == 24 && G95G(s).Recipe.Args["effect"] == null && G95G(s).Recipe.Args["intensity"] == null);
            ExpectError(s, "bilerek-boz: paket grubunda ortak 'intensity' sessizce yok sayılmaz", "placeOnBeats", "{\"replaceGroup\":\"" + id + "\",\"intensity\":0.5}", ErrorCodes.InvalidValue, "pack.items", ".intensity");
        }

        // ---------------------------------------------------------------- B

        private static void G95_SaveOpen()
        {
            Section("G95-B tarif belgede");
            EditorSession s = G95Session();
            G95Place(s, "{\"effect\":\"shake\",\"every\":2,\"layer\":\"free\",\"intensityByStrength\":true}");
            string json = s.Document.ToJson(), file = Path.Combine(_g46Dir, "tarif.vfxproj");
            ProjectFile.Save(file, s.Document);
            ProjectLoadResult open = ProjectFile.Load(file);
            EditorSession o = NewSession(open.Document);
            Check("G95 kaydet-aç: tarif aynen, uyarı yok, elle değişen 0", open.Success && open.Warnings.Count == 0 && open.Document.ToJson() == json && (string)G95G(o).Recipe.Args["effect"] == "shake"
                && o.PlanBeats(G95Args("{\"replaceGroup\":\"gr_1\"}")).EditedCount == 0, string.Join("|", open.Warnings));
            G95Place(o, "{\"replaceGroup\":\"gr_1\",\"every\":4}");
            Check("G95 açılan projede yeniden dizilir", G95Items(o).Count == 6);
            Check("G95 schemaVersion değişmedi", (int)JObject.Parse(json)["schemaVersion"] == 2);

            // tarifsiz eski proje
            EditorSession old = G95Session();
            G94Ok(old, "placePack", "{\"atMs\":1000,\"label\":\"K\",\"items\":[{\"effect\":\"flash\",\"offsetMs\":0},{\"effect\":\"shake\",\"offsetMs\":50}]}");
            string oldJson = old.Document.ToJson();
            Check("G95 tarifsiz grup JSON'da 'recipe' taşımaz, aç-kaydet bayt bayt aynı", !oldJson.Contains("recipe") && ProjectDocument.Parse(oldJson).Document.ToJson() == oldJson);

            // bozuk tarif: belge açılır, grup düz grup
            string[] broken = { "5", "{\"command\":\"placeOnBeats\"}", "{\"command\":\"baskaKomut\",\"args\":{}}", "{\"command\":\"placeOnBeats\",\"args\":{\"every\":\"iki\"}}",
                "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"gelecek\":1}}", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\"},\"placed\":[1]}", "[]", "{\"command\":7,\"args\":{}}" };
            var bad = new List<string>();
            foreach (string b in broken)
            {
                JObject doc = JObject.Parse(json);
                doc["groups"][0]["recipe"] = JToken.Parse(b);
                ProjectLoadResult l = ProjectDocument.Parse(doc.ToString());
                if (!l.Success || l.Document.Groups[0].Recipe != null || l.Document.Groups[0].Items.Count != 12 || l.Warnings.Count != 1 || !l.Warnings[0].Contains("gr_1") || l.WarningItems[0].Key == null)
                    bad.Add(b + " → " + (l.Success ? string.Join("|", l.Warnings) : l.Errors[0].ToString()));
            }
            Check("bilerek-boz: bozuk tarifin " + broken.Length + " biçimi belgeyi açılmaz yapmaz (düz grup + uyarı)", bad.Count == 0, string.Join(" || ", bad.Take(2)));
            JObject hand = JObject.Parse(json);
            ((JObject)hand["groups"][0]["recipe"]).Remove("placed");
            EditorSession h = NewSession(ProjectDocument.Parse(hand.ToString()).Document);
            Check("G95 'placed' yoksa (elle yazılmış tarif) hepsi değişmiş sayılır: silmeden önce haber verilir", h.PlanBeats(G95Args("{\"replaceGroup\":\"gr_1\"}")).EditedCount == 12);
        }

        private static void G95_Copies()
        {
            EditorSession s = G95Session();
            G95Place(s, G95Flash2);
            // Arayüzün kopyala/yapıştır ve çoğaltma yolu: ItemCopy + groupItems
            var cmds = new JArray();
            var ids = new List<string>();
            var counters = ItemCopy.CountersOf(s.Document);
            foreach (EffectItem e in G95Items(s).Take(3)) ItemCopy.AppendEffectPaste(cmds, e, "trk_1", e.StartMs + 200, counters, ids);
            cmds.Add(new JObject { ["command"] = "groupItems", ["args"] = new JObject { ["ids"] = new JArray(ids) } });
            CommandResult r = s.ExecuteBatch(cmds);
            Check("G95 kopya düz gruptur, özgün grubun tarifi durur", r.Ok && s.Document.Groups.Count == 2 && s.Document.Groups[1].Recipe == null && s.Document.Groups[0].Recipe != null, r.Ok ? "" : r.Errors[0].ToString());
            ComboExtract combo = ComboContent.FromSelection(s.Document, new[] { "gr_1" });
            G94Ok(s, "placeCombo", new JObject { ["atMs"] = 0, ["content"] = combo.Content, ["layer"] = "free" });
            Check("G95 kombo olarak kaydedilip bırakılan grup da tarif taşımaz", !combo.Content.ToString().Contains("recipe") && s.Document.Groups.Last().Recipe == null);
            List<string> members = s.Document.FindGroup("gr_1").Items.ToList();
            G94Ok(s, "ungroup", "{\"id\":\"gr_1\"}");
            G94Ok(s, "groupItems", new JObject { ["ids"] = new JArray(members) });
            Check("G95 ungroup tarifi de siler (yeniden gruplayınca geri gelmez)", s.Document.Groups.All(g => g.Recipe == null) && !s.Document.ToJson().Contains("\"recipe\""));
        }

        // ---------------------------------------------------------------- Uzun efekt, iki video

        private static void G95_LongAndTwoVideos()
        {
            Section("G95 uzun efekt ve iki video");
            EditorSession s = G95Session();
            G95Place(s, "{\"preset\":{\"effect\":\"mono\",\"durationMs\":1800},\"layer\":\"free\"}");
            Check("G95 efekt vuruş aralığından (500 ms) uzun: 24 parça yine tek iz, tek grup", G95Items(s).Count == 24 && s.Document.Tracks.Count(t => t.Items.Count > 0) == 1, G94Map(s));

            string a = G46FakeAudio("g95_v1", 6000, 0.9, 500, 500), b = G46FakeAudio("g95_v2", 6000, 0.9, 500, 500);
            s = NewSession();
            G94Ok(s, "setMedia", new JObject { ["path"] = a, ["fps"] = "30/1", ["durationMs"] = 6000, ["width"] = 320, ["height"] = 180 });
            G94Ok(s, "addMedia", new JObject { ["path"] = b, ["kind"] = "video", ["durationMs"] = 6000, ["width"] = 320, ["height"] = 180 });
            G94Ok(s, "addClip", "{\"media\":\"md_2\",\"startMs\":6000}");
            CommandResult r = G95Place(s, "{\"effect\":\"flash\",\"every\":2,\"media\":\"md_2\",\"layer\":\"free\"}");
            Check("G95 ikinci videonun vuruşları konuyor, 'dışında' diye atlanan yok", G95Items(s).Count >= 5 && G95Items(s).All(e => e.StartMs >= 6000) && r.BeatPlans[0].Skipped.Count == 0, G95Items(s).Count.ToString());
            G95Place(s, "{\"effect\":\"flash\",\"every\":2,\"media\":\"md_1\",\"layer\":\"free\"}");
            Check("G95 birinci videonunkiler ikinci grup; aralıklar ayrı, aynı iz", s.Document.Groups.Count == 2 && s.Document.Tracks.Count(t => t.Items.Count > 0) == 1, G94Map(s));
        }

        // ---------------------------------------------------------------- Bilerek-boz

        private sealed class G95Source : IEffectSource
        {
            private readonly IEffectSource _inner;
            private readonly string _gone;
            public G95Source(IEffectSource inner, string gone) { _inner = inner; _gone = gone; }
            public MyProject.Effects.EffectDescriptor Resolve(string code) { return code == _gone ? null : _inner.Resolve(code); }
            public IReadOnlyList<string> Codes { get { return _inner.Codes.Where(c => c != _gone).ToList(); } }
        }

        private static void G95_Errors()
        {
            Section("G95 bilerek-boz");
            EditorSession s = G95Session();
            G95Place(s, G95Flash2);
            G94Ok(s, "placePack", "{\"atMs\":1000,\"items\":[{\"effect\":\"shake\",\"offsetMs\":0}]}");
            ExpectError(s, "bilerek-boz: olmayan grup", "placeOnBeats", "{\"replaceGroup\":\"gr_7\"}", ErrorCodes.NotFound, "gr_1", ".replaceGroup");
            ExpectError(s, "bilerek-boz: tarifsiz grup", "placeOnBeats", "{\"replaceGroup\":\"gr_2\",\"every\":2}", ErrorCodes.InvalidValue, "gr_1", ".replaceGroup");
            ExpectError(s, "bilerek-boz: geçersiz yeni ayar", "placeOnBeats", "{\"replaceGroup\":\"gr_1\",\"params\":{\"yok\":1}}", ErrorCodes.UnknownParam, "strength");
            ExpectError(s, "bilerek-boz: layer'ın başka değeri", "placeOnBeats", "{\"effect\":\"flash\",\"layer\":\"top\"}", ErrorCodes.InvalidValue, null, ".layer");
            G94Ok(s, "setTrack", "{\"id\":\"trk_1\",\"locked\":true}");
            ExpectError(s, "bilerek-boz: grubun izi kilitli", "placeOnBeats", "{\"replaceGroup\":\"gr_1\",\"every\":4}", ErrorCodes.TrackLocked, "setTrack");
            Check("bilerek-boz: plan da kilidi söyler", s.PlanBeats(G95Args("{\"replaceGroup\":\"gr_1\",\"every\":4}")).Errors.Any(e => e.Code == ErrorCodes.TrackLocked));
            G94Ok(s, "setTrack", "{\"id\":\"trk_1\",\"locked\":false}");

            string before = s.Document.ToJson();
            int steps = s.History.Count;
            CommandResult none = s.Execute("placeOnBeats", G95Args("{\"replaceGroup\":\"gr_1\",\"minStrength\":0.99}"));
            Check("bilerek-boz: 0 vuruş → eski grup kalır, uyarı, geçmiş adımı yok", none.Ok && s.Document.ToJson() == before && s.History.Count == steps && none.Warnings.Any(w => w.Contains("olduğu gibi kaldı")), string.Join("|", none.Warnings));
            none = s.Execute("placeOnBeats", G95Args("{\"effect\":\"flash\",\"every\":2,\"layer\":\"free\"}"));
            Check("bilerek-boz: bütün yerler dolu → boş iz/grup açılmaz", none.Ok && s.Document.ToJson() == before && none.BeatPlans[0].Count == 0 && none.BeatPlans[0].Skipped.Count == 12);

            var gone = new EditorSession(ProjectDocument.Parse(before).Document, new G95Source(new BuiltInEffectSource(), "flash"), () => _now, 42);
            ExpectError(gone, "bilerek-boz: grubun efekti silinmiş → hata, grup durur", "placeOnBeats", "{\"replaceGroup\":\"gr_1\",\"every\":4}", ErrorCodes.UnknownEffect, null);
            G95Place(gone, "{\"replaceGroup\":\"gr_1\",\"effect\":\"shake\"}");
            Check("G95 silinmiş efektin grubu başka efekte çevrilebilir", gone.Document.FindGroup("gr_1").Items.All(x => gone.Document.FindItem(x).Effect == "shake"));
        }

        // ---------------------------------------------------------------- E

        private static void G95_CreatedIds()
        {
            Section("G95-E placeSfxOnCuts ve placeTransitionsOnBeats: createdIds eksiksiz, tek geri al");
            Func<EditorSession, HashSet<string>> all = x => new HashSet<string>(x.Document.MediaPool.Select(m => m.Id).Concat(x.Document.AllEffectItems().Select(e => e.Id))
                .Concat(x.Document.Tracks.SelectMany(t => t.Clips.Select(k => k.Id).Concat(t.Texts.Select(k => k.Id)).Concat(t.Transitions.Select(k => k.Id)))));
            string v = G46FakeAudio("g95_kes", 12100, 0.9, 0, 500);
            EditorSession s = NewSession();
            G94Ok(s, "setMedia", new JObject { ["path"] = v, ["fps"] = "30/1", ["durationMs"] = 12000, ["width"] = 320, ["height"] = 180 });
            // iki kesimi aşan klip efekti: bölünce sağ parçaya yeni kimlikle kopyalanır
            G94Ok(s, "addEffect", "{\"effect\":\"mono\",\"startMs\":500,\"durationMs\":9000,\"clip\":\"cl_1\"}");
            foreach (string cmd in new[]
            {
                "{\"command\":\"placeTransitionsOnBeats\",\"args\":{\"transition\":\"push\",\"every\":4}}",
                "{\"command\":\"placeSfxOnCuts\",\"args\":{\"kind\":\"impact\",\"on\":\"cuts\"}}",
                "{\"command\":\"placeSfxOnCuts\",\"args\":{\"kind\":\"impact\",\"on\":\"beats\",\"every\":2,\"offsetMs\":20}}"
            })
            {
                string before = s.Document.ToJson();
                HashSet<string> had = all(s);
                int steps = s.History.Count;
                CommandResult r = s.Execute(cmd);
                var made = all(s);
                made.ExceptWith(had);
                string name = (string)JObject.Parse(cmd)["command"] + " " + (JObject.Parse(cmd)["args"]["on"] ?? "");
                bool ids = r.Ok && made.Count > 3 && made.SetEquals(r.CreatedIds) && r.CreatedIds.Distinct().Count() == r.CreatedIds.Count;
                bool one = s.History.Count == steps + 1 && s.Undo() && s.Document.ToJson() == before && s.Redo();
                Check("G95 " + name + ": üretilen " + made.Count + " öğenin hepsi createdIds'te, tek geri al, grup yok", ids && one && s.Document.Groups.Count == 0,
                    r.Ok ? "eksik: " + string.Join(",", made.Except(r.CreatedIds)) + " fazla: " + string.Join(",", r.CreatedIds.Except(made)) : r.Errors[0].ToString());
            }
        }

        // ---------------------------------------------------------------- Hız

        private static void G95_Speed()
        {
            Section("G95 hız: 20 dakikalık müzik");
            const long ms = 1200000;
            string clip, wav = G46FakeAudio("g95_20dk", ms, 0.9, 0, 500);
            // gerçeğe yakın büyüklükte analiz: 10 ms'lik dört bant, saniyelik ses yüksekliği, binlerce onset
            MediaAnalysis big = AnalysisCache.TryLoad(wav);
            Func<int, byte[]> band = k => Enumerable.Range(0, (int)(ms / 10)).Select(i => (byte)(i * k % 256)).ToArray();
            big.Levels = new LevelEnvelope { Full = band(3), Bass = band(5), Mid = band(7), High = band(11) };
            big.Loudness = new LoudnessResult();
            for (long t = 0; t < ms; t += 1000) big.Loudness.ShortTerm.Add(new LoudnessPoint { AtMs = t, Lufs = -14.5 });
            AnalysisCache.Save(wav, big);
            EditorSession s = G46Session(ms, wav, ms, out clip);
            G95Place(s, "{\"effect\":\"flash\",\"every\":4,\"toMs\":790000,\"layer\":\"free\"}");
            var grid = new BeatGridCache();
            JObject args = G95Args("{\"replaceGroup\":\"gr_1\",\"every\":4,\"minStrength\":0.1}");
            Func<IList<AnalyzedMedia>, double> median = null;
            int count = 0;
            median = x =>
            {
                var times = new List<double>();
                for (int i = 0; i < 15; i++)
                {
                    var w = Stopwatch.StartNew();
                    BeatPlan p = s.PlanBeats(args, x == null ? null : grid.Analyses(s.Document));
                    times.Add(w.Elapsed.TotalMilliseconds);
                    count = p.Count;
                }
                return times.OrderBy(t => t).ElementAt(7);
            };
            double warm = median(grid.Analyses(s.Document)), disk = median(null);
            Check("G95 plan (2400 vuruş, " + count + " yer, 396 parçalı grup): ortanca " + warm.ToString("0.0") + " ms ≤ 50 (hazır analizle); diskten okuyarak " + disk.ToString("0.0") + " ms", count == 396 && warm <= 50);
            Check("G95 hazır analizle ve diskten plan aynı", s.PlanBeats(args, grid.Analyses(s.Document)).ToJson().ToString() == s.PlanBeats(args).ToJson().ToString());
        }
    }
}
