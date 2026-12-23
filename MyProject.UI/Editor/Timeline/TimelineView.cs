using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using Timer = System.Windows.Forms.Timer;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Çok izli zaman çizgisi: cetvel, işaret satırı ve belgedeki HER iz bir satır bloğu olarak (G43).
    /// İŞ MANTIĞI YOK: belgeyi yalnız okur ve çizer; her fare/klavye eylemi TEK EditorSession komutuna (ya da tek Batch'e = tek geri al adımı)
    /// dönüşür. Sürükleme sırasında komut gönderilmez, yalnız hayalet çubuk çizilir; fare bırakılınca komut gider.
    ///
    /// Zaman ↔ piksel: x = ContentLeft + (ms − ScrollMs) · PixelsPerSecond / 1000. Tersi: ms = ScrollMs + (x − ContentLeft) · 1000 / PixelsPerSecond.
    /// (ContentLeft = soldaki iz başlığı sütununun genişliği.)
    ///
    /// Satır sırası: ekranda ÜSTTE görünen, çizimde de üstte olandır → belgedeki iz listesinin SONU en üstte (NLE alışkanlığı;
    /// <c>tracks</c> alttan üste çizim sırasıdır). Bir effects izi kendinden ÖNCEKİ (ekranda altındaki) her şeye uygulanır.
    ///
    /// Dosyalar: TimelineView.cs (durum, geometri, seçim), .Layout.cs (satırlar, öğe bulma), .Paint.cs (çizim), .Mouse.cs (fare, sürükleme),
    /// .Actions.cs (komutlar, klavye, menü), .Drop.cs (sürükle-bırak), .Strips.cs (şeritler).
    /// </summary>
    public partial class TimelineView : UserControl
    {
        public const double MinPixelsPerSecond = 10;
        public const double MaxPixelsPerSecond = 1000;
        public const double MinFitPixelsPerSecond = 40;
        private const double ZoomStep = 1.25;
        private const int HandleWidth = 6;      // çubuğun iki kenarındaki kırpma/uzatma tutamağı
        private const int SnapPixels = 8;       // yapışma mesafesi
        private const int DragThreshold = 3;    // bundan az oynarsa tıklama sayılır
        private const int MinBarWidth = 3;
        private const int MaxEnvelopeTotalMs = 60000;
        private const int PlayheadTimerMs = 150;        // kafa duruyorken
        private const int PlayheadActiveTimerMs = 33;   // kafa hareket ederken (oynatma/sürükleme): ~30 fps akıcı
        private const int PlayheadStillTicks = 4;       // bu kadar tık kıpırdamazsa yavaş zamanlayıcıya dön
        private const int MarkerHitPixels = 6;
        private const int DiamondHalf = 4;              // keyframe elması yarı boyu (px)
        private static readonly long[] TickStepsMs = { 100, 500, 1000, 2000, 5000, 10000, 30000, 60000, 300000 };
        private const int MinTickPixels = 60;

        private readonly ThinScrollBar _hbar = new ThinScrollBar { Orientation = Orientation.Horizontal, AccessibleName = UiText.T("timeline.hscroll") };
        private readonly ThinScrollBar _vbar = new ThinScrollBar { Orientation = Orientation.Vertical, AccessibleName = UiText.T("timeline.vscroll") };
        private readonly Timer _timer = new Timer();
        private readonly ToolTip _tip = new ToolTip();

        private EditorSession _session;
        private IEffectSource _effects;
        private Func<long> _playheadMs;
        private Action<long> _seekMs;

        private double _pps = 100;
        private long _scrollMs;
        private int _scrollY;
        private bool _syncing;
        private long _lastPlayhead = -1;
        private int _stillTicks;
        private string _lastTip = "";

        // seçim: öğe kimlikleri (seçilme sırasıyla) + seçili keyframe elmasları
        private readonly List<string> _selected = new List<string>();
        private readonly List<DiamondRef> _selectedDiamonds = new List<DiamondRef>();

        public TimelineView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            DoubleBuffered = true;
            TabStop = true;
            AllowDrop = true;
            // cetvel + işaret satırı + bir efekt satırı + video izi (şerit + ses)
            MinimumSize = new Size(UiTheme.LabelWidth + UiTheme.ButtonWidth, UiTheme.RowHeight * 3 + LaneHeight * 2);

            _hbar.TabStop = false;
            _hbar.ValueChanged += (s, e) => { if (!_syncing) { _scrollMs = _hbar.Value; Invalidate(); } };
            _vbar.Dock = DockStyle.Right;
            _vbar.TabStop = false;
            _vbar.Visible = false;
            _vbar.ValueChanged += (s, e) => { if (!_syncing) { _scrollY = _vbar.Value; Invalidate(); } };
            BuildBarRow();   // G43-c: alt satır = yatay kaydırma + yakınlaştırma çubuğu
            Controls.Add(_barRow);
            Controls.Add(_vbar);

            _timer.Interval = PlayheadTimerMs;
            _timer.Tick += (s, e) => OnPlayheadTick();
            _strips = new ClipStripCache(this, () => Invalidate(), OnStripLoaded);
        }

        // ---------------------------------------------------------------- Genel API

        /// <summary>Metin, true = hata (EffectListView.StatusChanged ile aynı imza).</summary>
        public event Action<string, bool> StatusChanged;
        /// <summary>Seçim değişti (öğe seçimi; elmaslar değil). Tek efekt seçiliyse <see cref="SelectedItemId"/> onun kimliğidir.</summary>
        public event EventHandler SelectedItemChanged;
        /// <summary>Dışarıdan sürüklenen kütüphane öğesi bırakıldı (G10b dinler). Bileşen kendisi eklemez.</summary>
        public event EventHandler<TimelineDropEventArgs> DropRequested;
        /// <summary>Explorer'dan dosya(lar) bırakıldı (G43). Bileşen kendisi eklemez: video içe aktarma ilerleme gerektirir, form karar verir.</summary>
        public event EventHandler<TimelineFilesDropEventArgs> FilesDropped;

        /// <summary>
        /// Tek bir EFEKT seçiliyse kimliği, yoksa null (klip/yazı seçiliyken ya da çoklu seçimde de null).
        /// Efekt listesi ve parametre paneli efekt kimliği bekler; tüm seçim için <see cref="SelectedIds"/>.
        /// </summary>
        public string SelectedItemId
        {
            get
            {
                if (_selected.Count != 1 || _session == null) return null;
                return _session.Document.FindItem(_selected[0]) != null ? _selected[0] : null;
            }
        }

        /// <summary>Seçili bütün öğelerin kimlikleri (efekt, klip, yazı), seçilme sırasıyla.</summary>
        public IReadOnlyList<string> SelectedIds { get { return _selected.ToList(); } }
        /// <summary>Seçili keyframe elmasları ("fx_1@500" biçiminde: öğe kimliği ve öğenin kendi başına göre ms).</summary>
        public IReadOnlyList<string> SelectedKeyframes { get { return _selectedDiamonds.Select(d => d.OwnerId + "@" + d.TMs.ToString(CultureInfo.InvariantCulture)).ToList(); } }

        /// <summary>Test kancası: dolu ise gerçek klavye yerine bu değiştirici tuşlar (Ctrl/Shift/Alt) kullanılır.</summary>
        public Keys? ModifierOverride { get; set; }

        /// <summary>Alt tuşu gibi değiştiriciler; test alt sınıfı gerçek klavye yerine değer verebilir.</summary>
        protected virtual Keys CurrentModifiers { get { return ModifierOverride.HasValue ? ModifierOverride.Value : ModifierKeys; } }

        /// <summary>Video izinde gösterilecek ad (kullanıcının seçtiği dosya). Boşsa çalışma kopyasının dosya adı.</summary>
        public string MediaDisplayName
        {
            get { return _mediaDisplayName; }
            set
            {
                if (_mediaDisplayName == value) return;
                _mediaDisplayName = value;
                Invalidate();
            }
        }
        private string _mediaDisplayName;

        /// <summary>Tüm videoyu görünür alana sığdıracak ölçek: genişlik / süre, ama en az 40 px/sn (300 ms'lik efekt ≥ 12 px) ve 10..1000 aralığında.</summary>
        public static double FitPixelsPerSecond(int widthPx, long durationMs)
        {
            double fit = durationMs > 0 ? widthPx / (durationMs / 1000.0) : 100;
            return Math.Max(MinFitPixelsPerSecond, Math.Max(MinPixelsPerSecond, Math.Min(MaxPixelsPerSecond, fit)));
        }

        /// <summary>Sığdırırken son klibin sağındaki "+ Ekle" de görünsün diye ona yer bırakılır (G96).</summary>
        private int FitWidth { get { return Math.Max(1, TimeAreaWidth - InviteWidth(UiText.T("timeline.addAfter")) - UiTheme.Gap); } }

        /// <summary>Ölçeği projenin tamamı görünsün diye ayarlar ve başa kaydırır (video/proje açılınca çağrılır; tek videoda videonun süresi).</summary>
        public void FitToMedia()
        {
            if (_session == null || _session.Document.Media == null) return;
            PixelsPerSecond = FitPixelsPerSecond(FitWidth, Math.Max(MyProject.Engine.Render.RenderService.ProjectLengthMs(_session.Document), _session.Document.Media.DurationMs));
            ScrollMs = 0;
        }

        /// <summary>"Sığdır": TÜM projeyi (en geç biten öğeye kadar) görünür alana sığdırır ve başa kaydırır.</summary>
        public void FitToProject()
        {
            if (_session == null) return;
            long end = Timeline.ProjectDurationMs(_session.Document);
            if (end <= 0) return;
            PixelsPerSecond = FitPixelsPerSecond(FitWidth, end);
            ScrollMs = 0;
        }

        public double PixelsPerSecond
        {
            get { return _pps; }
            set
            {
                double v = Math.Max(MinPixelsPerSecond, Math.Min(MaxPixelsPerSecond, value));
                if (v == _pps) return;
                _pps = v;
                UpdateZoomSlider();
                SyncScrollBars();
                Invalidate();
            }
        }

        public long ScrollMs
        {
            get { return _scrollMs; }
            set
            {
                _scrollMs = Math.Max(0, value);
                SyncScrollBars();
                Invalidate();
            }
        }

        /// <summary>Cetvel + işaret adları satırının toplam yüksekliği (iz satırları bunun altında başlar). G98: işaret yokken adlar satırı yer kaplamaz.</summary>
        public int HeaderHeight { get { return UiTheme.TimelineRulerHeight + (_session != null && _session.Document.Markers.Count > 0 ? UiTheme.TimelineMarkerHeight : 0); } }
        public int LaneHeight { get { return UiTheme.RowHeight + UiTheme.SmallGap; } }
        /// <summary>İlk efekt izinin alt satır sayısı: binen efekt yoksa 1, efekt yoksa 0 (G96: satır = iz, zincirdeki sıra değil).</summary>
        public int LaneCount
        {
            get
            {
                Track t = _session != null ? _session.Document.EffectsTrack : null;
                return t != null && t.Items.Count > 0 ? RowOf(t).LaneCount : 0;
            }
        }

        /// <summary>Video izi (küçük resim şeridi) yüksekliği: efekt satırının 1.5 katı.</summary>
        public int VideoTrackHeight { get { return GetTrackHeight("video"); } }
        /// <summary>Videonun ses bölümü (dalga formu) yüksekliği.</summary>
        public int AudioTrackHeight { get { return UiTheme.RowHeight - UiTheme.Gap; } }
        /// <summary>
        /// Ses izi satırı: bar + ince boşluk. G98: Sessiz/Solo adın sağında durur, altında ayrı satır istemez.
        /// </summary>
        public int AudioLaneHeight { get { return GetTrackHeight("audio") + UiTheme.SmallGap; } }
        /// <summary>Görüntü izleri ile ses izleri arasındaki ayırıcı bandın yüksekliği (G43-b: ses izleri hep en altta).</summary>
        public int SectionGapHeight { get { return UiTheme.SmallGap; } }

        /// <summary>
        /// Kısayol tablosu. Varsayılan: yalnız varsayılan tuşlar (dosyaya bakmaz → testler belirlenimli); editör formu kullanıcının
        /// shortcuts.json'unu yükleyip buraya verir.
        /// </summary>
        public ShortcutMap Shortcuts
        {
            get { return _shortcuts; }
            set { _shortcuts = value ?? new ShortcutMap(); }
        }
        private ShortcutMap _shortcuts = new ShortcutMap();

        /// <summary>Bir sürükleme sürüyor mu (Esc önce sürüklemeyi iptal eder, seçimi bırakmaz).</summary>
        public bool IsDragging { get { return _mode != DragMode.None && _mode != DragMode.Seek; } }

        /// <summary>Kamera keyframe'lerinin cetvelin altındaki ince satırı (yalnız kamerada anahtar varsa görünür).</summary>
        public int CameraRowHeight { get { return UiTheme.SmallGap * 3; } }
        /// <summary>Soldaki iz başlığı sütununun genişliği; zaman bunun sağında başlar.</summary>
        public int ContentLeft { get { return UiTheme.TimelineHeaderWidth; } }

        /// <summary>Test için: ilk video izinin küçük resim şeridi dikdörtgeni (denetim koordinatları; yoksa Empty).</summary>
        public Rectangle VideoTrackBounds
        {
            get
            {
                RowInfo r = FirstRowOf(ProjectDocument.VideoKind);
                return r == null ? Rectangle.Empty : new Rectangle(0, AbsY(r.Top), CanvasWidth, VideoTrackHeight);
            }
        }

        /// <summary>Test için: ilk video izinin ses (dalga formu) bölümü; yoksa Empty.</summary>
        public Rectangle AudioTrackBounds
        {
            get
            {
                RowInfo r = FirstRowOf(ProjectDocument.VideoKind);
                return r == null || !r.HasAudioPart ? Rectangle.Empty : new Rectangle(0, AbsY(r.Top) + VideoTrackHeight, CanvasWidth, AudioTrackHeight);
            }
        }

        public void Attach(EditorSession session, IEffectSource effects, Func<long> playheadMs, Action<long> seekMs)
        {
            _session = session;
            _effects = effects;
            _playheadMs = playheadMs;
            _seekMs = seekMs;
            _lastPlayhead = PlayheadNow;
            if (!DesignMode) _timer.Start();
            RefreshFromDocument();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            EnsureStrips();   // tutamak yokken gelen medyalar şimdi yüklensin (BeginInvoke tutamak ister)
            SyncReverseProxies();   // G68: açılan projede ters klip varsa kopyası arka planda hazırlanır
        }

        /// <summary>Session.Changed'de çağrılır. Seçim kimlikle korunur; sürüklenen öğe yok olduysa sürükleme iptal edilir.</summary>
        public void RefreshFromDocument()
        {
            if (_session == null) return;
            _layoutRevision = -1;   // satırlar yeniden hesaplansın
            PruneSelection();
            if (_mode != DragMode.None && _dragId != null && FindInfo(_dragId) == null) CancelDrag();
            EnsureStrips();
            SyncReverseProxies();   // G68
            SyncScrollBars();
            Invalidate();
        }

        public void SelectById(string id)
        {
            if (id != null && (_session == null || (FindInfo(id) == null && !TransitionExists(id)))) id = null;
            SetSelection(id == null ? new string[0] : new[] { id });
            Invalidate();
        }

        /// <summary>Birden çok öğeyi birlikte seçer (olmayan kimlikler atlanır).</summary>
        public void SelectByIds(IEnumerable<string> ids)
        {
            SetSelection((ids ?? new string[0]).Where(i => _session != null && FindInfo(i) != null));
            Invalidate();
        }

        /// <summary>Test için: çubuğun denetim koordinatlarındaki dikdörtgeni (satır görünür değilse bile hesaplanır). Yoksa Rectangle.Empty.</summary>
        public Rectangle GetItemBounds(string id)
        {
            ItemInfo it = _session != null && id != null ? FindInfo(id) : null;
            return it == null ? Rectangle.Empty : BarRect(it);
        }

        public long MsAtX(int x) { return _scrollMs + (long)Math.Round((x - ContentLeft) * 1000.0 / _pps); }
        public int XAtMs(long ms) { return ContentLeft + (int)Math.Round((ms - _scrollMs) * _pps / 1000.0); }

        /// <summary>Efektin kendi izinde çizildiği alt satır (0 = en üst); efekt değilse −1.</summary>
        public int LaneOf(string id)
        {
            ItemInfo it = FindInfo(id);
            return it != null && it.Kind == ItemKind.Effect ? it.Lane : -1;
        }

        // ---------------------------------------------------------------- Geometri

        private int CanvasWidth { get { return ClientSize.Width - (_vbar.Visible ? _vbar.Width : 0); } }
        private int CanvasHeight { get { return ClientSize.Height - _barRow.Height; } }
        /// <summary>Zamanın çizildiği genişlik (iz başlığı sütunundan sonrası).</summary>
        private int TimeAreaWidth { get { return Math.Max(1, CanvasWidth - ContentLeft); } }
        /// <summary>İz satırlarının göründüğü yükseklik (cetvel + işaret satırından sonrası).</summary>
        private int ViewHeight { get { return Math.Max(0, CanvasHeight - HeaderHeight); } }
        private long PlayheadNow { get { return _playheadMs != null ? _playheadMs() : 0; } }
        private long VisibleMs { get { return (long)Math.Round(TimeAreaWidth * 1000.0 / _pps); } }

        private bool Ctrl { get { return (CurrentModifiers & Keys.Control) == Keys.Control; } }
        private bool Shift { get { return (CurrentModifiers & Keys.Shift) == Keys.Shift; } }
        private bool Alt { get { return (CurrentModifiers & Keys.Alt) == Keys.Alt; } }

        /// <summary>İçerik koordinatındaki y'yi denetim koordinatına çevirir (cetvel altı + kaydırma).</summary>
        private int AbsY(int contentY) { return HeaderHeight + contentY - _scrollY; }

        private long FrameMs
        {
            get
            {
                FrameRate fps;
                if (_session == null || !FrameRate.TryParse(_session.Document.Fps, out fps) || !fps.IsValid) return 33;
                return Math.Max(1, (long)Math.Ceiling(1000.0 * fps.Den / fps.Num));
            }
        }

        private void SyncScrollBars()
        {
            if (_session == null) return;
            _syncing = true;
            try
            {
                EnsureLayout();
                // yatay: içerik = proje süresi / işaretler + biraz boşluk
                long total = Timeline.ProjectDurationMs(_session.Document);
                foreach (Marker m in _session.Document.Markers) total = Math.Max(total, m.AtMs);
                total += 2000;
                int large = (int)Math.Max(1, Math.Min(int.MaxValue / 4, VisibleMs));
                int max = (int)Math.Min(int.MaxValue / 2, Math.Max(total, large));
                _hbar.Minimum = 0;
                _hbar.LargeChange = large;
                _hbar.SmallChange = Math.Max(1, large / 10);
                _hbar.Maximum = max + large - 1;
                _hbar.Value = (int)Math.Max(0, Math.Min(_scrollMs, _hbar.Maximum - large + 1));

                // dikey: satırlar yüksekliği aşarsa
                int content = _contentHeight;
                int view = ViewHeight;
                bool need = content > view && view > 0;
                _vbar.Visible = need;
                if (need)
                {
                    _vbar.Minimum = 0;
                    _vbar.LargeChange = view;
                    _vbar.SmallChange = LaneHeight;
                    _vbar.Maximum = content + view - 1;
                    _scrollY = Math.Max(0, Math.Min(_scrollY, content - view));
                    _vbar.Value = _scrollY;
                }
                else _scrollY = 0;
            }
            finally { _syncing = false; }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SyncScrollBars();
        }

        // ---------------------------------------------------------------- Seçim, durum

        private void SetSelection(IEnumerable<string> ids)
        {
            List<string> next = ids.Distinct().ToList();
            bool same = next.Count == _selected.Count && next.All(_selected.Contains);
            if (!same)
            {
                _selected.Clear();
                _selected.AddRange(next);
                // elmaslar yalnız seçili öğelerin anahtarlarıdır
                _selectedDiamonds.RemoveAll(d => d.OwnerId != CameraData.Id && !_selected.Contains(d.OwnerId));
            }
            else
            {
                // aynı küme, ama sıra (birincil öğe) değişmiş olabilir
                _selected.Clear();
                _selected.AddRange(next);
            }
            if (!same)
            {
                var handler = SelectedItemChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private void PruneSelection()
        {
            var alive = _selected.Where(id => FindInfo(id) != null || TransitionExists(id)).ToList();   // G53: geçiş kimliği (tr_N) de seçilebilir
            if (alive.Count != _selected.Count) SetSelection(alive);
            _selectedDiamonds.RemoveAll(d => !DiamondExists(d));
        }

        private bool IsSelected(string id) { return _selected.Contains(id); }

        private void Report(string text, bool isError)
        {
            var handler = StatusChanged;
            if (handler != null) handler(text, isError);
        }

        // ---------------------------------------------------------------- Komut gönderme

        private bool Send(string command, JObject args, string okText)
        {
            CommandResult r = _session.Execute(command, args);
            return Finish(r, okText);
        }

        private bool SendBatch(JArray commands, string okText)
        {
            CommandResult r = _session.ExecuteBatch(commands);
            return Finish(r, okText);
        }

        private bool Finish(CommandResult r, string okText)
        {
            _guideMs = -1;
            _dropActive = false;
            Invalidate();
            if (r.Ok) { Report(okText, false); return true; }
            Report(EffectListView.ErrorText(r), true);
            return false;
        }

        /// <summary>
        /// Zarf JSON'u: orijinal zarfın BÜTÜN alanları (yükseliş eğrisi + nabız dahil), yalnız tutma süresi verilen değer.
        /// (Eskiden yalnız 4 alan taşınırdı; çoğaltmada attackCurve/holdPulse kaybolurdu.)
        /// </summary>
        internal static JObject EnvelopeJson(EnvelopeData original, int holdMs)
        {
            return ItemCopy.EnvelopeJson(original, holdMs);
        }

        private static JObject Cmd(string name, JObject args)
        {
            return new JObject { ["command"] = name, ["args"] = args };
        }

        // ---------------------------------------------------------------- Oynatma kafası zamanlayıcısı

        private void OnPlayheadTick()
        {
            if (_session == null || _playheadMs == null) return;
            long p = PlayheadNow;
            if (p == _lastPlayhead)
            {
                // Kafa kıpırdamıyor: bir süre sonra yavaş zamanlayıcıya dön
                if (++_stillTicks >= PlayheadStillTicks) SetTimerInterval(PlayheadTimerMs);
                return;
            }
            _stillTicks = 0;
            SetTimerInterval(PlayheadActiveTimerMs);

            long old = _lastPlayhead;
            _lastPlayhead = p;
            if (_mode == DragMode.None)
            {
                // kafa görünür alandan çıktıysa görünür alanın başından %10 içeriye kaydır (ScrollMs tüm kontrolü yeniler)
                int x = XAtMs(p);
                if (x < ContentLeft || x >= CanvasWidth) { ScrollMs = p - VisibleMs / 10; return; }
            }
            // Yalnız eski ve yeni kafa şeridi yenilenir (cetvel + satırlar dahil dikey şerit), tüm kontrol değil
            InvalidatePlayheadStrip(old);
            InvalidatePlayheadStrip(p);
        }

        private void SetTimerInterval(int ms)
        {
            if (_timer.Interval != ms) _timer.Interval = ms;
        }

        /// <summary>Kafanın çizildiği dikey şeridi (çizgi + üstteki üçgen genişliği kadar) geçersiz kılar.</summary>
        private void InvalidatePlayheadStrip(long ms)
        {
            if (ms < 0) { Invalidate(); return; }
            int half = UiTheme.PlayheadHandleSize / 2 + 2;
            int x = XAtMs(ms);
            Invalidate(new Rectangle(x - half, 0, half * 2 + 1, Height));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _tip.Dispose();
                _strips.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
