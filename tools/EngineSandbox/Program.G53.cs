using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Audio;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G53: klip arası geçişler (model + komutlar). JSON gidiş-dönüş, komutlar ve hata mesajları, komşuluk (taşı/kırp/sil → kaldır + uyarı, geri al geri getirir),
    // hizalama pencereleri ve süre kısaltma, ses çapraz sönümü (eşit güç −3 dB), katalog. Her grupta en az bir "bilerek-boz:" kontrolü vardır.
    internal static partial class Program
    {
        /// <summary>Video izinde iki bitişik klip: A = md_1 [0,3000) hızla 1, B = md_2 [2000,5000) kaynaktan, zaman çizgisinde 3000'den.</summary>
        private static EditorSession G53Session(out string clipA, out string clipB, out string track, long durA = 6000, long durB = 6000, long inB = 2000, long lenB = 3000)
        {
            EditorSession s = NewSession();
            string m1 = Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\a.mp4\",\"durationMs\":" + durA + ",\"width\":640,\"height\":360,\"hasAudio\":true}").CreatedIds[0];
            string m2 = Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\b.mp4\",\"durationMs\":" + durB + ",\"width\":640,\"height\":360,\"hasAudio\":true}").CreatedIds[0];
            clipA = Run(s, "addClip", "{\"media\":\"" + m1 + "\",\"startMs\":0,\"inMs\":0,\"outMs\":3000}").CreatedIds[0];
            clipB = Run(s, "addClip", "{\"media\":\"" + m2 + "\",\"startMs\":3000,\"inMs\":" + inB + ",\"outMs\":" + (inB + lenB) + "}").CreatedIds[0];
            string firstClip = clipA;
            track = s.Document.Tracks.First(t => t.Clips.Any(c => c.Id == firstClip)).Id;
            return s;
        }

        private static void T_G53()
        {
            Section("G53) Geçişler: model/JSON, komutlar, komşuluk, hizalama, ses çapraz sönümü, katalog");
            string a, b, trk;
            EditorSession s = G53Session(out a, out b, out trk);
            string noTrJson = s.Document.ToJson();
            Check("g53: geçişsiz belgede JSON'da 'transitions' alanı ve 'tr' sayacı YOK (eski biçim bayt bayt aynı)", !noTrJson.Contains("transitions") && !noTrJson.Contains("\"tr\""));

            // ---- addTransition + JSON
            CommandResult r = Run(s, "addTransition", "{\"fromClip\":\"" + a + "\",\"toClip\":\"" + b + "\",\"transition\":\"push\",\"durationMs\":500,\"params\":{\"dir\":\"Sola\"}}");
            Check("g53 addTransition ok, kimlik tr_1", r.Ok && r.CreatedIds.SequenceEqual(new[] { "tr_1" }), r.ToJson());
            TransitionItem tr = s.Document.Tracks.SelectMany(t => t.Transitions).FirstOrDefault();
            Check("g53 model: push, 500 ms, center, dir=1 (Sola), eksiksiz parametre", tr != null && tr.Transition == "push" && tr.DurationMs == 500 && tr.Align == "center" && (double)tr.Params["dir"] == 1, tr == null ? "yok" : tr.Params.ToString());
            string json = s.Document.ToJson();
            JObject root = JObject.Parse(json);
            JObject tj = (JObject)root["tracks"].First(t => (string)t["kind"] == "video")["transitions"][0];
            Check("g53 JSON: id/transition/fromClip/toClip/durationMs/params/align alanları sırayla",
                string.Join(",", tj.Properties().Select(p => p.Name)) == "id,transition,fromClip,toClip,durationMs,params,align" && (string)tj["fromClip"] == a && (int)tj["durationMs"] == 500);
            Check("g53 JSON: idCounters'ta tr = 1", (int)root["idCounters"]["tr"] == 1);
            ProjectLoadResult back = ProjectDocument.Parse(json);
            Check("g53 JSON gidiş-dönüş: Parse başarılı ve ToJson bayt bayt aynı", back.Success && back.Document.ToJson() == json, string.Join("; ", back.Errors.Select(e => e.ToString())));
            Check("g53 Clone geçişi korur", s.Document.Clone().ToJson() == json);
            {
                // bilerek-boz: geçiş alanı bozulursa proje açılmaz (kötü girdi düşmeli), iyisi açılır
                JObject bad = JObject.Parse(json);
                ((JObject)bad["tracks"].First(t => (string)t["kind"] == "video")["transitions"][0])["durationMs"] = 5;
                ProjectLoadResult lr = ProjectDocument.Parse(bad.ToString());
                Check("bilerek-boz: durationMs = 5 (50..10000 dışı) olan belge AÇILMAZ, hata 'durationMs' der", !lr.Success && lr.Errors.Any(e => e.Message.Contains("durationMs")), string.Join("; ", lr.Errors.Select(e => e.ToString())));
                JObject bad2 = JObject.Parse(json);
                ((JObject)bad2["tracks"].First(t => (string)t["kind"] == "video")["transitions"][0])["align"] = "ortada";
                ProjectLoadResult lr2 = ProjectDocument.Parse(bad2.ToString());
                Check("bilerek-boz: align = 'ortada' olan belge AÇILMAZ, ipucu geçerli hizalamaları söyler", !lr2.Success && lr2.Errors.Any(e => e.Hint != null && e.Hint.Contains("center")));
                // komşuluğu bozulmuş elle yazılmış dosya açılır ama geçiş UYARIYLA atlanır
                JObject nb = JObject.Parse(json);
                foreach (JToken t in nb["tracks"].First(t => (string)t["kind"] == "video")["items"]) if ((string)t["id"] == b) t["startMs"] = 3500;
                ProjectLoadResult lr3 = ProjectDocument.Parse(nb.ToString());
                Check("g53 komşuluğu bozuk dosya: proje AÇILIR, geçiş atlanır, uyarı verilir", lr3.Success && lr3.Warnings.Any(w => w.Contains("bitişik değil")) && !lr3.Document.Tracks.Any(t => t.Transitions.Count > 0), string.Join("; ", lr3.Warnings));
            }

            // ---- Hata mesajları
            ExpectError(s, "g53 addTransition: aynı çifte ikinci geçiş reddedilir, ipucu setTransition der", "addTransition", "{\"fromClip\":\"" + a + "\",\"toClip\":\"" + b + "\",\"transition\":\"fade\"}", ErrorCodes.InvalidValue, "setTransition");
            string s2a, s2b, s2t;
            EditorSession s2 = G53Session(out s2a, out s2b, out s2t);
            ExpectError(s2, "g53 addTransition: bilinmeyen geçiş → 'bunu mu demek istediniz' (fadee → fade)", "addTransition", "{\"fromClip\":\"" + s2a + "\",\"toClip\":\"" + s2b + "\",\"transition\":\"fadee\"}", ErrorCodes.UnknownEffect, "fade");
            ExpectError(s2, "g53 addTransition: parametre aralığı dışı → hata geçerli aralığı söyler", "addTransition", "{\"fromClip\":\"" + s2a + "\",\"toClip\":\"" + s2b + "\",\"transition\":\"wipe\",\"params\":{\"soft\":5}}", ErrorCodes.OutOfRange, "0");
            ExpectError(s2, "g53 addTransition: bilinmeyen parametre → öneri", "addTransition", "{\"fromClip\":\"" + s2a + "\",\"toClip\":\"" + s2b + "\",\"transition\":\"wipe\",\"params\":{\"sof\":0.1}}", ErrorCodes.UnknownParam, "soft");
            ExpectError(s2, "g53 addTransition: seçenek adı yanlış → seçenekler listelenir", "addTransition", "{\"fromClip\":\"" + s2a + "\",\"toClip\":\"" + s2b + "\",\"transition\":\"push\",\"params\":{\"dir\":\"Yanlış\"}}", ErrorCodes.InvalidValue, "Sağa");
            ExpectError(s2, "g53 addTransition: süre 20 ms (< 50) şema hatası", "addTransition", "{\"fromClip\":\"" + s2a + "\",\"toClip\":\"" + s2b + "\",\"transition\":\"fade\",\"durationMs\":20}", ErrorCodes.OutOfRange, "50");
            ExpectError(s2, "g53 addTransition: yer verilmedi → hata örnek gösterir", "addTransition", "{\"transition\":\"fade\"}", ErrorCodes.MissingArg, "fromClip");
            ExpectError(s2, "g53 addTransition: bilinmeyen klip kimliği → öneri", "addTransition", "{\"fromClip\":\"cl_9\",\"toClip\":\"" + s2b + "\",\"transition\":\"fade\"}", ErrorCodes.NotFound, "cl_");
            ExpectError(s2, "g53 addTransition: 3000 ms'ye yakın olmayan kesme → hata kesmeleri sayar", "addTransition", "{\"track\":\"" + s2t + "\",\"atMs\":1000,\"transition\":\"fade\"}", ErrorCodes.NotFound, "kesmeler");
            {
                // bilerek-boz: aralarında boşluk olan klipler (komşu değil) reddedilmeli; bitişik olanlar kabul
                string x, y, t;
                EditorSession s3 = G53Session(out x, out y, out t);
                Run(s3, "moveClip", "{\"id\":\"" + y + "\",\"startMs\":3500}");
                ExpectError(s3, "bilerek-boz: g53 aralarında boşluk olan klipler arasına geçiş REDDEDİLİR (bitişik değil)", "addTransition", "{\"fromClip\":\"" + x + "\",\"toClip\":\"" + y + "\",\"transition\":\"fade\"}", ErrorCodes.InvalidValue, "bitişik");
                Run(s3, "moveClip", "{\"id\":\"" + y + "\",\"startMs\":3000}");
                Check("g53 klipler yeniden bitişik olunca aynı komut KABUL edilir", Run(s3, "addTransition", "{\"fromClip\":\"" + x + "\",\"toClip\":\"" + y + "\",\"transition\":\"fade\"}").Ok);
            }
            r = Run(s2, "addTransition", "{\"track\":\"" + s2t + "\",\"atMs\":3040,\"transition\":\"fade\"}");
            Check("g53 addTransition track+atMs: 40 ms kayıkla en yakın kesmeyi bulur", r.Ok && s2.Document.Tracks.SelectMany(t => t.Transitions).Count() == 1 && s2.Document.Tracks.SelectMany(t => t.Transitions).First().FromClip == s2a, r.ToJson());
            r = Run(s2, "addTransition", "{\"fromClip\":\"" + s2a + "\",\"transition\":\"fade\"}");
            Check("g53 aynı çiftte 'yalnız fromClip' verilince de aynı kural (zaten var → hata)", !r.Ok);

            // ---- setTransition / removeTransition / removeItem
            r = Run(s, "setTransition", "{\"id\":\"tr_1\",\"durationMs\":800,\"align\":\"end\",\"params\":{\"dir\":\"Yukarı\"}}");
            tr = s.Document.Tracks.SelectMany(t => t.Transitions).First();
            Check("g53 setTransition: süre 800, hizalama end, dir = 3 (Yukarı)", r.Ok && tr.DurationMs == 800 && tr.Align == "end" && (double)tr.Params["dir"] == 3, r.ToJson());
            r = Run(s, "setTransition", "{\"id\":\"tr_1\",\"transition\":\"wipe\"}");
            tr = s.Document.Tracks.SelectMany(t => t.Transitions).First();
            Check("g53 setTransition: başka geçişe geçince parametreler o geçişin varsayılanı, süre varsayılanı (wipe 600)", r.Ok && tr.Transition == "wipe" && tr.Params["soft"] != null && tr.Params["dir"] == null && tr.DurationMs == 600, tr.Params.ToString());
            ExpectError(s, "g53 setTransition: hiç alan verilmedi → hata", "setTransition", "{\"id\":\"tr_1\"}", ErrorCodes.MissingArg, "durationMs");
            ExpectError(s, "g53 setTransition: bilinmeyen kimlik → mevcut geçişler önerilir", "setTransition", "{\"id\":\"tr_9\",\"durationMs\":300}", ErrorCodes.NotFound, "tr_1");
            Tick(5000);   // önceki setTransition ile birleşmesin
            Run(s, "setTransition", "{\"id\":\"tr_1\",\"durationMs\":700}");
            Run(s, "setTransition", "{\"id\":\"tr_1\",\"durationMs\":720}");
            Run(s, "setTransition", "{\"id\":\"tr_1\",\"durationMs\":740}");
            Check("g53 setTransition: art arda sürükleme tek geri al adımında birleşir (3 komut → 1 Undo)", s.Undo() && s.Document.Tracks.SelectMany(t => t.Transitions).First().DurationMs == 600);
            Check("g53 removeTransition: geçiş kalkar, kimlik bir daha verilmez (sayaç 1)", Run(s, "removeTransition", "{\"id\":\"tr_1\"}").Ok && !s.Document.Tracks.Any(t => t.Transitions.Count > 0) && s.Document.IdCounters["tr"] == 1);
            r = Run(s, "addTransition", "{\"fromClip\":\"" + a + "\",\"toClip\":\"" + b + "\",\"transition\":\"fade\"}");
            Check("g53 yeni geçiş tr_2 alır (tr_1 yeniden kullanılmaz)", r.Ok && r.CreatedIds[0] == "tr_2");
            Check("g53 removeItem 'tr_2' geçişi siler (zaman çizgisinde Delete tuşu)", Run(s, "removeItem", "{\"id\":\"tr_2\"}").Ok && !s.Document.Tracks.Any(t => t.Transitions.Count > 0));
            Check("bilerek-boz: g53 removeItem bilinmeyen 'tr_7' hata verir", !Run(s, "removeItem", "{\"id\":\"tr_7\"}").Ok);

            // ---- Komşuluk: taşı / kırp / sil → geçiş kalkar + uyarı; geri al getirir
            Run(s, "addTransition", "{\"fromClip\":\"" + a + "\",\"toClip\":\"" + b + "\",\"transition\":\"fade\",\"durationMs\":600}");
            string before = s.Document.ToJson();
            r = Run(s, "moveClip", "{\"id\":\"" + b + "\",\"startMs\":4000}");
            Check("g53 klip taşınınca komşuluk bozulur: geçiş kaldırılır ve UYARI döner", r.Ok && !s.Document.Tracks.Any(t => t.Transitions.Count > 0) && r.Warnings.Any(w => w.Contains("tr_3") && w.Contains("bitişik değil")), r.ToJson());
            Check("g53 geri al: geçiş de geri gelir (belge bayt bayt eskisi)", s.Undo() && s.Document.ToJson() == before);
            r = Run(s, "trimClip", "{\"id\":\"" + a + "\",\"outMs\":2500}");
            Check("g53 çıkan klip kırpılınca (bitişi 2500) geçiş kaldırılır + uyarı", r.Ok && !s.Document.Tracks.Any(t => t.Transitions.Count > 0) && r.Warnings.Count == 1);
            s.Undo();
            r = Run(s, "setClip", "{\"id\":\"" + a + "\",\"speed\":2}");
            Check("g53 klip hızı değişince süresi değişir → komşuluk bozulur, geçiş kaldırılır", r.Ok && !s.Document.Tracks.Any(t => t.Transitions.Count > 0));
            s.Undo();
            r = Run(s, "removeItem", "{\"id\":\"" + b + "\"}");
            Check("g53 giren klip silinince geçiş de kalkar (uyarı: klip artık yok)", r.Ok && !s.Document.Tracks.Any(t => t.Transitions.Count > 0) && r.Warnings.Any(w => w.Contains("yok")));
            s.Undo();
            r = Run(s, "splitAt", "{\"id\":\"" + b + "\",\"atMs\":4000}");
            Check("g53 giren klip bölününce geçiş sol parçada KALIR (sol parça eski kimlik, başlangıç aynı)", r.Ok && s.Document.Tracks.SelectMany(t => t.Transitions).Count() == 1);
            s.Undo();
            r = Run(s, "splitAt", "{\"id\":\"" + a + "\",\"atMs\":1500}");
            Check("g53 çıkan klip bölününce sağ parça yeni kimlik alır → geçiş kalkar (eski kimlik artık kesmede değil) + uyarı", r.Ok && !s.Document.Tracks.Any(t => t.Transitions.Count > 0) && r.Warnings.Count == 1);
            s.Undo();
            {
                // bilerek-boz: komşuluk bozmayan bir komut (başka bir ize efekt) geçişe DOKUNMAMALI
                r = Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":500}");
                Check("bilerek-boz: g53 komşuluğu bozmayan komut (addEffect) geçişi kaldırmaz, uyarı yok", r.Ok && s.Document.Tracks.SelectMany(t => t.Transitions).Count() == 1 && r.Warnings.Count == 0);
                s.Undo();
            }

            // ---- setTransitionAll
            {
                EditorSession s4 = NewSession();
                string md = Run(s4, "addMedia", "{\"path\":\"C:\\\\v\\\\a.png\",\"kind\":\"image\",\"width\":640,\"height\":360}").CreatedIds[0];
                var ids = new List<string>();
                for (int i = 0; i < 4; i++) ids.Add(Run(s4, "addClip", "{\"media\":\"" + md + "\",\"startMs\":" + (i * 1000) + ",\"durationMs\":1000}").CreatedIds[0]);
                string t4 = s4.Document.Tracks.First(t => t.Clips.Count > 0).Id;
                r = Run(s4, "setTransitionAll", "{\"track\":\"" + t4 + "\",\"transition\":\"whip\",\"durationMs\":300}");
                Check("g53 setTransitionAll: 4 klip → 3 kesme → 3 geçiş (tr_1..tr_3)", r.Ok && r.CreatedIds.SequenceEqual(new[] { "tr_1", "tr_2", "tr_3" }), r.ToJson());
                r = Run(s4, "setTransitionAll", "{\"track\":\"" + t4 + "\",\"transition\":\"glitch\"}");
                Track tt = s4.Document.FindTrack(t4);
                Check("g53 setTransitionAll ikinci kez: olanların ÜZERİNE yazar (yeni kimlik yok), süre glitch varsayılanı", r.Ok && r.CreatedIds.Count == 0 && tt.Transitions.Count == 3 && tt.Transitions.All(x => x.Transition == "glitch" && x.DurationMs == 500));
                Check("g53 setTransitionAll tek geri al adımı", s4.Undo() && s4.Document.FindTrack(t4).Transitions.All(x => x.Transition == "whip"));
                ExpectError(s4, "g53 setTransitionAll: ses izi reddedilir", "setTransitionAll", "{\"track\":\"" + s4.Document.Tracks.First(x => x.Kind == "effects").Id + "\",\"transition\":\"fade\"}", ErrorCodes.InvalidValue, "video");
                // bilerek-boz: kesmesiz (tek klipli) iz → hata (uygulanacak yer yok)
                EditorSession s5 = NewSession();
                string m5 = Run(s5, "addMedia", "{\"path\":\"C:\\\\v\\\\a.png\",\"kind\":\"image\",\"width\":640,\"height\":360}").CreatedIds[0];
                Run(s5, "addClip", "{\"media\":\"" + m5 + "\",\"startMs\":0,\"durationMs\":1000}");
                ExpectError(s5, "bilerek-boz: g53 tek klipli izde setTransitionAll REDDEDİLİR (kesme yok)", "setTransitionAll", "{\"track\":\"" + s5.Document.Tracks.First(x => x.Clips.Count > 0).Id + "\",\"transition\":\"fade\"}", ErrorCodes.NotFound, "kesme");
            }

            // ---- Hizalama pencereleri ve süre kısaltma
            {
                string x, y, t;
                EditorSession s6 = G53Session(out x, out y, out t);
                Run(s6, "addTransition", "{\"fromClip\":\"" + x + "\",\"toClip\":\"" + y + "\",\"transition\":\"fade\",\"durationMs\":1000}");
                Func<Track> tk = () => s6.Document.FindTrack(t);   // belge her komutta değişir: önbelleğe alma
                TransitionWindow w = TransitionRules.Windows(tk()).First();
                Check("g53 center: 1000 ms → [2500, 3500], kesme 3000", w.StartMs == 2500 && w.EndMs == 3500 && w.CutMs == 3000 && !w.Shortened);
                Run(s6, "setTransition", "{\"id\":\"tr_1\",\"align\":\"start\"}");
                w = TransitionRules.Windows(tk()).First();
                Check("g53 start: 1000 ms → [3000, 4000]", w.StartMs == 3000 && w.EndMs == 4000);
                Run(s6, "setTransition", "{\"id\":\"tr_1\",\"align\":\"end\"}");
                w = TransitionRules.Windows(tk()).First();
                Check("g53 end: 1000 ms → [2000, 3000] (çıkan klibin sonunda biter)", w.StartMs == 2000 && w.EndMs == 3000);
                // süre kısaltma: giren klip 200 ms, center 1000 → iki yan 200'e kısalır
                string p, q, u;
                EditorSession s7 = G53Session(out p, out q, out u, lenB: 200);
                CommandResult rr = Run(s7, "addTransition", "{\"fromClip\":\"" + p + "\",\"toClip\":\"" + q + "\",\"transition\":\"fade\",\"durationMs\":1000}");
                TransitionWindow w2 = TransitionRules.Windows(s7.Document.FindTrack(u)).First();
                Check("g53 kısa giren klip (200 ms): center 1000 ms pencere [2800, 3200]'e KISALIR, uyarı döner", w2.StartMs == 2800 && w2.EndMs == 3200 && w2.Shortened && rr.Warnings.Any(x2 => x2.Contains("400 ms")), rr.ToJson());
                Check("bilerek-boz: g53 uzun klipli karşılığında pencere kısalmaz", !TransitionRules.Windows(tk()).First().Shortened);
            }

            // ---- Ses çapraz sönümü
            T_G53_Audio();

            // ---- Katalog
            JArray cat = JArray.Parse(TransitionLibrary.ToJson());
            Check("g53 katalog: eski 14 geçiş eski sırasıyla başta, toplam ≥ 14; her birinde code/name/kind/durationMs/curve/params", cat.Count >= 14 && cat.Take(14).Select(c => (string)c["code"]).SequenceEqual(new[] { "fade", "dipblack", "dipwhite", "push", "slide", "wipe", "circle", "zoomin", "zoomout", "spin", "whip", "glitch", "paint", "shatter" }) && cat.All(c => (string)c["kind"] == "transition" && c["durationMs"] != null && c["curve"] != null && c["params"] != null));
            Check("g53 efekt kataloğu (EffectCatalog) geçişleri İÇERMEZ", !EffectCatalog.ToJson(new BuiltInEffectSource()).Contains("transition") || !EffectCatalog.ToJson(new BuiltInEffectSource()).Contains("\"code\": \"whip\""));
            Check("bilerek-boz: g53 katalogda olmayan geçiş kodu Resolve → null", TransitionLibrary.Resolve("shake") == null && TransitionLibrary.Resolve("push") != null);
            Check("g53 komut listesinde 4 yeni komut var", new[] { "addTransition", "setTransition", "removeTransition", "setTransitionAll" }.All(n => CommandRegistry.All.Any(c => c.Name == n)));
        }

        private static double G53Rms(float[] pcm, int fromFrame, int count)
        {
            double sum = 0;
            for (int i = 0; i < count; i++) { double v = pcm[(fromFrame + i) * 2]; sum += v * v; }
            return Math.Sqrt(sum / count);
        }

        private static void T_G53_Audio()
        {
            // A: md_1 sabit 0,4 (DC); B: md_2 sabit 0,4 (DC). Her seferinde yalnız birinin sesi açık: o klibin kazancı doğrudan ölçülür.
            Func<bool, bool, bool, float[]> mix = (withTransition, aOn, bOn) =>
            {
                string a, b, t;
                EditorSession s = G53Session(out a, out b, out t);
                if (withTransition) Run(s, "addTransition", "{\"fromClip\":\"" + a + "\",\"toClip\":\"" + b + "\",\"transition\":\"fade\",\"durationMs\":1000}");
                var src = new SynthSource();
                foreach (MediaRef m in s.Document.MediaPool)
                    src.Voices[m.Id] = new Voice { Dc = true, Amp = ((m.Id == "md_1" && aOn) || (m.Id == "md_2" && bOn)) ? 0.4 : 0.0 };
                return G42Render(s.Document, src, 2400, 48000 * 1300 / 1000);   // 2400..3700 ms
            };
            float[] aOnly = mix(true, true, false), bOnly = mix(false, false, true), bOnlyT = mix(true, false, true), aNo = mix(false, true, false);
            Func<float[], long, double> at = (pcm, ms) => pcm[(int)((ms - 2400) * 48) * 2];   // ms anındaki örnek (L)
            double aMid = at(aOnly, 3000), bMid = at(bOnlyT, 3000);
            double aDb = 20 * Math.Log10(aMid / 0.4), bDb = 20 * Math.Log10(bMid / 0.4);
            Check("g53 ses: çıkan klip kesme anında (pencere ortası) " + aDb.ToString("0.00", CultureInfo.InvariantCulture) + " dB (−3,01 ± 0,5)", Math.Abs(aDb + 3.01) <= 0.5);
            Check("g53 ses: giren klip kesme anında " + bDb.ToString("0.00", CultureInfo.InvariantCulture) + " dB (−3,01 ± 0,5)", Math.Abs(bDb + 3.01) <= 0.5);
            bool equalPower = true;
            foreach (long ms in new long[] { 2600, 2750, 2900, 3000, 3100, 3300, 3450 })
            {
                double ga = at(aOnly, ms) / 0.4, gb = at(bOnlyT, ms) / 0.4;
                if (Math.Abs(ga * ga + gb * gb - 1.0) > 0.01) equalPower = false;
            }
            Check("g53 ses: eşit güç — her anda çıkan² + giren² = 1 (±0,01)", equalPower);
            Check("g53 ses: pencere başında (2500 ms) çıkan klip tam, giren sessiz; pencere sonunda (3500) tersi", at(aOnly, 2500) > 0.399 && at(bOnlyT, 2500) < 0.001 && at(bOnlyT, 3499) > 0.39 && at(aOnly, 3499) < 0.01,
                at(aOnly, 2500) + " / " + at(bOnlyT, 2500) + " / " + at(bOnlyT, 3499) + " / " + at(aOnly, 3499));
            Check("g53 ses: çıkan klip KESMEDEN SONRA da çalar (kaynakta payı var: 3200 ms'de ses var)", at(aOnly, 3200) > 0.05);
            Check("g53 ses: giren klip KESMEDEN ÖNCE de çalar (kaynakta 2000 ms payı var: 2800 ms'de ses var)", at(bOnlyT, 2800) > 0.05);
            Check("bilerek-boz: g53 geçişsiz projede giren klip 2800 ms'de SUSAR (kesmeden önce çalmaz)", Math.Abs(at(bOnly, 2800)) < 1e-6);
            Check("bilerek-boz: g53 geçişsiz projede çıkan klip 3200 ms'de SUSAR", Math.Abs(at(aNo, 3200)) < 1e-6);
            Check("g53 ses: pencerenin dışında (2400 ms ve 3700 ms) geçişsizle bayt bayt aynı",
                at(aOnly, 2400) == at(aNo, 2400) && at(bOnlyT, 3600) == (double)mix(false, false, true)[(int)((3600 - 2400) * 48) * 2]);
            {
                // kaynakta payı OLMAYAN klip: giren klip kaynağın başından başlar (inMs = 0) → kesmeden önce çalacak pay yok, susar ama çökmez
                string a, b, t;
                EditorSession s = G53Session(out a, out b, out t, inB: 0);
                Run(s, "addTransition", "{\"fromClip\":\"" + a + "\",\"toClip\":\"" + b + "\",\"transition\":\"fade\",\"durationMs\":1000}");
                var src = new SynthSource();
                foreach (MediaRef m in s.Document.MediaPool) src.Voices[m.Id] = new Voice { Dc = true, Amp = m.Id == "md_2" ? 0.4 : 0.0 };
                float[] pcm = G42Render(s.Document, src, 2400, 48 * 1300);
                Check("g53 ses: kaynakta payı olmayan giren klip kesmeden önce susar (2800 ms), kesmeden sonra sin eğrisiyle yükselir", Math.Abs(at(pcm, 2800)) < 1e-6 && at(pcm, 3000) > 0.27 && at(pcm, 3000) < 0.30);
            }
        }
    }
}
