using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Audio.Music;
using MyProject.Engine.Audio.Sfx;
using Newtonsoft.Json.Linq;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Beats;
using MyProject.UI.Editor.Music;

namespace EditorUiSandbox
{
    /// <summary>
    /// T5-2: "Müzik üret…" (Ses paneli) ve "Kesim raporu…" (♪ Vuruşlar menüsü). Düğmelere gerçek fare mesajı yollanır; ses çıkışı
    /// sahtedir. T52_ONLY=1 → yalnız bu bölüm.
    /// </summary>
    internal static partial class Program
    {
        private static void RunT52Tests(Media video)
        {
            Section("T52) Müzik üret, kesim raporu");
            SfxFiles.CacheDirectory = Path.Combine(_dir, "t52_cache");
            RunT52Music(video);
            RunT52Cuts(video);
            RunT52Lazy(video);
        }

        private static void RunT52Music(Media video)
        {
            var empty = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10) };
            DialogsOf(empty);
            empty.Show();
            empty.ClientSize = new Size(1280, 800);
            Pump(() => false, 300);
            empty.ShowSection(EditorForm.SectionSound);
            Pump(() => false, 200);
            Check("T52 boş projede 'Müzik üret…' açık (klip gerekmez) ve 'Ses efekti ekle…'nin altında",
                empty.MixerPanel.MusicButton.Enabled && empty.MixerPanel.MusicButton.Top >= empty.MixerPanel.SfxButton.Bottom && empty.MixerPanel.MusicButton.Text == "Müzik üret…");
            empty.Close();
            Application.DoEvents();

            TestEditorForm form = G46NewForm(video);
            MusicMemory.Clear();
            T2bClick(G98Audio(form));
            Pump(() => form.MixerPanel.Visible, 1500);
            RoundButton open = form.MixerPanel.MusicButton;
            string before = form.Session.Document.ToJson();
            MusicAuditioner audio = null;

            T2bModal<MusicDialog>(() => T2bClick(open), dlg =>
            {
                Check("T52 pencere: kesilen kontrol yok", T2bClipped(dlg).Count == 0, string.Join("; ", T2bClipped(dlg)));
                MusicChoice c = dlg.Choice;
                long min = MusicCatalog.MinDurationFor(140);
                long videoEnd = form.Session.Document.Tracks.SelectMany(t => t.Clips).Max(x => Timeline.ClipEndMs(x));
                Check("T52 varsayılanlar: phonk, 140 BPM, süre = video sonu (en az 8 ölçü)", c.Style == "phonk" && c.Bpm == 140 && c.DurationMs == Math.Max(min, videoEnd), c.Style + " " + c.Bpm + " " + c.DurationMs);
                Check("T52 bölüm şeridi: 6 bölüm, adları ve anları bestedeki gibi", dlg.SectionLabels.Count == 6 && dlg.SectionLabels[0] == "Giriş 0:00" && dlg.SectionLabels.Count(x => x.StartsWith("Drop ")) == 2, string.Join(" | ", dlg.SectionLabels));
                T2bShot(dlg, "t52_muzik_koyu.png");

                ScrubSlider bpm = T2bFind<ScrubSlider>(dlg, "musicBpm");
                T2bFind<SegmentedTabs>(dlg, "musicStyle").SelectedIndex = 1;
                Check("T52 tarz Trap: tempo aralığı motorun kataloğundan", dlg.Choice.Style == "trap" && bpm.Minimum == 110 && bpm.Maximum == 180);
                bpm.Value = 110;
                T2bFind<ScrubSlider>(dlg, "musicDuration").Value = 1;
                Check("T52 süre 8 ölçünün altına inemez (110 BPM)", dlg.Choice.Bpm == 110 && dlg.Choice.DurationMs == MusicCatalog.MinDurationFor(110), dlg.Choice.DurationMs.ToString());
                Check("T52 ton otomatik: düğme tohumun tonunu yazar", dlg.KeyText.Contains("otomatik") && dlg.KeyText.Contains(MusicCatalog.KeyName(dlg.Choice.Key)), dlg.KeyText);
                dlg.SetKey(0);
                Check("T52 ton seçilince düğme ve seçim Cm", dlg.Choice.Key == 0 && dlg.KeyText.Contains("Cm"), dlg.KeyText);

                int seed = dlg.Choice.Seed;
                T2bClick(T2bFind<RoundButton>(dlg, "musicDice"));
                Check("T52 'Başka bir tane': yeni tohum, ayarlar aynı", dlg.Choice.Seed != seed && dlg.Choice.Bpm == 110 && dlg.Choice.Key == 0);

                int outputs = FakeCount();
                RoundButton play = T2bFind<RoundButton>(dlg, "musicPlay");
                T2bClick(play);
                Check("T52 ▶ üretim arka planda: tık hemen döner, düğme ■ Durdur", dlg.Playing && play.Text == "■ Durdur", play.Text);
                Pump(() => FakeCount() > outputs && LastFake().Writes > 0, 30000);
                Check("T52 dinleme ses çıkışına yazdı", FakeCount() == outputs + 1 && LastFake().TotalWrittenFrames > 0);
                T2bClick(play);
                Pump(() => dlg.Audio.Completion.IsCompleted, 5000);
                Check("T52 ■ : ses durur", !dlg.Playing && dlg.Audio.Completion.IsCompleted && play.Text == "▶ Dinle", play.Text);
                Check("T52 dinlemek projeyi değiştirmez", form.Session.Document.ToJson() == before);

                T2bClick(play);
                Pump(() => FakeCount() > outputs + 1 && LastFake().Writes > 0, 30000);
                audio = dlg.Audio;
                T2bClick(T2bFind<RoundButton>(dlg, "musicCancel"));
            });
            Check("T52 ★ çalarken Vazgeç: pencere kapanınca ses susar, proje değişmez",
                audio != null && audio.Completion.IsCompleted && form.Session.Document.ToJson() == before);

