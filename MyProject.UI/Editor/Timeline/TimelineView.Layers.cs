using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G96: katmanlar arası taşıma. Kural LayerDropRules'ta (saf), değişikliği motorun moveToLayer komutu yapar; burada yalnız önizleme, mavi çizgi,
    // komutun kurulması ve durum çubuğu iletisi var.
    public partial class TimelineView
    {
        private const int DropLineThickness = 3;
        private LayerDrop _layerDrop;          // sürüklenen öğenin o anki bırakma yeri (yalnız sürüklerken dolu)
        private int _dropLineY = -1;           // yeni katman çizgisi (içerik koordinatı; −1 = yok)

        /// <summary>Test için: yeni katman çizgisinin denetim koordinatındaki yüksekliği; çizgi yoksa −1.</summary>
        public int NewLayerLineY { get { return _dropLineY < 0 ? -1 : AbsY(_dropLineY); } }

        /// <summary>Test için: sürüklenen öğelerin hayaletleri (denetim koordinatları, çizildikleri yerde).</summary>
        public IList<Rectangle> GhostBounds { get { return _ghosts.Where(g => g.Row != null).Select(GhostRect).ToList(); } }

        /// <summary>Test için: buraya bırakılamıyorsa kullanıcıya gösterilen neden; bırakılabiliyorsa null.</summary>
        public string DropRefusal { get { return _forbiddenDrop ? _forbiddenText : null; } }

        private List<LayerRow> LayerRows()
        {
            EnsureLayout();
            List<Track> tracks = _session.Document.Tracks;
            return _rows.Where(r => r.Track != null).Select(r => new LayerRow
            {
                TrackId = r.Track.Id, Kind = r.Track.Kind, DocIndex = tracks.IndexOf(r.Track), Top = r.Top, Bottom = r.Bottom, Locked = r.Track.Locked
            }).ToList();
        }

        /// <summary>
        /// Denetim koordinatındaki y'nin içerik karşılığı. İmleç cetvelin üstüne ya da alt çubuğa taştıysa ve o yönde kaydırılacak satır varsa
        /// görünen son satırda sayılır (yoksa "en üst / en alt" demektir).
        /// </summary>
        private int ContentYOf(int y)
        {
            if (y < HeaderHeight && _scrollY > 0) y = HeaderHeight;
            if (y >= CanvasHeight && _scrollY < _contentHeight - ViewHeight) y = CanvasHeight - 1;
            return y - HeaderHeight + _scrollY;
        }

        private static string ReasonText(LayerDropReason reason)
        {
            return reason == LayerDropReason.AudioOnVisual ? UiText.T("timeline.dropAudioOnVisual") : reason == LayerDropReason.VisualOnAudio ? UiText.T("timeline.dropVisualOnAudio") : UiText.T("timeline.dropLocked");
        }

        /// <summary>Sürüklenen kümeyle aynı bölümdeki (görüntü ya da ses) öğeler, kaynak izine göre bloklar hâlinde (alttan üste).</summary>
        private List<List<ItemInfo>> LayerBlocks(ItemInfo primary, List<ItemInfo> moveSet)
        {
            bool audio = primary.Track.Kind == ProjectDocument.AudioKind;
            List<Track> tracks = _session.Document.Tracks;
            return moveSet.Where(m => (m.Track.Kind == ProjectDocument.AudioKind) == audio)
                .GroupBy(m => m.Track).OrderBy(g => tracks.IndexOf(g.Key)).Select(g => g.ToList()).ToList();
        }

        private static int CountOf(Track t) { return t.Items.Count + t.Clips.Count + t.Texts.Count; }

        /// <summary>
        /// Taşınan kümenin hayaletlerini kurar: her öğe bırakılınca gideceği yerde görünür. Yeni katman açılacaksa çizginin üstünde, yer doluysa da
        /// (motor hemen üste yeni katman açar) çizgi görünür.
        /// </summary>
        private void UpdateMoveGhost(Point p, long dxMs)
        {
            if (_moveSet == null) _moveSet = BuildMoveSet(_dragInfo);
            ItemInfo primary = _dragInfo;
            var ids = new HashSet<string>(_moveSet.Select(m => m.Id));
            bool single = _moveSet.Count == 1;
            List<List<ItemInfo>> blocks = LayerBlocks(primary, _moveSet);
            bool mixed = blocks.Any(b => b[0].TrackKind != primary.TrackKind);
            bool alone = blocks.Count == 1 && blocks[0].Count == CountOf(primary.Track);

            LayerDrop drop = LayerDropRules.Resolve(LayerRows(), ContentYOf(p.Y), primary.TrackKind, primary.Track.Id, alone, mixed);
            if (_moveSet.Any(m => m.Track.Locked)) drop = new LayerDrop { Kind = LayerDropKind.Forbidden, Reason = LayerDropReason.Locked };
            bool layer = drop.Kind == LayerDropKind.Into || drop.Kind == LayerDropKind.New;

            // zaman: yapışma ve sınırlar bugünkü gibi. Dikey sürüklerken elin birkaç piksel yana kayması zamanı bozmaz.
            if (layer && SnapActive && Math.Abs(p.X - _downPt.X) < SnapPixels) dxMs = 0;
            long guide = -1;
            long start = Math.Max(0, primary.Start + dxMs);
            if (dxMs != 0 || !layer) start = Snap(start, primary.Length, true, true, ids, out guide);
            if (single && primary.Kind == ItemKind.Effect) start = ClampStart(start);
            long delta = Math.Max(start - primary.Start, -_moveSet.Min(m => m.Start));   // hiçbiri 0'ın soluna çıkmasın
            _guideMs = guide;

            _layerDrop = drop;
            _forbiddenDrop = drop.Kind == LayerDropKind.Forbidden;
            _forbiddenText = _forbiddenDrop ? ReasonText(drop.Reason) : null;
            Cursor = _forbiddenDrop ? Cursors.No : Cursors.Default;
            _dropLineY = drop.LineY;
            _ghosts.Clear();

            string tip = _forbiddenText;
            if (layer) tip = AddLayerGhosts(blocks, drop, delta, ids);
            var placed = new HashSet<string>(_ghosts.Select(g => g.Info.Id));
            foreach (ItemInfo m in _moveSet)
            {
                if (placed.Contains(m.Id)) continue;
                RowInfo row = RowOf(m.Track);
                _ghosts.Add(new GhostItem
                {
                    Info = m, Row = row, Kind = m.Kind, Lane = m.Lane, Start = m.Start + delta, Length = m.Length,
                    Ok = !_forbiddenDrop && (m.Kind == ItemKind.Effect || row == null || FreeOf(row.Track, m.Start + delta, m.Length, ids))
                });
            }
            if (single && drop.Kind == LayerDropKind.Same && !Shift)
            {
                // kendi katmanında dolu yer: en yakın boş yere oturur (hayalet oturacağı yerde). Shift basılıyken oturmaz: klibi motor reddeder, efekt biner.
                GhostItem g = _ghosts[0];
                long free = primary.Kind == ItemKind.Effect
                    ? TimelineLayers.NearestFreeEffectStart(primary.Track, primary.Id, primary.Start, g.Start, primary.Length, Timeline.EffectStartLimitMs(_session.Document))
                    : g.Ok ? g.Start : Timeline.NearestFreeStart(primary.Track, g.Start, primary.Length, primary.Id);
                if (free != g.Start) { g.Snapped = true; g.Start = free; g.Ok = true; _guideMs = -1; tip = UiText.F("timeline.overlapSnap", Sec(free)); }
            }
            if (!single && tip == null && _ghosts.Any(x => !x.Ok)) tip = UiText.T("timeline.groupNoFitHere");

            Point at = PointToClient(Cursor.Position);
            if (tip != null) _tip.Show(tip, this, at.X + UiTheme.Gap, at.Y + UiTheme.Gap * 2, 2500);
            else _tip.Hide(this);
        }

        /// <summary>Katman değiştirecek öğelerin hayaletleri. Dönen metin ipucudur (gizli katmana bırakma uyarısı; gerekmiyorsa null).</summary>
        private string AddLayerGhosts(List<List<ItemInfo>> blocks, LayerDrop drop, long delta, HashSet<string> ids)
        {
            Track into = drop.Kind == LayerDropKind.Into ? _session.Document.FindTrack(drop.TrackId) : null;
            RowInfo row = into == null ? null : RowOf(into);
            var landed = new List<ItemInfo>();   // bu bırakmada hedef katmana yerleşenler
            foreach (List<ItemInfo> block in blocks)
            {
                bool fits = into != null && _dropLineY < 0 && TimelineLayers.Fits(into, block, delta, ids)
                    && !block.Any(b => landed.Any(l => b.Start < l.End && l.Start < b.End));
                if (into != null && !fits) _dropLineY = into.Kind == ProjectDocument.AudioKind ? row.Bottom : row.Top;   // dolu: hemen yanına yeni katman
                if (fits) landed.AddRange(block);
                foreach (ItemInfo m in block)
                    _ghosts.Add(new GhostItem { Info = m, Row = row ?? RowOf(m.Track), Kind = m.Kind, Lane = 0, Start = m.Start + delta, Length = m.Length, LineY = fits ? -1 : _dropLineY });
            }
            return into != null && into.Hidden ? UiText.T("timeline.dropHidden") : null;
        }

        /// <summary>Hayaletin çizileceği yer. Yeni katmanda: çizginin üstünde ortalanmış alçak çubuk.</summary>
        private Rectangle GhostRect(GhostItem gh)
        {
            Rectangle r = RectAt(gh.Row, gh.Kind, gh.Lane, gh.Start, gh.Length);
            if (gh.LineY < 0) return r;
            int h = UiTheme.RowHeight - UiTheme.SmallGap;
            return new Rectangle(r.X, AbsY(gh.LineY) - h / 2, r.Width, h);
        }

        private Rectangle DropLineArea()
        {
            int y = AbsY(_dropLineY);
            return new Rectangle(0, y - UiTheme.RowHeight / 2, CanvasWidth, UiTheme.RowHeight);
        }

        /// <summary>"Buraya yeni katman açılacak": bütün satır boyunca mavi çizgi, zaman alanının solunda "Yeni katman" etiketi (katman adlarını ve sürüklenen öğeyi örtmez). Başlık taşırken yalnız çizgi.</summary>
        private void DrawDropLine(Graphics g, int cw)
        {
            bool reorder = _mode == DragMode.TrackReorder && _reorderLineY >= 0;
            if (!reorder && _dropLineY < 0) return;
            int y = reorder ? _reorderLineY : AbsY(_dropLineY);
            if (y < HeaderHeight - 1 || y > CanvasHeight) return;
            y = Math.Max(HeaderHeight + DropLineThickness / 2, y);
            g.SetClip(new Rectangle(0, HeaderHeight, cw, ViewHeight));
            using (var b = new SolidBrush(UiTheme.Accent)) g.FillRectangle(b, 0, y - DropLineThickness / 2, cw, DropLineThickness);
            if (!reorder)
            {
                string text = UiText.T("timeline.newLayer");
                Size ts = TextRenderer.MeasureText(text, UiTheme.CaptionFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                int h = ts.Height + UiTheme.SmallGap, w = ts.Width + UiTheme.Gap * 2;
                int top = Math.Max(HeaderHeight, Math.Min(CanvasHeight - h, y - h / 2));
                var pill = new Rectangle(ContentLeft + UiTheme.Gap, top, w, h);
                List<Rectangle> ghosts = GhostBounds.ToList();
                if (ghosts.Any(r => r.IntersectsWith(Rectangle.Inflate(pill, UiTheme.SmallGap, 0)))) pill.X = ghosts.Max(r => r.Right) + UiTheme.Gap;
                FillBar(g, pill, UiTheme.Accent);
                TextRenderer.DrawText(g, text, UiTheme.CaptionFont, pill, UiTheme.AccentText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping);
            }
            g.ResetClip();
        }

        // ---------------------------------------------------------------- Bırakılınca

        /// <summary>Katman değiştiren bırakma: tek moveToLayer. Öteki bölümdeki öğeler (görüntüyle birlikte taşınan ses) yalnız zamanda kayar, aynı Batch'te.</summary>
        private void CommitLayerMove(ItemInfo info, List<GhostItem> ghosts, LayerDrop drop)
        {
            bool audio = info.Track.Kind == ProjectDocument.AudioKind;
            var moving = ghosts.Where(g => (g.Info.Track.Kind == ProjectDocument.AudioKind) == audio).ToList();
            var rest = ghosts.Except(moving).ToList();
            if (rest.Any(g => !g.Ok)) { Report(UiText.T("timeline.groupDoesNotFit"), true); Invalidate(); return; }
            long delta = ghosts.First(g => g.Info.Id == info.Id).Start - info.Start;
            var args = new JObject { ["ids"] = new JArray(moving.Select(g => (object)g.Info.Id).ToArray()) };
            if (drop.Kind == LayerDropKind.Into) args["track"] = drop.TrackId; else args["newTrackAt"] = drop.NewAt;
            if (delta != 0) args["deltaMs"] = delta;
            var cmds = new JArray { Cmd("moveToLayer", args) };
            if (delta != 0) foreach (JToken c in ShiftCommands(rest, delta)) cmds.Add(c);
            SendLayer(cmds, () => LayerMessage(info, ghosts.Count, delta));
        }

        /// <summary>Yalnız zamanda kaydırma komutları. İlerideki öğe önce gider (yoksa taşınan öğe henüz yerinde duran komşusuna biner).</summary>
        private static JArray ShiftCommands(List<GhostItem> ghosts, long delta)
        {
            var cmds = new JArray();
            foreach (GhostItem g in delta > 0 ? ghosts.OrderByDescending(x => x.Info.Start) : ghosts.OrderBy(x => x.Info.Start))
                cmds.Add(Cmd(g.Info.Kind == ItemKind.Effect ? "setItem" : "moveClip", new JObject { ["id"] = g.Info.Id, ["startMs"] = g.Start }));
            return cmds;
        }

        private string LayerMessage(ItemInfo info, int count, long delta)
        {
            ItemInfo now = FindInfo(info.Id);
            string layer = now == null ? "" : TrackName(now.Track);
            string text = count > 1 ? UiText.F("timeline.movedManyToLayer", count, layer) : UiText.F("timeline.movedToLayer", ItemName(info), layer);
            if (delta != 0 && now != null) text += UiText.F("timeline.movedToLayerTime", Sec(now.Start));
            return text;
        }

        /// <summary>Komutları tek geri al adımı olarak gönderir; ileti komuttan SONRA kurulur (yeni katmanın adı o zaman belli olur). Kopan geçiş varsa söylenir.</summary>
        private bool SendLayer(JArray cmds, Func<string> okText)
        {
            int before = TransitionCount();
            CommandResult r = _session.ExecuteBatch(cmds);   // Batch: art arda iki sürükleme tek geri al adımında birleşmesin
            if (!r.Ok) return Finish(r, null);
            return Finish(r, okText() + LostTransitionNote(before));
        }

        // ---------------------------------------------------------------- Bir üst / alt katmana al

        /// <summary>
        /// Seçim bir katman yukarı/aşağı gidebilir mi? Motorun "direction" kuralıyla aynı sonuç: izinde yalnız olmayan ya da önünde (seçili ve
        /// uçta kalanlar dışında) katman bulunan bir blok yeter. Kilitli katmandaki seçim gitmez.
        /// </summary>
        public bool CanMoveLayer(bool up)
        {
            if (_session == null) return false;
            List<ItemInfo> set = WithGroups(_selected.ToList());
            if (set.Count == 0 || set.Any(m => m.Track.Locked)) return false;
            foreach (bool audio in new[] { false, true })
            {
                List<Track> line = _session.Document.Tracks.Where(t => (t.Kind == ProjectDocument.AudioKind) == audio).ToList();
                if (up) line.Reverse();
                // Uçtan içeri: hepsi seçili katmanlar uçta sıkışıktır; ilk boşluktan sonra gelen her blok ilerleyebilir
                bool room = false;
                foreach (Track t in line)
                {
                    int n = set.Count(m => ReferenceEquals(m.Track, t));
                    if (n > 0 && (room || n < CountOf(t))) return true;
                    if (n == 0) room = true;
                }
            }
            return false;
        }

        /// <summary>Ctrl+↑ / Ctrl+↓: seçim (kombo arkadaşlarıyla) bir katman öteye. Yer doluysa yeni katman açılır; tek geri al adımı.</summary>
        public bool MoveSelectionOneLayer(bool up)
        {
            if (_session == null) return false;
            List<ItemInfo> set = WithGroups(_selected.ToList());
            if (set.Count == 0) { Report(UiText.T("timeline.layerNeedsItem"), true); return false; }
            if (set.Any(m => m.Track.Locked)) { Report(UiText.T("timeline.dropLocked"), true); return false; }
            if (!CanMoveLayer(up)) { Report(up ? UiText.T("timeline.alreadyTop") : UiText.T("timeline.alreadyBottom"), true); return false; }
            var args = new JObject { ["ids"] = new JArray(set.Select(m => (object)m.Id).ToArray()), ["direction"] = up ? "up" : "down" };
            return SendLayer(new JArray { Cmd("moveToLayer", args) }, () => up ? UiText.T("timeline.layerUpDone") : UiText.T("timeline.layerDownDone"));
        }

        private int TransitionCount() { return _session.Document.Tracks.Sum(t => t.Transitions.Count); }

        private string LostTransitionNote(int before)
        {
            int lost = before - TransitionCount();
            return lost <= 0 ? "" : lost == 1 ? UiText.T("timeline.transitionLost") : UiText.F("timeline.transitionsLost", lost);
        }

        // ---------------------------------------------------------------- Efekt kimi etkiliyor

        private HashSet<string> _reach = new HashSet<string>();
        private string _reachOf;
        private long _reachRevision = -1;

        /// <summary>Seçili (tek) efektin etkilediği klipler; zaman çizgisinde sarı çerçeve alırlar. Belge ya da seçim değişince yeniden hesaplanır.</summary>
        public ICollection<string> ReachedClipIds
        {
            get
            {
                string id = SelectedItemId;
                if (id != _reachOf || _session == null || _session.Revision != _reachRevision)
                {
                    _reachOf = id;
                    _reachRevision = _session == null ? -1 : _session.Revision;
                    EffectReach reach = id == null ? null : EffectReach.Of(_session.Document, id);
                    _reach = new HashSet<string>(reach == null ? new string[0] : reach.Affected.Select(c => c.Id));
                }
                return _reach;
            }
        }

        /// <summary>"Altındakileri etkiler: Sahil. …" cümlesi; öğe bir katmandaki efekt değilse null.</summary>
        public string DescribeReach(string effectId)
        {
            EffectReach reach = _session == null || effectId == null ? null : EffectReach.Of(_session.Document, effectId);
            return reach == null ? null : reach.Describe(ClipTitle);
        }

        /// <summary>Klibin uzantısız adı ("Sahil").</summary>
        private string ClipTitle(ClipItem c)
        {
            string name = ItemName(FindInfo(c.Id));
            return c.Generator != null ? name : Clip30(System.IO.Path.GetFileNameWithoutExtension(name));
        }

        private string TrackNameOf(string trackId) { return _session == null ? "" : TrackName(_session.Document.FindTrack(trackId)); }

        /// <summary>
        /// Metindeki iz kimliklerini ("trk_4") katman adına çevirir: motorun hata ve uyarı metinleri kimlikle konuşur, kullanıcı adla.
        /// Belgede artık olmayan iz için "katman" yazılır.
        /// </summary>
        public string WithoutTrackIds(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf("trk_", StringComparison.Ordinal) < 0) return text;
            return System.Text.RegularExpressions.Regex.Replace(text, @"trk_\w+", m =>
            {
                string name = TrackNameOf(m.Value);
                return name.Length > 0 ? name : UiText.T("timeline.someLayer");
            });
        }

        /// <summary>Öğenin kullanıcıya söylenen adı: efekt adı, dosya adı ya da yazının kendisi (iç kimlik değil).</summary>
        private string ItemName(ItemInfo it)
        {
            if (it == null) return "";
            if (it.Effect != null)
            {
                EffectDescriptor d = _effects != null ? _effects.Resolve(it.Effect.Effect) : null;
                return d != null ? EffectText.Name(d) : it.Effect.Effect;
            }
            if (it.Text != null) return "“" + Clip30(it.Text.Text) + "”";
            if (it.Clip.Generator != null) return GeneratorName(it.Clip);
            MediaRef m = _session.Document.FindMedia(it.Clip.Media);
            if (m == null || string.IsNullOrEmpty(m.Path)) return KindWord(it);
            return System.IO.Path.GetFileName(ReferenceEquals(m, _session.Document.Media) && !string.IsNullOrEmpty(MediaDisplayName) ? MediaDisplayName : m.SourcePath ?? m.Path);
        }
    }
}
