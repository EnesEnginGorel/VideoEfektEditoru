using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G63-b: klip efektinde "untilEnd" (klip sonuna kadar): hold hesabı, kırpma/uzatma, kaydet → yükle, bölme, 60 sn sınırının kalkması.
    // Her grupta en az bir "bilerek-boz:" kontrolü.
    internal static partial class Program
    {
        private static EffectItem G63bFx(EditorSession s, string id) { return s.Document.FindItem(id); }

        private static ClipItem G63bOwner(EditorSession s, string effectId)
        {
            return s.Document.Tracks.SelectMany(t => t.Clips).First(c => c.Effects != null && c.Effects.Any(e => e.Id == effectId));
        }

        /// <summary>Klip efektinin bittiği yer (kliple göreli): başlangıç + zarf toplamı. "Klip sonuna kadar" ise klip uzunluğuna eşittir.</summary>
        private static long G63bEnd(EffectItem e) { return e.StartMs + e.Envelope.TotalMs; }

        private static string G63bErrors(CommandResult r) { return r.Ok ? "" : string.Join("; ", r.Errors.Select(e => e.ToString())); }

        private static void T_G63b()
        {
            Section("G63-b klip efektinde untilEnd: klip sonuna kadar (60 sn sınırı yok)");
            EditorSession s = G45Videoless(8000);
            string clip = G45ImageClip(s, 2000, 90000);   // klip 2000'de başlıyor: efekt zamanı kliple görelidir
            CommandResult add = s.Execute("addEffect", new JObject { ["effect"] = "colorkey", ["clip"] = clip, ["startMs"] = 0, ["untilEnd"] = true });
            string fx = add.Ok ? add.CreatedIds[0] : null;
            Check("klip efektinde untilEnd kabul edilir", add.Ok, G63bErrors(add));
            if (!add.Ok) return;
            Check("90 sn'lik klip: zarf toplamı 90000 (60000 sınırı yok), bayrak açık", G63bFx(s, fx).UntilEnd && G63bEnd(G63bFx(s, fx)) == 90000, G63bEnd(G63bFx(s, fx)).ToString());
            Check("klip efekti proje süresini uzatmaz (süre = klip sonu 92000)", Timeline.ProjectDurationMs(s.Document) == 92000, Timeline.ProjectDurationMs(s.Document).ToString());

            // ---------------------------------------------------------------- uzatma / kırpma: hold hemen güncellenir
            CommandResult longer = s.Execute("trimClip", new JObject { ["id"] = clip, ["durationMs"] = 120000 });
            Check("klip 120 sn'ye uzatılınca efekt hemen 120000'de biter", longer.Ok && G63bEnd(G63bFx(s, fx)) == 120000, G63bErrors(longer) + " " + G63bEnd(G63bFx(s, fx)));
            _now = _now.AddSeconds(5);   // art arda aynı komut tek geri al adımında birleşmesin
            CommandResult shorter = s.Execute("trimClip", new JObject { ["id"] = clip, ["durationMs"] = 5000 });
            Check("klip 5 sn'ye kırpılınca efekt hemen 5000'de biter", shorter.Ok && G63bEnd(G63bFx(s, fx)) == 5000, G63bErrors(shorter) + " " + G63bEnd(G63bFx(s, fx)));
            s.Undo();
            Check("geri al → yine 120000", G63bEnd(G63bFx(s, fx)) == 120000, G63bEnd(G63bFx(s, fx)).ToString());

            // başlangıç ve yükseliş/sönüm: hold = klip − start − attack − decay
            CommandResult part = s.Execute("addEffect", JObject.Parse("{\"effect\":\"flash\",\"clip\":\"" + clip + "\",\"startMs\":1000,\"untilEnd\":true,\"envelope\":{\"attackMs\":200,\"decayMs\":300}}"));
            EffectItem p = part.Ok ? G63bFx(s, part.CreatedIds[0]) : null;
            Check("hold = klip(120000) − start(1000) − attack(200) − decay(300) = 118500", p != null && p.Envelope.HoldMs == 118500, p == null ? G63bErrors(part) : p.Envelope.HoldMs.ToString());
            _now = _now.AddSeconds(5);
            s.Execute("trimClip", new JObject { ["id"] = clip, ["durationMs"] = 800 });
            Check("klip efekt başlangıcından kısa kalınca hold 0 (eksiye düşmez)", G63bFx(s, part.CreatedIds[0]).Envelope.HoldMs == 0, G63bFx(s, part.CreatedIds[0]).Envelope.HoldMs.ToString());
            s.Undo();

            // ---------------------------------------------------------------- video klibi: kırpma ve hız klip uzunluğunu değiştirir
            EditorSession v = G45Videoless(8000);
            v.Execute("addMedia", new JObject { ["path"] = "C:\\g63b.mp4", ["kind"] = "video", ["width"] = 320, ["height"] = 180, ["durationMs"] = 100000 });
            string vm = v.Document.MediaPool.Last().Id;
            CommandResult vc = v.Execute("addClip", new JObject { ["media"] = vm, ["startMs"] = 0, ["inMs"] = 0, ["outMs"] = 70000 });
            CommandResult vf = v.Execute("addEffect", new JObject { ["effect"] = "colorkey", ["clip"] = vc.Ok ? vc.CreatedIds[0] : "", ["startMs"] = 0, ["untilEnd"] = true });
            Check("video klibi (70 sn): efekt 70000'de biter", vc.Ok && vf.Ok && G63bEnd(G63bFx(v, vf.CreatedIds[0])) == 70000, G63bErrors(vc) + G63bErrors(vf));
            if (vc.Ok && vf.Ok)
            {
                CommandResult tr = v.Execute("trimClip", new JObject { ["id"] = vc.CreatedIds[0], ["inMs"] = 10000, ["outMs"] = 100000 });
                Check("video kırpma 10000..100000 → efekt 90000'de biter", tr.Ok && G63bEnd(G63bFx(v, vf.CreatedIds[0])) == 90000, G63bErrors(tr) + " " + G63bEnd(G63bFx(v, vf.CreatedIds[0])));
                CommandResult sp = v.Execute("setClip", new JObject { ["id"] = vc.CreatedIds[0], ["speed"] = 2.0 });
                Check("hız 2× → klip 45 sn, efekt 45000'de biter", sp.Ok && G63bEnd(G63bFx(v, vf.CreatedIds[0])) == 45000, G63bErrors(sp) + " " + G63bEnd(G63bFx(v, vf.CreatedIds[0])));
            }

            // ---------------------------------------------------------------- kaydet → yükle
            string json = s.Document.ToJson();
            ProjectLoadResult load = ProjectDocument.Parse(json);
            Check("kaydet → yükle: klip efektinde untilEnd korunur", load.Success && load.Document.FindItem(fx).UntilEnd && G63bEnd(load.Document.FindItem(fx)) == 120000,
                load.Success ? load.Document.FindItem(fx).UntilEnd + " " + G63bEnd(load.Document.FindItem(fx)) : load.Errors[0].ToString());
            Check("aç → kaydet bayt bayt aynı", load.Success && load.Document.ToJson() == json);
            JObject raw = JObject.Parse(json);
            JToken rawClip = raw.SelectTokens("$.tracks[*].items[*]").First(t => (string)t["id"] == clip);
            rawClip["durationMs"] = 30000;
            ProjectLoadResult edited = ProjectDocument.Parse(raw.ToString());
            Check("dosyada klip süresi elle 30000 yapılıp okununca efekt 30000'de biter", edited.Success && G63bEnd(edited.Document.FindItem(fx)) == 30000,
                edited.Success ? G63bEnd(edited.Document.FindItem(fx)).ToString() : edited.Errors[0].ToString());

            // ---------------------------------------------------------------- bölme: iki parçanın efekti de kendi klibine uyar
            EditorSession d = G45Videoless(8000);
            string c1 = G45ImageClip(d, 0, 90000);
            CommandResult df = d.Execute("addEffect", new JObject { ["effect"] = "colorkey", ["clip"] = c1, ["startMs"] = 0, ["untilEnd"] = true });
            CommandResult split = d.Execute("splitAt", new JObject { ["id"] = c1, ["atMs"] = 70000 });
            List<ClipItem> parts = d.Document.Tracks.SelectMany(t => t.Clips).OrderBy(c => c.StartMs).ToList();
            Check("böl 70000: iki klipte de birer efekt", df.Ok && split.Ok && parts.Count == 2 && parts.All(c => c.Effects.Count == 1), G63bErrors(split));
            if (split.Ok && parts.Count == 2)
            {
                Check("sol efekt sol klibin sonunda (70000), sağ efekt sağ klibin sonunda (20000) biter",
                    G63bEnd(parts[0].Effects[0]) == 70000 && G63bEnd(parts[1].Effects[0]) == 20000, G63bEnd(parts[0].Effects[0]) + " / " + G63bEnd(parts[1].Effects[0]));
                string rightId = parts[1].Effects[0].Id;
                d.Execute("trimClip", new JObject { ["id"] = parts[1].Id, ["durationMs"] = 75000 });
                Check("bölmeden sonra sağ klip uzatılınca sağ efekt izler (75000)", G63bFx(d, rightId).UntilEnd && G63bEnd(G63bFx(d, rightId)) == 75000, G63bEnd(G63bFx(d, rightId)).ToString());
                Check("iki parçanın efekti de 'sona kadar' (sol bayrağı da korunur)", d.Document.Tracks.SelectMany(t => t.Clips).All(c => c.Effects.All(e => e.UntilEnd)));
            }

            // kopyalama/yapıştırma yolu (arayüzün gönderdiği argümanlar): untilEnd + zarf (holdMs'siz), varsayılan tutması 60000 olan efektte yükselişle birlikte
            EditorSession k = G45Videoless(8000);
            string kc = G45ImageClip(k, 0, 90000);
            CommandResult paste = k.Execute("addEffect", new JObject { ["effect"] = "colorkey", ["clip"] = kc, ["startMs"] = 0, ["untilEnd"] = true, ["envelope"] = new JObject { ["attackMs"] = 400, ["decayMs"] = 0 } });
            Check("colorkey kopyası (untilEnd + attack 400, holdMs'siz): 60000 sınırına takılmaz, klip sonunda biter",
                paste.Ok && G63bFx(k, paste.CreatedIds[0]).Envelope.AttackMs == 400 && G63bEnd(G63bFx(k, paste.CreatedIds[0])) == 90000, G63bErrors(paste));
            ExpectError(k, "bilerek-boz: eski kopya (holdMs 89600 ile) reddedilir", "addEffect",
                "{\"effect\":\"colorkey\",\"clip\":\"" + kc + "\",\"startMs\":0,\"envelope\":{\"attackMs\":400,\"holdMs\":89600}}", "OUT_OF_RANGE", "60000");

            // ---------------------------------------------------------------- setItem
            EditorSession q = G45Videoless(8000);
            string qc = G45ImageClip(q, 0, 90000);
            CommandResult qf = q.Execute("addEffect", new JObject { ["effect"] = "flash", ["clip"] = qc, ["startMs"] = 0, ["durationMs"] = 1000 });
            string qid = qf.CreatedIds[0];
            CommandResult on = q.Execute("setItem", new JObject { ["id"] = qid, ["untilEnd"] = true });
            Check("setItem untilEnd:true klip efektinde → 90000", on.Ok && G63bEnd(G63bFx(q, qid)) == 90000, G63bErrors(on));
            // denetçi zarfın TAMAMINI yollar (tutma kutusu 60000'e kıstırır): öğe "sona kadar" kalıyorsa holdMs yok sayılır
            JObject full = G63bFx(q, qid).Envelope.ToJson();
            full["attackMs"] = 400;
            full["holdMs"] = 60000;
            _now = _now.AddSeconds(5);
            CommandResult env = q.Execute("setItem", new JObject { ["id"] = qid, ["envelope"] = full });
            Check("untilEnd efektte zarfın tamamı (holdMs 60000 + yükseliş 400 > 60000) gönderilince yükseliş değişir, hata yok, yine 90000'de biter",
                env.Ok && G63bFx(q, qid).Envelope.AttackMs == 400 && G63bEnd(G63bFx(q, qid)) == 90000, G63bErrors(env));
            CommandResult both = q.Execute("setItem", new JObject { ["id"] = qid, ["untilEnd"] = true, ["envelope"] = new JObject { ["holdMs"] = 10 } });
            Check("bilerek-boz: untilEnd + envelope.holdMs birlikte → hata (kural aynen)", !both.Ok && both.Errors[0].Message.Contains("holdMs"), G63bErrors(both));
            ExpectError(q, "bilerek-boz: klip efektinde durationMs + untilEnd birlikte → hata", "addEffect",
                "{\"effect\":\"flash\",\"clip\":\"" + qc + "\",\"startMs\":0,\"durationMs\":900,\"untilEnd\":true}", "INVALID_VALUE", "ya sabit süre");
            _now = _now.AddSeconds(5);
            CommandResult off = q.Execute("setItem", new JObject { ["id"] = qid, ["untilEnd"] = false });
            _now = _now.AddSeconds(5);
            q.Execute("trimClip", new JObject { ["id"] = qc, ["durationMs"] = 100000 });
            Check("bilerek-boz: bayrak kapatılınca klip uzasa da efekt İZLEMEZ (90000'de kalır) → izleme denetimi bunu yakalar",
                off.Ok && !G63bFx(q, qid).UntilEnd && G63bEnd(G63bFx(q, qid)) == 90000 && G63bEnd(G63bFx(q, qid)) != Timeline.ClipLengthMs(G63bOwner(q, qid)), G63bEnd(G63bFx(q, qid)).ToString());

            // ---------------------------------------------------------------- eski davranış
            EditorSession old = G45Videoless(8000);
            string oc = G45ImageClip(old, 0, 4000);
            old.Execute("addEffect", new JObject { ["effect"] = "shake", ["clip"] = oc, ["startMs"] = 500, ["durationMs"] = 1000 });
            string oj = old.Document.ToJson();
            old.Execute("trimClip", new JObject { ["id"] = oc, ["durationMs"] = 6000 });
            Check("untilEnd'siz klip efekti: süre kliple değişmez (toplam 1000), belgede alan yok, aç → kaydet aynı",
                old.Document.Tracks.SelectMany(t => t.Clips).First().Effects[0].Envelope.TotalMs == 1000 && !oj.Contains("untilEnd") && ProjectDocument.Parse(oj).Document.ToJson() == oj);
        }
    }
}
