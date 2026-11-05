using System;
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
    /// G42: Ses karıştırıcı paneli. "Ses" düğmesi paneli açar; sesi olan her iz için bir şerit; Sessiz/Solo/ses düzeyi GERÇEK fare yolundan
    /// (WM_LBUTTONDOWN/UP; mümkünse SendInput) setTrack komutu olur ve Ctrl+Z geri alır; oynarken tepe göstergeleri yükselir, durunca söner;
    /// iki temada ekran görüntüsü.
    /// </summary>
    internal static partial class Program
    {

        private static bool _g42InfoShown;

        /// <summary>
        /// Gerçek fare yolu: WM_LBUTTONDOWN/UP gönderir (Button, Click'i ancak ekranda o noktadaki pencere kendisiyse tetikler; PerformClick bu yolu
        /// atlar ve çift Click hatasını gizlerdi). Ekran kilitliyse/üstte başka pencere varsa bu yol imkânsızdır: BİLGİ yazılır ve doğrudan
        /// etkinleştirmeye (PerformClick / Checked çevirme) düşülür; o durumda "tam 1 Click" kontrolü atlanır. Dönüş: gerçek yol kullanıldı mı.
        /// </summary>
        private static bool G42Click(Control c)
        {
            bool real = WindowFromPoint(Center(c)) == c.Handle;
            int clicks = 0;
            EventHandler h = (s, e) => clicks++;
            c.Click += h;
            if (real) MessageClick(c);
            else
            {
                if (!_g42InfoShown) { _g42InfoShown = true; Console.WriteLine("  BİLGİ  gerçek fare yolu bu oturumda yok (ekran kilitli ya da düğmenin üstünde başka pencere var): tıklamalar doğrudan Click/Checked ile verildi."); }
                var ts = c as ToggleSwitch;
                if (ts != null) ts.Checked = !ts.Checked;
                else typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(c, new object[] { EventArgs.Empty });
            }
            Pump(() => false, 120);
            c.Click -= h;
            if (real) Check("gerçek tık '" + c.AccessibleName + "' → Click TAM 1 kez (bulunan " + clicks + ")", clicks == 1);
            return real;
        }

        private static void RunG42Tests(Media m)
        {
            Section("G42) Ses karıştırıcı paneli (AudioMixerPanel)");
            string video = Path.Combine(_dir, "yatay_src.mp4");
            string music = Path.Combine(_dir, "g42_music.wav");
            Ffmpeg("-f lavfi -i \"sine=frequency=880:duration=4\" -ar 48000 -ac 2 \"" + music + "\"");

            var form = new TestEditorForm(Effects)
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(10, 10),
                TopMost = true
            };
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Pump(() => false, 300);

            Check("panel başta KAPALI, Ses düğmesi basılı değil", !form.MixerPanel.Visible && !form.AudioButton.Checked);
            G42Click(form.AudioButton);
            Check("Ses düğmesine gerçek tık → panel AÇILDI (video yokken boş durum metni var)", Pump(() => form.MixerPanel.Visible, 1000) && form.AudioButton.Checked && form.MixerPanel.Strips.Count == 0
                && (form.MixerPanel.EmptyText ?? "").Contains("sesi olan"));
            G42Click(form.AudioButton);
            Check("ikinci tık → panel KAPANDI", Pump(() => !form.MixerPanel.Visible, 1000) && !form.AudioButton.Checked);

            Task open = form.OpenVideoAsync(video);
            Pump(() => open.IsCompleted, 30000);
            CommandResult am = form.Session.Execute("addMedia", new JObject { ["path"] = music, ["durationMs"] = 4000 });
            string md = am.CreatedIds[0];
            string atr = form.Session.Execute("addTrack", new JObject { ["kind"] = "audio" }).CreatedIds[0];
            CommandResult ac = form.Session.Execute("addClip", new JObject { ["media"] = md, ["track"] = atr, ["startMs"] = 0, ["inMs"] = 0, ["outMs"] = 4000 });
            Check("proje kuruldu: videolu + müzikli (ses izi " + atr + ")", am.Ok && ac.Ok);
            Pump(() => false, 300);

            G42Click(form.AudioButton);
            Pump(() => form.MixerPanel.Visible, 1000);
            Pump(() => form.MixerPanel.Strips.Count == 2, 2000);
            var strips = form.MixerPanel.Strips;
            Check("2 şerit: video izi + müzik izi (" + string.Join(", ", strips.Select(s => s.TrackId)) + ")", strips.Count == 2 && strips.Any(s => s.TrackId == atr));
            AudioMixerPanel.Strip ms = strips.First(s => s.TrackId == atr);
            Check("şeritte iz kimliği ve dosya adı: '" + ms.Title.Text + "'", ms.Title.Text.Contains(atr) && ms.Title.Text.Contains("g42_music.wav"));
            Check("şerit panelin içinde (taşma yok)", strips.All(s => s.Right <= form.MixerPanel.ClientSize.Width && s.Controls.Cast<Control>().All(c => c.Right <= s.Width)));
            Check("başlangıç: ses düzeyi %100 → '0.0 dB', Sessiz/Solo kapalı", Math.Abs(ms.Volume.Value - 100) < 0.5 && ms.VolumeLabel.Text == "0.0 dB" && !ms.Mute.Checked && !ms.Solo.Checked);

            // Sessiz: gerçek fare mesajları → setTrack muted:true; Ctrl+Z → geri
            long rev = form.Session.Revision;
            G42Click(ms.Mute);
            Pump(() => form.Session.Document.FindTrack(atr).Muted, 1000);
            Check("Sessiz'e gerçek tık → belgede muted: true ve TEK komut (revision +1)", form.Session.Document.FindTrack(atr).Muted && form.Session.Revision == rev + 1
                && form.Session.Document.ToJson().Contains("\"muted\": true"));
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => !form.Session.Document.FindTrack(atr).Muted, 1000);
            Check("Ctrl+Z → muted geri alındı, anahtar da kapandı", !form.Session.Document.FindTrack(atr).Muted && !ms.Mute.Checked && !form.Session.Document.ToJson().Contains("\"muted\""));

            // Solo
            G42Click(ms.Solo);
            Pump(() => form.Session.Document.FindTrack(atr).Solo, 1000);
            Check("Solo'ya gerçek tık → belgede solo: true", form.Session.Document.FindTrack(atr).Solo);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Check("Ctrl+Z → solo geri alındı", Pump(() => !form.Session.Document.FindTrack(atr).Solo && !ms.Solo.Checked, 1000));

            // SendInput (mümkünse): imleç düğmenin üstündeyse gerçek fare Solo'yu TAM bir kez değiştirir
            if (ForceForeground(form) && CursorReaches(ms.Solo, Center(ms.Solo)))
            {
                Point old = Cursor.Position;
                Point c = Center(ms.Solo);
                SetCursorPos(c.X, c.Y);
                mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
                mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
                Pump(() => form.Session.Document.FindTrack(atr).Solo, 1000);
                SetCursorPos(old.X, old.Y);
                Check("SendInput gerçek fare tıkı → Solo TAM 1 kez değişti (solo: true)", form.Session.Document.FindTrack(atr).Solo);
                InvokeCmdKey(form, Keys.Control | Keys.Z);
                Pump(() => !form.Session.Document.FindTrack(atr).Solo, 1000);
            }
            else Console.WriteLine("  BİLGİ  SendInput ile Solo tıklaması atlandı: ekran kilitli ya da düğmenin üstünde başka pencere var (mesaj yolu yukarıda sınandı).");

            // bilerek-boz: düğme olmayan yere (başlık etiketi) tıklamak belgeyi değiştirmez
            rev = form.Session.Revision;
            MessageClick(ms.Title);
            Pump(() => false, 200);
            Check("bilerek-boz: şerit başlığına tıklamak belgeyi DEĞİŞTİRMEZ (revision aynı)", form.Session.Revision == rev);

            // Ses düzeyi: kaydırıcı → setTrack volume; dB etiketi; sürükleme tek geri al adımı
            ms.Volume.Value = 80; ms.Volume.Value = 65; ms.Volume.Value = 50;
            Pump(() => Math.Abs(form.Session.Document.FindTrack(atr).Volume - 0.5) < 1e-9, 1000);
            Check("kaydırıcı %50 → iz volume 0,5, etiket '−6.0 dB'", Math.Abs(form.Session.Document.FindTrack(atr).Volume - 0.5) < 1e-9 && ms.VolumeLabel.Text == "−6.0 dB");
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 200);
            Check("sürükleme (3 değer) TEK Ctrl+Z ile eski 1,0'a döndü", Math.Abs(form.Session.Document.FindTrack(atr).Volume - 1.0) < 1e-9 && Math.Abs(ms.Volume.Value - 100) < 0.5);
            ms.Volume.Value = 0;
            Pump(() => form.Session.Document.FindTrack(atr).Volume == 0, 1000);
            Check("kaydırıcı 0 → '−∞ dB'", ms.VolumeLabel.Text == "−∞ dB");
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 200);
            Check("DbText: 2 → +6.0 dB, 0,5 → −6.0 dB, 1 → 0.0 dB, 0 → −∞ dB",
                AudioMixerPanel.DbText(2) == "+6.0 dB" && AudioMixerPanel.DbText(0.5) == "−6.0 dB" && AudioMixerPanel.DbText(1) == "0.0 dB" && AudioMixerPanel.DbText(0) == "−∞ dB");

            // Göstergeler: oynarken yükselir, durunca 300 ms'de söner
            form.Player.Seek(0);
            Pump(() => false, 200);
            form.Player.Play();
            bool lit = Pump(() => ms.Meter.Shown > 0.05f && form.MixerPanel.MasterMeter.Shown > 0.05f, 6000);
            Check("oynarken müzik şeridinin ve ana ses göstergesi yükseldi (" + ms.Meter.Shown.ToString("0.000") + " / " + form.MixerPanel.MasterMeter.Shown.ToString("0.000") + ")", lit);
            form.Player.Pause();
            bool fell = Pump(() => ms.Meter.Shown == 0f && form.MixerPanel.MasterMeter.Shown == 0f, 3000);
            Check("durunca göstergeler söndü (300 ms sönme)", fell);
            Check("sınırlayıcı devrede değil: 'sınırlanıyor' yazısı yok", form.MixerPanel.MasterStateText == "");

            // Sessiz müzik izi göstergede de sessiz kalır
            form.Session.Execute("setTrack", new JObject { ["id"] = atr, ["muted"] = true });
            Pump(() => ms.Mute.Checked, 1000);
            form.Player.Seek(0); Pump(() => false, 200);
            form.Player.Play();
            Pump(() => false, 900);
            Check("bilerek-boz: sessiz izin göstergesi 0'da kalır (" + ms.Meter.Shown.ToString("0.000") + ")", ms.Meter.Shown == 0f);
            form.Player.Pause();
            Pump(() => false, 300);
            form.Session.Execute("setTrack", new JObject { ["id"] = atr, ["muted"] = false, ["volume"] = 0.5 });
            Pump(() => Math.Abs(ms.Volume.Value - 50) < 0.5, 1000);

            // Ekran görüntüleri
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Application.DoEvents();
                string name = theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light";
                string png = Path.Combine(_dir, "screen_g42_" + name + ".png");
                string how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents);
                Console.WriteLine("   PNG: " + png + " — " + how);
                Check("ekran görüntüsü " + name + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);

            form.Close();
            Application.DoEvents();
            Check("form kapandı, oynatıcı iş parçacığı bitti", Pump(() => form.Player.IsStopped, 3000));
        }
    }
}
