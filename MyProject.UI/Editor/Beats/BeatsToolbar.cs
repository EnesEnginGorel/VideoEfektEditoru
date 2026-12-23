using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor.Beats
{
    /// <summary>
    /// G46: vuruş araçları (G98: sol panelin "Vuruş" bölümündeki kartlar BeatsMenu maddelerini çalıştırır) ve üst çubuktaki oran düğmesi ile menüsü. İŞ MANTIĞI YOK: her eylem bir EditorSession komutu
    /// (placeOnBeats, alignToBeats, cutSilences, setPlatform) ya da bir Engine planıdır; burası seçimi toplar, komutu gönderir, sonucu durum çubuğuna yazar.
    /// Vuruş analizi arka planda çalışır (arayüz kilitlenmez); analiz bitince cetvelde vuruş çizgileri belirir.
    /// </summary>
    public sealed class BeatsToolbar
    {
        public static string FindBeatsText { get { return UiText.T("beats.find"); } }
        public static string PlaceText { get { return UiText.T("beats.placeSelected"); } }
        public static string AlignText { get { return UiText.T("beats.alignSelected"); } }
        public static string CutText { get { return UiText.T("beats.cutText"); } }
        public static string SafeAreaText { get { return UiText.T("beats.safeArea"); } }
        // G72: platform seçince klipler tuvale nasıl otursun (setPlatform fit = none | fill | fit); biri seçilidir
        public static string FitHeaderText { get { return UiText.T("beats.fitHeader"); } }
        public static string KeepText { get { return UiText.T("beats.fitKeep"); } }
        public static string FillText { get { return UiText.T("beats.fitFill"); } }
        public static string FitText { get { return UiText.T("beats.fitFit"); } }
        public static string TransitionsText { get { return UiText.T("beats.transitionsOnBeats"); } }   // G69
        public static string HitText { get { return UiText.T("beats.hitAtPlayhead"); } }       // G69
        public static string HitSettingsText { get { return UiText.T("beats.hitSettings"); } }       // G71: ayarlı (süre, görünüm, müziği kaydırma)

        private readonly Form _owner;
        private readonly Func<EditorSession> _session;
        private readonly TimelineView _timeline;
        private readonly PreviewView _preview;
        private readonly Action<string, bool> _status;
        private readonly Action<int> _progress;      // 0–100 görünür, -1 gizle
        private readonly BeatGridCache _cache = new BeatGridCache();
        private CancellationTokenSource _cts;
        private bool _busy;
        private ToolStripMenuItem _safeAreaItem, _sfxOnCutsItem, _snapCutsItem, _cutReportItem;   // T2b/T5-2: son üçü kesme araçları
        private readonly Dictionary<string, ToolStripMenuItem> _fitItems = new Dictionary<string, ToolStripMenuItem>(StringComparer.Ordinal);
        private string _fit = "none";

        public RoundButton PlatformButton { get; private set; }
        public ContextMenuStrip BeatsMenu { get; private set; }
        public ContextMenuStrip PlatformMenu { get; private set; }
        /// <summary>Test için: iletişim kutularını kullanıcı yerine yanıtlayan kancalar (null = gerçek iletişim).</summary>
        public Func<int, bool, bool, PlaceOnBeatsChoice> PlaceDialogOverride { get; set; }
        /// <summary>Test için: true → varsayılan ayarlarla keser, false → vazgeçer (null = gerçek pencere).</summary>
        public Func<bool> ConfirmCutOverride { get; set; }
        /// <summary>G72: test için "Vuruşa hizala" penceresini yanıtlayan kanca (null = gerçek pencere).</summary>
        public Func<AlignChoice> AlignDialogOverride { get; set; }
        /// <summary>G72: Platform ▾ menüsünde seçili oturtma biçimi: "none", "fill" ya da "fit".</summary>
        public string FitMode { get { return _fit; } }
        /// <summary>G69: test için geçiş iletişimini yanıtlayan kanca (null = gerçek iletişim).</summary>
        public Func<TransitionsOnBeatsChoice> TransitionsDialogOverride { get; set; }
        /// <summary>G71: test için "Darbe karesi…" penceresini yanıtlayan kanca (null = gerçek pencere).</summary>
        public Func<HitFrameChoice> HitDialogOverride { get; set; }
        /// <summary>G69: oynatma kafasının anı (ms); EditorForm bağlar.</summary>
        public Func<long> PlayheadMs { get; set; }
        /// <summary>T5-2: oynatma kafasını bir ana götürür (kesim raporunda satıra tık); EditorForm bağlar.</summary>
        public Action<long> SeekMs { get; set; }
        public static string CutReportText { get { return UiText.T("cuts.menu"); } }
        public static string SfxOnCutsText { get { return UiText.T("beats.sfxOnCuts"); } }
        public static string SnapCutsText { get { return UiText.T("beats.snapCuts"); } }
        public bool Busy { get { return _busy; } }
        public bool SafeAreaVisible { get { return _safeAreaItem != null && _safeAreaItem.Checked; } }
        public BeatGrid Grid { get; private set; }

        public BeatsToolbar(Form owner, Func<EditorSession> session, TimelineView timeline, PreviewView preview, IEffectSource effects, Action<string, bool> status, Action<int> progress)
        {
            _owner = owner;
            _session = session;
            _timeline = timeline;
            _preview = preview;
            _status = status;
            _progress = progress;
            Tempo = new TempoTools(this, session, effects);

            PlatformButton = new RoundButton { LeadingGlyph = "\uE8EA", Kind = ButtonKind.Ghost, AccessibleName = UiText.T("beats.platformName") };
            BeatsMenu = new ContextMenuStrip();
            PlatformMenu = new ContextMenuStrip();
            ThemeToolStripRenderer.Style(BeatsMenu);
            ThemeToolStripRenderer.Style(PlatformMenu);
            PlatformMenu.ShowCheckMargin = true;   // G72: temalı menü kenar sütununu kapatır; seçili oturtma ve güvenli alan işareti görünsün
            BuildBeatsMenu();
            BuildPlatformMenu();
            PlatformButton.Click += (s, e) => PlatformMenu.Show(PlatformButton, new System.Drawing.Point(0, PlatformButton.Height));
            Refresh();
        }

        // ---------------------------------------------------------------- Menüler

        private void BuildBeatsMenu()
        {
            AddItem(BeatsMenu, FindBeatsText, FindBeatsAsync);
            BeatsMenu.Items.Add(new ToolStripSeparator());
            AddItem(BeatsMenu, PlaceText, PlaceSelectedEffect);
            AddItem(BeatsMenu, TransitionsText, TransitionsOnBeats);
            AddItem(BeatsMenu, AlignText, AlignSelected);
            AddItem(BeatsMenu, CutText, CutSilences);
            BeatsMenu.Items.Add(new ToolStripSeparator());
            _sfxOnCutsItem = new ToolStripMenuItem(SfxOnCutsText) { Name = "beatsSfxOnCuts" };
            _sfxOnCutsItem.Click += (s, e) => SfxOnCuts();
            _snapCutsItem = new ToolStripMenuItem(SnapCutsText) { Name = "beatsSnapCuts" };
            _snapCutsItem.Click += (s, e) => SnapCuts();
            BeatsMenu.Items.Add(_sfxOnCutsItem);
            BeatsMenu.Items.Add(_snapCutsItem);
            _cutReportItem = new ToolStripMenuItem(CutReportText) { Name = "beatsCutReport" };
            _cutReportItem.Click += (s, e) => ShowCutReport();
            BeatsMenu.Items.Add(_cutReportItem);
            BeatsMenu.Opening += (s, e) => UpdateCutItems();
            BeatsMenu.Items.Add(new ToolStripSeparator());
            AddItem(BeatsMenu, HitText, HitFrameAtPlayhead);
            AddItem(BeatsMenu, HitSettingsText, HitFrameWithSettings);
        }

        private void BuildPlatformMenu()
        {
            foreach (PlatformPreset p in PlatformTable.All)
            {
                PlatformPreset preset = p;
                AddItem(PlatformMenu, EngineText.Of(preset.TitleText) + " (" + preset.Aspect + ")", () => SetPlatform(preset));
            }
            PlatformMenu.Items.Add(new ToolStripSeparator());
            PlatformMenu.Items.Add(new ToolStripMenuItem(FitHeaderText) { Enabled = false });
            AddFitItem("none", KeepText, UiText.T("beats.fitKeepTip"));
            AddFitItem("fill", FillText, UiText.T("beats.fitFillTip"));
            AddFitItem("fit", FitText, UiText.T("beats.fitFitTip"));
            PlatformMenu.Items.Add(new ToolStripSeparator());
            _safeAreaItem = new ToolStripMenuItem(SafeAreaText) { CheckOnClick = true, ToolTipText = UiText.T("beats.safeAreaTip") };
            _safeAreaItem.CheckedChanged += (s, e) => { Refresh(); var h = SafeAreaChanged; if (h != null) h(this, EventArgs.Empty); if (_safeAreaItem.Checked && _session().Document.Platform == null) _status(UiText.T("beats.safeAreaNeedsPlatform"), true); };
            PlatformMenu.Items.Add(_safeAreaItem);
        }

        /// <summary>Üç oturtma seçeneğinden biri: seçilince yalnız o işaretli kalır (radyo davranışı); komut platform seçilince gider.</summary>
        private void AddFitItem(string mode, string text, string tip)
        {
            var item = new ToolStripMenuItem(text) { Checked = mode == _fit, ToolTipText = tip };
            item.Click += (s, e) => SetFitMode(mode);
            _fitItems[mode] = item;
            PlatformMenu.Items.Add(item);
        }

        /// <summary>Oran değişince kliplerin tuvale nasıl oturacağı (menü ve sağ paneldeki çipler aynı yoldan).</summary>
        public void SetFitMode(string mode)
        {
            if (!_fitItems.ContainsKey(mode)) return;
            _fit = mode;
            foreach (KeyValuePair<string, ToolStripMenuItem> other in _fitItems) other.Value.Checked = other.Key == mode;
            _status(UiText.F("beats.fitChosen", _fitItems[mode].Text), false);
            var h = FitModeChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public event EventHandler FitModeChanged;

        /// <summary>Güvenli alan katmanını aç/kapat (önizlemenin altındaki düğme; menüdeki işaretle aynı).</summary>
        public void ToggleSafeArea() { _safeAreaItem.Checked = !_safeAreaItem.Checked; }
        public event EventHandler SafeAreaChanged;

        /// <summary>Tuvalin oranı ("16:9"); küçük tam sayılarla yazılamıyorsa "1,85:1".</summary>
        public static string AspectText(int width, int height)
        {
            if (width <= 0 || height <= 0) return "";
            int a = width, b = height;
            while (b != 0) { int r = a % b; a = b; b = r; }
            if (width / a <= 32 && height / a <= 32) return (width / a) + ":" + (height / a);
            return UiText.Number((double)width / height, "0.##") + ":1";
        }

        private static void AddItem(ContextMenuStrip menu, string text, Action run)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += (s, e) => run();
            menu.Items.Add(item);
        }

        // ---------------------------------------------------------------- Yenileme (belge değişince)

        /// <summary>Cetvel vuruş çizgilerini ve güvenli alan katmanını belgeye göre günceller. Belge değişince EditorForm çağırır.</summary>
        public void Refresh()
        {
            EditorSession s = _session();
            Grid = _cache.Get(s.Document);
            _timeline.BeatLines = Grid == null ? null : Grid.Beats;
            PlatformPreset p = PlatformTable.Find(s.Document.Platform);
            PlatformButton.Text = AspectText(s.Document.Canvas.Width, s.Document.Canvas.Height) + "  ▾";
            _preview.SafeArea = SafeAreaVisible && p != null ? p.SafeRect : null;
            var h = Refreshed;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Vuruş bilgisi ya da belge yenilendi (panel sayıları ve sarı çizgileri tazeler).</summary>
        public event EventHandler Refreshed;

        /// <summary>placeOnBeats bu argümanlarla ne yapardı (belge değişmez).</summary>
        internal BeatPlan Plan(JObject args)
        {
            EditorSession s = _session();
            return s.PlanBeats(args, _cache.Analyses(s.Document));
        }

        internal List<AnalyzedMedia> Analyses() { return _cache.Analyses(_session().Document); }

        /// <summary>G107: elle tempo.</summary>
        internal TempoTools Tempo { get; private set; }

        internal void ShowStatus(string text, bool isError) { _status(text, isError); }

        public void SetEnabled(bool enabled)
        {
            PlatformButton.Enabled = enabled;
        }

        public void CancelRunning()
        {
            CancellationTokenSource c = _cts;
            if (c != null) c.Cancel();
        }

        // ---------------------------------------------------------------- Vuruşları bul (arka plan)

        public async void FindBeatsAsync()
        {
            if (_busy) { _status(UiText.T("beats.alreadyAnalyzing"), false); return; }
            ProjectDocument doc = _session().Snapshot();
            int total = doc.MediaPool.Count(m => m.Kind == MediaRef.VideoKind || m.Kind == MediaRef.AudioKind);
            if (total == 0) { _status(UiText.T("beats.needMedia"), true); return; }
            _busy = true;
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;
            int done = 0;
            _progress(0);
            _status(UiText.T("beats.searching"), false);
            try
            {
                List<AnalyzedMedia> result = await Task.Run(() => ProjectAnalysis.AnalyzeAll(doc, false, msg =>
                {
                    int n = Interlocked.Increment(ref done);
                    if (!_owner.IsDisposed) _owner.BeginInvoke((Action)(() => { _status(msg, false); _progress(Math.Min(95, 100 * (n - 1) / Math.Max(1, total))); }));
                }, ct), ct);
                if (_owner.IsDisposed) return;
                _cache.Invalidate();
                Tempo.Forget();
                Refresh();
                _status(SummaryText(result), false);
            }
            catch (OperationCanceledException)
            {
                if (!_owner.IsDisposed) _status(UiText.T("beats.analysisCancelled"), false);
            }
            catch (Exception ex)
            {
                if (!_owner.IsDisposed) _status(UiText.F("beats.notFound", ex.Message), true);
            }
            finally
            {
                _busy = false;
                if (!_owner.IsDisposed) Refresh();   // "Vuruşları bul" düğmesi yeniden açılsın
                if (_cts != null) { _cts.Dispose(); _cts = null; }
                if (!_owner.IsDisposed) _progress(-1);
            }
        }

        private string SummaryText(List<AnalyzedMedia> result)
        {
            if (Grid == null)
            {
                string errs = string.Join(" ", result.Where(a => a.Error != null).Select(a => a.Error));
                return UiText.T("beats.noBeatsOnTimeline") + (errs.Length > 0 ? " " + errs : "");
            }
            string conf = Grid.Confidence.ToString("0.00", CultureInfo.InvariantCulture);
            return UiText.F("beats.found", Grid.Bpm.ToString("0", CultureInfo.InvariantCulture), conf, Grid.Beats.Count,
                (Grid.Confidence < MyProject.Video.Analysis.AudioAnalyzer.LowConfidence ? UiText.T("beats.lowConfidence") : "."));
        }

        // ---------------------------------------------------------------- Eylemler

        /// <summary>Seçili efekt öğesi (zaman çizgisinde ya da listede seçili fx_); yoksa null.</summary>
        private EffectItem SelectedEffect()
        {
            EditorSession s = _session();
            foreach (string id in _timeline.SelectedIds)
            {
                EffectItem fx = s.Document.FindItem(id);
                if (fx == null)
                {
                    // klibin kendi zincirindeki efekt
                    fx = s.Document.AllEffectItems().FirstOrDefault(e => e.Id == id);
                }
                if (fx != null) return fx;
            }
            return null;
        }

        /// <summary>Seçili kliplerin kapladığı aralık (proje zamanı); klip seçili değilse null.</summary>
        private bool SelectedClipRange(out long from, out long to)
        {
            from = long.MaxValue; to = 0;
            EditorSession s = _session();
            foreach (string id in _timeline.SelectedIds)
            {
                ClipItem c = s.Document.FindClip(id);
                if (c == null) continue;
                from = Math.Min(from, c.StartMs);
                to = Math.Max(to, Timeline.ClipEndMs(c));
            }
            return from != long.MaxValue;
        }

        public void PlaceSelectedEffect()
        {
            EditorSession s = _session();
            EffectItem fx = SelectedEffect();
            if (fx == null) { _status(UiText.T("beats.selectEffectFirst"), true); return; }
            Refresh();
            if (Grid == null) { _status(UiText.F("beats.noInfoPlace", FindBeatsText), true); return; }
            long rFrom, rTo;
            bool hasRange = SelectedClipRange(out rFrom, out rTo);
            BeatGrid grid = Grid;
            // Sayı, komutun kullandığı aynı vuruş süzgecinden gelir (ofset ve şiddet hangi vuruşların seçildiğini değiştirmez)
            Func<PlaceOnBeatsChoice, int> count = c =>
            {
                var filter = new BeatPlacement.Filter { Every = c.Every, MinStrength = c.StrongOnly ? PlaceOnBeatsChoice.StrongThreshold : 0, AccentsOnly = c.AccentsOnly };
                IEnumerable<ProjectBeat> chosen = BeatPlacement.Select(grid.Beats, filter);
                if (c.SelectedRangeOnly && hasRange) chosen = chosen.Where(b => b.AtMs >= rFrom && b.AtMs <= rTo);
                return chosen.Count();
            };
            PlaceOnBeatsChoice choice = PlaceDialogOverride != null ? PlaceDialogOverride(2, false, false)
                : BeatDialogs.AskPlace(_owner, fx.Effect, hasRange, count, IntentLimits.MaxPlaced);
            if (choice == null) return;

            var args = new JObject { ["preset"] = PresetOf(fx), ["every"] = choice.Every, ["offsetMs"] = choice.OffsetMs };
            if (choice.StrongOnly) args["minStrength"] = PlaceOnBeatsChoice.StrongThreshold;
            if (choice.AccentsOnly) args["accentsOnly"] = true;
            if (choice.IntensityByStrength) args["intensityByStrength"] = true;
            if (choice.SelectedRangeOnly && hasRange) { args["fromMs"] = rFrom; args["toMs"] = rTo; }
            CommandResult r = s.Execute("placeOnBeats", args);
            Report(r, UiText.T("beats.placedOnBeats"));
        }

        /// <summary>Seçili efekt öğesinin ayarları (parametre, zarf, şiddet, karışım) → placeOnBeats 'preset' nesnesi.</summary>
        private static JObject PresetOf(EffectItem fx)
        {
            var preset = new JObject { ["effect"] = fx.Effect };
            if (fx.Params != null && fx.Params.Count > 0) preset["params"] = fx.Params.DeepClone();
            JObject env = fx.Envelope.ToJson();
            foreach (JProperty p in env.Properties().ToList()) if (p.Value.Type == JTokenType.Null) p.Remove();
            preset["envelope"] = env;
            if (Math.Abs(fx.Intensity - 1.0) > 1e-9) preset["intensity"] = fx.Intensity;
            if (Math.Abs(fx.Mix - 1.0) > 1e-9) preset["mix"] = fx.Mix;
            return preset;
        }

        public void AlignSelected()
        {
            EditorSession s = _session();
            List<string> ids = _timeline.SelectedIds.ToList();
            if (ids.Count == 0) { _status(UiText.T("beats.selectToAlign"), true); return; }
            Refresh();
            if (Grid == null) { _status(UiText.F("beats.noInfoAlign", FindBeatsText), true); return; }
            AlignChoice choice = AlignDialogOverride != null ? AlignDialogOverride() : BeatDialogs.AskAlign(_owner, ids.Count);
            if (choice == null) return;
            CommandResult r = s.Execute("alignToBeats", new JObject { ["ids"] = new JArray(ids), ["edge"] = choice.Edge, ["maxShiftMs"] = choice.MaxShiftMs });
            Report(r, "{0}");
        }

        public void CutSilences()
        {
            EditorSession s = _session();
            ProjectDocument doc = s.Snapshot();   // önizleme arka planda hesaplanabilir: canlı belge okunmaz
            List<AnalyzedMedia> analyses = AnalysisAccess.Cached(doc);
            var plans = new Dictionary<string, CutPlan>(StringComparer.Ordinal);   // aynı ayar ikinci kez ffmpeg'e gitmesin

            // Plan = cutSilences komutunun kullandığı planlayıcı (dryRun'ın karşılığı); burada hesap yok
            Func<CutChoice, CancellationToken, CutPlan> compute = (c, ct) =>
            {
                EngineError error;
                SilenceCutPlanner.PlanResult plan = SilenceCutPlanner.Plan(doc, analyses, null, null, c.ThresholdDb, c.MinMs, c.PaddingMs, ct, out error);
                return new CutPlan { Plan = plan, Error = error };
            };
            var defaults = new CutChoice();
            CutPlan first = compute(defaults, CancellationToken.None);   // varsayılan ayarlar analiz önbelleğinden: hızlı
            if (first.Plan == null) { _status(ErrorLine(first.Error), true); return; }
            plans[KeyOf(defaults)] = first;

            CutChoice choice;
            if (ConfirmCutOverride != null)
            {
                if (first.Plan.Cuts.Count == 0) { _status(UiText.T("beats.nothingSilent"), false); return; }
                choice = ConfirmCutOverride() ? defaults : null;
            }
            else
            {
                choice = BeatDialogs.AskCut(_owner, Describe(first, defaults), async (c, ct) =>
                {
                    CutPlan found;
                    if (!plans.TryGetValue(KeyOf(c), out found))
                    {
                        found = await Task.Run(() => compute(c, ct), ct);   // farklı eşik/süre ffmpeg ile taranır: arayüz donmasın
                        plans[KeyOf(c)] = found;
                    }
                    return Describe(found, c);
                });
            }
            if (choice == null) return;

            var args = new JObject
            {
                ["media"] = plans[KeyOf(choice)].Plan.Source.Media.Id,
                ["thresholdDb"] = choice.ThresholdDb, ["minMs"] = choice.MinMs, ["paddingMs"] = choice.PaddingMs, ["ripple"] = choice.Ripple
            };
            CommandResult r = s.Execute("cutSilences", args);
            Report(r, "{0}");
        }

        private sealed class CutPlan
        {
            public SilenceCutPlanner.PlanResult Plan;
            public EngineError Error;
        }

        /// <summary>Planı değiştiren ayarlar (ripple planı değiştirmez, yalnız kesimin nasıl uygulandığını).</summary>
        private static string KeyOf(CutChoice c)
        {
            return c.ThresholdDb.ToString(CultureInfo.InvariantCulture) + "|" + c.MinMs.ToString(CultureInfo.InvariantCulture) + "|" + c.PaddingMs.ToString(CultureInfo.InvariantCulture);
        }

        private static string ErrorLine(EngineError error)
        {
            return EngineText.Line(error);
        }

        /// <summary>Planı pencerede gösterilecek yazıya çevirir.</summary>
        private static CutPreview Describe(CutPlan p, CutChoice c)
        {
            SilenceCutPlanner.PlanResult plan = p.Plan;
            if (plan == null) return new CutPreview { Summary = ErrorLine(p.Error) };
            if (plan.Cuts.Count == 0)
                return new CutPreview
                {
                    Summary = UiText.F("beats.nothingSilentWith", c.ThresholdDb, FormatMs(c.MinMs)),
                    Lines = plan.WarningItems.Select(EngineText.Of).ToList()
                };
            var lines = plan.Cuts.Take(12).Select(x => "  " + FormatMs(x.StartMs) + " – " + FormatMs(x.EndMs) + "  (" + FormatMs(x.LengthMs) + ")").ToList();
            if (plan.Cuts.Count > 12) lines.Add(UiText.F("beats.moreRanges", (plan.Cuts.Count - 12)));
            string where = c.Ripple ? UiText.T("beats.gapCloses") : UiText.T("beats.gapStays");
            string summary = c.Ripple
                ? UiText.F("beats.cutSummaryShortens", plan.Cuts.Count, FormatMs(plan.TotalCutMs), FormatMs(c.PaddingMs), where)
                : UiText.F("beats.cutSummaryRemoved", plan.Cuts.Count, FormatMs(plan.TotalCutMs), FormatMs(c.PaddingMs), where);
            return new CutPreview { Summary = summary, Lines = lines, CanCut = true };
        }

        // ---------------------------------------------------------------- T2b: kesmelere ses, kesmeleri vuruşa hizala

        /// <summary>Video klibi yoksa iki kesme aracı kapanır ve satırında nedeni yazar.</summary>
        internal void UpdateCutItems()
        {
            bool hasVideo = _session().Document.Tracks.Any(t => t.Kind == ProjectDocument.VideoKind && t.Clips.Count > 0);
            _sfxOnCutsItem.Enabled = _snapCutsItem.Enabled = _cutReportItem.Enabled = hasVideo;
            _cutReportItem.Text = hasVideo ? CutReportText : UiText.F("beats.needVideo", CutReportText);
            _sfxOnCutsItem.Text = hasVideo ? SfxOnCutsText : UiText.F("beats.needVideo", SfxOnCutsText);
            _snapCutsItem.Text = hasVideo ? SnapCutsText : UiText.F("beats.needVideo", SnapCutsText);
        }

        /// <summary>Seçili klipler arasından video izindekiler.</summary>
        private List<ClipItem> SelectedVideoClips(ProjectDocument doc)
        {
            var list = new List<ClipItem>();
            foreach (string id in _timeline.SelectedIds)
            {
                Track t;
                ClipItem c = doc.FindClip(id, out t);
                if (c != null && t.Kind == ProjectDocument.VideoKind) list.Add(c);
            }
            return list;
        }

        public void SfxOnCuts()
        {
            EditorSession s = _session();
            ProjectDocument doc = s.Snapshot();
            List<ClipItem> selected = SelectedVideoClips(doc);
            long? from = null, to = null;
            string scope = UiText.T("beats.scopeAll");
            if (selected.Count > 0)
            {
                from = selected.Min(c => c.StartMs);
                to = selected.Max(c => Timeline.ClipEndMs(c));
                scope = UiText.F("beats.scopeRange", Sfx.SfxDialog.Seconds(from.Value), Sfx.SfxDialog.Seconds(to.Value));
            }
            using (var dlg = new SfxOnCutsDialog(doc, scope, from, to))
            {
                if (dlg.ShowDialog(_owner) != DialogResult.OK) return;
                CommandResult r = s.Execute("placeSfxOnCuts", dlg.Args);
                if (!r.Ok) { _status(EffectListView.ErrorText(r), true); return; }
                string done = UiText.F("beats.sfxDone", dlg.Preview.Sounds, Sfx.SfxText.Name(dlg.Kind));
                List<string> notes = CutPreviewPlanner.Notes(r);
                _status(done + (notes.Count > 0 ? " " + notes[0] : ""), notes.Count > 0);
            }
        }

        /// <summary>
        /// T5-2: kesim raporu. Rapor motorundur (<see cref="CutReport"/>); yalnız önbellekteki analizler okunur (ffmpeg çalışmaz).
        /// Analiz yoksa ne yapılacağı durum çubuğunda yazar.
        /// </summary>
        public void ShowCutReport()
        {
            ProjectDocument doc = _session().Snapshot();
            var input = new AnalysisInput { Doc = doc, Media = ProjectAnalysis.AnalyzeAll(doc, false, null, CancellationToken.None, true) };
            BeatsQuery q = AnalysisReports.QueryBeats(input, null, new BeatPlacement.Filter { Every = 1 });
            if (q.Error != null || q.Selected.Count == 0) { _status(UiText.F("beats.noInfoAlign", FindBeatsText), true); return; }
            bool align;
            using (var dlg = new CutReportDialog(CutReport.Report(input, q), SeekMs))
            {
                dlg.ShowDialog(_owner);
                align = dlg.AlignRequested;
            }
            if (align) SnapCuts();
        }

        public void SnapCuts()
        {
            EditorSession s = _session();
            ProjectDocument doc = s.Snapshot();
            List<ClipItem> selected = SelectedVideoClips(doc);
            List<string> ids = selected.Count > 0 ? selected.Select(c => c.Id).ToList() : null;
            string scope = ids == null ? UiText.T("beats.scopeAll") : UiText.F("beats.scopeClips", ids.Count);
            bool analyze;
            using (var dlg = new SnapCutsDialog(doc, scope, ids))
            {
                bool ok = dlg.ShowDialog(_owner) == DialogResult.OK;
                analyze = dlg.AnalyzeRequested;
                if (ok)
                {
                    CommandResult r = s.Execute("snapCutsToBeats", dlg.Args);
                    if (!r.Ok) { _status(EffectListView.ErrorText(r), true); return; }
                    CutCommandPreview p = dlg.Preview;
                    _status(p.Skipped == 0 ? UiText.F("beats.snapDone", p.Moved, p.MaxShiftMs) : UiText.F("beats.snapDoneSkipped", p.Moved, p.MaxShiftMs, p.Skipped), false);
                }
            }
            if (analyze) FindBeatsAsync();
        }

        // ---------------------------------------------------------------- G69: vuruşlarda geçiş, darbe karesi

        public void TransitionsOnBeats()
        {
            EditorSession s = _session();
            Refresh();
            if (Grid == null) { _status(UiText.F("beats.noInfoHit", FindBeatsText), true); return; }
            long rFrom, rTo;
            bool hasRange = SelectedClipRange(out rFrom, out rTo);
            BeatGrid grid = Grid;
            Func<int, bool, int> count = (every, useRange) =>
            {
                IEnumerable<ProjectBeat> chosen = BeatPlacement.Select(grid.Beats, new BeatPlacement.Filter { Every = every });
                if (useRange && hasRange) chosen = chosen.Where(b => b.AtMs >= rFrom && b.AtMs <= rTo);
                return chosen.Count();
            };
            var transitions = TransitionLibrary.Codes.Select(code => new KeyValuePair<string, string>(code, EffectText.Name(TransitionLibrary.Resolve(code)))).ToList();
            TransitionsOnBeatsChoice choice = TransitionsDialogOverride != null ? TransitionsDialogOverride()
                : BeatDialogs.AskTransitions(_owner, transitions, hasRange, count, BeatCutLimits.MaxCuts);
            if (choice == null) return;

            var args = new JObject { ["transition"] = choice.Transition, ["every"] = choice.Every };
            if (choice.DurationMs > 0) args["durationMs"] = choice.DurationMs;
            if (choice.SelectedRangeOnly && hasRange) { args["fromMs"] = rFrom; args["toMs"] = rTo; }
            string track = SelectedVideoTrack();
            if (track != null) args["track"] = track;
            Report(s.Execute("placeTransitionsOnBeats", args), UiText.T("beats.placedOnBeats"));
        }

        /// <summary>Seçili ilk video klibinin izi (yoksa null: motor klipleri en uzun süre kaplayan video izini seçer).</summary>
        private string SelectedVideoTrack()
        {
            EditorSession s = _session();
            foreach (string id in _timeline.SelectedIds)
            {
                Track t;
                if (s.Document.FindClip(id, out t) != null && t.Kind == ProjectDocument.VideoKind) return t.Id;
            }
            return null;
        }

        /// <summary>Oynatma kafasındaki anda darbe karesi: seçili video klibi o anı kapsıyorsa o, yoksa en üstteki video klibi (motor seçer).</summary>
        public void HitFrameAtPlayhead()
        {
            RunHitFrame(null);
        }

        /// <summary>G71: "Darbe karesi…": süre, görünüm ve "Müziği kaydırma" sorulur, sonra aynı komut bu ayarlarla gönderilir.</summary>
        public void HitFrameWithSettings()
        {
            if (PlayheadMs == null) return;
            // Görünüm seçenekleri komutun şemasından gelir (motorda yeni görünüm eklenirse pencere de gösterir)
            JObject props = (JObject)CommandRegistry.All.First(c => c.Name == "hitFrame").ArgsSchema["properties"];
            var looks = ((JArray)props["look"]["enum"]).Select(t => (string)t)
                .Select(code => new KeyValuePair<string, string>(code, LookName(code))).ToList();
            HitFrameChoice choice = HitDialogOverride != null ? HitDialogOverride()
                : BeatDialogs.AskHitFrame(_owner, looks, (int)props["freezeMs"]["minimum"], (int)props["freezeMs"]["maximum"], 400);
            if (choice == null) return;
            RunHitFrame(choice);
        }

        private static string LookName(string code)
        {
            return code == "posterize" ? UiText.T("beats.lookPosterize") : code == "halftone" ? UiText.T("beats.lookHalftone") : code;
        }

        private void RunHitFrame(HitFrameChoice choice)
        {
            if (PlayheadMs == null) return;
            EditorSession s = _session();
            long at = PlayheadMs();
            var args = new JObject { ["atMs"] = at };
            if (choice != null)
            {
                args["freezeMs"] = choice.FreezeMs;
                args["look"] = choice.Look;
                if (choice.KeepTiming) args["ripple"] = false;
            }
            foreach (string id in _timeline.SelectedIds)
            {
                Track t;
                ClipItem c = s.Document.FindClip(id, out t);
                if (c != null && t.Kind == ProjectDocument.VideoKind && c.StartMs <= at && at < Timeline.ClipEndMs(c)) { args["clip"] = id; break; }
            }
            CommandResult r = s.Execute("hitFrame", args);
            if (!r.Ok) { _status(EffectListView.ErrorText(r), true); return; }
            // "yeni yazı izi açıldı" olağan bir bilgidir: durum satırı onun yüzünden kırmızı olmasın
            var notes = EngineText.Notes(r);
            _status(UiText.F("beats.hitAdded", EngineText.Of(s.History[s.History.Count - 1].SummaryText),
                (notes.Count > 0 ? UiText.F("beats.warning", notes[0]) : "")), notes.Count > 0);
        }

        public void SetPlatform(PlatformPreset preset)
        {
            EditorSession s = _session();
            var args = new JObject { ["preset"] = preset.Name, ["fit"] = _fit };
            CommandResult r = s.Execute("setPlatform", args);
            if (!r.Ok) { _status(EffectListView.ErrorText(r), true); return; }
            _status(UiText.F("beats.platformSet", EngineText.Of(preset.TitleText), s.Document.Canvas.Width, s.Document.Canvas.Height) + (r.Warnings.Count > 0 ? UiText.F("beats.platformWarning", EngineText.Warnings(r)[0]) : "")
                + UiText.F("beats.safeAreaHint", SafeAreaText), r.Warnings.Count > 0);
        }

        /// <summary>Komut sonucunu durum çubuğuna yazar: hata → kırmızı (Türkçe ileti + ipucu); başarı → özet (geçmiş satırından) + uyarı sayısı.</summary>
        private void Report(CommandResult r, string what)
        {
            if (!r.Ok) { _status(EffectListView.ErrorText(r), true); return; }
            EditorSession s = _session();
            string label = s.History.Count > 0 ? EngineText.Of(s.History[s.History.Count - 1].SummaryText) : null;
            bool noChange = r.WarningItems.Count > 0 && EngineText.IsNothingDone(r.WarningItems[0]);
            List<string> warnings = EngineText.Warnings(r);
            string head = noChange ? warnings[0] : (string.IsNullOrEmpty(label) ? UiText.T("beats.done") : string.Format(what, label)) + UiText.T("beats.singleUndoSuffix");
            int rest = noChange ? 0 : r.Warnings.Count;
            _status(head + (rest > 0 ? UiText.F("beats.warning", warnings[0]) + (rest > 1 ? UiText.F("beats.moreWarningsSuffix", rest - 1) : "") : ""), rest > 0);
        }

        private static string FormatMs(long ms)
        {
            return UiText.F("common.seconds", UiText.Number(ms / 1000.0, "0.00"));
        }
    }
}
