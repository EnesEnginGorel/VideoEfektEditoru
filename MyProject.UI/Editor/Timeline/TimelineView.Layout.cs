using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;

namespace MyProject.UI.Editor
{
    // Satır düzeni: hangi iz hangi y'de, hangi öğe hangi dikdörtgende. Belge değişince (revision) kendiliğinden yeniden hesaplanır.
    public partial class TimelineView
    {
        private readonly List<RowInfo> _rows = new List<RowInfo>();
        private int _contentHeight;
        private long _layoutRevision = -1;
        private ProjectDocument _layoutDoc;
        private readonly Dictionary<string, int> _lanes = new Dictionary<string, int>(StringComparer.Ordinal);   // efekt → alt satır (0 = en üst)

        /// <summary>
        /// Satır bloklarını kurar. Sıra: ekranda ÜSTTEN aşağı = iz listesinin SONUNDAN başına (listenin sonu en üstte çizilir).
        /// Kamerada anahtar varsa en üstte ince bir kamera satırı vardır.
        /// </summary>
        private void EnsureLayout()
        {
            if (_session == null) return;
            ProjectDocument doc = _session.Document;
            if (_layoutRevision == _session.Revision && ReferenceEquals(_layoutDoc, doc)) return;
            _layoutRevision = _session.Revision;
            _layoutDoc = doc;
            _rows.Clear();
            _lanes.Clear();
            int y = 0;
            _blankRows.Clear();
            bool blank = doc.Tracks.All(TrackIsEmpty);
            if (blank) y = AddBlankRow(doc, ProjectDocument.TextKind, y);
            if (doc.Camera.Animations.Count > 0)
            {
                _rows.Add(new RowInfo { IsCamera = true, Index = 0, Top = 0, Height = CameraRowHeight, MainHeight = CameraRowHeight });
                y += CameraRowHeight;
            }
            bool audioStarted = false;
            foreach (Track t in DisplayOrder(doc))
            {
                var row = new RowInfo { Track = t, Index = _rows.Count, Top = y };
                if (t.Kind == ProjectDocument.AudioKind && !audioStarted)
                {
                    // ses izleri görüntüye girmediği için ekranda en altta, ayrı bölümde (belgedeki sıra değişmez)
                    audioStarted = true;
                    if (_rows.Any(r => r.Track != null)) { row.StartsAudioSection = true; y += SectionGapHeight; row.Top = y; }
                }
                switch (t.Kind)
                {
                    case ProjectDocument.EffectsKind:
                        row.LaneCount = AssignLanes(t);
                        row.Height = row.LaneCount * LaneHeight;
                        row.MainHeight = row.Height;
                        break;
                    case ProjectDocument.VideoKind:
                        row.HasAudioPart = HasAudioPart(doc, t);
                        row.MainHeight = VideoTrackHeight;
                        row.Height = VideoTrackHeight + (row.HasAudioPart ? AudioTrackHeight : 0);
                        break;
                    case ProjectDocument.AudioKind:
                        row.Height = AudioLaneHeight;
                        row.MainHeight = GetTrackHeight("audio");
                        break;
                    default:   // yazı izi
                        row.Height = GetTrackHeight("text");
                        row.MainHeight = row.Height;
                        break;
                }
                _rows.Add(row);
                y += row.Height;
            }
            if (blank)
            {
                y = AddBlankRow(doc, ProjectDocument.VideoKind, y);
                y = AddBlankRow(doc, ProjectDocument.AudioKind, y);
            }
            _addRowTop = y;   // en altta "+ Katman ekle" (satır listesinde değil: üstüne öğe bırakılmaz)
            _contentHeight = y + AddRowHeight;
        }

        /// <summary>İzdeki efektlere alt satır verir (hesap: <see cref="TimelineLayers.SubRows"/>) ve satır sayısını döndürür.</summary>
        private int AssignLanes(Track t)
        {
            int[] sub = TimelineLayers.SubRows(t.Items.Select(e => new[] { e.StartMs, e.StartMs + (e.Envelope != null ? e.Envelope.TotalMs : 0) }).ToList());
            int count = TimelineLayers.CountOf(sub);
            for (int i = 0; i < sub.Length; i++) _lanes[t.Items[i].Id] = count - 1 - sub[i];   // hesap alttan sayar, çizim üstten
            return count;
        }

