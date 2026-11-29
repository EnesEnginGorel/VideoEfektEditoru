using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor.Beats
{
    /// <summary>"Seçili efekti her vuruşa koy…" iletişiminin seçimi.</summary>
    public sealed class PlaceOnBeatsChoice
    {
        /// <summary>1, 2 ya da 4.</summary>
        public int Every { get; set; }
        /// <summary>true: yalnız güçlü vuruşlar (güç ≥ <see cref="StrongThreshold"/>).</summary>
        public bool StrongOnly { get; set; }
        /// <summary>true: yalnız seçili kliplerin kapladığı aralık; false: tüm proje.</summary>
        public bool SelectedRangeOnly { get; set; }
        /// <summary>G72: efekt vuruş anından bu kadar ms sonra başlar; negatif = önce (placeOnBeats offsetMs).</summary>
        public int OffsetMs { get; set; } = DefaultOffsetMs;
        /// <summary>G72: true: yalnız vurgulu vuruşlar (accentsOnly).</summary>
        public bool AccentsOnly { get; set; }
        /// <summary>G72: true: güçlü vuruşa daha şiddetli efekt (intensityByStrength).</summary>
        public bool IntensityByStrength { get; set; }

        public const double StrongThreshold = 0.6;
        /// <summary>Motorun placeOnBeats varsayılanıyla aynı (-40): efektin tepesi vuruşa denk gelsin.</summary>
        public const int DefaultOffsetMs = -40;
    }

    /// <summary>G72: "Vuruşa hizala" penceresinin seçimi (alignToBeats).</summary>
    public sealed class AlignChoice
    {
        /// <summary>"start" = öğenin başı, "end" = sonu vuruşa oturur.</summary>
        public string Edge { get; set; } = "start";
        public int MaxShiftMs { get; set; } = DefaultMaxShiftMs;

        /// <summary>Motorun varsayılanıyla aynı.</summary>
        public const int DefaultMaxShiftMs = 150;
    }

    /// <summary>G72: "Sessiz yerleri kes" ayarları (cutSilences); varsayılanlar motorunkiyle aynı.</summary>
    public sealed class CutChoice
    {
        public int ThresholdDb { get; set; } = (int)SilenceDetector.DefaultThresholdDb;
        public int MinMs { get; set; } = (int)SilenceDetector.DefaultMinMs;
        public int PaddingMs { get; set; } = DefaultPaddingMs;
        /// <summary>true: kesilen boşluk kapanır, sonraki klipler sola kayar.</summary>
        public bool Ripple { get; set; } = true;

        public const int DefaultPaddingMs = 120;
    }

    /// <summary>G72: "Sessiz yerleri kes" penceresinde gösterilen özet (çağıran, motorun planlayıcısından kurar).</summary>
    public sealed class CutPreview
    {
        public string Summary { get; set; }
        public IList<string> Lines { get; set; } = new List<string>();
        /// <summary>false: kesilecek bir şey yok ya da plan kurulamadı → "Kes" kapalı.</summary>
        public bool CanCut { get; set; }
    }

    /// <summary>G69: "Vuruşlarda geçiş…" iletişiminin seçimi.</summary>
    public sealed class TransitionsOnBeatsChoice
    {
        public string Transition { get; set; }
        /// <summary>1, 2, 4 ya da 8.</summary>
        public int Every { get; set; }
        public bool SelectedRangeOnly { get; set; }
        /// <summary>0 = otomatik (geçişin varsayılanı; kısa parçalarda kısalır).</summary>
        public int DurationMs { get; set; }
    }

    /// <summary>G71: "Darbe karesi…" penceresinin seçimi.</summary>
    public sealed class HitFrameChoice
    {
        /// <summary>Donma süresi, ms (hitFrame freezeMs).</summary>
        public int FreezeMs { get; set; }
        /// <summary>Donan karenin görünümü (hitFrame look kodu).</summary>
        public string Look { get; set; }
        /// <summary>true: donmuş parça klibin devamının üstüne yazar (ripple:false) → video uzamaz, müzik/yazı kaymaz.</summary>
        public bool KeepTiming { get; set; }
    }

    /// <summary>G72: "İşaret adı" penceresinin seçimi.</summary>
    public sealed class MarkerNameChoice
    {
        /// <summary>true: işaret silinsin (removeMarker); <see cref="Label"/> yok sayılır.</summary>
        public bool Delete { get; set; }
        /// <summary>Yeni ad; boş = adı kaldır.</summary>
        public string Label { get; set; }
    }

    /// <summary>
    /// Küçük iletişim kutuları (temalı; renk/yazı/boşluk yalnız UiTheme'den; iş mantığı yok: seçimi toplar, sayıyı çağıranın verdiği işlevden gösterir).
    /// </summary>
    public static class BeatDialogs
    {
        /// <summary>
        /// "Her kaç vuruşa" + "yalnız güçlüler / vurgulular" + ofset + güce göre şiddet + aralık. countFor(seçim) kaç efekt konacağını döner
        /// (canlı özet); 400'ü aşarsa Koy kapanır. İptal → null.
        /// </summary>
        public static PlaceOnBeatsChoice AskPlace(IWin32Window owner, string effectName, bool canUseRange, Func<PlaceOnBeatsChoice, int> countFor, int maxCount)
        {
            using (Form dlg = NewDialog(owner, "Her vuruşa efekt koy"))
            {
                var title = new Label { Text = "'" + effectName + "' efekti müziğin vuruşlarına kopyalanır.", Dock = DockStyle.Top, Height = UiTheme.ControlHeight * 2, TextAlign = ContentAlignment.TopLeft };
                var every = new SegmentedTabs { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Hangi vuruşlar" };
                every.Items.Add("Her vuruş");
                every.Items.Add("Her 2. vuruş");
                every.Items.Add("Her 4. (ölçü başı)");
                every.SelectedIndex = 1;
                var strong = new ToggleSwitch { Text = "Yalnız güçlü vuruşlar (güç ≥ 0,6)", Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Yalnız güçlüler" };
                var accents = new ToggleSwitch { Text = "Yalnız vurgulu vuruşlar", Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Yalnız vurgulu vuruşlar" };
                ScrubSlider offset = ArgSlider("placeOnBeats", "offsetMs", "Ofset (ms)", PlaceOnBeatsChoice.DefaultOffsetMs, 10,
                    "Negatif: efekt vuruştan önce başlar (tepesi sese denk gelsin). Pozitif: sonra.");
                var byStrength = new ToggleSwitch { Text = "Şiddet vuruş gücüne göre", Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Şiddet vuruş gücüne göre" };
                var range = new SegmentedTabs { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Aralık", Enabled = canUseRange };
                range.Items.Add("Tüm proje");
                range.Items.Add("Seçili klipler");
                range.SelectedIndex = 0;
                var summary = new Label { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft, AccessibleName = "Yerleştirme özeti" };
                var ok = new RoundButton { Text = "Koy", Kind = ButtonKind.Primary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right, AccessibleName = "Vuruşlara koy" };
                var cancel = new RoundButton { Text = "Vazgeç", Kind = ButtonKind.Secondary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right };
                ok.Click += (s, e) => dlg.DialogResult = DialogResult.OK;
                cancel.Click += (s, e) => dlg.DialogResult = DialogResult.Cancel;

                Func<PlaceOnBeatsChoice> read = () => new PlaceOnBeatsChoice
                {
                    Every = every.SelectedIndex == 0 ? 1 : every.SelectedIndex == 1 ? 2 : 4,
                    StrongOnly = strong.Checked,
                    AccentsOnly = accents.Checked,
                    OffsetMs = (int)offset.Value,
                    IntensityByStrength = byStrength.Checked,
                    SelectedRangeOnly = range.SelectedIndex == 1
                };
                Action refresh = () =>
                {
                    PlaceOnBeatsChoice c = read();
                    int n = countFor(c);
                    bool tooMany = n > maxCount;
                    string when = c.OffsetMs == 0 ? "tam vuruşta başlar" : "vuruştan " + Math.Abs(c.OffsetMs) + (c.OffsetMs < 0 ? " ms önce" : " ms sonra") + " başlar";
                    summary.Text = n == 0 ? "Bu seçimde vuruş yok." : "≈ " + n + " efekt konacak" + (tooMany ? " — en çok " + maxCount + "; 'Her 2.' ya da 'Her 4.' deneyin." : "; her biri " + when + ".");
                    summary.ForeColor = n == 0 || tooMany ? UiTheme.Danger : UiTheme.MutedText;
                    ok.Enabled = n > 0 && !tooMany;
                };
                every.SelectedIndexChanged += (s, e) => refresh();
                range.SelectedIndexChanged += (s, e) => refresh();
                strong.CheckedChanged += (s, e) => refresh();
                accents.CheckedChanged += (s, e) => refresh();
                byStrength.CheckedChanged += (s, e) => refresh();
                offset.ValueChanged += (s, e) => refresh();

                var bar = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight };
                bar.Controls.Add(ok);
                bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
                bar.Controls.Add(cancel);
                dlg.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space4 });
                dlg.Controls.Add(bar);
                // Dock=Top: son eklenen en üstte durur
                dlg.Controls.Add(summary);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(range);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(byStrength);
                dlg.Controls.Add(offset);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(accents);
                dlg.Controls.Add(strong);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(every);
                dlg.Controls.Add(title);
                FitHeight(dlg, UiTheme.SidePanelWidth * 2);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                UiTheme.Apply(dlg);
                refresh();
                if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
                return read();
            }
        }

        /// <summary>G72: vuruşa hizalama ayarları: hangi kenar + en çok kaydırma. İptal → null.</summary>
        public static AlignChoice AskAlign(IWin32Window owner, int itemCount)
        {
            using (Form dlg = NewDialog(owner, "Vuruşa hizala"))
            {
                var title = new Label { Text = "Seçili " + itemCount + " öğe en yakın vuruşa kaydırılır; uzunlukları değişmez (tek geri al adımı).", Dock = DockStyle.Top, Height = UiTheme.ControlHeight * 2, TextAlign = ContentAlignment.TopLeft };
                var edgeLabel = new Label { Text = "Kenar", Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var edge = new SegmentedTabs { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Kenar" };
                edge.Items.Add("Başlangıç");
                edge.Items.Add("Bitiş");
                edge.SelectedIndex = 0;
                ScrubSlider shift = ArgSlider("alignToBeats", "maxShiftMs", "En çok kaydırma (ms)", AlignChoice.DefaultMaxShiftMs, 10,
                    "En yakın vuruş bundan uzaksa öğe yerinde kalır.");
                shift.SoftMaximum = 1000;
                var hint = new Label { Text = "En yakın vuruş bundan uzaksa öğe yerinde kalır.", Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var ok = new RoundButton { Text = "Hizala", Kind = ButtonKind.Primary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right, AccessibleName = "Vuruşa hizala" };
                var cancel = new RoundButton { Text = "Vazgeç", Kind = ButtonKind.Secondary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right };
                ok.Click += (s, e) => dlg.DialogResult = DialogResult.OK;
                cancel.Click += (s, e) => dlg.DialogResult = DialogResult.Cancel;
                var bar = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight };
                bar.Controls.Add(ok);
                bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
                bar.Controls.Add(cancel);
                dlg.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space4 });
                dlg.Controls.Add(bar);
                // Dock=Top: son eklenen en üstte durur
                dlg.Controls.Add(hint);
                dlg.Controls.Add(shift);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(edge);
                dlg.Controls.Add(edgeLabel);
                dlg.Controls.Add(title);
                FitHeight(dlg, UiTheme.SidePanelWidth * 2);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                UiTheme.Apply(dlg);
                hint.ForeColor = UiTheme.MutedText;
                if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
                return new AlignChoice { Edge = edge.SelectedIndex == 1 ? "end" : "start", MaxShiftMs = (int)shift.Value };
            }
        }

        /// <summary>
        /// G69: geçiş türü + "her kaç vuruşta" + aralık + süre. countFor(every, selectedRangeOnly) kaç vuruş kesileceğini döner (canlı özet);
        /// sınırı aşarsa onay düğmesi kapanır. transitions = (kod, görünen ad). İptal → null.
        /// </summary>
        public static TransitionsOnBeatsChoice AskTransitions(IWin32Window owner, IList<KeyValuePair<string, string>> transitions, bool canUseRange, Func<int, bool, int> countFor, int maxCount)
        {
            using (Form dlg = NewDialog(owner, "Vuruşlarda geçiş"))
            {
                var title = new Label { Text = "Video, müziğin vuruşlarında bölünür ve her kesmeye seçtiğiniz geçiş konur (tek geri al adımı).", Dock = DockStyle.Top, Height = UiTheme.ControlHeight * 2, TextAlign = ContentAlignment.TopLeft };
                var kindLabel = new Label { Text = "Geçiş", Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var kind = new RoundComboBox { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Geçiş türü" };
                foreach (KeyValuePair<string, string> t in transitions) kind.Items.Add(t.Value);
                int push = 0;
                for (int i = 0; i < transitions.Count; i++) if (transitions[i].Key == "push") push = i;
                kind.SelectedIndex = push;
                var every = new SegmentedTabs { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Hangi vuruşlar" };
                every.Items.Add("Her vuruş");
                every.Items.Add("Her 2.");
                every.Items.Add("Her 4. (ölçü)");
                every.Items.Add("Her 8.");
                every.SelectedIndex = 2;
                var range = new SegmentedTabs { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Aralık", Enabled = canUseRange };
                range.Items.Add("Tüm proje");
                range.Items.Add("Seçili klipler");
                range.SelectedIndex = 0;
                var durationLabel = new Label { Text = "Geçiş süresi, ms (0 = otomatik)", Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var duration = new NumberBox { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, Minimum = 0, Maximum = TransitionRules.MaxDurationMs, Increment = 50, Value = 0, AccessibleName = "Geçiş süresi" };
                var summary = new Label { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var ok = new RoundButton { Text = "Geçiş koy", Kind = ButtonKind.Primary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right, AccessibleName = "Vuruşlara geçiş koy" };
                var cancel = new RoundButton { Text = "Vazgeç", Kind = ButtonKind.Secondary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right };
                ok.Click += (s, e) => dlg.DialogResult = DialogResult.OK;
                cancel.Click += (s, e) => dlg.DialogResult = DialogResult.Cancel;

                int[] values = BeatCutLimits.EveryValues;
                Action refresh = () =>
                {
                    int n = countFor(values[Math.Max(0, every.SelectedIndex)], range.SelectedIndex == 1);
                    bool tooMany = n > maxCount;
                    summary.Text = n == 0 ? "Bu seçimde vuruş yok." : "≈ " + n + " kesim yapılacak" + (tooMany ? " — en çok " + maxCount + "; daha seyrek seçin." : ".");
                    summary.ForeColor = n == 0 || tooMany ? UiTheme.Danger : UiTheme.MutedText;
                    ok.Enabled = n > 0 && !tooMany;
                };
                every.SelectedIndexChanged += (s, e) => refresh();
                range.SelectedIndexChanged += (s, e) => refresh();

                var bar = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight };
                bar.Controls.Add(ok);
                bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
                bar.Controls.Add(cancel);
                dlg.ClientSize = new Size(UiTheme.SidePanelWidth * 2, UiTheme.ControlHeight * 11 + UiTheme.Space2 * 3 + UiTheme.Space4 * 4);
                dlg.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space4 });
                dlg.Controls.Add(bar);
                // Dock=Top: son eklenen en üstte durur
                dlg.Controls.Add(summary);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(duration);
                dlg.Controls.Add(durationLabel);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(range);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(every);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(kind);
                dlg.Controls.Add(kindLabel);
                dlg.Controls.Add(title);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                UiTheme.Apply(dlg);
                refresh();
                if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
                int ms = (int)duration.Value;
                return new TransitionsOnBeatsChoice
                {
                    Transition = transitions[Math.Max(0, kind.SelectedIndex)].Key,
                    Every = values[Math.Max(0, every.SelectedIndex)],
                    SelectedRangeOnly = range.SelectedIndex == 1,
                    DurationMs = ms <= 0 ? 0 : Math.Max(TransitionRules.MinDurationMs, ms)
                };
            }
        }

        /// <summary>
        /// G71: darbe karesi ayarları: donma süresi, görünüm ve "Müziği kaydırma" (varsayılan işaretli). looks = (kod, görünen ad). İptal → null.
        /// </summary>
        public static HitFrameChoice AskHitFrame(IWin32Window owner, IList<KeyValuePair<string, string>> looks, int minMs, int maxMs, int defaultMs)
        {
            using (Form dlg = NewDialog(owner, "Darbe karesi"))
            {
                var title = new Label { Text = "Oynatma çizgisindeki kare donar; üstüne yakınlaşma, ışın, flaş ve \"POW!\" yazısı gelir (tek geri al adımı).", Dock = DockStyle.Top, Height = UiTheme.ControlHeight * 2, TextAlign = ContentAlignment.TopLeft };
                var msLabel = new Label { Text = "Donma süresi (ms)", Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var ms = new NumberBox { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, Minimum = minMs, Maximum = maxMs, Increment = 50, Value = defaultMs, AccessibleName = "Donma süresi" };
                var lookLabel = new Label { Text = "Görünüm", Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var look = new SegmentedTabs { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Görünüm" };
                foreach (KeyValuePair<string, string> l in looks) look.Items.Add(l.Value);
                look.SelectedIndex = 0;
                var keep = new ToggleSwitch { Text = "Müziği kaydırma", Checked = true, Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Müziği kaydırma" };
                var keepHint = new Label { Dock = DockStyle.Top, Height = UiTheme.ControlHeight * 2, TextAlign = ContentAlignment.TopLeft, ForeColor = UiTheme.MutedText, AccessibleName = "Kaydırma açıklaması" };
                var ok = new RoundButton { Text = "Uygula", Kind = ButtonKind.Primary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right, AccessibleName = "Darbe karesini uygula" };
                var cancel = new RoundButton { Text = "Vazgeç", Kind = ButtonKind.Secondary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right };
                ok.Click += (s, e) => dlg.DialogResult = DialogResult.OK;
                cancel.Click += (s, e) => dlg.DialogResult = DialogResult.Cancel;
                Action refresh = () => keepHint.Text = keep.Checked
                    ? "Video uzamaz: donmuş kare, klibin devamının üstüne yazılır. Müzik ve yazılar yerinde kalır."
                    : "Video donma süresi kadar uzar: sağdaki klipler kayar (müziğe göre ayar kayabilir).";
                keep.CheckedChanged += (s, e) => refresh();

                var bar = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight };
                bar.Controls.Add(ok);
                bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
                bar.Controls.Add(cancel);
                dlg.ClientSize = new Size(UiTheme.SidePanelWidth * 2, UiTheme.ControlHeight * 11 + UiTheme.Space2 * 2 + UiTheme.Space4 * 4);
                dlg.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space4 });
                dlg.Controls.Add(bar);
                // Dock=Top: son eklenen en üstte durur
                dlg.Controls.Add(keepHint);
                dlg.Controls.Add(keep);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(look);
                dlg.Controls.Add(lookLabel);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(ms);
                dlg.Controls.Add(msLabel);
                dlg.Controls.Add(title);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                UiTheme.Apply(dlg);
                keepHint.ForeColor = UiTheme.MutedText;
                refresh();
                if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
                return new HitFrameChoice { FreezeMs = (int)ms.Value, Look = looks[Math.Max(0, look.SelectedIndex)].Key, KeepTiming = keep.Checked };
            }
        }

        /// <summary>
        /// "Sessiz yerleri kes" onayı + ayarları (G72): eşik, en kısa sessizlik, pay, ripple. first = varsayılan ayarların özeti; bir ayar
        /// değişince (kaydırıcı bırakılınca / Enter) preview yeniden çağrılır, sonuç gelene kadar "Kes" kapalıdır (eski ayarla kesilmesin).
        /// Kes → o anki ayarlar; Vazgeç → null. Enter varsayılan olarak KESMEZ (silme işlemi).
        /// </summary>
        public static CutChoice AskCut(IWin32Window owner, CutPreview first, Func<CutChoice, CancellationToken, Task<CutPreview>> preview)
        {
            using (Form dlg = NewDialog(owner, "Sessiz yerleri kes"))
            {
                var defaults = new CutChoice();
                var head = new Label { Dock = DockStyle.Top, Height = UiTheme.ControlHeight * 2, TextAlign = ContentAlignment.TopLeft, AccessibleName = "Kesim özeti" };
                ScrubSlider threshold = ArgSlider("cutSilences", "thresholdDb", "Eşik (dB)", defaults.ThresholdDb, 1,
                    "Bu düzeyin altı sessiz sayılır. Büyütürseniz (ör. -25) daha çok yer sessiz çıkar.");
                ScrubSlider minMs = ArgSlider("cutSilences", "minMs", "En kısa sessizlik (ms)", defaults.MinMs, 50,
                    "Bundan kısa duraklar (nefes arası) kesilmez.");
                minMs.SoftMaximum = 3000;
                ScrubSlider padding = ArgSlider("cutSilences", "paddingMs", "Pay (ms)", defaults.PaddingMs, 10,
                    "Sessizliğin iki ucunda bırakılan süre: konuşmanın başı ve sonu yutulmasın.");
                var ripple = new ToggleSwitch { Text = "Arkadakileri kaydır (ripple)", Checked = defaults.Ripple, Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Arkadakileri kaydır" };
                var list = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft, AutoSize = false, AccessibleName = "Kesilecek aralıklar" };
                var cut = new RoundButton { Text = "Kes", Kind = ButtonKind.Danger, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right, AccessibleName = "Sessizlikleri kes" };
                var cancel = new RoundButton { Text = "Vazgeç", Kind = ButtonKind.Secondary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right };
                cut.Click += (s, e) => dlg.DialogResult = DialogResult.OK;
                cancel.Click += (s, e) => dlg.DialogResult = DialogResult.Cancel;

                Func<CutChoice> read = () => new CutChoice
                {
                    ThresholdDb = (int)threshold.Value, MinMs = (int)minMs.Value, PaddingMs = (int)padding.Value, Ripple = ripple.Checked
                };
                Action<CutPreview> show = p =>
                {
                    head.Text = p.Summary;
                    head.ForeColor = p.CanCut ? UiTheme.Text : UiTheme.Danger;
                    list.Text = string.Join("\n", p.Lines);
                    cut.Enabled = p.CanCut;
                };
                var closing = new CancellationTokenSource();   // pencere kapanınca süren ffmpeg taraması da durur
                int version = 0;
                Action refresh = async () =>
                {
                    int mine = ++version;
                    cut.Enabled = false;
                    head.ForeColor = UiTheme.MutedText;
                    head.Text = "Sessiz yerler yeniden aranıyor…";
                    CutPreview p;
                    try { p = await preview(read(), closing.Token); }
                    catch (OperationCanceledException) { return; }
                    catch (Exception ex) { p = new CutPreview { Summary = "Önizleme hesaplanamadı: " + ex.Message }; }
                    if (mine != version || dlg.IsDisposed || closing.IsCancellationRequested) return;   // eski ayarın geç gelen sonucu atılır
                    show(p);
                };
                threshold.ValueCommitted += (s, e) => refresh();
                minMs.ValueCommitted += (s, e) => refresh();
                padding.ValueCommitted += (s, e) => refresh();
                ripple.CheckedChanged += (s, e) => refresh();

                var bar = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight };
                bar.Controls.Add(cut);
                bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
                bar.Controls.Add(cancel);
                dlg.Controls.Add(list);   // Fill: önce eklenir, kalan yeri alır
                dlg.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space4 });
                dlg.Controls.Add(bar);
                // Dock=Top: son eklenen en üstte durur
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(ripple);
                dlg.Controls.Add(padding);
                dlg.Controls.Add(minMs);
                dlg.Controls.Add(threshold);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(head);
                FitHeight(dlg, UiTheme.SidePanelWidth * 2);
                dlg.ClientSize = new Size(dlg.ClientSize.Width, dlg.ClientSize.Height + UiTheme.ControlHeight * 7);   // aralık listesi: 13 satır
                dlg.CancelButton = cancel;
                UiTheme.Apply(dlg);
                list.ForeColor = UiTheme.MutedText;
                show(first);
                DialogResult result = dlg.ShowDialog(owner);
                closing.Cancel();
                return result == DialogResult.OK ? read() : null;
            }
        }

        /// <summary>G72: işarete ad verme kutusu. Enter = Kaydet, Esc = Vazgeç; "İşareti sil" de burada (eskiden çift tık silerdi). İptal → null.</summary>
        public static MarkerNameChoice AskMarkerName(IWin32Window owner, string where, string initial)
        {
            using (Form dlg = NewDialog(owner, "İşaret adı"))
            {
                var title = new Label { Text = "İşaretin adı (boş bırakırsanız ad kaldırılır)", Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var box = new RoundInputBox { Dock = DockStyle.Top, Text = initial ?? string.Empty, MaxLength = 60, PlaceholderText = "ör. Nakarat", AccessibleName = "İşaretin adı" };
                var hint = new Label { Text = where, Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var ok = new RoundButton { Text = "Kaydet", Kind = ButtonKind.Primary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right, AccessibleName = "İşaret adını kaydet" };
                var cancel = new RoundButton { Text = "Vazgeç", Kind = ButtonKind.Secondary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right };
                var delete = new RoundButton { Text = "İşareti sil", Kind = ButtonKind.Danger, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Left, AccessibleName = "İşareti sil" };
                bool remove = false;
                ok.Click += (s, e) => dlg.DialogResult = DialogResult.OK;
                cancel.Click += (s, e) => dlg.DialogResult = DialogResult.Cancel;
                delete.Click += (s, e) => { remove = true; dlg.DialogResult = DialogResult.OK; };
                var bar = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight };
                bar.Controls.Add(ok);
                bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
                bar.Controls.Add(cancel);
                bar.Controls.Add(delete);
                dlg.ClientSize = new Size(UiTheme.SidePanelWidth + UiTheme.SidePanelWidth / 2, UiTheme.ControlHeight * 4 + UiTheme.Space4 * 3);
                dlg.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space4 });
                dlg.Controls.Add(bar);
                // Dock=Top: son eklenen en üstte durur
                dlg.Controls.Add(hint);
                dlg.Controls.Add(box);
                dlg.Controls.Add(title);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                UiTheme.Apply(dlg);
                hint.ForeColor = UiTheme.MutedText;
                dlg.Shown += (s, e) => { box.Focus(); box.SelectAll(); };   // hemen yazmaya başlanır, eski ad seçili
                if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
                return new MarkerNameChoice { Delete = remove, Label = box.Text };
            }
        }

        private static Panel Gap() { return new Panel { Dock = DockStyle.Top, Height = UiTheme.Space2 }; }

        /// <summary>Sayı kaydırıcısı; alt ve üst sınır komutun KENDİ şemasından okunur (motor sınırı değişirse pencere de uyar).</summary>
        private static ScrubSlider ArgSlider(string command, string argument, string label, int value, int step, string description)
        {
            JToken schema = CommandRegistry.All.First(c => c.Name == command).ArgsSchema["properties"][argument];
            return new ScrubSlider
            {
                Label = label, Description = description, Dock = DockStyle.Top, Height = UiTheme.ScrubHeight, IsInteger = true, Step = step,
                Minimum = (double)schema["minimum"], Maximum = (double)schema["maximum"], Value = value, DefaultValue = value
            };
        }

        /// <summary>İletişimin yüksekliği = yan yana değil üst üste duran (Top/Bottom) parçaların toplamı + kenar boşluğu.</summary>
        private static void FitHeight(Form dlg, int width)
        {
            int height = dlg.Padding.Vertical;
            foreach (Control c in dlg.Controls)
                if (c.Dock == DockStyle.Top || c.Dock == DockStyle.Bottom) height += c.Height;
            dlg.ClientSize = new Size(width, height);
        }

        private static Form NewDialog(IWin32Window owner, string title)
        {
            var dlg = new Form
            {
                Text = title,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                Padding = new Padding(UiTheme.Space4)
            };
            UiTheme.Apply(dlg);
            return dlg;
        }
    }
}
