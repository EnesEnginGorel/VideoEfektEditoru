using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G94 moveToLayer: efekt, klip, yazı ve sesi başka (ya da yeni) katmana taşır. Tek komut = tek geri al adımı.
    /// Kurallar: hiçbir öğe silinmez, kısalmaz, birbirine göre kaymaz; yer doluysa komşusuna yeni iz açılır; aynı izden gelen öğeler ("blok") birlikte
    /// kalır; bloklar arasındaki alt/üst sırası korunur; taşıma sonunda boşalan kaynak iz kalkar (istisnalar: <see cref="RemoveIfEmptied"/>).
    /// </summary>
    internal static class MoveToLayerCommand
    {
        private const long MaxShiftMs = 86400000;   // 24 saat: taşmayı önler, gerçek projeyi kısıtlamaz

        internal static JObject Props()
        {
            return new JObject
            {
                ["ids"] = S.Arr(S.Str("Öğe kimliği: iz efekti (fx_), klip (cl_), yazı (tx_) ya da grup (gr_; üyelerine açılır)."), "Taşınacak öğeler. Klibin kendi efektleri klibiyle gider, burada verilmez.", 1),
                ["track"] = S.Str("Hedef: var olan iz (öğelerle aynı türde). Yer doluysa hemen üstüne aynı türde yeni iz açılır."),
                ["newTrackAt"] = S.Int("Hedef: iz listesinin bu sırasına açılacak yeni iz (0 = en alt, iz sayısı = en üst).", 0),
                ["direction"] = S.Enum("Hedef: bir katman yukarı ya da aşağı. Ses öğeleri ses izleri arasında, ötekiler görüntü katmanları (video, effects, text) arasında gider; kilitli ve gizli izin içine konmaz, üstünden geçilir.", "up", "down"),
                ["deltaMs"] = S.Int("İsteğe bağlı: öğeler aynı anda zamanda da kayar (eksi = sola). Hepsi aynı miktar kayar; 0'ın soluna ve efektte projenin sonuna taşacaksa kısalır (uyarı).", -MaxShiftMs, MaxShiftMs)
            };
        }

        /// <summary>Aynı izden gelen öğeler. Items: LayerPicker'ın yer aradığı geçici iz (öğe NESNELERİ paylaşılır).</summary>
        private sealed class Block
        {
            public Track Source;
            public Track Items;
            public HashSet<string> Ids;
            /// <summary>Kaynak izde bloktan başka öğe yok mu?</summary>
            public bool Alone;
        }

        private sealed class Move
        {
            public CommandContext C;
            public long Delta;
            /// <summary>Henüz yerine konmamış (hâlâ eski izinde duran) öğeler: yer aranırken sayılmaz.</summary>
            public HashSet<string> Pending;
            public bool Changed;
        }

        public static void Apply(CommandContext c, JObject a, string p)
        {
            string[] targets = new[] { "track", "newTrackAt", "direction" }.Where(n => a[n] != null).ToArray();
            if (targets.Length != 1)
            {
                c.Err(targets.Length == 0 ? ErrorCodes.MissingArg : ErrorCodes.InvalidValue,
                    targets.Length == 0 ? Msg.T("engine.moveToLayer.noTarget", "'moveToLayer' için hedef gerekir.") : Msg.T("engine.moveToLayer.manyTargets", "Birden çok hedef verildi: {0}.", string.Join(", ", targets)),
                    Msg.T("engine.moveToLayer.giveOneTarget", "tam birini verin: \"track\":\"trk_3\" (var olan iz), \"newTrackAt\":2 (yeni iz) ya da \"direction\":\"up\"|\"down\""),
                    targets.Length == 0 ? p : p + "." + targets[1]);
                return;
            }

            HashSet<string> ids = ReadIds(c, (JArray)a["ids"], p + ".ids");
            if (ids == null) return;
            List<Block> blocks = BlocksOf(c.Doc, ids);

            Track to = null;
            int newAt = 0;
            if (a["track"] != null && !ReadTrack(c, (string)a["track"], blocks, p + ".track", out to)) return;
            if (a["newTrackAt"] != null)
            {
                long at = CommandContext.Long(a, "newTrackAt");
                if (at > c.Doc.Tracks.Count) { TimelineCommands.BadTrackIndex(c, at, p + ".newTrackAt"); return; }
                newAt = (int)at;
            }

            var m = new Move { C = c, Pending = ids, Delta = a["deltaMs"] != null ? CommandContext.Long(a, "deltaMs") : 0 };
            ClampDelta(m, blocks);

            if (a["direction"] != null) MoveOneLayer(m, blocks, (string)a["direction"] == "up");
            else if (to != null) MoveInto(m, blocks, to);
            else foreach (Block b in blocks) Place(m, b, Open(m, b, newAt++));

            foreach (Block b in blocks) RemoveIfEmptied(c.Doc, b.Source);
            c.NoChange = !m.Changed;
        }

        // ---------------------------------------------------------------- Argümanlar

        /// <summary>Kimlikleri doğrular, grupları üyelerine açar. Hata varsa null.</summary>
        private static HashSet<string> ReadIds(CommandContext c, JArray given, string p)
        {
            ProjectDocument doc = c.Doc;
            var raw = new HashSet<string>(StringComparer.Ordinal);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var inClip = new List<KeyValuePair<string, string>>();   // grupla gelen klip içi efekt → hata yolu
            for (int i = 0; i < given.Count; i++)
            {
                string id = (string)given[i], ip = p + "[" + i + "]";
                if (!raw.Add(id)) { c.Err(ErrorCodes.InvalidValue, Msg.T("engine.timeline.isInTheListTwice", "'{0}' listede iki kez var.", id), Msg.T("engine.timeline.giveEachIdOnce", "her kimliği bir kez verin"), ip); return null; }
                ItemGroup g = doc.FindGroup(id);
                foreach (string one in g != null ? g.Items : new List<string> { id })
                {
                    if (doc.Tracks.Any(t => Holds(t, one))) { ids.Add(one); continue; }
                    if (g != null && OwnerOf(doc, one) != null) { inClip.Add(new KeyValuePair<string, string>(one, ip)); continue; }
                    NotMovable(c, one, ip);
                    return null;
                }
            }
            // Gruptaki klip efekti kendi klibiyle birlikte zaten gidiyorsa sorun değil
            foreach (KeyValuePair<string, string> e in inClip)
                if (!ids.Contains(OwnerOf(doc, e.Key).Id)) { NotMovable(c, e.Key, e.Value); return null; }
            return ids;
        }

        private static bool Holds(Track t, string id)
        {
            return t.Items.Any(x => x.Id == id) || t.Clips.Any(x => x.Id == id) || t.Texts.Any(x => x.Id == id);
        }

        /// <summary>Klibin içindeki öğenin (klip efekti ya da üretici öğesi) klibi; yoksa null.</summary>
        private static ClipItem OwnerOf(ProjectDocument doc, string id)
        {
            return doc.Tracks.SelectMany(t => t.Clips).FirstOrDefault(k => (k.Generator != null && k.Generator.Id == id) || (k.Effects != null && k.Effects.Any(e => e.Id == id)));
        }

        private static void NotMovable(CommandContext c, string id, string path)
        {
            ClipItem owner = OwnerOf(c.Doc, id);
            if (owner != null)
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.moveToLayer.itemIsInsideClip", "'{0}' '{1}' klibinin içinde: kendi katmanı yok, klibiyle birlikte taşınır.", id, owner.Id),
                    Msg.T("engine.moveToLayer.moveTheClip", "klibi taşıyın: \"ids\":[\"{0}\"]", owner.Id), path);
            else
                c.Err(ErrorCodes.NotFound, Msg.T("engine.beat.noItemWithId", "'{0}' kimlikli öğe bulunamadı.", id),
                    Suggest.Hint(id, c.Doc.Tracks.SelectMany(t => t.Items.Select(x => x.Id).Concat(t.Clips.Select(x => x.Id)).Concat(t.Texts.Select(x => x.Id))).Concat(c.Doc.Groups.Select(g => g.Id)),
                        Msg.T("engine.label.movableItems", "taşınabilir öğeler")), path);
        }

        /// <summary>Seçilen öğeler, kaynak izlerine göre (alttan üste).</summary>
        private static List<Block> BlocksOf(ProjectDocument doc, HashSet<string> ids)
        {
            var list = new List<Block>();
            foreach (Track t in doc.Tracks)
            {
                var lane = new Track
                {
                    Kind = t.Kind,
                    Items = t.Items.Where(x => ids.Contains(x.Id)).ToList(),
                    Clips = t.Clips.Where(x => ids.Contains(x.Id)).ToList(),
                    Texts = t.Texts.Where(x => ids.Contains(x.Id)).ToList()
                };
                int n = CountOf(lane);
                if (n == 0) continue;
                list.Add(new Block
                {
                    Source = t, Items = lane, Alone = n == CountOf(t),
                    Ids = new HashSet<string>(lane.Items.Select(x => x.Id).Concat(lane.Clips.Select(x => x.Id)).Concat(lane.Texts.Select(x => x.Id)), StringComparer.Ordinal)
                });
            }
            return list;
        }

        private static int CountOf(Track t) { return t.Items.Count + t.Clips.Count + t.Texts.Count; }

        private static bool ReadTrack(CommandContext c, string id, List<Block> blocks, string p, out Track to)
        {
            to = TimelineCommands.FindTrack(c, id, p);
            if (to == null) return false;
            string kind = to.Kind;
            Block other = blocks.FirstOrDefault(b => b.Source.Kind != kind);
            if (other == null) return true;
            c.Err(ErrorCodes.InvalidValue, Msg.T("engine.moveToLayer.differentKind", "'{0}' bir {1} izindeki öğe; '{2}' ise {3} izi. Öğe yalnız kendi türündeki ize konur.", other.Ids.First(), other.Source.Kind, id, kind),
                Msg.T("engine.moveToLayer.differentKindHint", "{0} izi seçin ({1}) ya da yeni iz açmak için \"newTrackAt\" verin", other.Source.Kind,
                    string.Join(", ", c.Doc.Tracks.Where(t => t.Kind == other.Source.Kind).Select(t => t.Id))), p);
            return false;
        }

        /// <summary>
        /// Kaymayı, bütün seçim için aynı kalacak şekilde sınırlar: en soldaki öğe 0'ın altına inmez; efekt zaman çizgisinin sonuna
        /// (<see cref="Timeline.EffectStartLimitMs"/>) varmaz. Birlikte kayan klip ve yazılar sonu da kaydırır.
        /// </summary>
        private static void ClampDelta(Move m, List<Block> blocks)
        {
            long asked = m.Delta;
            if (asked < 0)
                m.Delta = Math.Max(asked, -blocks.Min(b => b.Items.Items.Select(x => x.StartMs).Concat(b.Items.Clips.Select(x => x.StartMs)).Concat(b.Items.Texts.Select(x => x.StartMs)).Min()));
            List<EffectItem> effects = blocks.SelectMany(b => b.Items.Items).ToList();
            if (asked > 0 && effects.Count > 0)
            {
                long last = effects.Max(e => e.StartMs), movingEnd = 0, stillEnd = 0;
                foreach (Track t in m.C.Doc.Tracks)
                {
                    foreach (ClipItem k in t.Clips) if (m.Pending.Contains(k.Id)) movingEnd = Math.Max(movingEnd, Timeline.ClipEndMs(k)); else stillEnd = Math.Max(stillEnd, Timeline.ClipEndMs(k));
                    foreach (TextItem x in t.Texts) if (m.Pending.Contains(x.Id)) movingEnd = Math.Max(movingEnd, x.StartMs + x.DurationMs); else stillEnd = Math.Max(stillEnd, x.StartMs + x.DurationMs);
                }
                if (last >= movingEnd)   // sonu birlikte kaymayan öğeler belirliyor
                {
                    long limit = movingEnd == 0 ? Timeline.EffectStartLimitMs(m.C.Doc) : Math.Max(stillEnd, m.C.Doc.Canvas.DurationMs ?? 0);
                    m.Delta = Math.Min(asked, Math.Max(0, limit - 1 - last));
                }
            }
            if (m.Delta != asked)
                m.C.Warnings.Add(Msg.T("engine.moveToLayer.shiftShortened", "İstenen {0} ms kayma {1} ms'ye indi: öğe 0'ın soluna, efekt projenin sonuna geçemez.", asked, m.Delta));
        }

        // ---------------------------------------------------------------- Yerleştirme

        private static bool Fits(Move m, Block b, Track t)
        {
            return LayerPicker.Fits(t, b.Items, m.Delta, true, m.Pending);
        }

        private static Track Open(Move m, Block b, int index)
        {
            Track t = LayerPicker.NewTrack(m.C.Doc, b.Source.Kind, index);
            m.C.Created.Add(t.Id);
            LayerPicker.WarnNewTrack(m.C, t);
            return t;
        }

        /// <summary>Bloğu ize koyar ve kaydırır. Kendi izinde kalıyorsa listedeki (zincirdeki) sırası da değişmez.</summary>
        private static void Place(Move m, Block b, Track to)
        {
            if (m.Delta != 0)
            {
                foreach (EffectItem e in b.Items.Items) e.StartMs += m.Delta;
                foreach (ClipItem k in b.Items.Clips) k.StartMs += m.Delta;
                foreach (TextItem x in b.Items.Texts) x.StartMs += m.Delta;
                m.Changed = true;
            }
            m.Pending.ExceptWith(b.Ids);
            if (to == b.Source) return;

            m.Changed = true;
            b.Source.Items.RemoveAll(x => b.Ids.Contains(x.Id));
            b.Source.Clips.RemoveAll(x => b.Ids.Contains(x.Id));
            b.Source.Texts.RemoveAll(x => b.Ids.Contains(x.Id));
            to.Items.AddRange(b.Items.Items);
            to.Clips.AddRange(b.Items.Clips);
            to.Texts.AddRange(b.Items.Texts);
            // İki klibi de taşınan geçiş onlarla gider. Yalnız biri taşındıysa bağ kopar: ortak kanca (Reconcile) geçişi kaldırır ve uyarır.
            List<TransitionItem> along = b.Source.Transitions.Where(x => b.Ids.Contains(x.FromClip) && b.Ids.Contains(x.ToClip)).ToList();
            b.Source.Transitions.RemoveAll(along.Contains);
            to.Transitions.AddRange(along);
        }

        /// <summary>"track": alttaki bloktan başlayarak hedefe; yer doluysa hemen üstüne yeni iz. Sonraki blok öncekinin altına inmez (sıra korunur).</summary>
        private static void MoveInto(Move m, List<Block> blocks, Track to)
        {
            foreach (Block b in blocks)
            {
                if (!Fits(m, b, to)) to = Open(m, b, m.C.Doc.Tracks.IndexOf(to) + 1);
                Place(m, b, to);
            }
            if (!m.Changed) m.C.Warnings.Add(Msg.T("engine.moveToLayer.alreadyThere", "Öğe zaten '{0}' izinde; belge değişmedi.", to.Id));
        }

        /// <summary>
        /// "direction": her blok kendi yerinden bir katman öteye. Gidilen yöndeki blok önce işlenir ve arkadan gelen onu geçemez; böylece
        /// seçilenlerin kendi aralarındaki alt/üst sırası bozulmaz (zaten en uçta olanların altındaki de yerinde kalır).
        /// </summary>
        private static void MoveOneLayer(Move m, List<Block> blocks, bool up)
        {
            ProjectDocument doc = m.C.Doc;
            var bounds = new Dictionary<bool, Track>();   // ses ailesi mi? → o ailede son konan bloğun izi
            foreach (Block b in up ? Enumerable.Reverse(blocks) : blocks)
            {
                bool audio = b.Source.Kind == ProjectDocument.AudioKind;
                Track bound;
                bounds.TryGetValue(audio, out bound);
                // Bloğun önündeki katmanlar, yakından uzağa; önceki bloğun izinde biter
                IEnumerable<Track> line = up ? doc.Tracks : Enumerable.Reverse(doc.Tracks);
                List<Track> ahead = line.SkipWhile(t => t != b.Source).Skip(1).TakeWhile(t => t != bound).Where(t => (t.Kind == ProjectDocument.AudioKind) == audio).Take(2).ToList();

                Track to;
                if (ahead.Count == 0)
                {
                    bool stay = b.Alone && Fits(m, b, b.Source);
                    if (stay && m.Delta == 0)
                        m.C.Warnings.Add(up ? Msg.T("engine.moveToLayer.alreadyTop", "'{0}' zaten en üst katmanda.", string.Join(", ", b.Ids)) : Msg.T("engine.moveToLayer.alreadyBottom", "'{0}' zaten en alt katmanda.", string.Join(", ", b.Ids)));
                    to = stay ? b.Source : OpenNextTo(m, b, b.Source, up);
                }
                else if (Enterable(b, ahead[0])) to = Fits(m, b, ahead[0]) ? ahead[0] : OpenNextTo(m, b, ahead[0], up);
                else to = ahead.Count > 1 && Enterable(b, ahead[1]) && Fits(m, b, ahead[1]) ? ahead[1] : OpenNextTo(m, b, ahead[0], up);

                Place(m, b, to);
                bounds[audio] = to;
                if (to != b.Source) RemoveIfEmptied(doc, b.Source);   // arkadan gelen blok boşalan izi "katman" saymasın
            }
        }

        private static bool Enterable(Block b, Track t) { return t.Kind == b.Source.Kind && !t.Locked && !t.Hidden; }

        private static Track OpenNextTo(Move m, Block b, Track next, bool above)
        {
            return Open(m, b, m.C.Doc.Tracks.IndexOf(next) + (above ? 1 : 0));
        }

        /// <summary>
        /// Taşımayla boşalan kaynak izi kaldırır. Kalır: belgedeki son effects ya da son video izi (komutların varsayılan hedefi), kilitli ya da gizli iz ve
        /// ses ayarı değiştirilmiş iz (kullanıcının ayarı kaybolmasın).
        /// </summary>
        internal static void RemoveIfEmptied(ProjectDocument doc, Track t)
        {
            if (CountOf(t) > 0 || t.Locked || t.Hidden || !t.AudioSettingsAreDefault) return;
            bool keepLast = t.Kind == ProjectDocument.EffectsKind || t.Kind == ProjectDocument.VideoKind;
            if (keepLast && doc.Tracks.Count(x => x.Kind == t.Kind) == 1) return;
            doc.Tracks.Remove(t);
        }
    }
}