        private ItemInfo EffectInfo(Track t, int index)
        {
            EnsureLayout();
            int lane;
            _lanes.TryGetValue(t.Items[index].Id, out lane);
            return ItemInfo.ForEffect(t, index, t.Items[index], lane);
        }

        /// <summary>
        /// Ekranda ÜSTTEN aşağı iz sırası. Önce görüntüye giren izler (yazı, efekt, video): listenin SONU en üstte (NLE alışkanlığı: üstteki iz
        /// çizimde üstte). Sonra ses izleri, belge sırasıyla: yeni açılan ses izi (listenin sonu) hep en altta görünür.
        /// </summary>
        private static List<Track> DisplayOrder(ProjectDocument doc)
        {
            var order = new List<Track>();
            for (int i = doc.Tracks.Count - 1; i >= 0; i--)
                if (doc.Tracks[i].Kind != ProjectDocument.AudioKind) order.Add(doc.Tracks[i]);
            order.AddRange(doc.Tracks.Where(t => t.Kind == ProjectDocument.AudioKind));
            return order;
        }

        /// <summary>
        /// Video izinde dalga formu bölümü gerekir mi: en az bir klip sesi olabilen (görüntü değil, hasAudio=false değil) medyadan. Dalga formu
        /// okunup dosyanın sessiz olduğu anlaşılınca bölüm kalkar (G98: yalnız "ses yok" yazan satır ses katmanını ekranın dışına itiyordu).
        /// </summary>
        private bool HasAudioPart(ProjectDocument doc, Track t)
        {
            if (t.Clips.Count == 0) return false;   // G98: boş izde ses bölümü yalnız yer kaplıyordu
            foreach (ClipItem c in t.Clips)
            {
                MediaRef m = doc.FindMedia(c.Media);
                if (m == null || m.Kind != MediaRef.VideoKind || m.HasAudio == false) continue;
                MediaStripEntry entry = EntryOf(m);
                bool silent = entry != null && !entry.Loading && entry.Error == null && entry.Wave != null && entry.Wave.Peaks.Length == 0;
                if (!silent) return true;
            }
            return false;
        }

        private RowInfo RowOf(Track t)
        {
            EnsureLayout();
            for (int i = 0; i < _rows.Count; i++) if (ReferenceEquals(_rows[i].Track, t)) return _rows[i];
            return null;
        }

        private RowInfo FirstRowOf(string kind)
        {
            if (_session == null) return null;
            EnsureLayout();
            Track first = _session.Document.Tracks.FirstOrDefault(t => t.Kind == kind);
            return first == null ? null : RowOf(first);
        }

        /// <summary>Denetim koordinatındaki y hangi satır bloğunda (cetvel/işaret satırı ve boşluk için null).</summary>
        private RowInfo RowAtY(int y)
        {
            if (_session == null) return null;
            EnsureLayout();
            int c = y - HeaderHeight + _scrollY;
            if (y < HeaderHeight || c < 0) return null;
            for (int i = 0; i < _rows.Count; i++) if (c >= _rows[i].Top && c < _rows[i].Bottom) return _rows[i];
            return null;
        }

        // ---------------------------------------------------------------- Test / tanı için dikdörtgenler

        /// <summary>Test için: iz başlığının (soldaki sütun) denetim koordinatlarındaki dikdörtgeni; iz yoksa Empty.</summary>
        public Rectangle GetTrackHeaderBounds(string trackId)
        {
            Track t = _session == null ? null : _session.Document.FindTrack(trackId);
            RowInfo row = t == null ? null : RowOf(t);
            return row == null ? Rectangle.Empty : HeaderRect(row);
        }

