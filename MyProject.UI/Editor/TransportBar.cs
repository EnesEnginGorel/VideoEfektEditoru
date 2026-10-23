using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.Video;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Oynat/Durdur, kare adımı, kaydırıcı ve süre etiketi. Yalnız PreviewPlayer'a komut gönderir; durumu 150 ms'de bir
    /// oynatıcıdan okur (oynatıcı kendi iş parçacığında asenkron ilerlediği için olay yerine yoklama yeterli ve basit).
    /// Düğmeler RoundButton, konum kaydırıcısı ModernSlider (kullanıcı sürüklerken değer koddan atanmaz: G20 kuralı).
    /// </summary>
    public class TransportBar : UserControl
    {
        private const int RefreshMs = 150;          // dururken
        private const int PlayingRefreshMs = 33;    // oynarken (~30 fps): kafa akıcı ilerlesin
        private const int FastStepFrames = 10;

        private readonly RoundButton _play = new RoundButton { Kind = ButtonKind.Primary };
        private readonly RoundButton _back = new RoundButton { Kind = ButtonKind.Secondary };
        private readonly RoundButton _forward = new RoundButton { Kind = ButtonKind.Secondary };
        private readonly ModernSlider _slider = new ModernSlider();
        private readonly Label _label = new Label();
        private readonly Timer _timer = new Timer();
        private PreviewPlayer _player;
        private FrameRate _fps = new FrameRate(30, 1);
        private bool _assigning;   // kaydırıcıya koddan değer atılıyor: ValueChanged Seek göndermesin

        public TransportBar()
        {
            _play.Text = "Oynat";
            _back.Text = "◀ kare";
            _forward.Text = "kare ▶";
            _play.AccessibleName = "Oynat / Durdur";
            _back.AccessibleName = "Önceki kare";
            _forward.AccessibleName = "Sonraki kare";
            foreach (RoundButton b in new[] { _play, _back, _forward })
            {
                b.Dock = DockStyle.Fill;
                b.TabStop = false;   // Space/oklar forma gider (kısayol), düğme odak çalmaz
            }

            _slider.Dock = DockStyle.Fill;
            _slider.Minimum = 0;
            _slider.Maximum = 0;
            _slider.SmallStep = 1;
            _slider.LargeStep = FastStepFrames;
            _slider.TabStop = false;
            _slider.AccessibleName = "Konum";

            _label.AutoSize = false;
            _label.Dock = DockStyle.Fill;
            _label.TextAlign = ContentAlignment.MiddleRight;
            _label.Font = UiTheme.MonoFont;

            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                RowCount = 1,
                Padding = new Padding(UiTheme.Space2)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ButtonWidth));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ButtonWidth));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ButtonWidth));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.LabelWidth * 2));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            table.Controls.Add(_back, 0, 0);
            table.Controls.Add(_play, 1, 0);
            table.Controls.Add(_forward, 2, 0);
            table.Controls.Add(_slider, 3, 0);
            table.Controls.Add(_label, 4, 0);
            Controls.Add(table);
            Height = UiTheme.ControlHeight + UiTheme.Space2 * 2 + UiTheme.Space1;

            _play.Click += (s, e) => TogglePlay();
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
            _timer.Start();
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
                // Home/End yazı kutularında satır başı/sonu içindir: oralarda dokunma
                case Keys.Home: if (IsTextInputFocused()) return false; _player.Seek(0); return true;
                case Keys.End: if (IsTextInputFocused()) return false; _player.Seek(Math.Max(0, _player.FrameCount - 1)); return true;
            }
            return false;
        }

        private bool IsTextInputFocused()
        {
            Form form = FindForm();
            Control active = form == null ? null : form.ActiveControl;
            // İç içe kapsayıcılarda (RoundInputBox, NumberBox gibi UserControl'ler) en içteki odaklı kontrole in
            while (active is ContainerControl && ((ContainerControl)active).ActiveControl != null) active = ((ContainerControl)active).ActiveControl;
            return active is TextBoxBase || active is ComboBox || active is NumericUpDown || active is NumberBox || active is RoundInputBox;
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

            bool playing = _player.IsPlaying;
            _play.Text = playing ? "Durdur" : "Oynat";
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
