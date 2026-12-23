using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Audio;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Ses karıştırıcı paneli (G42). Sesi olan her video/ses izi için bir şerit: ad, ses düzeyi (ModernSlider, dB etiketi), Sessiz ve Solo
    /// anahtarları, oynarken tepe göstergesi (son 50 ms'lik tepe, 300 ms'de sönen). En altta Ana ses göstergesi; −1 dBFS aşılınca
    /// "sınırlanıyor" yazar. İş mantığı YOK: her değişiklik bir <c>setTrack</c> komutudur (kaydırıcı sürüklemesi tek geri al adımı:
    /// komutun CoalesceKey'i). Göstergeler PreviewPlayer.AudioLevels'tan 33 ms'de bir okunur.
    /// </summary>
    public class AudioMixerPanel : UserControl
    {
        private readonly FlowLayoutPanel _list = new SmoothFlowPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        private readonly Label _empty = new Label { AutoSize = false, TextAlign = ContentAlignment.TopLeft, Text = UiText.T("mixer.noAudio") };
        private readonly Label _masterName = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, Text = UiText.T("mixer.master") };
        private readonly Label _masterState = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleRight, Text = "" };
        private readonly LevelMeter _masterMeter = new LevelMeter();
        private readonly Panel _sfxHost = new Panel { Dock = DockStyle.Top };   // T2b: "Ses efekti ekle…" + kapalıyken nedeni
        private readonly RoundButton _sfxButton = new RoundButton { Kind = ButtonKind.Secondary, Name = "sfxOpen" };
        private readonly Label _sfxReason = new Label { AutoSize = false, TextAlign = ContentAlignment.TopLeft };
        private readonly RoundButton _musicButton = new RoundButton { Kind = ButtonKind.Secondary, Name = "musicOpen" };   // T5-2: "Müzik üret…" (boş çizgiye de)
        private readonly Panel _master = new Panel { Dock = DockStyle.Bottom };
        private readonly List<Strip> _strips = new List<Strip>();
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = UiTheme.MeterPollMs };
        private EditorSession _session;
        private PreviewPlayer _player;
        private Action<string, bool> _status;
        private bool _assigning;            // belgeden değer atanıyor: olaylar komut göndermesin
        private string _stripKey = "\u0001";
        private DateTime _lastTick = DateTime.UtcNow;
        private float _masterShown;
        private DateTime _limitingUntil = DateTime.MinValue;

        public AudioMixerPanel()
        {
            Width = UiTheme.MixerPanelWidth;
            _empty.Width = UiTheme.MixerPanelWidth - 2 * UiTheme.Space3;
            _empty.Height = UiTheme.RowHeight * 3;
            _empty.Margin = new Padding(UiTheme.Space3);

            _master.Height = UiTheme.RowHeight + UiTheme.Space1;   // tek satır: ad + gösterge + durum; kalan yer katman şeritlerinin
            _masterName.Font = UiTheme.BoldFont;
            _master.Controls.Add(_masterName);
            _master.Controls.Add(_masterState);
            _master.Controls.Add(_masterMeter);

            _sfxButton.Text = UiText.T("sfx.add");
            _sfxButton.SetBounds(UiTheme.Space3, 0, UiTheme.MixerPanelWidth - 2 * UiTheme.Space3, UiTheme.ControlHeight);
            _sfxButton.Click += (s, e) => { var h = SfxRequested; if (h != null) h(this, EventArgs.Empty); };
            _sfxReason.SetBounds(UiTheme.Space3, UiTheme.ControlHeight + UiTheme.Space1, UiTheme.MixerPanelWidth - 2 * UiTheme.Space3, UiTheme.RowHeight);
            _sfxReason.Text = UiText.T("sfx.needClip");
            _sfxHost.Controls.Add(_sfxButton);
            _sfxHost.Controls.Add(_sfxReason);
            _musicButton.Text = UiText.T("music.open");
            _musicButton.Click += (s, e) => { var h = MusicRequested; if (h != null) h(this, EventArgs.Empty); };
            _sfxHost.Controls.Add(_musicButton);
            SetSfxAvailable(false);

            Controls.Add(_list);
            Controls.Add(_master);
            Controls.Add(_sfxHost);
            AccessibleName = UiText.T("mixer.name");
            Resize += (s, e) => FitWidth();
            _timer.Tick += (s, e) => Tick();
        }

        /// <summary>"Ses efekti ekle…" tıklandı (pencereyi EditorForm açar).</summary>
        public event EventHandler SfxRequested;
        public RoundButton SfxButton { get { return _sfxButton; } }
        /// <summary>"Müzik üret…" tıklandı (pencereyi EditorForm açar).</summary>
        public event EventHandler MusicRequested;
        public RoundButton MusicButton { get { return _musicButton; } }
        /// <summary>Düğme kapalıyken gösterilen neden (açıkken null).</summary>
        public string SfxReasonText { get { return _sfxButton.Enabled ? null : _sfxReason.Text; } }

        // G98: panel sol kartın içinde durur; genişliği karta göre değişir (eskiden sabit 280 px)
        private static int Side { get { return UiTheme.Space1; } }
        private int StripWidth { get { return Math.Max(UiTheme.ButtonWidth * 2, Width - 2 * Side - UiTheme.ScrollBarAllowance); } }

        private void FitWidth()
        {
            int w = Width - 2 * Side;
            if (w <= 0) return;
            _sfxButton.SetBounds(Side, 0, w, UiTheme.ControlHeight);
            _sfxReason.SetBounds(Side, UiTheme.ControlHeight + UiTheme.Space1, w, UiTheme.RowHeight);
            _musicButton.SetBounds(Side, _musicButton.Top, w, UiTheme.ControlHeight);
            _empty.Width = w - UiTheme.Space2;
            int nameW = TextRenderer.MeasureText(_masterName.Text, _masterName.Font).Width + UiTheme.Space1;
            _masterName.SetBounds(Side, UiTheme.Space1, nameW, UiTheme.RowHeight);
            LayoutMaster(w, nameW);
            if (_session != null && _strips.Count > 0 && _strips[0].Width != StripWidth) { _stripKey = "\u0001"; RefreshFromDocument(); }
        }

        /// <summary>Gösterge adla durum yazısının arasını doldurur; durum yazısı yokken satırın sonuna kadar uzar.</summary>
        private void LayoutMaster(int w, int nameW)
        {
            int state = _masterState.Text.Length == 0 ? 0 : TextRenderer.MeasureText(_masterState.Text, _masterState.Font).Width + UiTheme.Space1;
            _masterState.SetBounds(Side + w - state, UiTheme.Space1, state, UiTheme.RowHeight);
            _masterMeter.SetBounds(Side + nameW, UiTheme.Space1 + (UiTheme.RowHeight - UiTheme.MeterHeight) / 2, Math.Max(UiTheme.Space4, w - nameW - state), UiTheme.MeterHeight);
        }

        /// <summary>Projede klip yoksa ses efekti eklenemez: düğme kapanır, altında nedeni yazar.</summary>
        private void SetSfxAvailable(bool available)
        {
            _sfxButton.Enabled = available;
            _sfxReason.Visible = !available;
            int y = UiTheme.ControlHeight + (available ? UiTheme.Space2 : UiTheme.Space1 + UiTheme.RowHeight + UiTheme.Space1);
            _musicButton.SetBounds(Side, y, Width - 2 * Side, UiTheme.ControlHeight);
            _sfxHost.Height = y + UiTheme.ControlHeight + UiTheme.Space2;
        }

        /// <summary>Test/tanı: şeritler (iz sırasıyla).</summary>
        public IReadOnlyList<Strip> Strips { get { return _strips; } }
        public LevelMeter MasterMeter { get { return _masterMeter; } }
        public string MasterStateText { get { return _masterState.Text; } }
        public string EmptyText { get { return _empty.Parent != null ? _empty.Text : null; } }

        /// <summary>Bir iz şeridinin kontrolleri.</summary>
        public sealed class Strip : Panel
        {
            public string TrackId { get; internal set; }
            public Label Title { get; internal set; }
            public ModernSlider Volume { get; internal set; }
            public Label VolumeLabel { get; internal set; }
            public ToggleSwitch Mute { get; internal set; }
            public ToggleSwitch Solo { get; internal set; }
            public LevelMeter Meter { get; internal set; }
        }

        public void Attach(EditorSession session, PreviewPlayer player, Action<string, bool> status)
        {
            _session = session;
            _player = player;
            _status = status;
            session.Changed += (s, e) => { if (IsHandleCreated && !IsDisposed) RefreshFromDocument(); };
            RefreshFromDocument();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) { RefreshFromDocument(); _timer.Start(); } else _timer.Stop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }

        // ---------------------------------------------------------------- Belgeden çiz

        /// <summary>Sesi olan izler: video/ses izi ve en az bir sesli klibi var (görüntü klibi ve sesi olmayan video sayılmaz).</summary>
        private static List<Track> AudibleTracks(ProjectDocument doc)
        {
            var list = new List<Track>();
            foreach (Track t in doc.Tracks)
            {
                if (!t.HasAudioSettings) continue;
                bool has = false;
                foreach (ClipItem c in t.Clips)
                {
                    if (c.IsImage) continue;
                    MediaRef m = doc.FindMedia(c.Media);
                    if (m != null && (m.Kind == MediaRef.AudioKind || m.Kind == MediaRef.VideoKind && m.HasAudio != false)) { has = true; break; }
                }
                if (has) list.Add(t);
            }
            return list;
        }

        private void RefreshFromDocument()
        {
            if (_session == null) return;
            SetSfxAvailable(_session.Document.Tracks.Any(t => t.Clips.Count > 0));
            ProjectDocument doc = _session.Document;     // komuttan sonra hep Session.Document oku (önbellek bayatlar)
            List<Track> tracks = AudibleTracks(doc);
            string key = string.Join("|", tracks.Select(t => t.Id + ":" + TimelineView.TrackName(doc, t) + ":" + (FirstClipFile(doc, t) ?? "")));
            if (key != _stripKey) Rebuild(doc, tracks, key);

            _assigning = true;
            try
            {
                foreach (Strip st in _strips)
                {
                    Track t = doc.FindTrack(st.TrackId);
                    if (t == null) continue;
                    if (!st.Volume.IsDragging) st.Volume.Value = Math.Round(t.Volume * 100.0);
                    st.VolumeLabel.Text = DbText(t.Volume);
                    if (st.Mute.Checked != t.Muted) st.Mute.Checked = t.Muted;
                    if (st.Solo.Checked != t.Solo) st.Solo.Checked = t.Solo;
                }
            }
            finally { _assigning = false; }
        }

        private static string FirstClipFile(ProjectDocument doc, Track t)
        {
            ClipItem c = t.Clips.FirstOrDefault();
            MediaRef m = c == null ? null : doc.FindMedia(c.Media);
            return m == null || m.Path == null ? null : Path.GetFileName(m.SourcePath ?? m.Path);   // kullanıcının dosya adı (önbellek kopyasınınki değil)
        }

        private void Rebuild(ProjectDocument doc, List<Track> tracks, string key)
        {
            _stripKey = key;
            _list.SuspendLayout();
            foreach (Strip st in _strips) { _list.Controls.Remove(st); st.Dispose(); }
            _strips.Clear();
            _list.Controls.Remove(_empty);
            int w = StripWidth;
            foreach (Track t in tracks)
            {
                Strip st = BuildStrip(t, TimelineView.TrackName(doc, t), FirstClipFile(doc, t), w);
                _strips.Add(st);
                _list.Controls.Add(st);
                UiTheme.Apply(st);
            }
            if (tracks.Count == 0) { _list.Controls.Add(_empty); UiTheme.Apply(_empty); }
            _list.ResumeLayout(true);
        }

        private Strip BuildStrip(Track t, string name, string file, int width)
        {
            int rowH = UiTheme.RowHeight;
            var st = new Strip
            {
                TrackId = t.Id,
                Width = width,
                Height = rowH * 3 + UiTheme.Space2 * 2 + UiTheme.MeterHeight,
                Margin = new Padding(Side, UiTheme.Space1, Side, UiTheme.Space1),
                Padding = new Padding(UiTheme.Space2)
            };
            st.Title = new Label { AutoSize = false, AutoEllipsis = true, Text = name + (file == null ? "" : " · " + file), TextAlign = ContentAlignment.MiddleLeft, Font = UiTheme.BoldFont };
            st.Title.SetBounds(UiTheme.Space2, UiTheme.Space1, width - 2 * UiTheme.Space2, rowH);

            st.Volume = new ModernSlider { Minimum = 0, Maximum = 200, SmallStep = 1, LargeStep = 10, DefaultValue = 100, AccessibleName = UiText.F("mixer.levelName", name) };
            st.Volume.SetBounds(UiTheme.Space2, UiTheme.Space1 + rowH, width - 2 * UiTheme.Space2 - UiTheme.ButtonWidth * 2 / 3, UiTheme.SliderHeight);
            st.VolumeLabel = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleRight, Font = UiTheme.MonoFont };
            st.VolumeLabel.SetBounds(width - UiTheme.Space2 - UiTheme.ButtonWidth * 2 / 3, UiTheme.Space1 + rowH, UiTheme.ButtonWidth * 2 / 3, UiTheme.SliderHeight);

            st.Mute = new ToggleSwitch { Text = UiText.T("timeline.silent"), AccessibleName = UiText.F("mixer.mutedName", name) };
            st.Solo = new ToggleSwitch { Text = UiText.T("timeline.solo"), AccessibleName = UiText.F("mixer.soloName", name) };
            int tgY = UiTheme.Space1 + rowH * 2;
            st.Mute.SetBounds(UiTheme.Space2, tgY, UiTheme.ButtonWidth, rowH);
            st.Solo.SetBounds(UiTheme.Space2 + UiTheme.ButtonWidth + UiTheme.Space2, tgY, UiTheme.ButtonWidth * 3 / 4, rowH);

            st.Meter = new LevelMeter();
            st.Meter.SetBounds(UiTheme.Space2, tgY + rowH + UiTheme.Space1, width - 2 * UiTheme.Space2, UiTheme.MeterHeight);

            st.Controls.AddRange(new Control[] { st.Title, st.Volume, st.VolumeLabel, st.Mute, st.Solo, st.Meter });

            string id = t.Id;
            st.Volume.ValueChanged += (s, e) => { if (!_assigning) SendTrack(id, new JProperty("volume", Math.Round(st.Volume.Value) / 100.0)); };
            st.Mute.CheckedChanged += (s, e) => { if (!_assigning) SendTrack(id, new JProperty("muted", st.Mute.Checked)); };
            st.Solo.CheckedChanged += (s, e) => { if (!_assigning) SendTrack(id, new JProperty("solo", st.Solo.Checked)); };
            return st;
        }

        /// <summary>Tek eylem = tek setTrack komutu (form iş mantığı içermez).</summary>
        private void SendTrack(string id, JProperty change)
        {
            var args = new JObject { ["id"] = id };
            args[change.Name] = change.Value;
            CommandResult r = _session.Execute("setTrack", args);
            if (!r.Ok && _status != null) _status(r.Errors.Count > 0 ? EngineText.Message(r.Errors[0]) : UiText.T("mixer.changeFailed"), true);
        }

        /// <summary>Çarpan → dB metni: 20·log10(v); 0 = "−∞". Kulak ses düzeyini logaritmik duyar: yarı genlik "yarı yüksek" değil −6 dB'dir.</summary>
        public static string DbText(double v)
        {
            if (v <= 0.0) return "−∞ dB";
            double db = 20.0 * Math.Log10(v);
            string text = Math.Abs(db) < 0.05 ? "0.0" : db.ToString("0.0", CultureInfo.InvariantCulture);
            if (db > 0.05) text = "+" + text;
            return text.Replace("-", "−") + " dB";
        }

        // ---------------------------------------------------------------- Göstergeler

        private void Tick()
        {
            if (_player == null) return;
            DateTime now = DateTime.UtcNow;
            double dt = Math.Max(1, (now - _lastTick).TotalMilliseconds);
            _lastTick = now;
            float fall = (float)(dt / UiTheme.MeterDecayMs);       // tam ölçek (1,0) 300 ms'de sıfıra iner
            AudioLevels lv = _player.IsPlaying ? _player.AudioLevels : null;

            foreach (Strip st in _strips)
            {
                float peak = 0f;
                if (lv != null)
                {
                    int i = Array.IndexOf(lv.TrackIds, st.TrackId);
                    if (i >= 0) peak = lv.TrackPeaks[i];
                }
                st.Meter.Feed(peak, fall);
            }
            _masterMeter.Feed(lv == null ? 0f : lv.MasterPeak, fall);
            if (lv != null && lv.Limiting) _limitingUntil = now.AddMilliseconds(UiTheme.MeterDecayMs);
            string state = now < _limitingUntil ? UiText.T("mixer.limiting") : "";
            if (_masterState.Text != state)
            {
                _masterState.Text = state;
                LayoutMaster(Width - 2 * Side, _masterName.Width);
                _masterState.ForeColor = state.Length > 0 ? UiTheme.Warning : UiTheme.MutedText;
            }
        }

        /// <summary>Test: göstergeleri bir kez elle yenile (zamanlayıcı beklenmeden).</summary>
        public void PumpMeters() { Tick(); }

        /// <summary>
        /// Tepe göstergesi: dB ölçeğinde (−60..0) bir çubuk; yeni tepe geldiğinde anında yükselir, sonra tam ölçek 300 ms'de sıfıra söner.
        /// −1 dBFS'yi (0,891) aşan tepede Danger renginde, normalde Success renginde.
        /// </summary>
        public sealed class LevelMeter : Control, IThemeAware
        {
            private float _shown;      // gösterilen doğrusal genlik

            public LevelMeter()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                TabStop = false;
                Height = UiTheme.MeterHeight;
            }

            /// <summary>Gösterilen tepe (0..1 doğrusal). Test için.</summary>
            public float Shown { get { return _shown; } }

            public void Feed(float peak, float fall)
            {
                float next = Math.Max(peak, _shown - fall);
                if (next < 1e-4f) next = 0f;
                if (next != _shown) { _shown = next; Invalidate(); }
            }

            public void ApplyTheme() { Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Parent != null ? Parent.BackColor : UiTheme.Surface);
                RoundRect.Smooth(g);
                var r = new RectangleF(0, 0, Width - 1, Height - 1);
                RoundRect.Fill(g, r, UiTheme.RadiusSmall, UiTheme.InputBackground);
                if (_shown <= 0f) return;
                double db = 20.0 * Math.Log10(_shown);
                double frac = Math.Max(0.0, Math.Min(1.0, (db - UiTheme.MeterFloorDb) / -UiTheme.MeterFloorDb));
                float w = (float)(r.Width * frac);
                if (w < 1f) return;
                Color c = _shown > 0.891f ? UiTheme.Danger : UiTheme.Success;
                RoundRect.Fill(g, new RectangleF(r.X, r.Y, w, r.Height), UiTheme.RadiusSmall, c);
            }
        }
    }
}
