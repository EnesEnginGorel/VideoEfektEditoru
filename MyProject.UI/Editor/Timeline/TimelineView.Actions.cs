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
            return Send("removeItem", new JObject { ["id"] = id }, UiText.F("timeline.deleted", ItemName(FindInfo(id))));
        }

        public bool MoveItemToPlayhead(string id)
        {
            ItemInfo it = FindInfo(id);
            if (it != null && it.Kind != ItemKind.Effect)
                return SendBatch(new JArray { Cmd("moveClip", new JObject { ["id"] = id, ["startMs"] = PlayheadNow }) }, UiText.F("timeline.movedToPlayhead", ItemName(FindInfo(id))));
            return Send("setItem", new JObject { ["id"] = id, ["startMs"] = PlayheadNow }, UiText.F("timeline.movedToPlayhead", ItemName(FindInfo(id))));
        }

        public bool AddMarkerAtPlayhead()
        {
            return Send("addMarker", new JObject { ["atMs"] = PlayheadNow }, UiText.T("timeline.markerAdded"));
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
            string where = UiText.F("timeline.atSeconds", id, UiText.Number(m.AtMs / 1000.0, "0.00"));
            MarkerNameChoice choice = MarkerDialogOverride != null ? MarkerDialogOverride(m) : BeatDialogs.AskMarkerName(FindForm(), where, old);
            if (choice == null) return false;
            if (choice.Delete) return Send("removeMarker", new JObject { ["id"] = id }, UiText.T("timeline.markerDeleted"));
            string label = (choice.Label ?? string.Empty).Trim();
            if (label == old) return false;
            return Send("setMarker", new JObject { ["id"] = id, ["label"] = label }, label.Length == 0 ? UiText.T("timeline.markerUnnamed") : UiText.F("timeline.markerNamed", label));
        }

        /// <summary>
        /// Çoğaltma: TAM kopya (tohum, keyframe, maske, karışım, modülatör ve klip efektleri dahil), özgünün kendi katmanında hemen arkasına. Yer
        /// doluysa üstüne yeni katman açılır. Birden çok öğede aralarındaki düzen korunur (hepsi seçimin toplam süresi kadar sağa).
        /// "Sona kadar" süren ya da zaman çizgisinin sonunda biten efektin arkasında yer yoktur: kopya AYNI başlangıçta, bir üst katmanda.
        /// </summary>
        public bool DuplicateItem(string id)
        {
            return DuplicateIds(new[] { id });
        }

        /// <summary>Ctrl+D: seçili öğeleri çoğaltır (tek Batch).</summary>
        public bool DuplicateSelection()
        {
            if (_session == null || _selected.Count == 0) { Report(UiText.T("timeline.duplicateNeedsItem"), true); return false; }
            return DuplicateIds(_selected.ToList());
        }

        private bool DuplicateIds(IList<string> ids)
        {
            List<ItemInfo> items = ids.Select(FindInfo).Where(i => i != null).ToList();
            if (items.Count == 0) return false;
            if (items.Any(i => i.Track.Locked)) { Report(UiText.T("timeline.dropLocked"), true); return false; }
            long shift = items.Max(i => i.End) - items.Min(i => i.Start);
            long limit = Math.Max(Timeline.EffectStartLimitMs(_session.Document), items.Where(i => i.Effect == null).Select(i => i.End + shift).DefaultIfEmpty(0).Max());
            // Her öğenin hemen arkası boşsa kopya oraya konur. Birinin arkası doluysa (ör. art arda duran A ve B seçili) kopyalar blok olarak
            // seçimin sonuna gider: A B A' B'. Sona kadar süren ya da sonda biten efektin kopyası her durumda aynı anda, üst katmandadır.
            long effectLimit = Timeline.EffectStartLimitMs(_session.Document);
            Func<ItemInfo, bool> pinned = i => i.Effect != null && (i.Effect.UntilEnd || i.End >= effectLimit);
            bool each = items.Where(i => !pinned(i)).All(i => LayerCommands.IsFree(i.Track, i.End, i.Length));
            var copies = items.Select(i => new LayerCommands.Copy
            {
                TrackId = i.Track.Id, TrackKind = i.Track.Kind, Length = i.Length, Clip = i.Clip, Text = i.Text, Effect = i.Effect,
                Start = pinned(i) ? i.Start : each ? i.End : i.Effect != null && i.Start + shift >= limit ? i.Start : i.Start + shift
            });
            JArray cmds = LayerCommands.AddCopies(_session.Document, copies, new List<string>());
            return SendBatch(cmds, items.Count == 1 ? UiText.F("timeline.duplicated", ItemName(items[0])) : UiText.F("timeline.duplicatedMany", items.Count));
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
                bool ok = SendBatch(cmds, UiText.F("timeline.keyframesDeleted", count));
                if (ok) _selectedDiamonds.Clear();
                return ok;
            }
            if (_selected.Count == 0) return false;
            if (_selected.Count == 1) return Send("removeItem", new JObject { ["id"] = _selected[0] }, UiText.F("timeline.deleted", ItemName(FindInfo(_selected[0]))));
            var del = new JArray();
            foreach (string id in _selected) del.Add(Cmd("removeItem", new JObject { ["id"] = id }));
            return SendBatch(del, UiText.F("timeline.itemsDeleted", _selected.Count));
        }

        /// <summary>
        /// S / "Böl": seçili klip ve yazıları oynatma kafasında ikiye böler (tek Batch). Seçim yoksa kafa altındaki en üst klip bölünür.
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
                    if (it != null && it.Kind != ItemKind.Effect) clips.Add(it);
                }
                if (clips.Count == 0) { Report(UiText.T("timeline.splitNeedsClip"), true); return false; }
            }
            else
            {
                // en üstteki klip: iz listesinin sonundan başa
                for (int ti = doc.Tracks.Count - 1; ti >= 0 && clips.Count == 0; ti--)
                    foreach (ClipItem c in doc.Tracks[ti].Clips)
                        if (at > c.StartMs && at < Timeline.ClipEndMs(c)) { clips.Add(ItemInfo.ForClip(doc, doc.Tracks[ti], c)); break; }
                if (clips.Count == 0)
                {
                    Report(UiText.F("timeline.splitNeedsPlayhead", Sec(at), ClipRangesText(doc)), true);
                    return false;
                }
            }
            int lockedClips = clips.RemoveAll(i => i.Track.Locked);
            if (clips.Count == 0 && lockedClips > 0) { Report(UiText.T("timeline.selectedClipLocked"), true); return false; }
            var cmds = new JArray();
            foreach (ItemInfo it in clips)
                if (at > it.Start && at < it.End) cmds.Add(Cmd("splitAt", new JObject { ["id"] = it.Id, ["atMs"] = at }));
            if (cmds.Count == 0)
            {
                ItemInfo f = clips[0];
                Report(UiText.F("timeline.playheadOutsideSelected", Sec(at), ItemName(f), Sec(f.Start), Sec(f.End)), true);
                return false;
            }
            return SendBatch(cmds, cmds.Count == 1 ? UiText.F("timeline.splitOne", ItemName(clips.First(c => at > c.Start && at < c.End)), Sec(at)) : UiText.F("timeline.splitAt", cmds.Count, Sec(at)));
        }

        private string ClipRangesText(ProjectDocument doc)
        {
            var parts = new List<string>();
            foreach (Track t in doc.Tracks) foreach (ClipItem c in t.Clips) parts.Add(ClipTitle(c) + " " + Sec(c.StartMs) + "–" + Sec(Timeline.ClipEndMs(c)));
            return parts.Count == 0 ? UiText.T("timeline.noneList") : string.Join(", ", parts.Take(4)) + (parts.Count > 4 ? " …" : "");
        }

        /// <summary>"Kombo yap": seçili ≥ 2 öğeyi groupItems ile bağlar ("Kombo N"; etiket sorulmaz). Zaten bir kombodaki öğe varsa anlaşılır hata.</summary>
        public bool GroupSelected()
        {
            if (_session == null) return false;
            if (_selected.Count < 2) { Report(UiText.T("timeline.comboNeedsTwo"), true); return false; }
            ProjectDocument doc = _session.Document;
            int next;
            doc.IdCounters.TryGetValue("gr", out next);
            string label = UiText.F("timeline.comboLabel", (next + 1).ToString(CultureInfo.InvariantCulture));
            return Send("groupItems", new JObject { ["ids"] = new JArray(_selected.Cast<object>().ToArray()), ["label"] = label }, UiText.F("timeline.comboCreated", label, _selected.Count));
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
            if (groups.Count == 0) { Report(UiText.T("timeline.notInCombo"), true); return false; }
            var cmds = new JArray();
            foreach (ItemGroup g in groups) cmds.Add(Cmd("ungroup", new JObject { ["id"] = g.Id }));
            return SendBatch(cmds, groups.Count == 1 && !string.IsNullOrEmpty(groups[0].Label) ? UiText.F("timeline.ungrouped", groups[0].Label) : UiText.F("timeline.ungroupedMany", groups.Count));
        }

        // ---------------------------------------------------------------- Sürükleme sonuçları

        private void CommitMove(ItemInfo info, List<ItemInfo> moveSet, List<GhostItem> ghosts, LayerDrop drop)
        {
            if (drop != null && (drop.Kind == LayerDropKind.Into || drop.Kind == LayerDropKind.New)) { CommitLayerMove(info, ghosts, drop); return; }
            if (moveSet == null || moveSet.Count <= 1)
            {
                // kendi katmanında: yalnız zaman. Dolu yere bırakıldıysa hayalet zaten en yakın boş yerde duruyor.
                GhostItem g = ghosts[0];
                if (g.Start == info.Start) { Invalidate(); return; }
                SendLayer(ShiftCommands(ghosts, g.Start - info.Start),
                    () => UiText.F("timeline.movedToTime", ItemName(info), Sec(g.Start)) + (g.Snapped ? UiText.T("timeline.snappedToFree") : ""));
                return;
            }

            if (ghosts.Any(x => !x.Ok))
            {
                Report(UiText.T("timeline.groupDoesNotFit"), true);
                Invalidate();
                return;
            }
            long delta = ghosts[0].Start - ghosts[0].Info.Start;
            if (delta == 0) { Invalidate(); return; }
            SendLayer(ShiftCommands(ghosts, delta),
                () => UiText.F("timeline.movedMany", ghosts.Count, (delta > 0 ? "+" : ""), (delta / 1000.0).ToString("0.000", CultureInfo.InvariantCulture)));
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
            string name = ItemName(it);
            var cmds = new JArray();

            if (it.Kind == ItemKind.Effect)
            {
                int hold = (int)(g.Length - _origEnvelopeOf(it).AttackMs - _origEnvelopeOf(it).DecayMs);
                var args = new JObject { ["id"] = it.Id, ["envelope"] = EnvelopeJson(_origEnvelopeOf(it), hold) };
                if (left) args["startMs"] = g.Start;
                cmds.Add(Cmd("setItem", args));
                msg = UiText.F("timeline.durationNow", name, (g.Length / 1000.0).ToString("0.00", CultureInfo.InvariantCulture));
                return cmds;
            }

            if (it.Kind == ItemKind.Text)
            {
                var args = new JObject { ["id"] = it.Id, ["durationMs"] = g.Length };
                if (left) args["startMs"] = g.Start;
                cmds.Add(Cmd("setText", args));
                msg = UiText.F("timeline.durationNow", name, Sec(g.Length));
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
                msg = UiText.F("timeline.durationNow", name, Sec(g.Length));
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
                msg = UiText.F("timeline.trimmedEnd", name, Sec(c.InMs), Sec(newOut));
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
                msg = UiText.F("timeline.trimmedStart", name, Sec(newIn), Sec(c.OutMs));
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
                msg = UiText.F("timeline.trimmedEndReverse", ItemName(it), Sec(newIn), Sec(c.OutMs));
            }
            else
            {
                long newOut = c.OutMs - (long)Math.Round((g.Start - it.Start) * c.Speed);
                newOut = Math.Max(c.InMs + 1, Math.Min(duration, newOut));
                var trim = Cmd("trimClip", new JObject { ["id"] = it.Id, ["outMs"] = newOut, ["keepContentAnimation"] = true });
                var move = Cmd("moveClip", new JObject { ["id"] = it.Id, ["startMs"] = g.Start });
                if (g.Start < it.Start) { cmds.Add(move); cmds.Add(trim); } else { cmds.Add(trim); cmds.Add(move); }
                msg = UiText.F("timeline.trimmedStartReverse", ItemName(it), Sec(c.InMs), Sec(newOut));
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
            if (SendBatch(cmds, UiText.F("timeline.slipped", diamonds.Count, (deltaMs > 0 ? "+" : ""), (deltaMs / 1000.0).ToString("0.000", CultureInfo.InvariantCulture))))
            {
                _selectedDiamonds.Clear();
                foreach (DiamondRef d in diamonds) _selectedDiamonds.Add(new DiamondRef { OwnerId = d.OwnerId, TMs = d.TMs + deltaMs });
            }
        }

        private void HeaderClick(Track t, HeaderPart part, Point at)
        {
            RowInfo row = RowOf(t);
            if (row == null || HeaderPartAt(row, at) != part) return;   // fare başka yerde bırakıldı
            if (part == HeaderPart.Mute) Send("setTrack", new JObject { ["id"] = t.Id, ["muted"] = !t.Muted }, t.Muted ? UiText.F("timeline.unmuted", TrackName(t)) : UiText.F("timeline.muted", TrackName(t)));
            else if (part == HeaderPart.Solo) Send("setTrack", new JObject { ["id"] = t.Id, ["solo"] = !t.Solo }, t.Solo ? UiText.F("timeline.unsoloed", TrackName(t)) : UiText.F("timeline.soloed", TrackName(t)));
            else if (part == HeaderPart.Delete) RemoveTrack(t.Id);
            else if (part == HeaderPart.Add) { Rectangle r = HeaderButton(row, part); RequestAdd(t, PlayheadNow, new Point(r.Left, r.Bottom)); }
            else if (part == HeaderPart.Lock) SetTrackLocked(t.Id, !t.Locked);
            else if (part == HeaderPart.Hide) SetTrackHidden(t.Id, !t.Hidden);
        }

        /// <summary>İzi kilitler / kilidi açar (setTrack locked; tek komut = tek geri al).</summary>
        public bool SetTrackLocked(string trackId, bool locked)
        {
            return Send("setTrack", new JObject { ["id"] = trackId, ["locked"] = locked }, locked ? UiText.F("timeline.locked", TrackNameOf(trackId)) : UiText.F("timeline.unlocked", TrackNameOf(trackId)));
        }

        /// <summary>İzi gizler / gösterir (setTrack hidden; önizlemede ve dışa aktarmada çizilmez).</summary>
        public bool SetTrackHidden(string trackId, bool hidden)
        {
            return Send("setTrack", new JObject { ["id"] = trackId, ["hidden"] = hidden }, hidden ? UiText.F("timeline.hidden", TrackNameOf(trackId)) : UiText.F("timeline.shown", TrackNameOf(trackId)));
        }

        /// <summary>Boş izi siler (doluysa motor anlaşılır hata verir).</summary>
        public bool RemoveTrack(string trackId)
        {
            return Send("removeTrack", new JObject { ["id"] = trackId }, UiText.F("timeline.deleted", TrackNameOf(trackId)));
        }

        /// <summary>İzi listede başka sıraya taşır (0 = en alttaki; ekranda en alttaki).</summary>
        private void CommitTrackMove(Track t, int docIndex)
        {
            if (_session.Document.Tracks.IndexOf(t) == docIndex) return;
            Send("moveTrack", new JObject { ["id"] = t.Id, ["index"] = docIndex }, UiText.F("timeline.reordered", TrackName(t)));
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
