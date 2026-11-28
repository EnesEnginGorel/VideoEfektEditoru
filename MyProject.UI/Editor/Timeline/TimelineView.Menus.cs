using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G43-c: sağ tık menüleri tam. Öğede, boş alanda ve iz başlığında. Kısayollar menü maddesinin sağında yazar (ShortcutMap'ten);
    // menüler tema renginde (ThemeToolStripRenderer). Her madde bir komut/Batch: tek Ctrl+Z.
    public partial class TimelineView
    {
        private readonly Dictionary<string, double> _volumeBeforeMute = new Dictionary<string, double>(StringComparer.Ordinal);

        private ToolStripMenuItem Item(ToolStripItemCollection items, string text, string shortcutAction, Action click, bool enabled = true)
        {
            var mi = new ToolStripMenuItem(text) { Enabled = enabled };
            mi.Click += (s, e) => click();
            if (shortcutAction != null)
            {
                string keys = _shortcuts.Describe(shortcutAction);
                if (keys != "—") mi.ShortcutKeyDisplayString = keys;
            }
            items.Add(mi);
            return mi;
        }

        private ContextMenuStrip NewMenu()
        {
            var menu = new ContextMenuStrip();
            ThemeToolStripRenderer.Style(menu);
            return menu;
        }

        /// <summary>Şu an açık sağ tık menüsü (test gerçek tıklamayı ona gönderir; kapalıysa null).</summary>
        public ContextMenuStrip OpenMenu { get; private set; }

        private void ShowMenu(ContextMenuStrip menu, Point at)
        {
            menu.Closed += (s, e) =>
            {
                if (OpenMenu == menu) OpenMenu = null;   // G68
                BeginInvoke(new Action(menu.Dispose));
            };
            OpenMenu = menu;
            menu.Show(this, at);
        }

        private void ShowItemMenu(string id, Point at) { ShowMenu(BuildItemMenu(id), at); }
        private void ShowHeaderMenu(Point at) { ShowMenu(BuildHeaderMenu(at), at); }
        private void ShowEmptyMenu(Point at) { ShowMenu(BuildEmptyMenu(at), at); }

        /// <summary>Öğeye sağ tık menüsü (test de madde listesini okur; gösterilmez).</summary>
        public ContextMenuStrip BuildItemMenu(string id)
        {
            ContextMenuStrip menu = NewMenu();
            ItemInfo it = FindInfo(id);
            if (it != null && !IsSelected(id)) SetSelection(new[] { id });
            bool clip = it != null && it.Clip != null;
            bool videoClip = it != null && it.Kind == ItemKind.VideoClip;
            bool audible = clip && it.Kind != ItemKind.ImageClip;
            bool locked = it != null && it.Track.Locked;
            ToolStripItemCollection m = menu.Items;
            Item(m, "Kes", ShortcutMap.Cut, () => CutSelection(), !locked);
            Item(m, "Kopyala", ShortcutMap.Copy, () => CopySelection());
            Item(m, "Yapıştır (kafaya)", ShortcutMap.Paste, () => PasteAtPlayhead(), ClipboardCount > 0);
            m.Add(new ToolStripSeparator());
            Item(m, "Böl", ShortcutMap.Split, () => SplitSelectedAtPlayhead(), clip && !locked);
            Item(m, "Solu sil (kafanın solunu at)", ShortcutMap.TrimStart, () => TrimToPlayhead(true), !locked);
            Item(m, "Sağı sil (kafanın sağını at)", ShortcutMap.TrimEnd, () => TrimToPlayhead(false), !locked);
            m.Add(new ToolStripSeparator());
            Item(m, "Sil", ShortcutMap.Delete, () => { if (_selected.Count > 1 && IsSelected(id)) DeleteSelection(); else DeleteItem(id); }, !locked);
            Item(m, "Dalgalı sil", ShortcutMap.RippleDelete, () => { if (!IsSelected(id)) SetSelection(new[] { id }); RippleDeleteSelection(); }, !locked);
            m.Add(new ToolStripSeparator());
            Item(m, _keyframeAtPlayheadIsSet(it) ? "Keyframe kaldır" : "Keyframe ekle", ShortcutMap.ToggleKeyframe, () => ToggleKeyframeAtPlayhead());
            var speed = new ToolStripMenuItem("Hız") { Enabled = clip && it.Kind != ItemKind.ImageClip && !locked };
            foreach (double sp in new[] { 0.5, 1.0, 1.5, 2.0 })
            {
                double v = sp;
                Item(speed.DropDownItems, v.ToString("0.#", CultureInfo.InvariantCulture) + "×", null, () => SetSpeedOfSelection(v));
            }
            m.Add(speed);
            if (videoClip) Item(m, "Sesi ayır", null, () => DetachAudio(id), !locked);
            if (videoClip) Item(m, "Kareyi dondur", null, () => FreezeAtPlayhead(id), !locked);   // G68
            // G68: temalı menüde onay sütunu yok: açık olan durum yazıda "✓" ile görünür
            if (clip && it.Kind != ItemKind.ImageClip) Item(m, it.Clip.Reverse ? "Ters oynat ✓" : "Ters oynat", null, () => ToggleReverseSelection(id), !locked).Checked = it.Clip.Reverse;
            Item(m, "Sessize al / sesi aç", null, () => ToggleMuteSelection(), audible && !locked);
            Item(m, "Çoğalt", ShortcutMap.Duplicate, () => { if (_selected.Count > 1 && IsSelected(id)) DuplicateSelection(); else DuplicateItem(id); }, !locked);
            m.Add(new ToolStripSeparator());
            bool canGroup = _selected.Count >= 2 && _selected.All(x => _session.Document.GroupOf(x) == null);
            Item(m, "Kombo yap", ShortcutMap.Group, () => GroupSelected(), canGroup);
            Item(m, "Kombodan çıkar", ShortcutMap.Ungroup, () => UngroupSelected(), _selected.Any(x => _session.Document.GroupOf(x) != null));
            Item(m, "Oynatma kafasına taşı", null, () => MoveItemToPlayhead(id), !locked);
            return menu;
        }

        private bool _keyframeAtPlayheadIsSet(ItemInfo it)
        {
            if (it == null) return false;
            long local = PlayheadNow - it.Start;
            return it.Anim != null && it.Anim.Animations.Values.Any(keys => keys.Any(k => k.TMs == local));
        }

        /// <summary>Boş alana sağ tık menüsü: Yapıştır · Boşluğu kapat · İz ekle ▸.</summary>
        public ContextMenuStrip BuildEmptyMenu(Point at)
        {
            ContextMenuStrip menu = NewMenu();
            Item(menu.Items, "Yapıştır (kafaya)", ShortcutMap.Paste, () => PasteAtPlayhead(), ClipboardCount > 0);
            Item(menu.Items, "Boşluğu kapat (kafadaki boşluk)", ShortcutMap.CloseGap, () => CloseGapAtPlayhead());
            AddTrackSubmenu(menu.Items);
            return menu;
        }

        private void AddTrackSubmenu(ToolStripItemCollection items)
        {
            var add = new ToolStripMenuItem("İz ekle");
            Item(add.DropDownItems, "Video izi", null, () => Send("addTrack", new JObject { ["kind"] = "video" }, "Video izi eklendi."));
            Item(add.DropDownItems, "Ses izi", null, () => Send("addTrack", new JObject { ["kind"] = "audio" }, "Ses izi eklendi."));
            Item(add.DropDownItems, "Yazı izi", null, () => Send("addTrack", new JObject { ["kind"] = "text" }, "Yazı izi eklendi."));
            Item(add.DropDownItems, "Efekt izi", null, () => Send("addTrack", new JObject { ["kind"] = "effects" }, "Efekt izi eklendi."));
            items.Add(add);
        }

        /// <summary>İz başlığına sağ tık menüsü: Kilitle · Gizle · Sessiz · Solo · İz ekle ▸ · Bu boş izi sil.</summary>
        public ContextMenuStrip BuildHeaderMenu(Point at)
        {
            ContextMenuStrip menu = NewMenu();
            RowInfo row = RowAtY(at.Y);
            Track t = row != null ? row.Track : null;
            if (t != null)
            {
                string id = t.Id;
                Item(menu.Items, t.Locked ? "Kilidi aç" : "Kilitle", null, () => SetTrackLocked(id, !t.Locked));
                Item(menu.Items, t.Hidden ? "Göster" : "Gizle", null, () => SetTrackHidden(id, !t.Hidden), t.Kind != ProjectDocument.AudioKind);
                Item(menu.Items, t.Muted ? "Sesi aç" : "Sessiz", null, () => Send("setTrack", new JObject { ["id"] = id, ["muted"] = !t.Muted }, id + (t.Muted ? " sesi açıldı." : " sessize alındı.")), t.HasAudioSettings);
                Item(menu.Items, t.Solo ? "Solodan çık" : "Solo", null, () => Send("setTrack", new JObject { ["id"] = id, ["solo"] = !t.Solo }, id + (t.Solo ? " solodan çıktı." : " solo.")), t.HasAudioSettings);
                menu.Items.Add(new ToolStripSeparator());
            }
            AddTrackSubmenu(menu.Items);
            if (t != null && TrackIsEmpty(t) && CanDeleteTrack(t))
            {
                string id = t.Id;
                menu.Items.Add(new ToolStripSeparator());
                Item(menu.Items, "Bu boş izi sil", null, () => RemoveTrack(id));
            }
            return menu;
        }

        // ---------------------------------------------------------------- Menü eylemleri

        /// <summary>Hız ▸ 0,5× / 1× / 1,5× / 2×: seçili video/ses kliplerine setClip speed (tek Batch). Hızı anahtarlı klipte motor reddeder.</summary>
        public bool SetSpeedOfSelection(double speed)
        {
            if (_session == null) return false;
            var cmds = new JArray();
            foreach (string id in _selected)
            {
                ItemInfo it = FindInfo(id);
                if (it != null && it.Clip != null && !it.Clip.IsImage) cmds.Add(Cmd("setClip", new JObject { ["id"] = id, ["speed"] = speed }));
            }
            if (cmds.Count == 0) { Report("Hız için video ya da ses klibi seçin (görüntü klibinin hızı yok).", true); return false; }
            return SendBatch(cmds, cmds.Count + " klibin hızı " + speed.ToString("0.##", CultureInfo.InvariantCulture) + "× oldu.");
        }

        /// <summary>Sessize al: ses 0'a iner (eski düzey hatırlanır); sessizdeyse hatırlanan düzeye (yoksa 1) döner. Seçili video/ses klipleri, tek Batch.</summary>
        public bool ToggleMuteSelection()
        {
            if (_session == null) return false;
            var cmds = new JArray();
            foreach (string id in _selected)
            {
                ItemInfo it = FindInfo(id);
                if (it == null || it.Clip == null || it.Clip.IsImage) continue;
                double v = it.Clip.Volume;
                if (v > 0) { _volumeBeforeMute[id] = v; cmds.Add(Cmd("setClip", new JObject { ["id"] = id, ["volume"] = 0 })); }
                else
                {
                    double back;
                    if (!_volumeBeforeMute.TryGetValue(id, out back) || back <= 0) back = 1.0;
                    cmds.Add(Cmd("setClip", new JObject { ["id"] = id, ["volume"] = back }));
                }
            }
            if (cmds.Count == 0) { Report("Sessize almak için video ya da ses klibi seçin.", true); return false; }
            return SendBatch(cmds, cmds.Count + " klibin sesi değişti (sessize alma açılıp kapanır).");
        }
    }
}
