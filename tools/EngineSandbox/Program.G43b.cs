using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G43-b: trimClip keepContentAnimation (baş kırpmada animasyon içerikle kalır) + arayüzün kullandığı dalgalı sil / sesi ayır Batch'leri.
    internal static partial class Program
    {
        private static EditorSession G43bSession(out ClipItem clip)
        {
            EditorSession s = NewSession();
            Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\a.mp4\",\"durationMs\":10000,\"width\":1920,\"height\":1080,\"hasAudio\":true}");
            Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":2000,\"inMs\":0,\"outMs\":8000}");   // cl_1: zaman çizgisinde 2000..10000
            clip = s.Document.FindClip("cl_1");
            return s;
        }

        private static string G43bKeys(ClipItem c, string path)
        {
            return string.Join(" ", c.Animations[path].Select(k => k.TMs + ":" + k.V.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));
        }

        private static void T_G43b_Commands()
        {
            Section("G43-b) trimClip keepContentAnimation: baş kırpmada animasyon içerikle kalır");
            {
                ClipItem c;
                EditorSession s = G43bSession(out c);
                Run(s, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":0,\"v\":0.2}");
                Run(s, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":1000,\"v\":0.5}");
                Run(s, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":3000,\"v\":0.9}");
                c = s.Document.FindClip("cl_1");
                double before = Animatable.ValueAt(c, "transform.x", 2000);   // zaman çizgisi 4000'deki değer (0,2→0,5→0,9 arası: 0,7)

                // ESKİ DAVRANIŞ (varsayılan false): anahtarlar dokunulmaz
                Run(s, "trimClip", "{\"id\":\"cl_1\",\"inMs\":1000}");
                Run(s, "moveClip", "{\"id\":\"cl_1\",\"startMs\":3000}");
                c = s.Document.FindClip("cl_1");
                Check("bilerek-boz: keepContentAnimation yokken ESKİ davranış — anahtarlar kaymaz (" + G43bKeys(c, "transform.x") + ") ve içerikle senkron DEĞİL",
                    G43bKeys(c, "transform.x") == "0:0.2 1000:0.5 3000:0.9" && Math.Abs(Animatable.ValueAt(c, "transform.x", 1000) - before) > 0.05);
                s.Undo(); s.Undo();

                // YENİ: Batch [trim keep, move]
                long rev = s.Revision;
                CommandResult r = s.ExecuteBatch(JArray.Parse("[{\"command\":\"trimClip\",\"args\":{\"id\":\"cl_1\",\"inMs\":1000,\"keepContentAnimation\":true}},{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_1\",\"startMs\":3000}}]"));
                c = s.Document.FindClip("cl_1");
                Check("baş kırp + keepContentAnimation: 0'ın soluna düşen anahtar sınırda tek anahtara indi (" + G43bKeys(c, "transform.x") + ")",
                    r.Ok && G43bKeys(c, "transform.x") == "0:0.5 2000:0.9");
                Check("taban değer = sınırdaki değer (0,5)", Math.Abs(c.Transform.X - 0.5) < 1e-9);
                Check("içerik senkron: zaman çizgisi 4000'deki değer kırpmadan önceki ile AYNI (" + before.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ")",
                    Math.Abs(Animatable.ValueAt(c, "transform.x", 1000) - before) < 1e-9);
                Check("tek geri al adımı (trim + move)", s.Revision == rev + 1);
                s.Undo();
                c = s.Document.FindClip("cl_1");
                Check("geri al: anahtarlar ve başlangıç eski haline", G43bKeys(c, "transform.x") == "0:0.2 1000:0.5 3000:0.9" && c.StartMs == 2000 && c.InMs == 0);
                s.Redo();

                // UZATMA: sola aç → anahtarlar +Δ
                CommandResult ext = s.ExecuteBatch(JArray.Parse("[{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_1\",\"startMs\":2000}},{\"command\":\"trimClip\",\"args\":{\"id\":\"cl_1\",\"inMs\":0,\"keepContentAnimation\":true}}]"));
                c = s.Document.FindClip("cl_1");
                Check("sola uzatma: anahtarlar +1000 kaydı (" + G43bKeys(c, "transform.x") + ")", ext.Ok && G43bKeys(c, "transform.x") == "1000:0.5 3000:0.9");

                // tümü sınırın sağında: ek anahtar oluşmaz
                EditorSession s2 = G43bSession(out c);
                Run(s2, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.scale\",\"tMs\":1500,\"v\":1}");
                Run(s2, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.scale\",\"tMs\":3000,\"v\":2}");
                s2.ExecuteBatch(JArray.Parse("[{\"command\":\"trimClip\",\"args\":{\"id\":\"cl_1\",\"inMs\":1000,\"keepContentAnimation\":true}},{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_1\",\"startMs\":3000}}]"));
                c = s2.Document.FindClip("cl_1");
                Check("sınırın sağındaki anahtarlar yalnız kayar, 0'a ek anahtar eklenmez (" + G43bKeys(c, "transform.scale") + ")", G43bKeys(c, "transform.scale") == "500:1 2000:2");

                // hız 2: Δ = Δkaynak / hız
                EditorSession s3 = G43bSession(out c);
                Run(s3, "setClip", "{\"id\":\"cl_1\",\"speed\":2}");
                Run(s3, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":0,\"v\":0.1}");
                Run(s3, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":2000,\"v\":0.9}");
                // kaynakta 2000 ms atla = zaman çizgisinde 1000 ms
                s3.ExecuteBatch(JArray.Parse("[{\"command\":\"trimClip\",\"args\":{\"id\":\"cl_1\",\"inMs\":2000,\"keepContentAnimation\":true}},{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_1\",\"startMs\":3000}}]"));
                c = s3.Document.FindClip("cl_1");
                Check("hız 2'de kaydırma = Δkaynak/hız = 1000 ms (" + G43bKeys(c, "transform.x") + ")", G43bKeys(c, "transform.x") == "0:0.5 1000:0.9");

                // hız anahtarlı klip: reddedilir
                EditorSession s4 = G43bSession(out c);
                Run(s4, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"speed\",\"tMs\":0,\"v\":1}");
                Run(s4, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"speed\",\"tMs\":1000,\"v\":2}");
                ExpectError(s4, "bilerek-boz: hızı anahtarlı klipte keepContentAnimation reddedilir", "trimClip", "{\"id\":\"cl_1\",\"inMs\":1000,\"keepContentAnimation\":true}", ErrorCodes.InvalidValue, "hız anahtarlarını");
                Check("yalnız outMs kırpılırken keepContentAnimation etkisiz (hata yok)", Run(s4, "trimClip", "{\"id\":\"cl_1\",\"outMs\":6000,\"keepContentAnimation\":true}").Ok);
                ExpectError(s4, "yanlış tür (metin) → tür hatası", "trimClip", "{\"id\":\"cl_1\",\"inMs\":1000,\"keepContentAnimation\":\"evet\"}", ErrorCodes.BadType, null);
            }

            Section("G43-b) klip içi efektler baş kırpmada içerikle kalır");
            {
                ClipItem c;
                EditorSession s = G43bSession(out c);
                Func<string, long, int, int, int, EffectItem> fx = (id, start, a, h, d) => new EffectItem
                {
                    Id = id, Effect = "shake", StartMs = start, Seed = 1, Intensity = 1, Mix = 1, Params = new JObject(),
                    Envelope = new EnvelopeData { AttackMs = a, HoldMs = h, DecayMs = d, Curve = "exp" }
                };
                c = s.Document.FindClip("cl_1");
                c.Effects.Add(fx("fx_90", 0, 100, 600, 100));         // 0..800: tümüyle kırpılan kısımda (Δ=1000)
                c.Effects.Add(fx("fx_91", 500, 100, 1000, 100));      // 500..1700: sınırı aşıyor
                c.Effects.Add(fx("fx_92", 1500, 100, 300, 100));      // 1500..2000: tümüyle sağda
                s.ExecuteBatch(JArray.Parse("[{\"command\":\"trimClip\",\"args\":{\"id\":\"cl_1\",\"inMs\":1000,\"keepContentAnimation\":true}},{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_1\",\"startMs\":3000}}]"));
                c = s.Document.FindClip("cl_1");
                EffectItem e91 = c.Effects.FirstOrDefault(e => e.Id == "fx_91");
                EffectItem e92 = c.Effects.FirstOrDefault(e => e.Id == "fx_92");
                Check("tümüyle kırpılan efekt silindi", c.Effects.All(e => e.Id != "fx_90"));
                Check("sınırı aşan efektin kalan kısmı 0'dan başlar ve kimliğini korur (bitiş 700 = özgün 1700 − 1000)",
                    e91 != null && e91.StartMs == 0 && e91.Envelope.TotalMs == 700, e91 == null ? "yok" : e91.StartMs + " / " + e91.Envelope.TotalMs);
                Check("tümüyle sağdaki efekt yalnız 1000 ms sola kaydı (500)", e92 != null && e92.StartMs == 500 && e92.Envelope.TotalMs == 500);
                Check("belge JSON gidiş-dönüşü bozulmadı", ProjectDocument.Parse(s.Document.ToJson()).Success);
            }

            Section("G43-b) dalgalı sil Batch'i (sil + sağdakileri kaydır = tek geri al)");
            {
                ClipItem c;
                EditorSession s = G43bSession(out c);
                Track vt;
                s.Document.FindClip("cl_1", out vt);
                Run(s, "trimClip", "{\"id\":\"cl_1\",\"outMs\":3000}");                                                              // A: 2000..5000
                Run(s, "addClip", "{\"media\":\"md_1\",\"track\":\"" + vt.Id + "\",\"startMs\":5000,\"inMs\":0,\"outMs\":3000}");   // B: 5000..8000
                Run(s, "addClip", "{\"media\":\"md_1\",\"track\":\"" + vt.Id + "\",\"startMs\":8000,\"inMs\":0,\"outMs\":2000}");   // C: 8000..10000
                long rev = s.Revision;
                // B silinir (3000 ms): C 3000 ms sola kayar
                CommandResult r = s.ExecuteBatch(JArray.Parse("[{\"command\":\"removeItem\",\"args\":{\"id\":\"cl_2\"}},{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_3\",\"startMs\":5000}}]"));
                Check("dalgalı sil: B yok, C 5000'e kaydı, A yerinde", r.Ok && s.Document.FindClip("cl_2") == null && s.Document.FindClip("cl_3").StartMs == 5000 && s.Document.FindClip("cl_1").StartMs == 2000);
                Check("dalgalı sil = TEK geri al adımı", s.Revision == rev + 1);
                s.Undo();
                Check("geri al: B geri, C 8000'de", s.Document.FindClip("cl_2") != null && s.Document.FindClip("cl_3").StartMs == 8000);
                CommandResult wrong = s.ExecuteBatch(JArray.Parse("[{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_3\",\"startMs\":5000}},{\"command\":\"removeItem\",\"args\":{\"id\":\"cl_2\"}}]"));
                Check("bilerek-boz: ÖNCE kaydırıp sonra silmek B'ye biner ve reddedilir (silmeler önce gider)", !wrong.Ok && s.Document.FindClip("cl_3").StartMs == 8000);
            }

            Section("G43-b) sesi ayır Batch'i");
            {
                ClipItem c;
                EditorSession s = G43bSession(out c);
                Run(s, "setClip", "{\"id\":\"cl_1\",\"speed\":1.5,\"volume\":0.8}");
                c = s.Document.FindClip("cl_1");
                int next = s.Document.IdCounters["cl"] + 1;
                long rev = s.Revision;
                int trkNext = s.Document.IdCounters["trk"] + 1;
                CommandResult r = s.ExecuteBatch(JArray.Parse("[{\"command\":\"addTrack\",\"args\":{\"kind\":\"audio\"}},"
                    + "{\"command\":\"addClip\",\"args\":{\"media\":\"md_1\",\"track\":\"trk_a" + trkNext + "\",\"startMs\":2000,\"inMs\":0,\"outMs\":8000}},"
                    + "{\"command\":\"setClip\",\"args\":{\"id\":\"cl_" + next + "\",\"speed\":1.5,\"volume\":0.8}},"
                    + "{\"command\":\"setClip\",\"args\":{\"id\":\"cl_1\",\"volume\":0}}]"));
                Track at;
                ClipItem audio = s.Document.FindClip("cl_" + next, out at);
                Check("ses klibi yeni ses izinde: aynı medya/aralık/hız/startMs/ses düzeyi", r.Ok && at != null && at.Kind == ProjectDocument.AudioKind && audio.Media == "md_1"
                    && audio.StartMs == 2000 && audio.InMs == 0 && audio.OutMs == 8000 && audio.Speed == 1.5 && audio.Volume == 0.8);
                Check("video klibi sessiz (volume 0) ve yerinde", s.Document.FindClip("cl_1").Volume == 0 && s.Document.FindClip("cl_1").StartMs == 2000);
                Check("sesi ayır = TEK geri al adımı", s.Revision == rev + 1);
                s.Undo();
                Check("geri al: ses klibi yok, video sesi 0,8", s.Document.FindClip("cl_" + next) == null && s.Document.FindClip("cl_1").Volume == 0.8);
            }
        }
    }
}
