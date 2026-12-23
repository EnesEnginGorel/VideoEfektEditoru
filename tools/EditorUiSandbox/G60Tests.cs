using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G60: efekt denetçisinde YAZILI "Bağla ▾" düğmeleri ve "Müziğe bağla" kısayolu. Düğmelere GERÇEK fare mesajıyla (WM_LBUTTONDOWN/UP) tıklanır;
    /// menüden seçim → setModulator komutu → geçmişte 1 satır → Ctrl+Z geri alır. Ekran görüntüleri 1280×800: screen_g60_{dark,light}.png.
    /// </summary>
    internal static partial class Program
    {
        private static void RunG60Tests(Media m)
        {
            Section("G60) Modülasyon: 'Bağla ▾' + 'Müziğe bağla' (gerçek fare), geçmiş, geri al, ekran görüntüsü");
            var form = new TestEditorForm(Effects)
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(10, 10),
                TopMost = true
            };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Pump(() => false, 300);
            Task open = form.OpenVideoAsync(m.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 300);

            EditorSession s = form.Session;
            Execute(form, "addEffect", JObject.Parse("{\"effect\":\"shake\",\"startMs\":500,\"seed\":3}"));
            string fxId = s.Document.EffectsTrack.Items.Last().Id;
            form.EffectList.SelectById(fxId);
            form.Tabs.SelectedIndex = 0;
            Pump(() => false, 300);

            ItemInspector insp = form.Inspector;
            ModulationSection mod = insp.Modulation;
            G98Reveal(mod);   // G98 Aşama 2: "Müzik" sekmesi
            const string amp = "params.amplitude";
            RoundButton connect = mod.ConnectButton(amp);
            Check("G60 efekt denetçisinde 'Modülasyon' bölümü ve genlik satırı var", mod.OwnerId == fxId && connect != null && mod.Targets.Contains("intensity") && mod.Targets.Contains("mix"));
            Check("G60 'Bağla ▾' düğmesi YAZILI (simge değil), ikincil (birincil düğme sayısı artmadı)", connect != null && connect.Text == "Bağla ▾" && connect.Kind != ButtonKind.Primary && connect.Visible);
            Check("G60 'Müziğe bağla' düğmesi YAZILI ve ikincil", insp.MusicButton.Text == "Müziğe bağla" && insp.MusicButton.Kind != ButtonKind.Primary && insp.MusicButton.Visible);
            Size need = TextRenderer.MeasureText(connect.Text, connect.Font);
            Check("G60 1280 px pencerede 'Bağla ▾' yazısı düğmeye sığıyor (" + need.Width + " ≤ " + connect.Width + ")", need.Width + 8 <= connect.Width);
            Check("G60 'Müziğe bağla' yazısı düğmeye sığıyor", TextRenderer.MeasureText(insp.MusicButton.Text, insp.MusicButton.Font).Width + 8 <= insp.MusicButton.Width);

            // ---- menü: gerçek tık açar, yazılı öğeler
            int pos0 = s.HistoryPosition;
            G64Click(connect, connect.Width / 2, connect.Height / 2);
            Pump(() => mod.Menu.Visible, 1000);
            string[] items = mod.Menu.Items.OfType<ToolStripMenuItem>().Select(i => i.Text).ToArray();
            Check("G60 menü açıldı; öğeler: Vuruşa bağla · Ses düzeyine bağla (bas) · LFO (salınım) · Gürültü · Bağlantıyı kaldır", mod.Menu.Visible
                && items.SequenceEqual(new[] { "Vuruşa bağla", "Ses düzeyine bağla (bas)", "LFO (salınım)", "Gürültü", "Bağlantıyı kaldır" }), string.Join(" | ", items));
            ToolStripMenuItem remove = mod.Menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Bağlantıyı kaldır");
            Check("bilerek-boz: bağlı olmayan sayıda 'Bağlantıyı kaldır' pasif", !remove.Enabled);
            mod.Menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Vuruşa bağla").PerformClick();
            Pump(() => false, 200);

            EffectItem fx = s.Document.FindItem(fxId);
            Check("G60 menüden 'Vuruşa bağla' → setModulator: genlik ← beat, miktar aralığın yarısı (40), sönüm 180 ms",
                fx.Modulators.Count == 1 && fx.Modulators[0].Target == amp && fx.Modulators[0].Source == "beat" && Math.Abs(fx.Modulators[0].Amount - 40) < 1e-6 && fx.Modulators[0].DecayMs == 180,
                string.Join(";", fx.Modulators.Select(x => x.Describe())));
            Check("G60 geçmişte TAM 1 satır eklendi: setModulator", s.HistoryPosition == pos0 + 1 && s.History[s.History.Count - 1].Command == "setModulator", s.HistoryPosition + "/" + pos0);
            Check("G60 düğme yazısı 'Vuruş ▾' oldu; miktar kaydırıcısı satırda açıldı (40)", mod.ConnectButton(amp).Text == "Vuruş ▾" && mod.AmountSlider(amp) != null && Math.Abs(mod.AmountSlider(amp).Value - 40) < 1e-6);
            Check("G60 canlı gösterge var (0–1 doluluk)", !double.IsNaN(mod.LiveFraction(amp)));

            // ---- Ctrl+Z
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 200);
            Check("G60 Ctrl+Z modülatörü geri aldı; düğme yeniden 'Bağla ▾'", s.Document.FindItem(fxId).Modulators.Count == 0 && mod.ConnectButton(amp).Text == "Bağla ▾" && mod.AmountSlider(amp) == null);
            InvokeCmdKey(form, Keys.Control | Keys.Y);
            Pump(() => false, 200);
            Check("G60 Ctrl+Y geri getirdi", s.Document.FindItem(fxId).Modulators.Count == 1 && mod.ConnectButton(amp).Text == "Vuruş ▾");

            // ---- amount kaydırıcısı: komut + aynı satırda kalır (sürüklemeyi bozacak yeniden kurulum yok)
            ScrubSlider amount = mod.AmountSlider(amp);
            amount.Value = 25;
            Pump(() => false, 100);
            Check("G60 miktar kaydırıcısı değişince setModulator uygulandı (25), satır yeniden kurulmadı", Math.Abs(s.Document.FindItem(fxId).Modulators[0].Amount - 25) < 1e-6 && ReferenceEquals(amount, mod.AmountSlider(amp)));

            // ---- 'Müziğe bağla'
            Execute(form, "clearModulators", JObject.Parse("{\"id\":\"" + fxId + "\"}"));
            Pump(() => false, 100);
            int pos1 = s.HistoryPosition;
            G64Click(insp.MusicButton, insp.MusicButton.Width / 2, insp.MusicButton.Height / 2);
            Pump(() => false, 200);
            fx = s.Document.FindItem(fxId);
            Check("G60 'Müziğe bağla' (gerçek tık) → genlik ← beat, miktar 40, sönüm 180; geçmişe 1 satır",
                fx.Modulators.Count == 1 && fx.Modulators[0].Target == amp && fx.Modulators[0].Source == "beat" && Math.Abs(fx.Modulators[0].Amount - 40) < 1e-6 && s.HistoryPosition == pos1 + 1);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 100);
            Check("G60 'Müziğe bağla' tek Ctrl+Z ile geri alınır", s.Document.FindItem(fxId).Modulators.Count == 0);
            InvokeCmdKey(form, Keys.Control | Keys.Y);
            Pump(() => false, 100);

            // ---- kaldır (menüden), ses düzeyi ve lfo
            mod.Choose(amp, "level");
            Check("G60 'Ses düzeyine bağla (bas)' → level/bass", s.Document.FindItem(fxId).Modulators[0].Source == "level" && s.Document.FindItem(fxId).Modulators[0].Band == "bass" && mod.ConnectButton(amp).Text == "Ses düzeyi ▾");
            mod.Choose("intensity", "lfo");
            Check("G60 'LFO (salınım)' güç satırında; düğme 'LFO ▾'", mod.ConnectButton("intensity").Text == "LFO ▾" && s.Document.FindItem(fxId).Modulators.Count == 2);
            G64Click(mod.ConnectButton("intensity"), 10, 10);
            Pump(() => mod.Menu.Visible, 1000);
            ToolStripMenuItem rm2 = mod.Menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Bağlantıyı kaldır");
            Check("G60 bağlı sayıda 'Bağlantıyı kaldır' etkin", rm2.Enabled);
            rm2.PerformClick();
            Pump(() => false, 100);
            Check("G60 'Bağlantıyı kaldır' → removeModulator: güç serbest, genlik hâlâ bağlı", s.Document.FindItem(fxId).Modulators.Count == 1 && mod.ConnectButton("intensity").Text == "Bağla ▾");

            // ---- klip / kamera: ölçek ve döndürme
            string clipId = s.Document.Tracks.SelectMany(t => t.Clips).First(c => c.Transform != null).Id;
            LayerInspector li = form.LayerInspector;
            li.Bind(clipId);
            ModulationSection lm = li.Modulation;
            Check("G60 katman denetçisinde ölçek ve döndürme için 'Bağla ▾' (yazılı)", lm.ConnectButton("transform.scale") != null && lm.ConnectButton("transform.scale").Text == "Bağla ▾"
                && lm.ConnectButton("transform.rotationDeg") != null && lm.ConnectButton("transform.opacity") != null);
            lm.Choose("transform.scale", "beat");
            Check("G60 klip ölçeği ← beat (miktar 0,5·2 = 1)", s.Document.FindClip(clipId).Modulators.Count == 1 && s.Document.FindClip(clipId).Modulators[0].Target == "transform.scale");
            li.Bind("camera");
            Check("G60 kamerada yakınlaştırma ve döndürme için 'Bağla ▾'", li.Modulation.ConnectButton("zoom") != null && li.Modulation.ConnectButton("rotationDeg") != null);
            li.Modulation.Choose("zoom", "lfo");
            Check("G60 kamera zoom ← lfo komutla belgeye yazıldı", s.Document.Camera.Modulators.Count == 1 && s.Document.Camera.Modulators[0].Target == "zoom");
            Check("bilerek-boz: modülatörlü belge JSON'u kaydedilip açılınca modülatörler korunur", ProjectDocument.Parse(s.Document.ToJson()).Success && ProjectDocument.Parse(s.Document.ToJson()).Document.Camera.Modulators.Count == 1);
            s.Execute("clearModulators", JObject.Parse("{\"id\":\"camera\"}"));
            s.Execute("clearModulators", JObject.Parse("{\"id\":\"" + clipId + "\"}"));

            // ---- ekran görüntüsü: Modülasyon kartı görünür, iki bağlantı açık
            form.Tabs.SelectedIndex = 0;
            form.EffectList.SelectById(fxId);
            mod.Choose("intensity", "lfo");
            Pump(() => false, 200);
            Control modHost = insp.ModulationCard.Parent;
            int originalTop = modHost.Top - insp.ScrollHost.AutoScrollPosition.Y;   // kaydırmasız yer (AutoScrollPosition.Y negatif)
            insp.ScrollHost.AutoScrollPosition = new Point(0, Math.Max(0, originalTop - 4));
            Pump(() => false, 200);
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Application.DoEvents();
                Pump(() => false, 300);
                string tn = theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light";
                string png = Path.Combine(_dir, "screen_g60_" + tn + ".png");
                string how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents);
                Console.WriteLine("   PNG: " + png + " — " + how);
                Check("ekran görüntüsü g60 " + tn + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Application.DoEvents();
            form.Close();
            form.Dispose();
        }
    }
}