            // Ekle: drop işaretli, TEK geri al
            MusicMemory.Clear();
            int history = form.Session.History.Count;
            MusicChoice chosen = null;
            T2bModal<MusicDialog>(() => T2bClick(open), dlg =>
            {
                T2bFind<ToggleSwitch>(dlg, "musicMarkers").Checked = true;
                chosen = dlg.Choice;
                T2bClick(T2bFind<RoundButton>(dlg, "musicAdd"));
                Pump(() => !dlg.Visible, 30000);
            });
            ProjectDocument doc = form.Session.Document;
            MusicScore score = chosen.Compose();
            List<long> drops = score.Parts.Where(p => p.Kind == "drop").Select(p => score.MsAt(p.StartBar * 4)).ToList();
            MediaRef media = doc.MediaPool.FirstOrDefault(m => m.Synth != null && m.Synth.Kind == chosen.Style && m.Synth.Seed == chosen.Seed);
            Check("T52 ★ 'Zaman çizgisine ekle': müzik klibi 0'da, tohum belgede", media != null && doc.Tracks.SelectMany(t => t.Clips).Any(c => c.Media == media.Id && c.StartMs == 0));
            Check("T52 ★ drop'larda işaret", doc.Markers.Select(m => m.AtMs).OrderBy(x => x).SequenceEqual(drops), string.Join(",", doc.Markers.Select(m => m.AtMs)) + " / " + string.Join(",", drops));
            Check("T52 ★ klip + işaretler TEK geri al adımı", form.Session.History.Count == history + 1, (form.Session.History.Count - history).ToString());
            form.Session.Undo();
            Application.DoEvents();
            Check("T52 ★ bir geri al: müzik ve işaretler gider", form.Session.Document.ToJson() == before);

            T2bModal<MusicDialog>(() => T2bClick(open), dlg =>
            {
                T2bFind<ToggleSwitch>(dlg, "musicMarkers").Checked = false;
                T2bClick(T2bFind<RoundButton>(dlg, "musicAdd"));
                Pump(() => !dlg.Visible, 30000);
            });
            Check("T52 bilerek-boz: işaret kapalıyken işaret eklenmez", form.Session.Document.Markers.Count == 0 && form.Session.Document.ToJson() != before);
            form.Session.Undo();

