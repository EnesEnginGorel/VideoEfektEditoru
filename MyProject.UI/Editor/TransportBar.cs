using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using MyProject.Video;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// İki satır: üstte konum kaydırıcısı + süre etiketi; altta kare adımı, Oynat/Durdur, önizleme sesi (sessiz + seviye) ve Tam ekran. Yalnız PreviewPlayer'a komut gönderir; durumu 150 ms'de bir
    /// oynatıcıdan okur (oynatıcı kendi iş parçacığında asenkron ilerlediği için olay yerine yoklama yeterli ve basit).
    /// Düğmeler IconButton (G38: yazı değil simge; üstüne gelince ipucu kısayoluyla), konum kaydırıcısı ModernSlider
    /// (kullanıcı sürüklerken değer koddan atanmaz: G20 kuralı). Durum değişince glif + ipucu değişir (Oynat ↔ Durdur, Ses ↔ Sessiz).
    /// </summary>
    public class TransportBar : UserControl
    {
        private const int RefreshMs = 150;          // dururken
        private const int PlayingRefreshMs = 33;    // oynarken (~30 fps): kafa akıcı ilerlesin
        private const int FastStepFrames = 10;
        private const int DefaultVolumePercent = 80;

        internal static string PlayTip { get { return UiText.T("transport.play"); } }
        internal static string PauseTip { get { return UiText.T("transport.stop"); } }
        internal static string MuteTip { get { return UiText.T("transport.mute"); } }
        internal static string UnmuteTip { get { return UiText.T("transport.unmuteMuted"); } }
        internal static string FullscreenTip { get { return UiText.T("transport.fullscreen"); } }
        internal static string ExitFullscreenTip { get { return UiText.T("transport.backToWindow"); } }

        private readonly IconButton _play = new IconButton { Kind = ButtonKind.Primary, Glyph = IconGlyphs.Play, ToolTipText = PlayTip };
        private readonly IconButton _back = new IconButton { Glyph = IconGlyphs.PreviousFrame, ToolTipText = UiText.T("transport.prevFrame") };
        private readonly IconButton _forward = new IconButton { Glyph = IconGlyphs.NextFrame, ToolTipText = UiText.T("transport.nextFrame") };
        private readonly ModernSlider _slider = new ModernSlider();
        private readonly IconButton _mute = new IconButton { Glyph = IconGlyphs.Volume, ToolTipText = MuteTip };
        private readonly ModernSlider _volume = new ModernSlider();
        private readonly IconButton _fullscreen = new IconButton { Glyph = IconGlyphs.FullScreen, ToolTipText = FullscreenTip };
        private bool _exitMode;
        private readonly TimeLabel _label = new TimeLabel();
        private readonly Timer _timer = new Timer();
        private PreviewPlayer _player;
        private FrameRate _fps = new FrameRate(30, 1);
        private bool _assigning;   // kaydırıcıya koddan değer atılıyor: ValueChanged Seek göndermesin
        private bool _muted;

        public TransportBar()
        {
            foreach (IconButton b in new[] { _play, _back, _forward, _mute, _fullscreen })
            {
                b.Anchor = AnchorStyles.None;   // hücrede ortalı, kare (32×32) kalır
                b.Margin = new Padding(0);
                b.TabStop = false;   // Space/oklar forma gider (kısayol), düğme odak çalmaz
            }

            _slider.Dock = DockStyle.Fill;
            _slider.Minimum = 0;
            _slider.Maximum = 0;
            _slider.SmallStep = 1;
            _slider.LargeStep = FastStepFrames;
            _slider.TabStop = false;
            _slider.AccessibleName = UiText.T("transport.position");

            // Önizleme ses seviyesi 0–100 (yalnız bu oturum; dışa aktarma sesini değiştirmez)
            _volume.Dock = DockStyle.Fill;
            _volume.Minimum = 0;
            _volume.Maximum = 100;
            _volume.SmallStep = 5;
            _volume.LargeStep = 10;
            _volume.DefaultValue = DefaultVolumePercent;
            _volume.Value = DefaultVolumePercent;
            _volume.TabStop = false;
            _volume.AccessibleName = UiText.T("transport.volume");

            _label.AutoSize = false;
            _label.Dock = DockStyle.Fill;
            _label.TextAlign = ContentAlignment.MiddleRight;
            _label.Font = UiTheme.MonoFont;

            // Üst satır: kaydırıcı + süre; alt satır: düğmeler (orta panel dar olsa da hepsi sığsın diye iki satır)
            var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.LabelWidth * 2));
            top.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            top.Controls.Add(_slider, 0, 0);
            top.Controls.Add(_label, 1, 0);

            int iconW = UiTheme.IconButtonSize + 2;
            // Alt satır: [⏮ ▶ ⏭] | araç yuvası (G43-c: Böl ▾, Sil ▾, ◆ Keyframe, ＋ Medya…) | ses yuvası (Ses) | 🔊 ━━ | ⛶
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 7, RowCount = 1, Margin = new Padding(0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, iconW));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, iconW));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, iconW));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, iconW));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, iconW));
            bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _toolSlot = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(UiTheme.Space2, 0, 0, 0), Padding = new Padding(0) };
            _audioSlot = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0), Padding = new Padding(0) };
            bottom.Controls.Add(_back, 0, 0);
            bottom.Controls.Add(_play, 1, 0);
            bottom.Controls.Add(_forward, 2, 0);
            bottom.Controls.Add(_toolSlot, 3, 0);
            bottom.Controls.Add(_audioSlot, 4, 0);
            bottom.Controls.Add(_mute, 5, 0);   // 🔊: tıklayınca ses seviyesi açılır paneli (kaydırıcı + Sessiz); satırda kaydırıcı YOK
            bottom.Controls.Add(_fullscreen, 6, 0);
            BuildVolumePopup();

            int rowH = UiTheme.ControlHeight + UiTheme.Space1;
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(UiTheme.Space1, UiTheme.Space2, UiTheme.Space1, UiTheme.Space2)   // yanlarda dar: araç satırına yer
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, rowH));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, rowH));
            table.Controls.Add(top, 0, 0);
            table.Controls.Add(bottom, 0, 1);
            Controls.Add(table);
            Height = 2 * rowH + UiTheme.Space2 * 2 + UiTheme.Space1;
            UpdateMuteText();

            _play.Click += (s, e) => TogglePlay();
            _mute.Click += (s, e) => ShowVolumePopup();
            _volume.ValueChanged += (s, e) => { if (!_assigning) PushVolume(); };
            _fullscreen.Click += (s, e) => RequestFullscreen();
            _back.Click += (s, e) => Step(-1);
            _forward.Click += (s, e) => Step(1);
            // ValueChanged yalnız kullanıcı kaydırınca Seek gönderir (koddan atama _assigning ile ayrılır)
            _slider.ValueChanged += (s, e) => { if (!_assigning && _player != null) _player.Seek((long)_slider.Value); };

            _timer.Interval = RefreshMs;
            _timer.Tick += (s, e) => UpdateFromPlayer();
        }

        public void Attach(PreviewPlayer player)
        {
            _player = player;
            if (_player != null)
            {
                // Aynı oynatıcıya bağlı başka çubuk (tam ekran) varsa onun ayarını devral
                _muted = _player.Muted;
                SetVolumeSlider(_player.Volume);
                UpdateMuteText();
            }
            _timer.Start();
        }

        /// <summary>"Tam ekran" düğmesi ya da F tuşu (form açar/kapatır).</summary>
        public event EventHandler FullscreenRequested;

        /// <summary>true: tam ekran düğmesi "Pencereye dön (Esc)" olur (tam ekran penceresindeki çubuk).</summary>
        public bool FullscreenExitMode
        {
            get { return _exitMode; }
            set
            {
                _exitMode = value;
                _fullscreen.SetIcon(value ? IconGlyphs.BackToWindow : IconGlyphs.FullScreen, value ? ExitFullscreenTip : FullscreenTip);
            }
        }

        /// <summary>Ses seviyesi kaydırıcısı (0–100), düğmeler (test/tanı için).</summary>
        public ModernSlider VolumeSlider { get { return _volume; } }
        public IconButton MuteButton { get { return _mute; } }
        public IconButton FullscreenButton { get { return _fullscreen; } }
        public IconButton PlayButton { get { return _play; } }
        public IconButton BackButton { get { return _back; } }
        public IconButton ForwardButton { get { return _forward; } }
        public bool IsMuted { get { return _muted; } }

        // ---------------------------------------------------------------- G98: editörün tek satırlık düzeni

        private readonly IconButton _start = new IconButton { Glyph = IconGlyphs.GoStart, ToolTipText = UiText.T("transport.goStart"), TabStop = false };
        private readonly IconButton _end = new IconButton { Glyph = IconGlyphs.GoEnd, ToolTipText = UiText.T("transport.goEnd"), TabStop = false };
        private readonly ToolTip _tip = new ToolTip();
        private EditStripButton[] _view;      // null = eski iki satırlı düzen (tam ekran penceresi)
        private EditStripButton _expanded;    // üstüne gelinen görünüm düğmesi (yazısı açık)
        private Panel _row;
        private string _stats = "";

        public IconButton StartButton { get { return _start; } }
        public IconButton EndButton { get { return _end; } }

        /// <summary>
        /// Editörün düzeni: solda süre + ses, TAM ORTADA oynatma, sağda görünüm düğmeleri. Konum kaydırıcısı yoktur: aynı işi hemen altındaki zaman
        /// çizgisinin kafası yapar. Görünüm düğmeleri simgedir; üstüne gelince adı SOLA doğru açılır, oynat düğmesi yerinden oynamaz.
        /// </summary>
        public void UseEditorLayout(params EditStripButton[] view)
        {
            _view = view;
            _row = new Panel { Dock = DockStyle.Fill };
            _play.Round = true;
            _play.Kind = ButtonKind.Ghost;
            _play.Size = new Size(UiTheme.PlayButtonSize, UiTheme.PlayButtonSize);
            _label.Dock = DockStyle.None;
            _label.Font = UiTheme.BodyFont;
            _label.TextAlign = ContentAlignment.MiddleLeft;
            foreach (Control c in new Control[] { _label, _mute, _start, _back, _play, _forward, _end, _fullscreen }) { c.Dock = DockStyle.None; c.Anchor = AnchorStyles.Top | AnchorStyles.Left; _row.Controls.Add(c); }
            foreach (EditStripButton b in view)
            {
                b.Kind = ButtonKind.Ghost;
                b.ShowText = false;
                b.Height = UiTheme.ControlHeight;
                b.MouseEnter += (s, e) => { _expanded = b; ArrangeRow(); };
                b.MouseLeave += (s, e) => { if (_expanded == b) { _expanded = null; ArrangeRow(); } };
                _row.Controls.Add(b);
            }
            _start.Click += (s, e) => { if (_player != null) _player.Seek(0); };
            _end.Click += (s, e) => { if (_player != null) _player.Seek(Math.Max(0, _player.FrameCount - 1)); };
            Controls.Clear();
            Controls.Add(_row);
            _row.Resize += (s, e) => ArrangeRow();
            Height = UiTheme.TransportHeight;
            ArrangeRow();
        }

        /// <summary>Süre yazısının ipucuna eklenen bilgi ("son kare 12,3 ms"; eskiden durum çubuğundaydı).</summary>
        public string Stats { get { return _stats; } set { _stats = value ?? ""; UpdateTimeTip(); } }

        private void UpdateTimeTip()
        {
            if (_view == null) return;
            string tip = LabelText + (_stats.Length > 0 ? "\n" + _stats : "");
            if (_tip.GetToolTip(_label) != tip) _tip.SetToolTip(_label, tip);
        }

        private void ArrangeRow()
        {
            if (_view == null || _row.Width <= 0) return;
            int small = UiTheme.IconButtonSize, gap = UiTheme.Space1, w = _row.Width;
            int centerW = 4 * small + 4 * gap + UiTheme.PlayButtonSize;
            int right = (_view.Length + 1) * small;
            int timeW = TimeLabel.WidthOf("00:00.000", "00:00.000");
            // Üçü yan yana sığmıyorsa süre ve görünüm düğmeleri altta ikinci satıra iner: hiçbir düğme kaybolmaz
            bool twoRows = w < centerW + 2 * Math.Max(right, timeW + small) + 2 * gap;
            int rowH = UiTheme.TransportHeight, wanted = twoRows ? rowH + small : rowH;
            if (Height != wanted) { Height = wanted; return; }
            Func<int, int, int> mid = (row, h) => row * rowH + ((row == 0 ? rowH : small) - h) / 2;
            int x = (w - centerW) / 2;
            foreach (IconButton b in new[] { _start, _back, _play, _forward, _end }) { b.Location = new Point(x, mid(0, b.Height)); x += b.Width + gap; }
            int second = twoRows ? 1 : 0;
            _label.SetBounds(gap, mid(second, small), timeW, small);
            _mute.Location = new Point(_label.Right, mid(second, small));
            int r = w - small;
            _fullscreen.Location = new Point(r, mid(second, small));
            int limit = twoRows ? _mute.Right + gap : (w + centerW) / 2 + gap;
            for (int i = _view.Length - 1; i >= 0; i--)
            {
                EditStripButton b = _view[i];
                int bw = small;
                bool text = false;
                if (b == _expanded)
                {
                    int full = b.NaturalWidth(true) + gap;
                    text = r - full - i * small >= limit;   // soldaki komşulara da yer kalıyorsa açılır; yoksa ipucu yeter
                    if (text) bw = full;
                }
                b.ShowText = text;
                r -= bw;
                b.SetBounds(r, mid(second, small), bw, small);
            }
        }

        private FlowLayoutPanel _toolSlot, _audioSlot;
        /// <summary>
        /// Oynatma satırındaki araç yuvası (⏭'in sağı): düzenleme araçları buraya konur (G43-c). Form doldurur; başka formlar (tam ekran) boş bırakır.
        /// </summary>
        public FlowLayoutPanel ToolSlot { get { return _toolSlot; } }
        /// <summary>Ses düğmesinin yuvası (ses simgesinin hemen solu).</summary>
        public FlowLayoutPanel AudioSlot { get { return _audioSlot; } }

        private void RequestFullscreen()
        {
            var handler = FullscreenRequested;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        // ---------------------------------------------------------------- Ses seviyesi açılır paneli (G43-c2: satırda yer açmak için)

        private ToolStripDropDown _volumePopup;
        private readonly RoundButton _muteToggle = new RoundButton { Text = UiText.T("timeline.silent"), Kind = ButtonKind.Secondary };

        private void BuildVolumePopup()
        {
            var panel = new Panel { Width = UiTheme.ButtonWidth * 2 + UiTheme.Space4, Height = UiTheme.ControlHeight + UiTheme.Space2 * 2, BackColor = UiTheme.SurfaceRaised };
            _volume.Dock = DockStyle.None;
            _volume.SetBounds(UiTheme.Space2, UiTheme.Space2, UiTheme.ButtonWidth + UiTheme.Space2, UiTheme.ControlHeight);
            _muteToggle.SetBounds(UiTheme.ButtonWidth + UiTheme.Space2 * 2 + UiTheme.Space1, UiTheme.Space2, UiTheme.ButtonWidth * 3 / 4, UiTheme.ControlHeight);
            _muteToggle.TabStop = false;
            _muteToggle.Click += (s, e) => ToggleMute();
            panel.Controls.Add(_volume);
            panel.Controls.Add(_muteToggle);
            var host = new ToolStripControlHost(panel) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = panel.Size };
            _volumePopup = new ToolStripDropDown { AutoClose = true, Padding = Padding.Empty, DropShadowEnabled = false };
            _volumePopup.Items.Add(host);
            ThemeToolStripRenderer.Style(_volumePopup);
        }

        /// <summary>🔊'e tık: ses seviyesi paneli açılır (kaydırıcı + Sessiz). Panel dışına tıklayınca kapanır.</summary>
        public void ShowVolumePopup()
        {
            if (_volumePopup == null) return;
            if (_volumePopup.Visible) { _volumePopup.Close(); return; }
            UpdateMuteText();
            _volumePopup.Show(_mute, new Point(-(_volumePopup.Width - _mute.Width), -_volumePopup.Height - UiTheme.Space1));
        }

        public bool VolumePopupVisible { get { return _volumePopup != null && _volumePopup.Visible; } }
        public void CloseVolumePopup() { if (_volumePopup != null) _volumePopup.Close(); }
        /// <summary>Açılan paneldeki Sessiz düğmesi (test/tanı için).</summary>
        public RoundButton MuteToggleButton { get { return _muteToggle; } }

        /// <summary>Sessiz aç/kapa (paneldeki "Sessiz" düğmesi).</summary>
        public void ToggleMute()
        {
            _muted = !_muted;
            UpdateMuteText();
            PushVolume();
        }

        private void UpdateMuteText()
        {
            _mute.SetIcon(_muted ? IconGlyphs.Mute : IconGlyphs.Volume, _muted ? UnmuteTip : MuteTip);
            _mute.Checked = _muted;
            _muteToggle.Text = _muted ? UiText.T("menu.unmute") : UiText.T("timeline.silent");
        }

        private void PushVolume()
        {
            if (_player != null) _player.SetVolume(_volume.Value / 100.0, _muted);
        }

        private void SetVolumeSlider(double volume01)
        {
            int v = (int)Math.Round(volume01 * 100);
            if ((int)_volume.Value == v) return;
            _assigning = true;
            try { _volume.Value = v; }
            finally { _assigning = false; }
        }

        /// <summary>Süre etiketi için videonun kare hızı (Video Aç sonrası form verir).</summary>
        public FrameRate Fps
        {
            get { return _fps; }
            set { if (value.IsValid) _fps = value; }
        }

        /// <summary>
        /// Oynatma kafasının ms'i (en yakın tam ms). Çizilen kareyi değil İSTENEN kareyi (TargetFrame) gösterir:
        /// sürüklerken kafa fareyle aynı yerde kalır, görüntü arkadan yetişir.
        /// </summary>
        public long PlayheadMs
        {
            get { return _player == null ? 0 : (long)Math.Round(TimeMap.MsOfFrame(_fps, _player.TargetFrame)); }
        }

        public string LabelText { get { return _labelFull; } }
        private string _labelFull = "";

        /// <summary>Konum kaydırıcısı (test/tanı için).</summary>
        public ModernSlider Slider { get { return _slider; } }

        /// <summary>G81: kullanıcı oynatmayı başlatmak üzere (▶ / Boşluk): süren "Göster" önce durdurulur.</summary>
        public event EventHandler BeforePlay;

        private void TogglePlay()
        {
            if (_player == null) return;
            if (_player.IsPlaying) { _player.Pause(); return; }
            var h = BeforePlay;
            if (h != null) h(this, EventArgs.Empty);
            _player.Play();
        }

        private void Step(int delta)
        {
            if (_player == null) return;
            _player.StepFrames(delta);
        }

        /// <summary>Klavye kısayolları; işlendiyse true. Form ProcessCmdKey'den çağırır.</summary>
        public bool HandleKey(Keys keyData)
        {
            if (_player == null) return false;
            Keys key = keyData & Keys.KeyCode;
            bool shift = (keyData & Keys.Shift) == Keys.Shift;
            if ((keyData & (Keys.Control | Keys.Alt)) != 0) return false;
            // Yazı kutusundayken (kütüphane araması, etiket, sayı kutusu) tuşlar yazıya gider: Boşluk boşluk, J/K/L/F harf,
            // oklar imleç olsun (G35: aramada Boşluk Oynat'a gidiyor, boşluk yazılmıyordu)
            if (IsTextInputFocused()) return false;

            int oneSecond = (int)Math.Round(_fps.Value);
            switch (key)
            {
                case Keys.Space: TogglePlay(); return true;
                case Keys.Left: Step(shift ? -FastStepFrames : -1); return true;
                case Keys.Right: Step(shift ? FastStepFrames : 1); return true;
                // M1'de J/L oynatma hızı değil, 1 sn atlama
                case Keys.J: Step(-oneSecond); return true;
                case Keys.K: _player.Pause(); return true;
                case Keys.L: Step(oneSecond); return true;
                case Keys.F: RequestFullscreen(); return true;
                case Keys.Home: _player.Seek(0); return true;
                case Keys.End: _player.Seek(Math.Max(0, _player.FrameCount - 1)); return true;
            }
            return false;
        }

        private bool IsTextInputFocused()
        {
            Form form = FindForm();
            Control active = form == null ? null : form.ActiveControl;
            // İç içe kapsayıcılarda (RoundInputBox, NumberBox gibi UserControl'ler) en içteki odaklı kontrole in
            while (active is ContainerControl && ((ContainerControl)active).ActiveControl != null) active = ((ContainerControl)active).ActiveControl;
            // ScrubSlider odaktayken ←/→ değerini adımlar (kare atlatmaz)
            return active is TextBoxBase || active is ComboBox || active is NumericUpDown || active is NumberBox || active is RoundInputBox
                || active is ScrubSlider;
        }

        public void UpdateFromPlayer()
        {
            if (_player == null) return;
            long count = _player.FrameCount;
            long cur = _player.TargetFrame;   // istenen kare: kullanıcı kaydırırken kaydırıcı/etiket geri atlamaz
            int max = (int)Math.Max(0, count - 1);
            int value = (int)Math.Min(Math.Max(0, cur), max);
            // Kullanıcı kaydırıcıyı tutuyorken koddan değer atanmaz
            if (!_slider.IsDragging)
            {
                _assigning = true;
                try
                {
                    if ((int)_slider.Maximum != max) _slider.Maximum = max;
                    if ((int)_slider.Value != value) _slider.Value = value;
                }
                finally { _assigning = false; }
            }

            if (!_volume.IsDragging)
            {
                SetVolumeSlider(_player.Volume);
                if (_muted != _player.Muted) { _muted = _player.Muted; UpdateMuteText(); }
            }

            bool playing = _player.IsPlaying;
            _play.SetIcon(playing ? IconGlyphs.Pause : IconGlyphs.Play, playing ? PauseTip : PlayTip);
            int wanted = playing ? PlayingRefreshMs : RefreshMs;
            if (_timer.Interval != wanted) _timer.Interval = wanted;
            double nowMs = TimeMap.MsOfFrame(_fps, cur);
            double totalMs = TimeMap.MsOfFrame(_fps, count);
            _labelFull = UiText.F("transport.frame", Format(nowMs), Format(totalMs), cur.ToString(CultureInfo.InvariantCulture));
            string shown = _view == null ? _labelFull : Format(nowMs) + TimeLabel.Separator + Format(totalMs);   // editörde kare numarası ipucunda
            _label.TwoTone = _view != null;
            if (_label.Text != shown) { _label.Text = shown; UpdateTimeTip(); }
        }

        /// <summary>Süre yazısı tek satırdır, bölünmez: şimdiki an belirgin, toplam süre soluk ("00:05.067 / 00:12.000").</summary>
        private sealed class TimeLabel : Label
        {
            public const string Separator = " / ";
            private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Left;

            public bool TwoTone { get; set; }

            private static int Measure(string text) { return TextRenderer.MeasureText(text, UiTheme.BodyFont, Size.Empty, Flags).Width; }
            public static int WidthOf(string now, string total) { return Measure(now) + Measure(Separator + total) + UiTheme.Space1; }

            protected override void OnPaint(PaintEventArgs e)
            {
                int at = TwoTone ? Text.IndexOf(Separator, StringComparison.Ordinal) : -1;
                if (at < 0) { base.OnPaint(e); return; }
                string now = Text.Substring(0, at);
                int w = Measure(now);
                TextRenderer.DrawText(e.Graphics, now, UiTheme.BodyFont, new Rectangle(0, 0, w + 1, Height), Enabled ? UiTheme.Text : UiTheme.MutedText, Flags);
                TextRenderer.DrawText(e.Graphics, Text.Substring(at), UiTheme.BodyFont, new Rectangle(w, 0, Math.Max(0, Width - w), Height), UiTheme.MutedText, Flags);
            }
        }

        /// <summary>"00:03.200" (dakika:saniye.milisaniye)</summary>
        private static string Format(double ms)
        {
            long total = (long)Math.Round(ms);
            long minutes = total / 60000;
            long seconds = (total / 1000) % 60;
            long millis = total % 1000;
            return minutes.ToString("00", CultureInfo.InvariantCulture) + ":" + seconds.ToString("00", CultureInfo.InvariantCulture)
                + "." + millis.ToString("000", CultureInfo.InvariantCulture);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _timer.Dispose(); _tip.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
