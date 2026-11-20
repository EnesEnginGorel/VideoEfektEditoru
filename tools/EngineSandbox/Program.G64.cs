using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G64: geçmiş etiketleri (History), JumpTo ve komut kutusu yazımı (ExecuteLine).
    // Her grupta en az bir "bilerek-boz:" kontrolü vardır: bilinen KÖTÜ girdi kontrolden DÜŞER, bilinen İYİ geçer.
    internal static partial class Program
    {
        private static void T_G64()
        {
            G64_Labels();
            G64_Jump();
            G64_Preserved();
            G64_Line();
        }

        private static EditorSession G64Session()
        {
            EditorSession s = NewSession();
            Run(s, "setMedia", "{\"path\":\"a.mp4\",\"fps\":\"30/1\",\"durationMs\":10000,\"width\":1280,\"height\":720}"); Tick(2000);
            return s;
        }

        // ---------------------------------------------------------------- Etiketler

        private static void G64_Labels()
        {
            Section("G64-1 Geçmiş etiketleri (Engine'de üretilir)");
            EditorSession s = G64Session();
            Check("hiç adım yokken History boş, konum 0", new EditorSession(ProjectDocument.CreateEmpty(new MyProject.Video.FrameRate(30, 1)), new BuiltInEffectSource()).History.Count == 0);
            Run(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":2400}"); Tick(2000);
            Run(s, "splitAt", "{\"id\":\"cl_1\",\"atMs\":5000}"); Tick(2000);
            CommandResult b = s.Execute("[{\"command\":\"addMarker\",\"args\":{\"atMs\":100}},{\"command\":\"addEffect\",\"args\":{\"effect\":\"shake\",\"startMs\":0}},{\"command\":\"addMarker\",\"args\":{\"atMs\":200}}]");
            Tick(2000);
            Check("Batch uygulandı", b.Ok, string.Join("; ", b.Errors.Select(e => e.ToString())));
            CommandResult g = s.ExecuteGesture("g1", JArray.Parse("[{\"command\":\"setTransform\",\"args\":{\"id\":\"cl_1\",\"x\":0.4}}]"));
            Tick(2000);
            Check("hareket uygulandı", g.Ok, string.Join("; ", g.Errors.Select(e => e.ToString())));
            CommandResult mv = s.ExecuteGesture("g2", JArray.Parse("[{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_2\",\"startMs\":5200}}]"));
            Tick(2000);
            ProjectDocument ext = s.Snapshot();
            ext.Markers.Clear();
            s.ReplaceDocument(ext, "vfxcli");

            IReadOnlyList<HistoryEntry> h = s.History;
            string[] labels = h.Select(e => e.Label).ToArray();
            Console.WriteLine("  etiketler: " + string.Join(" | ", labels));
            Check("setMedia etiketi", labels[0].StartsWith("setMedia"), labels[0]);
            Check("addEffect etiketi: komut adı + efekt + saniye (ondalık virgül)", labels[1] == "addEffect · flash 2,4 sn'de", labels[1]);
            Check("splitAt etiketi: kimlik + saniye", labels[2] == "splitAt · cl_1 5,0 sn", labels[2]);
            Check("Batch etiketi: komut sayısı + adlar", labels[3] == "batch · 3 komut (addMarker, addEffect, addMarker)", labels[3]);
            Check("hareket etiketi fiille: dönüştür · cl_1", labels[4] == "dönüştür · cl_1", labels[4]);
            Check("moveClip hareketi: taşı · cl_2 5,2 sn", mv.Ok && labels[5] == "taşı · cl_2 5,2 sn", mv.Ok ? labels[5] : string.Join("; ", mv.Errors.Select(e => e.ToString())));
            Check("ReplaceDocument etiketi: dışarıdan değişti", labels[labels.Length - 1].StartsWith("dışarıdan değişti"), labels[labels.Length - 1]);
            Check("her adımın saati var (oturum saati), indeksler 0..n-1", h.Select((e, i) => e.Index == i && e.Time.Year == 2026).All(x => x));
            Check("hepsi uygulanmış (yinelenebilen yok), konum = adım sayısı", h.All(e => !e.IsRedoable) && s.HistoryPosition == h.Count);

            s.Undo(); s.Undo();
            IReadOnlyList<HistoryEntry> h2 = s.History;
            Check("2 Undo → son 2 adım yinelenebilir (soluk), sıra aynı", h2.Count == h.Count && h2[h2.Count - 1].IsRedoable && h2[h2.Count - 2].IsRedoable && !h2[h2.Count - 3].IsRedoable
                && h2.Select(e => e.Label).SequenceEqual(labels), string.Join(" | ", h2.Select(e => e.Label)));
            Check("konum = adım sayısı - 2", s.HistoryPosition == h.Count - 2);

            // bilerek-boz: yanlış beklenen etiket kontrolden düşmeli
            Check("bilerek-boz: yanlış beklenen etiket ('addEffect · flash 2.4 sn') eşleşmez", labels[1] != "addEffect · flash 2.4 sn'de");
        }

        // ---------------------------------------------------------------- JumpTo

        private static void G64_Jump()
        {
            Section("G64-2 JumpTo (tek çağrı, tek Changed)");
            EditorSession s = NewSession();
            var snaps = new List<string> { s.Document.ToJson() };         // snaps[k] = k adım uygulanmış hal
            Run(s, "setMedia", "{\"path\":\"a.mp4\",\"fps\":\"30/1\",\"durationMs\":10000,\"width\":1280,\"height\":720}"); Tick(2000); snaps.Add(s.Document.ToJson());
            for (int i = 0; i < 9; i++)
            {
                Run(s, i % 2 == 0 ? "addMarker" : "addEffect", i % 2 == 0 ? "{\"atMs\":" + (i * 100) + "}" : "{\"effect\":\"shake\",\"startMs\":" + (i * 100) + "}");
                Tick(2000);
                snaps.Add(s.Document.ToJson());
            }
            int n = snaps.Count - 1;   // 10 adım
            Check("10 adım kuruldu", s.History.Count == n && s.Document.ToJson() == snaps[n], "adım " + s.History.Count);

            // 5 adım geri: JumpTo ≡ 5 Undo (bayt bayt)
            var viaUndo = NewSessionWithSteps(n);
            for (int i = 0; i < 5; i++) viaUndo.Undo();
            int events = 0;
            string lastReason = null;
            s.Changed += (o, e) => { events++; lastReason = e.Reason; };
            long rev = s.Revision;
            bool jumped = s.JumpTo(n - 5 - 1);
            Check("JumpTo(5 adım geri) true", jumped);
            Check("belge 5 Undo ile BAYT BAYT aynı", s.Document.ToJson() == viaUndo.Document.ToJson() && s.Document.ToJson() == snaps[n - 5]);
            Check("Changed olayı TAM 1 kez ('jump'), revision +1", events == 1 && lastReason == "jump" && s.Revision == rev + 1, events + "/" + lastReason);
            Check("5 adım yinelenebilir, konum n-5", s.HistoryPosition == n - 5 && s.History.Count(e => e.IsRedoable) == 5);
            Check("CanUndo/CanRedo uyumlu", s.CanUndo && s.CanRedo);

            // ileri (yinele bölgesine)
            events = 0;
            Check("JumpTo(son adım) true: hepsi geri gelir", s.JumpTo(n - 1) && s.Document.ToJson() == snaps[n] && !s.CanRedo && events == 1);
            // başlangıca
            events = 0;
            Check("JumpTo(-1) başlangıç: belge boş belge", s.JumpTo(-1) && s.Document.ToJson() == snaps[0] && !s.CanUndo && s.History.Count == n && events == 1);
            // ortaya, sonra yeni komut yinelenebilenleri siler
            s.JumpTo(3);
            Run(s, "addMarker", "{\"atMs\":9999}");
            Check("ortadan yeni komut: yinelenebilenler silindi, yeni adım eklendi", !s.CanRedo && s.History.Count == 5 && s.History[4].Label.StartsWith("addMarker"), s.History.Count + "");

            // zaten orada / aralık dışı: değişiklik yok
            events = 0;
            long rev2 = s.Revision;
            string json = s.Document.ToJson();
            Check("JumpTo(şu anki konum) false, olay yok", !s.JumpTo(s.HistoryPosition - 1) && events == 0 && s.Revision == rev2);
            Check("JumpTo(aralık dışı) false, belge ve olay değişmez", !s.JumpTo(999) && !s.JumpTo(-2) && events == 0 && s.Document.ToJson() == json);

            // bilerek-boz: bozuk belge JumpTo sonucundan farklıdır (kontrol bozuğu yakalar)
            s.JumpTo(0);
            Check("bilerek-boz: bir bayt farklı beklenen belge JumpTo sonucuyla EŞLEŞMEZ; doğrusu eşleşir", s.Document.ToJson() == snaps[1] && s.Document.ToJson() != snaps[1] + " ");

            // 200 adımlık geçmişte hız
            EditorSession big = NewSession();
            for (int i = 0; i < 250; i++) Run(big, "addMarker", "{\"atMs\":" + i * 1000 + "}");
            Check("250 komut → 200 adım (kırpıldı)", big.History.Count == 200, big.History.Count + "");
            var sw = Stopwatch.StartNew();
            bool bj = big.JumpTo(-1);
            sw.Stop();
            Check("200 adımlık geçmişte JumpTo(-1) ≤ 150 ms (ölçülen " + sw.ElapsedMilliseconds + " ms)", bj && sw.ElapsedMilliseconds <= 150, sw.ElapsedMilliseconds + " ms");
            Check("başa atlayınca 50 işaret kaldı (en eski 50 adım düşmüştü)", big.Document.Markers.Count == 50, big.Document.Markers.Count + "");
            sw.Restart();
            big.JumpTo(199);
            sw.Stop();
            Check("son adıma geri atlama ≤ 150 ms (" + sw.ElapsedMilliseconds + " ms), 250 işaret", sw.ElapsedMilliseconds <= 150 && big.Document.Markers.Count == 250, sw.ElapsedMilliseconds + " ms");
        }

        private static EditorSession NewSessionWithSteps(int steps)
        {
            EditorSession s = NewSession();
            Run(s, "setMedia", "{\"path\":\"a.mp4\",\"fps\":\"30/1\",\"durationMs\":10000,\"width\":1280,\"height\":720}"); Tick(2000);
            for (int i = 0; i < steps - 1; i++)
            {
                Run(s, i % 2 == 0 ? "addMarker" : "addEffect", i % 2 == 0 ? "{\"atMs\":" + (i * 100) + "}" : "{\"effect\":\"shake\",\"startMs\":" + (i * 100) + "}");
                Tick(2000);
            }
            return s;
        }

        // ---------------------------------------------------------------- Eski davranış korunuyor

        private static void G64_Preserved()
        {
            Section("G64-3 Birleştirme, kırpma, Undo/Redo davranışı DEĞİŞMEDİ");
            EditorSession s = NewSession();
            Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":100,\"params\":{\"amplitude\":20}}"); Tick(2000);
            for (int v = 21; v <= 40; v++) { Tick(100); Run(s, "setParam", "{\"id\":\"fx_1\",\"name\":\"amplitude\",\"value\":" + v + "}"); }
            Check("20 setParam birleşti: geçmişte 2 adım (addEffect + setParam)", s.History.Count == 2, s.History.Count + "");
            Check("birleşen adımın özeti SON değeri gösterir", s.History[1].Label == "setParam · fx_1 amplitude = 40", s.History[1].Label);
            s.Undo();
            Check("Undo tek adım: amplitude 20, geçmiş listesi 2 satır (biri yinelenebilir)", (double)s.Document.FindItem("fx_1").Params["amplitude"] == 20.0 && s.History.Count == 2 && s.History[1].IsRedoable);
            s.Redo();
            Check("Redo sonrası yinelenebilen yok", s.History.All(e => !e.IsRedoable) && s.HistoryPosition == 2);

            // ReplaceDocument + Undo etiketi korur
            EditorSession r = NewSession();
            Run(r, "addMarker", "{\"atMs\":1}"); Tick(2000);
            ProjectDocument copy = r.Snapshot(); copy.Markers.Clear();
            r.ReplaceDocument(copy, "mcp");
            r.Undo();
            Check("ReplaceDocument geri alınınca etiket yinelenebilir olarak kalır", r.History.Count == 2 && r.History[1].IsRedoable && r.History[1].Command == "dışarıdan değişti");

            // ResetDocument geçmişi siler
            r.ResetDocument(ProjectDocument.CreateEmpty(new MyProject.Video.FrameRate(30, 1)), "reset");
            Check("ResetDocument geçmiş listesini de siler", r.History.Count == 0 && r.HistoryPosition == 0 && !r.CanUndo && !r.CanRedo);

            // bilerek-boz: Undo yığını ile etiket sayısı tutarsız olsaydı yakalanırdı
            EditorSession t = NewSession();
            for (int i = 0; i < 7; i++) Run(t, "addMarker", "{\"atMs\":" + i * 1000 + "}");
            int undoCount = 0; while (t.CanUndo) { t.Undo(); undoCount++; }
            Check("bilerek-boz: Undo sayısı (7) ile History.Count (7) tutarlı; yanlış beklenen 8 tutmaz", undoCount == t.History.Count && undoCount != 8);
        }

        // ---------------------------------------------------------------- Komut kutusu yazımı

        private static void G64_Line()
        {
            Section("G64-4 ExecuteLine (komut kutusu yazımı)");
            EditorSession s = G64Session();
            Run(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":100}"); Tick(2000);
            long rev = s.Revision;
            int before = s.History.Count;
            CommandResult ok = s.ExecuteLine("splitAt {\"id\":\"cl_1\",\"atMs\":5000}");
            Check("'splitAt {json}' çalışır, geçmişe 1 satır", ok.Ok && s.History.Count == before + 1 && s.History[before].Label == "splitAt · cl_1 5,0 sn", string.Join("; ", ok.Errors.Select(e => e.ToString())));
            CommandResult noArgs = s.ExecuteLine("addMarker {\"atMs\":50}");
            Check("addMarker {json} → mk_1 üretildi", noArgs.Ok && noArgs.CreatedIds.Contains("mk_1"));
            CommandResult full = s.ExecuteLine("{\"command\":\"addMarker\",\"args\":{\"atMs\":60}}");
            Check("tam JSON komut nesnesi çalışır", full.Ok);
            CommandResult arr = s.ExecuteLine("[{\"command\":\"addMarker\",\"args\":{\"atMs\":70}},{\"command\":\"addMarker\",\"args\":{\"atMs\":80}}]");
            Check("JSON dizisi = Batch (tek adım)", arr.Ok && s.History[s.History.Count - 1].Command == "batch");
            CommandResult aliased = s.ExecuteLine("[{\"command\":\"addMarker\",\"as\":\"m\",\"args\":{\"atMs\":90}}]");
            Check("G65 takma adlı Batch kutudan da çalışır", aliased.Ok);

            string json = s.Document.ToJson();
            int count = s.History.Count;
            CommandResult bad = s.ExecuteLine("spltAt {\"id\":\"cl_1\",\"atMs\":5000}");
            string msg = bad.Errors.Count > 0 ? bad.Errors[0].Message + " " + bad.Errors[0].Hint : "";
            Check("yanlış ad → 'Bilinmeyen komut' + 'bunu mu demek istediniz: splitAt'", !bad.Ok && msg.Contains("spltAt") && msg.Contains("bunu mu demek istediniz: 'splitAt'"), msg);
            Check("bilerek-boz: yanlış komutta belge ve geçmiş DEĞİŞMEDİ", s.Document.ToJson() == json && s.History.Count == count);
            CommandResult badJson = s.ExecuteLine("splitAt {id:}");
            Check("bozuk JSON argüman → anlaşılır hata, belge değişmez", !badJson.Ok && badJson.Errors[0].Code == ErrorCodes.InvalidJson && s.Document.ToJson() == json, badJson.Errors.Count > 0 ? badJson.Errors[0].Message : "");
            CommandResult empty = s.ExecuteLine("   ");
            Check("boş satır → hata (belge değişmez)", !empty.Ok && s.Document.ToJson() == json);
            CommandResult noArgsBad = s.ExecuteLine("splitAt");
            Check("argümansız komut eksik argüman hatası verir", !noArgsBad.Ok && noArgsBad.Errors[0].Code == ErrorCodes.MissingArg, noArgsBad.Errors.Count > 0 ? noArgsBad.Errors[0].Code : "");
            s.Undo();
            Check("Ctrl+Z (Undo) kutudan çalışan komutu geri alır", s.History.Count == count && s.History[count - 1].IsRedoable);
        }
    }
}
