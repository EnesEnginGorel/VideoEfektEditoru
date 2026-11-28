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
        public const string FillText = "Klipleri tuvale doldur";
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
        private ToolStripMenuItem _safeAreaItem, _fillItem;

        public RoundButton BeatsButton { get; private set; }
        public RoundButton PlatformButton { get; private set; }
        public ContextMenuStrip BeatsMenu { get; private set; }
        public ContextMenuStrip PlatformMenu { get; private set; }
        /// <summary>Test için: iletişim kutularını kullanıcı yerine yanıtlayan kancalar (null = gerçek iletişim).</summary>
        public Func<int, bool, bool, PlaceOnBeatsChoice> PlaceDialogOverride { get; set; }
        public Func<bool> ConfirmCutOverride { get; set; }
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
            _fillItem = new ToolStripMenuItem(FillText) { CheckOnClick = true, ToolTipText = "Açıkken platform seçince klipler tuvali dolduracak şekilde oturtulur (taşan kısım kesilir)" };
            _safeAreaItem = new ToolStripMenuItem(SafeAreaText) { CheckOnClick = true, ToolTipText = "Önizlemede arayüzün örteceği bölgeleri karartır ve güvenli alanı kesik çizgiyle gösterir (dışa aktarmaya girmez)" };
            _safeAreaItem.CheckedChanged += (s, e) => { Refresh(); if (_safeAreaItem.Checked && _session().Document.Platform == null) _status("Güvenli alan için önce bir platform seçin (Reels, TikTok, Shorts, YouTube…).", true); };
            PlatformMenu.Items.Add(_fillItem);
            PlatformMenu.Items.Add(_safeAreaItem);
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
            Func<int, bool, bool, int> count = (every, strong, useRange) =>
            {
                var filter = new BeatPlacement.Filter { Every = every, MinStrength = strong ? PlaceOnBeatsChoice.StrongThreshold : 0 };
                IEnumerable<ProjectBeat> chosen = BeatPlacement.Select(grid.Beats, filter);
                if (useRange && hasRange) chosen = chosen.Where(b => b.AtMs >= rFrom && b.AtMs <= rTo);
                return chosen.Count();
            };
            PlaceOnBeatsChoice choice = PlaceDialogOverride != null ? PlaceDialogOverride(2, false, false)
                : BeatDialogs.AskPlace(_owner, fx.Effect, hasRange, count, IntentLimits.MaxPlaced);
            if (choice == null) return;

            var args = new JObject { ["preset"] = PresetOf(fx), ["every"] = choice.Every };
            if (choice.StrongOnly) args["minStrength"] = PlaceOnBeatsChoice.StrongThreshold;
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
            CommandResult r = s.Execute("alignToBeats", new JObject { ["ids"] = new JArray(ids), ["edge"] = "start" });
            Report(r, "{0}");
        }

        public void CutSilences()
        {
            EditorSession s = _session();
            EngineError error;
            SilenceCutPlanner.PlanResult plan = SilenceCutPlanner.Plan(s.Document, AnalysisAccess.Cached(s.Document), null, null,
                MyProject.Video.Analysis.SilenceDetector.DefaultThresholdDb, MyProject.Video.Analysis.SilenceDetector.DefaultMinMs, 120, CancellationToken.None, out error);
            if (plan == null)
            {
                _status(error.Message + (string.IsNullOrEmpty(error.Hint) ? "" : " (" + error.Hint + ")"), true);
                return;
            }
            if (plan.Cuts.Count == 0) { _status("Kesilecek sessiz yer yok (−35 dB altında en az 0,4 sn süren sessizlik bulunamadı).", false); return; }
            var lines = plan.Cuts.Take(12).Select(c => "  " + FormatMs(c.StartMs) + " – " + FormatMs(c.EndMs) + "  (" + FormatMs(c.LengthMs) + ")").ToList();
            if (plan.Cuts.Count > 12) lines.Add("  … ve " + (plan.Cuts.Count - 12) + " aralık daha");
            string summary = plan.Cuts.Count + " sessiz aralık kesilecek, toplam " + FormatMs(plan.TotalCutMs) + " kısalır. Konuşmanın başı/sonu yutulmasın diye her ucunda 0,12 sn pay kalır; boşluk kapanır (sonraki klipler sola kayar). Tek adımda geri alınır.";
            bool ok = ConfirmCutOverride != null ? ConfirmCutOverride() : BeatDialogs.ConfirmCut(_owner, lines, summary);
            if (!ok) return;
            CommandResult r = s.Execute("cutSilences", new JObject { ["media"] = plan.Source.Media.Id });
            Report(r, "{0}");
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
            var args = new JObject { ["preset"] = preset.Name };
            if (_fillItem.Checked) args["fit"] = "fill";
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