        /// <summary>Test için: iz başlığındaki düğmenin dikdörtgeni — part: "mute" | "solo" | "lock" | "hide" | "add" | "delete" (düğme bu izde yoksa Empty).</summary>
        public Rectangle GetTrackButtonBounds(string trackId, string part)
        {
            Track t = _session == null ? null : _session.Document.FindTrack(trackId);
            RowInfo row = t == null ? null : RowOf(t);
            if (row == null) return Rectangle.Empty;
            return HeaderButton(row, part == "mute" ? HeaderPart.Mute : part == "solo" ? HeaderPart.Solo : part == "lock" ? HeaderPart.Lock : part == "hide" ? HeaderPart.Hide : part == "add" ? HeaderPart.Add : HeaderPart.Delete);
        }

        /// <summary>Test için: başlıkta katman adının yeri.</summary>
        public Rectangle GetTrackNameBounds(string trackId)
        {
            Track t = _session == null ? null : _session.Document.FindTrack(trackId);
            RowInfo row = t == null ? null : RowOf(t);
            return row == null ? Rectangle.Empty : HeaderName(row);
        }

        /// <summary>Test için: keyframe elmasının merkezi (denetim koordinatları); öğe/anahtar yoksa Point.Empty.</summary>
        public Point GetDiamondCenter(string ownerId, long tMs)
        {
            if (_session == null) return Point.Empty;
            EnsureLayout();
            if (ownerId == CameraData.Id)
            {
                RowInfo cam = _rows.FirstOrDefault(r => r.IsCamera);
                return cam == null ? Point.Empty : CameraDiamondCenter(cam, tMs);
            }
            ItemInfo it = FindInfo(ownerId);
            return it == null ? Point.Empty : DiamondCenter(it, tMs);
        }

        /// <summary>Test / tanı için: keyframe elması üzerine gelince görünen ipucu metni (yol adları + değer + eğri).</summary>
        public string DescribeKeyframe(string ownerId, long tMs)
        {
            return _session == null ? "" : DescribeDiamond(new DiamondRef { OwnerId = ownerId, TMs = tMs });
        }

        /// <summary>Test için: görünen satır sayısı (kamera satırı dahil).</summary>
        public int RowCount { get { EnsureLayout(); return _rows.Count; } }

        // ---------------------------------------------------------------- Öğeleri bulma

        /// <summary>Kimliği verilen öğenin görünümü (efekt, klip ya da yazı); yoksa null. Klip içi efektler zaman çizgisinde yok.</summary>
        private ItemInfo FindInfo(string id)
        {
            if (_session == null || id == null) return null;
            ProjectDocument doc = _session.Document;
            foreach (Track t in doc.Tracks)
            {
                for (int i = 0; i < t.Items.Count; i++) if (t.Items[i].Id == id) return EffectInfo(t, i);
                foreach (ClipItem c in t.Clips) if (c.Id == id) return ItemInfo.ForClip(doc, t, c);
                foreach (TextItem x in t.Texts) if (x.Id == id) return ItemInfo.ForText(t, x);
            }
            return null;
        }

        /// <summary>Belgedeki bütün zaman çizgisi öğeleri (efekt, klip, yazı), iz sırasıyla.</summary>
        private IEnumerable<ItemInfo> AllInfos()
        {
            if (_session == null) yield break;
            ProjectDocument doc = _session.Document;
            foreach (Track t in doc.Tracks)
            {
                for (int i = 0; i < t.Items.Count; i++) yield return EffectInfo(t, i);
                foreach (ClipItem c in t.Clips) yield return ItemInfo.ForClip(doc, t, c);
                foreach (TextItem x in t.Texts) yield return ItemInfo.ForText(t, x);
            }
        }

        // ---------------------------------------------------------------- Dikdörtgenler

        /// <summary>Çubuğun yatay genişliği: en az MinBarWidth piksel.</summary>
        private int WidthOf(long lengthMs) { return Math.Max(MinBarWidth, (int)Math.Round(lengthMs * _pps / 1000.0)); }

