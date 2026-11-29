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
    /// G46: üst araç şeridindeki "♪ Vuruşlar ▾" ve "Platform ▾" düğmeleri ve menüleri. İŞ MANTIĞI YOK: her eylem bir EditorSession komutu
    /// (placeOnBeats, alignToBeats, cutSilences, setPlatform) ya da bir Engine planıdır; burası seçimi toplar, komutu gönderir, sonucu durum çubuğuna yazar.
    /// Vuruş analizi arka planda çalışır (arayüz kilitlenmez); analiz bitince cetvelde vuruş çizgileri belirir.
    /// </summary>
    public sealed class BeatsToolbar
    {
        public const string FindBeatsText = "Vuruşları bul";
        public const string PlaceText = "Seçili efekti her vuruşa koy…";
        public const string AlignText = "Seçili klipleri vuruşa hizala";
        public const string CutText = "Sessiz yerleri kes…";
        public const string SafeAreaText = "Güvenli alanı göster";
        // G72: platform seçince klipler tuvale nasıl otursun (setPlatform fit = none | fill | fit); biri seçilidir
        public const string FitHeaderText = "Platform seçince klipler:";
        public const string KeepText = "Dokunma";
        public const string FillText = "Doldur (taşan kırpılır)";
        public const string FitText = "Sığdır (kenarda boşluk)";
        public const string TransitionsText = "Vuruşlarda geçiş…";   // G69
        public const string HitText = "Darbe karesi (kafada)";       // G69
        public const string HitSettingsText = "Darbe karesi…";       // G71: ayarlı (süre, görünüm, müziği kaydırma)

        private readonly Form _owner;
        private readonly Func<EditorSession> _session;
        private readonly TimelineView _timeline;
        private readonly PreviewView _preview;
        private readonly Action<string, bool> _status;
        private readonly Action<int> _progress;      // 0–100 görünür, -1 gizle
        private readonly BeatGridCache _cache = new BeatGridCache();
        private CancellationTokenSource _cts;
        private bool _busy;
        private ToolStripMenuItem _safeAreaItem;
        private readonly Dictionary<string, ToolStripMenuItem> _fitItems = new Dictionary<string, ToolStripMenuItem>(StringComparer.Ordinal);
        private string _fit = "none";

        public RoundButton BeatsButton { get; private set; }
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
        public bool Busy { get { return _busy; } }
        public bool SafeAreaVisible { get { return _safeAreaItem != null && _safeAreaItem.Checked; } }
        public BeatGrid Grid { get; private set; }

        public BeatsToolbar(Form owner, Func<EditorSession> session, TimelineView timeline, PreviewView preview, Action<string, bool> status, Action<int> progress)
        {
            _owner = owner;
            _session = session;
            _timeline = timeline;
            _preview = preview;
            _status = status;
            _progress = progress;

            BeatsButton = new RoundButton { Text = "♪ Vuruşlar ▾", Kind = ButtonKind.Secondary, AccessibleName = "Vuruşlar menüsü" };
            PlatformButton = new RoundButton { Text = "Platform ▾", Kind = ButtonKind.Secondary, AccessibleName = "Platform menüsü" };
            BeatsMenu = new ContextMenuStrip();
            PlatformMenu = new ContextMenuStrip();
            ThemeToolStripRenderer.Style(BeatsMenu);
            ThemeToolStripRenderer.Style(PlatformMenu);
            PlatformMenu.ShowCheckMargin = true;   // G72: temalı menü kenar sütununu kapatır; seçili oturtma ve güvenli alan işareti görünsün
            BuildBeatsMenu();
            BuildPlatformMenu();
            BeatsButton.Click += (s, e) => BeatsMenu.Show(BeatsButton, new System.Drawing.Point(0, BeatsButton.Height));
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
            AddItem(BeatsMenu, HitText, HitFrameAtPlayhead);
            AddItem(BeatsMenu, HitSettingsText, HitFrameWithSettings);
        }

        private void BuildPlatformMenu()
        {
            foreach (PlatformPreset p in PlatformTable.All)
            {
                PlatformPreset preset = p;
                AddItem(PlatformMenu, preset.Title + " (" + preset.Aspect + ")", () => SetPlatform(preset));
            }
            PlatformMenu.Items.Add(new ToolStripSeparator());
            PlatformMenu.Items.Add(new ToolStripMenuItem(FitHeaderText) { Enabled = false });
            AddFitItem("none", KeepText, "Platform seçince yalnız tuval değişir; kliplerin ölçeği ve yeri aynı kalır");
            AddFitItem("fill", FillText, "Klipler tuvali tamamen kaplayacak kadar büyütülür; taşan kenarlar görünmez");
            AddFitItem("fit", FitText, "Klibin tamamı görünecek şekilde sığdırılır; oranı farklıysa kenarlarda boşluk kalır");
            PlatformMenu.Items.Add(new ToolStripSeparator());
            _safeAreaItem = new ToolStripMenuItem(SafeAreaText) { CheckOnClick = true, ToolTipText = "Önizlemede arayüzün örteceği bölgeleri karartır ve güvenli alanı kesik çizgiyle gösterir (dışa aktarmaya girmez)" };
            _safeAreaItem.CheckedChanged += (s, e) => { Refresh(); if (_safeAreaItem.Checked && _session().Document.Platform == null) _status("Güvenli alan için önce bir platform seçin (Reels, TikTok, Shorts, YouTube…).", true); };
            PlatformMenu.Items.Add(_safeAreaItem);
        }

        /// <summary>Üç oturtma seçeneğinden biri: seçilince yalnız o işaretli kalır (radyo davranışı); komut platform seçilince gider.</summary>
        private void AddFitItem(string mode, string text, string tip)
        {
            var item = new ToolStripMenuItem(text) { Checked = mode == _fit, ToolTipText = tip };
            item.Click += (s, e) =>
            {
                _fit = mode;
                foreach (KeyValuePair<string, ToolStripMenuItem> other in _fitItems) other.Value.Checked = other.Key == mode;
                _status("Platform seçince klipler: " + text + ". Uygulamak için Platform ▾ menüsünden platformu seçin.", false);
            };
            _fitItems[mode] = item;
            PlatformMenu.Items.Add(item);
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
            _preview.SafeArea = SafeAreaVisible && p != null ? p.SafeRect : null;
        }

        public void SetEnabled(bool enabled)
        {
            BeatsButton.Enabled = enabled;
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
            if (_busy) { _status("Vuruş analizi zaten sürüyor.", false); return; }
            ProjectDocument doc = _session().Snapshot();
            int total = doc.MediaPool.Count(m => m.Kind == MediaRef.VideoKind || m.Kind == MediaRef.AudioKind);
            if (total == 0) { _status("Önce projeye bir video ya da müzik ekleyin; vuruşlar onun sesinden bulunur.", true); return; }
            _busy = true;
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;
            int done = 0;
            _progress(0);
            _status("Vuruşlar aranıyor…", false);
            try
            {
                List<AnalyzedMedia> result = await Task.Run(() => ProjectAnalysis.AnalyzeAll(doc, false, msg =>
                {
                    int n = Interlocked.Increment(ref done);
                    if (!_owner.IsDisposed) _owner.BeginInvoke((Action)(() => { _status(msg, false); _progress(Math.Min(95, 100 * (n - 1) / Math.Max(1, total))); }));
                }, ct), ct);
                if (_owner.IsDisposed) return;
                _cache.Invalidate();
                Refresh();
                _status(SummaryText(result), false);
            }
            catch (OperationCanceledException)
            {
                if (!_owner.IsDisposed) _status("Vuruş analizi iptal edildi; proje değişmedi.", false);
            }
            catch (Exception ex)
            {
                if (!_owner.IsDisposed) _status("Vuruşlar bulunamadı: " + ex.Message, true);
            }
            finally
            {
                _busy = false;
                if (_cts != null) { _cts.Dispose(); _cts = null; }
                if (!_owner.IsDisposed) _progress(-1);
            }
        }

        private string SummaryText(List<AnalyzedMedia> result)
        {
            if (Grid == null)
            {
                string errs = string.Join(" ", result.Where(a => a.Error != null).Select(a => a.Error));
                return "Ses analiz edildi ama zaman çizgisinde vuruş bulunamadı (ses izi yok ya da vuruşsuz)." + (errs.Length > 0 ? " " + errs : "");
            }
            string conf = Grid.Confidence.ToString("0.00", CultureInfo.InvariantCulture);
            return "♪ " + Grid.Bpm.ToString("0", CultureInfo.InvariantCulture) + " BPM, güven " + conf + " — " + Grid.Beats.Count + " vuruş cetvelde çizildi"
                + (Grid.Confidence < MyProject.Video.Analysis.AudioAnalyzer.LowConfidence ? " (güven düşük: vuruşlar tahmindir)." : ".");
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
            if (fx == null) { _status("Önce zaman çizgisinde ya da listede bir efekt seçin; o efekt her vuruşa kopyalanır.", true); return; }
            Refresh();
            if (Grid == null) { _status("Henüz vuruş bilgisi yok: önce ♪ Vuruşlar → " + FindBeatsText + ".", true); return; }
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
            Report(r, "{0} vuruşlara kondu");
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
            if (ids.Count == 0) { _status("Hizalamak için zaman çizgisinde klip, yazı ya da efekt seçin.", true); return; }
            Refresh();
            if (Grid == null) { _status("Henüz vuruş bilgisi yok: önce ♪ Vuruşlar → " + FindBeatsText + ".", true); return; }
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
                if (first.Plan.Cuts.Count == 0) { _status("Kesilecek sessiz yer yok (−35 dB altında en az 0,4 sn süren sessizlik bulunamadı).", false); return; }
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
            return error.Message + (string.IsNullOrEmpty(error.Hint) ? "" : " (" + error.Hint + ")");
        }

        /// <summary>Planı pencerede gösterilecek yazıya çevirir.</summary>
        private static CutPreview Describe(CutPlan p, CutChoice c)
        {
            SilenceCutPlanner.PlanResult plan = p.Plan;
            if (plan == null) return new CutPreview { Summary = ErrorLine(p.Error) };
            if (plan.Cuts.Count == 0)
                return new CutPreview
                {
                    Summary = "Bu ayarlarla kesilecek sessiz yer yok (eşik " + c.ThresholdDb + " dB, en az " + FormatMs(c.MinMs) + "). Eşiği büyütün ya da süreyi kısaltın.",
                    Lines = plan.Warnings.ToList()
                };
            var lines = plan.Cuts.Take(12).Select(x => "  " + FormatMs(x.StartMs) + " – " + FormatMs(x.EndMs) + "  (" + FormatMs(x.LengthMs) + ")").ToList();
            if (plan.Cuts.Count > 12) lines.Add("  … ve " + (plan.Cuts.Count - 12) + " aralık daha");
            string summary = plan.Cuts.Count + " sessiz aralık kesilecek, toplam " + FormatMs(plan.TotalCutMs) + (c.Ripple ? " kısalır" : " atılır")
                + ". Her ucunda " + FormatMs(c.PaddingMs) + " pay kalır; "
                + (c.Ripple ? "boşluk kapanır (sonraki klipler sola kayar)" : "yerinde boşluk kalır (sonraki klipler kaymaz)") + ". Tek adımda geri alınır.";
            return new CutPreview { Summary = summary, Lines = lines, CanCut = true };
        }

        // ---------------------------------------------------------------- G69: vuruşlarda geçiş, darbe karesi

        public void TransitionsOnBeats()
        {
            EditorSession s = _session();
            Refresh();
            if (Grid == null) { _status("Henüz vuruş bilgisi yok: önce ♪ Vuruşlar → " + FindBeatsText + ".", true); return; }
            long rFrom, rTo;
            bool hasRange = SelectedClipRange(out rFrom, out rTo);
            BeatGrid grid = Grid;
            Func<int, bool, int> count = (every, useRange) =>
            {
                IEnumerable<ProjectBeat> chosen = BeatPlacement.Select(grid.Beats, new BeatPlacement.Filter { Every = every });
                if (useRange && hasRange) chosen = chosen.Where(b => b.AtMs >= rFrom && b.AtMs <= rTo);
                return chosen.Count();
            };
            var transitions = TransitionLibrary.Codes.Select(code => new KeyValuePair<string, string>(code, TransitionLibrary.Resolve(code).Meta.Name)).ToList();
            TransitionsOnBeatsChoice choice = TransitionsDialogOverride != null ? TransitionsDialogOverride()
                : BeatDialogs.AskTransitions(_owner, transitions, hasRange, count, BeatCutLimits.MaxCuts);
            if (choice == null) return;

            var args = new JObject { ["transition"] = choice.Transition, ["every"] = choice.Every };
            if (choice.DurationMs > 0) args["durationMs"] = choice.DurationMs;
            if (choice.SelectedRangeOnly && hasRange) { args["fromMs"] = rFrom; args["toMs"] = rTo; }
            string track = SelectedVideoTrack();
            if (track != null) args["track"] = track;
            Report(s.Execute("placeTransitionsOnBeats", args), "{0} vuruşlara kondu");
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
            return code == "posterize" ? "Renk bantları" : code == "halftone" ? "Gazete noktaları" : code;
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
            var notes = r.Warnings.Where(w => !w.StartsWith("Yeni iz oluşturuldu", StringComparison.Ordinal)).ToList();
            _status(s.History[s.History.Count - 1].Summary + " eklendi (yazıyı ve efektleri seçip değiştirebilirsiniz) — tek geri al adımı (Ctrl+Z)."
                + (notes.Count > 0 ? " Uyarı: " + notes[0] : ""), notes.Count > 0);
        }

        public void SetPlatform(PlatformPreset preset)
        {
            EditorSession s = _session();
            var args = new JObject { ["preset"] = preset.Name, ["fit"] = _fit };
            CommandResult r = s.Execute("setPlatform", args);
            if (!r.Ok) { _status(EffectListView.ErrorText(r), true); return; }
            _status(preset.Title + ": tuval " + s.Document.Canvas.Width + "×" + s.Document.Canvas.Height + (r.Warnings.Count > 0 ? ". Uyarı: " + r.Warnings[0] : "")
                + ". Güvenli alan için Platform ▾ → " + SafeAreaText + ".", r.Warnings.Count > 0);
        }

        /// <summary>Komut sonucunu durum çubuğuna yazar: hata → kırmızı (Türkçe ileti + ipucu); başarı → özet (geçmiş satırından) + uyarı sayısı.</summary>
        private void Report(CommandResult r, string what)
        {
            if (!r.Ok) { _status(EffectListView.ErrorText(r), true); return; }
            EditorSession s = _session();
            string label = s.History.Count > 0 ? s.History[s.History.Count - 1].Summary : null;
            bool noChange = r.Warnings.Count > 0 && (r.Warnings[0].StartsWith("Seçilen vuruş yok") || r.Warnings[0].StartsWith("Kesilecek") || r.Warnings[0].StartsWith("Hiçbir öğe"));
            string head = noChange ? r.Warnings[0] : (string.IsNullOrEmpty(label) ? "Tamamlandı" : string.Format(what, label)) + " — tek geri al adımı (Ctrl+Z).";
            int rest = noChange ? 0 : r.Warnings.Count;
            _status(head + (rest > 0 ? " Uyarı: " + r.Warnings[0] + (rest > 1 ? " [+" + (rest - 1) + " uyarı daha]" : "") : ""), rest > 0);
        }

        private static string FormatMs(long ms)
        {
            return (ms / 1000.0).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',') + " sn";
        }
    }
}
