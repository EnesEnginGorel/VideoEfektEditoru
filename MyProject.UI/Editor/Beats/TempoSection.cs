using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.UI.Controls;
using MyProject.UI.Editor.Shell;
using MyProject.UI.Theme;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor.Beats
{
    /// <summary>
    /// G107: setTempo'nun arayüz yüzü. Vuruş çizgilerini veren müziği, elle tempoyu, "yarım kaydır"ın hedefini ve eski tempoda kalan grupları söyler,
    /// komutları gönderir. Tempo ve başlangıç hesabı motorundur: kaydırmanın hedefi, belgenin bir KOPYASINDA çalıştırılan setTempo'dan okunur.
    /// </summary>
    internal sealed class TempoTools
    {
        /// <summary>Grup hangi tempoda dizilmişti. Tempo ya da grubun parçaları değişince geçersizdir; böylece geri al / yinele de doğru söyler.</summary>
        private sealed class Laid { public string Tempo, Items; }

        private readonly BeatsToolbar _beats;
        private readonly Func<EditorSession> _session;
        private readonly IEffectSource _effects;
        private readonly Dictionary<string, Laid> _laid = new Dictionary<string, Laid>(StringComparer.Ordinal);
        private string _shiftKey, _oldKey;
        private JObject _shift;
        private bool _old;

        public TempoTools(BeatsToolbar beats, Func<EditorSession> session, IEffectSource effects)
        {
            _beats = beats;
            _session = session;
            _effects = effects;
        }

        /// <summary>Izgarayı veren ses; vuruşu bulunamamış ama incelenmiş müzik de olabilir (temposu elle yazılır). İnceleme yoksa null.</summary>
        public AnalyzedMedia Source()
        {
            if (_beats.Grid != null) return _beats.Grid.Source;
            MessageText why;
            AnalyzedMedia a = AnalysisAccess.PickSource(_beats.Analyses(), null, true, out why);
            return a == null || a.Analysis == null || !a.Analysis.HasAudio ? null : a;
        }

        public static string FileName(MediaRef m) { return Path.GetFileName(m.SourcePath ?? m.Path); }

        private static string KeyOf(MediaRef m)
        {
            return m.Path + "|" + (m.Tempo == null ? "" : m.Tempo.Bpm.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "@" + m.Tempo.FirstBeatMs);
        }

        private static string ItemsOf(ItemGroup g) { return string.Join(",", g.Recipe.Placed.Properties().Select(p => p.Name)); }

        /// <summary>Müzik eskiden incelenmiş ama inceleme artık geçersiz (uygulamanın eski sürümü ya da değişen dosya): çizgi yok, nedeni söylenmeli.</summary>
        public bool HasOldAnalysis()
        {
            if (_beats.Grid != null || _beats.Busy) return false;
            List<string> paths = _session().Document.MediaPool.Where(m => m.HasDuration && !string.IsNullOrEmpty(m.Path)).Select(m => m.Path).ToList();
            string key = string.Join("|", paths);
            if (key == _oldKey) return _old;
            _oldKey = key;
            return _old = paths.Any(p => File.Exists(MediaAnalysis.SidecarPath(p)) && File.Exists(p) && AnalysisCache.TryLoad(p) == null);
        }

        /// <summary>Yeni inceleme yazıldı: dosyalara yeniden bakılır.</summary>
        public void Forget() { _oldKey = _shiftKey = null; }

        /// <summary>
        /// "Vuruşları yarım kaydır" düğmesinin göndereceği setTempo; müzikte neredeyse aynı kadar iyi oturan ikinci başlangıç yoksa null.
        /// İki başlangıçtan şimdiki ızgaranın üstünde OLMAYANI seçilir: düğmeye bir daha basmak geri getirir.
        /// </summary>
        public JObject ShiftArgs(AnalyzedMedia source)
        {
            if (source == null || source.Analysis.Beats.Count == 0) return null;
            string key = source.Media.Id + "|" + KeyOf(source.Media);
            if (key == _shiftKey) return _shift;
            _shiftKey = key;
            _shift = null;
            double bpm = source.Analysis.Bpm;
            if (bpm < TempoGrid.MinBpm || bpm > TempoGrid.MaxBpm) return null;
            CommandResult r = new EditorSession(_session().Snapshot(), _effects).Execute("setTempo", new JObject { ["media"] = source.Media.Id, ["bpm"] = bpm });
            TempoChange t = r.Ok ? r.Tempos.FirstOrDefault() : null;
            if (t == null || !t.FirstBeatMs.HasValue || !t.AlternativeFirstBeatMs.HasValue) return null;
            double period = 60000.0 / t.Bpm;
            long now = source.Analysis.Beats[0].AtMs, a = t.FirstBeatMs.Value, b = t.AlternativeFirstBeatMs.Value;
            _shift = new JObject { ["media"] = source.Media.Id, ["bpm"] = t.Bpm, ["firstBeatMs"] = Apart(a, now, period) > Apart(b, now, period) ? a : b };
            return _shift;
        }

        /// <summary>İki anın vuruş aralığı içindeki uzaklığı (tam vuruş farkı sayılmaz).</summary>
        private static double Apart(long x, long y, double period)
        {
            double d = Math.Abs(x - y) % period;
            return Math.Min(d, period - d);
        }

        /// <summary>setTempo'yu gönderir (tek geri al adımı); eskide kalan grupların hangi tempoda dizildiğini aklında tutar.</summary>
        public bool Set(JObject args, string done)
        {
            EditorSession s = _session();
            MediaRef m = s.Document.FindMedia((string)args["media"]);
            string was = m == null ? "" : KeyOf(m);
            var items = s.Document.Groups.Where(g => g.Recipe != null).ToDictionary(g => g.Id, ItemsOf, StringComparer.Ordinal);
            var before = new Dictionary<string, Laid>(_laid, StringComparer.Ordinal);
            // Belge değişince panel hemen yenilenir: kayıt komuttan ÖNCE hazır olmalı
            foreach (var g in items)
            {
                Laid old;
                if (!_laid.TryGetValue(g.Key, out old) || old.Items != g.Value) _laid[g.Key] = new Laid { Tempo = was, Items = g.Value };
            }
            CommandResult r = s.Execute("setTempo", args);
            TempoChange change = r.Ok ? r.Tempos.FirstOrDefault() : null;
            // Başka müziğe dizilmiş gruplar bu tempodan etkilenmez
            foreach (string id in items.Keys)
                if (change == null || !change.StaleGroups.Contains(id)) { if (before.ContainsKey(id)) _laid[id] = before[id]; else _laid.Remove(id); }
            _beats.Refresh();
            _beats.ShowStatus(r.Ok ? done ?? UiText.F("beats.tempoSet", UiText.Number(change == null ? 0 : change.Bpm, "0.#")) : EffectListView.ErrorText(r), !r.Ok);
            return r.Ok;
        }

        /// <summary>
        /// Eski tempoya göre duran gruplar. Bu oturumda tempo değiştiyse ne zaman dizildikleri bilinir; açılan projede elle tempo varsa motorun planıyla
        /// karşılaştırılır (elle değiştirilmiş grup orada sayılmaz: nedeni tempo mu, kullanıcı mı bilinemez).
        /// </summary>
        public List<string> StaleGroups(AnalyzedMedia source)
        {
            var list = new List<string>();
            if (source == null || source.Analysis.Beats.Count == 0) return list;
            ProjectDocument doc = _session().Document;
            string now = KeyOf(source.Media);
            foreach (ItemGroup g in BeatRecipe.Groups(doc))
            {
                Laid laid;
                if (_laid.TryGetValue(g.Id, out laid) && laid.Items == ItemsOf(g)) { if (laid.Tempo != now) list.Add(g.Id); continue; }
                if (source.Media.Tempo == null) continue;
                BeatPlan plan = _beats.Plan(new JObject { ["replaceGroup"] = g.Id });
                if (!plan.Ok || plan.Count == 0 || plan.EditedCount > 0) continue;
                List<long> places = BeatRecipe.PlacesOf(doc, g);
                if (places.Count != plan.Count || places.Where((ms, i) => Math.Abs(ms - plan.Places[i].BeatMs) > BeatGroupPanel.FrameSlackMs).Any()) list.Add(g.Id);
            }
            return list;
        }

        /// <summary>Eskide kalan bütün grupları tek adımda yeniden dizer; elle değiştirilmiş parça varsa önce sorar.</summary>
        public void Rearrange(IWin32Window owner, IList<string> groups)
        {
            var commands = new JArray();
            int edited = 0;
            foreach (string id in groups)
            {
                BeatPlan plan = _beats.Plan(new JObject { ["replaceGroup"] = id });
                if (plan.Ok && plan.Count == 0) continue;   // bu tempoda konacak yer yok: grup olduğu gibi kalır
                edited += plan.EditedCount;
                commands.Add(new JObject { ["command"] = "placeOnBeats", ["args"] = new JObject { ["replaceGroup"] = id } });
            }
            if (commands.Count == 0) { _beats.ShowStatus(UiText.T("beats.noPlaceKept"), true); return; }
            if (edited > 0 && !BeatDialogs.Confirm(owner, UiText.T("beats.editedTitle"), UiText.F("beats.editedAsk", edited), UiText.T("beats.rearrange"))) return;
            CommandResult r = _session().ExecuteBatch(commands);
            _beats.ShowStatus(r.Ok ? UiText.F("beats.tempoRearranged", commands.Count) : EffectListView.ErrorText(r), !r.Ok);
        }
    }

    /// <summary>"Vuruş" bölümünün tempo satırları: hangi müzik, BPM kutusu ve çarpanlar; gerektikçe "yarım kaydır", "otomatiğe dön", "yeniden diz".</summary>
    public sealed class TempoSection : Panel
    {
        private const int CommitDelayMs = 350;   // ▲▼ basılı tutulunca her adım ayrı geri al adımı olmasın

        private readonly BeatsToolbar _beats;
        private readonly ShellLabel _music = new ShellLabel("", false), _staleText = new ShellLabel("", false);
        private readonly NumberBox _bpm = new NumberBox { Unit = "BPM", DecimalPlaces = 1, Maximum = (decimal)TempoGrid.MaxBpm };
        private readonly RoundButton _half = new RoundButton { Text = "÷2" }, _double = new RoundButton { Text = "×2" }, _threeHalves = new RoundButton { Text = "×3/2" },
            _shift = new RoundButton { Text = UiText.T("beats.tempoShift") }, _auto = new RoundButton(), _rearrange = new RoundButton { Text = UiText.T("beats.rearrange") };
        private readonly ToolTip _tips = new ToolTip();
        private readonly Timer _commit = new Timer { Interval = CommitDelayMs };
        private AnalyzedMedia _source;
        private JObject _shiftArgs;
        private List<string> _stale = new List<string>();
        private bool _syncing;

        public TempoSection(BeatsToolbar beats)
        {
            _beats = beats;
            _bpm.AccessibleName = UiText.T("beats.tempoBox");
            _tips.SetToolTip(_bpm, _bpm.AccessibleName);
            foreach (RoundButton b in new[] { _half, _double, _threeHalves, _shift, _auto, _rearrange }) { b.Kind = ButtonKind.Secondary; b.Height = UiTheme.ControlHeight; b.AccessibleName = b.Text; }
            _tips.SetToolTip(_half, UiText.T("beats.tempoHalfTip"));
            _tips.SetToolTip(_double, UiText.T("beats.tempoDoubleTip"));
            _tips.SetToolTip(_threeHalves, UiText.T("beats.tempoThreeHalvesTip"));
            _tips.SetToolTip(_shift, UiText.T("beats.tempoShiftTip"));
            foreach (Control c in new Control[] { _music, _bpm, _half, _double, _threeHalves, _shift, _auto, _staleText, _rearrange }) { c.TabIndex = Controls.Count; Controls.Add(c); }

            _bpm.ValueChanged += (s, e) => { if (_syncing) return; _commit.Stop(); _commit.Start(); };
            _bpm.InnerTextBox.LostFocus += (s, e) => Flush();
            _commit.Tick += (s, e) => Flush();
            _half.Click += (s, e) => Multiply(0.5);
            _double.Click += (s, e) => Multiply(2);
            _threeHalves.Click += (s, e) => Multiply(1.5);
            _shift.Click += (s, e) => { Flush(); if (_shiftArgs != null) _beats.Tempo.Set(_shiftArgs, UiText.T("beats.tempoShifted")); };
            _auto.Click += (s, e) => { _commit.Stop(); if (_source != null) _beats.Tempo.Set(new JObject { ["media"] = _source.Media.Id, ["clear"] = true }, UiText.T("beats.tempoCleared")); };
            _rearrange.Click += (s, e) => _beats.Tempo.Rearrange(FindForm(), _stale);
        }

        // Test/tanı
        public NumberBox BpmBox { get { return _bpm; } }
        public RoundButton HalfButton { get { return _half; } }
        public RoundButton DoubleButton { get { return _double; } }
        public RoundButton ThreeHalvesButton { get { return _threeHalves; } }
        public RoundButton ShiftButton { get { return _shift; } }
        public RoundButton AutoButton { get { return _auto; } }
        public RoundButton RearrangeButton { get { return _rearrange; } }
        public string MusicText { get { return _music.Text; } }
        public string StaleText { get { return _staleText.Text; } }
        /// <summary>Düğme şu an panelde yer alıyor mu ("Visible" açılmamış sayfada hep false döner).</summary>
        public bool Shows(Control c) { return Rows().Any(r => r.Contains(c)); }

        /// <summary>Belgeye göre tazeler; satırların sayısı değiştiyse true (üstteki sütun yeniden dizilir).</summary>
        public bool Sync()
        {
            string before = Layout();
            _source = _beats.Tempo.Source();
            _shiftArgs = _beats.Tempo.ShiftArgs(_source);
            _stale = _beats.Tempo.StaleGroups(_source);
            if (_source != null)
            {
                bool any = _source.Analysis.Bpm > 0;
                _music.Text = UiText.F("beats.tempoMusic", TempoTools.FileName(_source.Media));
                _syncing = true;
                try { if (!_commit.Enabled) { _bpm.Minimum = any ? (decimal)TempoGrid.MinBpm : 0; _bpm.Value = (decimal)_source.Analysis.Bpm; } }
                finally { _syncing = false; }
                _half.Enabled = Allowed(0.5);
                _double.Enabled = Allowed(2);
                _threeHalves.Enabled = Allowed(1.5);
                _auto.Text = _source.DetectedBpm > 0 ? UiText.F("beats.tempoAuto", UiText.Number(_source.DetectedBpm, "0.#")) : UiText.T("beats.tempoAutoNone");
                _auto.AccessibleName = _auto.Text;
            }
            _staleText.Text = _stale.Count == 0 ? "" : UiText.F("beats.tempoStale", _stale.Count);
            string after = Layout();
            if (after == before) return false;
            Arrange();
            return true;
        }

        private bool Allowed(double factor) { double b = _source.Analysis.Bpm * factor; return b >= TempoGrid.MinBpm && b <= TempoGrid.MaxBpm; }

        private void Multiply(double factor)
        {
            Flush();
            if (_source != null && Allowed(factor)) Send(_source.Analysis.Bpm * factor);
        }

        /// <summary>Kutuya yazılan tempo bekliyorsa şimdi gönderilir.</summary>
        private void Flush()
        {
            if (!_commit.Enabled) return;
            _commit.Stop();
            double bpm = (double)_bpm.Value;
            if (_source == null) return;
            if (bpm < TempoGrid.MinBpm) { _beats.ShowStatus(UiText.F("beats.tempoRange", TempoGrid.MinBpm, TempoGrid.MaxBpm), true); Sync(); return; }
            Send(bpm);
        }

        private void Send(double bpm) { _beats.Tempo.Set(new JObject { ["media"] = _source.Media.Id, ["bpm"] = Math.Round(bpm, 3) }, null); }

        // ---------------------------------------------------------------- Yerleşim

        private IEnumerable<Control[]> Rows()
        {
            if (_source == null) yield break;
            yield return new Control[] { _music };
            yield return new Control[] { _bpm };
            yield return new Control[] { _half, _double, _threeHalves };
            if (_shiftArgs != null) yield return new Control[] { _shift };
            if (_source.Media.Tempo != null) yield return new Control[] { _auto };
            if (_stale.Count > 0) { yield return new Control[] { _staleText }; yield return new Control[] { _rearrange }; }
        }

        private new string Layout() { return string.Join("|", Rows().SelectMany(r => r).Select(c => Controls.IndexOf(c) + (c is ShellLabel ? c.Text : ""))); }

        private static int HeightOf(Control[] row, int width) { var l = row[0] as ShellLabel; return l == null ? UiTheme.ControlHeight : l.HeightFor(width); }
        private static int GapAfter(Control[] row) { return row[0] is ShellLabel ? UiTheme.Space1 : UiTheme.Space1 + 2; }

        public int HeightFor(int width) { List<Control[]> rows = Rows().ToList(); return rows.Count == 0 ? 0 : rows.Sum(r => HeightOf(r, width) + GapAfter(r)); }

        private void Arrange()
        {
            if (Width <= 0) return;
            List<Control[]> rows = Rows().ToList();
            foreach (Control c in Controls) c.Visible = rows.Any(r => r.Contains(c));
            int y = 0;
            foreach (Control[] row in rows)
            {
                int h = HeightOf(row, Width);
                int gap = UiTheme.Space1, w = (Width - gap * (row.Length - 1)) / row.Length;
                for (int i = 0; i < row.Length; i++) row[i].SetBounds(i * (w + gap), y, w, h);
                y += h + GapAfter(row);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (_bpm != null) Arrange(); }
        protected override void Dispose(bool disposing) { if (disposing) { _tips.Dispose(); _commit.Dispose(); } base.Dispose(disposing); }
    }
}
