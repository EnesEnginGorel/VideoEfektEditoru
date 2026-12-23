using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine.Audio.Music;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using MyProject.Video;

namespace MyProject.UI.Editor.Music
{
    /// <summary>"Müzik üret…" penceresinin seçimi (addMusic argümanları + drop işaretleri).</summary>
    public sealed class MusicChoice
    {
        public string Style { get; set; }
        public int Bpm { get; set; }
        public int Key { get; set; }          // 0..11 (C = 0); "Otomatik" seçiliyse tohumdan
        public double Energy { get; set; }
        public long DurationMs { get; set; }
        public int Seed { get; set; }
        public bool DropMarkers { get; set; }

        /// <summary>Dinlenenle aynı parçayı üretecek ayarlar (motorun önbellek adı bunlardan çıkar).</summary>
        public Dictionary<string, double> Params
        {
            get { return new Dictionary<string, double>(StringComparer.Ordinal) { { "bpm", Bpm }, { "key", Key }, { "durationMs", DurationMs }, { "energy", Energy } }; }
        }

        /// <summary>Bestenin bölümleri (ses üretmez): şerit ve drop işaretleri aynı kaynaktan.</summary>
        public MusicScore Compose() { return MusicScore.Compose(Style, Params, Seed); }
    }

    /// <summary>Son ayarlar program açık kaldığı sürece hatırlanır.</summary>
    internal static class MusicMemory
    {
        public static string Style;
        public static int Bpm;                 // 0 = tarzın varsayılanı
        public static int? Key;                // null = otomatik
        public static double Energy = MusicCatalog.DefaultEnergy;
        public static bool DropMarkers;

        public static void Clear() { Style = null; Bpm = 0; Key = null; Energy = MusicCatalog.DefaultEnergy; DropMarkers = false; }
    }

    internal static class MusicText
    {
        public static string Part(string kind)
        {
            switch (kind)
            {
                case "intro": return UiText.T("music.part.intro");
                case "build": return UiText.T("music.part.build");
                case "drop": return UiText.T("music.part.drop");
                case "break": return UiText.T("music.part.break");
                case "outro": return UiText.T("music.part.outro");
                default: return kind;
            }
        }

        /// <summary>"1:05" biçimi.</summary>
        public static string Clock(long ms)
        {
            long s = ms / 1000;
            return (s / 60).ToString(CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Bölüm şeridi: parçanın bölümleri süreleriyle orantılı genişlikte; drop'lar vurgu renginde. Her bölümde adı ve başladığı an.</summary>
    internal sealed class SectionStrip : Control, IThemeAware
    {
        private readonly List<Tuple<string, long, long>> _parts = new List<Tuple<string, long, long>>();   // tür, başlangıç, bitiş (ms)

        public SectionStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Name = "musicSections";
        }

        /// <summary>Test/tanı: "Giriş 0:00" gibi, sırayla.</summary>
        public IList<string> Labels { get { return _parts.Select(p => MusicText.Part(p.Item1) + " " + MusicText.Clock(p.Item2)).ToList(); } }

        public void Show(MusicScore score)
        {
            _parts.Clear();
            for (int i = 0; i < score.Parts.Count; i++)
            {
                MusicPart p = score.Parts[i];
                long end = i == score.Parts.Count - 1 ? score.DurationMs : score.MsAt(p.EndBar * 4);
                _parts.Add(Tuple.Create(p.Kind, score.MsAt(p.StartBar * 4), end));
            }
            AccessibleName = UiText.T("music.sections") + ": " + string.Join(", ", Labels);
            Invalidate();
        }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            if (_parts.Count == 0) return;
            RoundRect.Smooth(g);
            long total = _parts[_parts.Count - 1].Item3;
            const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            foreach (var p in _parts)
            {
                float x = (float)(p.Item2 * (double)Width / total), right = (float)(p.Item3 * (double)Width / total);
                var r = new RectangleF(x, 0, Math.Max(1f, right - x - 2), Height);
                bool drop = p.Item1 == "drop";
                RoundRect.Fill(g, r, UiTheme.Radius, drop ? UiTheme.Accent : UiTheme.SurfaceRaised);
                if (!drop) RoundRect.Stroke(g, RoundRect.Inset(r, 0.5f), UiTheme.Radius, UiTheme.Border, 1f);
                Color text = drop ? UiTheme.AccentText : UiTheme.Text;
                var box = Rectangle.Round(r);
                TextRenderer.DrawText(g, MusicText.Part(p.Item1), UiTheme.BoldFont, new Rectangle(box.X, box.Y + UiTheme.Space1, box.Width, box.Height / 2), text, flags);
                TextRenderer.DrawText(g, MusicText.Clock(p.Item2), UiTheme.BodyFont, new Rectangle(box.X, box.Y + box.Height / 2, box.Width, box.Height / 2 - UiTheme.Space1), text, flags);
            }
        }
    }

