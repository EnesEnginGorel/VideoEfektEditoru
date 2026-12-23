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

        /// <summary>"Değiştir…": klibin dosyası değişsin (dosya seçimi ve içe aktarma formda).</summary>
        public event Action<string> ReplaceRequested;
        public static string ReplaceText { get { return UiText.T("menu.replaceMedia"); } }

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
            Item(m, UiText.T("menu.cut"), ShortcutMap.Cut, () => CutSelection(), !locked);
            Item(m, UiText.T("menu.copy"), ShortcutMap.Copy, () => CopySelection());
            Item(m, UiText.T("menu.pasteAtPlayhead"), ShortcutMap.Paste, () => PasteAtPlayhead(), ClipboardCount > 0);
            m.Add(new ToolStripSeparator());
            if (clip && it.Clip.Generator == null) Item(m, ReplaceText, null, () => { var h = ReplaceRequested; if (h != null) h(id); }, !locked);   // G97 §B
            Item(m, UiText.T("menu.split"), ShortcutMap.Split, () => SplitSelectedAtPlayhead(), it != null && it.Kind != ItemKind.Effect && !locked);
            Item(m, UiText.T("menu.deleteLeft"), ShortcutMap.TrimStart, () => TrimToPlayhead(true), !locked);
            Item(m, UiText.T("menu.deleteRight"), ShortcutMap.TrimEnd, () => TrimToPlayhead(false), !locked);
            m.Add(new ToolStripSeparator());
            Item(m, UiText.T("common.delete"), ShortcutMap.Delete, () => { if (_selected.Count > 1 && IsSelected(id)) DeleteSelection(); else DeleteItem(id); }, !locked);
            Item(m, UiText.T("menu.rippleDelete"), ShortcutMap.RippleDelete, () => { if (!IsSelected(id)) SetSelection(new[] { id }); RippleDeleteSelection(); }, !locked);
            m.Add(new ToolStripSeparator());
            Item(m, _keyframeAtPlayheadIsSet(it) ? UiText.T("menu.removeKeyframe") : UiText.T("menu.addKeyframe"), ShortcutMap.ToggleKeyframe, () => ToggleKeyframeAtPlayhead());
            var speed = new ToolStripMenuItem(UiText.T("timeline.speed")) { Enabled = clip && it.Kind != ItemKind.ImageClip && !locked };
            foreach (double sp in new[] { 0.5, 1.0, 1.5, 2.0 })
            {
                double v = sp;
                Item(speed.DropDownItems, v.ToString("0.#", CultureInfo.InvariantCulture) + "×", null, () => SetSpeedOfSelection(v));
            }
            m.Add(speed);
            if (videoClip) Item(m, UiText.T("menu.detachAudio"), null, () => DetachAudio(id), !locked);
            if (videoClip) Item(m, UiText.T("menu.freezeFrame"), null, () => FreezeAtPlayhead(id), !locked);   // G68
            // G68: temalı menüde onay sütunu yok: açık olan durum yazıda "✓" ile görünür
            if (clip && it.Kind != ItemKind.ImageClip) Item(m, it.Clip.Reverse ? UiText.T("menu.reverseChecked") : UiText.T("menu.reverse"), null, () => ToggleReverseSelection(id), !locked).Checked = it.Clip.Reverse;
            Item(m, UiText.T("menu.toggleMute"), null, () => ToggleMuteSelection(), audible && !locked);
            Item(m, UiText.T("menu.duplicate"), ShortcutMap.Duplicate, () => { if (_selected.Count > 1 && IsSelected(id)) DuplicateSelection(); else DuplicateItem(id); }, !locked);
            m.Add(new ToolStripSeparator());
            Item(m, UiText.T("timeline.layerUp"), ShortcutMap.LayerUp, () => MoveSelectionOneLayer(true), CanMoveLayer(true));   // G96
            Item(m, UiText.T("timeline.layerDown"), ShortcutMap.LayerDown, () => MoveSelectionOneLayer(false), CanMoveLayer(false));
            m.Add(new ToolStripSeparator());
            bool canGroup = _selected.Count >= 2 && _selected.All(x => _session.Document.GroupOf(x) == null);
            Item(m, UiText.T("menu.group"), ShortcutMap.Group, () => GroupSelected(), canGroup);
            Item(m, UiText.T("menu.ungroup"), ShortcutMap.Ungroup, () => UngroupSelected(), _selected.Any(x => _session.Document.GroupOf(x) != null));
            Item(m, UiText.T("combo.menuSave"), ShortcutMap.SaveCombo, () => RequestSaveCombo());   // G89
            Item(m, UiText.T("menu.moveToPlayhead"), null, () => MoveItemToPlayhead(id), !locked);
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
            Item(menu.Items, UiText.T("menu.pasteAtPlayhead"), ShortcutMap.Paste, () => PasteAtPlayhead(), ClipboardCount > 0);
            Item(menu.Items, UiText.T("menu.closeGap"), ShortcutMap.CloseGap, () => CloseGapAtPlayhead());
            AddTrackSubmenu(menu.Items);
            return menu;
        }

        private void AddTrackSubmenu(ToolStripItemCollection items)
        {
            var add = new ToolStripMenuItem(UiText.T("menu.addTrack"));
            AddLayerItems(add.DropDownItems);
            items.Add(add);
        }

        private void AddLayerItems(ToolStripItemCollection items)
        {
            Item(items, UiText.T("menu.videoTrack"), null, () => Send("addTrack", new JObject { ["kind"] = "video" }, UiText.T("menu.videoTrackAdded")));
            Item(items, UiText.T("menu.audioTrack"), null, () => Send("addTrack", new JObject { ["kind"] = "audio" }, UiText.T("menu.audioTrackAdded")));
            Item(items, UiText.T("menu.textTrack"), null, () => Send("addTrack", new JObject { ["kind"] = "text" }, UiText.T("menu.textTrackAdded")));
            Item(items, UiText.T("menu.effectTrack"), null, () => Send("addTrack", new JObject { ["kind"] = "effects" }, UiText.T("menu.effectTrackAdded")));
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
                Item(menu.Items, t.Locked ? UiText.T("menu.unlock") : UiText.T("menu.lock"), null, () => SetTrackLocked(id, !t.Locked));
                Item(menu.Items, t.Hidden ? UiText.T("menu.show") : UiText.T("menu.hide"), null, () => SetTrackHidden(id, !t.Hidden), t.Kind != ProjectDocument.AudioKind);
                Item(menu.Items, t.Muted ? UiText.T("menu.unmute") : UiText.T("timeline.silent"), null, () => Send("setTrack", new JObject { ["id"] = id, ["muted"] = !t.Muted }, t.Muted ? UiText.F("timeline.unmuted", TrackName(t)) : UiText.F("timeline.muted", TrackName(t))), t.HasAudioSettings);
                Item(menu.Items, t.Solo ? UiText.T("menu.unsolo") : UiText.T("timeline.solo"), null, () => Send("setTrack", new JObject { ["id"] = id, ["solo"] = !t.Solo }, t.Solo ? UiText.F("timeline.unsoloed", TrackName(t)) : UiText.F("timeline.soloed", TrackName(t))), t.HasAudioSettings);
                menu.Items.Add(new ToolStripSeparator());
            }
            AddTrackSubmenu(menu.Items);
            if (t != null && TrackIsEmpty(t) && CanDeleteTrack(t))
            {
                string id = t.Id;
                menu.Items.Add(new ToolStripSeparator());
                Item(menu.Items, UiText.T("menu.deleteEmptyTrack"), null, () => RemoveTrack(id));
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
            if (cmds.Count == 0) { Report(UiText.T("timeline.speedNeedsClip"), true); return false; }
            return SendBatch(cmds, UiText.F("timeline.speedSet", cmds.Count, speed.ToString("0.##", CultureInfo.InvariantCulture)));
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
            if (cmds.Count == 0) { Report(UiText.T("timeline.muteNeedsClip"), true); return false; }
            return SendBatch(cmds, UiText.F("timeline.muteToggled", cmds.Count));
        }
    }
}
