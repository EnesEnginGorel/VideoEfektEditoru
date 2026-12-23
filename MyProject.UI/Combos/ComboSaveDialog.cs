using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Combos
{
    /// <summary>Kombonun canlı önizlemesi: kareleri çizici verir, kontrol 15 kare/sn döndürür. Çizim ve Skia bilmez.</summary>
    public sealed class ComboPreviewBox : Control, IThemeAware
    {
        private readonly Timer _timer = new Timer();
        private readonly List<Bitmap> _frames = new List<Bitmap>();
        private bool _partial;
        private int _index;
        private string _message;

        public ComboPreviewBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            _timer.Tick += (s, e) =>
            {
                if (_frames.Count == 0 || _partial && _index == _frames.Count - 1) return;   // döngünün gerisi çiziliyor: son karede bekle
                _index = (_index + 1) % _frames.Count;
                Invalidate();
            };
        }

        public int FrameCount { get { return _frames.Count; } }
        public int ShownFrameIndex { get { return _index; } }
        public bool IsPlaying { get { return _timer.Enabled && _frames.Count > 1; } }

        /// <summary>Görüntü yokken ortada yazan metin.</summary>
        public string Message { get { return _message; } set { _message = value; Invalidate(); } }

        public void ApplyTheme() { Invalidate(); }

        public void SetFrames(ThumbnailResult r)
        {
            bool goesOn = _partial && r.Loop && r.Frames.Count >= _frames.Count;   // ilk parça zaten oynuyor: kalanı ekle
            if (!goesOn) { Clear(); _index = 0; }
            for (int i = _frames.Count; i < r.Frames.Count; i++) _frames.Add(ThumbBitmap.FromBgra(r.Frames[i], r.Width, r.Height));
            _partial = r.Partial;
            _timer.Interval = Math.Max(15, r.FrameIntervalMs);
            _timer.Enabled = _frames.Count > 1;
            Invalidate();
        }

        private void Clear()
        {
            foreach (Bitmap b in _frames) b.Dispose();
            _frames.Clear();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(e.Graphics);
            if (_frames.Count > 0) { ThumbBitmap.DrawRounded(e.Graphics, _frames[Math.Min(_index, _frames.Count - 1)], ClientRectangle, UiTheme.Radius); return; }
            RoundRect.Fill(e.Graphics, ClientRectangle, UiTheme.Radius, UiTheme.InputBackground);
            TextRenderer.DrawText(e.Graphics, _message ?? "", UiTheme.BodyFont, Rectangle.Inflate(ClientRectangle, -UiTheme.Space4, -UiTheme.Space4), UiTheme.MutedText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _timer.Dispose(); Clear(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>İçindekiler: çipler, sığmayınca alt satıra geçer.</summary>
    public sealed class ComboChipFlow : Control, IThemeAware
    {
        private readonly IList<ComboChip> _chips;

        public ComboChipFlow(IList<ComboChip> chips, int width)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            _chips = chips;
            TabStop = false;
            AccessibleName = ComboChips.Line(chips);
            Size = new Size(width, chips.Count == 0 ? 0 : Place(width, null) + ComboChips.ChipHeight);
        }

        public void ApplyTheme() { Invalidate(); }

        /// <summary>Çipleri dizer; draw null ise yalnız ölçer. Dönen: son satırın üst kenarı.</summary>
        private int Place(int width, Action<Rectangle, ComboChip> draw)
        {
            int x = 0, y = 0;
            foreach (ComboChip c in _chips)
            {
                int w = Math.Min(width, ComboChips.WidthOf(c.Text));
                if (x > 0 && x + w > width) { x = 0; y += ComboChips.ChipHeight + UiTheme.Space1; }
                if (draw != null) draw(new Rectangle(x, y, w, ComboChips.ChipHeight), c);
                x += w + UiTheme.Space1;
            }
            return y;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color back = RoundRect.ParentBack(this);
            e.Graphics.Clear(back);
            RoundRect.Smooth(e.Graphics);
            Place(Width, (r, c) => ComboChips.Draw(e.Graphics, r, c, back));
        }
    }

    /// <summary>Kaydetme isteğinin sonucu: kaydedildiyse kimlik, değilse kullanıcıya gösterilecek neden.</summary>
    public sealed class ComboSaveOutcome
    {
        public int PackId;
        public string Error;
    }

    /// <summary>
    /// G89 "Kombo olarak kaydet" penceresi: üstte kombonun canlı önizlemesi, altında ad (odakta, öneri dolu), içindekiler çipleri ve "Kaydet".
    /// Zaman, tohum, tablo yok. Dolu adda ilk "Kaydet" sorar ("Üzerine yaz"), ikincisi yazar. İş mantığı yok: içeriği motor çıkarır, kaydı köprü yapar.
    /// </summary>
    public sealed class ComboSaveDialog : Form
    {
        private const string PreviewKey = "combo-save";

        private readonly ComboExtract _extract;
        private readonly ThumbnailRenderer _thumbs;
        private readonly ThumbnailSource _source;
        private readonly Func<string, bool> _exists;
        private readonly Func<string, bool, ComboSaveOutcome> _save;
        private readonly ComboPreviewBox _preview = new ComboPreviewBox { Name = "comboPreview" };
        private readonly RoundInputBox _name = new RoundInputBox { Name = "comboName", MaxLength = 100 };
        private readonly Label _message = new Label { Name = "comboMessage" };
        private readonly RoundButton _ok = new RoundButton { Kind = ButtonKind.Primary, Name = "comboSave" };
        private readonly RoundButton _cancel = new RoundButton { Kind = ButtonKind.Secondary, Name = "comboCancel" };
        private readonly string _note;   // dışarıda kalanlar ("Komboya alınmayacak: 2 klip."); yoksa boş
        private bool _askedOverwrite;
        private bool _sourceBroken;

        /// <param name="blocked">Doluysa kaydetme kapalıdır ve bu neden yazar (ör. veritabanı güncellenmeli).</param>
        public ComboSaveDialog(ComboExtract extract, IEffectSource effects, ThumbnailRenderer thumbs, ThumbnailSource source,
                               Func<string, bool> exists, Func<string, bool, ComboSaveOutcome> save, string blocked = null)
        {
            _extract = extract;
            _thumbs = thumbs;
            _source = source;
            _exists = exists;
            _save = save;
            bool empty = extract.Content == null;
            IList<ComboChip> chips = ComboChips.Of(extract.Content, effects);

            Text = UiText.T("combo.saveTitle");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;

            int pad = UiTheme.Space5, inner = UiTheme.ComboPreviewWidth, y = pad;
            _preview.SetBounds(pad, y, inner, UiTheme.ComboPreviewHeight);
            _preview.Message = empty ? UiText.T("combo.previewEmpty") : UiText.T("combo.previewLoading");
            _preview.AccessibleName = UiText.T("combo.previewName");
            y = _preview.Bottom + UiTheme.Space4;

            Label nameLabel = Caption(UiText.T("combo.name"), pad, y, inner);
            _name.SetBounds(pad, nameLabel.Bottom, inner, UiTheme.ControlHeight);
            _name.AccessibleName = UiText.T("combo.name");
            y = _name.Bottom + UiTheme.Space4;

            if (chips.Count > 0)
            {
                Label inside = Caption(UiText.T("combo.contents"), pad, y, inner);
                var flow = new ComboChipFlow(chips, inner) { Name = "comboChips", Location = new Point(pad, inside.Bottom + UiTheme.Space1) };
                Controls.Add(inside);
                Controls.Add(flow);
                y = flow.Bottom + UiTheme.Space3;
            }

            _note = empty ? "" : SkippedText(extract);

            // Tek ileti alanı: boştayken "2 klip alınmayacak" notu, gerekince uyarı. Hep yer tutar: soru çıkınca düğmeler fare altından kaymasın.
            _message.SetBounds(pad, y, inner, UiTheme.RowHeight + UiTheme.Space3);
            _message.TextAlign = ContentAlignment.TopLeft;
            _message.UseMnemonic = false;
            y = _message.Bottom + UiTheme.Space2;

            _ok.Text = UiText.T("common.save");
            _cancel.Text = UiText.T("common.cancel");
            int okWidth = Math.Max(UiTheme.ButtonWidth, TextRenderer.MeasureText(UiText.T("combo.overwrite"), UiTheme.BoldFont).Width + UiTheme.Space5);
            _ok.SetBounds(pad + inner - okWidth, y, okWidth, UiTheme.ControlHeight);
            _cancel.SetBounds(_ok.Left - UiTheme.Space2 - UiTheme.ButtonWidth, y, UiTheme.ButtonWidth, UiTheme.ControlHeight);
            ClientSize = new Size(inner + 2 * pad, _ok.Bottom + pad);

            // Sekme sırası: ad → Kaydet → Vazgeç
            _name.TabIndex = 0; _ok.TabIndex = 1; _cancel.TabIndex = 2;
            Controls.AddRange(new Control[] { _preview, nameLabel, _name, _message, _ok, _cancel });
            AcceptButton = _ok;
            CancelButton = _cancel;
            _ok.Click += (s, e) => TrySave();
            _cancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
            _name.Text = empty ? "" : ComboChips.SuggestName(extract.Content, effects, exists);
            _name.TextChanged += (s, e) => { ResetQuestion(); };

            UiTheme.Apply(this);
            Say(_note, false);
            if (empty || blocked != null)
            {
                _ok.Enabled = false;
                _name.Enabled = !empty;
                Say(blocked ?? NothingText(extract), true);
            }
            if (_thumbs != null) _thumbs.Ready += OnThumbReady;
            Shown += (s, e) => { _name.Focus(); _name.SelectAll(); RequestLoop(); };
        }

        /// <summary>Kaydedilen kombonun kimliği (0 = kaydedilmedi).</summary>
        public int SavedPackId { get; private set; }
        public string ComboName { get { return (_name.Text ?? "").Trim(); } }
        public RoundInputBox NameBox { get { return _name; } }
        public RoundButton SaveButton { get { return _ok; } }
        public ComboPreviewBox Preview { get { return _preview; } }
        public string MessageText { get { return _message.Text; } }

        private static Label Caption(string text, int x, int y, int width)
        {
            return new Label { Text = text, Font = UiTheme.BoldFont, TextAlign = ContentAlignment.MiddleLeft, Bounds = new Rectangle(x, y, width, UiTheme.RowHeight - UiTheme.Space1), UseMnemonic = false };
        }

        /// <summary>"2 klip ve 1 müzik komboya alınmayacak." Dışarıda kalan yoksa boş.</summary>
        public static string SkippedText(ComboExtract x)
        {
            var parts = new List<string>();
            if (x.SkippedClips > 0) parts.Add(UiText.F("combo.skipClips", x.SkippedClips));
            if (x.SkippedAudio > 0) parts.Add(UiText.F("combo.skipAudio", x.SkippedAudio));
            if (x.SkippedTransitions > 0) parts.Add(UiText.F("combo.skipTransitions", x.SkippedTransitions));
            return parts.Count == 0 ? "" : UiText.F("combo.skipped", string.Join(", ", parts));
        }

        /// <summary>Komboya alınacak hiçbir şey yoksa nedeni.</summary>
        public static string NothingText(ComboExtract x)
        {
            return x.SkippedCount == 0 ? UiText.T("combo.selectFirst") : UiText.T("combo.onlySkipped");
        }

        private void Say(string text, bool warning)
        {
            _message.Text = text;
            _message.ForeColor = warning ? UiTheme.Warning : UiTheme.MutedText;
        }

        private void ResetQuestion()
        {
            if (!_ok.Enabled && _extract.Content == null) return;
            _askedOverwrite = false;
            _ok.Text = UiText.T("common.save");
            Say(_note, false);
        }

        private void TrySave()
        {
            if (!_ok.Enabled) return;
            if (ComboName.Length == 0) { Say(UiText.T("combo.nameNeeded"), true); _name.Focus(); return; }
            try
            {
                if (!_askedOverwrite && _exists(ComboName))
                {
                    _askedOverwrite = true;
                    _ok.Text = UiText.T("combo.overwrite");
                    Say(UiText.F("combo.nameTaken", ComboName), true);
                    return;
                }
                ComboSaveOutcome r = _save(ComboName, _askedOverwrite);
                if (r.Error != null) { Say(r.Error, true); return; }
                SavedPackId = r.PackId;
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Say(UiText.F("combo.saveFailed", ex.Message), true); }   // veritabanı kapalı vb.: pencere ve ad durur, yeniden denenebilir
        }

        private void RequestLoop()
        {
            if (_thumbs == null || _extract.Content == null) return;
            _thumbs.Request(new ThumbnailRequest
            {
                Key = PreviewKey, Combo = _extract.Content, Loop = true, Width = _preview.Width, Height = _preview.Height, Source = _sourceBroken ? null : _source
            });
        }

        // Çizim iş parçacığından gelir
        private void OnThumbReady(object sender, ThumbnailResult r)
        {
            if (r.Key != PreviewKey) return;
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => ShowFrames(r))); }
            catch (InvalidOperationException) { }   // pencere kapanıyor
        }

        private void ShowFrames(ThumbnailResult r)
        {
            if (IsDisposed) return;
            if (r.Error == null) { _preview.SetFrames(r); return; }
            if (r.SourceFailed && !_sourceBroken) { _sourceBroken = true; RequestLoop(); return; }   // video karesi okunamadı: örnek kare
            _preview.Message = UiText.T("combo.previewFailed");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _thumbs != null)
            {
                _thumbs.Ready -= OnThumbReady;
                _thumbs.CancelLoop(PreviewKey);
            }
            base.Dispose(disposing);
        }
    }
}