    /// <summary>
    /// T5-2 "Müzik üret…" penceresi: tarz, tempo, ton, enerji, süre; bölüm şeridi; dinle/durdur ve "başka bir tane" (yeni tohum).
    /// İş mantığı yok: seçimi toplar (addMusic'i çağıran gönderir). Ses arka planda üretilir; pencere kapanınca susar.
    /// </summary>
    public sealed class MusicDialog : Form
    {
        private const string PlayGlyph = "▶ ", StopGlyph = "■ ";
        private static int ContentWidth { get { return UiTheme.SidePanelWidth * 2 + UiTheme.Space4; } }

        private readonly MusicAuditioner _audio;
        private readonly Action _beforePlay;
        private readonly Random _seeds = new Random();   // yalnız "hangi parça" seçimi; tohum belgeye yazılır, ses ondan üretilir
        private readonly SegmentedTabs _style = new SegmentedTabs { Name = "musicStyle" };
        private readonly RoundButton _keyButton = new RoundButton { Kind = ButtonKind.Secondary, Name = "musicKey" };
        private readonly ContextMenuStrip _keyMenu = new ContextMenuStrip();
        private readonly ScrubSlider _bpm = new ScrubSlider { Name = "musicBpm", IsInteger = true, Step = 1 };
        private readonly ScrubSlider _energy = new ScrubSlider { Name = "musicEnergy", Minimum = 0, Maximum = 1, Step = 0.05, Decimals = 2 };
        private readonly ScrubSlider _duration = new ScrubSlider { Name = "musicDuration", Step = 1, Decimals = 1 };
        private readonly SectionStrip _strip = new SectionStrip();
        private readonly RoundButton _play = new RoundButton { Kind = ButtonKind.Secondary, Name = "musicPlay" };
        private readonly RoundButton _dice = new RoundButton { Kind = ButtonKind.Secondary, Name = "musicDice" };
        private readonly Label _status = new Label { Name = "musicStatus", TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        private readonly ToggleSwitch _markers = new ToggleSwitch { Name = "musicMarkers" };
        private readonly RoundButton _add = new RoundButton { Kind = ButtonKind.Primary, Name = "musicAdd" };
        private readonly RoundButton _cancel = new RoundButton { Kind = ButtonKind.Secondary, Name = "musicCancel" };
        private readonly Label _intro = new Label();

        private int _seed;
        private int? _key;                 // null = otomatik
        private long _durationMs;
        private bool _playing, _adding, _assigning;
        private int _version;              // eski işin geç gelen haberi yenisini bozmasın

        /// <param name="durationMs">Başlangıç süresi (videonun sonu); sınırlara sıkıştırılır.</param>
        /// <param name="beforePlay">Dinlemeden önce (önizlemeyi duraklatmak için).</param>
        public MusicDialog(long durationMs, int seed, Func<IAudioOutput> audioOutput, Action beforePlay)
        {
            _seed = seed;
            _durationMs = durationMs;
            _audio = new MusicAuditioner(audioOutput);
            _beforePlay = beforePlay;
            _key = MusicMemory.Key;
            Text = UiText.T("music.title");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;

            int pad = UiTheme.Space4, width = ContentWidth, col = UiTheme.SidePanelWidth, y = pad;
            _intro.Text = UiText.T("music.intro");
            _intro.SetBounds(pad, y, width, UiTheme.ControlHeight);
            _intro.TextAlign = ContentAlignment.MiddleLeft;
            y = _intro.Bottom + UiTheme.Space2;

            foreach (MusicStyle s in MusicCatalog.Styles) _style.Items.Add(s.Name);
            _style.AccessibleName = UiText.T("music.style");
            _style.SetBounds(pad, y, col, UiTheme.ControlHeight);
            _keyButton.SetBounds(pad + col + UiTheme.Space4, y, col, UiTheme.ControlHeight);
            _keyButton.Click += (s, e) => _keyMenu.Show(_keyButton, new Point(0, _keyButton.Height));
            BuildKeyMenu();
            y += UiTheme.ControlHeight + UiTheme.Space2;

            _bpm.Label = UiText.T("music.bpm");
            _energy.Label = UiText.T("music.energy");
            _energy.DefaultValue = MusicCatalog.DefaultEnergy;
            _energy.Value = MusicMemory.Energy;
            _bpm.SetBounds(pad, y, col, UiTheme.ScrubHeight);
            _energy.SetBounds(pad + col + UiTheme.Space4, y, col, UiTheme.ScrubHeight);
            y += UiTheme.ScrubHeight + UiTheme.Space2;

            _duration.Label = UiText.T("music.duration");
            _duration.Unit = UiText.T("sfx.seconds");
            _duration.SetBounds(pad, y, width, UiTheme.ScrubHeight);
            y += UiTheme.ScrubHeight + UiTheme.Space3;

            _strip.SetBounds(pad, y, width, UiTheme.ControlHeight + UiTheme.Space5);
            y = _strip.Bottom + UiTheme.Space3;

            _play.SetBounds(pad, y, UiTheme.ButtonWidth, UiTheme.ControlHeight);
            _dice.Text = "🎲 " + UiText.T("music.another");
            _dice.SetBounds(_play.Right + UiTheme.Space2, y, UiTheme.ButtonWidth * 3 / 2, UiTheme.ControlHeight);
            _status.SetBounds(_dice.Right + UiTheme.Space3, y, pad + width - _dice.Right - UiTheme.Space3, UiTheme.ControlHeight);
            y += UiTheme.ControlHeight + UiTheme.Space2;

            _markers.Text = UiText.T("music.dropMarkers");
            _markers.Checked = MusicMemory.DropMarkers;
            _markers.SetBounds(pad, y, width, UiTheme.ControlHeight);
            y += UiTheme.ControlHeight + pad;

            _add.Text = UiText.T("music.addToTimeline");
            _cancel.Text = UiText.T("common.cancel");
            _add.SetBounds(pad + width - UiTheme.ButtonWidth * 2, y, UiTheme.ButtonWidth * 2, UiTheme.ControlHeight);
            _cancel.SetBounds(_add.Left - UiTheme.Space2 - UiTheme.ButtonWidth, y, UiTheme.ButtonWidth, UiTheme.ControlHeight);
            ClientSize = new Size(width + 2 * pad, y + UiTheme.ControlHeight + pad);
            Controls.AddRange(new Control[] { _intro, _style, _keyButton, _bpm, _energy, _duration, _strip, _play, _dice, _status, _markers, _cancel, _add });
            AcceptButton = _add;
            CancelButton = _cancel;

            int index = MusicCatalog.Styles.ToList().FindIndex(s => s.Code == MusicMemory.Style);
            _style.SelectedIndex = index < 0 ? 0 : index;
            ApplyStyle(MusicMemory.Bpm);

            _style.SelectedIndexChanged += (s, e) => { if (!_assigning) { ApplyStyle(0); Changed(); } };
            _bpm.ValueChanged += (s, e) => { if (!_assigning) { ApplyDurationRange(); Changed(); } };
            _energy.ValueChanged += (s, e) => { if (!_assigning) Changed(); };
            _duration.ValueChanged += (s, e) => { if (!_assigning) { _durationMs = (long)Math.Round(_duration.Value * 1000.0); Changed(); } };
            _play.Click += (s, e) => TogglePlay();
            _dice.Click += (s, e) => Another();
            _add.Click += (s, e) => BeginAdd();
            _cancel.Click += (s, e) => DialogResult = DialogResult.Cancel;

            UiTheme.Apply(this);
            _intro.ForeColor = UiTheme.MutedText;
            ShowPlaying();
            Changed();
        }

        public MusicChoice Choice
        {
            get
            {
                return new MusicChoice
                {
                    Style = StyleCode, Bpm = (int)Math.Round(_bpm.Value), Key = _key ?? MusicCatalog.KeyForSeed(_seed),
                    Energy = Math.Round(_energy.Value, 2), DurationMs = _durationMs, Seed = _seed, DropMarkers = _markers.Checked
                };
            }
        }

        public string StyleCode { get { return MusicCatalog.Styles[Math.Max(0, _style.SelectedIndex)].Code; } }
        public bool Playing { get { return _playing; } }
        public IList<string> SectionLabels { get { return _strip.Labels; } }
        public string KeyText { get { return _keyButton.Text; } }
        public ContextMenuStrip KeyMenu { get { return _keyMenu; } }
        internal MusicAuditioner Audio { get { return _audio; } }

        private void BuildKeyMenu()
        {
            ThemeToolStripRenderer.Style(_keyMenu);
            for (int k = -1; k < 12; k++)
            {
                int key = k;
                var item = new ToolStripMenuItem(k < 0 ? UiText.T("music.keyAuto") : MusicCatalog.KeyName(k)) { Name = "musicKey_" + k };
                item.Click += (s, e) => SetKey(key < 0 ? (int?)null : key);
                _keyMenu.Items.Add(item);
            }
        }

        public void SetKey(int? key)
        {
            _key = key;
            Changed();
        }

        /// <summary>Tarzın tempo aralığı ve varsayılanı.</summary>
        private void ApplyStyle(int bpm)
        {
            MusicStyle s = MusicCatalog.Find(StyleCode);
            _assigning = true;
            _bpm.Minimum = 0;                 // önce aralığı aç: yeni alt sınır eski üst sınırın üstünde kalmasın
            _bpm.Maximum = s.MaxBpm;
            _bpm.Minimum = s.MinBpm;
            _bpm.DefaultValue = s.DefaultBpm;
            _bpm.Value = bpm >= s.MinBpm && bpm <= s.MaxBpm ? bpm : s.DefaultBpm;
            _assigning = false;
            ApplyDurationRange();
        }

        /// <summary>En kısa süre tempoya bağlıdır (8 ölçü).</summary>
        private void ApplyDurationRange()
        {
            long min = MusicCatalog.MinDurationFor((int)Math.Round(_bpm.Value));
            _durationMs = Math.Min(MusicCatalog.MaxDurationMs, Math.Max(min, _durationMs));
            _assigning = true;
            _duration.Minimum = 0;
            _duration.Maximum = MusicCatalog.MaxDurationMs / 1000.0;
            _duration.Minimum = min / 1000.0;
            _duration.Value = _durationMs / 1000.0;
            _assigning = false;
        }

        /// <summary>Ayar değişti: çalan ses eskidir, durdurulur; bölüm şeridi yeniden çizilir.</summary>
        private void Changed()
        {
            if (_playing) StopPlayback();
            _status.Text = "";
            _keyButton.Text = (_key == null
                ? UiText.F("music.keyAutoNow", MusicCatalog.KeyName(MusicCatalog.KeyForSeed(_seed)))
                : UiText.F("music.keyChosen", MusicCatalog.KeyName(_key.Value))) + " ▾";
            _strip.Show(Choice.Compose());
        }

        /// <summary>"Başka bir tane": yeni tohum = aynı ayarlarla başka bir parça. Çalıyorsa yenisi çalmaya devam eder.</summary>
        public void Another()
        {
            bool was = _playing;
            int next;
            do next = _seeds.Next(1, 1000000); while (next == _seed);
            _seed = next;
            Changed();
            if (was) TogglePlay();
        }

        public void TogglePlay()
        {
            if (_adding) return;
            if (_playing) { StopPlayback(); _status.Text = ""; return; }
            if (_beforePlay != null) _beforePlay();
            MusicChoice c = Choice;
            _playing = true;
            ShowPlaying();
            Say(UiText.T("music.preparing"), false);
            int version = ++_version;
            _audio.Start(c.Style, c.Params, c.Seed, true,
                () => Post(version, () => Say(UiText.T("music.playing"), false)),
                error => Post(version, () =>
                {
                    _playing = false;
                    ShowPlaying();
                    if (error == null) _status.Text = "";
                    else Say(UiText.F("sfx.playFailed", error), true);
                }));
        }

        /// <summary>Parça arka planda hazır edilir, sonra pencere "eklensin" diye kapanır (addMusic önbellekten hızlı döner).</summary>
        private void BeginAdd()
        {
            if (_adding) return;
            _adding = true;
            StopPlayback();
            MusicChoice c = Choice;
            foreach (Control x in new Control[] { _style, _keyButton, _bpm, _energy, _duration, _play, _dice, _markers, _add }) x.Enabled = false;
            Say(UiText.T("music.preparing"), false);
            int version = ++_version;
            _audio.Start(c.Style, c.Params, c.Seed, false, null, error => Post(version, () =>
            {
                if (error == null) { DialogResult = DialogResult.OK; return; }
                _adding = false;
                foreach (Control x in new Control[] { _style, _keyButton, _bpm, _energy, _duration, _play, _dice, _markers, _add }) x.Enabled = true;
                Say(error, true);
            }));
        }

        private void Post(int version, Action act)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke((Action)(() => { if (!IsDisposed && version == _version) act(); })); }
            catch (InvalidOperationException) { }   // pencere tam bu sırada kapandı
        }

        private void Say(string text, bool error)
        {
            _status.ForeColor = error ? UiTheme.Danger : UiTheme.MutedText;
            _status.Text = text;
        }

        private void StopPlayback()
        {
            _version++;
            _playing = false;
            _audio.Stop();
            ShowPlaying();
        }

        private void ShowPlaying()
        {
            _play.Text = _playing ? StopGlyph + UiText.T("music.stop") : PlayGlyph + UiText.T("music.listen");
            _play.Invalidate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            MusicMemory.Style = StyleCode;
            MusicMemory.Bpm = (int)Math.Round(_bpm.Value);
            MusicMemory.Key = _key;
            MusicMemory.Energy = Math.Round(_energy.Value, 2);
            MusicMemory.DropMarkers = _markers.Checked;
            StopPlayback();
            _audio.Dispose();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _audio.Dispose(); _keyMenu.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
