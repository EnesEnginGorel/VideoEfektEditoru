using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G57-A: efekt biçimi v3 — applyStyle, randomizeParams, seçim/tamsayı parametre doğrulaması, katalog (choices/isInt/group/handles/styles), describer.
    internal static partial class Program
    {
        private static EditorSession G57Session(string effect, string extra = "")
        {
            EditorSession s = NewSession();
            CommandResult r = Run(s, "addEffect", "{\"effect\":\"" + effect + "\",\"startMs\":0" + extra + "}");
            if (!r.Ok) throw new InvalidOperationException("addEffect " + effect + ": " + string.Join(" | ", r.Errors.Select(e => e.ToString())));
            return s;
        }

        private static string G57Item(EditorSession s) { return s.Document.EffectsTrack.Items.Last().Id; }

        private static EffectItem G57Fx(EditorSession s, string id) { return s.Document.FindItem(id); }

        private static void T_G57_Commands()
        {
            Section("G57-A) hızlı stil, zar, seçim/tamsayı parametre doğrulaması, katalog");

            // ---------------- applyStyle
            EditorSession s = G57Session("sparks");
            string id = G57Item(s);
            string untouchedBefore = (string)G57Fx(s, id).Params["color"];
            double lifeBefore = (double)G57Fx(s, id).Params["life"];
            string docBefore = s.Document.ToJson();
            long revBefore = s.Revision;
            CommandResult r = Run(s, "applyStyle", "{\"id\":\"" + id + "\",\"style\":\"Kar yağışı\"}");
            EffectItem fx = G57Fx(s, id);
            Check("applyStyle 'Kar yağışı': çeşit 3 (Kar), adet 40, yön 90, yayılma 170, renk #EAF4FF", r.Ok && (double)fx.Params["kind"] == 3 && (double)fx.Params["count"] == 40 && (double)fx.Params["dir"] == 90 &&
                  (double)fx.Params["spread"] == 170 && (string)fx.Params["color"] == "#EAF4FF", r.Ok ? fx.Params.ToString(Newtonsoft.Json.Formatting.None) : string.Join(" | ", r.Errors.Select(e => e.ToString())));
            Check("applyStyle: stilde olmayan ayar (ömür) olduğu gibi kalır; stilin zarf alanı (decayMs 1400) uygulanır", (double)fx.Params["life"] == lifeBefore && fx.Envelope.DecayMs == 1400 && fx.Envelope.AttackMs == 20);
            Check("applyStyle tek komut = tek revision", s.Revision == revBefore + 1);
            Check("applyStyle tek geri al adımı: Undo belgeyi BİREBİR eski hâline döndürür", s.Undo() && s.Document.ToJson() == docBefore && (string)G57Fx(s, id).Params["color"] == untouchedBefore);
            Check("applyStyle sonra Yinele (Redo) stili geri getirir", s.Redo() && (double)G57Fx(s, id).Params["kind"] == 3);

            // stil adı büyük/küçük harf duyarsız
            EditorSession s2 = G57Session("sparks");
            Check("applyStyle adı büyük/küçük harf duyarsız ('KOR YÜKSELİŞİ' ≠ yazım farkı: 'kor yükselişi')", Run(s2, "applyStyle", "{\"id\":\"" + G57Item(s2) + "\",\"style\":\"kor yükselişi\"}").Ok && (double)G57Fx(s2, G57Item(s2)).Params["kind"] == 4);

            // bilerek-boz: kötü girdiler REDDEDİLİR (belge ve revision değişmez)
            EditorSession b = G57Session("sparks");
            string bid = G57Item(b);
            ExpectError(b, "bilerek-boz: applyStyle yanlış stil adı → 'bunu mu demek istediniz' önerisi", "applyStyle", "{\"id\":\"" + bid + "\",\"style\":\"Altin yağmur\"}", ErrorCodes.NotFound, "bunu mu demek istediniz: 'Altın yağmur'", "style");
            ExpectError(b, "bilerek-boz: applyStyle hiç tanımsız stil → geçerli stil listesi ipucunda", "applyStyle", "{\"id\":\"" + bid + "\",\"style\":\"xyzxyzxyz\"}", ErrorCodes.NotFound, "Kaynak ateşi");
            ExpectError(b, "bilerek-boz: applyStyle olmayan öğe kimliği", "applyStyle", "{\"id\":\"fx_99\",\"style\":\"Kaynak ateşi\"}", ErrorCodes.NotFound, "fx_1", "id");
            EditorSession inv = G57Session("invert");
            ExpectError(inv, "bilerek-boz: stili olmayan efekte applyStyle → anlaşılır hata", "applyStyle", "{\"id\":\"" + G57Item(inv) + "\",\"style\":\"X\"}", ErrorCodes.NotFound, "styles");
            ExpectError(b, "bilerek-boz: applyStyle eksik 'style' alanı", "applyStyle", "{\"id\":\"" + bid + "\"}", ErrorCodes.MissingArg, null);
            // keyframe'li parametreye stil yazılamaz (yarım uygulama yok)
            Run(b, "setKeyframe", "{\"id\":\"" + bid + "\",\"path\":\"params.size\",\"tMs\":0,\"v\":3}");
            Run(b, "setKeyframe", "{\"id\":\"" + bid + "\",\"path\":\"params.size\",\"tMs\":300,\"v\":8}");
            ExpectError(b, "bilerek-boz: keyframe'li 'size' parametresine stil yazılamaz (setKeyframe/clearKeyframes ipucu, belge değişmez)", "applyStyle", "{\"id\":\"" + bid + "\",\"style\":\"Kaynak ateşi\"}", ErrorCodes.InvalidValue, "clearKeyframes");

            // ---------------- randomizeParams
            EditorSession z1 = G57Session("sparks"), z2 = G57Session("sparks");
            Run(z1, "randomizeParams", "{\"id\":\"" + G57Item(z1) + "\",\"seed\":12}");
            Run(z2, "randomizeParams", "{\"id\":\"" + G57Item(z2) + "\",\"seed\":12}");
            EffectItem a1 = G57Fx(z1, G57Item(z1)), a2 = G57Fx(z2, G57Item(z2));
            Check("randomizeParams aynı tohum (12) → iki ayrı oturumda AYNI değerler ve aynı efekt tohumu", a1.Params.ToString() == a2.Params.ToString() && a1.Seed == a2.Seed && a1.Seed == ParamDice.SeedFor(12));
            EditorSession z3 = G57Session("sparks");
            Run(z3, "randomizeParams", "{\"id\":\"" + G57Item(z3) + "\",\"seed\":13}");
            Check("randomizeParams farklı tohum (13) → farklı değerler", G57Fx(z3, G57Item(z3)).Params.ToString() != a1.Params.ToString());
            EffectDescriptor sd = new BuiltInEffectSource().Resolve("sparks");
            bool inRange = true; var changed = new List<string>();
            foreach (EffectParam p in sd.Params)
            {
                if (p.Type == "color") { if ((string)a1.Params[p.Name] != p.DefaultColor) { inRange = false; } continue; }   // renk @dice'sız: dokunulmaz
                double pv = (double)a1.Params[p.Name];
                if (p.HasDice) { if (pv < p.DiceMin - 1e-9 || pv > p.DiceMax + 1e-9 || (p.IsDiscrete && pv != Math.Floor(pv))) inRange = false; }
                else if (pv != p.Default) { inRange = false; changed.Add(p.Name); }
            }
            Check("randomizeParams: @dice'lı değerler aralıkta (tamsayılar tam), @dice'sız parametreler ve renk DEĞİŞMEZ", inRange, string.Join(",", changed));
            Run(z1, "randomizeParams", "{\"id\":\"" + G57Item(z1) + "\",\"seed\":99}");
            Check("randomizeParams tek geri al adımı: Undo tohum 12 hâline döner", z1.Undo() && G57Fx(z1, G57Item(z1)).Params.ToString() == a2.Params.ToString() && G57Fx(z1, G57Item(z1)).Seed == a2.Seed);

            // tohum verilmezse belgeden türetilir: belirlenimli (aynı geçmiş → aynı sonuç), her basışta farklı
            EditorSession n1 = G57Session("sparks"), n2 = G57Session("sparks");
            var seq1 = new List<string>(); var seq2 = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                Run(n1, "randomizeParams", "{\"id\":\"" + G57Item(n1) + "\"}"); seq1.Add(G57Fx(n1, G57Item(n1)).Params.ToString(Newtonsoft.Json.Formatting.None));
                Run(n2, "randomizeParams", "{\"id\":\"" + G57Item(n2) + "\"}"); seq2.Add(G57Fx(n2, G57Item(n2)).Params.ToString(Newtonsoft.Json.Formatting.None));
            }
            Check("randomizeParams tohumsuz: aynı geçmiş → aynı 3 sonuç (belirlenimli), art arda basışlar birbirinden farklı", seq1.SequenceEqual(seq2) && seq1.Distinct().Count() == 3);

            // @dice'sız efekt: yalnız tohum yenilenir + uyarı
            CommandResult noDice = Run(inv, "randomizeParams", "{\"id\":\"" + G57Item(inv) + "\",\"seed\":5}");
            Check("randomizeParams @dice'sız efekt (invert): başarılı, uyarı verir, yalnız efekt tohumu değişir", noDice.Ok && noDice.Warnings.Any(w => w.Contains("@dice")) && G57Fx(inv, G57Item(inv)).Seed == ParamDice.SeedFor(5));
            // keyframe'li parametre atlanır
            EditorSession kf = G57Session("sparks");
            string kid = G57Item(kf);
            Run(kf, "setKeyframe", "{\"id\":\"" + kid + "\",\"path\":\"params.speed\",\"tMs\":0,\"v\":0.5}");
            Run(kf, "setKeyframe", "{\"id\":\"" + kid + "\",\"path\":\"params.speed\",\"tMs\":400,\"v\":2}");
            double speedBase = (double)G57Fx(kf, kid).Params["speed"];
            CommandResult kr = Run(kf, "randomizeParams", "{\"id\":\"" + kid + "\",\"seed\":3}");
            Check("randomizeParams keyframe'li parametreye (speed) dokunmaz, uyarı verir", kr.Ok && (double)G57Fx(kf, kid).Params["speed"] == speedBase && kr.Warnings.Any(w => w.Contains("speed")));
            ExpectError(b, "bilerek-boz: randomizeParams olmayan öğe", "randomizeParams", "{\"id\":\"fx_77\",\"seed\":1}", ErrorCodes.NotFound, "fx_1");
            ExpectError(b, "bilerek-boz: randomizeParams aralık dışı tohum (-1)", "randomizeParams", "{\"id\":\"" + bid + "\",\"seed\":-1}", ErrorCodes.OutOfRange, null);

            // ---------------- seçim / tamsayı doğrulaması (setParam, addEffect)
            EditorSession v = G57Session("sparks");
            string vid = G57Item(v);
            Check("setParam seçim parametresi seçenek ADIYLA ('Konfeti') → belgeye sıra numarası 1 yazılır", Run(v, "setParam", "{\"id\":\"" + vid + "\",\"name\":\"kind\",\"value\":\"Konfeti\"}").Ok && (double)G57Fx(v, vid).Params["kind"] == 1);
            Check("setParam seçim sayıyla (2 = Yıldız) çalışır", Run(v, "setParam", "{\"id\":\"" + vid + "\",\"name\":\"kind\",\"value\":2}").Ok && (double)G57Fx(v, vid).Params["kind"] == 2);
            ExpectError(v, "bilerek-boz: seçimde yazım hatası 'Konfet' → 'bunu mu demek istediniz: Konfeti'", "setParam", "{\"id\":\"" + vid + "\",\"name\":\"kind\",\"value\":\"Konfet\"}", ErrorCodes.InvalidValue, "bunu mu demek istediniz: 'Konfeti'");
            ExpectError(v, "bilerek-boz: seçimde aralık dışı sıra (7) → seçenek listesi ipucunda", "setParam", "{\"id\":\"" + vid + "\",\"name\":\"kind\",\"value\":7}", ErrorCodes.OutOfRange, "4=Kor");
            ExpectError(v, "bilerek-boz: seçimde kesirli değer (1.5) reddedilir", "setParam", "{\"id\":\"" + vid + "\",\"name\":\"kind\",\"value\":1.5}", ErrorCodes.InvalidValue, "0=Kıvılcım");
            ExpectError(v, "bilerek-boz: tamsayı parametreye kesirli (47.5) reddedilir", "setParam", "{\"id\":\"" + vid + "\",\"name\":\"count\",\"value\":47.5}", ErrorCodes.InvalidValue, "yalnız tamsayılar");
            ExpectError(v, "bilerek-boz: tamsayı parametre aralık dışı (200) reddedilir", "setParam", "{\"id\":\"" + vid + "\",\"name\":\"count\",\"value\":200}", ErrorCodes.OutOfRange, "8..64");
            Check("setParam tamsayı (adet 50) kabul edilir", Run(v, "setParam", "{\"id\":\"" + vid + "\",\"name\":\"count\",\"value\":50}").Ok && (double)G57Fx(v, vid).Params["count"] == 50);
            CommandResult add = Run(NewSession(), "addEffect", "{\"effect\":\"sparks\",\"startMs\":0,\"params\":{\"kind\":\"Kar\",\"count\":24}}");
            Check("addEffect params'ta seçenek adı ve tamsayı kabul edilir", add.Ok);

            // keyframe: seçim/tamsayı ara değeri aşağı yuvarlanır (sandbox'ta render yok: sözleşme Quantize + Animatable ile sınanır; çizimde EffectChain aynı Quantize'ı uygular)
            EffectParam count = sd.Params.First(p => p.Name == "count");
            var keys = new List<Keyframe> { new Keyframe { TMs = 0, V = 40, Ease = "linear" }, new Keyframe { TMs = 1000, V = 60, Ease = "linear" } };
            double mid = Animatable.Evaluate(48, keys, 520L);   // 40 + 20·0.52 = 50.4
            Check("Keyframe adet 40→60: t=520 ms ham 50,4 → Quantize 50 (aşağı yuvarla, 'step' gibi basamaklı)", Math.Abs(mid - 50.4) < 1e-9 && count.Quantize(mid) == 50);
            Check("bilerek-boz: yuvarlamayan sürüm 50,4 verirdi (kontrol farkı görür)", count.Quantize(mid) != mid);

            // ---------------- katalog: listEffects / EffectCatalog
            var catalog = JArray.Parse(EffectCatalog.ToJson(new BuiltInEffectSource()));
            JToken sp = catalog.First(e => (string)e["code"] == "sparks");
            JToken spKind = sp["params"].First(p => (string)p["name"] == "kind");
            Check("listEffects sparks: params[kind].choices 5 seçenek, params[count].isInt, params[spread].group=advanced, dice aralığı",
                ((JArray)spKind["choices"]).Count == 5 && (bool)sp["params"].First(p => (string)p["name"] == "count")["isInt"] && (string)sp["params"].First(p => (string)p["name"] == "spread")["group"] == "advanced" &&
                ((JArray)spKind["dice"]).Count == 2);
            Check("listEffects sparks: handles (point + angle) ve styles (5, her biri name + params)", ((JArray)sp["handles"]).Count == 2 && ((JArray)sp["styles"]).Count == 5 && ((JArray)sp["styles"]).All(x => x["name"] != null && ((JObject)x["params"]).Count > 0));
            JToken invJson = catalog.First(e => (string)e["code"] == "invert");
            Check("bilerek-boz: eski efekt (invert) katalogda yeni alan TAŞIMAZ (choices/handles/styles yok)", invJson["handles"] == null && invJson["styles"] == null && invJson["params"].All(p => p["choices"] == null && p["isInt"] == null && p["group"] == null && p["dice"] == null));
            string old46 = EffectCatalog.ToJson(new BuiltInEffectSource());
            Check("Katalog JSON'u geçerli ve 46+ efekt içerir", catalog.Count >= 46 && old46.Length > 1000);

            // ---------------- describer
            EditorSession d = G57Session("sparks");
            Run(d, "setParam", "{\"id\":\"" + G57Item(d) + "\",\"name\":\"kind\",\"value\":\"Konfeti\"}");
            string text = d.DescribeProject();
            Check("Describe: seçim parametresi '1(Konfeti)' olarak yazılır", text.Contains("kind=1(Konfeti)"), text);
            Check("Describe: efekt özellik satırı (seçim, tamsayı, gelişmiş, tutamak, stil)", text.Contains("sparks → seçim kind=[0=Kıvılcım|1=Konfeti|2=Yıldız|3=Kar|4=Kor]") && text.Contains("tamsayı count=8..64") && text.Contains("gelişmiş: ") &&
                  text.Contains("tutamak: point(cx,cy), angle(dir)") && text.Contains("stil: Kaynak ateşi"), text);
            EditorSession old = G57Session("invert");
            Check("bilerek-boz: v3 özelliği olmayan efektte (invert) Describe özellik satırı ÇIKMAZ", !old.DescribeProject().Contains(" → "));
        }
    }
}