        /// <summary>Çubuğun denetim koordinatlarındaki dikdörtgeni (video klibinde küçük resim şeridi kısmı).</summary>
        private Rectangle BarRect(ItemInfo it)
        {
            RowInfo row = RowOf(it.Track);
            if (row == null) return Rectangle.Empty;
            return RectAt(row, it.Kind, it.Lane, it.Start, it.Length);
        }

        private Rectangle RectAt(RowInfo row, ItemKind kind, int lane, long start, long length)
        {
            int x = XAtMs(start);
            int w = WidthOf(length);
            int y = AbsY(row.Top) + UiTheme.SmallGap / 2;
            int h;
            switch (kind)
            {
                case ItemKind.Effect:
                    y += lane * LaneHeight;
                    h = LaneHeight - UiTheme.SmallGap;
                    break;
                case ItemKind.VideoClip:
                case ItemKind.ImageClip:
                    h = VideoTrackHeight - UiTheme.SmallGap;
                    break;
                case ItemKind.AudioClip:
                    h = GetTrackHeight("audio") - UiTheme.SmallGap;
                    break;
                default:   // yazı
                    h = GetTrackHeight("text") - UiTheme.SmallGap;
                    break;
            }
            return new Rectangle(x, y, w, h);
        }

        /// <summary>Tıklanabilir alan: video klibinde şeridin altındaki dalga formu bölümü de klibe aittir.</summary>
        private Rectangle HitRect(ItemInfo it, RowInfo row)
        {
            Rectangle r = BarRect(it);
            if (it.Kind == ItemKind.VideoClip && row != null && row.HasAudioPart)
                r = new Rectangle(r.X, r.Y, r.Width, VideoTrackHeight - UiTheme.SmallGap / 2 + AudioTrackHeight - UiTheme.SmallGap);
            return r;
        }

        /// <summary>Video klibinin ses (dalga formu) bölümü.</summary>
        private Rectangle WaveRect(ItemInfo it, RowInfo row)
        {
            Rectangle r = BarRect(it);
            return new Rectangle(r.X, AbsY(row.Top) + VideoTrackHeight, r.Width, AudioTrackHeight - UiTheme.SmallGap / 2);
        }

        /// <summary>Noktanın altındaki öğe (yoksa null). Üstteki iz önce: ekranda üstte görünen öğe seçilir.</summary>
        private ItemInfo ItemAt(Point p)
        {
            if (_session == null || p.X < ContentLeft || p.X >= CanvasWidth) return null;
            RowInfo row = RowAtY(p.Y);
            if (row == null || row.IsCamera) return null;
            Track t = row.Track;
            ProjectDocument doc = _session.Document;
            if (t.Kind == ProjectDocument.EffectsKind)
            {
                for (int i = t.Items.Count - 1; i >= 0; i--)   // sonra çizilen (üstteki) önce
                {
                    ItemInfo e = EffectInfo(t, i);
                    if (BarRect(e).Contains(p)) return e;
                }
                return null;
            }
            foreach (ClipItem c in t.Clips)
            {
                ItemInfo it = ItemInfo.ForClip(doc, t, c);
                if (HitRect(it, row).Contains(p)) return it;
            }
            foreach (TextItem x in t.Texts)
            {
                ItemInfo it = ItemInfo.ForText(t, x);
                if (BarRect(it).Contains(p)) return it;
            }
            return null;
        }

        /// <summary>İmleç çubuğun hangi kenarında: −1 sol tutamak, +1 sağ tutamak, 0 gövde. Dar çubuklarda tutamak genişliği çubuğun üçte biriyle sınırlıdır.</summary>
        private int EdgeAt(ItemInfo it, Point p)
        {
            Rectangle r = BarRect(it);
            int zone = Math.Max(2, Math.Min(HandleWidth, r.Width / 3));
            if (p.X >= r.Right - zone) return 1;
            if (p.X < r.Left + zone) return -1;
            return 0;
        }

        // ---------------------------------------------------------------- Başlık sütunu

