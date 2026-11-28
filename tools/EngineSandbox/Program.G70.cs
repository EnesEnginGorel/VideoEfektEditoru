using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Render;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace EngineSandbox
{
    // G70 efekt denetçisi eşliğinin MOTOR tarafı: INTENSITY_SATURATED uyarısı + katalogda intensityMax; arayüzün gönderdiği komutların
    // render'daki etkisi (parametre keyframe'i, efekt maskesi, sona kadar, klip efekti) ve modülatör alt ayarları.
    internal static partial class Program
    {
        private static void T_G70()
        {
            _g65Dir = Path.Combine(_outDir, "G70");   // video yardımcısı (G65VideoProject) dosyalarını buraya yazar
            Directory.CreateDirectory(_g65Dir);
            G70_Saturated();
            G70_Keyframes();
            G70_Mask();
            G70_UntilEndAndClip();
            G70_Modulators();
        }

        private static CommandResult G70Run(EditorSession s, string command, JObject args)
        {
            CommandResult r = s.Execute(command, args);
            Tick(5000);   // art arda komutlar ayrı geri al adımı olsun
            if (!r.Ok) throw new InvalidOperationException(command + ": " + r.Errors[0]);
            return r;
        }

        /// <summary>Projenin atMs anındaki karesi (PNG yazılıp okunur: kayıpsız).</summary>
        private static SKBitmap G70Frame(EditorSession s, long atMs, string name)
        {
            string png = Path.Combine(_g65Dir, name + ".png");
            RenderFrameResult r = RenderService.RenderFrameToPng(s.Document, G65Effects, atMs, png);
            if (!r.Ok) throw new InvalidOperationException("render " + name + ": " + string.Join("; ", r.Errors.Select(e => e.Message)));
            return SKBitmap.Decode(png);
        }

        private static byte[] G70Bytes(EditorSession s, long atMs, string name)
        {
            using (SKBitmap b = G70Frame(s, atMs, name)) return b.Bytes;
        }

        private static EditorSession G70Video(int seconds)
        {
            string path;
            return new EditorSession(G65VideoProject(out path, seconds, false), G65Effects, () => _now, 42);
        }

        // ---------------------------------------------------------------- A) Güç üst sınırı

        private static void G70_Saturated()
        {
            Section("G70-A INTENSITY_SATURATED uyarısı ve katalogda intensityMax");
            EditorSession s = NewSession();
            CommandResult add = G70Run(s, "addEffect", new JObject { ["effect"] = "mono", ["startMs"] = 0, ["intensity"] = 2.0 });
            string w = add.Warnings.FirstOrDefault(x => x.StartsWith("INTENSITY_SATURATED", StringComparison.Ordinal));
            Check("G70 addEffect mono Güç 2 → komut BAŞARILI + INTENSITY_SATURATED uyarısı (ad, üst sınır, 'parametreleri artırın'); belgede 2",
                w != null && w.Contains("mono") && w.Contains("en çok 1") && w.Contains("parametreleri artırın") && s.Document.FindItem(add.CreatedIds[0]).Intensity == 2.0, string.Join(" | ", add.Warnings));
            string id = add.CreatedIds[0];
            CommandResult set = G70Run(s, "setItem", new JObject { ["id"] = id, ["intensity"] = 3.0 });
            Check("G70 setItem mono Güç 3 → uyarı", set.Warnings.Any(x => x.StartsWith("INTENSITY_SATURATED", StringComparison.Ordinal)), string.Join(" | ", set.Warnings));
            CommandResult ok = G70Run(s, "setItem", new JObject { ["id"] = id, ["intensity"] = 1.0 });
            Check("bilerek-boz: Güç 1 (sınırda) uyarı VERMEZ", ok.Warnings.Count == 0, string.Join(" | ", ok.Warnings));
            CommandResult shake = G70Run(s, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 0, ["intensity"] = 3.0 });
            Check("bilerek-boz: sınırı 4 olan efektte (shake) Güç 3 uyarı VERMEZ", !shake.Warnings.Any(x => x.StartsWith("INTENSITY_SATURATED", StringComparison.Ordinal)));
            CommandResult rain = G70Run(s, "addEffect", new JObject { ["effect"] = "rain", ["startMs"] = 0, ["intensity"] = 2.0 });
            Check("G70 sınırı 1,25 olan efekt (rain) Güç 2 → uyarıda 1.25", rain.Warnings.Any(x => x.Contains("en çok 1.25")), string.Join(" | ", rain.Warnings));
            CommandResult batch = s.ExecuteBatch(new JArray(new JObject { ["command"] = "setItem", ["args"] = new JObject { ["id"] = id, ["intensity"] = 2.0 } }));
            Check("G70 Batch içinde de uyarı döner", batch.Ok && batch.Warnings.Any(x => x.StartsWith("INTENSITY_SATURATED", StringComparison.Ordinal)));

            EditorSession g = G65Videoless("16:9", 4000, 320, 180);
            CommandResult gen = G70Run(g, "addGenerator", new JObject { ["generator"] = "gradient", ["startMs"] = 0, ["durationMs"] = 2000 });
            string genItem = g.Document.FindClip(gen.CreatedIds[0]).Generator.Id;
            CommandResult gs = G70Run(g, "setItem", new JObject { ["id"] = genItem, ["intensity"] = 2.0 });
            Check("G70 üretici öğesinde de uyarı (gradient)", gs.Warnings.Any(x => x.StartsWith("INTENSITY_SATURATED", StringComparison.Ordinal)), string.Join(" | ", gs.Warnings));

            JArray catalog = JArray.Parse(EffectCatalog.ToJson(G65Effects));
            JToken mono = catalog.First(x => (string)x["code"] == "mono"), sh = catalog.First(x => (string)x["code"] == "shake"), rn = catalog.First(x => (string)x["code"] == "rain");
            Check("G70 listEffects (vfxcli catalog / MCP list_effects): mono intensityMax 1, rain 1.25, shake'te alan YOK",
                (double)mono["intensityMax"] == 1 && (double)rn["intensityMax"] == 1.25 && sh["intensityMax"] == null);
            CommandInfo info = CommandRegistry.All.First(c => c.Name == "setItem");
            Check("G70 setItem şema metni intensityMax'ı ve uyarı kodunu anlatır", ((string)info.ArgsSchema["properties"]["intensity"]["description"]).Contains("INTENSITY_SATURATED"));
        }

        // ---------------------------------------------------------------- B) parametre keyframe'i

        private static void G70_Keyframes()
        {
            Section("G70-B tunnel 'depth' anahtarları {2000: 0,5 · 5000: 1,4}");
            EditorSession s = G70Video(8);
            string id = G70Run(s, "addEffect", new JObject { ["effect"] = "tunnel", ["startMs"] = 0, ["durationMs"] = 8000, ["seed"] = 5 }).CreatedIds[0];
            G70Run(s, "setParam", new JObject { ["id"] = id, ["name"] = "depth", ["value"] = 0.5 });
            byte[] low = G70Bytes(s, 3500, "tunnel_05");
            G70Run(s, "setParam", new JObject { ["id"] = id, ["name"] = "depth", ["value"] = 1.4 });
            byte[] high = G70Bytes(s, 3500, "tunnel_14");
            G70Run(s, "setKeyframe", new JObject { ["id"] = id, ["path"] = "params.depth", ["tMs"] = 2000, ["v"] = 0.5 });
            G70Run(s, "setKeyframe", new JObject { ["id"] = id, ["path"] = "params.depth", ["tMs"] = 5000, ["v"] = 1.4 });
            byte[] mid = G70Bytes(s, 3500, "tunnel_anahtarli");
            Check("G70 3500 ms: anahtarlı kare sabit 0,5 karesinden FARKLI", !mid.SequenceEqual(low));
            Check("G70 3500 ms: anahtarlı kare sabit 1,4 karesinden FARKLI", !mid.SequenceEqual(high));
            Check("G70 2000 ms'de anahtarlı kare sabit 0,5 ile AYNI, 5000 ms'de sabit 1,4 ile aynı (ara değer gerçekten ilerliyor)",
                G70Bytes(s, 2000, "tunnel_k2000").SequenceEqual(G70Const(s, id, 0.5, 2000)) && G70Bytes(s, 5000, "tunnel_k5000").SequenceEqual(G70Const(s, id, 1.4, 5000)));
            Check("bilerek-boz: sabit 0,5 ile sabit 1,4 kareleri aynı DEĞİL (ölçüm bir şey görüyor)", !low.SequenceEqual(high));
        }

        // aynı belgenin kopyasında depth sabit
        private static byte[] G70Const(EditorSession source, string id, double depth, long atMs)
        {
            var copy = new EditorSession(ProjectDocument.Parse(source.Document.ToJson()).Document, G65Effects, () => _now, 42);
            G70Run(copy, "clearKeyframes", new JObject { ["id"] = id, ["path"] = "params.depth" });
            G70Run(copy, "setParam", new JObject { ["id"] = id, ["name"] = "depth", ["value"] = depth });
            return G70Bytes(copy, atMs, "tunnel_sabit_" + atMs);
        }

        // ---------------------------------------------------------------- C) efekt maskesi

        private static void G70_Mask()
        {
            Section("G70-C vinyet + dikdörtgen maske (x 0,25–0,75 merkezli kutu), Ters");
            EditorSession s = G70Video(4);
            using (SKBitmap plain = G70Frame(s, 1000, "mask_yok_efekt"))
            {
                string id = G70Run(s, "addEffect", new JObject { ["effect"] = "vignette", ["startMs"] = 0, ["durationMs"] = 3000, ["params"] = new JObject { ["strength"] = 2.0, ["radius"] = 0.4, ["softness"] = 0.2 } }).CreatedIds[0];
                // maske: merkez (0,5; 0,5), genişlik/yükseklik 0,5 → x ve y 0,25..0,75
                var mask = new JObject { ["shape"] = "rect", ["x"] = 0.5, ["y"] = 0.5, ["w"] = 0.5, ["h"] = 0.5, ["feather"] = 0.0, ["invert"] = false };
                G70Run(s, "setMask", new JObject { ["id"] = id, ["mask"] = mask });
                int inX = (int)(plain.Width * 0.27), inY = (int)(plain.Height * 0.29), outX = (int)(plain.Width * 0.05), outY = (int)(plain.Height * 0.08);
                using (SKBitmap m = G70Frame(s, 1000, "mask_dikdortgen"))
                {
                    Check("G70 maskenin DIŞINDAKİ piksel efektsiz kareyle AYNI", m.GetPixel(outX, outY) == plain.GetPixel(outX, outY), m.GetPixel(outX, outY) + " / " + plain.GetPixel(outX, outY));
                    Check("G70 maskenin İÇİNDEKİ (merkezden uzak) piksel FARKLI", m.GetPixel(inX, inY) != plain.GetPixel(inX, inY), m.GetPixel(inX, inY).ToString());
                }
                mask["invert"] = true;
                G70Run(s, "setMask", new JObject { ["id"] = id, ["mask"] = mask });
                using (SKBitmap m = G70Frame(s, 1000, "mask_ters"))
                {
                    Check("G70 Ters: DIŞTAKİ piksel FARKLI", m.GetPixel(outX, outY) != plain.GetPixel(outX, outY));
                    Check("G70 Ters: İÇTEKİ piksel efektsiz kareyle AYNI", m.GetPixel(inX, inY) == plain.GetPixel(inX, inY));
                }
                // maske anahtarı: kutu zamanla taşınır
                mask["invert"] = false;
                G70Run(s, "setMask", new JObject { ["id"] = id, ["mask"] = mask });
                G70Run(s, "setKeyframe", new JObject { ["id"] = id, ["path"] = "mask.x", ["tMs"] = 0, ["v"] = 0.5 });
                G70Run(s, "setKeyframe", new JObject { ["id"] = id, ["path"] = "mask.x", ["tMs"] = 2000, ["v"] = 2.0 });
                using (SKBitmap m = G70Frame(s, 2000, "mask_tasindi"))
                using (SKBitmap p2 = G70PlainAt(s, id, 2000))
                    Check("G70 mask.x anahtarı: 2000 ms'de kutu kare dışında → eski iç piksel efektsiz", m.GetPixel(inX, inY) == p2.GetPixel(inX, inY));
            }
        }

        private static SKBitmap G70PlainAt(EditorSession source, string removeId, long atMs)
        {
            var copy = new EditorSession(ProjectDocument.Parse(source.Document.ToJson()).Document, G65Effects, () => _now, 42);
            G70Run(copy, "removeItem", new JObject { ["id"] = removeId });
            return G70Frame(copy, atMs, "mask_efektsiz_" + atMs);
        }

        // ---------------------------------------------------------------- D) sona kadar, E) klip efekti

        private static void G70_UntilEndAndClip()
        {
            Section("G70-D 'Sona kadar' ve G70-E klip efekti");
            EditorSession s = G70Video(8);
            long last = 7900;
            byte[] plain = G70Bytes(s, last, "sona_efektsiz");
            string id = G70Run(s, "addEffect", new JObject { ["effect"] = "vignette", ["startMs"] = 0 }).CreatedIds[0];
            Check("bilerek-boz: varsayılan süreli vinyet son karede ETKİSİZ", G70Bytes(s, last, "sona_kisa").SequenceEqual(plain));
            G70Run(s, "setItem", new JObject { ["id"] = id, ["untilEnd"] = true });
            EffectItem item = s.Document.FindItem(id);
            Check("G70 setItem untilEnd → belgede untilEnd:true, toplam süre = proje süresi", item.UntilEnd && item.Envelope.TotalMs == 8000 && s.Document.ToJson().Contains("\"untilEnd\""), item.Envelope.TotalMs.ToString());
            Check("G70 'Sona kadar' açıkken vinyet son karede de aktif (render farklı)", !G70Bytes(s, last, "sona_acik").SequenceEqual(plain));
            G70Run(s, "setItem", new JObject { ["id"] = id, ["untilEnd"] = false });
            G70Run(s, "setItem", new JObject { ["id"] = id, ["durationMs"] = 1500 });
            Check("G70 kapatıp süre 1500 → toplam 1500, son karede yine etkisiz", s.Document.FindItem(id).Envelope.TotalMs == 1500 && G70Bytes(s, last, "sona_1500").SequenceEqual(plain));
            s.Undo();
            s.Undo();
            Check("G70 geri al: 'Sona kadar' geri geldi", s.Document.FindItem(id).UntilEnd);

            EditorSession c = G69SessionlessClip();
            string clip = c.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            string fx = G70Run(c, "addEffect", new JObject { ["effect"] = "vignette", ["startMs"] = 0, ["clip"] = clip }).CreatedIds[0];
            Check("G70-E addEffect clip → efekt KLİBİN zincirinde (effects izinde değil)", c.Document.FindClip(clip).Effects.Any(e => e.Id == fx) && !c.Document.Tracks.SelectMany(t => t.Items).Any(e => e.Id == fx));
            long origin = c.Document.OriginOf(c.Document.FindItem(fx));
            G70Run(c, "moveClip", new JObject { ["id"] = clip, ["startMs"] = 3000 });
            Check("G70-E klip taşınınca efekt de taşınır (başlangıcı " + origin + " → " + c.Document.OriginOf(c.Document.FindItem(fx)) + ")", origin == 0 && c.Document.OriginOf(c.Document.FindItem(fx)) == 3000);
        }

        private static EditorSession G69SessionlessClip()
        {
            EditorSession s = G65Videoless("16:9", 10000, 320, 180);
            G70Run(s, "addMedia", new JObject { ["path"] = Path.Combine(_g65Dir, "g.png"), ["kind"] = "image", ["width"] = 320, ["height"] = 180 });
            G70Run(s, "addClip", new JObject { ["media"] = s.Document.MediaPool.Last().Id, ["startMs"] = 0, ["durationMs"] = 4000 });
            return s;
        }

        // ---------------------------------------------------------------- F) modülatör alt ayarları

        private static void G70_Modulators()
        {
            Section("G70-F modülatör alt ayarları (arayüzün gönderdiği komut biçimi)");
            EditorSession s = NewSession();
            string id = G70Run(s, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 0 }).CreatedIds[0];
            G70Run(s, "setModulator", new JObject { ["id"] = id, ["target"] = "intensity", ["source"] = "lfo", ["amount"] = 0.5, ["lfo"] = new JObject { ["hz"] = 2, ["shape"] = "square", ["phase"] = 0.25 } });
            ModulatorSpecAssert(s, id);
            G70Run(s, "setModulator", new JObject { ["id"] = id, ["target"] = "mix", ["source"] = "noise", ["amount"] = 0.2, ["noise"] = new JObject { ["hz"] = 3, ["seed"] = 77 } });
            G70Run(s, "setModulator", new JObject { ["id"] = id, ["target"] = "params.amplitude", ["source"] = "beat", ["amount"] = 10, ["beat"] = new JObject { ["every"] = 4, ["accentsOnly"] = true, ["useStrength"] = true, ["curve"] = "linear" } });
            Check("G70 gürültü tohumu 77; vuruş every 4 / yalnız vurgu / şiddet / eğri linear belgede",
                s.Document.FindItem(id).Modulators.First(m => m.Target == "mix").NoiseSeed == 77
                && s.Document.FindItem(id).Modulators.Where(m => m.Target == "params.amplitude").All(m => m.Every == 4 && m.AccentsOnly && m.UseStrength && m.Curve == "linear"));
            G70Run(s, "clearModulators", new JObject { ["id"] = id });
            bool cleared = s.Document.FindItem(id).Modulators.Count == 0;
            s.Undo();
            Check("G70 clearModulators hepsini kaldırır; TEK geri al üçünü de geri getirir", cleared && s.Document.FindItem(id).Modulators.Count == 3);
            ExpectError(s, "bilerek-boz: vuruş every 3 → hata + geçerli değerler", "setModulator",
                "{\"id\":\"" + id + "\",\"target\":\"intensity\",\"source\":\"beat\",\"amount\":1,\"beat\":{\"every\":3}}", "INVALID_VALUE", "4");
        }

        private static void ModulatorSpecAssert(EditorSession s, string id)
        {
            var m = s.Document.FindItem(id).Modulators.First();
            Check("G70 LFO şekli kare, evre 0,25 belgede", m.Source == "lfo" && m.LfoShape == "square" && m.LfoPhase == 0.25 && m.LfoHz == 2);
        }
    }
}
