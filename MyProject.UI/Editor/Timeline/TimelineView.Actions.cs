using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Editor.Beats;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // Komutlar: bırakılan sürükleme → komut, klavye kısayolları, sağ tık menüleri. Her biri TEK komut ya da TEK Batch (= tek geri al adımı).
    public partial class TimelineView
    {
        private static string Sec(long ms) { return (ms / 1000.0).ToString("0.000", CultureInfo.InvariantCulture); }

        // ---------------------------------------------------------------- Menü eylemleri (herkese açık: test ve form kullanabilir)

        public bool DeleteItem(string id)
        {
            return Send("removeItem", new JObject { ["id"] = id }, id + " silindi.");
        }

        public bool MoveItemToPlayhead(string id)
        {
            ItemInfo it = FindInfo(id);
            if (it != null && it.Kind != ItemKind.Effect)
                return SendBatch(new JArray { Cmd("moveClip", new JObject { ["id"] = id, ["startMs"] = PlayheadNow }) }, id + " oynatma kafasına taşındı.");
            return Send("setItem", new JObject { ["id"] = id, ["startMs"] = PlayheadNow }, id + " oynatma kafasına taşındı.");
        }

        public bool AddMarkerAtPlayhead()
        {
            return Send("addMarker", new JObject { ["atMs"] = PlayheadNow }, "İşaret eklendi.");
        }

        /// <summary>G72: test için "İşaret adı" kutusunu kullanıcı yerine yanıtlayan kanca (null = gerçek kutu; null yanıt = Vazgeç).</summary>
        public Func<Marker, MarkerNameChoice> MarkerDialogOverride { get; set; }

        /// <summary>
        /// G72: işarete çift tık → ad kutusu. Kaydet → setMarker (boş = adı kaldır), "İşareti sil" → removeMarker; ikisi de TEK geri al adımı.
        /// Vazgeç ya da ad değişmediyse komut gönderilmez. Dönen değer: belge değişti mi.
        /// </summary>
        public bool EditMarker(string id)
        {
            Marker m = _session == null ? null : _session.Document.FindMarker(id);
            if (m == null) return false;
            string old = m.Label ?? string.Empty;
            string where = id + " · " + (m.AtMs / 1000.0).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',') + " sn";
            MarkerNameChoice choice = MarkerDialogOverride != null ? MarkerDialogOverride(m) : BeatDialogs.AskMarkerName(FindForm(), where, old);
            if (choice == null) return false;
            if (choice.Delete) return Send("removeMarker", new JObject { ["id"] = id }, "İşaret silindi.");
            string label = (choice.Label ?? string.Empty).Trim();
            if (label == old) return false;
            return Send("setMarker", new JObject { ["id"] = id, ["label"] = label }, label.Length == 0 ? "İşaretin adı kaldırıldı." : "İşaretin adı: " + label);
        }

        /// <summary>
        /// Çoğaltma. Efekt: aynı alanlarla (AYNI tohum dahil) bitişinden başlayan kopya; zincirde özgünün hemen altına girer (eski davranış).
        /// Klip/yazı: aynı izde, hemen sağdaki ilk boş yere kopya (ses düzeyi, hız, dönüşüm, yazı biçimi kopyalanır; keyframe/maske/klip efektleri kopyalanmaz).
        /// </summary>
        public bool DuplicateItem(string id)
        {
            return DuplicateIds(new[] { id });
        }

        /// <summary>Ctrl+D: seçili öğeleri çoğaltır (tek Batch).</summary>
        public bool DuplicateSelection()
        {
            if (_session == null || _selected.Count == 0) { Report("Çoğaltmak için önce bir öğe seçin.", true); return false; }
            return DuplicateIds(_selected.ToList());
        }

        private bool DuplicateIds(IList<string> ids)
        {
            ProjectDocument doc = _session.Document;
            var counters = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string p in new[] { "cl", "tx" }) { int n; doc.IdCounters.TryGetValue(p, out n); counters[p] = n; }
            var cmds = new JArray();
            foreach (string id in ids)
            {
                ItemInfo it = FindInfo(id);
                if (it == null) continue;
                if (it.Effect != null)
                {
                    EffectItem item = it.Effect;
                    var args = new JObject
                    {
                        ["effect"] = item.Effect,
                        ["startMs"] = item.StartMs + it.Length,
                        ["params"] = (JObject)item.Params.DeepClone(),
                        ["intensity"] = item.Intensity,
                        ["mix"] = item.Mix,
                        ["seed"] = item.Seed,
                        ["index"] = LaneOf(id) + 1
                    };
                    if (item.Envelope != null) args["envelope"] = EnvelopeJson(item.Envelope, item.Envelope.HoldMs);
                    if (!string.IsNullOrEmpty(item.Label)) args["label"] = item.Label;
                    CarryUntilEnd(args, item);   // G63-b
                    if (ids.Count == 1) return Send("addEffect", args, id + " çoğaltıldı.");
                    cmds.Add(Cmd("addEffect", args));
                }
                else if (it.Clip != null) AddClipCopy(cmds, it, counters);
                else if (it.Text != null) AddTextCopy(cmds, it);
            }
            if (cmds.Count == 0) return false;
            return SendBatch(cmds, ids.Count == 1 ? ids[0] + " çoğaltıldı." : ids.Count + " öğe çoğaltıldı.");
        }

        private void AddClipCopy(JArray cmds, ItemInfo it, Dictionary<string, int> counters)
        {
            ClipItem c = it.Clip;
            long start = Timeline.NearestFreeStart(it.Track, it.End, it.Length, null);
            if (c.Generator != null) { AddGeneratorDuplicate(cmds, it, start, counters); return; }   // G59-b: kaynağı medya değil formül (TAM kopya)
            var add = new JObject { ["track"] = it.Track.Id, ["media"] = c.Media, ["startMs"] = start };
            counters["cl"]++;
            string newId = "cl_" + counters["cl"].ToString(CultureInfo.InvariantCulture);   // kimlik sayaçtan önceden bilinir (belirlenimli)
            AppendClipSource(cmds, c, add, newId);   // G68: donmuş / ters / hız rampalı klip de aynen kurulur

            var set = new JObject { ["id"] = newId };
            if (!c.IsImage && c.Speed != 1.0 && !c.Animations.ContainsKey("speed")) set["speed"] = c.Speed;
            if (c.Volume != 1.0) set["volume"] = c.Volume;
            if (c.FadeInMs > 0) set["fadeInMs"] = c.FadeInMs;
            if (c.FadeOutMs > 0) set["fadeOutMs"] = c.FadeOutMs;
            if (set.Count > 1) cmds.Add(Cmd("setClip", set));
            if (c.Transform != null)
            {
                TransformData t = c.Transform;
                var tr = new JObject { ["id"] = newId };
                if (t.X != 0.5) tr["x"] = t.X;
                if (t.Y != 0.5) tr["y"] = t.Y;
                if (t.Scale != 1.0) tr["scale"] = t.Scale;
                if (t.RotationDeg != 0) tr["rotationDeg"] = t.RotationDeg;
                if (t.Opacity != 1.0) tr["opacity"] = t.Opacity;
                if (t.FlipH) tr["flipH"] = true;
                if (t.FlipV) tr["flipV"] = true;
                if (t.Crop != null && (t.Crop.L != 0 || t.Crop.T != 0 || t.Crop.R != 0 || t.Crop.B != 0))
                    tr["crop"] = new JObject { ["l"] = t.Crop.L, ["t"] = t.Crop.T, ["r"] = t.Crop.R, ["b"] = t.Crop.B };
                if (tr.Count > 1) cmds.Add(Cmd("setTransform", tr));
            }
        }

        /// <summary>
        /// G68: klip kopyasının kaynağını kuran komutlar (çoğaltma ve yapıştırma ortak). Donmuş parçada freezeAtMs, ters klipte reverse gider.
        /// Hız anahtarlı klipte önce 1 ms'lik kaynak aralığıyla eklenir, hız anahtarları yazılır, SONRA gerçek aralık verilir: böylece arada
        /// 1× hızla (rampadan uzun ya da kısa) görünüp komşuya binmez.
        /// </summary>
        private static void AppendClipSource(JArray cmds, ClipItem c, JObject add, string newId)
        {
            if (c.IsImage)
            {
                add["durationMs"] = c.DurationMs.Value;
                if (c.FreezeAtMs.HasValue) add["freezeAtMs"] = c.FreezeAtMs.Value;
                cmds.Add(Cmd("addClip", add));
                return;
            }
            List<Keyframe> speed;
            bool keyed = c.Animations.TryGetValue("speed", out speed) && speed.Count > 0;
            add["inMs"] = c.InMs;
            add["outMs"] = keyed ? c.InMs + 1 : c.OutMs;
            if (c.Reverse) add["reverse"] = true;
            cmds.Add(Cmd("addClip", add));
            if (!keyed) return;
            foreach (Keyframe k in speed)
                cmds.Add(Cmd("setKeyframe", new JObject { ["id"] = newId, ["path"] = "speed", ["tMs"] = k.TMs, ["v"] = k.V, ["ease"] = k.Ease }));
            cmds.Add(Cmd("trimClip", new JObject { ["id"] = newId, ["outMs"] = c.OutMs }));
        }

        private void AddTextCopy(JArray cmds, ItemInfo it)
        {
            TextItem x = it.Text;
            long start = Timeline.NearestFreeStart(it.Track, it.End, it.Length, null);
            var add = new JObject { ["track"] = it.Track.Id, ["text"] = x.Text, ["startMs"] = start, ["durationMs"] = x.DurationMs };
            TransformData t = x.Transform;
            if (t != null)
                add["transform"] = new JObject { ["x"] = t.X, ["y"] = t.Y, ["scale"] = t.Scale, ["rotationDeg"] = t.RotationDeg, ["opacity"] = t.Opacity };
            if (x.Style != null && x.Style.Count > 0) add["style"] = x.Style.DeepClone();
            AddWordsArg(add, x);
            cmds.Add(Cmd("addText", add));
        }

        /// <summary>Kelime kelime altyazı (G44 Words) varsa kopyaya da yazılır: Ctrl+D ve Ctrl+C/V yazıyı TAM kopyalar.</summary>
        internal static void AddWordsArg(JObject addTextArgs, TextItem x)
        {
            if (x.Words == null || x.Words.Count == 0) return;
            var arr = new JArray();
            foreach (TextWord w in x.Words) arr.Add(new JObject { ["text"] = w.Text, ["startMs"] = w.StartMs, ["durationMs"] = w.DurationMs });
            addTextArgs["words"] = arr;
        }

        // ---------------------------------------------------------------- Sil, böl, kombo

        /// <summary>Del: seçili keyframe elmasları varsa yalnız onları, yoksa seçili öğeleri siler (tek Batch).</summary>
        public bool DeleteSelection()
        {
            if (_session == null) return false;
            if (_selectedDiamonds.Count > 0)
            {
                var cmds = new JArray();
                foreach (DiamondRef d in _selectedDiamonds)
                {
                    IAnimatable a = _session.Document.FindAnimatable(d.OwnerId);
                    if (a == null) continue;
                    foreach (KeyValuePair<string, List<Keyframe>> kv in a.Animations.OrderBy(k => k.Key, StringComparer.Ordinal))
                        if (kv.Value.Any(k => k.TMs == d.TMs))
                            cmds.Add(Cmd("removeKeyframe", new JObject { ["id"] = d.OwnerId, ["path"] = kv.Key, ["tMs"] = d.TMs }));
                }
                if (cmds.Count == 0) { _selectedDiamonds.Clear(); return false; }
                int count = _selectedDiamonds.Count;
                bool ok = SendBatch(cmds, count + " keyframe silindi.");
                if (ok) _selectedDiamonds.Clear();
                return ok;
            }
            if (_selected.Count == 0) return false;
            if (_selected.Count == 1) return Send("removeItem", new JObject { ["id"] = _selected[0] }, _selected[0] + " silindi.");
            var del = new JArray();
            foreach (string id in _selected) del.Add(Cmd("removeItem", new JObject { ["id"] = id }));
            return SendBatch(del, _selected.Count + " öğe silindi.");
        }

        /// <summary>
        /// S / "Böl": seçili klip(ler)i oynatma kafasında ikiye böler (tek Batch). Seçim yoksa kafa altındaki en üst klip bölünür.
        /// Kafa klibin içinde değilse anlaşılır mesaj.
        /// </summary>
        public bool SplitSelectedAtPlayhead()
        {
            if (_session == null) return false;
            long at = PlayheadNow;
            ProjectDocument doc = _session.Document;
            var clips = new List<ItemInfo>();
            if (_selected.Count > 0)
            {
                foreach (string id in _selected)
                {
                    ItemInfo it = FindInfo(id);
                    if (it != null && it.Clip != null) clips.Add(it);
                }
                if (clips.Count == 0) { Report("Bölmek için bir klip seçin (S yalnız video, görüntü ve ses kliplerini böler).", true); return false; }
            }
            else
            {
                // en üstteki klip: iz listesinin sonundan başa
                for (int ti = doc.Tracks.Count - 1; ti >= 0 && clips.Count == 0; ti--)
                    foreach (ClipItem c in doc.Tracks[ti].Clips)
                        if (at > c.StartMs && at < Timeline.ClipEndMs(c)) { clips.Add(ItemInfo.ForClip(doc, doc.Tracks[ti], c)); break; }
                if (clips.Count == 0)
                {
                    Report("Bölmek için oynatma kafası bir klibin içinde olmalı (şu an " + Sec(at) + " sn; klipler: " + ClipRangesText(doc) + "). Kafayı bir klibin üstüne getirin ya da klibi seçin.", true);
                    return false;
                }
            }
            int lockedClips = clips.RemoveAll(i => i.Track.Locked);
            if (clips.Count == 0 && lockedClips > 0) { Report("Seçili klip kilitli bir izde: önce izin kilidini açın.", true); return false; }
            var cmds = new JArray();
            foreach (ItemInfo it in clips)
                if (at > it.Start && at < it.End) cmds.Add(Cmd("splitAt", new JObject { ["id"] = it.Id, ["atMs"] = at }));
            if (cmds.Count == 0)
            {
                ItemInfo f = clips[0];
                Report("Oynatma kafası (" + Sec(at) + " sn) seçili klibin içinde değil: " + f.Id + " " + Sec(f.Start) + "–" + Sec(f.End) + " sn. Kafayı klibin içine getirin.", true);
                return false;
            }
            return SendBatch(cmds, cmds.Count == 1 ? clips.First(c => at > c.Start && at < c.End).Id + " " + Sec(at) + " sn'de bölündü." : cmds.Count + " klip " + Sec(at) + " sn'de bölündü.");
        }

        private string ClipRangesText(ProjectDocument doc)
        {
            var parts = new List<string>();
            foreach (Track t in doc.Tracks) foreach (ClipItem c in t.Clips) parts.Add(c.Id + " " + Sec(c.StartMs) + "–" + Sec(Timeline.ClipEndMs(c)));
            return parts.Count == 0 ? "yok" : string.Join(", ", parts.Take(4)) + (parts.Count > 4 ? " …" : "");
        }

        /// <summary>"Kombo yap": seçili ≥ 2 öğeyi groupItems ile bağlar ("Kombo N"; etiket sorulmaz). Zaten bir kombodaki öğe varsa anlaşılır hata.</summary>
        public bool GroupSelected()
        {
            if (_session == null) return false;
            if (_selected.Count < 2) { Report("Kombo için en az iki öğe seçin (Ctrl+tık ya da dikdörtgen seçim).", true); return false; }
            ProjectDocument doc = _session.Document;
            int next;
            doc.IdCounters.TryGetValue("gr", out next);
            string label = "Kombo " + (next + 1).ToString(CultureInfo.InvariantCulture);
            return Send("groupItems", new JObject { ["ids"] = new JArray(_selected.Cast<object>().ToArray()), ["label"] = label }, label + " oluşturuldu (" + _selected.Count + " öğe).");
        }

        /// <summary>"Kombodan çıkar": seçili öğelerin gruplarını çözer (öğeler yerinde kalır).</summary>
        public bool UngroupSelected()
        {
            if (_session == null) return false;
            var groups = new List<ItemGroup>();
            foreach (string id in _selected)
            {
                ItemGroup g = _session.Document.GroupOf(id);
                if (g != null && !groups.Contains(g)) groups.Add(g);
            }
            if (groups.Count == 0) { Report("Seçili öğeler bir kombonun üyesi değil.", true); return false; }
            var cmds = new JArray();
            foreach (ItemGroup g in groups) cmds.Add(Cmd("ungroup", new JObject { ["id"] = g.Id }));
            return SendBatch(cmds, groups.Count == 1 ? groups[0].Id + " çözüldü." : groups.Count + " kombo çözüldü.");
        }

        // ---------------------------------------------------------------- Sürükleme sonuçları

        private void CommitMove(ItemInfo info, List<ItemInfo> moveSet, List<GhostItem> ghosts)
        {
            bool single = moveSet == null || moveSet.Count <= 1;
            if (single)
            {
                GhostItem g = ghosts[0];
                if (info.Kind == ItemKind.Effect)
                {
                    // eski yol (efekt): yatay → setItem, dikey → moveItem, ikisi → tek Batch
                    bool laneChanged = g.Lane != info.Lane;
                    bool startChanged = g.Start != info.Start;
                    if (!laneChanged && !startChanged) { Invalidate(); return; }
                    if (laneChanged && startChanged)
                    {
                        var batch = new JArray
                        {
                            Cmd("moveItem", new JObject { ["id"] = info.Id, ["toIndex"] = g.Lane }),
                            Cmd("setItem", new JObject { ["id"] = info.Id, ["startMs"] = g.Start })
                        };
                        SendBatch(batch, info.Id + " taşındı.");
                    }
                    else if (laneChanged) Send("moveItem", new JObject { ["id"] = info.Id, ["toIndex"] = g.Lane }, info.Id + " satır " + (g.Lane + 1) + "'e taşındı.");
                    else Send("setItem", new JObject { ["id"] = info.Id, ["startMs"] = g.Start }, info.Id + " " + Sec(g.Start) + " sn'ye taşındı.");
                    return;
                }

                long start = g.Start;
                Track target = g.Row.Track;
                if (!g.Ok && !Shift)
                {
                    // binerse en yakın boş yere otur (Shift basılıysa olduğu gibi gönderilir, motor reddeder ve ipucunu söyler)
                    start = Timeline.NearestFreeStart(target, start, info.Length, info.Id);
                }
                bool trackChanged = !ReferenceEquals(target, info.Track);
                if (!trackChanged && start == info.Start) { Invalidate(); return; }
                var args = new JObject { ["id"] = info.Id, ["startMs"] = start };
                if (trackChanged) args["track"] = target.Id;
                SendBatch(new JArray { Cmd("moveClip", args) },
                    info.Id + (trackChanged ? " " + target.Id + " izine, " : " ") + Sec(start) + " sn'ye taşındı" + (start != g.Start ? " (üst üste bineceği için en yakın boş yere oturdu)." : "."));
                return;
            }

            if (ghosts.Any(x => !x.Ok))
            {
                Report("Seçili öğeler bu yere birlikte sığmıyor: başka bir öğeyle üst üste biniyorlar. Boş bir yere bırakın (ya da öğeleri tek tek taşıyın).", true);
                Invalidate();
                return;
            }
            long delta = ghosts[0].Start - ghosts[0].Info.Start;
            if (delta == 0) { Invalidate(); return; }
            // Aynı izde sıralı klipler: ilerideki öğe önce gider (yoksa taşınan öğe henüz yerinde duran komşusuna biner)
            var ordered = delta > 0 ? ghosts.OrderByDescending(x => x.Info.Start).ToList() : ghosts.OrderBy(x => x.Info.Start).ToList();
            var cmds = new JArray();
            foreach (GhostItem g in ordered)
                cmds.Add(g.Info.Kind == ItemKind.Effect
                    ? Cmd("setItem", new JObject { ["id"] = g.Info.Id, ["startMs"] = g.Start })
                    : Cmd("moveClip", new JObject { ["id"] = g.Info.Id, ["startMs"] = g.Start }));
            SendBatch(cmds, ghosts.Count + " öğe " + (delta > 0 ? "+" : "") + (delta / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " sn taşındı.");
        }

        private void CommitResize(ItemInfo it, GhostItem g, bool left)
        {
            if (g.Start == it.Start && g.Length == it.Length) { Invalidate(); return; }
            string msg;
            JArray cmds = ResizeCommands(it, g, left, out msg);
            if (cmds.Count == 0) { Invalidate(); return; }
            // efektin eski yolu (setItem tek komut, Batch değil) aynen
            if (it.Kind == ItemKind.Effect) Send("setItem", (JObject)cmds[0]["args"], msg);
            else SendBatch(cmds, msg);
        }

        /// <summary>
        /// Bir kenar hareketinin (sürükleme ya da Q/W kısayolu) komutları. Klipte sol kenar = trimClip(inMs, keepContentAnimation) + moveClip
        /// (sağ kenar yerinde kalır; animasyon içerikle kalır); sağ kenar = trimClip(outMs). Görüntü/yazı = süre; efekt = zarf tutma süresi (+ startMs).
        /// </summary>
        private JArray ResizeCommands(ItemInfo it, GhostItem g, bool left, out string msg)
        {
            string name = it.Id;
            var cmds = new JArray();

            if (it.Kind == ItemKind.Effect)
            {
                int hold = (int)(g.Length - _origEnvelopeOf(it).AttackMs - _origEnvelopeOf(it).DecayMs);
                var args = new JObject { ["id"] = it.Id, ["envelope"] = EnvelopeJson(_origEnvelopeOf(it), hold) };
                if (left) args["startMs"] = g.Start;
                cmds.Add(Cmd("setItem", args));
                msg = name + " süresi " + (g.Length / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " sn oldu.";
                return cmds;
            }

            if (it.Kind == ItemKind.Text)
            {
                var args = new JObject { ["id"] = it.Id, ["durationMs"] = g.Length };
                if (left) args["startMs"] = g.Start;
                cmds.Add(Cmd("setText", args));
                msg = name + " süresi " + Sec(g.Length) + " sn oldu.";
                return cmds;
            }

            ClipItem c = it.Clip;
            if (it.Kind == ItemKind.ImageClip)
            {
                var trim = Cmd("trimClip", new JObject { ["id"] = it.Id, ["durationMs"] = g.Length });
                if (!left) cmds.Add(trim);
                else
                {
                    var move = Cmd("moveClip", new JObject { ["id"] = it.Id, ["startMs"] = g.Start });
                    // uzatırken önce taşı (yoksa süre sağa uzar ve komşuya biner), kısaltırken önce kısalt
                    if (g.Start < it.Start) { cmds.Add(move); cmds.Add(trim); } else { cmds.Add(trim); cmds.Add(move); }
                }
                msg = name + " süresi " + Sec(g.Length) + " sn oldu.";
                return cmds;
            }

            MediaRef media = _session.Document.FindMedia(c.Media);
            long duration = media != null ? media.DurationMs : long.MaxValue;
            if (c.Reverse) return ReverseResizeCommands(it, g, left, duration, out msg);   // G68
            if (!left)
            {
                // son kırp: zaman çizgisindeki yeni süre kaynakta ne kadar yer kaplar (hız integrali)
                List<Keyframe> keys;
                c.Animations.TryGetValue("speed", out keys);
                long newOut = c.InMs + (long)Math.Round(Animatable.Integrate(c.Speed, keys, g.Length));
                newOut = Math.Max(c.InMs + 1, Math.Min(duration, newOut));
                cmds.Add(Cmd("trimClip", new JObject { ["id"] = it.Id, ["outMs"] = newOut }));
                msg = name + " sonu kırpıldı (kaynak " + Sec(c.InMs) + "–" + Sec(newOut) + " sn).";
            }
            else
            {
                // baş kırp: sağ kenar yerinde kalır → kaynak başı hız kadar kayar, başlangıç aynı kadar zamanda kayar (tek Batch).
                // keepContentAnimation: klibin keyframe'leri ve klip içi efektleri kaynak içeriğe göre yerinde kalır (animasyon "kaymaz").
                long newIn = c.InMs + (long)Math.Round((g.Start - it.Start) * c.Speed);
                newIn = Math.Max(0, Math.Min(c.OutMs - 1, newIn));
                var trim = Cmd("trimClip", new JObject { ["id"] = it.Id, ["inMs"] = newIn, ["keepContentAnimation"] = true });
                var move = Cmd("moveClip", new JObject { ["id"] = it.Id, ["startMs"] = g.Start });
                if (g.Start < it.Start) { cmds.Add(move); cmds.Add(trim); } else { cmds.Add(trim); cmds.Add(move); }
                msg = name + " başı kırpıldı (kaynak " + Sec(newIn) + "–" + Sec(c.OutMs) + " sn).";
            }
            return cmds;
        }

        /// <summary>
        /// G68: ters klipte kenarlar aynadır — ekrandaki BAŞ kaynağın SONUdur. Sağ kenar inMs'i (kaynağın başını), sol kenar outMs'i değiştirir.
        /// </summary>
        private JArray ReverseResizeCommands(ItemInfo it, GhostItem g, bool left, long duration, out string msg)
        {
            ClipItem c = it.Clip;
            var cmds = new JArray();
            if (!left)
            {
                List<Keyframe> keys;
                c.Animations.TryGetValue("speed", out keys);
                long newIn = c.OutMs - (long)Math.Round(Animatable.Integrate(c.Speed, keys, g.Length));
                newIn = Math.Max(0, Math.Min(c.OutMs - 1, newIn));
                cmds.Add(Cmd("trimClip", new JObject { ["id"] = it.Id, ["inMs"] = newIn }));
                msg = it.Id + " (ters) sonu kırpıldı (kaynak " + Sec(newIn) + "–" + Sec(c.OutMs) + " sn).";
            }
            else
            {
                long newOut = c.OutMs - (long)Math.Round((g.Start - it.Start) * c.Speed);
                newOut = Math.Max(c.InMs + 1, Math.Min(duration, newOut));
                var trim = Cmd("trimClip", new JObject { ["id"] = it.Id, ["outMs"] = newOut, ["keepContentAnimation"] = true });
                var move = Cmd("moveClip", new JObject { ["id"] = it.Id, ["startMs"] = g.Start });
                if (g.Start < it.Start) { cmds.Add(move); cmds.Add(trim); } else { cmds.Add(trim); cmds.Add(move); }
                msg = it.Id + " (ters) başı kırpıldı (kaynak " + Sec(c.InMs) + "–" + Sec(newOut) + " sn).";
            }
            return cmds;
        }

        private EnvelopeData _origEnvelopeOf(ItemInfo it)
        {
            return it.Effect != null && it.Effect.Envelope != null ? it.Effect.Envelope : _origEnvelope;
        }

        private void CommitDiamondMove(long deltaMs)
        {
            if (deltaMs == 0) { Invalidate(); return; }
            var diamonds = _selectedDiamonds.ToList();
            // aynı öğede iki elmas birbirinin üstüne basmasın: ilerideki önce (sağa) ya da gerideki önce (sola)
            var ordered = deltaMs > 0 ? diamonds.OrderByDescending(d => d.TMs).ToList() : diamonds.OrderBy(d => d.TMs).ToList();
            var cmds = new JArray();
            foreach (DiamondRef d in ordered)
                cmds.Add(Cmd("moveKeyframe", new JObject { ["id"] = d.OwnerId, ["fromMs"] = d.TMs, ["toMs"] = d.TMs + deltaMs }));
            if (SendBatch(cmds, diamonds.Count + " keyframe " + (deltaMs > 0 ? "+" : "") + (deltaMs / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " sn kaydırıldı."))
            {
                _selectedDiamonds.Clear();
                foreach (DiamondRef d in diamonds) _selectedDiamonds.Add(new DiamondRef { OwnerId = d.OwnerId, TMs = d.TMs + deltaMs });
            }
        }

        private void HeaderClick(Track t, HeaderPart part, Point at)
        {
            RowInfo row = RowOf(t);
            if (row == null || HeaderPartAt(row, at) != part) return;   // fare başka yerde bırakıldı
            if (part == HeaderPart.Mute) Send("setTrack", new JObject { ["id"] = t.Id, ["muted"] = !t.Muted }, t.Id + (t.Muted ? " sesi açıldı." : " sessize alındı."));
            else if (part == HeaderPart.Solo) Send("setTrack", new JObject { ["id"] = t.Id, ["solo"] = !t.Solo }, t.Id + (t.Solo ? " solodan çıktı." : " solo."));
            else if (part == HeaderPart.Delete) RemoveTrack(t.Id);
            else if (part == HeaderPart.Lock) SetTrackLocked(t.Id, !t.Locked);
            else if (part == HeaderPart.Hide) SetTrackHidden(t.Id, !t.Hidden);
        }

        /// <summary>İzi kilitler / kilidi açar (setTrack locked; tek komut = tek geri al).</summary>
        public bool SetTrackLocked(string trackId, bool locked)
        {
            return Send("setTrack", new JObject { ["id"] = trackId, ["locked"] = locked }, trackId + (locked ? " kilitlendi: öğeleri seçilir ama değiştirilemez." : " kilidi açıldı."));
        }

        /// <summary>İzi gizler / gösterir (setTrack hidden; önizlemede ve dışa aktarmada çizilmez).</summary>
        public bool SetTrackHidden(string trackId, bool hidden)
        {
            return Send("setTrack", new JObject { ["id"] = trackId, ["hidden"] = hidden }, trackId + (hidden ? " gizlendi: önizlemede ve dışa aktarmada çizilmez." : " yeniden görünür."));
        }

        /// <summary>Boş izi siler (doluysa motor anlaşılır hata verir).</summary>
        public bool RemoveTrack(string trackId)
        {
            return Send("removeTrack", new JObject { ["id"] = trackId }, trackId + " silindi.");
        }

        /// <summary>İzi listede başka sıraya taşır (0 = en alttaki; ekranda en alttaki).</summary>
        private void CommitTrackMove(Track t, int docIndex)
        {
            if (_session.Document.Tracks.IndexOf(t) == docIndex) return;
            Send("moveTrack", new JObject { ["id"] = t.Id, ["index"] = docIndex }, t.Id + " yeni sıraya taşındı.");
        }

        // ---------------------------------------------------------------- Menüler

        // ---------------------------------------------------------------- Klavye

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_session == null) return;
            if (e.KeyCode == Keys.Escape && _mode != DragMode.None) { CancelDrag(); e.Handled = true; return; }
            string action = _shortcuts.Resolve(e.KeyData);
            ShortcutAction def = action == null ? null : ShortcutMap.Find(action);
            if (def != null && def.TimelineScoped && RunShortcutAction(action)) e.Handled = true;
        }

        /// <summary>+ / −: oynatma kafasının ekrandaki yeri sabit kalacak şekilde yakınlaştırır.</summary>
        private void ZoomAroundPlayhead(double factor)
        {
            long head = PlayheadNow;
            int x = XAtMs(head);
            if (x < ContentLeft || x >= CanvasWidth) x = ContentLeft + TimeAreaWidth / 2;
            long underX = head;
            PixelsPerSecond = _pps * factor;
            ScrollMs = underX - (long)Math.Round((x - ContentLeft) * 1000.0 / _pps);
        }

        /// <summary>Ok tuşları ve Delete/S/D gibi tuşlar sistem tarafından yutulmasın (UserControl ok tuşlarını odak gezintisi sayar).</summary>
        protected override bool IsInputKey(Keys keyData)
        {
            string action = _shortcuts.Resolve(keyData);
            ShortcutAction def = action == null ? null : ShortcutMap.Find(action);
            if (def != null && def.TimelineScoped) return true;
            return base.IsInputKey(keyData);
        }
    }
}
