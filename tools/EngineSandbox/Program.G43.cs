using System;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G43: zaman çizgisi v2 için yeni komutlar (removeTrack, moveKeyframe), medya türü yardımcısı ve arayüzün kullandığı Batch sıraları.
    internal static partial class Program
    {
        private static void T_G43_Commands()
        {
            Section("G43) removeTrack");
            {
                EditorSession s = NewSession();
                Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\a.mp4\",\"durationMs\":10000,\"width\":1920,\"height\":1080}");
                string trk = Run(s, "addTrack", "{\"kind\":\"audio\"}").CreatedIds[0];
                long rev = s.Revision;
                CommandResult r = Run(s, "removeTrack", "{\"id\":\"" + trk + "\"}");
                Check("boş ses izi silinir", r.Ok && s.Document.FindTrack(trk) == null && s.Revision == rev + 1);
                s.Undo();
                Check("geri al: iz geri geldi", s.Document.FindTrack(trk) != null);
                s.Redo();
                Check("yinele: iz yine silindi", s.Document.FindTrack(trk) == null);
                s.Undo();

                // dolu iz: bir ses klibi koy
                Run(s, "addMedia", "{\"path\":\"C:\\\\m.mp3\",\"durationMs\":4000}");
                CommandResult add = Run(s, "addClip", "{\"media\":\"md_2\",\"track\":\"" + trk + "\",\"startMs\":0}");
                Check("hazırlık: ses klibi eklendi (" + string.Join(",", add.CreatedIds) + ")", add.Ok);
                ExpectError(s, "bilerek-boz: dolu iz silinmez (hata + önce öğeyi sil ipucu)", "removeTrack", "{\"id\":\"" + trk + "\"}", ErrorCodes.InvalidValue, "removeItem");
                ExpectError(s, "olmayan iz → NOT_FOUND + yakın öneri", "removeTrack", "{\"id\":\"trk_zz\"}", ErrorCodes.NotFound, null);
                ExpectError(s, "belgedeki SON efekt izi silinmez", "removeTrack", "{\"id\":\"trk_1\"}", ErrorCodes.InvalidValue, "addTrack");
                string fx2 = Run(s, "addTrack", "{\"kind\":\"effects\"}").CreatedIds[0];
                Check("ikinci efekt izi eklenince birincisi silinebilir", Run(s, "removeTrack", "{\"id\":\"trk_1\"}").Ok && s.Document.FindTrack("trk_1") == null && s.Document.FindTrack(fx2) != null);
                Check("komut kataloğunda removeTrack ve moveKeyframe var", CommandRegistry.All.Any(c => c.Name == "removeTrack") && CommandRegistry.All.Any(c => c.Name == "moveKeyframe"));
            }

            Section("G43) moveKeyframe");
            {
                EditorSession s = NewSession();
                Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":1000}");
                Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"tMs\":0,\"v\":20}");
                Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"tMs\":300,\"v\":60,\"ease\":\"outBack\"}");
                Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"intensity\",\"tMs\":300,\"v\":0.5,\"ease\":\"smooth\"}");
                long rev = s.Revision;
                CommandResult r = Run(s, "moveKeyframe", "{\"id\":\"fx_1\",\"fromMs\":300,\"toMs\":500}");
                EffectItem fx = s.Document.FindItem("fx_1");
                var amp = fx.Animations["params.amplitude"];
                var inten = fx.Animations["intensity"];
                Check("path verilmeden: o andaki BÜTÜN yollar taşındı (amplitude + intensity)", r.Ok && amp.Any(k => k.TMs == 500) && inten.Any(k => k.TMs == 500) && !amp.Any(k => k.TMs == 300));
                Check("değer ve eğri korundu (60 / outBack, 0.5 / smooth)", amp.First(k => k.TMs == 500).V == 60 && amp.First(k => k.TMs == 500).Ease == "outBack"
                    && inten.First(k => k.TMs == 500).V == 0.5 && inten.First(k => k.TMs == 500).Ease == "smooth");
                Check("TEK komut = TEK geri al adımı", s.Revision == rev + 1);
                s.Undo();
                fx = s.Document.FindItem("fx_1");
                Check("geri al: anahtarlar 300'de", fx.Animations["params.amplitude"].Any(k => k.TMs == 300) && fx.Animations["intensity"].Any(k => k.TMs == 300));
                s.Redo();

                // yalnız bir yol
                Run(s, "moveKeyframe", "{\"id\":\"fx_1\",\"path\":\"intensity\",\"fromMs\":500,\"toMs\":700}");
                fx = s.Document.FindItem("fx_1");
                Check("path verilince yalnız o yol taşınır (intensity 700, amplitude 500)", fx.Animations["intensity"][0].TMs == 700 && fx.Animations["params.amplitude"].Any(k => k.TMs == 500));

                // sıra: ilk anahtarı ikincinin ötesine taşı → sıralı kalır, taban değer yeni ilk anahtardan
                Run(s, "moveKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"fromMs\":0,\"toMs\":900}");
                amp = s.Document.FindItem("fx_1").Animations["params.amplitude"];
                Check("anahtarlar tMs'e göre sıralı kalır (500, 900) ve taban değer = yeni ilk anahtar (60)",
                    amp.Count == 2 && amp[0].TMs == 500 && amp[1].TMs == 900 && Convert.ToDouble(s.Document.FindItem("fx_1").Params["amplitude"]) == 60);

                ExpectError(s, "bilerek-boz: çakışan ms'de hata (üstüne yazmaz)", "moveKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"fromMs\":500,\"toMs\":900}", ErrorCodes.InvalidValue, "removeKeyframe");
                ExpectError(s, "olmayan anahtar → NOT_FOUND + mevcut anlar ipucu", "moveKeyframe", "{\"id\":\"fx_1\",\"fromMs\":123,\"toMs\":400}", ErrorCodes.NotFound, "500");
                ExpectError(s, "negatif hedef → OUT_OF_RANGE", "moveKeyframe", "{\"id\":\"fx_1\",\"fromMs\":500,\"toMs\":-5}", ErrorCodes.OutOfRange, null);
                ExpectError(s, "aynı an → INVALID_VALUE", "moveKeyframe", "{\"id\":\"fx_1\",\"fromMs\":500,\"toMs\":500}", ErrorCodes.InvalidValue, null);
                ExpectError(s, "olmayan öğe → NOT_FOUND", "moveKeyframe", "{\"id\":\"fx_9\",\"fromMs\":0,\"toMs\":10}", ErrorCodes.NotFound, null);

                // kamera (proje başından)
                Run(s, "setKeyframe", "{\"id\":\"camera\",\"path\":\"zoom\",\"tMs\":1000,\"v\":1.5}");
                Check("kamera anahtarı taşınır", Run(s, "moveKeyframe", "{\"id\":\"camera\",\"fromMs\":1000,\"toMs\":2500}").Ok && s.Document.Camera.Animations["zoom"][0].TMs == 2500);
                Check("belge JSON gidiş-dönüşü bozulmadı", ProjectDocument.Parse(s.Document.ToJson()).Success);
            }

            Section("G43) medya türü yardımcısı (sürükle-bırak / Medya ekle)");
            {
                Check("MediaFileKinds.KindOf: uzantıdan tür (büyük harf dahil)",
                    MediaFileKinds.KindOf("C:\\a\\Klip.MP4") == "video" && MediaFileKinds.KindOf("x.mp3") == "audio" && MediaFileKinds.KindOf("r.WEBP") == "image" && MediaFileKinds.KindOf("r.PNG") == "image");
                Check("bilerek-boz: tanınmayan uzantı null (.docx, uzantısız)", MediaFileKinds.KindOf("not.docx") == null && MediaFileKinds.KindOf("dosya") == null);
                Check("desteklenen uzantı metni üç türü de sayar", MediaFileKinds.SupportedText().Contains(".mp4") && MediaFileKinds.SupportedText().Contains(".mp3") && MediaFileKinds.SupportedText().Contains(".png"));
            }

            Section("G43) arayüzün kullandığı Batch sıraları (kırpma / medya ekleme)");
            {
                EditorSession s = NewSession();
                Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\a.mp4\",\"durationMs\":10000,\"width\":1920,\"height\":1080}");
                Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":2000,\"inMs\":0,\"outMs\":8000}");        // cl_1: 2000..10000
                Track vt;
                s.Document.FindClip("cl_1", out vt);
                CommandResult second = Run(s, "addClip", "{\"media\":\"md_1\",\"track\":\"" + vt.Id + "\",\"startMs\":10000,\"inMs\":0,\"outMs\":4000}");   // cl_2: 10000..14000 (hemen sağında, aynı iz)
                Check("hazırlık: iki bitişik klip aynı izde (" + vt.Id + ")", second.Ok);
                // BAŞ KIRP (kısalt): in +1000, start +1000 → sağ kenar (10000) yerinde
                long rev = s.Revision;
                CommandResult shrink = s.ExecuteBatch(JArray.Parse("[{\"command\":\"trimClip\",\"args\":{\"id\":\"cl_1\",\"inMs\":1000}},{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_1\",\"startMs\":3000}}]"));
                ClipItem c1 = s.Document.FindClip("cl_1");
                Check("baş kırp (kısalt): in=1000, start=3000, SAĞ KENAR yerinde (" + Timeline.ClipEndMs(c1) + ")", shrink.Ok && c1.InMs == 1000 && c1.StartMs == 3000 && Timeline.ClipEndMs(c1) == 10000);
                Check("baş kırp = TEK geri al adımı", s.Revision == rev + 1);
                s.Undo();
                c1 = s.Document.FindClip("cl_1");
                Check("geri al: in=0, start=2000", c1.InMs == 0 && c1.StartMs == 2000);

                // BAŞ UZAT (kırpılmış klipte): önce taşı sonra kırp; ters sıra komşuya biner
                Run(s, "trimClip", "{\"id\":\"cl_1\",\"inMs\":1000}");
                Run(s, "moveClip", "{\"id\":\"cl_1\",\"startMs\":3000}");
                CommandResult wrong = s.ExecuteBatch(JArray.Parse("[{\"command\":\"trimClip\",\"args\":{\"id\":\"cl_1\",\"inMs\":0}},{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_1\",\"startMs\":2000}}]"));
                Check("bilerek-boz: uzatırken ÖNCE kırpıp sonra taşımak komşuya biner ve reddedilir (" + (wrong.Errors.FirstOrDefault() != null ? wrong.Errors[0].Code : "kabul edildi") + ")", !wrong.Ok);
                CommandResult right = s.ExecuteBatch(JArray.Parse("[{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_1\",\"startMs\":2000}},{\"command\":\"trimClip\",\"args\":{\"id\":\"cl_1\",\"inMs\":0}}]"));
                c1 = s.Document.FindClip("cl_1");
                Check("baş uzat: önce taşı sonra kırp kabul edilir, sağ kenar yerinde (" + Timeline.ClipEndMs(c1) + ")", right.Ok && c1.StartMs == 2000 && c1.InMs == 0 && Timeline.ClipEndMs(c1) == 10000);

                // medya ekle: addMedia + addClip, md kimliği sayaçtan önceden bilinir (UI böyle kurar)
                int next = s.Document.IdCounters["md"] + 1;
                CommandResult add = s.ExecuteBatch(JArray.Parse("[{\"command\":\"addMedia\",\"args\":{\"path\":\"C:\\\\g\\\\resim.png\",\"kind\":\"image\",\"width\":512,\"height\":512}},"
                    + "{\"command\":\"addClip\",\"args\":{\"media\":\"md_" + next + "\",\"startMs\":1000,\"durationMs\":3000}}]"));
                Check("medya ekle (görsel): addMedia + addClip tek Batch, kimlik önceden bilindi", add.Ok && add.CreatedIds.Count == 2 && add.CreatedIds[0] == "md_" + next);
                long rev2 = s.Revision;
                s.Undo();
                Check("medya ekle TEK geri al ile tamamen geri gelir (medya + klip)", s.Document.FindMedia("md_" + next) == null && s.Revision == rev2 + 1);
                CommandResult bad = s.ExecuteBatch(JArray.Parse("[{\"command\":\"addMedia\",\"args\":{\"path\":\"C:\\\\g\\\\resim.png\",\"kind\":\"image\",\"width\":512,\"height\":512}},"
                    + "{\"command\":\"addClip\",\"args\":{\"media\":\"md_99\",\"startMs\":1000}}]"));
                Check("bilerek-boz: yanlış tahmin edilen medya kimliği → Batch bütünüyle geri döner (havuzda yarım medya kalmaz)", !bad.Ok && s.Document.MediaPool.Count == 1);
            }
        }
    }
}
