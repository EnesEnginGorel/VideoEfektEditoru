using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Audio.Sfx;
using Newtonsoft.Json.Linq;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Beats;
using MyProject.UI.Editor.Sfx;

namespace EditorUiSandbox
{
    /// <summary>
    /// T2b: "Ses efekti ekle…" (Ses paneli), "Kesmelere ses koy…" ve "Kesmeleri vuruşa hizala…" (♪ Vuruşlar menüsü).
    /// Düğmelere gerçek fare mesajı yollanır; ses çıkışı sahtedir (hoparlörden ses çıkmaz). T2B_ONLY=1 → yalnız bu bölüm.
    /// </summary>
    internal static partial class Program
    {
        private static T T2bFind<T>(Control root, string name) where T : Control
        {
            return G83All(root).OfType<T>().First(c => c.Name == name);
        }

        private static void T2bClick(Control c) { G64Click(c, c.Width / 2, c.Height / 2); }

        /// <summary>Modal pencere açan düğmeye tıklar; pencere görününce act çalışır (pencereyi o kapatmalıdır).</summary>
        private static bool T2bModal<T>(Action open, Action<T> act) where T : Form
        {
            bool seen = false;
            Exception failure = null;
            using (var timer = new System.Windows.Forms.Timer { Interval = 200 })
            {
                timer.Tick += (s, e) =>
                {
                    T dlg = Application.OpenForms.OfType<T>().FirstOrDefault(f => f.Visible);
                    if (dlg == null) return;
                    timer.Stop();
                    seen = true;
                    try { act(dlg); }
                    catch (Exception ex) { failure = ex; }
                    finally { if (!dlg.IsDisposed && dlg.Visible && dlg.DialogResult == DialogResult.None) dlg.DialogResult = DialogResult.Cancel; }
                };
                timer.Start();
                open();
            }
            if (failure != null) throw new InvalidOperationException("pencere adımı", failure);
            return seen;
        }

        private static void T2bShot(Form form, string file)
        {
            Application.DoEvents();
            string png = Path.Combine(_dir, file);
            using (var bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            }
            Console.WriteLine("   PNG: " + png);
        }

        private static List<string> T2bClipped(Form form)
        {
            return G83All(form).Where(c => c.Visible && c.Parent != null && !c.Parent.ClientRectangle.Contains(c.Bounds))
                .Select(c => c.GetType().Name + " " + c.Name + " " + c.Bounds).ToList();
        }

        private static int T2bClipCount(EditorForm form) { return form.Session.Document.Tracks.Sum(t => t.Clips.Count); }

        private static void RunT2bTests(Media video)
        {
            Section("T2b) Ses efekti ekle, kesmelere ses, kesmeleri vuruşa hizala");
            SfxFiles.CacheDirectory = Path.Combine(_dir, "t2b_sfx");
            RunT2bSfx(video);
            RunT2bCuts(video);
        }

        private static void T2bWaitPreview(CutDialog dlg) { Pump(() => !dlg.Computing, 20000); Pump(() => false, 100); }

        /// <summary>♪ Vuruşlar menüsünü açıp satıra tıklar (modal pencere satırdan açılır).</summary>
        private static void T2bMenu(TestEditorForm form, string text)
        {
            if (!G46Menu(form.Beats, text)) Check("T2b menü açıldı (" + text + ")", false);
        }

        private static string T2bSummary(Form dlg) { return T2bFind<Label>(dlg, "cutSummary").Text; }