        private Rectangle HeaderRect(RowInfo row)
        {
            return new Rectangle(0, AbsY(row.Top), ContentLeft, row.Height);
        }

        /// <summary>
        /// Başlık düğmesinin dikdörtgeni; düğme bu izde yoksa Empty. G98: hepsi adın sağında, TEK satırda ve sağa hizalı sabit sütunlarda:
        /// [M][S] (boş izde yerine [Sil]) [Kilit] [Göz] [+]. Böylece aynı düğme her katmanda aynı x'te durur; ses izinde Göz sütunu boş kalır.
        /// </summary>
        private Rectangle HeaderButton(RowInfo row, HeaderPart part)
        {
            if (row.Track == null) return Rectangle.Empty;
            Track t = row.Track;
            bool empty = TrackIsEmpty(t);
            Rectangle h = HeaderRect(row);
            int bar = t.Kind == ProjectDocument.VideoKind ? VideoTrackHeight : t.Kind == ProjectDocument.AudioKind ? AudioLaneHeight : LaneHeight;
            int bh = UiTheme.Gap * 2 + UiTheme.SmallGap;          // 20 px
            int y = h.Y + (Math.Min(h.Height, bar) - bh) / 2;
            int step = HeaderIconWidth + 1;
            int addX = h.Right - UiTheme.SmallGap * 2 - HeaderIconWidth;
            int lockX = addX - 2 * step;                          // [Kilit][Göz][+]
            switch (part)
            {
                case HeaderPart.Add: return new Rectangle(addX, y, HeaderIconWidth, bh);
                case HeaderPart.Hide: return t.Kind == ProjectDocument.AudioKind ? Rectangle.Empty : new Rectangle(addX - step, y, HeaderIconWidth, bh);
                case HeaderPart.Lock: return new Rectangle(lockX, y, HeaderIconWidth, bh);
                case HeaderPart.Mute: return t.HasAudioSettings && !empty ? new Rectangle(lockX - 2 * step, y, HeaderIconWidth, bh) : Rectangle.Empty;
                case HeaderPart.Solo: return t.HasAudioSettings && !empty ? new Rectangle(lockX - step, y, HeaderIconWidth, bh) : Rectangle.Empty;
                case HeaderPart.Delete:
                    if (!empty || !CanDeleteTrack(t)) return Rectangle.Empty;
                    int w = Math.Max(2 * step - 1, TextRenderer.MeasureText(UiText.T("common.delete"), UiTheme.CaptionFont).Width);
                    return new Rectangle(lockX - 1 - w, y, w, bh);
            }
            return Rectangle.Empty;
        }

        private const int HeaderIconWidth = 22;

        /// <summary>Adın ve alt yazının bittiği yer: soldaki ilk düğmenin solu.</summary>
        private int HeaderTextRight(RowInfo row)
        {
            int right = ContentLeft - UiTheme.SmallGap;
            foreach (HeaderPart part in ButtonParts)
            {
                Rectangle r = HeaderButton(row, part);
                if (!r.IsEmpty) right = Math.Min(right, r.Left - UiTheme.SmallGap);
            }
            return right;
        }

        /// <summary>Başlıkta katman adının yeri: düğmelerle aynı hizada, onlara değmeden.</summary>
        private Rectangle HeaderName(RowInfo row)
        {
            Rectangle add = HeaderButton(row, HeaderPart.Add);
            int line = UiTheme.RowHeight / 2 + 1;
            return new Rectangle(UiTheme.Space3, add.Y + (add.Height - line) / 2, Math.Max(0, HeaderTextRight(row) - UiTheme.Space3), line);
        }

        private HeaderPart HeaderPartAt(RowInfo row, Point p)
        {
            foreach (HeaderPart part in ButtonParts)
            {
                Rectangle r = HeaderButton(row, part);
                if (!r.IsEmpty && r.Contains(p)) return part;
            }
            return HeaderPart.Body;
        }

        private static bool TrackIsEmpty(Track t) { return t.Items.Count == 0 && t.Clips.Count == 0 && t.Texts.Count == 0; }

