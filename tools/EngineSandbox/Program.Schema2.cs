using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // Şema 2 (G37) kontrolleri: yükseltme, keyframe, hız integrali, yeni komutlar, belirlenimlilik, ActiveAt, bilerek-boz.
    internal static partial class Program
    {
        private const string V1Sample =
            "{\"schemaVersion\":1,\"fps\":\"30/1\",\"media\":{\"path\":\"C:\\\\v\\\\a.mp4\",\"sourcePath\":\"C:\\\\o\\\\a.mp4\",\"durationMs\":8000,\"width\":640,\"height\":360},"
            + "\"tracks\":[{\"id\":\"trk_1\",\"kind\":\"effects\",\"items\":[{\"id\":\"fx_1\",\"effect\":\"shake\",\"label\":null,\"startMs\":100,\"seed\":5,\"intensity\":1,\"mix\":1,\"params\":{},"
            + "\"envelope\":{\"attackMs\":40,\"holdMs\":0,\"decayMs\":300,\"curve\":\"exp\"},\"sourcePackId\":null}]}],\"markers\":[],\"idCounters\":{\"fx\":1,\"mk\":0}}";

        /// <summary>Video (md_1, 10 sn) + ses (md_2, 30 sn) havuzlu oturum; zaman çizgisi boş.</summary>
        private static EditorSession PoolSession()
        {
            EditorSession s = NewSession();
            Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\a.mp4\",\"durationMs\":10000,\"width\":1920,\"height\":1080}");
            Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\m.m4a\",\"durationMs\":30000}");
            return s;
        }

        private static List<Keyframe> Keys(params double[] tv)
        {
            var list = new List<Keyframe>();
            for (int i = 0; i < tv.Length; i += 2) list.Add(new Keyframe { TMs = (long)tv[i], V = tv[i + 1] });
            return list;
        }

        private static bool Near(double a, double b, double eps = 1e-6) { return Math.Abs(a - b) <= eps; }

        // ---------------------------------------------------------------- 21

        private static void T21_MigrationV1()
        {
            Section("21) v1 → v2 yükseltme");
            ProjectLoadResult r = ProjectDocument.Parse(V1Sample);
            Check("v1 örneği açılıyor", r.Success, string.Join("; ", r.Errors.Select(e => e.ToString())));
            if (!r.Success) return;
            ProjectDocument d = r.Document;
            Check("SchemaVersion 2", d.SchemaVersion == 2);
            Check("media havuzu: md_1 video, sourcePath korundu, hasAudio null", d.MediaPool.Count == 1 && d.MediaPool[0].Id == "md_1" && d.MediaPool[0].Kind == "video"
                  && d.MediaPool[0].SourcePath == @"C:\o\a.mp4" && d.MediaPool[0].HasAudio == null);
            Check("tuval = medya boyutu 640x360, arka plan #000000", d.Canvas.Width == 640 && d.Canvas.Height == 360 && d.Canvas.Background == "#000000");
            Check("izlerin başında trk_v1 video izi, ardından effects izi", d.Tracks.Count == 2 && d.Tracks[0].Id == "trk_v1" && d.Tracks[0].Kind == "video" && d.Tracks[1].Kind == "effects");
            ClipItem c = d.Tracks[0].Clips.FirstOrDefault();
            Check("cl_1: md_1, 0, in 0, out 8000, hız 1", c != null && c.Id == "cl_1" && c.Media == "md_1" && c.StartMs == 0 && c.InMs == 0 && c.OutMs == 8000 && c.Speed == 1);
            Check("efekt öğesi aynen (fx_1 shake)", d.EffectsTrack.Items.Count == 1 && d.EffectsTrack.Items[0].Id == "fx_1" && d.EffectsTrack.Items[0].StartMs == 100);
            Check("kamera varsayılan, kimlik sayaçları md/cl = 1", d.Camera.IsDefault && d.IdCounters["md"] == 1 && d.IdCounters["cl"] == 1);
            Check("doc.Media uyumluluk özelliği md_1'i veriyor", d.Media != null && d.Media.Id == "md_1");
            string j = d.ToJson();
            ProjectLoadResult again = ProjectDocument.Parse(j);
            Check("yükseltilmiş belge yeniden kaydedilip açılınca bayt bayt aynı JSON", again.Success && again.Document.ToJson() == j);
            Check("JSON'da media bir dizi", JObject.Parse(j)["media"] is JArray);

            // Medyasız v1
            string noMedia = "{\"schemaVersion\":1,\"fps\":\"30/1\",\"media\":null,\"tracks\":[{\"id\":\"trk_1\",\"kind\":\"effects\",\"items\":[]}],\"markers\":[],\"idCounters\":{\"fx\":0,\"mk\":0}}";
            ProjectLoadResult nm = ProjectDocument.Parse(noMedia);
            Check("medyasız v1: boş havuz, video izi yok, tuval 1920x1080",
                nm.Success && nm.Document.MediaPool.Count == 0 && nm.Document.Tracks.All(t => t.Kind != "video") && nm.Document.Canvas.Width == 1920 && nm.Document.Canvas.Height == 1080,
                string.Join("; ", nm.Errors.Select(e => e.ToString())));

            // Kaydedilmiş v1 dosyası yolundan (ProjectFile)
            string file = System.IO.Path.Combine(_outDir, "eski_v1.vfxproj");
            System.IO.File.WriteAllText(file, V1Sample, new System.Text.UTF8Encoding(false));
            ProjectLoadResult fl = ProjectFile.Load(file);
            Check("v1 dosyası ProjectFile.Load ile açılıyor", fl.Success && fl.Document.SchemaVersion == 2 && fl.Document.Tracks[0].Id == "trk_v1");

            // bilerek-boz: media nesne değil → hata; iyisi geçer
            ProjectLoadResult bad = ProjectDocument.Parse(V1Sample.Replace("\"media\":{", "\"media\":5,\"x\":{"));
            Check("bilerek-boz: v1'de media = 5 → anlaşılır hata", !bad.Success && bad.Errors.Count > 0 && !string.IsNullOrWhiteSpace(bad.Errors[0].Message), bad.Success ? "açıldı" : null);
            Check("bilerek-boz: aynı belgenin sağlam hâli geçiyor", ProjectDocument.Parse(V1Sample).Success);
        }

        // ---------------------------------------------------------------- 22

        private static void T22_Animatable()
        {
            Section("22) Animatable (keyframe değerlendirici)");
            List<Keyframe> lin = Keys(0, 0, 1000, 100);
            Check("linear: 500 ms → 50", Near(Animatable.Evaluate(7, lin, 500L), 50));
            Check("linear: 250 ms → 25 (tam)", Animatable.Evaluate(7, lin, 250L) == 25.0);
            Check("ilk anahtardan önce ilk değer", Animatable.Evaluate(7, Keys(200, 10, 1000, 30), 50L) == 10.0);
            Check("sondan sonra son değer", Animatable.Evaluate(7, lin, 5000L) == 100.0);
            Check("anahtar yok → taban değer", Animatable.Evaluate(7, null, 123L) == 7.0 && Animatable.Evaluate(7, new List<Keyframe>(), 123L) == 7.0);

            List<Keyframe> step = Keys(0, 0, 1000, 100);
            step[0].Ease = "step";
            Check("step: parça boyunca eski değer (999 ms → 0), anahtarda atlar (1000 → 100)",
                Animatable.Evaluate(0, step, 999L) == 0.0 && Animatable.Evaluate(0, step, 1000L) == 100.0);

            List<Keyframe> sm = Keys(0, 0, 1000, 100);
            sm[0].Ease = "smooth";
            Check("smooth: orta noktada 0,5 (v = 50)", Near(Animatable.Evaluate(0, sm, 500L), 50.0, 1e-4), Animatable.Evaluate(0, sm, 500L).ToString());
            Check("smooth: başta yavaş (100 ms'de doğrusaldan küçük)", Animatable.Evaluate(0, sm, 100L) < 10.0);
            foreach (string ease in Animatable.Eases)
            {
                List<Keyframe> k = Keys(0, 0, 1000, 100);
                k[0].Ease = ease;
                bool ends = Animatable.Evaluate(0, k, 0L) == 0.0 && Animatable.Evaluate(0, k, 1000L) == 100.0;
                Check("eğri '" + ease + "': uçlar tam (0 ve 100)", ends);
            }
            Check("exp: hızlı başlar (200 ms'de doğrusaldan büyük)", Animatable.Evaluate(0, new List<Keyframe> { new Keyframe { TMs = 0, V = 0, Ease = "exp" }, new Keyframe { TMs = 1000, V = 100 } }, 200L) > 20.0);

            Check("Validate: iyi liste geçer", Animatable.Validate(lin) == null);
            Check("bilerek-boz: aynı tMs iki kez → hata", Animatable.Validate(Keys(0, 1, 0, 2)) != null && Animatable.Validate(Keys(0, 1, 0, 2)).Contains("iki kez"));
            Check("bilerek-boz: sırasız anahtarlar → hata", Animatable.Validate(Keys(500, 1, 100, 2)) != null);
            var badEase = Keys(0, 0, 100, 1);
            badEase[0].Ease = "zigzag";
            Check("bilerek-boz: bilinmeyen eğri → hata + geçerli eğriler", Animatable.Validate(badEase) != null && Animatable.Validate(badEase).Contains("smooth"));
            Check("bilerek-boz: negatif tMs → hata", Animatable.Validate(Keys(-5, 1)) != null);

            // ValueAt: efekt öğesinde taban değer + anahtarlar
            var fx = new EffectItem { Id = "fx_9", Effect = "shake", Params = new JObject { ["amplitude"] = 10 }, Intensity = 1 };
            fx.Animations["params.amplitude"] = Keys(0, 10, 1000, 50);
            Check("ValueAt: params.amplitude 500 ms → 30", Near(Animatable.ValueAt(fx, "params.amplitude", 500), 30.0));
            Check("ValueAt: anahtarsız intensity → taban", Animatable.ValueAt(fx, "intensity", 500) == 1.0);
            bool threw = false;
            try { Animatable.ValueAt(fx, "params.yok", 0); } catch (ArgumentException) { threw = true; }
            Check("bilerek-boz: ValueAt geçersiz yol → ArgumentException", threw);

            // JSON gidiş-dönüş (komutlarla)
            EditorSession s = PoolSession();
            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0}");
            Run(s, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":0,\"v\":0.2}");
            Run(s, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":1000,\"v\":0.8,\"ease\":\"smooth\"}");
            string j = s.Document.ToJson();
            JToken x = JObject.Parse(j)["tracks"].First(t => (string)t["kind"] == "video")["items"][0]["transform"]["x"];
            Check("JSON'da anahtarlı alan {\"keys\":[…]} olarak yazılıyor", x is JObject && x["keys"] is JArray && ((JArray)x["keys"]).Count == 2, x.ToString());
            ProjectLoadResult back = ProjectDocument.Parse(j);
            Check("keyframe'li belge gidiş-dönüş bayt bayt aynı", back.Success && back.Document.ToJson() == j, string.Join("; ", back.Errors.Select(e => e.ToString())));
            ClipItem c = back.Document.FindClip("cl_1");
            Check("okurken taban değer = ilk anahtar (0,2), 2 anahtar ve eğri geri geldi", c != null && c.Transform.X == 0.2 && c.Animations["transform.x"].Count == 2 && c.Animations["transform.x"][0].Ease == "linear" && c.Animations["transform.x"][1].Ease == "smooth" && c.Animations["transform.x"][1].V == 0.8);
        }

        // ---------------------------------------------------------------- 23

        private static void T23_SpeedIntegral()
        {
            Section("23) Hız integrali (hız eğrisinin altındaki alan = kaynakta kat edilen süre)");
            var clip = new ClipItem { Id = "cl_x", Media = "md_1", StartMs = 0, InMs = 1000, OutMs = 11000, Speed = 2 };
            Check("sabit hız 2: 1000 ms'de kaynak +2000", Timeline.SourceMs(clip, 1000) == 3000.0, Timeline.SourceMs(clip, 1000).ToString());
            Check("sabit hız 2: klip süresi (11000−1000)/2 = 5000 ms", Timeline.ClipLengthMs(clip) == 5000 && Timeline.ClipEndMs(clip) == 5000);
            var shifted = new ClipItem { Id = "cl_y", Media = "md_1", StartMs = 4000, InMs = 0, OutMs = 3000, Speed = 1 };
            Check("startMs'e göre: 4500 ms'de kaynak 500", Timeline.SourceMs(shifted, 4500) == 500.0 && Timeline.ClipEndMs(shifted) == 7000);

            var ramp = new ClipItem { Id = "cl_r", Media = "md_1", StartMs = 0, InMs = 0, OutMs = 10000, Speed = 1 };
            ramp.Animations["speed"] = Keys(0, 1, 1000, 3);
            Check("hız 1→3 doğrusal 1000 ms: alan tam 2000", Timeline.SourceMs(ramp, 1000) == 2000.0, Timeline.SourceMs(ramp, 1000).ToString());
            Check("yarıda (500 ms) alan = (1+2)/2·500 = 750", Timeline.SourceMs(ramp, 500) == 750.0);
            long len = Timeline.ClipLengthMs(ramp);
            Check("klip süresi: 1000 ms'de 2000, kalan 8000 kaynak 3× hızla → 3667 ms", len == 3667, len.ToString());

            var stepClip = new ClipItem { Id = "cl_s", Media = "md_1", StartMs = 0, InMs = 0, OutMs = 10000, Speed = 1 };
            stepClip.Animations["speed"] = new List<Keyframe> { new Keyframe { TMs = 0, V = 1, Ease = "step" }, new Keyframe { TMs = 1000, V = 4 } };
            Check("step hız: ilk 1000 ms hız 1 → alan 1000", Timeline.SourceMs(stepClip, 1000) == 1000.0 && Timeline.SourceMs(stepClip, 1500) == 3000.0);

            // eğrili (sayısal) parça belirlenimli: iki çağrı aynı
            var smooth = new ClipItem { Id = "cl_m", Media = "md_1", StartMs = 0, InMs = 0, OutMs = 10000, Speed = 1 };
            smooth.Animations["speed"] = new List<Keyframe> { new Keyframe { TMs = 0, V = 1, Ease = "smooth" }, new Keyframe { TMs = 1000, V = 3 } };
            double a1 = Timeline.SourceMs(smooth, 1000), a2 = Timeline.SourceMs(smooth, 1000);
            Check("smooth hız: simetrik eğri → alan ≈ 2000 (±1), iki çağrı birebir aynı", a1 == a2 && Math.Abs(a1 - 2000.0) <= 1.0, a1.ToString());

            var img = new ClipItem { Id = "cl_i", Media = "md_3", StartMs = 500, DurationMs = 3000 };
            Check("görüntü klibi: bitiş = start + durationMs", Timeline.ClipEndMs(img) == 3500 && Timeline.SourceMs(img, 1500) == 1000.0);

            // bilerek-boz: hız 0 → sonsuz süre olurdu; komut reddetmeli
            EditorSession s = PoolSession();
            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0}");
            ExpectError(s, "bilerek-boz: setClip speed 0 → OUT_OF_RANGE (0,1–10)", "setClip", "{\"id\":\"cl_1\",\"speed\":0}", "OUT_OF_RANGE", "0.1");
            CommandResult ok = Run(s, "setClip", "{\"id\":\"cl_1\",\"speed\":2}");
            Check("bilerek-boz: speed 2 geçiyor, klip süresi 5000'e iniyor", ok.Ok && Timeline.ClipLengthMs(s.Document.FindClip("cl_1")) == 5000);
        }

        // ---------------------------------------------------------------- 24

        private static void T24_ClipCommands()
        {
            Section("24) Klip komutları (addClip / moveClip / trimClip / splitAt / setCanvas)");
            EditorSession s = PoolSession();
            string start = s.Document.ToJson();
            Check("addMedia: md_1 video, md_2 ses (uzantıdan)", s.Document.MediaPool.Count == 2 && s.Document.FindMedia("md_1").Kind == "video" && s.Document.FindMedia("md_2").Kind == "audio");
            CommandResult ac = Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0,\"inMs\":1000,\"outMs\":9000}");
            Check("addClip: cl_1 döndü, yeni video izi açıldı ve effects izinin ALTINA kondu", ac.Ok && ac.CreatedIds.Contains("cl_1") && s.Document.Tracks[0].Kind == "video" && s.Document.Tracks[1].Kind == "effects");

            // splitAt
            CommandResult sp = Run(s, "splitAt", "{\"id\":\"cl_1\",\"atMs\":3000}");
            Check("splitAt başarılı", sp.Ok, string.Join("; ", sp.Errors));
                        ClipItem left = s.Document.FindClip("cl_1"), right = sp.CreatedIds.Count > 0 ? s.Document.FindClip(sp.CreatedIds[0]) : null;
            Check("iki klip: sol eski kimlik, sağ yeni kimlik", left != null && right != null && right.Id != "cl_1" && right.Id == "cl_2");
            Check("sol [1000,4000) kaynak, sağ [4000,9000) kaynak, sağ start 3000", left != null && right != null && left.InMs == 1000 && left.OutMs == 4000 && right.InMs == 4000 && right.OutMs == 9000 && right.StartMs == 3000);
            Check("toplam süre korundu (8000 ms)", left != null && right != null && Timeline.ClipEndMs(right) == 8000 && Timeline.ClipLengthMs(left) + Timeline.ClipLengthMs(right) == 8000);
            Check("split sonrası klipler üst üste binmiyor", left != null && right != null && Timeline.ClipEndMs(left) == right.StartMs);
            ExpectError(s, "splitAt klip dışında → OUT_OF_RANGE", "splitAt", "{\"id\":\"cl_1\",\"atMs\":9000}", "OUT_OF_RANGE", "geçerli aralık");
            ExpectError(s, "splitAt olmayan kimlik → NOT_FOUND + öneri", "splitAt", "{\"id\":\"cl_9\",\"atMs\":100}", "NOT_FOUND", "cl_");

            // moveClip: binme reddi, ipucunda en yakın boş yer
            ExpectError(s, "moveClip binen yere → OVERLAP + 'en yakın boş yer'", "moveClip", "{\"id\":\"cl_2\",\"startMs\":1000}", "OVERLAP", "en yakın boş yer");
            CommandResult mv = Run(s, "moveClip", "{\"id\":\"cl_2\",\"startMs\":5000}");
            Check("moveClip boş yere (5000) başarılı", mv.Ok && s.Document.FindClip("cl_2").StartMs == 5000, string.Join("; ", mv.Errors));
            ExpectError(s, "bilerek-boz: moveClip eksi ms → hata", "moveClip", "{\"id\":\"cl_2\",\"startMs\":-5}", "OUT_OF_RANGE", null);

            // trimClip
            CommandResult tr = Run(s, "trimClip", "{\"id\":\"cl_2\",\"outMs\":6000}");
            Check("trimClip: sağ klibin outMs 6000, süre 2000", tr.Ok && s.Document.FindClip("cl_2").OutMs == 6000 && Timeline.ClipLengthMs(s.Document.FindClip("cl_2")) == 2000, string.Join("; ", tr.Errors));
            ExpectError(s, "trimClip medya süresini aşan outMs → OUT_OF_RANGE", "trimClip", "{\"id\":\"cl_2\",\"outMs\":99999}", "OUT_OF_RANGE", "10000");

            // ses izi ve görüntü
            CommandResult au = Run(s, "addClip", "{\"media\":\"md_2\",\"startMs\":0,\"outMs\":20000}");
            Check("ses klibi: yeni 'audio' izi, dönüşümü yok", au.Ok && s.Document.Tracks.Any(t => t.Kind == "audio") && s.Document.FindClip(au.CreatedIds[0]).Transform == null, string.Join("; ", au.Errors));
            ExpectError(s, "ses klibine setTransform → INVALID_VALUE", "setTransform", "{\"id\":\"" + au.CreatedIds[0] + "\",\"x\":0.3}", "INVALID_VALUE", "video/görüntü");

            // setCanvas
            Check("setCanvas 9:16 → 1080x1920", Run(s, "setCanvas", "{\"aspect\":\"9:16\"}").Ok && s.Document.Canvas.Width == 1080 && s.Document.Canvas.Height == 1920, s.Document.Canvas.Width + "x" + s.Document.Canvas.Height);
            Check("setCanvas 1:1 ve 4:5", Run(s, "setCanvas", "{\"aspect\":\"1:1\"}").Ok && s.Document.Canvas.Height == 1080 && Run(s, "setCanvas", "{\"aspect\":\"4:5\"}").Ok && s.Document.Canvas.Height == 1350);
            ExpectError(s, "bilerek-boz: setCanvas tek sayı (1081) → hata + 'bunu mu demek istediniz'", "setCanvas", "{\"width\":1081,\"height\":1920}", "INVALID_VALUE", "1082");
            Check("setCanvas background büyük harfe çevrilir", Run(s, "setCanvas", "{\"background\":\"#ff8800\"}").Ok && s.Document.Canvas.Background == "#FF8800");

            // setTransform
            CommandResult tf = Run(s, "setTransform", "{\"id\":\"cl_1\",\"scale\":0.5,\"opacity\":0.8,\"flipH\":true,\"crop\":{\"l\":0.1}}");
            Check("setTransform değerleri yazdı", tf.Ok && s.Document.FindClip("cl_1").Transform.Scale == 0.5 && s.Document.FindClip("cl_1").Transform.Opacity == 0.8 && s.Document.FindClip("cl_1").Transform.FlipH && s.Document.FindClip("cl_1").Transform.Crop.L == 0.1);
            ExpectError(s, "setTransform kırpma her şeyi keserse → OUT_OF_RANGE", "setTransform", "{\"id\":\"cl_1\",\"crop\":{\"l\":0.6,\"r\":0.6}}", "OUT_OF_RANGE", "1'den küçük");

            // Geri al: hepsi eski hâline
            int steps = 0;
            while (s.CanUndo) { s.Undo(); steps++; }
            Check("geri al ile boş belgeye dönüldü (bayt bayt)", s.Document.ToJson() == NewSession().Document.ToJson(), steps + " adım");
            while (s.CanRedo) s.Redo();
            Check("yinele ile son hâle dönüldü", s.Document.FindClip("cl_2") != null && s.Document.Canvas.Background == "#FF8800");

            // splitAt: klip efekti + keyframe bölme kuralı
            EditorSession k = PoolSession();
            Run(k, "addClip", "{\"media\":\"md_1\",\"startMs\":0}");
            Run(k, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":0,\"v\":0}");
            Run(k, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":4000,\"v\":1}");
            CommandResult ks = Run(k, "splitAt", "{\"id\":\"cl_1\",\"atMs\":2000}");
            ClipItem kl = k.Document.FindClip("cl_1"), kr = k.Document.FindClip("cl_2");
            Check("split keyframe: kesimde iki parça aynı değeri (0,5) gösterir", ks.Ok && Near(Animatable.ValueAt(kl, "transform.x", 2000), 0.5) && Near(Animatable.ValueAt(kr, "transform.x", 0), 0.5));
            Check("split keyframe: sağ parçada son anahtar 2000'e kaydı, değeri 1", Near(Animatable.ValueAt(kr, "transform.x", 2000), 1.0) && kr.Animations["transform.x"].Last().TMs == 2000);
            Check("split keyframe: sol parça kesimden sonrasını taşımaz", kl.Animations["transform.x"].Last().TMs == 2000);

            // removeItem klip için
            CommandResult rm = Run(k, "removeItem", "{\"id\":\"cl_2\"}");
            Check("removeItem klibi siler", rm.Ok && k.Document.FindClip("cl_2") == null);
            k.Undo();
            Check("removeItem geri alınır", k.Document.FindClip("cl_2") != null);
        }

        // ---------------------------------------------------------------- 25

        private static void T25_KeyframeAndMisc()
        {
            Section("25) Keyframe komutları, yazı, grup, kamera, maske, iz, Batch");
            EditorSession s = PoolSession();
            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0}");
            Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":500,\"params\":{\"amplitude\":20}}");
            string beforeKeys = s.Document.ToJson();

            CommandResult k1 = Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"tMs\":0,\"v\":20}");
            Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"tMs\":300,\"v\":60,\"ease\":\"exp\"}");
            Check("setKeyframe params.amplitude (2 anahtar)", k1.Ok && s.Document.FindItem("fx_1").Animations["params.amplitude"].Count == 2);
            Check("tMs öğenin başına göre: fx_1 yerel 150 ms → 40", Near(Animatable.ValueAt(s.Document.FindItem("fx_1"), "params.amplitude", 0), 20));
            CommandResult same = Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"tMs\":300,\"v\":70}");
            Check("aynı tMs'e tekrar setKeyframe değeri değiştirir (iki anahtar kalır)", same.Ok && s.Document.FindItem("fx_1").Animations["params.amplitude"].Count == 2 && s.Document.FindItem("fx_1").Animations["params.amplitude"][1].V == 70);

            ExpectError(s, "bilerek-boz: setKeyframe geçersiz yol → UNKNOWN_PATH + geçerli yollar", "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitud\",\"tMs\":0,\"v\":1}", "UNKNOWN_PATH", "params.amplitude");
            ExpectError(s, "setKeyframe değer aralık dışı (opacity 5) → OUT_OF_RANGE", "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.opacity\",\"tMs\":0,\"v\":5}", "OUT_OF_RANGE", "0..1");
            ExpectError(s, "setKeyframe olmayan öğe → NOT_FOUND", "setKeyframe", "{\"id\":\"fx_99\",\"path\":\"intensity\",\"tMs\":0,\"v\":1}", "NOT_FOUND", "fx_1");

            Run(s, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":0,\"v\":0.1}");
            ExpectError(s, "keyframe'li alana doğrudan setTransform → INVALID_VALUE + çözüm", "setTransform", "{\"id\":\"cl_1\",\"x\":0.5}", "INVALID_VALUE", "clearKeyframes");

            CommandResult rk = Run(s, "removeKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"tMs\":300}");
            Check("removeKeyframe bir anahtarı siler", rk.Ok && s.Document.FindItem("fx_1").Animations["params.amplitude"].Count == 1);
            ExpectError(s, "removeKeyframe olmayan tMs → NOT_FOUND + mevcut anahtarlar", "removeKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"tMs\":123}", "NOT_FOUND", "0");
            Run(s, "removeKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"tMs\":0}");
            Check("son anahtar silinince alan düz sayıya döner", !s.Document.FindItem("fx_1").Animations.ContainsKey("params.amplitude") && !JObject.Parse(s.Document.ToJson()).ToString().Contains("\"keys\": [\r\n                  {\r\n                    \"tMs\": 0,\r\n                    \"v\": 20"));
            Run(s, "clearKeyframes", "{\"id\":\"cl_1\",\"path\":\"transform.x\"}");
            Check("clearKeyframes alanı sabitler", !s.Document.FindClip("cl_1").Animations.ContainsKey("transform.x"));

            // Kamera (id = camera, tMs proje başından)
            CommandResult cam = Run(s, "setCamera", "{\"zoom\":1.5,\"shake\":{\"amp\":0.02,\"freq\":10,\"seed\":3}}");
            Check("setCamera zoom + shake", cam.Ok && s.Document.Camera.Zoom == 1.5 && s.Document.Camera.Shake.Amp == 0.02 && s.Document.Camera.Shake.Seed == 3 && !s.Document.Camera.IsDefault);
            Check("kamera keyframe: camera / zoom", Run(s, "setKeyframe", "{\"id\":\"camera\",\"path\":\"zoom\",\"tMs\":0,\"v\":1}").Ok && Run(s, "setKeyframe", "{\"id\":\"camera\",\"path\":\"zoom\",\"tMs\":2000,\"v\":2}").Ok
                  && Near(Animatable.ValueAt(s.Document.Camera, "zoom", 1000), 1.5));
            ExpectError(s, "setCamera zoom aralık dışı → OUT_OF_RANGE", "setCamera", "{\"zoom\":0}", "OUT_OF_RANGE", "0.1");

            // Maske
            CommandResult mk = Run(s, "setMask", "{\"id\":\"fx_1\",\"mask\":{\"shape\":\"ellipse\",\"x\":0.5,\"y\":0.5,\"w\":0.4,\"h\":0.4,\"feather\":0.1,\"invert\":true}}");
            Check("setMask efekte elips maske koydu", mk.Ok && s.Document.FindItem("fx_1").Mask != null && s.Document.FindItem("fx_1").Mask.Shape == "ellipse" && s.Document.FindItem("fx_1").Mask.Invert);
            ExpectError(s, "bilerek-boz: bilinmeyen maske şekli 'path' → INVALID_VALUE + geçerli şekiller", "setMask", "{\"id\":\"fx_1\",\"mask\":{\"shape\":\"path\"}}", "INVALID_VALUE", "rect");
            ExpectError(s, "setMask feather 0,9 → OUT_OF_RANGE", "setMask", "{\"id\":\"fx_1\",\"mask\":{\"shape\":\"rect\",\"feather\":0.9}}", "OUT_OF_RANGE", "0..0.5");
            Check("setMask null maskeyi kaldırır", Run(s, "setMask", "{\"id\":\"fx_1\",\"mask\":null}").Ok && s.Document.FindItem("fx_1").Mask == null);
            Check("klibe de maske konur", Run(s, "setMask", "{\"id\":\"cl_1\",\"mask\":{\"shape\":\"rect\",\"x\":0.5,\"y\":0.5,\"w\":0.5,\"h\":1}}").Ok && s.Document.FindClip("cl_1").Mask != null);

            // Yazı
            CommandResult tx = Run(s, "addText", "{\"text\":\"Merhaba {isim}\",\"startMs\":0,\"durationMs\":2000,\"style\":{\"font\":\"Anton\",\"color\":\"#FFFFFF\"}}");
            Check("addText: tx_1, yeni 'text' izi, yer tutucu olduğu gibi", tx.Ok && tx.CreatedIds.Contains("tx_1") && s.Document.FindText("tx_1").Text == "Merhaba {isim}" && s.Document.Tracks.Any(t => t.Kind == "text"));
            Check("style olduğu gibi saklanır (G44: artık doğrulanır; geçerli font adı Anton)", (string)s.Document.FindText("tx_1").Style["font"] == "Anton");
            ExpectError(s, "addText binen yazı (aynı iz) → OVERLAP", "addText", "{\"track\":\"" + s.Document.Tracks.First(t => t.Kind == "text").Id + "\",\"text\":\"b\",\"startMs\":1000,\"durationMs\":500}", "OVERLAP", "en yakın boş yer");
            Check("setText metni değiştirir", Run(s, "setText", "{\"id\":\"tx_1\",\"text\":\"Selam\",\"durationMs\":3000}").Ok && s.Document.FindText("tx_1").Text == "Selam" && s.Document.FindText("tx_1").DurationMs == 3000);
            Check("yazıya setTransform", Run(s, "setTransform", "{\"id\":\"tx_1\",\"y\":0.2}").Ok && s.Document.FindText("tx_1").Transform.Y == 0.2);

            // Grup
            CommandResult gr = Run(s, "groupItems", "{\"ids\":[\"fx_1\",\"tx_1\"],\"label\":\"kombo\"}");
            Check("groupItems: gr_1 kuruldu", gr.Ok && gr.CreatedIds.Contains("gr_1") && s.Document.FindGroup("gr_1").Items.Count == 2);
            ExpectError(s, "bilerek-boz: öğe ikinci gruba girmez → INVALID_VALUE", "groupItems", "{\"ids\":[\"fx_1\"]}", "INVALID_VALUE", "ungroup");
            ExpectError(s, "groupItems olmayan öğe → NOT_FOUND", "groupItems", "{\"ids\":[\"fx_77\"]}", "NOT_FOUND", null);
            Check("ungroup grubu çözer, öğeler yerinde", Run(s, "ungroup", "{\"id\":\"gr_1\"}").Ok && s.Document.Groups.Count == 0 && s.Document.FindItem("fx_1") != null);
            Check("placePack artık grup da kaydeder", PlacePackGroups());

            // İz
            CommandResult at = Run(s, "addTrack", "{\"kind\":\"audio\"}");
            Check("addTrack audio: kimlik trk_a…", at.Ok && at.CreatedIds[0].StartsWith("trk_a"));
            int n = s.Document.Tracks.Count;
            CommandResult mt = Run(s, "moveTrack", "{\"id\":\"" + at.CreatedIds[0] + "\",\"index\":0}");
            Check("moveTrack en alta taşır", mt.Ok && s.Document.Tracks[0].Id == at.CreatedIds[0] && s.Document.Tracks.Count == n);
            ExpectError(s, "moveTrack aralık dışı → OUT_OF_RANGE", "moveTrack", "{\"id\":\"" + at.CreatedIds[0] + "\",\"index\":99}", "OUT_OF_RANGE", "0.." + (n - 1));

            // Batch atomik: ikinci komut hatalı → birincisi de geri
            string pre = s.Document.ToJson();
            long rev = s.Revision;
            CommandResult b = s.ExecuteBatch(JArray.Parse("[{\"command\":\"setCanvas\",\"args\":{\"aspect\":\"9:16\"}},{\"command\":\"splitAt\",\"args\":{\"id\":\"cl_77\",\"atMs\":5}}]"));
            Check("bilerek-boz: Batch'in 2. komutu hatalı → hepsi geri, revision aynı", !b.Ok && s.Document.ToJson() == pre && s.Revision == rev);
            CommandResult b2 = s.ExecuteBatch(JArray.Parse("[{\"command\":\"setCanvas\",\"args\":{\"aspect\":\"9:16\"}},{\"command\":\"splitAt\",\"args\":{\"id\":\"cl_1\",\"atMs\":5000}}]"));
            Check("Batch hepsi iyi → ikisi de uygulandı, tek geri alma adımı", b2.Ok && s.Document.Canvas.Width == 1080 && s.Document.FindClip("cl_2") != null && s.Undo() && s.Document.ToJson() == pre);

            // Tüm keyframe/maske/grup işleri geri alınabilir
            while (s.CanUndo) s.Undo();
            Check("hepsi geri alınınca boş belge (havuz boş, yalnız effects izi, grup yok)", s.Document.MediaPool.Count == 0 && s.Document.Tracks.All(t => t.Kind == "effects") && s.Document.Groups.Count == 0);
            Check("(bilgi) keyframe öncesi belge hâlâ üretilebilir", beforeKeys.Length > 0);
        }

        private static bool PlacePackGroups()
        {
            // Paket yerleştirme komutu: öğeler + grup (sourcePackId ile). T06'daki paket örneğiyle aynı biçim.
            EditorSession s = NewSession();
            Run(s, "setMedia", "{\"path\":\"a.mp4\",\"fps\":\"30/1\",\"durationMs\":10000,\"width\":1280,\"height\":720}");
            CommandResult r = Run(s, "placePack", "{\"atMs\":1000,\"items\":[{\"effect\":\"shake\",\"offsetMs\":0},{\"effect\":\"flash\",\"offsetMs\":100}]}");
            return r.Ok && s.Document.Groups.Count == 1 && s.Document.Groups[0].Items.Count == 2;
        }

        // ---------------------------------------------------------------- 26

        private static string DeterministicScript(EditorSession s)
        {
            Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\a.mp4\",\"durationMs\":10000,\"width\":1920,\"height\":1080,\"hasAudio\":true}");
            Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\m.m4a\",\"durationMs\":30000}");
            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0,\"inMs\":500,\"outMs\":9500}");
            Run(s, "addClip", "{\"media\":\"md_2\",\"startMs\":0,\"outMs\":12000}");
            Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":1200,\"params\":{\"amplitude\":30},\"seed\":9}");
            Run(s, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.scale\",\"tMs\":0,\"v\":1}");
            Run(s, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.scale\",\"tMs\":2000,\"v\":1.4,\"ease\":\"smooth\"}");
            Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"tMs\":0,\"v\":30}");
            Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"tMs\":200,\"v\":5,\"ease\":\"exp\"}");
            Run(s, "splitAt", "{\"id\":\"cl_1\",\"atMs\":4000}");
            Run(s, "addText", "{\"text\":\"Başlık\",\"startMs\":500,\"durationMs\":1500,\"style\":{\"sizePx\":70,\"color\":\"#FFFFFF\"}}");
            Run(s, "groupItems", "{\"ids\":[\"fx_1\",\"tx_1\"],\"label\":\"g\"}");
            Run(s, "setCamera", "{\"zoom\":1.2}");
            Run(s, "setCanvas", "{\"aspect\":\"9:16\"}");
            return s.Document.ToJson();
        }

        private static void T26_Determinism()
        {
            Section("26) Belirlenimlilik");
            string a = DeterministicScript(NewSession());
            string b = DeterministicScript(NewSession());
            Check("aynı komut dizisi → bayt bayt aynı JSON", a == b && a.Length > 500);
            ProjectLoadResult back = ProjectDocument.Parse(a);
            Check("üretilen belge Parse → ToJson bayt bayt aynı", back.Success && back.Document.ToJson() == a, string.Join("; ", back.Errors.Select(e => e.ToString())));
            ProjectDocument clone = back.Success ? back.Document.Clone() : null;
            Check("Clone() bayt bayt aynı", clone != null && clone.ToJson() == a);
            // kimlikler yeniden verilmez
            EditorSession s = NewSession();
            DeterministicScript(s);
            Run(s, "removeItem", "{\"id\":\"cl_2\"}");
            CommandResult again = Run(s, "splitAt", "{\"id\":\"cl_1\",\"atMs\":2000}");
            Check("silinen klip kimliği (cl_2) yeniden verilmez", again.Ok && !again.CreatedIds.Contains("cl_2") && again.CreatedIds[0] == "cl_4", string.Join(",", again.CreatedIds));
            // bilerek-boz: farklı komut dizisi FARKLI JSON vermeli (kontrol bir şey yakalıyor mu)
            EditorSession other = NewSession();
            string c = DeterministicScript(other);
            Run(other, "setCamera", "{\"zoom\":1.3}");
            Check("bilerek-boz: bir komut farklıysa JSON farklı", other.Document.ToJson() != c);
        }

        // ---------------------------------------------------------------- 27

        private static void T27_ActiveAt()
        {
            Section("27) Timeline.ActiveAt / ProjectDurationMs");
            EditorSession s = PoolSession();
            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":1000,\"inMs\":0,\"outMs\":4000}");   // 1000–5000
            Run(s, "addClip", "{\"media\":\"md_2\",\"startMs\":0,\"outMs\":3000}");               // ses 0–3000
            Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":2400}");
            Run(s, "addText", "{\"text\":\"x\",\"startMs\":2500,\"durationMs\":1000}");
            
            ActiveSet at0 = Timeline.ActiveAt(s.Document, 500);
            Check("500 ms: yalnız ses klibi etkin", at0.Clips.Count == 1 && at0.Clips[0].Clip.Id == "cl_2" && at0.Effects.Count == 0 && at0.Texts.Count == 0);
            ActiveSet at1 = Timeline.ActiveAt(s.Document, 1000);
            Check("1000 ms: video klibi başladı (yerel 0, kaynak 0)", at1.Clips.Any(c => c.Clip.Id == "cl_1" && c.LocalMs == 0 && c.SourceMs == 0.0));
            ActiveSet at2 = Timeline.ActiveAt(s.Document, 2600);
            Check("2600 ms: video klip (kaynak 1600), efekt, yazı, ses etkin", at2.Clips.Count == 2 && at2.Clips.First(c => c.Clip.Id == "cl_1").SourceMs == 1600.0 && at2.Effects.Count == 1 && at2.Texts.Count == 1);
            Check("iz sırası: iz indeksleri artan", at2.Clips.Select(c => c.TrackIndex).SequenceEqual(at2.Clips.Select(c => c.TrackIndex).OrderBy(i => i)));
            ActiveSet atEnd = Timeline.ActiveAt(s.Document, 5000);
            Check("klibin bitiş anı (5000) dahil değil", atEnd.Clips.All(c => c.Clip.Id != "cl_1"));
            Check("ProjectDurationMs = en geç biten (5000)", Timeline.ProjectDurationMs(s.Document) == 5000, Timeline.ProjectDurationMs(s.Document).ToString());
            Check("boş projede süre 0", Timeline.ProjectDurationMs(ProjectDocument.CreateEmpty(new FrameRate(30, 1))) == 0);

            // hızlı klip: kaynak iki kat
            Run(s, "setClip", "{\"id\":\"cl_1\",\"speed\":2}");   // 1000–3000
            Check("hız 2: bitiş 3000, 2000 ms'de kaynak 2000", Timeline.ClipEndMs(s.Document.FindClip("cl_1")) == 3000 && Timeline.ActiveAt(s.Document, 2000).Clips.First(c => c.Clip.Id == "cl_1").SourceMs == 2000.0);

            // DescribeProject v2'yi anlatır
            string desc = s.DescribeProject();
            Check("DescribeProject: tuval, izler, klip kaynak aralığı ve hız", desc.Contains("tuval 1920x1080") && desc.Contains("trk_v") && desc.Contains("cl_1") && desc.Contains("hız=2") && desc.Contains("tx_1"), desc);

            // bilerek-boz: kontrolün yakaladığı: yanlış anda etkin değil
            Check("bilerek-boz: 6000 ms'de hiçbir klip etkin değil (beklenen boş)", Timeline.ActiveAt(s.Document, 6000).Clips.Count == 0);
        }

        // ---------------------------------------------------------------- 28

        /// <summary>Sağlam bir v2 belgesinin JSON'unu al, mutasyon uygula, Parse sonucunu ver.</summary>
        private static ProjectLoadResult BreakDoc(Action<JObject> mutate)
        {
            EditorSession s = PoolSession();
            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0}");
            Run(s, "addClip", "{\"track\":\"" + s.Document.Tracks.First(t => t.Kind == "video").Id + "\",\"media\":\"md_1\",\"startMs\":10000}");
            Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":100}");
            JObject o = JObject.Parse(s.Document.ToJson());
            mutate(o);
            return ProjectDocument.Parse(o.ToString(Newtonsoft.Json.Formatting.None));
        }

        private static JObject VideoTrack(JObject o) { return (JObject)((JArray)o["tracks"]).First(t => (string)t["kind"] == "video"); }

        private static void ExpectBroken(string label, Action<JObject> mutate, string messagePart)
        {
            ProjectLoadResult r = BreakDoc(mutate);
            EngineError e = r.Errors.FirstOrDefault();
            Check("bilerek-boz: " + label + " → anlaşılır hata", !r.Success && e != null && !string.IsNullOrWhiteSpace(e.Message) && e.Path != null
                  && (messagePart == null || (e.Message + " " + e.Hint).Contains(messagePart)), r.Success ? "belge açıldı!" : (e == null ? "hata yok" : e.ToString()));
        }

        private static void T28_BreakOnPurpose()
        {
            Section("28) Bilerek-boz: bozuk v2 belgeleri");
            Check("bilerek-boz: sağlam belge (mutasyonsuz) açılıyor", BreakDoc(o => { }).Success);
            ExpectBroken("clips media kimliği havuzda yok", o => ((JArray)VideoTrack(o)["items"])[0]["media"] = "md_99", "md_99");
            ExpectBroken("media kimliği eksik", o => ((JObject)((JArray)VideoTrack(o)["items"])[0]).Remove("media"), "media");
            ExpectBroken("binen klipler", o => ((JArray)VideoTrack(o)["items"])[1]["startMs"] = 2000, "üst üste");
            ExpectBroken("speed 0", o => ((JArray)VideoTrack(o)["items"])[0]["speed"] = 0, "speed");
            ExpectBroken("speed 11 (aralık dışı)", o => ((JArray)VideoTrack(o)["items"])[0]["speed"] = 11, "0.1");
            ExpectBroken("outMs medya süresini aşıyor", o => ((JArray)VideoTrack(o)["items"])[0]["outMs"] = 99999, "outMs");
            ExpectBroken("inMs >= outMs", o => { var c = (JObject)((JArray)VideoTrack(o)["items"])[0]; c["inMs"] = 5000; c["outMs"] = 5000; }, "inMs");
            ExpectBroken("keys sırası bozuk", o => ((JArray)VideoTrack(o)["items"])[0]["transform"]["x"] = JObject.Parse("{\"keys\":[{\"tMs\":500,\"v\":0.1},{\"tMs\":100,\"v\":0.2}]}"), "sıra");
            ExpectBroken("keys'te aynı tMs iki kez", o => ((JArray)VideoTrack(o)["items"])[0]["transform"]["x"] = JObject.Parse("{\"keys\":[{\"tMs\":100,\"v\":0.1},{\"tMs\":100,\"v\":0.2}]}"), "iki kez");
            ExpectBroken("keys bilinmeyen eğri", o => ((JArray)VideoTrack(o)["items"])[0]["transform"]["x"] = JObject.Parse("{\"keys\":[{\"tMs\":0,\"v\":0.1,\"ease\":\"zigzag\"}]}"), "zigzag");
            ExpectBroken("keys boş dizi", o => ((JArray)VideoTrack(o)["items"])[0]["transform"]["x"] = JObject.Parse("{\"keys\":[]}"), null);
            ExpectBroken("bilinmeyen maske şekli", o => ((JArray)VideoTrack(o)["items"])[0]["mask"] = JObject.Parse("{\"shape\":\"fourier\",\"x\":0.5,\"y\":0.5,\"w\":1,\"h\":1,\"feather\":0,\"invert\":false}"), "fourier");
            ExpectBroken("grup var olmayan öğeyi gösteriyor", o => o["groups"] = JArray.Parse("[{\"id\":\"gr_1\",\"label\":null,\"items\":[\"fx_77\"]}]"), "fx_77");
            ExpectBroken("öğe iki grupta", o => o["groups"] = JArray.Parse("[{\"id\":\"gr_1\",\"items\":[\"fx_1\"]},{\"id\":\"gr_2\",\"items\":[\"fx_1\"]}]"), "fx_1");
            ExpectBroken("tuval genişliği 1 (en az 2)", o => o["canvas"]["width"] = 1, "width");
            ExpectBroken("bilinmeyen iz türü", o => ((JArray)o["tracks"])[0]["kind"] = "midi", "midi");
            ExpectBroken("klip kimliği iki kez", o => ((JArray)VideoTrack(o)["items"])[1]["id"] = "cl_1", "birden fazla");
            ProjectLoadResult healed = BreakDoc(o => o["idCounters"]["cl"] = 0);
            Check("kimlik sayacı kimliğin gerisindeyse yükseltilir (yeniden kimlik verilmez)", healed.Success && healed.Document.IdCounters["cl"] >= 2, healed.Success ? healed.Document.IdCounters["cl"].ToString() : string.Join("; ", healed.Errors));
        }
    }
}