        private static void RunT2bCuts(Media video)
        {
            // Boş projede iki satır kapalı ve nedeni yazıyor
            var empty = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(empty);
            empty.Show();
            Pump(() => false, 300);
            empty.Beats.BeatsMenu.Show(empty, 0, 0);   // G98: menü görünmüyor, durumu Vuruş kartlarına ve aramaya kaynaktır
            Pump(() => empty.Beats.BeatsMenu.Visible, 1500);
            List<ToolStripItem> items = empty.Beats.BeatsMenu.Items.Cast<ToolStripItem>().Where(i => i.Name == "beatsSfxOnCuts" || i.Name == "beatsSnapCuts").ToList();
            Check("T2b ★ boş proje: kesme araçları kapalı ve satırda neden yazıyor",
                items.Count == 2 && items.All(i => !i.Enabled && i.Text.EndsWith("(önce video ekleyin)")), string.Join(" / ", items.Select(i => i.Text)));
            empty.Beats.BeatsMenu.Close();
            empty.Close();
            Application.DoEvents();

            TestEditorForm form = G46NewForm(video);
            SfxMemory.Clear();

            // Tek klip: kesme yok
            T2bModal<SfxOnCutsDialog>(() => T2bMenu(form, BeatsToolbar.SfxOnCutsText), dlg =>
            {
                T2bWaitPreview(dlg);
                Check("T2b ★ tek klip (kesme yok): 'ses konacak kesme yok', onay kapalı",
                    T2bSummary(dlg) == "Bu seçimde ses konacak kesme yok." && !T2bFind<RoundButton>(dlg, "cutOk").Enabled, T2bSummary(dlg));
            });

            // Üç kesme: 0,9 / 2,1 / 3,05 sn
            string clip = form.Session.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            foreach (int at in new[] { 900, 2100, 3050 })
                clip = form.Session.Execute("splitAt", new JObject { ["id"] = clip, ["atMs"] = at }).CreatedIds[0];
            Application.DoEvents();
            Check("T2b ön koşul: 4 video klibi", T2bClipCount(form) == 4);

            T2bModal<SnapCutsDialog>(() => T2bMenu(form, BeatsToolbar.SnapCutsText), dlg =>
            {
                T2bWaitPreview(dlg);
                Check("T2b ★ analiz yok: pencere söylüyor, 'Hizala' kapalı, 'Müziği analiz et' görünür",
                    dlg.Preview.NeedsAnalysis && !T2bFind<RoundButton>(dlg, "cutOk").Enabled && T2bFind<RoundButton>(dlg, "cutAnalyze").Visible && T2bSummary(dlg).Length > 20, T2bSummary(dlg));
                T2bShot(dlg, "t2b_hizala_analiz_yok.png");
            });

            // Kesmelere ses koy
            string before = form.Session.Document.ToJson();
            int clips = T2bClipCount(form);
            T2bModal<SfxOnCutsDialog>(() => T2bMenu(form, BeatsToolbar.SfxOnCutsText), dlg =>
            {
                T2bWaitPreview(dlg);
                Check("T2b kesmelere ses: özet '3 kesmeye Whoosh eklenecek', kapsam tüm proje, proje değişmedi",
                    T2bSummary(dlg) == "3 kesmeye Whoosh eklenecek." && G83All(dlg).OfType<Label>().Any(l => l.Text == "Kapsam: tüm proje.")
                    && form.Session.Document.ToJson() == before, T2bSummary(dlg));
                Check("T2b kesmelere ses penceresinde kesilen kontrol yok", T2bClipped(dlg).Count == 0, string.Join("; ", T2bClipped(dlg)));
                T2bShot(dlg, "t2b_kesme_ses_dark.png");
                SegmentedTabs every = T2bFind<SegmentedTabs>(dlg, "cutEvery");
                Rectangle pill = every.PillRect(1);
                G64Click(every, pill.Left + pill.Width / 2, pill.Top + pill.Height / 2);
                T2bWaitPreview(dlg);
                Check("T2b 'Her 2. kesme' → özet yeniden hesaplanır (2 ses)", dlg.Preview.Sounds == 2, T2bSummary(dlg));
                pill = every.PillRect(0);
                G64Click(every, pill.Left + pill.Width / 2, pill.Top + pill.Height / 2);
                T2bWaitPreview(dlg);
                T2bClick(T2bFind<RoundButton>(dlg, "cutOk"));
            });
            Pump(() => false, 200);
            Check("T2b kesmelere ses uygulandı: 3 ses klibi", T2bClipCount(form) == clips + 3, T2bClipCount(form) + " klip; " + form.StatusText);
            Check("T2b durum satırı: '3 kesmeye Whoosh eklendi'", form.StatusText.StartsWith("3 kesmeye Whoosh eklendi"), form.StatusText);
            form.Session.Undo();
            Check("T2b ★ kesmelere ses tek geri al adımı", T2bClipCount(form) == clips && form.Session.Document.ToJson() == before);

            // Seçim varken: aralık ve kimlikler
            List<ClipItem> ordered = form.Session.Document.Tracks.SelectMany(t => t.Clips).OrderBy(c => c.StartMs).ToList();
            form.Timeline.SelectById(ordered[1].Id);
            Pump(() => false, 200);
            T2bModal<SfxOnCutsDialog>(() => T2bMenu(form, BeatsToolbar.SfxOnCutsText), dlg =>
            {
                T2bWaitPreview(dlg);
                Check("T2b seçim varken: kapsam seçili klibin aralığı (iki ucundaki kesme = 2 ses)",
                    dlg.Preview.Sounds == 2 && G83All(dlg).OfType<Label>().Any(l => l.Text.StartsWith("Kapsam: seçili kliplerin aralığı")), T2bSummary(dlg));
            });

            // Vuruşlar: 120 BPM tık izi (vuruşlar 0,3 + 0,5·n sn) → 0,9 ve 2,1 sn'ye yakın vuruş 0,8 ve 2,3: varsayılan 120 ms
            string wav = Path.Combine(_dir, "t2b_tik.wav");
            G46Wav(wav, G46Clicks(120, 4));
            G46AddAudio(form, wav, 4000);
            form.Beats.FindBeatsAsync();
            Pump(() => !form.Beats.Busy, 30000);
            Pump(() => false, 200);
            form.Timeline.ClearSelection();
            before = form.Session.Document.ToJson();
            int history = form.Session.History.Count;
            T2bModal<SnapCutsDialog>(() => T2bMenu(form, BeatsToolbar.SnapCutsText), dlg =>
            {
                T2bWaitPreview(dlg);
                CutCommandPreview narrow = dlg.Preview;
                Console.WriteLine("   120 ms: " + T2bSummary(dlg));
                ScrubSlider shift = T2bFind<ScrubSlider>(dlg, "cutShift");
                Check("T2b hizalama: varsayılan 120 ms, sınır motor şemasından, proje değişmedi",
                    shift.Value == SnapCutsDialog.DefaultMaxShiftMs && shift.Maximum == 5000 && form.Session.Document.ToJson() == before);
                // G86: atlanan kesme motorun uyarı METNİNDEN sayılıyor ("yerinde kaldı"); motor metni değişirse burası KALIR
                Check("G86 atlanan kesmeler sayılıyor (motorun uyarı metni): kayan + atlanan = kesme sayısı",
                    narrow.Skipped == 2 && narrow.Moved + narrow.Skipped == narrow.Cuts, narrow.Moved + " kayan, " + narrow.Skipped + " atlanan, " + narrow.Cuts + " kesme");
                shift.Value = 390;
                G64Key(shift, 0x27);   // → bir adım (400) ve onay
                T2bWaitPreview(dlg);
                Check("T2b kaydırma sınırı büyüyünce özet yeniden hesaplanır (3 kesmenin 3'ü kayar)",
                    dlg.Preview.Cuts == 3 && dlg.Preview.Moved == 3 && dlg.Preview.Moved >= narrow.Moved && dlg.Preview.MaxShiftMs > 0 && dlg.Preview.MaxShiftMs <= 400,
                    T2bSummary(dlg));
                Check("T2b hizalama penceresinde kesilen kontrol yok", T2bClipped(dlg).Count == 0, string.Join("; ", T2bClipped(dlg)));
                T2bShot(dlg, "t2b_hizala_dark.png");
                T2bClick(T2bFind<RoundButton>(dlg, "cutOk"));
            });
            Pump(() => false, 200);
            Check("T2b hizalama uygulandı, durum satırı söylüyor", form.Session.Document.ToJson() != before && form.StatusText.Contains("kesme vuruşa hizalandı"), form.StatusText);
            form.Session.Undo();
            Check("T2b ★ hizalama tek geri al adımı", form.Session.Document.ToJson() == before);

            // Açık tema görüntüleri + menü
            UiTheme.SetTheme(ThemeKind.Light);
            T2bModal<SfxOnCutsDialog>(() => T2bMenu(form, BeatsToolbar.SfxOnCutsText), dlg => { T2bWaitPreview(dlg); T2bShot(dlg, "t2b_kesme_ses_light.png"); });
            T2bModal<SnapCutsDialog>(() => T2bMenu(form, BeatsToolbar.SnapCutsText), dlg => { T2bWaitPreview(dlg); T2bShot(dlg, "t2b_hizala_light.png"); });
            foreach (ThemeKind kind in new[] { ThemeKind.Light, ThemeKind.Dark })
            {
                UiTheme.SetTheme(kind);
                form.Beats.BeatsMenu.Show(form, 0, 0);
                ContextMenuStrip menu = form.Beats.BeatsMenu;
                Pump(() => menu.Visible, 1500);
                Pump(() => false, 200);
                using (var bmp = new Bitmap(menu.Width, menu.Height))
                {
                    menu.DrawToBitmap(bmp, new Rectangle(0, 0, menu.Width, menu.Height));
                    bmp.Save(Path.Combine(_dir, "t2b_menu_" + kind.ToString().ToLowerInvariant() + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
                menu.Close();
            }
            UiTheme.SetTheme(ThemeKind.Dark);

            // Kilitli video izi: kapsamsız hizalama o izi atlar ve söyler
            string track = form.Session.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Id;
            form.Session.Execute("setTrack", new JObject { ["id"] = track, ["locked"] = true });
            Application.DoEvents();
            T2bModal<SnapCutsDialog>(() => T2bMenu(form, BeatsToolbar.SnapCutsText), dlg =>
            {
                T2bWaitPreview(dlg);
                Check("T2b kilitli iz: kesme sayılmaz, uyarı pencerede, onay kapalı",
                    dlg.Preview.Cuts == 0 && !T2bFind<RoundButton>(dlg, "cutOk").Enabled && T2bFind<Label>(dlg, "cutWarnings").Text.Contains("kilitli"),
                    T2bSummary(dlg) + " | " + T2bFind<Label>(dlg, "cutWarnings").Text);
            });
            form.Close();
            Application.DoEvents();
        }

        private static void RunT2bSfx(Media video)
        {
            // Boş proje: düğme kapalı ve nedeni yazıyor
            var empty = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10) };
            DialogsOf(empty);
            empty.Show();
            empty.ClientSize = new Size(1280, 800);
            Pump(() => false, 300);
            empty.ShowSection(EditorForm.SectionSound);
            Pump(() => false, 200);
            Check("T2b boş proje: 'Ses efekti ekle…' kapalı ve nedeni yazıyor",
                !empty.MixerPanel.SfxButton.Enabled && empty.MixerPanel.SfxReasonText == "Önce zaman çizgisine bir klip ekleyin.", empty.MixerPanel.SfxReasonText ?? "(neden yok)");
            empty.Close();
            Application.DoEvents();

            TestEditorForm form = G46NewForm(video);
            SfxMemory.Clear();
            T2bClick(G98Audio(form));
            Pump(() => form.MixerPanel.Visible, 1500);
            RoundButton open = form.MixerPanel.SfxButton;
            Check("T2b Ses düğmesi → panel; 'Ses efekti ekle…' açık, neden satırı yok",
                form.MixerPanel.Visible && open.Visible && open.Enabled && form.MixerPanel.SfxReasonText == null && open.Text == "Ses efekti ekle…");

            form.Player.Play();
            Check("T2b ön koşul: önizleme oynuyor", Pump(() => form.Player.IsPlaying, 3000));   // yüklü makinede başlaması gecikebilir
            form.Player.Pause();
            form.Player.Seek(45);   // 1,5 sn
            Pump(() => false, 200);
            form.Player.Play();

            string before = form.Session.Document.ToJson();
            int clips = T2bClipCount(form), history = form.Session.History.Count;
            long expectAt = -1;
            SfxChoice chosen = null;
            bool seen = T2bModal<SfxDialog>(() => T2bClick(open), dlg =>
            {
                Check("T2b pencere açılınca önizleme duraklar", !form.Player.IsPlaying);
                List<SfxCard> cards = G83All(dlg).OfType<SfxCard>().ToList();
                Check("T2b pencerede motorun " + SfxLibrary.Kinds.Count + " türü kart olarak var; ilki seçili",
                    cards.Count == SfxLibrary.Kinds.Count && dlg.SelectedKind == "whoosh" && cards.Count(c => c.Selected) == 1);
                Check("T2b pencerede kesilen kontrol yok", T2bClipped(dlg).Count == 0, string.Join("; ", T2bClipped(dlg)));
                T2bShot(dlg, "t2b_sfx_dark.png");

                SfxCard riser = cards.First(c => c.Code == "riser");
                G64Click(riser, UiTheme.Space2, riser.Height - UiTheme.Space1);
                Check("T2b karta tıklama türü seçer, ayar satırları o türün (süre 2000 ms)",
                    dlg.SelectedKind == "riser" && T2bFind<ScrubSlider>(dlg, "sfxParam_durationMs").Value == 2000 && riser.Selected);
                SfxParam pitch = SfxLibrary.Find("riser").Params.First(p => p.Name == "pitch");
                ScrubSlider slider = T2bFind<ScrubSlider>(dlg, "sfxParam_pitch");
                Check("T2b ayar sınırları motorun kataloğundan (perde)", slider.Minimum == pitch.Min && slider.Maximum == pitch.Max);
                slider.Value = 3;
                T2bFind<ScrubSlider>(dlg, "sfxParam_durationMs").Value = 1200;

                int outputs = FakeCount();
                RoundButton play = T2bFind<RoundButton>(dlg, "sfxPlay_riser");
                T2bClick(play);
                Pump(() => FakeCount() > outputs && LastFake().Writes > 0, 5000);
                FakeAudioOutput fake = LastFake();
                Check("T2b ▶ : ses çıkışı açıldı, 1,2 sn'lik ses yazıldı, düğme ■ oldu",
                    FakeCount() == outputs + 1 && fake.TotalWrittenFrames == 57600 && play.Text == "■" && dlg.PlayingKind == "riser", fake.TotalWrittenFrames + " " + play.Text);
                Check("T2b dinlerken önizleme duraklar", !form.Player.IsPlaying);
                Check("T2b dinleme projeyi değiştirmez", form.Session.Document.ToJson() == before);
                T2bClick(play);
                Pump(() => dlg.Audio.Completion.IsCompleted, 3000);
                Check("T2b ■ : ses durur", dlg.PlayingKind == null && play.Text == "▶" && dlg.Audio.Completion.IsCompleted);

                chosen = dlg.Choice;
                form.Player.Pause();
                RoundButton add = T2bFind<RoundButton>(dlg, "sfxAdd");
                expectAt = form.Transport.PlayheadMs;
                Check("T2b ekleme düğmesinde oynatma kafasının anı yazıyor", add.Text == "Kafadaki " + SfxDialog.Seconds(expectAt) + " anına ekle", add.Text);
                T2bClick(add);
            });
            Pump(() => false, 200);
            ProjectDocument doc = form.Session.Document;
            MediaRef media = doc.MediaPool.LastOrDefault(m => m.Synth != null);
            ClipItem clip = media == null ? null : doc.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.Media == media.Id);
            Check("T2b pencere açıldı ve ses eklendi: tür/ayar/tohum dinlenenle aynı, kafada",
                seen && chosen != null && T2bClipCount(form) == clips + 1 && clip != null && clip.StartMs == expectAt && media.Synth.Kind == "riser"
                && media.Synth.Seed == chosen.Seed && media.Synth.Params["pitch"] == 3 && media.Synth.Params["durationMs"] == 1200,
                media == null ? "medya yok" : media.Synth.Kind + " " + media.Synth.Seed + " @" + (clip == null ? -1 : clip.StartMs));
            Check("T2b durum satırı ne yapıldığını söylüyor", form.StatusText.Contains("Yükseliş eklendi"), form.StatusText);
            form.Session.Undo();
            Console.WriteLine("   geri al: geçmiş " + history + " → " + form.Session.History.Count + ", klip " + clips + " → " + T2bClipCount(form) + ", json " + (form.Session.Document.ToJson() == before));
            Check("T2b ★ tek geri al: bir Geri Al ile proje eski hâline döner", T2bClipCount(form) == clips && form.Session.Document.ToJson() == before);

            // Son seçim hatırlanır; çalarken pencere kapanınca ses de iş de biter
            SfxAuditioner audio = null;
            T2bModal<SfxDialog>(() => T2bClick(open), dlg =>
            {
                Check("T2b son seçilen tür ve ayar hatırlanır", dlg.SelectedKind == "riser" && T2bFind<ScrubSlider>(dlg, "sfxParam_durationMs").Value == 1200);
                T2bFind<ScrubSlider>(dlg, "sfxParam_durationMs").Value = 10000;   // uzun ses: kapanırken hâlâ çalıyor olsun
                int outputs = FakeCount();
                T2bClick(T2bFind<RoundButton>(dlg, "sfxPlay_riser"));
                Pump(() => FakeCount() > outputs && LastFake().Writes > 0, 5000);
                audio = dlg.Audio;
                Check("T2b ön koşul: kapanmadan önce ses çalıyor", !audio.Completion.IsCompleted);
                T2bClick(T2bFind<RoundButton>(dlg, "sfxCancel"));
            });
            Check("T2b ★ çalarken Vazgeç: pencere kapanınca ses işi bitmiş, proje değişmemiş",
                audio != null && audio.Completion.IsCompleted && form.Session.Document.ToJson() == before);

            // Açık tema görüntüsü
            UiTheme.SetTheme(ThemeKind.Light);
            T2bModal<SfxDialog>(() => T2bClick(open), dlg => T2bShot(dlg, "t2b_sfx_light.png"));
            T2bShot(form, "t2b_panel_light.png");
            UiTheme.SetTheme(ThemeKind.Dark);
            T2bShot(form, "t2b_panel_dark.png");
            form.Close();
            Application.DoEvents();
        }
    }
}
