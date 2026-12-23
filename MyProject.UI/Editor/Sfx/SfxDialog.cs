using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine.Audio.Sfx;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using MyProject.Video;

namespace MyProject.UI.Editor.Sfx
{
    /// <summary>"Ses efekti ekle…" penceresinin seçimi (addSfx argümanları).</summary>
    public sealed class SfxChoice
    {
        public string Kind { get; set; }
        public Dictionary<string, double> Params { get; set; }
        public int Seed { get; set; }
    }

    /// <summary>Son seçilen tür ve her türün ayarları: program açık kaldığı sürece hatırlanır.</summary>
    internal static class SfxMemory
    {
        public static string LastKind;
        public static readonly Dictionary<string, Dictionary<string, double>> Params = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);

        public static void Clear() { LastKind = null; Params.Clear(); }
    }

    /// <summary>Ses efekti türlerinin arayüz adları. Anahtarlar düz yazılır (dil testi kaynaktan tarar).</summary>
    internal static class SfxText
    {
        public static string Name(string code)
        {
            switch (code)
            {
                case "whoosh": return UiText.T("sfx.kind.whoosh");
                case "impact": return UiText.T("sfx.kind.impact");
                case "riser": return UiText.T("sfx.kind.riser");
                case "downlifter": return UiText.T("sfx.kind.downlifter");
                case "bassdrop": return UiText.T("sfx.kind.bassdrop");
                case "glitch": return UiText.T("sfx.kind.glitch");
                case "shutter": return UiText.T("sfx.kind.shutter");
                case "swoosh_rev": return UiText.T("sfx.kind.swooshRev");
                default: return SfxLibrary.Find(code).Name;   // motora yeni tür eklenirse kendi adıyla görünür
            }
        }

        public static string Use(string code)
        {
            switch (code)
            {
                case "whoosh": return UiText.T("sfx.use.whoosh");
                case "impact": return UiText.T("sfx.use.impact");
                case "riser": return UiText.T("sfx.use.riser");
                case "downlifter": return UiText.T("sfx.use.downlifter");
                case "bassdrop": return UiText.T("sfx.use.bassdrop");
                case "glitch": return UiText.T("sfx.use.glitch");
                case "shutter": return UiText.T("sfx.use.shutter");
                case "swoosh_rev": return UiText.T("sfx.use.swooshRev");
                default: return "";
            }
        }

        public static string Param(string name)
        {
            switch (name)
            {
                case "durationMs": return UiText.T("sfx.param.duration");
                case "pitch": return UiText.T("sfx.param.pitch");
                case "tone": return UiText.T("sfx.param.tone");
                case "intensity": return UiText.T("sfx.param.intensity");
                case "pan": return UiText.T("sfx.param.pan");
                default: return name;
            }
        }

        public static string ParamHelp(string name)
        {
            switch (name)
            {
                case "durationMs": return UiText.T("sfx.help.duration");
                case "pitch": return UiText.T("sfx.help.pitch");
                case "tone": return UiText.T("sfx.help.tone");
                case "intensity": return UiText.T("sfx.help.intensity");
                case "pan": return UiText.T("sfx.help.pan");
                default: return "";
            }
        }
    }

    /// <summary>Seçilebilir ses kartı: seçili olanın çevresine vurgu renginde çerçeve çizilir. Boşluk/Enter ile de seçilir.</summary>
    internal sealed class SfxCard : CardPanel
    {
        private bool _selected;

        public string Code { get; set; }
        public RoundButton PlayButton { get; set; }
        public event EventHandler Chosen;

        public SfxCard()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        public bool Selected
        {
            get { return _selected; }
            set { _selected = value; Invalidate(); }
        }

        /// <summary>Karttaki yazılara tıklamak da kartı seçer.</summary>
        public void AddText(Label label)
        {
            label.Cursor = Cursors.Hand;
            label.Click += (s, e) => Choose();
            Controls.Add(label);
        }

        private void Choose()
        {
            Focus();
            var h = Chosen;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Choose(); }

        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Space || base.IsInputKey(keyData); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) { Choose(); e.Handled = true; }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!_selected && !(Focused && ShowFocusCues)) return;
            RoundRect.Smooth(e.Graphics);
            int w = UiTheme.FocusRingWidth;
            RoundRect.Stroke(e.Graphics, new RectangleF(w / 2f, w / 2f, Width - w, Height - w), UiTheme.Radius, _selected ? UiTheme.Accent : UiTheme.Border, w);
        }
    }

    /// <summary>
    /// T2b "Ses efekti ekle…" penceresi: solda 8 tür kartı (ad, ne zaman kullanılır, ▶ dinle), sağda seçili türün ayarları (sınırlar motorun
    /// kataloğundan) ve "Oynatma kafasına ekle". İş mantığı yok: seçimi toplar; komutu çağıran gönderir.
    /// </summary>
    public sealed class SfxDialog : Form
    {
        private const string PlayGlyph = "▶", StopGlyph = "■";
        private static int CardWidth { get { return UiTheme.SidePanelWidth - UiTheme.Space5; } }
        private static int CardHeight { get { return UiTheme.ControlHeight * 2 + UiTheme.Space5; } }

        private readonly SfxAuditioner _audio;
        private readonly Action _beforePlay;
        private readonly int _seed;
        private readonly List<SfxCard> _cards = new List<SfxCard>();
        private readonly Panel _sliders = new Panel();
        private readonly Label _kindTitle = new Label();
        private readonly Label _status = new Label();
        private readonly Label _intro = new Label();
        private readonly RoundButton _add = new RoundButton { Kind = ButtonKind.Primary, Name = "sfxAdd" };
        private readonly RoundButton _cancel = new RoundButton { Kind = ButtonKind.Secondary, Name = "sfxCancel" };
        private string _kind;
        private string _playing;     // çalan kart (null = sessiz)
        private int _playVersion;    // eski çalmanın geç gelen "bitti" haberi yenisini söndürmesin

        /// <param name="atText">Oynatma kafasının anı (düğme yazısında gösterilir).</param>
        /// <param name="beforePlay">Dinlemeden önce (önizlemeyi duraklatmak için).</param>
        public SfxDialog(string atText, int seed, Func<IAudioOutput> audioOutput, Action beforePlay)
        {
            _seed = seed;
            _audio = new SfxAuditioner(audioOutput);
            _beforePlay = beforePlay;
            Text = UiText.T("sfx.title");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;

            int pad = UiTheme.Space4;
            int cardsWidth = CardWidth * 2 + UiTheme.Space2;
            int rows = (SfxLibrary.Kinds.Count + 1) / 2;
            int cardsHeight = rows * CardHeight + (rows - 1) * UiTheme.Space2;
            int top = pad + UiTheme.ControlHeight + UiTheme.Space2;
            int width = pad + cardsWidth + pad + UiTheme.SidePanelWidth + pad;
            ClientSize = new Size(width, top + cardsHeight + pad + UiTheme.ControlHeight + pad);

            _intro.Text = UiText.T("sfx.intro");
            _intro.SetBounds(pad, pad, width - 2 * pad, UiTheme.ControlHeight);
            _intro.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(_intro);

            for (int i = 0; i < SfxLibrary.Kinds.Count; i++)
            {
                SfxCard card = BuildCard(SfxLibrary.Kinds[i].Code);
                card.Location = new Point(pad + (i % 2) * (CardWidth + UiTheme.Space2), top + (i / 2) * (CardHeight + UiTheme.Space2));
                _cards.Add(card);
                Controls.Add(card);
            }

            int right = pad + cardsWidth + pad;
            _kindTitle.SetBounds(right, top, UiTheme.SidePanelWidth, UiTheme.ControlHeight);
            _kindTitle.Font = UiTheme.BoldFont;
            _kindTitle.TextAlign = ContentAlignment.MiddleLeft;
            _sliders.SetBounds(right, top + UiTheme.ControlHeight, UiTheme.SidePanelWidth, UiTheme.ScrubHeight * 5 + UiTheme.Space1 * 5);
            _status.SetBounds(right, _sliders.Bottom + UiTheme.Space2, UiTheme.SidePanelWidth, UiTheme.ControlHeight * 3);
            _status.AccessibleName = "sfxStatus";
            Controls.Add(_kindTitle);
            Controls.Add(_sliders);
            Controls.Add(_status);

            _add.Text = UiText.F("sfx.insert", atText);
            _cancel.Text = UiText.T("common.cancel");
            int buttonY = ClientSize.Height - pad - UiTheme.ControlHeight;
            _add.SetBounds(width - pad - UiTheme.ButtonWidth * 2, buttonY, UiTheme.ButtonWidth * 2, UiTheme.ControlHeight);
            _cancel.SetBounds(_add.Left - UiTheme.Space2 - UiTheme.ButtonWidth, buttonY, UiTheme.ButtonWidth, UiTheme.ControlHeight);
            _add.Click += (s, e) => DialogResult = DialogResult.OK;
            _cancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
            Controls.Add(_cancel);
            Controls.Add(_add);
            AcceptButton = _add;
            CancelButton = _cancel;

            UiTheme.Apply(this);
            _intro.ForeColor = UiTheme.MutedText;
            Select(SfxLibrary.Find(SfxMemory.LastKind) != null ? SfxMemory.LastKind : SfxLibrary.Kinds[0].Code);
        }

        public string SelectedKind { get { return _kind; } }
        /// <summary>Şu an çalan türün kodu (yoksa null).</summary>
        public string PlayingKind { get { return _playing; } }
        internal SfxAuditioner Audio { get { return _audio; } }

        /// <summary>Seçim: tür, ayarların tamamı ve dinlenenle aynı tohum.</summary>
        public SfxChoice Choice
        {
            get { return new SfxChoice { Kind = _kind, Params = new Dictionary<string, double>(ParamsOf(_kind), StringComparer.Ordinal), Seed = _seed }; }
        }

        private static Dictionary<string, double> ParamsOf(string kind)
        {
            Dictionary<string, double> p;
            if (!SfxMemory.Params.TryGetValue(kind, out p))
                SfxMemory.Params[kind] = p = new Dictionary<string, double>(SfxLibrary.Resolve(kind, null), StringComparer.Ordinal);
            return p;
        }

        private SfxCard BuildCard(string code)
        {
            var card = new SfxCard { Code = code, Size = new Size(CardWidth, CardHeight), Name = "sfxCard_" + code, AccessibleName = SfxText.Name(code) };
            int inner = CardWidth - 2 * UiTheme.Space3;
            var name = new Label { Text = SfxText.Name(code), Font = UiTheme.BoldFont, TextAlign = ContentAlignment.MiddleLeft };
            int playWidth = UiTheme.ControlHeight + UiTheme.Space3;   // "▶" kesilip "▶…" olmasın (düğmenin iç boşluğu + odak payı)
            name.SetBounds(UiTheme.Space3, UiTheme.Space2, inner - playWidth - UiTheme.Space2, UiTheme.ControlHeight);
            var use = new Label { Text = SfxText.Use(code), TextAlign = ContentAlignment.TopLeft };
            use.SetBounds(UiTheme.Space3, name.Bottom, inner, CardHeight - name.Bottom - UiTheme.Space2);
            var play = new RoundButton { Text = PlayGlyph, Name = "sfxPlay_" + code, AccessibleName = UiText.F("sfx.playName", SfxText.Name(code)) };
            play.SetBounds(CardWidth - UiTheme.Space3 - playWidth, UiTheme.Space2, playWidth, UiTheme.ControlHeight);
            play.Click += (s, e) => TogglePlay(code);
            card.PlayButton = play;
            card.AddText(name);
            card.AddText(use);
            card.Controls.Add(play);
            card.Chosen += (s, e) => Select(code);
            return card;
        }

        /// <summary>Türü seçer ve sağdaki ayar satırlarını o türünkilerle kurar.</summary>
        public void Select(string code)
        {
            if (code == _kind) return;
            if (_playing != null && _playing != code) StopPlayback();
            _kind = code;
            SfxMemory.LastKind = code;
            foreach (SfxCard c in _cards) c.Selected = c.Code == code;
            _kindTitle.Text = SfxText.Name(code);

            foreach (Control old in _sliders.Controls.Cast<Control>().ToList()) old.Dispose();
            Dictionary<string, double> values = ParamsOf(code);
            int y = 0;
            foreach (SfxParam p in SfxLibrary.Find(code).Params)
            {
                string key = p.Name;
                bool whole = p.IsInt || key == "pitch";   // perde yarım ton basamaklarıyla seçilir
                var slider = new ScrubSlider
                {
                    Name = "sfxParam_" + key, Label = SfxText.Param(key), Description = SfxText.ParamHelp(key), IsInteger = whole,
                    Step = p.IsInt ? 10 : whole ? 1 : 0.05, Decimals = 2, Minimum = p.Min, Maximum = p.Max,
                    Value = values[key], DefaultValue = p.Default
                };
                if (p.IsInt) slider.SoftMaximum = 3000;   // sürükleme aralığı: çoğu efekt 3 sn'den kısa; yazarak 10 sn'ye çıkılır
                slider.SetBounds(0, y, UiTheme.SidePanelWidth, UiTheme.ScrubHeight);
                slider.ValueChanged += (s, e) => values[key] = whole ? Math.Round(slider.Value) : Math.Round(slider.Value, 2);
                _sliders.Controls.Add(slider);
                y += UiTheme.ScrubHeight + UiTheme.Space1;
            }
            UiTheme.Apply(_sliders);
        }

        /// <summary>Kartın ▶ düğmesi: çalıyorsa durdurur, değilse o türü (kendi ayarlarıyla) çalar.</summary>
        public void TogglePlay(string code)
        {
            if (_playing == code) { StopPlayback(); return; }
            Select(code);
            if (_beforePlay != null) _beforePlay();
            _status.Text = "";
            _playing = code;
            ShowPlaying();
            int version = ++_playVersion;
            _audio.Play(code, ParamsOf(code), _seed, error =>
            {
                if (!IsHandleCreated || IsDisposed) return;
                try { BeginInvoke((Action)(() => PlaybackEnded(version, error))); }
                catch (InvalidOperationException) { }   // pencere tam bu sırada kapandı
            });
        }

        private void PlaybackEnded(int version, string error)
        {
            if (IsDisposed || version != _playVersion) return;
            _playing = null;
            ShowPlaying();
            if (error == null) return;
            _status.ForeColor = UiTheme.Danger;
            _status.Text = UiText.F("sfx.playFailed", error);
        }

        private void StopPlayback()
        {
            _playVersion++;
            _playing = null;
            _audio.Stop();
            ShowPlaying();
        }

        private void ShowPlaying()
        {
            foreach (SfxCard c in _cards)
            {
                c.PlayButton.Text = c.Code == _playing ? StopGlyph : PlayGlyph;
                c.PlayButton.Invalidate();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            StopPlayback();
            _audio.Dispose();   // ses iş parçacığı bitmeden pencere "kapandı" sayılmaz
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _audio.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>Saniyeyi "3,2 sn" biçiminde yazar (iki dilde de aynı ondalık).</summary>
        internal static string Seconds(long ms)
        {
            return UiText.Number(ms / 1000.0, "0.00") + " " + UiText.T("sfx.seconds");
        }
    }
}