        private bool CanDeleteTrack(Track t)
        {
            // belgedeki son efekt izi silinmez (engine de reddeder)
            return t.Kind != ProjectDocument.EffectsKind || _session.Document.Tracks.Count(x => x.Kind == ProjectDocument.EffectsKind) > 1;
        }

        /// <summary>
        /// İz başlığındaki okunur ad: türe göre sıra numarası ("Video 1", "Müzik 2", "Yazı 1", "Efektler"). Numara belgedeki sıradandır
        /// (1 = en alttaki / ilk açılan). Dosya adı karma olabildiği için ad olarak KULLANILMAZ, altında küçük gri yazılır.
        /// </summary>
        public string TrackName(Track t)
        {
            if (_session == null || t == null) return "";
            // G97 §C: katmanda yalnız bir vuruş grubu varsa "Flaş ×12"
            ItemGroup g = t.Kind == ProjectDocument.EffectsKind && t.Items.Count > 1 ? _session.Document.GroupOf(t.Items[0].Id) : null;
            if (g != null && g.Recipe != null && t.Items.All(x => g.Items.Contains(x.Id)))
                return UiText.F("timeline.layerBeatGroup", Beats.BeatRecipe.NameOf(_effects, g.Recipe.Args, g.Label), Beats.BeatRecipe.PlacesOf(_session.Document, g).Count);
            return TrackName(_session.Document, t);
        }

        /// <summary>Katman adının tek kaynağı (ses karıştırıcı da kullanır).</summary>
        internal static string TrackName(ProjectDocument doc, Track t)
        {
            List<Track> same = doc.Tracks.Where(x => x.Kind == t.Kind).ToList();
            string name = t.Kind == ProjectDocument.VideoKind ? UiText.T("timeline.layerVideo") : t.Kind == ProjectDocument.AudioKind ? UiText.T("timeline.layerAudio")
                : t.Kind == ProjectDocument.TextKind ? UiText.T("timeline.layerText") : UiText.T("timeline.layerEffect");
            return same.Count > 1 ? name + " " + (same.IndexOf(t) + 1).ToString(CultureInfo.InvariantCulture) : name;
        }

        /// <summary>Başlık ipucunda addan sonraki ayrıntı: ilk klibin dosya adı (yazı izinde ilk yazı); efekt izinde yok (null).</summary>
        public string TrackSubtitle(Track t)
        {
            if (_session == null || t == null || t.Kind == ProjectDocument.EffectsKind) return null;
            if (t.Kind == ProjectDocument.TextKind) return t.Texts.Count > 0 ? Clip30(t.Texts[0].Text) : null;
            ClipItem first = t.Clips.OrderBy(c => c.StartMs).FirstOrDefault();
            if (first == null) return null;
            if (first.Generator != null) return GeneratorName(first);   // G59
            ProjectDocument doc = _session.Document;
            MediaRef m = doc.FindMedia(first.Media);
            if (m == null) return null;
            if (ReferenceEquals(m, doc.Media) && !string.IsNullOrEmpty(MediaDisplayName)) return MediaDisplayName;
            return string.IsNullOrEmpty(m.Path) ? m.Id : System.IO.Path.GetFileName(m.SourcePath ?? m.Path);
        }

        /// <summary>İz başlığının ipucu: okunur ad ve tam dosya adı.</summary>
        private string TrackTip(Track t)
        {
            string sub = TrackSubtitle(t);
            return UiText.F("timeline.trackTip", TrackName(t), (sub != null ? " — " + sub : ""), (t.Kind == ProjectDocument.AudioKind ? UiText.T("timeline.audioTrackOrder") : UiText.T("timeline.videoTrackOrder")));
        }

        private static string Clip30(string text)
        {
            text = (text ?? "").Replace("\r", " ").Replace("\n", " ");
            return text.Length <= 30 ? text : text.Substring(0, 30) + "…";
        }

        // ---------------------------------------------------------------- Keyframe elmasları (geometri)

