using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Editor;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace TimelineSandbox
{
    // G96-B: bırakma kuralı (saf). Satırlar ekranda üstten aşağı: Yazı(0-36) · Efekt(36-72) · Video 2(72-126) · Video 1(126-204) · [ara 16] · Ses(220-272)
    internal static partial class Program
    {
        private static readonly LayerRow[] DropRows =
        {
            new LayerRow { TrackId = "T", Kind = "text", DocIndex = 4, Top = 0, Bottom = 36 },
            new LayerRow { TrackId = "E", Kind = "effects", DocIndex = 3, Top = 36, Bottom = 72 },
            new LayerRow { TrackId = "V2", Kind = "video", DocIndex = 1, Top = 72, Bottom = 126 },
            new LayerRow { TrackId = "V1", Kind = "video", DocIndex = 0, Top = 126, Bottom = 204 },
            new LayerRow { TrackId = "A1", Kind = "audio", DocIndex = 2, Top = 220, Bottom = 272 },
            new LayerRow { TrackId = "A2", Kind = "audio", DocIndex = 5, Top = 272, Bottom = 324 }
        };

        /// <summary>Kuralın sonucu kısa yazıyla: "aynı", "içine V1", "yeni 3 @36", "yasak Locked".</summary>
        private static string Drop(int y, string kind, string from, bool alone = false, bool mixed = false)
        {
            LayerDrop d = LayerDropRules.Resolve(DropRows, y, kind, from, alone, mixed);
            return d.Kind == LayerDropKind.Same ? "aynı" : d.Kind == LayerDropKind.Into ? "içine " + d.TrackId : d.Kind == LayerDropKind.New ? "yeni " + d.NewAt + " @" + d.LineY : "yasak " + d.Reason;
        }

        private static void DropIs(string name, string got, string want) { Check(name + " → " + want + (got == want ? "" : " (bulunan " + got + ")"), got == want); }

        private static void TestDropRules()
        {
            Section("G96-B) Bırakma kuralı");
            DropIs("V1 klibi V2'nin ortasına", Drop(99, "video", "V1"), "içine V2");
            DropIs("V1 klibi V2'nin üst kenarına", Drop(74, "video", "V1"), "yeni 2 @72");
            DropIs("V1 klibi V2'nin alt kenarına (kendi payının dışında)", Drop(110, "video", "V1"), "yeni 1 @126");
            DropIs("kendi satırının ortası", Drop(160, "video", "V1"), "aynı");
            DropIs("kendi satırından 6 px taşma katman değiştirmez", Drop(121, "video", "V1"), "aynı");
            DropIs("7 px taşınca komşunun kenarı", Drop(119, "video", "V1"), "yeni 1 @126");
            DropIs("klip efekt katmanının üst yarısına (başka tür)", Drop(40, "video", "V1"), "yeni 4 @36");
            DropIs("klip efekt katmanının alt yarısına", Drop(66, "video", "V1"), "yeni 3 @72");
            DropIs("efekt V1'in alt yarısına = en alta", Drop(190, "effects", "E"), "yeni 0 @204");
            DropIs("en üstün üstündeki boşluk", Drop(-20, "effects", "E"), "yeni 5 @0");
            DropIs("görüntü bölümünün altındaki ara", Drop(210, "effects", "E"), "yeni 0 @204");
            DropIs("görüntü sese", Drop(240, "text", "T"), "yasak VisualOnAudio");
            DropIs("ses görüntüye", Drop(100, "audio", "A1"), "yasak AudioOnVisual");
            DropIs("ses başka ses katmanına", Drop(298, "audio", "A1"), "içine A2");
            DropIs("ses en alttaki boşluğa: belgede A2'nin sonrası", Drop(400, "audio", "A1"), "yeni 6 @324");
            DropIs("ses ara boşluğa: ses bölümünün en üstüne", Drop(210, "audio", "A2"), "yeni 2 @220");
            DropIs("katmanın tamamı kendi yanına: değişiklik yok", Drop(119, "video", "V1", true), "aynı");
            DropIs("karışık türler katmanın içine giremez, yarısına göre araya", Drop(90, "video", "V1", false, true), "yeni 2 @72");
            DropIs("dışarıdan gelen efekt efekt katmanının ortasına", Drop(54, "effects", null), "içine E");
            DropRows[2].Locked = true;
            DropIs("kilitli katmanın içi", Drop(99, "video", "V1"), "yasak Locked");
            DropIs("kilitli katmanın kenarı: araya yeni katman serbest", Drop(74, "video", "V1"), "yeni 2 @72");
            DropRows[2].Locked = false;
            Check("kenar bölgesi en az 6 px", LayerDropRules.EdgeOf(12) == 6 && LayerDropRules.EdgeOf(80) == 20);
            foreach (LayerRow r in DropRows)
                Check(r.TrackId + " satırında içine girilebilen orta bölge var", Enumerable.Range(r.Top, r.Bottom - r.Top).Any(y => Drop(y, r.Kind, null) == "içine " + r.TrackId));
        }

        private static void TestReach()
        {
            Section("G96-E) Efekt kimi etkiliyor");
            var doc = ProjectDocument.CreateEmpty(new FrameRate(30, 1));
            doc.Tracks.Clear();
            Func<string, long, long, ClipItem> clip = (id, at, len) => new ClipItem { Id = id, Media = "m", StartMs = at, DurationMs = len };
            var low = new Track { Id = "V1", Kind = ProjectDocument.VideoKind };
            low.Clips.AddRange(new[] { clip("a", 0, 1000), clip("b", 1000, 1000), clip("c", 2000, 1000) });
            var fx = new Track { Id = "E", Kind = ProjectDocument.EffectsKind };
            fx.Items.Add(new EffectItem { Id = "f", Effect = "shake", StartMs = 500, Envelope = new EnvelopeData { HoldMs = 1000, Curve = "exp" } });
            var high = new Track { Id = "V2", Kind = ProjectDocument.VideoKind };
            high.Clips.AddRange(new[] { clip("d", 0, 600), clip("e", 1500, 500) });
            doc.Tracks.AddRange(new[] { low, fx, high });
            Func<string> text = () => EffectReach.Of(doc, "f").Describe(c => c.Id.ToUpperInvariant());
            Check("altındaki ve zamanda kesişen klipler; üstteki ayrı yazılır → " + text(), text() == "Altındakileri etkiler: A, B. Üstünde kaldığı için etkilenmeyen: D.");
            fx.Items[0].StartMs = 1000;
            Check("uç uca değen klip sayılmaz → " + text(), text() == "Altındakileri etkiler: B. Üstünde kaldığı için etkilenmeyen: E.");
            fx.Items[0].StartMs = 5000;
            Check("altında kimse yok → " + text(), text() == "Bu anda altında video yok.");
            fx.Items[0].StartMs = 0; fx.Items[0].Envelope.HoldMs = 9000;
            low.Clips.AddRange(new[] { clip("g", 3000, 500), clip("h", 3500, 500) });
            high.Clips.Clear();
            Check("3'ten fazlası sayıyla → " + text(), text() == "Altındakileri etkiler: A, B, C ve 2 klip daha.");
            Check("aynı adlılar tek ad", EffectReach.Of(doc, "f").Describe(c => "Sahil") == "Altındakileri etkiler: Sahil ×5.");
            low.Hidden = true;
            Check("gizli katman sayılmaz", EffectReach.Of(doc, "f").Affected.Count == 0);
            Check("katmanda olmayan efekt → null", EffectReach.Of(doc, "yok") == null);
        }

        /// <summary>200 öğe / 12 katman: bir sürükleme karesi = fare hareketi (hedef katman + hayalet hesabı) + tam çizim.</summary>
        private static void TestDragSpeed()
        {
            Section("G96) Hız: 200 öğe, 12 katman, sürükleme karesi");
            using (var w = new World(1600, 700))
            {
                ProjectDocument doc = w.Session.Snapshot();
                doc.Tracks.RemoveAll(t => t.Kind == ProjectDocument.EffectsKind);
                int id = 0;
                for (int layer = 0; layer < 12; layer++)
                {
                    bool fx = layer % 2 == 0;
                    var track = new Track { Id = "trk_" + (layer + 50), Kind = fx ? ProjectDocument.EffectsKind : ProjectDocument.TextKind };
                    int count = layer < 8 ? 17 : 16;   // 8×17 + 4×16 = 200
                    for (int i = 0; i < count; i++, id++)
                        if (fx) track.Items.Add(new EffectItem { Id = "fx_" + (id + 1), Effect = "shake", StartMs = i * 600, Envelope = new EnvelopeData { AttackMs = 100, HoldMs = 200, DecayMs = 200, Curve = "exp" } });
                        else track.Texts.Add(new TextItem { Id = "tx_" + (id + 1), Text = "Yazı " + id, StartMs = i * 600, DurationMs = 500 });
                    doc.Tracks.Add(track);
                }
                w.Session.ReplaceDocument(doc, "hız");
                Application.DoEvents();
                Check("kurulum: 12 katman, 200 öğe", w.Session.Document.Tracks.Count(t => t.Kind != ProjectDocument.VideoKind && t.Items.Count + t.Texts.Count > 0) == 12 && w.Session.Document.Tracks.Sum(t => t.Items.Count + t.Texts.Count) == 200);
                Rectangle r = w.Timeline.GetItemBounds("fx_1");
                int x = r.X + r.Width / 2, y = r.Y + r.Height / 2;
                w.Timeline.Down(x, y);
                w.Timeline.Move(x + 12, y);
                var times = new List<double>();
                var sw = new System.Diagnostics.Stopwatch();
                for (int i = 0; i < 120; i++)
                {
                    sw.Restart();
                    w.Timeline.Move(x + 12 + i * 5, w.Timeline.HeaderHeight + 30 + i * 4 % 480);
                    w.Timeline.Refresh();
                    times.Add(sw.Elapsed.TotalMilliseconds);
                }
                w.Timeline.Up(x, y);
                times.Sort();
                string text = "sürükleme karesi: ortanca " + times[60].ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms, %95 " + times[114].ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms (hedef ≤ 16)";
                if (Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1") Check(text, times[60] <= 16);
                else Console.WriteLine("  " + (times[60] <= 16 ? "BİLGİ" : "UYARI") + "  " + text + " — VFX_PERF_STRICT=1 değil, kapı değil");
            }
        }

        private static void TestFreeStart()
        {
            Section("G96-B) Efekt için en yakın boş yer");
            using (var w = new World())
            {
                w.AddThree();   // fx_1 1000-2000, fx_2 1000-1500, fx_3 3000-4000
                Track t = w.Session.Document.EffectsTrack;
                Func<string, long, long, long, long> free = (id, now, want, len) => TimelineLayers.NearestFreeEffectStart(t, id, now, want, len, 12000);
                Check("boş yer olduğu gibi kalır", free("fx_3", 3000, 5000, 1000) == 5000);
                Check("dolu yerin sağına oturur", free("fx_3", 3000, 1700, 1000) == 2000);
                Check("dolu yerin soluna oturur", free("fx_3", 3000, 200, 1000) == 0);
                Check("zaten bindiği efekt engel değil", free("fx_2", 1000, 1200, 500) == 1200);
                Check("sınırdan sonra yer aranmaz: yerinde kalır", TimelineLayers.NearestFreeEffectStart(t, "fx_1", 1000, 3200, 1000, 3000) == 2000 || TimelineLayers.NearestFreeEffectStart(t, "fx_1", 1000, 3200, 1000, 3000) == 1000);
            }
        }
    }
}
