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

        internal const string PlayTip = "Oynat (Boşluk)";
        internal const string PauseTip = "Durdur (Boşluk)";
        internal const string MuteTip = "Sesi kapat";
        internal const string UnmuteTip = "Sesi aç (şu an sessiz)";
        internal const string FullscreenTip = "Tam ekran (F)";
        internal const string ExitFullscreenTip = "Pencereye dön (Esc)";

        private readonly IconButton _play = new IconButton { Kind = ButtonKind.Primary, Glyph = IconGlyphs.Play, ToolTipText = PlayTip };
        private readonly IconButton _back = new IconButton { Glyph = IconGlyphs.PreviousFrame, ToolTipText = "Önceki kare (←)" };
        private readonly IconButton _forward = new IconButton { Glyph = IconGlyphs.NextFrame, ToolTipText = "Sonraki kare (→)" };
        private readonly ModernSlider _slider = new ModernSlider();
        private readonly IconButton _mute = new IconButton { Glyph = IconGlyphs.Volume, ToolTipText = MuteTip };
        private readonly ModernSlider _volume = new ModernSlider();
        private readonly IconButton _fullscreen = new IconButton { Glyph = IconGlyphs.FullScreen, ToolTipText = FullscreenTip };
        private bool _exitMode;
        private readonly Label _label = new Label();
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
            _slider.AccessibleName = "Konum";

            // Önizleme ses seviyesi 0–100 (yalnız bu oturum; dışa aktarma sesini değiştirmez)
            _volume.Dock = DockStyle.Fill;
            _volume.Minimum = 0;
            _volume.Maximum = 100;
            _volume.SmallStep = 5;
            _volume.LargeStep = 10;
            _volume.DefaultValue = DefaultVolumePercent;
            _volume.Value = DefaultVolumePercent;
            _volume.TabStop = false;
            _volume.AccessibleName = "Önizleme ses seviyesi";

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
        private readonly RoundButton _muteToggle = new RoundButton { Text = "Sessiz", Kind = ButtonKind.Secondary };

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
            _muteToggle.Text = _muted ? "Sesi aç" : "Sessiz";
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

        public string LabelText { get { return _label.Text; } }

        /// <summary>Konum kaydırıcısı (test/tanı için).</summary>
        public ModernSlider Slider { get { return _slider; } }

        private void TogglePlay()
        {
            if (_player == null) return;
            if (_player.IsPlaying) _player.Pause(); else _player.Play();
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
            _label.Text = Format(nowMs) + " / " + Format(totalMs) + " · kare " + cur.ToString(CultureInfo.InvariantCulture);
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
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
