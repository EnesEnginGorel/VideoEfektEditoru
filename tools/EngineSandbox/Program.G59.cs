using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Gizmo;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G59: üretici katman — addGenerator / setGenerator / bölme / çoğaltma / silme + geri al, üretici öğesi komutları, JSON (eski projeler bayt bayt),
    // describe, lint GENERATOR_HIDES_BELOW. Her grupta en az bir "bilerek-boz:" kontrolü vardır.
    internal static partial class Program
    {
        private static void T_G59()
        {
            G59_Add();
            G59_SetGenerator();
            G59_ClipCommands();
            G59_ItemCommands();
            G59_Json();
            G59_DescribeLint();
            G59b_Gizmo();
        }

        // ---------------------------------------------------------------- G59-b: tuval tutamakları

        private static GizmoContext G59bContext(EditorSession s, long ms)
        {
            return new GizmoContext { Doc = s.Document, Effects = GeneratorEffectSource.Wrap(new BuiltInEffectSource()), CanvasW = 1920, CanvasH = 1080, Ms = ms, SnapPx = 0 };
        }

        private static bool G59bAt(PointD p, double x, double y) { return Math.Abs(p.X - x) < 0.5 && Math.Abs(p.Y - y) < 0.5; }

        private static void G59b_Gizmo()
        {
            Section("G59-b tutamaklar: üretici klip tuval boyutlu kutu; dönüşüm, kilit, gizli iz; üretici ışık kaynağı tutamağı klip kutusunda");
            ProjectDocument doc;
            var errors = new List<EngineError>();
            if (!ProjectDocument.TryCreateVideoless("16:9", null, null, "30", 8000, out doc, errors)) throw new InvalidOperationException(string.Join("; ", errors));
            EditorSession s = NewSession(doc);
            G59Run(s, "addGenerator", "{\"generator\":\"lensflare\",\"startMs\":1000,\"durationMs\":3000,\"params\":{\"sourceX\":0.25,\"sourceY\":0.5}}");
            GizmoSet full = GizmoGeometry.For(G59bContext(s, 1500), "cl_1");
            Check("dönüşümsüz üretici klip: kutu = tüm tuval", full != null && G59bAt(full.Outlines[0].Points[0], 0, 0) && G59bAt(full.Outlines[0].Points[2], 1920, 1080));
            G59Run(s, "setTransform", "{\"id\":\"cl_1\",\"x\":0.25,\"scale\":0.5}");
            GizmoSet box = GizmoGeometry.For(G59bContext(s, 1500), "cl_1");
            Check("x 0,25 + ölçek 0,5: kutu 0..960 × 270..810; taşı, 4 köşe ve döndürme tutamakları var",
                box != null && G59bAt(box.Outlines[0].Points[0], 0, 270) && G59bAt(box.Outlines[0].Points[2], 960, 810)
                && box.Handles.Count(h => h.Kind == HandleKind.ScaleCorner) == 4 && box.Handles.Any(h => h.Kind == HandleKind.Move) && box.Handles.Any(h => h.Kind == HandleKind.Rotate) && !box.Locked);
            GizmoSet point = GizmoGeometry.For(G59bContext(s, 1500), "fx_1");
            GizmoHandle source = point == null ? null : point.Handles.FirstOrDefault(h => h.Kind == HandleKind.EffectPoint);
            Check("üretici öğesinin nokta tutamağı klip kutusunda: (0,25 · 960, 270 + 0,5 · 540) = (240, 540)", source != null && G59bAt(source.Position, 240, 540) && !point.Locked,
                source == null ? "tutamak yok" : source.Position.X + "," + source.Position.Y);
            Check("önizleme tıkı üretici klibi seçer; kutunun dışı seçmez",
                GizmoGeometry.Pick(G59bContext(s, 1500), new PointD(400, 500), 0) == "cl_1" && GizmoGeometry.Pick(G59bContext(s, 1500), new PointD(1500, 500), 0) == null);
            Check("bilerek-boz: klip zamanı dışında klip tutamağı ve seçme yok", GizmoGeometry.For(G59bContext(s, 500), "cl_1") == null && GizmoGeometry.Pick(G59bContext(s, 500), new PointD(400, 500), 0) == null);

            GizmoContext ctx = G59bContext(s, 1500);
            GizmoDrag drag = GizmoDrag.Begin(ctx, point, source, source.Position);
            GizmoEdit edit = drag.Update(s.Document, new PointD(720, 405), GizmoModifiers.Alt);
            CommandResult moved = s.ExecuteGesture("g59b-p", edit.Commands);
            Check("nokta tutamağını kutunun (0,75, 0,25) noktasına sürüklemek sourceX/Y'yi yazar",
                moved.Ok && Math.Abs(G59Param(s, "fx_1", "sourceX") - 0.75) < 0.005 && Math.Abs(G59Param(s, "fx_1", "sourceY") - 0.25) < 0.005, G59Param(s, "fx_1", "sourceX") + "," + G59Param(s, "fx_1", "sourceY"));

            ctx = G59bContext(s, 1500);
            box = GizmoGeometry.For(ctx, "cl_1");
            GizmoHandle body = box.Handles.First(h => h.Kind == HandleKind.Move);
            drag = GizmoDrag.Begin(ctx, box, body, new PointD(480, 540));
            CommandResult pushed = s.ExecuteGesture("g59b-m", drag.Update(s.Document, new PointD(960, 540), GizmoModifiers.Alt).Commands);
            Check("gövdeyi sürüklemek klibi taşır (x 0,25 → 0,5)", pushed.Ok && Math.Abs(G59Clip(s, "cl_1").Transform.X - 0.5) < 1e-6, G59Clip(s, "cl_1").Transform.X + "");

            Track track;
            s.Document.FindClip("cl_1", out track);
            G59Run(s, "setTrack", "{\"id\":\"" + track.Id + "\",\"locked\":true}");
            GizmoSet lockedClip = GizmoGeometry.For(G59bContext(s, 1500), "cl_1"), lockedItem = GizmoGeometry.For(G59bContext(s, 1500), "fx_1");
            Check("kilitli iz: klip ve üretici tutamak kümeleri kilitli (gri, sürüklenmez)", lockedClip != null && lockedClip.Locked && lockedItem != null && lockedItem.Locked);
            G59Run(s, "setTrack", "{\"id\":\"" + track.Id + "\",\"locked\":false,\"hidden\":true}");
            Check("gizli iz: klip ve üretici tutamağı yok, seçilemez",
                GizmoGeometry.For(G59bContext(s, 1500), "cl_1") == null && GizmoGeometry.For(G59bContext(s, 1500), "fx_1") == null && GizmoGeometry.Pick(G59bContext(s, 1500), new PointD(960, 540), 0) == null);
        }

        private static string G59Run(EditorSession s, string command, string argsJson)
        {
            CommandResult r = Run(s, command, argsJson);
            if (!r.Ok) throw new InvalidOperationException(command + ": " + string.Join("; ", r.Errors.Select(e => e.ToString())));
            return r.CreatedIds.Count > 0 ? r.CreatedIds[0] : null;
        }

        private static ClipItem G59Clip(EditorSession s, string id) { return s.Document.FindClip(id); }

        private static double G59Param(EditorSession s, string itemId, string name) { return (double)s.Document.FindItem(itemId).Params[name]; }

        private static EditorSession G59Empty()
        {
            ProjectDocument doc;
            var errors = new List<EngineError>();
            if (!ProjectDocument.TryCreateVideoless("9:16", null, null, "30", 10000, out doc, errors)) throw new InvalidOperationException(string.Join("; ", errors));
            return NewSession(doc);
        }

        // ---------------------------------------------------------------- addGenerator

        private static void G59_Add()
        {
            Section("G59 addGenerator: varsayılanlar, iz seçimi, karışım, hatalar, takma ad");
            EditorSession s = G59Empty();
            CommandResult r = Run(s, "addGenerator", "{\"generator\":\"gradient\"}");
            Check("addGenerator gradient başarılı; createdIds = [cl_1, fx_1]", r.Ok && r.CreatedIds.SequenceEqual(new[] { "cl_1", "fx_1" }), string.Join(",", r.CreatedIds) + string.Join(";", r.Errors));
            ClipItem c = G59Clip(s, "cl_1");
            Check("klip: medya yok, üretici fx_1 gradient, 0–5000 ms, görüntü klibi gibi süreli, normal karışım",
                c != null && c.Media == null && c.IsGenerator && c.IsImage && c.Generator.Id == "fx_1" && c.Generator.Effect == "gradient" && c.StartMs == 0 && c.DurationMs == 5000 && c.Blend == "normal" && c.Transform != null);
            Check("üretici öğesi: tüm parametreler dolu, zarf bellekte klip süresi (tam güç)", c.Generator.Params.Count == GeneratorLibrary.Resolve("gradient").Params.Count && c.Generator.Envelope.TotalMs == 5000);
            Check("videosuz projede yeni video izi açıldı", s.Document.Tracks.Count(t => t.Kind == ProjectDocument.VideoKind) == 1);
            Check("bellekte FindItem/FindAnimatable/AllEffectItems üretici öğesini buluyor; ListOf listesi yok",
                s.Document.FindItem("fx_1") == c.Generator && s.Document.FindAnimatable("fx_1") == c.Generator && s.Document.AllEffectItems().Contains(c.Generator)
                && s.Document.FindGeneratorClip("fx_1") == c && !s.Document.AllItems().Contains(c.Generator));

            CommandResult fl = Run(s, "addGenerator", "{\"generator\":\"lensflare\",\"startMs\":0,\"params\":{\"look\":\"Anamorfik mavi\",\"sourceX\":0.7},\"seed\":5}");
            ClipItem f = G59Clip(s, "cl_2");
            Check("lensflare: karışım üreticiden screen; seçim adıyla (look=2), tohum 5", fl.Ok && f.Blend == "screen" && (int)f.Generator.Params["look"] == 2 && f.Generator.Seed == 5, string.Join(";", fl.Errors));
            Check("dolu aralıkta ÜSTTE yeni iz açıldı (G65 kuralı)", s.Document.Tracks.Count(t => t.Kind == ProjectDocument.VideoKind) == 2 && fl.Warnings.Any(w => w.Contains("Yeni iz")));
            G59Run(s, "addGenerator", "{\"generator\":\"solid\",\"startMs\":6000,\"durationMs\":1000,\"blend\":\"multiply\"}");
            Track top = s.Document.Tracks.Last(t => t.Kind == ProjectDocument.VideoKind);
            Check("boş aralıkta MEVCUT en üst video izi kullanıldı; verilen blend yazıldı", top.Clips.Count == 2 && G59Clip(s, "cl_3").Blend == "multiply");
            long rev = s.Revision;
            s.Undo();
            Check("addGenerator TEK geri al adımı; yinele geri getirir", G59Clip(s, "cl_3") == null && s.Redo() && G59Clip(s, "cl_3") != null && s.Revision == rev + 2);

            // Batch + as
            var batch = JArray.Parse("[{\"command\":\"addGenerator\",\"as\":\"g\",\"args\":{\"generator\":\"noise\",\"startMs\":8000,\"durationMs\":1500}},"
                + "{\"command\":\"addEffect\",\"args\":{\"effect\":\"pixelate\",\"clip\":\"$g\",\"startMs\":0}},{\"command\":\"setClip\",\"args\":{\"id\":\"$g\",\"blend\":\"add\"}}]");
            CommandResult b = s.ExecuteBatch(batch);
            string gid = b.Ok ? b.CreatedIds[0] : null;
            Check("Batch'te as: klip kimliği → klip efekti ve karışım aynı Batch'te", b.Ok && G59Clip(s, gid).Effects.Count == 1 && G59Clip(s, gid).Blend == "add", string.Join(";", b.Errors));

            ExpectError(s, "bilerek-boz: bilinmeyen üretici → UNKNOWN_EFFECT + 'bunu mu demek istediniz'", "addGenerator", "{\"generator\":\"gradiant\",\"startMs\":20000}", "UNKNOWN_EFFECT", "gradient");
            CommandResult unknown = Run(s, "addGenerator", "{\"generator\":\"zzz\",\"startMs\":20000}");
            Check("bilerek-boz: hiç benzemeyen kod → geçerli üreticilerin listesi", !unknown.Ok && unknown.Errors[0].Message.Contains("gradient, meshgrad, pattern, noise, plasma, aurora, lensflare, solid"), unknown.Errors.FirstOrDefault()?.Message);
            ExpectError(s, "bilerek-boz: efekt kodu üretici değildir", "addGenerator", "{\"generator\":\"shake\",\"startMs\":20000}", "UNKNOWN_EFFECT", "geçerli üreticiler");
            ExpectError(s, "bilerek-boz: parametre aralık dışı", "addGenerator", "{\"generator\":\"noise\",\"startMs\":20000,\"params\":{\"octaves\":9}}", "OUT_OF_RANGE", "1..4");
            ExpectError(s, "bilerek-boz: bilinmeyen parametre", "addGenerator", "{\"generator\":\"noise\",\"startMs\":20000,\"params\":{\"octave\":2}}", "UNKNOWN_PARAM", "octaves");
            ExpectError(s, "bilerek-boz: üst üste binen iz verilirse OVERLAP", "addGenerator", "{\"generator\":\"solid\",\"track\":\"" + top.Id + "\",\"startMs\":6200}", "OVERLAP", "boş yer");
            ExpectError(s, "bilerek-boz: effects izine üretici konamaz", "addGenerator", "{\"generator\":\"solid\",\"track\":\"trk_1\",\"startMs\":20000}", "INVALID_VALUE", "video");
            ExpectError(s, "bilerek-boz: üretici efekt olarak eklenemez (addEffect) → addGenerator önerilir", "addEffect", "{\"effect\":\"gradient\",\"startMs\":0}", "INVALID_VALUE", "addGenerator");
            ExpectError(s, "bilerek-boz: placeOnBeats üretici kodu kabul etmez", "placeOnBeats", "{\"effect\":\"plasma\"}", "INVALID_VALUE", "addGenerator");
            ExpectError(s, "bilerek-boz: boş media ile addClip (üretici kopyası) → anlaşılır hata", "addClip", "{\"media\":\"\",\"startMs\":20000,\"durationMs\":1000}", "INVALID_VALUE", "addGenerator");

            // kullanıcı üreticisi (user/<kod>)
            DescriptorResult user = EffectDescriptor.Parse("/*{\"schemaVersion\":1,\"kind\":\"generator\",\"code\":\"benim\",\"name\":\"Benim\",\"category\":\"Üretici\",\"description\":\"d\",\"blend\":\"screen\"}*/\n"
                + "uniform float level; // @min 0 @max 1 @default 0.5\nhalf4 main(float2 p) { return half4(half3(level), 1.0); }\n");
            var us = new EditorSession(s.Snapshot(), new CompositeEffectSource(new BuiltInEffectSource(), new UserEffectSource(new[] { user.Descriptor })));
            CommandResult ur = us.Execute("addGenerator", new JObject { ["generator"] = "user/benim", ["startMs"] = 30000 });
            Check("kullanıcı üreticisi (user/benim) eklenir, karışımı dosyasından (screen); listede görünür",
                ur.Ok && us.Document.FindClip(ur.CreatedIds[0]).Blend == "screen" && GeneratorLibrary.AllCodes(new UserEffectSource(new[] { user.Descriptor })).Contains("user/benim"), string.Join(";", ur.Errors));
            CommandResult uf = us.Execute("addEffect", new JObject { ["effect"] = "user/benim", ["startMs"] = 0 });
            Check("bilerek-boz: kullanıcı üreticisi de efekt olarak eklenemez", !uf.Ok && uf.Errors[0].Hint.Contains("addGenerator"));
        }

        // ---------------------------------------------------------------- setGenerator

        private static void G59_SetGenerator()
        {
            Section("G59 setGenerator: aynı adlı parametreler korunur, uymayanlar raporlanır");
            EditorSession s = G59Empty();
            G59Run(s, "addGenerator", "{\"generator\":\"pattern\",\"params\":{\"kind\":\"Dama\",\"colorA\":\"#112233\",\"colorB\":\"#445566\",\"scale\":200,\"speed\":-100},\"seed\":77}");
            G59Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.scale\",\"tMs\":0,\"v\":200}");
            G59Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.angleDeg\",\"tMs\":0,\"v\":10}");
            G59Run(s, "setItem", "{\"id\":\"fx_1\",\"label\":\"zemin\",\"mix\":0.8}");
            CommandResult r = Run(s, "setGenerator", "{\"clip\":\"cl_1\",\"generator\":\"noise\"}");
            ClipItem c = G59Clip(s, "cl_1");
            Check("setGenerator: tür değişti, öğe kimliği/tohum/etiket/karışım yüzdesi aynı", r.Ok && c.Generator.Effect == "noise" && c.Generator.Id == "fx_1" && c.Generator.Seed == 77 && c.Generator.Label == "zemin" && c.Generator.Mix == 0.8, string.Join(";", r.Errors));
            Check("aynı adlı uyumlu parametreler korundu (colorA, colorB, scale + keyframe'i)",
                (string)c.Generator.Params["colorA"] == "#112233" && (string)c.Generator.Params["colorB"] == "#445566" && G59Param(s, "fx_1", "scale") == 200 && c.Generator.Animations.ContainsKey("params.scale"));
            Check("uymayanlar varsayılana döndü ve uyarıda sayıldı (kind 'Dama', speed -100, angleDeg)",
                G59Param(s, "fx_1", "kind") == 0 && G59Param(s, "fx_1", "speed") == GeneratorLibrary.Resolve("noise").Params.First(p => p.Name == "speed").Default
                && !c.Generator.Animations.ContainsKey("params.angleDeg") && r.Warnings.Any(w => w.Contains("kind") && w.Contains("speed") && w.Contains("angleDeg") && !w.Contains("colorA")),
                string.Join(" | ", r.Warnings));
            Check("belge bu hâliyle okunur (JSON gidiş-dönüş)", ProjectDocument.Parse(s.Document.ToJson()).Success);
            s.Undo();
            Check("geri al: eski üretici ve keyframe'leri tam döner", G59Clip(s, "cl_1").Generator.Effect == "pattern" && G59Clip(s, "cl_1").Generator.Animations.ContainsKey("params.angleDeg"));
            G59Run(s, "setGenerator", "{\"clip\":\"cl_1\",\"generator\":\"aurora\"}");
            Check("karışım eski varsayılandaysa yeni varsayılana geçer (normal → screen)", G59Clip(s, "cl_1").Blend == "screen");
            G59Run(s, "setClip", "{\"id\":\"cl_1\",\"blend\":\"multiply\"}");
            G59Run(s, "setGenerator", "{\"clip\":\"cl_1\",\"generator\":\"solid\"}");
            Check("kullanıcının seçtiği karışım korunur", G59Clip(s, "cl_1").Blend == "multiply");
            EditorSession fresh = G59Empty();
            G59Run(fresh, "addGenerator", "{\"generator\":\"gradient\"}");
            CommandResult quiet = Run(fresh, "setGenerator", "{\"clip\":\"cl_1\",\"generator\":\"solid\"}");
            Check("hiç dokunulmamış (varsayılan) ayarlar uyarıya yazılmaz", quiet.Ok && !quiet.Warnings.Any(w => w.Contains("varsayılana döndü")), string.Join(" | ", quiet.Warnings));
            long rev = s.Revision;
            CommandResult same = Run(s, "setGenerator", "{\"clip\":\"cl_1\",\"generator\":\"solid\"}");
            Check("aynı üreticiye değiştirmek geri al adımı açmaz", same.Ok && s.Revision == rev);
            ExpectError(s, "bilerek-boz: bilinmeyen üretici", "setGenerator", "{\"clip\":\"cl_1\",\"generator\":\"plazma\"}", "UNKNOWN_EFFECT", "plasma");
            ExpectError(s, "bilerek-boz: olmayan klip", "setGenerator", "{\"clip\":\"cl_9\",\"generator\":\"solid\"}", "NOT_FOUND", null);
            G59Run(s, "addMedia", "{\"path\":\"C:/yok/f.png\",\"width\":10,\"height\":10}");
            string img = G59Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":20000}");
            ExpectError(s, "bilerek-boz: medya klibine setGenerator olmaz", "setGenerator", "{\"clip\":\"" + img + "\",\"generator\":\"solid\"}", "NOT_FOUND", "addGenerator");
        }

        // ---------------------------------------------------------------- klip komutları

        private static void G59_ClipCommands()
        {
            Section("G59 klip komutları: böl (derin kopya), kırp, taşı, çoğalt, sil, geri al / yinele");
            EditorSession s = G59Empty();
            G59Run(s, "addGenerator", "{\"generator\":\"gradient\",\"durationMs\":6000,\"seed\":3}");
            G59Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.angleDeg\",\"tMs\":0,\"v\":0,\"ease\":\"linear\"}");
            G59Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.angleDeg\",\"tMs\":6000,\"v\":120}");
            G59Run(s, "setModulator", "{\"id\":\"fx_1\",\"target\":\"intensity\",\"source\":\"lfo\",\"amount\":0.2,\"lfo\":{\"hz\":1}}");
            G59Run(s, "addEffect", "{\"effect\":\"pixelate\",\"clip\":\"cl_1\",\"startMs\":0}");
            string before = s.Document.ToJson();
            CommandResult r = Run(s, "splitAt", "{\"id\":\"cl_1\",\"atMs\":2000}");
            ClipItem left = G59Clip(s, "cl_1"), right = r.Ok ? G59Clip(s, r.CreatedIds[0]) : null;
            Check("splitAt: sol 0–2000, sağ 2000–6000, ikisi de üretici", r.Ok && left.DurationMs == 2000 && right.StartMs == 2000 && right.DurationMs == 4000 && right.IsGenerator && right.Media == null, string.Join(";", r.Errors));
            Check("sağ parçanın üretici öğesi YENİ kimlik (createdIds'te) ve ayrı nesne", right.Generator.Id != left.Generator.Id && r.CreatedIds.Contains(right.Generator.Id) && !ReferenceEquals(right.Generator, left.Generator) && !ReferenceEquals(right.Generator.Params, left.Generator.Params));
            List<Keyframe> lk = left.Generator.Animations["params.angleDeg"], rk = right.Generator.Animations["params.angleDeg"];
            Check("keyframe'ler kesimde ayrıldı (sol sonu = sağ başı = 40)", Math.Abs(lk.Last().V - 40) < 0.01 && Math.Abs(rk.First().V - 40) < 0.01 && rk.First().TMs == 0 && Math.Abs(rk.Last().V - 120) < 0.01, string.Join(",", lk.Select(k => k.TMs + "=" + k.V)) + " | " + string.Join(",", rk.Select(k => k.TMs + "=" + k.V)));
            Check("modülatör iki parçada da, zarflar parça süresi kadar", left.Generator.Modulators.Count == 1 && right.Generator.Modulators.Count == 1 && left.Generator.Envelope.TotalMs == 2000 && right.Generator.Envelope.TotalMs == 4000);
            G59Run(s, "setParam", "{\"id\":\"" + right.Generator.Id + "\",\"name\":\"color1\",\"value\":\"#00FF00\"}");
            Check("derin kopya: sağın rengini değiştirmek solu değiştirmez", (string)G59Clip(s, "cl_1").Generator.Params["color1"] != "#00FF00");
            string split = s.Document.ToJson();
            s.Undo(); s.Undo();
            Check("geri al ×2 → bölme öncesi belge bayt bayt aynı", s.Document.ToJson() == before);
            s.Redo(); s.Redo();
            Check("yinele ×2 → bölünmüş belge bayt bayt aynı", s.Document.ToJson() == split);

            G59Run(s, "trimClip", "{\"id\":\"cl_1\",\"durationMs\":1500}");
            Check("trimClip durationMs: süre ve zarf güncellendi", G59Clip(s, "cl_1").DurationMs == 1500 && G59Clip(s, "cl_1").Generator.Envelope.TotalMs == 1500);
            string t2 = G59Run(s, "addTrack", "{\"kind\":\"video\"}");
            CommandResult mv = Run(s, "moveClip", "{\"id\":\"cl_1\",\"startMs\":700,\"track\":\"" + t2 + "\"}");
            Track tr;
            s.Document.FindClip("cl_1", out tr);
            Check("moveClip başka video izine (medyasız klip çökmeden)", mv.Ok && tr.Id == t2 && G59Clip(s, "cl_1").StartMs == 700, string.Join(";", mv.Errors));
            G59Run(s, "addTrack", "{\"kind\":\"audio\"}");
            string audio = s.Document.Tracks.Last(t => t.Kind == ProjectDocument.AudioKind).Id;
            ExpectError(s, "bilerek-boz: üretici klibi ses izine taşınamaz", "moveClip", "{\"id\":\"cl_1\",\"startMs\":0,\"track\":\"" + audio + "\"}", "INVALID_VALUE", "trk_");
            G59Run(s, "setTransform", "{\"id\":\"cl_1\",\"scale\":0.5,\"x\":0.2}");
            G59Run(s, "fitClip", "{\"id\":\"cl_1\",\"mode\":\"fill\"}");
            Check("fitClip üretici klibinde: ortalı, ölçek 1", G59Clip(s, "cl_1").Transform.Scale == 1.0 && G59Clip(s, "cl_1").Transform.X == 0.5);
            G59Run(s, "setMask", "{\"id\":\"cl_1\",\"mask\":{\"shape\":\"ellipse\",\"w\":0.5,\"h\":0.5}}");
            Check("maske klibe konur", G59Clip(s, "cl_1").Mask != null);
            ExpectError(s, "bilerek-boz: üretici klibinde hız yok", "setClip", "{\"id\":\"cl_1\",\"speed\":2}", "INVALID_VALUE", "fx_1");
            ExpectError(s, "bilerek-boz: setParam klip kimliğiyle → öğe kimliği önerilir", "setParam", "{\"id\":\"cl_1\",\"name\":\"spread\",\"value\":1}", "NOT_FOUND", "fx_1");

            // çoğaltma: addGenerator ile (parametre + tohum kopyalanır), bağımsız
            ClipItem src = G59Clip(s, "cl_1");
            CommandResult dup = s.Execute("addGenerator", new JObject { ["generator"] = src.Generator.Effect, ["params"] = src.Generator.Params.DeepClone(), ["seed"] = src.Generator.Seed, ["blend"] = src.Blend, ["startMs"] = 9000, ["durationMs"] = src.DurationMs.Value });
            ClipItem copy = dup.Ok ? G59Clip(s, dup.CreatedIds[0]) : null;
            Check("çoğaltma (addGenerator): aynı parametre ve tohum, yeni kimlikler", dup.Ok && copy.Generator.Id != src.Generator.Id && JToken.DeepEquals(copy.Generator.Params, G59Clip(s, "cl_1").Generator.Params) && copy.Generator.Seed == 3);

            // silme
            ExpectError(s, "bilerek-boz: üretici öğesi tek başına silinemez → klip önerilir", "removeItem", "{\"id\":\"fx_1\"}", "INVALID_VALUE", "cl_1");
            ExpectError(s, "bilerek-boz: üretici öğesine moveItem olmaz", "moveItem", "{\"id\":\"fx_1\",\"toIndex\":0}", "INVALID_VALUE", null);
            ExpectError(s, "bilerek-boz: üretici öğesine maske olmaz", "setMask", "{\"id\":\"fx_1\",\"mask\":null}", "INVALID_VALUE", "cl_1");
            ExpectError(s, "bilerek-boz: üretici öğesi gruplanamaz", "groupItems", "{\"ids\":[\"fx_1\"]}", "INVALID_VALUE", "cl_1");
            string full = s.Document.ToJson();
            G59Run(s, "removeItem", "{\"id\":\"cl_1\"}");
            Check("removeItem klip: klip ve üretici öğesi gitti", G59Clip(s, "cl_1") == null && s.Document.FindItem("fx_1") == null);
            s.Undo();
            Check("sil → geri al bayt bayt aynı", s.Document.ToJson() == full);

            // videosuz projeye video eklemek: video kendi izine girer, üretici durur
            EditorSession v = G59Empty();
            G59Run(v, "addGenerator", "{\"generator\":\"lensflare\"}");
            G59Run(v, "setMedia", "{\"path\":\"C:/yok/k.mp4\",\"fps\":\"30/1\",\"durationMs\":4000,\"width\":1280,\"height\":720}");
            List<Track> vids = v.Document.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).ToList();
            Check("ışık katmanı varken setMedia: video yeni izde ve ALTTA", vids.Count == 2 && vids[0].Clips[0].Media != null && vids[1].Clips[0].IsGenerator);
            EditorSession v2 = G59Empty();
            G59Run(v2, "addGenerator", "{\"generator\":\"gradient\"}");
            G59Run(v2, "setMedia", "{\"path\":\"C:/yok/k.mp4\",\"fps\":\"30/1\",\"durationMs\":4000,\"width\":1280,\"height\":720}");
            vids = v2.Document.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).ToList();
            Check("arka plan üreticisi varken setMedia: video yeni izde ve ÜSTTE", vids.Count == 2 && vids[0].Clips[0].IsGenerator && vids[1].Clips[0].Media != null);
        }

        // ---------------------------------------------------------------- üretici öğesi komutları

        private static void G59_ItemCommands()
        {
            Section("G59 üretici öğesi: setParam, keyframe, modülatör, stil, zar, setItem, kilit");
            EditorSession s = G59Empty();
            G59Run(s, "addGenerator", "{\"generator\":\"pattern\",\"startMs\":1000,\"seed\":9}");
            G59Run(s, "setParam", "{\"id\":\"fx_1\",\"name\":\"kind\",\"value\":\"Altıgen\"}");
            Check("setParam üretici öğesini bulur (seçim adıyla)", G59Param(s, "fx_1", "kind") == 4);
            G59Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.scale\",\"tMs\":0,\"v\":60}");
            G59Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.scale\",\"tMs\":1000,\"v\":180}");
            Check("setKeyframe üretici öğesine; saat klibin başında 0 (OriginOf = 1000)", s.Document.FindItem("fx_1").Animations["params.scale"].Count == 2 && s.Document.OriginOf(s.Document.FindItem("fx_1")) == 1000);
            ExpectError(s, "bilerek-boz: keyframe aralık dışı", "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.scale\",\"tMs\":0,\"v\":9000}", "OUT_OF_RANGE", "600");
            G59Run(s, "moveKeyframe", "{\"id\":\"fx_1\",\"fromMs\":1000,\"toMs\":800}");
            G59Run(s, "removeKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.scale\",\"tMs\":800}");
            G59Run(s, "clearKeyframes", "{\"id\":\"fx_1\",\"path\":\"params.scale\"}");
            Check("moveKeyframe / removeKeyframe / clearKeyframes çalışır", !s.Document.FindItem("fx_1").Animations.ContainsKey("params.scale"));
            G59Run(s, "setModulator", "{\"id\":\"fx_1\",\"target\":\"params.thickness\",\"source\":\"noise\",\"amount\":0.2,\"noise\":{\"hz\":3}}");
            Check("setModulator üretici parametresine bağlanır", s.Document.FindItem("fx_1").Modulators.Count == 1);
            G59Run(s, "removeModulator", "{\"id\":\"fx_1\",\"target\":\"params.thickness\"}");
            G59Run(s, "applyStyle", "{\"id\":\"fx_1\",\"style\":\"Güneş patlaması\"}");
            Check("applyStyle üretici stilini uygular", G59Param(s, "fx_1", "kind") == 7);
            int seed = s.Document.FindItem("fx_1").Seed;
            G59Run(s, "randomizeParams", "{\"id\":\"fx_1\",\"seed\":123}");
            Check("randomizeParams tohumu ve zar parametrelerini değiştirir", s.Document.FindItem("fx_1").Seed != seed);
            G59Run(s, "setItem", "{\"id\":\"fx_1\",\"seed\":4,\"intensity\":0.5,\"mix\":0.4}");
            Check("setItem: tohum, güç, karışım yüzdesi yazılır", s.Document.FindItem("fx_1").Seed == 4 && s.Document.FindItem("fx_1").Mix == 0.4);
            long rev = s.Revision;
            string json = s.Document.ToJson();
            CommandResult env = Run(s, "setItem", "{\"id\":\"fx_1\",\"envelope\":{\"attackMs\":100,\"holdMs\":0,\"decayMs\":100}}");
            Check("setItem zarf: yok sayılır (uyarı), belge ve geri al geçmişi değişmez", env.Ok && env.Warnings.Any(w => w.Contains("zarfı yoktur")) && s.Revision == rev && s.Document.ToJson() == json, string.Join(";", env.Errors));
            ExpectError(s, "bilerek-boz: üretici öğesinin startMs'i yok", "setItem", "{\"id\":\"fx_1\",\"startMs\":500}", "INVALID_VALUE", "cl_1");
            ExpectError(s, "bilerek-boz: üretici öğesinin karışım modu yok", "setItem", "{\"id\":\"fx_1\",\"blend\":\"add\"}", "INVALID_VALUE", "setClip");
            Track track;
            s.Document.FindClip("cl_1", out track);
            G59Run(s, "setTrack", "{\"id\":\"" + track.Id + "\",\"locked\":true}");
            ExpectError(s, "bilerek-boz: kilitli izdeki üretici öğesi değiştirilemez", "setParam", "{\"id\":\"fx_1\",\"name\":\"scale\",\"value\":50}", "TRACK_LOCKED", "setTrack");
            ExpectError(s, "bilerek-boz: kilitli izde setGenerator de reddedilir", "setGenerator", "{\"clip\":\"cl_1\",\"generator\":\"solid\"}", "TRACK_LOCKED", "setTrack");

            // tutamak (nokta) geometrisi: üretici öğesi seçilince merkez tutamağı klibin zamanında
            EditorSession g = G59Empty();
            G59Run(g, "addGenerator", "{\"generator\":\"lensflare\",\"params\":{\"sourceX\":0.25,\"sourceY\":0.75}}");
            var ctx = new GizmoContext { Doc = g.Document, Effects = GeneratorEffectSource.Wrap(new BuiltInEffectSource()), CanvasW = 1080, CanvasH = 1920, Ms = 100, CanvasPerViewPx = 1 };
            GizmoSet set = GizmoGeometry.For(ctx, "fx_1");
            GizmoHandle point = set == null ? null : set.Handles.FirstOrDefault(h => h.Kind == HandleKind.EffectPoint);
            Check("lensflare kaynak tutamağı tuvalde (270, 1440)", point != null && Math.Abs(point.Position.X - 270) < 1 && Math.Abs(point.Position.Y - 1440) < 1);
            Check("GeneratorEffectSource: tanımı çözer ama kod listesine EKLEMEZ", GeneratorEffectSource.Wrap(new BuiltInEffectSource()).Resolve("gradient") != null
                && !GeneratorEffectSource.Wrap(new BuiltInEffectSource()).Codes.Contains("gradient") && new BuiltInEffectSource().Resolve("gradient") == null);
        }

        // ---------------------------------------------------------------- JSON

        // HEAD (G59 öncesi) motorunun yazdığı bir proje (video, foto, ses, geçiş, efekt, maske, keyframe, modülatör, grup, işaret, platform) — sıkıştırılmış.
        private const string G59LegacyCompact = @"{""schemaVersion"":2,""fps"":""30/1"",""canvas"":{""width"":1920,""height"":1080,""background"":""#000000"",""durationMs"":8000},""platform"":""youtube"",""media"":[{""id"":""md_1"",""kind"":""video"",""path"":""C:/yok/klip.mp4"",""durationMs"":6000,""width"":1920,""height"":1080,""hasAudio"":true},{""id"":""md_2"",""kind"":""image"",""path"":""C:/yok/foto.png"",""width"":800,""height"":600},{""id"":""md_3"",""kind"":""audio"",""path"":""C:/yok/muzik.mp3"",""durationMs"":7000}],""camera"":{""x"":0.5,""y"":0.5,""zoom"":1.1,""rotationDeg"":0,""shake"":{""amp"":0,""freq"":8,""seed"":1}},""tracks"":[{""id"":""trk_v2"",""kind"":""video"",""items"":[{""id"":""cl_1"",""media"":""md_1"",""startMs"":0,""inMs"":0,""outMs"":3000,""speed"":1,""transform"":{""x"":0.5,""y"":0.5,""scale"":{""keys"":[{""tMs"":500,""v"":1.2}]},""rotationDeg"":0,""flipH"":false,""flipV"":false,""opacity"":1,""crop"":{""l"":0,""t"":0,""r"":0,""b"":0}},""volume"":1,""fadeInMs"":0,""fadeOutMs"":0,""effects"":[{""id"":""fx_2"",""effect"":""flash"",""label"":null,""startMs"":100,""seed"":12,""intensity"":1,""mix"":1,""params"":{""strength"":0.85,""color"":""#FFF2C0"",""shape"":0,""cx"":0.5,""cy"":0.5},""envelope"":{""attackMs"":33,""holdMs"":0,""decayMs"":250,""curve"":""exp""},""sourcePackId"":null}],""mask"":null},{""id"":""cl_2"",""media"":""md_1"",""startMs"":3000,""inMs"":3000,""outMs"":4500,""speed"":1,""transform"":{""x"":0.5,""y"":0.5,""scale"":1,""rotationDeg"":0,""flipH"":false,""flipV"":false,""opacity"":1,""crop"":{""l"":0,""t"":0,""r"":0,""b"":0}},""volume"":1,""fadeInMs"":0,""fadeOutMs"":0,""effects"":[],""mask"":null},{""id"":""cl_5"",""media"":""md_1"",""startMs"":4500,""inMs"":4500,""outMs"":6000,""speed"":1,""transform"":{""x"":0.5,""y"":0.5,""scale"":1,""rotationDeg"":0,""flipH"":false,""flipV"":false,""opacity"":1,""crop"":{""l"":0,""t"":0,""r"":0,""b"":0}},""volume"":1,""fadeInMs"":0,""fadeOutMs"":0,""effects"":[],""mask"":null},{""id"":""cl_3"",""media"":""md_2"",""startMs"":6000,""durationMs"":1500,""transform"":{""x"":0.5,""y"":0.5,""scale"":1,""rotationDeg"":0,""flipH"":false,""flipV"":false,""opacity"":1,""crop"":{""l"":0,""t"":0,""r"":0,""b"":0}},""volume"":1,""fadeInMs"":100,""fadeOutMs"":0,""effects"":[],""mask"":{""shape"":""ellipse"",""x"":0.5,""y"":0.5,""w"":0.6,""h"":0.6,""feather"":0.1,""invert"":false},""blend"":""screen""}],""transitions"":[{""id"":""tr_1"",""transition"":""fade"",""fromClip"":""cl_1"",""toClip"":""cl_2"",""durationMs"":400,""params"":{},""align"":""center""}]},{""id"":""trk_1"",""kind"":""effects"",""items"":[{""id"":""fx_1"",""effect"":""shake"",""label"":null,""startMs"":500,""seed"":11,""intensity"":1,""mix"":1,""params"":{""amplitude"":{""keys"":[{""tMs"":0,""v"":10}]},""frequency"":14},""envelope"":{""attackMs"":40,""holdMs"":0,""decayMs"":300,""curve"":""exp""},""sourcePackId"":null,""modulators"":[{""target"":""intensity"",""source"":""lfo"",""amount"":0.3,""lfo"":{""hz"":2,""shape"":""sine"",""phase"":0}}]}]},{""id"":""trk_a3"",""kind"":""audio"",""items"":[{""id"":""cl_4"",""media"":""md_3"",""startMs"":0,""inMs"":0,""outMs"":7000,""speed"":1,""volume"":1,""fadeInMs"":0,""fadeOutMs"":0}]},{""id"":""trk_t4"",""kind"":""text"",""items"":[{""id"":""tx_1"",""text"":""Eski proje"",""startMs"":200,""durationMs"":2000,""transform"":{""x"":0.5,""y"":0.85,""scale"":1,""rotationDeg"":0,""opacity"":1},""style"":{}}]}],""groups"":[{""id"":""gr_1"",""label"":""giris"",""items"":[""cl_1"",""tx_1""],""sourcePackId"":null}],""markers"":[{""id"":""mk_1"",""atMs"":1000,""label"":""vurus""}],""idCounters"":{""fx"":2,""mk"":1,""md"":3,""cl"":5,""tx"":1,""gr"":1,""trk"":4,""tr"":1}}";

        /// <summary>HEAD motorunun aynı projeyi diske yazdığı metnin (satır sonu \n) SHA-256'sı.</summary>
        private const string G59LegacySha = "31caa703d7429d50ea2e8721fb789ad41b942e9327898c1b353c53ee8143bfe8";

        private static string G59Sha(string text)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n")))).Replace("-", "").ToLowerInvariant();
        }

        private static ProjectLoadResult G59Broken(string json, Action<JObject> change)
        {
            JObject o = JObject.Parse(json);
            change(o);
            return ProjectDocument.Parse(o.ToString());
        }

        private static void G59_Json()
        {
            Section("G59 JSON: üretici klip gidiş-dönüş, eski projeler, hatalar");
            ProjectLoadResult old = ProjectDocument.Parse(G59LegacyCompact);
            Check("eski proje (HEAD motorunun yazdığı) açılır ve BAYT BAYT aynı kaydedilir", old.Success && G59Sha(old.Document.ToJson()) == G59LegacySha,
                old.Success ? G59Sha(old.Document.ToJson()) : string.Join("; ", old.Errors));
            Check("eski projede 'generator' alanı yazılmaz", old.Success && !old.Document.ToJson().Contains("generator"));
            Check("bilerek-boz: tek harf değişse özet tutmaz", G59Sha(old.Document.ToJson().Replace("Eski proje", "Eski Proje")) != G59LegacySha);

            EditorSession s = G59Empty();
            G59Run(s, "addGenerator", "{\"generator\":\"gradient\",\"seed\":5}");
            string json = s.Document.ToJson();
            JObject clip = (JObject)JObject.Parse(json).SelectToken("tracks[?(@.kind=='video')].items[0]");
            JObject gen = (JObject)clip["generator"];
            Check("üretici klip JSON'u: generator{id,effect,seed,params}, media / inMs / speed / envelope YOK, varsayılan alanlar yazılmaz",
                clip["media"] == null && clip["inMs"] == null && clip["speed"] == null && clip["volume"] == null && clip["blend"] == null
                && gen.Properties().Select(p => p.Name).SequenceEqual(new[] { "id", "effect", "seed", "params" }) && (long)clip["durationMs"] == 5000, clip.ToString());
            Check("schemaVersion 2 kaldı", (int)JObject.Parse(json)["schemaVersion"] == 2);
            G59Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"params.angleDeg\",\"tMs\":0,\"v\":10}");
            G59Run(s, "setKeyframe", "{\"id\":\"fx_1\",\"path\":\"intensity\",\"tMs\":0,\"v\":0.5}");
            G59Run(s, "setItem", "{\"id\":\"fx_1\",\"mix\":0.5,\"label\":\"zemin\"}");
            G59Run(s, "setModulator", "{\"id\":\"fx_1\",\"target\":\"params.spread\",\"source\":\"lfo\",\"amount\":0.1}");
            G59Run(s, "addEffect", "{\"effect\":\"vignette\",\"clip\":\"cl_1\",\"startMs\":0}");
            G59Run(s, "setClip", "{\"id\":\"cl_1\",\"blend\":\"screen\"}");
            json = s.Document.ToJson();
            ProjectLoadResult back = ProjectDocument.Parse(json);
            Check("üretici (keyframe, güç, karışım, etiket, modülatör, klip efekti) gidiş-dönüş bayt aynı", back.Success && back.Document.ToJson() == json, string.Join("; ", back.Errors));
            Check("okunan belgede zarf klip süresinden türetilir", back.Document.FindItem("fx_1").Envelope.TotalMs == 5000);
            Check("sayaç üretici kimliğini sayar (sonraki fx_3)", (int)JObject.Parse(json)["idCounters"]["fx"] == 2);

            Func<JObject, JObject> first = o => (JObject)o.SelectToken("tracks[?(@.kind=='video')].items[0]");
            ProjectLoadResult both = G59Broken(json, o => first(o)["media"] = "md_1");
            Check("bilerek-boz: hem media hem generator → anlaşılır hata", !both.Success && both.Errors.Any(e => e.Message.Contains("hem 'media' hem 'generator'")), string.Join("; ", both.Errors));
            ProjectLoadResult none = G59Broken(json, o => first(o).Remove("generator"));
            Check("bilerek-boz: ikisi de yok → 'media' eksik + 'generator' ipucu", !none.Success && none.Errors.Any(e => e.Code == "MISSING_ARG" && e.Path.EndsWith(".media") && e.Hint.Contains("generator")), string.Join("; ", none.Errors));
            ProjectLoadResult bad = G59Broken(json, o => first(o)["generator"]["effect"] = "gradien");
            Check("bilerek-boz: bilinmeyen üretici kodu → liste + 'bunu mu demek istediniz'", !bad.Success && bad.Errors.Any(e => e.Message.Contains("Geçerli üreticiler: gradient") && e.Hint.Contains("gradient")), string.Join("; ", bad.Errors));
            ProjectLoadResult user = G59Broken(json, o => first(o)["generator"]["effect"] = "user/yok");
            Check("user/ kodu belge okunurken kabul edilir (render sırasında denetlenir)", user.Success, string.Join("; ", user.Errors));
            ProjectLoadResult noDur = G59Broken(json, o => first(o).Remove("durationMs"));
            Check("bilerek-boz: durationMs zorunlu", !noDur.Success && noDur.Errors.Any(e => e.Path.EndsWith(".durationMs")));
            ProjectLoadResult extra = G59Broken(json, o => first(o)["generator"]["envelope"] = new JObject { ["attackMs"] = 1 });
            Check("üretici öğesindeki envelope uyarıyla yok sayılır", extra.Success && extra.Warnings.Any(w => w.Contains("envelope")));
            ProjectLoadResult audio = ProjectDocument.Parse("{\"schemaVersion\":2,\"fps\":\"30/1\",\"tracks\":[{\"id\":\"trk_1\",\"kind\":\"effects\",\"items\":[]},{\"id\":\"trk_a2\",\"kind\":\"audio\",\"items\":[{\"id\":\"cl_1\",\"startMs\":0,\"durationMs\":100,\"generator\":{\"id\":\"fx_1\",\"effect\":\"solid\"}}]}]}");
            Check("bilerek-boz: ses izinde üretici hatadır", !audio.Success && audio.Errors.Any(e => e.Message.Contains("video")));
        }

        // ---------------------------------------------------------------- describe + lint

        private static void G59_DescribeLint()
        {
            Section("G59 describe ve lint GENERATOR_HIDES_BELOW");
            EditorSession s = G59Empty();
            G59Run(s, "addGenerator", "{\"generator\":\"gradient\",\"seed\":5}");
            G59Run(s, "addGenerator", "{\"generator\":\"lensflare\"}");
            string d = s.DescribeProject();
            Check("describe: 'cl_1 · üretici Gradyan (Doğrusal) · 0.000–5.000 sn · fx_1 gradient …'", d.Contains("cl_1 · üretici Gradyan (Doğrusal) · 0.000–5.000 sn · fx_1 gradient kind=0(Doğrusal)") && d.Contains("seed=5"), d);
            Check("describe: normal olmayan karışım yazılır (screen) ve lens stili parantezde", d.Contains("cl_2 · üretici Lens parlaması (Sıcak) · 0.000–5.000 sn · screen"), d);
            Check("bilerek-boz: describe medya kimliği yazmaz", !d.Contains("md_"));
            Check("videosuz üretici projesinde GENERATOR_HIDES_BELOW yok", ProjectLint.CheckStatic(s.Document).All(f => f.Kind != ProjectLint.GeneratorHidesBelow));

            EditorSession v = NewSession();
            G59Run(v, "setMedia", "{\"path\":\"C:/yok/k.mp4\",\"fps\":\"30/1\",\"durationMs\":8000,\"width\":1920,\"height\":1080}");
            G59Run(v, "addGenerator", "{\"generator\":\"plasma\",\"startMs\":1000,\"durationMs\":2000}");
            Func<List<LintFinding>> lint = () => ProjectLint.CheckStatic(v.Document).Where(f => f.Kind == ProjectLint.GeneratorHidesBelow).ToList();
            List<LintFinding> found = lint();
            Check("kötü örnek: videonun üstünde normal, opak plazma → bilgi bulgusu (1000 ms)", found.Count == 1 && found[0].Severity == LintFinding.Info && found[0].AtMs == 1000
                && found[0].Message.Contains("alttaki video görünmez") && found[0].Message.Contains("Ekran/Topla"), found.Count + " " + found.FirstOrDefault()?.Message);
            G59Run(v, "setClip", "{\"id\":\"cl_2\",\"blend\":\"screen\"}");
            Check("iyi örnek: karışım Ekran → bulgu yok", lint().Count == 0);
            G59Run(v, "setClip", "{\"id\":\"cl_2\",\"blend\":\"normal\"}");
            G59Run(v, "setTransform", "{\"id\":\"cl_2\",\"opacity\":0.5}");
            Check("iyi örnek: opaklık %50 → bulgu yok", lint().Count == 0);
            G59Run(v, "setTransform", "{\"id\":\"cl_2\",\"opacity\":1,\"scale\":0.5}");
            Check("iyi örnek: tuvali kaplamayan (ölçek 0.5) → bulgu yok", lint().Count == 0);
            G59Run(v, "setTransform", "{\"id\":\"cl_2\",\"scale\":1}");
            Check("kötü örnek geri geldi", lint().Count == 1);
            G59Run(v, "setMask", "{\"id\":\"cl_2\",\"mask\":{\"shape\":\"ellipse\",\"w\":0.4,\"h\":0.4}}");
            Check("iyi örnek: maskeli → bulgu yok", lint().Count == 0);
        }
    }
}