        /// <summary>Bir öğenin keyframe'lerinin sıfır noktası (zaman çizgisinde ms): kamerada proje başı, ötekilerde öğenin başı.</summary>
        private static long OriginOf(ItemInfo it) { return it == null ? 0 : it.Start; }

        private static long OriginOfAnim(ProjectDocument doc, string ownerId)
        {
            if (ownerId == CameraData.Id) return 0;
            EffectItem e = doc.FindItem(ownerId);
            if (e != null)
            {
                // klip içi efekt (zaman çizgisinde çubuğu yok) ya da efekt izi öğesi
                return e.StartMs;
            }
            ClipItem c = doc.FindClip(ownerId);
            if (c != null) return c.StartMs;
            TextItem t = doc.FindText(ownerId);
            return t != null ? t.StartMs : 0;
        }

        /// <summary>Elmasın merkezi (denetim koordinatları). Öğe çubuğunun alt kenarında; kamerada ince satırın ortasında.</summary>
        private Point DiamondCenter(ItemInfo it, long tMs)
        {
            Rectangle bar = BarRect(it);
            return new Point(XAtMs(it.Start + tMs), bar.Bottom - DiamondHalf - 2);
        }

        private Point CameraDiamondCenter(RowInfo cameraRow, long tMs)
        {
            return new Point(XAtMs(tMs), AbsY(cameraRow.Top) + cameraRow.Height / 2);
        }

        private bool DiamondExists(DiamondRef d)
        {
            if (_session == null) return false;
            IAnimatable a = _session.Document.FindAnimatable(d.OwnerId);
            if (a == null) return false;
            foreach (List<Keyframe> keys in a.Animations.Values) if (keys.Any(k => k.TMs == d.TMs)) return true;
            return false;
        }

        /// <summary>Noktanın altındaki elmas: seçili öğelerin anahtarları ve (varsa) kamera satırı. Yoksa null.</summary>
        private DiamondRef DiamondAt(Point p)
        {
            if (_session == null || p.X < ContentLeft) return null;
            EnsureLayout();
            int reach = DiamondHalf + 2;
            RowInfo cam = _rows.FirstOrDefault(r => r.IsCamera);
            if (cam != null)
                foreach (DiamondInfo d in TimelineItems.Diamonds(_session.Document.Camera))
                {
                    Point c = CameraDiamondCenter(cam, d.TMs);
                    if (Math.Abs(c.X - p.X) <= reach && Math.Abs(c.Y - p.Y) <= reach) return new DiamondRef { OwnerId = CameraData.Id, TMs = d.TMs };
                }
            foreach (string id in _selected)
            {
                ItemInfo it = FindInfo(id);
                if (it == null) continue;
                foreach (DiamondInfo d in TimelineItems.Diamonds(it.Anim))
                {
                    Point c = DiamondCenter(it, d.TMs);
                    if (Math.Abs(c.X - p.X) <= reach && Math.Abs(c.Y - p.Y) <= reach) return new DiamondRef { OwnerId = id, TMs = d.TMs };
                }
            }
            return null;
        }

        private string AnimatedName(string id)
        {
            ItemInfo it = FindInfo(id);
            return it == null ? id : ItemName(it);
        }

        /// <summary>Elmasın ipucu: yol adları + değer + eğri.</summary>
        private string DescribeDiamond(DiamondRef d)
        {
            IAnimatable a = _session.Document.FindAnimatable(d.OwnerId);
            if (a == null) return "";
            var lines = new List<string>();
            foreach (KeyValuePair<string, List<Keyframe>> kv in a.Animations.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                Keyframe k = kv.Value.FirstOrDefault(x => x.TMs == d.TMs);
                if (k == null) continue;
                lines.Add(UiText.F("timeline.keyframeTipLine", kv.Key, k.V.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), k.Ease));
            }
            return UiText.F("timeline.keyframeTip", (d.OwnerId == CameraData.Id ? UiText.T("timeline.camera") : AnimatedName(d.OwnerId)), (d.TMs / 1000.0).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture), string.Join("\n", lines));
        }
    }
}
