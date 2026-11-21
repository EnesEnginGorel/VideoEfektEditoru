using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G53 geçiş komutları: addTransition, setTransition, removeTransition, setTransitionAll. Geçiş = iki KOMŞU klip arasındaki bağ
    /// (docs\PROJE_BICIMI.md "Geçişler"); shader'ı BuiltIn\Transitions\*.sksl'dir (docs\EFEKT_YAZMA.md §15). Komutlar yalnız belgeyi değiştirir.
    /// Her komut tek geri al adımıdır. Komşuluk bozulursa (klip taşındı/kırpıldı/silindi) geçişi tutarlı tutan kanca: CommandRegistry.Transition.cs.
    /// </summary>
    internal static class TransitionCommands
    {
        private static readonly Regex ColorRegex = new Regex(@"^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

        internal static JObject AddProps()
        {
            return new JObject
            {
                ["fromClip"] = S.Str("Çıkan klip (kesmeden önceki), ör. \"cl_2\". toClip ile birlikte verilir; ikisi AYNI video izinde BİTİŞİK olmalı (birinin bittiği an ötekinin başladığı an)."),
                ["toClip"] = S.Str("Giren klip (kesmeden sonraki), ör. \"cl_3\". Yalnız biri verilirse öteki komşudan bulunur."),
                ["track"] = S.Str("Klip kimlikleri yerine: video izi kimliği (atMs ile birlikte)."),
                ["atMs"] = S.Int("Klip kimlikleri yerine: kesme anı, ms (track ile birlikte); bu ana en yakın (en çok 100 ms) kesme seçilir.", 0),
                ["transition"] = S.Str("Geçiş kodu: " + string.Join(", ", TransitionLibrary.Codes) + ". Ayrıntı ve parametreler için kataloğa (transitions) bakın."),
                ["durationMs"] = S.Int("Süre, ms (" + TransitionRules.MinDurationMs + ".." + TransitionRules.MaxDurationMs + "); verilmezse geçişin varsayılanı. Klipler kısaysa etkin süre kısalır.", TransitionRules.MinDurationMs, TransitionRules.MaxDurationMs),
                ["params"] = S.FreeObj("Parametre adı → değer (sayı, seçenek adı ya da \"#RRGGBB\"); verilmeyenler geçişin varsayılanı olur."),
                ["align"] = S.Enum("Hizalama: center = kesme anının iki yanına süre/2 (varsayılan); start = kesmede başlar; end = kesmede biter. " +
                    "Kesmenin öte yanındaki kareler kaynakta payı varsa gerçek kare, yoksa ilk/son kare dondurularak kullanılır.", TransitionRules.Aligns)
            };
        }

        internal static JObject SetProps()
        {
            return new JObject
            {
                ["id"] = S.Str("Geçişin kimliği, ör. \"tr_1\"."),
                ["transition"] = S.Str("Yeni geçiş kodu (değişirse parametreler yeni geçişin varsayılanına döner; 'params' verilirse onlar uygulanır)."),
                ["durationMs"] = S.Int("Yeni süre, ms.", TransitionRules.MinDurationMs, TransitionRules.MaxDurationMs),
                ["params"] = S.FreeObj("Değiştirilecek parametreler (verilmeyenler korunur)."),
                ["align"] = S.Enum("Hizalama: center | start | end.", TransitionRules.Aligns)
            };
        }

        internal static JObject RemoveProps()
        {
            return new JObject { ["id"] = S.Str("Silinecek geçişin kimliği, ör. \"tr_1\".") };
        }

        internal static JObject AllProps()
        {
            return new JObject
            {
                ["track"] = S.Str("Video izi kimliği (ör. \"trk_v1\"): izdeki HER kesmeye uygulanır."),
                ["transition"] = S.Str("Geçiş kodu: " + string.Join(", ", TransitionLibrary.Codes) + "."),
                ["durationMs"] = S.Int("Süre, ms (verilmezse geçişin varsayılanı).", TransitionRules.MinDurationMs, TransitionRules.MaxDurationMs),
                ["params"] = S.FreeObj("Parametre adı → değer; verilmeyenler varsayılan."),
                ["align"] = S.Enum("Hizalama: center | start | end.", TransitionRules.Aligns)
            };
        }

        // ---------------------------------------------------------------- addTransition

        public static void AddTransition(CommandContext c, JObject a, string p)
        {
            ClipItem from, to;
            Track track;
            if (!ResolvePair(c, a, p, out track, out from, out to)) return;

            if (track.Transitions.Any(x => x.FromClip == from.Id && x.ToClip == to.Id))
            {
                TransitionItem ex = track.Transitions.First(x => x.FromClip == from.Id && x.ToClip == to.Id);
                c.Err(ErrorCodes.InvalidValue, "'" + from.Id + "' ile '" + to.Id + "' arasında zaten bir geçiş var: '" + ex.Id + "' (" + ex.Transition + ").",
                    "değiştirmek için setTransition {\"id\":\"" + ex.Id + "\", …}, kaldırmak için removeTransition", p);
                return;
            }
            string code = (string)a["transition"];
            EffectDescriptor desc = ResolveTransition(c, code, p + ".transition");
            if (desc == null) return;
            int errsBefore = c.Errors.Count;
            JObject prms = ResolveParams(c, desc, a["params"] as JObject, null, p + ".params");
            string align = a["align"] != null ? (string)a["align"] : TransitionRules.AlignCenter;
            if (c.Errors.Count > errsBefore) return;

            var tr = new TransitionItem
            {
                Id = c.Doc.NextId("tr"),
                Transition = code,
                FromClip = from.Id,
                ToClip = to.Id,
                DurationMs = a["durationMs"] != null ? (int)CommandContext.Long(a, "durationMs") : desc.Meta.DurationMs,
                Params = prms,
                Align = align
            };
            track.Transitions.Add(tr);
            c.Created.Add(tr.Id);
            WarnIfShortened(c, track, tr);
        }

        /// <summary>fromClip+toClip ya da track+atMs → komşu klip çifti. Hatayı (ve kesme listesini) yazar.</summary>
        private static bool ResolvePair(CommandContext c, JObject a, string p, out Track outTrack, out ClipItem outFrom, out ClipItem outTo)
        {
            outTrack = null; outFrom = null; outTo = null;
            Track track = null;
            ClipItem from = null, to = null;
            bool ok = ResolvePairCore(c, a, p, ref track, ref from, ref to);
            if (ok) { outTrack = track; outFrom = from; outTo = to; }
            return ok;
        }

        private static bool ResolvePairCore(CommandContext c, JObject a, string p, ref Track track, ref ClipItem from, ref ClipItem to)
        {
            bool byClips = a["fromClip"] != null || a["toClip"] != null;
            bool byTime = a["track"] != null || a["atMs"] != null;
            if (byClips && byTime)
            {
                c.Err(ErrorCodes.InvalidValue, "'fromClip/toClip' ile 'track/atMs' birlikte verilmez.", "ya klip çiftini (fromClip, toClip) ya da iz + kesme anını (track, atMs) verin", p);
                return false;
            }
            if (!byClips && !byTime)
            {
                c.Err(ErrorCodes.MissingArg, "Geçişin yeri belli değil.", "{\"fromClip\":\"cl_1\",\"toClip\":\"cl_2\"} ya da {\"track\":\"trk_v1\",\"atMs\":3000} verin", p);
                return false;
            }
            if (byClips)
            {
                string fid = a["fromClip"] != null ? (string)a["fromClip"] : null;
                string tid = a["toClip"] != null ? (string)a["toClip"] : null;
                if (fid != null)
                {
                    from = c.Doc.FindClip(fid, out track);
                    if (from == null) { ClipNotFound(c, fid, p + ".fromClip"); return false; }
                }
                if (tid != null)
                {
                    Track tt;
                    to = c.Doc.FindClip(tid, out tt);
                    if (to == null) { ClipNotFound(c, tid, p + ".toClip"); return false; }
                    if (track == null) track = tt;
                    else if (tt != track)
                    {
                        c.Err(ErrorCodes.InvalidValue, "'" + fid + "' ve '" + tid + "' farklı izlerde (" + track.Id + ", " + tt.Id + "); geçiş aynı izdeki komşu klipler arasında olur.", "iki klibi aynı ize taşıyın", p);
                        return false;
                    }
                }
                if (!CheckVideoTrack(c, track, p)) return false;
                if (from == null)   // yalnız toClip verildi: öncekini bul
                {
                    ClipItem toC = to;
                    from = TransitionRules.Cuts(track).Where(k => k.Value == toC).Select(k => k.Key).FirstOrDefault();
                    if (from == null) { NoCut(c, track, "'" + tid + "' klibinin hemen öncesinde bitişik klip yok", p + ".toClip"); return false; }
                }
                else if (to == null)
                {
                    ClipItem fromC = from;
                    to = TransitionRules.Cuts(track).Where(k => k.Key == fromC).Select(k => k.Value).FirstOrDefault();
                    if (to == null) { NoCut(c, track, "'" + fid + "' klibinin hemen ardında bitişik klip yok", p + ".fromClip"); return false; }
                }
                else if (!TransitionRules.AreAdjacent(from, to))
                {
                    c.Err(ErrorCodes.InvalidValue, "'" + from.Id + "' (" + Timeline.ClipEndMs(from) + " ms'de bitiyor) ile '" + to.Id + "' (" + to.StartMs + " ms'de başlıyor) bitişik değil; geçiş yalnız kesme noktasında (bir klip biterken ötekinin başladığı yerde) olur.",
                        CutsHint(track) + " Klipleri bitişik hale getirmek için moveClip kullanın.", p);
                    return false;
                }
                return true;
            }

            // track + atMs
            if (a["track"] == null || a["atMs"] == null)
            {
                c.Err(ErrorCodes.MissingArg, "'track' ve 'atMs' birlikte verilmeli.", "örn. {\"track\":\"trk_v1\",\"atMs\":3000}", p);
                return false;
            }
            string trackId = (string)a["track"];
            track = c.Doc.FindTrack(trackId);
            if (track == null)
            {
                c.Err(ErrorCodes.NotFound, "'" + trackId + "' kimlikli iz bulunamadı.", Suggest.Hint(trackId, c.Doc.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).Select(t => t.Id), "video izleri"), p + ".track");
                return false;
            }
            if (!CheckVideoTrack(c, track, p + ".track")) return false;
            long at = CommandContext.Long(a, "atMs");
            var cuts = TransitionRules.Cuts(track);
            KeyValuePair<ClipItem, ClipItem> best = default(KeyValuePair<ClipItem, ClipItem>);
            long bestDist = long.MaxValue;
            foreach (var k in cuts)
            {
                long dist = Math.Abs(k.Value.StartMs - at);
                if (dist < bestDist) { bestDist = dist; best = k; }
            }
            if (best.Key == null || bestDist > 100)
            {
                NoCut(c, track, "'" + trackId + "' izinde " + at + " ms'ye (en çok 100 ms) yakın bir kesme yok", p + ".atMs");
                return false;
            }
            from = best.Key; to = best.Value;
            return true;
        }

        private static bool CheckVideoTrack(CommandContext c, Track track, string p)
        {
            if (track.Kind == ProjectDocument.VideoKind) return true;
            c.Err(ErrorCodes.InvalidValue, "'" + track.Id + "' bir " + track.Kind + " izi; geçiş yalnız video izindeki klipler arasında olur.", "video izi seçin" + (string.Join(", ", c.Doc.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).Select(t => t.Id)) is string vt && vt.Length > 0 ? ": " + vt : ""), p);
            return false;
        }

        private static string CutsHint(Track track)
        {
            var cuts = TransitionRules.Cuts(track);
            if (cuts.Count == 0) return "'" + track.Id + "' izinde bitişik klip çifti (kesme) yok.";
            return "'" + track.Id + "' izindeki kesmeler: " + string.Join(", ", cuts.Select(k => k.Key.Id + "→" + k.Value.Id + " (" + k.Value.StartMs + " ms)")) + ".";
        }

        private static void NoCut(CommandContext c, Track track, string message, string path)
        {
            c.Err(ErrorCodes.NotFound, message + ".", CutsHint(track), path);
        }

        private static void ClipNotFound(CommandContext c, string id, string path)
        {
            c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli klip bulunamadı.",
                Suggest.Hint(id, c.Doc.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).SelectMany(t => t.Clips).Select(x => x.Id), "video klipleri"), path);
        }

        // ---------------------------------------------------------------- setTransition / removeTransition

        public static void SetTransition(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            Track track;
            TransitionItem tr = TransitionRules.Find(c.Doc, id, out track);
            if (tr == null) { TransitionNotFound(c, id, p + ".id"); return; }
            if (a["transition"] == null && a["durationMs"] == null && a["params"] == null && a["align"] == null)
            {
                c.Err(ErrorCodes.MissingArg, "'setTransition' için en az bir alan gerekir.", "transition, durationMs, params ya da align verin", p);
                return;
            }
            int errsBefore = c.Errors.Count;
            string code = a["transition"] != null ? (string)a["transition"] : tr.Transition;
            EffectDescriptor desc = ResolveTransition(c, code, p + ".transition");
            if (desc == null) return;
            // geçiş değiştiyse eski parametreler anlamsızdır → varsayılan; aynı geçişse eskiler korunur
            JObject existing = code == tr.Transition ? tr.Params : null;
            JObject prms = ResolveParams(c, desc, a["params"] as JObject, existing, p + ".params");
            string align = a["align"] != null ? (string)a["align"] : tr.Align;
            if (c.Errors.Count > errsBefore) return;
            bool changed = code != tr.Transition;
            tr.Transition = code;
            tr.Params = prms;
            tr.Align = align;
            if (a["durationMs"] != null) tr.DurationMs = (int)CommandContext.Long(a, "durationMs");
            else if (changed) tr.DurationMs = desc.Meta.DurationMs;   // başka geçişe geçince süresi de o geçişin varsayılanı olur
            WarnIfShortened(c, track, tr);
        }

        public static void RemoveTransition(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            Track track;
            TransitionItem tr = TransitionRules.Find(c.Doc, id, out track);
            if (tr == null) { TransitionNotFound(c, id, p + ".id"); return; }
            track.Transitions.Remove(tr);
        }

        private static void TransitionNotFound(CommandContext c, string id, string path)
        {
            c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli geçiş bulunamadı.",
                TransitionRules.All(c.Doc).Any() ? Suggest.Hint(id, TransitionRules.All(c.Doc).Select(x => x.Id), "mevcut geçişler") : "belgede hiç geçiş yok (önce addTransition)", path);
        }

        // ---------------------------------------------------------------- setTransitionAll

        public static void SetTransitionAll(CommandContext c, JObject a, string p)
        {
            string trackId = (string)a["track"];
            Track track = c.Doc.FindTrack(trackId);
            if (track == null)
            {
                c.Err(ErrorCodes.NotFound, "'" + trackId + "' kimlikli iz bulunamadı.", Suggest.Hint(trackId, c.Doc.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).Select(t => t.Id), "video izleri"), p + ".track");
                return;
            }
            if (!CheckVideoTrack(c, track, p + ".track")) return;
            string code = (string)a["transition"];
            EffectDescriptor desc = ResolveTransition(c, code, p + ".transition");
            if (desc == null) return;
            int errsBefore = c.Errors.Count;
            JObject prms = ResolveParams(c, desc, a["params"] as JObject, null, p + ".params");
            if (c.Errors.Count > errsBefore) return;
            string align = a["align"] != null ? (string)a["align"] : TransitionRules.AlignCenter;
            int dur = a["durationMs"] != null ? (int)CommandContext.Long(a, "durationMs") : desc.Meta.DurationMs;

            var cuts = TransitionRules.Cuts(track);
            if (cuts.Count == 0)
            {
                c.Err(ErrorCodes.NotFound, "'" + track.Id + "' izinde kesme (bitişik klip çifti) yok; uygulanacak yer yok.", CutsHint(track), p + ".track");
                return;
            }
            foreach (var k in cuts)
            {
                TransitionItem tr = track.Transitions.FirstOrDefault(x => x.FromClip == k.Key.Id && x.ToClip == k.Value.Id);
                if (tr == null)
                {
                    tr = new TransitionItem { Id = c.Doc.NextId("tr"), FromClip = k.Key.Id, ToClip = k.Value.Id };
                    track.Transitions.Add(tr);
                    c.Created.Add(tr.Id);
                }
                tr.Transition = code;
                tr.DurationMs = dur;
                tr.Params = (JObject)prms.DeepClone();
                tr.Align = align;
            }
            // izdeki sıra zamana göre olsun (belge okunur kalsın)
            track.Transitions = track.Transitions.OrderBy(x => track.Clips.First(cl => cl.Id == x.FromClip).StartMs).ToList();
            foreach (TransitionWindow w in TransitionRules.Windows(track))
                if (w.Shortened) c.Warnings.Add("Geçiş '" + w.Item.Id + "' kısa klipler yüzünden " + w.Item.DurationMs + " ms yerine " + w.DurationMs + " ms uygulanacak.");
        }

        // ---------------------------------------------------------------- Ortak

        private static EffectDescriptor ResolveTransition(CommandContext c, string code, string path)
        {
            EffectDescriptor d = TransitionLibrary.Resolve(code);
            if (d != null) return d;
            c.Err(ErrorCodes.UnknownEffect, "'" + code + "' adlı geçiş bulunamadı.", Suggest.Hint(code, TransitionLibrary.Codes, "geçerli geçişler"), path);
            return null;
        }

        private static void WarnIfShortened(CommandContext c, Track track, TransitionItem tr)
        {
            TransitionWindow w = TransitionRules.Window(track, tr);
            if (w != null && w.Shortened)
                c.Warnings.Add("Geçiş '" + tr.Id + "' kısa klipler yüzünden " + tr.DurationMs + " ms yerine " + w.DurationMs + " ms uygulanacak (klipler kesmenin iki yanında yeterince uzun değil).");
        }

        /// <summary>Eksiksiz parametre nesnesi: verilenler doğrulanır; eksikler existing'den, o da yoksa geçişin varsayılanından gelir. Sıra geçişteki sıradır.</summary>
        private static JObject ResolveParams(CommandContext c, EffectDescriptor desc, JObject given, JObject existing, string path)
        {
            var coerced = new Dictionary<string, JToken>();
            if (given != null)
                foreach (JProperty prop in given.Properties())
                {
                    EffectParam param = desc.Params.FirstOrDefault(x => x.Name == prop.Name);
                    if (param == null)
                    {
                        c.Err(ErrorCodes.UnknownParam, "'" + desc.Meta.Code + "' geçişinde '" + prop.Name + "' adlı parametre yok.",
                            desc.Params.Count == 0 ? "bu geçişin parametresi yok" : Suggest.Hint(prop.Name, desc.Params.Select(x => x.Name), "geçerli parametreler"), path + "." + prop.Name);
                        continue;
                    }
                    JToken v = Coerce(c, param, prop.Value, path + "." + prop.Name);
                    if (v != null) coerced[prop.Name] = v;
                }
            var result = new JObject();
            foreach (EffectParam param in desc.Params)
            {
                JToken v;
                if (coerced.TryGetValue(param.Name, out v)) result[param.Name] = v;
                else if (existing != null && existing[param.Name] != null) result[param.Name] = existing[param.Name].DeepClone();
                else if (param.Type == "color") result[param.Name] = new JValue(param.DefaultColor.ToUpperInvariant());
                else result[param.Name] = Suggest.NumToken(param.Default);
            }
            return result;
        }

        private static string Show(JToken v) { return v == null ? "(yok)" : v.ToString(Newtonsoft.Json.Formatting.None); }

        private static JToken Coerce(CommandContext c, EffectParam param, JToken value, string path)
        {
            if (param.Type == "color")
            {
                if (value == null || value.Type != JTokenType.String) { c.Err(ErrorCodes.BadType, "'" + param.Name + "' bir renk olmalı (metin), verilen " + Show(value) + ".", "renk \"#RRGGBB\" biçiminde olmalı, ör. \"#FFE0A0\"", path); return null; }
                string s = (string)value;
                if (!ColorRegex.IsMatch(s)) { c.Err(ErrorCodes.InvalidColor, "'" + s + "' geçerli bir renk değil.", "renk \"#RRGGBB\" biçiminde olmalı (6 onaltılık hane), ör. \"#FFE0A0\"", path); return null; }
                return new JValue(s.ToUpperInvariant());
            }
            if (param.Choices != null && value != null && value.Type == JTokenType.String)
            {
                string name = (string)value;
                int at = Array.FindIndex(param.Choices, o => string.Equals(o, name, StringComparison.OrdinalIgnoreCase));
                if (at < 0)
                {
                    string guess = Suggest.Closest(name, param.Choices);
                    c.Err(ErrorCodes.InvalidValue, "'" + name + "', '" + param.Name + "' için geçerli bir seçenek değil.",
                        "seçenekler: " + string.Join(", ", param.Choices.Select((o, i) => i + "=" + o)) + (guess != null ? " — bunu mu demek istediniz: '" + guess + "'?" : ""), path);
                    return null;
                }
                return Suggest.NumToken(at);
            }
            if (value == null || (value.Type != JTokenType.Integer && value.Type != JTokenType.Float))
            {
                c.Err(ErrorCodes.BadType, "'" + param.Name + "' sayı olmalı, verilen " + Show(value) + ".", "geçerli aralık " + Suggest.Num(param.Min) + ".." + Suggest.Num(param.Max), path);
                return null;
            }
            double v = Suggest.ToDouble(value);
            if (v < param.Min || v > param.Max)
            {
                c.Err(ErrorCodes.OutOfRange, "'" + param.Name + "' " + Suggest.Num(param.Min) + ".." + Suggest.Num(param.Max) + " aralığında olmalı, verilen " + Suggest.Num(v) + ".", "geçerli aralık " + Suggest.Num(param.Min) + ".." + Suggest.Num(param.Max), path);
                return null;
            }
            if (param.IsDiscrete && v != Math.Floor(v))
            {
                c.Err(ErrorCodes.InvalidValue, "'" + param.Name + "' tamsayı olmalı, verilen " + Suggest.Num(v) + ".", param.Choices != null ? "seçenekler: " + string.Join(", ", param.Choices.Select((o, i) => i + "=" + o)) : "yalnız tamsayılar", path);
                return null;
            }
            return Suggest.NumToken(v);
        }
    }
}
