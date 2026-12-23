using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Beats;
using MyProject.UI.Editor.Shell;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>G107: tempo düğmeleri ve kalan arayüz eksikleri. "--g107 [bölüm]" kendi masaüstünde koşar, tam koşuda 4. parçadadır; tıklamalar gerçek pencere iletileridir.</summary>
    internal static partial class Program
    {
        private const string G107Arg = "--g107";

        private static void RunG107Tests(string only)
        {
            UiText.SetLanguage(UiLanguage.Turkish);
            Action<string, Action> part = (name, run) =>
            {
                if (only != "hepsi" && only != name) return;
                using (new System.Threading.Timer(_ => { Console.WriteLine("KALDI  bölüm 90 saniyede bitmedi: " + name); Environment.Exit(1); }, null, 90000, System.Threading.Timeout.Infinite)) run();
            };
            part("tempo", G107Tempo);
            part("bulanik", G107Blur);
            part("kelime", G107Words);
            part("anahtar", G107ClearKeys);
            part("bol", G109SplitText);
        }

        /// <summary>Kutuya gerçek tuş iletileriyle yazar ve Enter'a basar.</summary>
        private static void G107Type(NumberBox box, string text)
        {
            G64Click(box, UiTheme.Space3, box.Height / 2);
            box.InnerTextBox.SelectAll();
            foreach (char ch in text) SendMessage(box.InnerTextBox.Handle, 0x0102, (IntPtr)ch, IntPtr.Zero);
            SendMessage(box.InnerTextBox.Handle, 0x0100, (IntPtr)(int)Keys.Enter, IntPtr.Zero);
            Pump(() => false, 600);
        }

        private static void G107Undo(Form form) { InvokeCmdKey(form, Keys.Control | Keys.Z); Pump(() => false, 120); }

        private static void G107Tempo()
        {
            Section("G107-1 Tempo düğmeleri (gerçek tık)");
            Media video = MakeMedia("tempo", "testsrc2=size=640x360:rate=30:duration=12", false);
            string wav = Path.Combine(_dir, "tik240.wav");
            G46Wav(wav, G46Clicks(240, 12));   // her tık eşit güçte: 120 BPM'de iki başlangıç da aynı kadar iyi oturur
            TestEditorForm form = G46NewForm(video);
            G46AddAudio(form, wav, 12000);
            EditorSession s = form.Session;
            BeatsPanel panel = form.BeatsPanel;
            TempoSection tempo = panel.Tempo;
            G98Tap(form.RailButtonFor(EditorForm.SectionBeats));
            Check("müzik incelenmeden tempo satırları yok", !tempo.Shows(tempo.BpmBox) && tempo.Height == 0, tempo.Height.ToString());

            MediaRef music = s.Document.MediaPool.Last();
            string sidecar = MediaAnalysis.SidecarPath(music.Path);
            Func<double> bpm = () => form.Beats.Grid.Bpm;
            form.Beats.FindBeatsAsync();
            Pump(() => !form.Beats.Busy && form.Beats.Grid != null, 60000);
            Pump(() => false, 200);
            double auto = bpm();
            Check("bulununca kutuda o tempo (" + tempo.BpmBox.EditText + ") ve müziğin adı: " + tempo.MusicText, tempo.Shows(tempo.BpmBox) && Math.Abs((double)tempo.BpmBox.Value - auto) < 0.06 && tempo.MusicText.Contains("tik240.wav"));
            Check("elle verilmeden 'Otomatiğe dön' ve 'Yeniden diz' yok", !tempo.Shows(tempo.AutoButton) && !tempo.Shows(tempo.RearrangeButton));

            G107Type(tempo.BpmBox, "240");
            Check("kutuya 240 yaz + Enter → 240 BPM, tek geçmiş satırı", Math.Abs(bpm() - 240) < 1.3 && music.Id == s.Document.MediaPool.Last().Id && s.Document.FindMedia(music.Id).Tempo != null && s.History.Last().Command == "setTempo", bpm() + " " + form.StatusFullText);
            Check("durum satırı elle verildiğini söyler, 'Otomatiğe dön' çıktı: " + panel.HintText, panel.HintText.Contains("elle verildi") && tempo.Shows(tempo.AutoButton) && tempo.AutoButton.Text.Contains(UiText.Number(auto, "0.#")));

            G98Tap(tempo.HalfButton);

            // Vuruşlara efekt koy, sonra tempoyu değiştir
            G98Tap(panel.PlaceCard);
            Pump(() => false, 100);
            G98Tap(panel.Setup.PlaceButton);
            Pump(() => false, 200);
            string group = s.Document.Groups.Single().Id;
            int placed = s.Document.Groups.Single().Items.Count, lines = form.Timeline.BeatLines.Count, history = s.History.Count;
            Check("grup kondu, eskimiş grup yok", placed > 3 && !tempo.Shows(tempo.RearrangeButton));
            G98Tap(tempo.DoubleButton);
            Check("×2 → 240, çizgiler iki kat (" + lines + " → " + form.Timeline.BeatLines.Count + "), tek geçmiş satırı", Math.Abs(bpm() - 240) < 1.3 && Math.Abs(form.Timeline.BeatLines.Count - 2 * lines) <= 2 && s.History.Count == history + 1);
            Check("efektler oynamadı; panel söylüyor: " + tempo.StaleText, s.Document.Groups.Single().Items.Count == placed && tempo.StaleText.StartsWith("Vuruşlara konmuş 1 grup") && tempo.Shows(tempo.RearrangeButton));
            Check("240'ta ×2 kapalı (en çok 400), ×3/2 açık", !tempo.DoubleButton.Enabled && tempo.ThreeHalvesButton.Enabled);
            G107Undo(form);
            Check("geri al: 120, eskimiş grup yazısı da gider", Math.Abs(bpm() - 120) < 0.7 && !tempo.Shows(tempo.RearrangeButton));
            InvokeCmdKey(form, Keys.Control | Keys.Y);
            Pump(() => false, 120);
            Check("yinele: yazı geri gelir", tempo.Shows(tempo.RearrangeButton));
            string stale = s.Document.ToJson();
            G98Tap(tempo.RearrangeButton);
            Pump(() => false, 150);
            var plan = s.PlanBeats(new JObject { ["replaceGroup"] = group });
            Check("'Yeniden diz' → grup yeni vuruşlarda (" + placed + " → " + s.Document.Groups.Single().Items.Count + "), yazı kalktı", s.Document.Groups.Single().Id == group && s.Document.Groups.Single().Items.Count == plan.Count && plan.Count > placed && !tempo.Shows(tempo.RearrangeButton));
            G107Undo(form);
            Check("tek geri al yeniden dizmeyi alır", s.Document.ToJson() == stale && tempo.Shows(tempo.RearrangeButton));

            // Elle değişiklik varsa sorar
            s.Execute("setItem", new JObject { ["id"] = s.Document.Groups.Single().Items[1], ["intensity"] = 0.2 });
            Pump(() => false, 100);
            string manual = s.Document.ToJson();
            bool asked = false;
            G46DialogClicker("Elle yaptıkların silinsin mi?", dlg => { asked = true; var b = (RoundButton)G64Find(dlg, "Vazgeç"); G64Click(b, b.Width / 2, b.Height / 2); });
            G98Tap(tempo.RearrangeButton);
            Pump(() => asked, 1500);
            Check("elle değişmiş parça varken sorar; 'Vazgeç' hiçbir şeyi değiştirmez", asked && s.Document.ToJson() == manual);
            G107Undo(form);

            G98Tap(tempo.HalfButton);
            Check("÷2 → 120", Math.Abs(bpm() - 120) < 0.7, bpm().ToString());
            G98Tap(tempo.ThreeHalvesButton);
            Check("×3/2 → 180", Math.Abs(bpm() - 180) < 1, bpm().ToString());
            G107Undo(form);

            // Yarım kaydır: gider ve geri gelir
            Check("iki başlangıç da iyi oturunca 'yarım kaydır' var", tempo.Shows(tempo.ShiftButton));
            long first = form.Timeline.BeatLines[1].AtMs;
            G98Tap(tempo.ShiftButton);
            long second = form.Timeline.BeatLines[1].AtMs;
            double moved = Math.Abs(second - first) % 500;
            Check("çizgiler yarım vuruş (~250 ms) kaydı: " + first + " → " + second, Math.Abs(moved - 250) < 30);
            G98Tap(tempo.ShiftButton);
            Check("bir daha basınca eski yerinde", Math.Abs((form.Timeline.BeatLines[1].AtMs - first) % 500) < 5, form.Timeline.BeatLines[1].AtMs.ToString());

            // Kutu: yazıp hemen düğmeye basmak ikisini de uygular; ▲ basılı tutmak tek adım
            history = s.History.Count;
            for (int i = 0; i < 5; i++) SendMessage(tempo.BpmBox.InnerTextBox.Handle, 0x0100, (IntPtr)(int)Keys.Up, IntPtr.Zero);
            Pump(() => false, 600);
            Check("▲ beş kez üst üste → tek geçmiş satırı, ~125 BPM", s.History.Count == history + 1 && Math.Abs(bpm() - 125) < 0.8, s.History.Count - history + " / " + bpm());
            G98Tap(tempo.AutoButton);
            Check("'Otomatiğe dön' → bulunan tempo, düğme kalkar", bpm() == auto && s.Document.FindMedia(music.Id).Tempo == null && !tempo.Shows(tempo.AutoButton));

            // Kaydet-aç: elle tempo projede, grup eski tempoda → açılınca da söylenir
            G107Undo(form);
            ProjectDocument reopened = ProjectDocument.Parse(s.Document.ToJson()).Document;
            s.ReplaceDocument(reopened, "test");
            Pump(() => false, 200);
            Check("yeniden açılan projede elle tempo ve eskimiş grup görünür", tempo.Shows(tempo.AutoButton) && tempo.Shows(tempo.RearrangeButton));

            // Eski sürüm analizi
            s.Execute("setTempo", new JObject { ["media"] = music.Id, ["clear"] = true });
            File.WriteAllText(sidecar, File.ReadAllText(sidecar).Replace("\"analyzerVersion\":6", "\"analyzerVersion\":5").Replace("\"analyzerVersion\": 6", "\"analyzerVersion\": 5"));
            TestEditorForm old = G98Empty();
            old.Session.ReplaceDocument(ProjectDocument.Parse(s.Document.ToJson()).Document, "test");
            G98Tap(old.RailButtonFor(EditorForm.SectionBeats));
            Check("sürüm 5 analizi: panel yeniden bulmayı söylüyor: " + old.BeatsPanel.HintText, old.Beats.Grid == null && old.BeatsPanel.HintText.Contains("eski bir sürüm") && old.BeatsPanel.HintText.Contains("Vuruşları bul"));
            old.Beats.FindBeatsAsync();
            Pump(() => !old.Beats.Busy && old.Beats.Grid != null, 60000);
            Pump(() => false, 100);
            Check("bulunca yazı normale döner", old.BeatsPanel.HintText.Contains("BPM"));
            foreach (TestEditorForm f in new[] { old, form }) { f.Close(); f.Dispose(); }
        }

        private static void G107Blur()
        {
            Section("G107-2 Projenin varsayılan hareket bulanıklığı (gerçek sürükleme)");
            Media video = MakeMedia("bulanik", "testsrc2=size=640x360:rate=30:duration=3", false);
            TestEditorForm form = G46NewForm(video);
            EditorSession s = form.Session;
            form.Timeline.SelectById(null);
            Pump(() => false, 100);
            ScrubSlider blur = form.ProjectPanel.MotionBlurBox;
            Check("hiçbir şey seçili değilken Proje panelinde görünür, başta 0", form.ProjectPanel.Visible && blur.Visible && blur.Value == 0);
            Check("ipucunda CPU yavaşlığı yazar", blur.Description.Contains("CPU"));
            string before = s.Document.ToJson();
            int history = s.History.Count;
            G107Drag(blur, blur.Width / 2);
            double got = s.Document.Canvas.MotionBlur ?? 0;
            Check("sürükleme → belge " + got + ", kaydırıcı " + blur.Value + ", tek geçmiş satırı", got > 0.3 && got < 0.7 && Math.Abs(got * 100 - blur.Value) < 0.01 && s.History.Count == history + 1);
            string clip = G9834Main(form)[0].Id;
            form.Timeline.SelectById(clip);
            Pump(() => false, 100);
            Check("kendi değeri olmayan klip projeninkini gösterir", form.LayerInspector.MotionBlurInheritSwitch.Checked && Math.Abs(form.LayerInspector.MotionBlurBox.Value - blur.Value) < 0.01);
            form.Timeline.SelectById(null);
            G107Undo(form);
            Check("tek geri al: belge aynı, kaydırıcı 0", s.Document.ToJson() == before && blur.Value == 0);
            form.Close();
            form.Dispose();
        }

        /// <summary>Efekt ayarında ◆ sağ tık → bütün anahtarları sil (klip ve yazıda zaten vardı).</summary>
        private static void G107ClearKeys()
        {
            Section("G107-4 Efekt ayarında ◆ sağ tık → tüm anahtarları sil");
            Media video = MakeMedia("anahtar", "testsrc2=size=640x360:rate=30:duration=3", false);
            TestEditorForm form = G46NewForm(video);
            EditorSession s = form.Session;
            Execute(form, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 0 });
            EffectItem fx = s.Document.Tracks.SelectMany(t => t.Items).First(i => i.Effect == "shake");
            Execute(form, "setMask", new JObject { ["id"] = fx.Id, ["mask"] = new JObject { ["shape"] = "rect", ["x"] = 0.5, ["y"] = 0.5, ["w"] = 0.5, ["h"] = 0.5 } });
            string param = null;
            form.Timeline.SelectById(fx.Id);
            Pump(() => form.Inspector.ItemId == fx.Id, 1500);
            foreach (string name in fx.Params.Properties().Select(q => q.Name).Concat(new[] { "amount", "ampPx", "freq", "speed" }))
                if (form.Inspector.ParamPanel.GetKeyRow(name) != null) { param = name; break; }
            Check("efektin sayı ayarı bulundu: " + param, param != null);
            var rows = new List<KeyValuePair<string, Control>>
            {
                new KeyValuePair<string, Control>("intensity", form.Inspector.IntensityKeyButton),
                new KeyValuePair<string, Control>("params." + param, form.Inspector.ParamPanel.GetKeyButton(param)),
                new KeyValuePair<string, Control>("mask.x", form.Inspector.Mask.KeyButton("mask.x")),
            };
            foreach (var pair in rows)
            {
                string path = pair.Key;
                Func<EffectItem> item = () => s.Document.FindItem(fx.Id);
                Execute(form, "setKeyframe", new JObject { ["id"] = fx.Id, ["path"] = path, ["tMs"] = 0, ["v"] = 0.4 });
                Execute(form, "setKeyframe", new JObject { ["id"] = fx.Id, ["path"] = path, ["tMs"] = 100, ["v"] = 0.6 });
                Pump(() => false, 150);
                form.Inspector.TabBar.SelectedIndex = path == "mask.x" ? 3 : 0;
                Pump(() => false, 150);
                string before = s.Document.ToJson();
                int history = s.History.Count;
                var row = (KeyframeRow)pair.Value.Parent;
                G71Show(pair.Value);
                G71RightClick(pair.Value, 8, 8);
                Pump(() => row.OpenKeyMenu != null && row.OpenKeyMenu.Visible, 1500);
                ContextMenuStrip menu = row.OpenKeyMenu;
                Check(path + ": menü açılır, belge değişmez", pair.Value.Visible && menu != null && menu.Items[0].Text.EndsWith("(2)") && s.Document.ToJson() == before);
                if (menu != null) G71Item(menu, "Bu alanın");
                Pump(() => !item().Animations.ContainsKey(path), 1500);
                Check(path + ": iki anahtar da silindi, tek geçmiş satırı", !item().Animations.ContainsKey(path) && s.History.Count == history + 1);
                G107Undo(form);
                Check(path + ": tek geri al ikisini de getirir", s.Document.ToJson() == before);
            }
            form.Close();
            form.Dispose();
        }

        /// <summary>G109-1: yazıyı bölen her yol motorun splitAt'ini kullanır; ikinci parça keyframe, kelime, karışım ve grubunu korur.</summary>
        private static void G109SplitText()
        {
            Section("G109-1 Yazıyı böl: Shift+S, S ve sağ tık aynı sonucu verir");
            Media video = MakeMedia("bol", "testsrc2=size=640x360:rate=30:duration=6", false);
            TestEditorForm form = G46NewForm(video);
            EditorSession s = form.Session;
            string id = s.Execute("addText", new JObject { ["text"] = "bir iki üç dört", ["startMs"] = 1000, ["durationMs"] = 4000 }).CreatedIds[0];
            Must(s.Execute("splitWords", new JObject { ["id"] = id }));
            Must(s.Execute("setText", new JObject { ["id"] = id, ["blend"] = "screen" }));
            Must(s.Execute("setKeyframe", new JObject { ["id"] = id, ["path"] = "transform.x", ["tMs"] = 0, ["v"] = 0.2 }));
            Must(s.Execute("setKeyframe", new JObject { ["id"] = id, ["path"] = "transform.x", ["tMs"] = 4000, ["v"] = 0.8 }));
            string fx = s.Execute("addEffect", new JObject { ["effect"] = "flash", ["startMs"] = 0 }).CreatedIds[0];
            Must(s.Execute("groupItems", new JObject { ["ids"] = new JArray(id, fx) }));
            string before = s.Document.ToJson();
            form.Player.Seek(90);
            Pump(() => form.Transport.PlayheadMs == 3000, 3000);
            var other = new EditorSession(ProjectDocument.Parse(before).Document, Effects);
            Must(other.Execute("splitAt", new JObject { ["id"] = id, ["atMs"] = 3000 }));
            Func<ProjectDocument, string> texts = d => string.Join(" ", JObject.Parse(d.ToJson())["tracks"].Where(t => (string)t["kind"] == ProjectDocument.TextKind).Select(t => t["items"].ToString()));
            string expected = texts(other.Document);
            Action<string, int> verify = (name, clips) =>
            {
                Pump(() => false, 120);
                Check(name + ": iki parça da motorun böldüğüyle aynı (keyframe, kelime, karışım)", texts(s.Document) == expected, texts(s.Document));
                Check(name + ": iki parça da grupta, tek geri al", s.Document.Groups.Single().Items.Count == 3 && s.Document.Tracks.SelectMany(t => t.Clips).Count() == clips && s.Undo() && s.Document.ToJson() == before, form.StatusFullText);
                if (s.Document.ToJson() != before) while (s.Document.ToJson() != before && s.Undo()) { }
                Pump(() => false, 80);
            };
            form.Timeline.SelectById(null);
            form.Timeline.SplitAllTracksAtPlayhead();
            verify("'Tüm izlerde böl'", 2);
            form.Timeline.SelectById(id);
            G98Tap(form.SplitButton);
            verify("yazı seçiliyken 'Böl' düğmesi", 1);
            form.Timeline.FitToProject();
            Pump(() => false, 60);
            Rectangle r = form.Timeline.GetItemBounds(id);
            G71RightClick(form.Timeline, r.X + r.Width / 2, r.Y + r.Height / 2);
            Pump(() => form.Timeline.OpenMenu != null && form.Timeline.OpenMenu.Visible, 1500);
            ToolStripItem split = form.Timeline.OpenMenu == null ? null : form.Timeline.OpenMenu.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Text == UiText.T("menu.split"));
            Check("yazının sağ tık menüsünde 'Böl' açık", split != null && split.Enabled);
            if (split != null && split.Enabled) { G59ClickMenuItem(form.Timeline.OpenMenu, split.Text); verify("sağ tık 'Böl'", 1); }
            form.Close();
            form.Dispose();
        }

        /// <summary>Kaydırıcının üst satırından tutup dx piksel sürükler (gerçek fare iletileri).</summary>
        private static void G107Drag(ScrubSlider s, int dx)
        {
            int x = UiTheme.Space2, y = 8;
            MouseMsg(s, WM_LBUTTONDOWN, MK_LBUTTON_, x, y);
            for (int i = 1; i <= 8; i++) { MouseMsg(s, 0x0200, MK_LBUTTON_, x + dx * i / 8, y); Application.DoEvents(); }
            MouseMsg(s, WM_LBUTTONUP, 0, x + dx, y);
            Pump(() => false, 120);
        }

        private static void G107Words()
        {
            Section("G107-3 Kelime düzeltme (gerçek tık, tuş ve sürükleme)");
            Media video = MakeMedia("kelime", "testsrc2=size=640x360:rate=30:duration=6", false);
            TestEditorForm form = G46NewForm(video);
            EditorSession s = form.Session;
            string id = s.Execute("addText", new JObject { ["text"] = "Bir ikii\nüç dört", ["startMs"] = 1000, ["durationMs"] = 4000 }).CreatedIds[0];
            form.Timeline.SelectById(id);
            Pump(() => false, 150);
            TextInspector ti = form.TextInspector;
            form.TextTabs.SelectedIndex = 3;
            Pump(() => false, 100);
            Check("kelime zamanı yokken satırlar gizli, 'Kelimelere böl' var", !ti.WordRowsShown && ti.WordChips.Parent.Height == 0 && ti.SplitButton.Visible);
            G98Tap(ti.SplitButton);
            Func<List<TextWord>> words = () => s.Document.FindText(id).Words;
            Func<string> times = () => string.Join(" ", words().Select(w => w.StartMs + "+" + w.DurationMs));
            Check("bölünce dört kelime düğmesi çıkar", ti.WordRowsShown && ti.WordChips.ChipKeys.Count == 4 && ti.WordChips.Parent.Height > UiTheme.ChipHeight && ti.WordTextBox.Visible, times());

            G9834Chip(ti.WordChips, "1");
            Pump(() => Math.Abs(form.Transport.PlayheadMs - 2000) <= 40, 2000);
            Check("'ikii' tık → kafa kelimede (2000 ms), yazısı ve zamanı görünür", Math.Abs(form.Transport.PlayheadMs - 2000) <= 40 && ti.WordTextBox.Text == "ikii" && ti.WordStartBox.Value == 1000 && ti.WordLengthBox.Value == 1000, form.Transport.PlayheadMs + " " + ti.WordStartBox.Value);

            // Yazım düzeltme: iki kez duraksayarak yazılsa da tek adım
            string split = s.Document.ToJson();
            int history = s.History.Count;
            G107Drag(ti.WordStartBox, -ti.WordStartBox.Width / 8);
            string moved = times();
            Check("başlangıç sürüklendi: önceki kelime bitişik kaldı: " + moved, words()[1].StartMs < 1000 && words()[0].DurationMs == words()[1].StartMs && words()[1].StartMs + words()[1].DurationMs == 2000 && s.History.Count == history + 1);
            Check("kaydırıcının sınırı komşuyu yutmaz", ti.WordStartBox.Minimum > 0 && ti.WordStartBox.Maximum < 2000);
            string beforeText = s.Document.ToJson();
            history = s.History.Count;
            G64Click(ti.WordTextBox.InnerTextBox, 5, 5);
            ti.WordTextBox.InnerTextBox.SelectAll();
            foreach (char ch in "iki") { SendMessage(ti.WordTextBox.InnerTextBox.Handle, 0x0102, (IntPtr)ch, IntPtr.Zero); Pump(() => false, 350); }
            SendMessage(ti.WordTextBox.InnerTextBox.Handle, 0x0100, (IntPtr)(int)Keys.Enter, IntPtr.Zero);
            Pump(() => false, 100);
            TextItem item = s.Document.FindText(id);
            Check("kelime düzeldi, zamanlar aynı, yazının tamamı da düzeldi, satır sonu durdu", words()[1].Text == "iki" && times() == moved && item.Text == "Bir iki\nüç dört" && ti.TextBox.Text.Replace("\r", "") == item.Text, item.Text + " / " + times());
            Check("üç duraklamayla yazılan düzeltme tek geçmiş satırı, ileti temiz", s.History.Count == history + 1 && !form.StatusIsError, (s.History.Count - history) + " " + form.StatusFullText);
            Check("G109 ileti 'kelime listesi silindi' demiyor", !form.StatusFullText.Contains("silindi") && !form.StatusFullText.Contains("splitWords") && !form.StatusFullText.Contains(id), form.StatusFullText);
            s.Undo();
            Check("geri al düzeltmeyi alır", s.Document.ToJson() == beforeText);

            Pump(() => false, 100);
            G9834Chip(ti.WordChips, "1");
            G107Drag(ti.WordLengthBox, ti.WordLengthBox.Width / 8);
            Check("süre uzadı: sonraki kelime itildi, bitişi durdu: " + times(), words()[1].StartMs + words()[1].DurationMs == words()[2].StartMs && words()[2].StartMs > 2000 && words()[2].StartMs + words()[2].DurationMs == 3000);
            s.Execute("setWord", new JObject { ["id"] = id, ["index"] = 3, ["startMs"] = 3300, ["durationMs"] = 500 });
            Pump(() => false, 100);
            G9834Chip(ti.WordChips, "3");
            Check("arası açık kelimede sınırlar: en erken önceki kelimenin bitişi, en geç yazının sonu", ti.WordStartBox.Minimum == 3000 && ti.WordLengthBox.Maximum == 700, ti.WordStartBox.Minimum + " / " + ti.WordLengthBox.Maximum);
            string third = times();
            G107Drag(ti.WordStartBox, -ti.WordStartBox.Width);
            Check("boşluğa doğru sürüklenince önceki kelime değişmez", words()[3].StartMs == 3000 && times().StartsWith(third.Substring(0, third.IndexOf(" 3300"))), times());
            ti.WordTextBox.Text = "";
            ti.FlushText();
            G9834Chip(ti.WordChips, "0");
            Check("boş bırakılan kelime gönderilmez", words()[3].Text == "dört" && !form.StatusIsError);
            ti.WordTextBox.Text = "New York";
            Pump(() => false, 450);
            Check("içinde boşluk olan düzeltme tek kelime kalır", words().Count == 4 && words()[0].Text == "New\u00A0York", string.Join("|", words().Select(w => w.Text)));

            Section("G107-4 Kısa eksikler: uzunluğa göre böl, altyazıyı kelimelere bölerek al");
            s.Execute("setText", new JObject { ["id"] = id, ["text"] = "a uzunkelime" });
            Pump(() => false, 100);
            Check("metin değişince kelime satırları gizlenir", !ti.WordRowsShown);
            G98Tap(ti.SplitByLengthButton);
            Check("'Harfe göre böl' → uzun kelime uzun sürer: " + times(), words().Count == 2 && words()[1].DurationMs > 5 * words()[0].DurationMs);
            string srt = Path.Combine(_dir, "alt.srt");
            File.WriteAllText(srt, "1\n00:00:00,000 --> 00:00:02,000\nbir iki üç\n\n2\n00:00:02,500 --> 00:00:04,000\ndört beş\n");
            ti.PickSrtPath = () => srt;
            G98Tap(form.RailButtonFor(EditorForm.SectionText));
            Func<List<TextItem>> texts = () => s.Document.Tracks.SelectMany(t => t.Texts).Where(t => t.Id != id).ToList();
            G98Tap(form.TextPanel.SrtButton);
            Check("anahtar kapalıyken altyazılar bölünmeden gelir", texts().Count == 2 && texts().All(t => t.Words == null));
            s.Undo();
            G98Tap(form.TextPanel.SrtWordsToggle);
            G98Tap(form.TextPanel.SrtButton);
            Check("'Kelimelere de böl' açıkken kelime zamanlı gelir, tek adım", texts().Count == 2 && texts().Sum(t => t.Words.Count) == 5 && !form.StatusIsError, form.StatusFullText);
            form.Close();
            form.Dispose();
        }

        // ---------------------------------------------------------------- Görüntüler ("--g98-goruntu <klasör> g107")

        private static readonly Tuple<string, Size, ThemeKind, UiLanguage>[] G107Looks =
        {
            Tuple.Create("koyu", new Size(1920, 1080), ThemeKind.Dark, UiLanguage.Turkish), Tuple.Create("acik", new Size(1280, 720), ThemeKind.Light, UiLanguage.Turkish),
            Tuple.Create("en", new Size(960, 600), ThemeKind.Dark, UiLanguage.English)
        };

        private static void G107Shots(string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (var look in G107Looks)
            {
                UiText.SetLanguage(look.Item4);
                UiTheme.SetTheme(look.Item3);
                TestEditorForm form = G9834Scene();
                Action<string> shot = name => G9834Shot(form, dir, name + "_" + look.Item1, look.Item2);
                form.ShowSection(EditorForm.SectionBeats);
                form.BeatsPanel.ShowSetup(true);
                G98Tap(form.BeatsPanel.Setup.PlaceButton);
                Pump(() => false, 200);
                G98Tap(form.BeatsPanel.Tempo.ThreeHalvesButton);
                form.Timeline.SelectById(null);
                shot("1_tempo");
                form.CloseSection();
                Must(form.Session.Execute("setMotionBlur", new JObject { ["amount"] = 0.5 }));
                shot("2_proje");
                string text = form.Session.Execute("addText", new JObject { ["text"] = "Geceyi yakan şehrin ışıkları altında yürüyorum", ["startMs"] = 500, ["durationMs"] = 3500 }).CreatedIds[0];
                Must(form.Session.Execute("splitWords", new JObject { ["id"] = text }));
                Must(form.Session.Execute("applyTextStyle", new JObject { ["id"] = text, ["style"] = "Kelime vurgusu" }));
                form.Timeline.SelectById(text);
                form.TextTabs.SelectedIndex = 3;
                form.ShowSection(EditorForm.SectionText);
                Pump(() => false, 200);
                G9834Chip(form.TextInspector.WordChips, "3");
                shot("3_kelime");
                form.Close();
                form.Dispose();
            }
            UiText.SetLanguage(UiLanguage.Turkish);
            UiTheme.SetTheme(ThemeKind.Dark);
        }
    }
}