            T52Shots(form, open);
            form.Close();
            Application.DoEvents();
        }

        /// <summary>Açılışta gizli denetçiler kurulmaz; ilk seçimde kurulur, görünür ve seçime bağlanır.</summary>
        private static void RunT52Lazy(Media video)
        {
            TestEditorForm form = G46NewForm(video);
            Check("T52 ★ video açılınca (seçim yok) gizli denetçiler henüz kurulmadı", form.LazyInspectorCount == 0, form.LazyInspectorCount.ToString());
            string clip = form.Session.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            form.Timeline.SelectById(clip);
            Pump(() => false, 300);
            Check("T52 ★ klip seçilince yalnız katman denetçisi kurulur, görünür ve klibe bağlı",
                form.LazyInspectorCount == 1 && form.LayerInspector.Visible && form.LayerInspector.ItemId == clip && !form.Inspector.Visible);
            T2bShot(form, "t52_tembel_klip.png");
            string text = form.Session.Execute("addText", new JObject { ["text"] = "Merhaba", ["startMs"] = 0, ["durationMs"] = 2000 }).CreatedIds[0];
            form.Timeline.SelectById(text);
            Pump(() => false, 300);
            Check("T52 yazı seçilince yazı ve yazı-katmanı denetçileri kurulur; önce yazı görünür, katman denetçisi gizli",
                form.LazyInspectorCount == 3 && form.TextInspector.Visible && form.TextInspector.ItemId == text && !form.LayerInspector.Visible, form.LazyInspectorCount.ToString());
            G98Tab(form.TextTabs, 1);   // G98: yazının katman ayarları ikinci sekmede
            Pump(() => form.TextLayerVisible, 1500);
            Check("T52 ikinci sekmeye gerçek tık → yazı-katmanı denetçisi görünür", form.LazyInspectorCount == 3 && form.TextLayerInspector.ItemId == text && form.TextLayerVisible && !form.LayerInspector.Visible, form.LazyInspectorCount.ToString());
            G98Tab(form.TextTabs, 0);
            Pump(() => form.TextInspector.Visible, 1500);
            T2bShot(form, "t52_tembel_yazi.png");

            clip = form.Session.Execute("splitAt", new JObject { ["id"] = clip, ["atMs"] = 2000 }).CreatedIds[0];
            string first = form.Session.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.OrderBy(c => c.StartMs).First().Id;
            form.Session.Execute("addTransition", new JObject { ["fromClip"] = first, ["toClip"] = clip, ["transition"] = "circle", ["durationMs"] = 600 });
            string tr = form.Session.Document.Tracks.SelectMany(t => t.Transitions).First().Id;
            form.Timeline.SelectById(tr);
            Pump(() => false, 300);
            Check("T52 ★ geçiş seçilince geçiş denetçisi GERÇEKTEN görünür (kurucusu kendini gizler)",
                form.TransitionInspectorBound == tr && form.TransitionInspectorForTest.Visible && !form.TextInspector.Visible && !form.Inspector.Visible, form.TransitionInspectorBound ?? "(görünmüyor)");
            form.Close();
            Application.DoEvents();
        }

        private static void RunT52Cuts(Media video)
        {
            TestEditorForm form = G46NewForm(video);
            string clip = form.Session.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            foreach (int at in new[] { 900, 2100, 3050 })
                clip = form.Session.Execute("splitAt", new JObject { ["id"] = clip, ["atMs"] = at }).CreatedIds[0];
            CommandResult music = form.Session.Execute("addMusic", new JObject { ["style"] = "phonk", ["bpm"] = 120, ["seed"] = 5, ["durationMs"] = 16000 });
            Application.DoEvents();
            Check("T52 ön koşul: 4 klip ve kodla müzik", music.Ok && form.Session.Document.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).Sum(t => t.Clips.Count) == 4);
            string before = form.Session.Document.ToJson();

            // 120 BPM: vuruşlar 500 ms'de bir → 900: 100 ms erken · 2100: 100 ms geç · 3050: 50 ms geç
            T2bModal<CutReportDialog>(() => T2bMenu(form, BeatsToolbar.CutReportText), dlg =>
            {
                Check("T52 ★ rapor: 3 satır, işaretli sapma motordan", dlg.Rows.Count == 3 && dlg.Rows[0].Contains("100 ms erken") && dlg.Rows[1].Contains("100 ms geç") && dlg.Rows[2].Contains("50 ms geç"), string.Join(" / ", dlg.Rows));
                Check("T52 özet: 3 kesmenin 1'i vuruşta (%33), ortanca 100 ms", dlg.SummaryText.Contains("3 kesmenin 1 tanesi") && dlg.SummaryText.Contains("%33") && dlg.SummaryText.Contains("100 ms"), dlg.SummaryText);
                Check("T52 rapor penceresinde kesilen kontrol yok", T2bClipped(dlg).Count == 0, string.Join("; ", T2bClipped(dlg)));
                ListBox list = T2bFind<ListBox>(dlg, "cutReportRows");
                G64Click(list, UiTheme.Space4, list.ItemHeight * 1 + list.ItemHeight / 2);
                Pump(() => form.Transport.PlayheadMs >= 2000, 3000);
                Check("T52 ★ satıra tık: kafa o kesmede (2,1 sn)", Math.Abs(form.Transport.PlayheadMs - 2100) <= 34, form.Transport.PlayheadMs.ToString());
                T2bShot(dlg, "t52_rapor_koyu.png");
            });
            Check("T52 rapor projeyi değiştirmez", form.Session.Document.ToJson() == before);

            bool snapSeen = false;
            T2bModal<CutReportDialog>(() => T2bMenu(form, BeatsToolbar.CutReportText), dlg =>
            {
                var next = new System.Windows.Forms.Timer { Interval = 300 };
                next.Tick += (s, e) =>
                {
                    SnapCutsDialog snap = Application.OpenForms.OfType<SnapCutsDialog>().FirstOrDefault(f => f.Visible);
                    if (snap == null) return;
                    next.Stop();
                    next.Dispose();
                    snapSeen = true;
                    snap.DialogResult = DialogResult.Cancel;
                };
                next.Start();
                T2bClick(T2bFind<RoundButton>(dlg, "cutReportAlign"));
            });
            Pump(() => snapSeen, 5000);
            Check("T52 ★ 'Kesmeleri vuruşa hizala…' var olan pencereyi açar", snapSeen);

            try
            {
                foreach (var pass in new[] { new { Lang = UiLanguage.Turkish, Theme = ThemeKind.Light, File = "t52_rapor_acik.png" },
                    new { Lang = UiLanguage.English, Theme = ThemeKind.Dark, File = "t52_rapor_en_koyu.png" }, new { Lang = UiLanguage.English, Theme = ThemeKind.Light, File = "t52_rapor_en_acik.png" } })
                {
                    UiText.SetLanguage(pass.Lang);
                    UiTheme.SetTheme(pass.Theme);
                    // İngilizce menü yazısı ancak yeni editörde oluşur: pencere doğrudan açılır
                    var input = new MyProject.Engine.Analysis.AnalysisInput { Doc = form.Session.Snapshot() };
                    input.Media = MyProject.Engine.Analysis.ProjectAnalysis.AnalyzeAll(input.Doc, false, null, System.Threading.CancellationToken.None, true);
                    var q = MyProject.Engine.Analysis.AnalysisReports.QueryBeats(input, null, new MyProject.Engine.Analysis.BeatPlacement.Filter { Every = 1 });
                    using (var dlg = new CutReportDialog(MyProject.Engine.Analysis.CutReport.Report(input, q), null))
                    {
                        dlg.Show(form);
                        T2bShot(dlg, pass.File);
                        if (pass.Lang == UiLanguage.English)
                            Check("T52 İngilizce rapor: kesilen kontrol yok", T2bClipped(dlg).Count == 0 && dlg.SummaryText.Contains("cuts are on the beat"), dlg.SummaryText);
                        dlg.Close();
                    }
                }
            }
            finally
            {
                UiText.SetLanguage(UiLanguage.Turkish);
                UiTheme.SetTheme(ThemeKind.Dark);
            }
            form.Close();
            Application.DoEvents();
        }

        /// <summary>Açık tema + İngilizce (koyu + açık) görüntüleri.</summary>
        private static void T52Shots(TestEditorForm form, RoundButton open)
        {
            try
            {
                UiTheme.SetTheme(ThemeKind.Light);
                T2bModal<MusicDialog>(() => T2bClick(open), dlg => T2bShot(dlg, "t52_muzik_acik.png"));
                UiText.SetLanguage(UiLanguage.English);
                foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
                {
                    UiTheme.SetTheme(theme);
                    T2bModal<MusicDialog>(() => T2bClick(open), dlg =>
                    {
                        T2bShot(dlg, "t52_muzik_en_" + (theme == ThemeKind.Dark ? "koyu" : "acik") + ".png");
                        Check("T52 İngilizce: kesilen kontrol yok, bölüm adları İngilizce", T2bClipped(dlg).Count == 0 && dlg.SectionLabels[0] == "Intro 0:00");
                    });
                }
            }
            finally
            {
                UiText.SetLanguage(UiLanguage.Turkish);
                UiTheme.SetTheme(ThemeKind.Dark);
            }
        }
    }
}
