using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Beats;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G72: vuruş / hizalama / sessizlik ayar pencereleri, Platform ▾ "Dokunma / Doldur / Sığdır", işarete çift tık → ad ve cetveldeki ad.
    /// Kilitsiz ekranda her adım GERÇEK fare / tuş mesajlarıyla sürülür. Ekran kilitliyse (LogonUI) gerçek fare ATLANIR (BİLGİ):
    /// aynı pencereler programla sürülür, böylece komut ve belge denetimleri yine koşar. PNG'ler %TEMP%\G72_png'ye kopyalanır.
    /// </summary>
    internal static partial class Program
    {
        private static bool _g72Mouse;

        private static void RunG72Tests(Media unused)
        {
            Section("G72) vuruş / sessizlik / platform ayarları ve işaret adı");
            _g72Mouse = Process.GetProcessesByName("LogonUI").Length == 0;
            if (!_g72Mouse) Console.WriteLine("  BİLGİ  ekran kilitli (LogonUI): G72 GERÇEK FARE testleri atlandı, BM kilitsiz koşsun; pencereler programla sürülüyor.");

            string dir = Path.Combine(_dir, "g72");
            Directory.CreateDirectory(dir);
            Media video = MakeMedia("g72", "testsrc2=size=1280x720:rate=30:duration=12", false);
            string click = Path.Combine(dir, "tik_vurgulu.wav");
            G46Wav(click, G72Clicks(12));

            TestEditorForm form = G46NewForm(video);
            form.ClientSize = new Size(1400, 860);
            G46AddAudio(form, click, 12000);
            form.Beats.FindBeatsAsync();
            Pump(() => !form.Beats.Busy && form.Beats.Grid != null, 60000);
            Check("G72 kurulum: vuruşlar bulundu (vurgulu vuruş da var)", form.Beats.Grid != null && form.Beats.Grid.Beats.Any(b => b.Accent) && form.Beats.Grid.Beats.Any(b => !b.Accent),
                form.Beats.Grid == null ? "ızgara yok" : form.Beats.Grid.Beats.Count + " vuruş, " + form.Beats.Grid.Beats.Count(b => b.Accent) + " vurgulu");
            if (form.Beats.Grid != null)
            {
                G72Place(form);
                G72Align(form);
                G72Platform(form);
                G72Markers(form);
            }
            form.Close();
            Application.DoEvents();
            G72Cut(video, dir);
        }

        /// <summary>120 BPM tık sesi; her 12. tık çok daha yüksek (vurgu = en güçlü vuruşlar).</summary>
        private static float[] G72Clicks(double seconds)
        {
            var x = new float[(int)(seconds * 48000)];
            uint s = 12345;
            int k = 0;
            for (double t = 300; t < seconds * 1000 - 100; t += 500, k++)
            {
                double amp = k % 12 == 4 ? 0.9 : 0.12;
                int start = (int)Math.Round(t * 48.0);
                for (int i = 0; i < 960 && start + i < x.Length; i++)
                {
                    s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                    double bass = k % 12 == 4 ? 0.5 * Math.Sin(2 * Math.PI * 60 * i / 48000.0) : 0;
                    x[start + i] += (float)(amp * (0.7 * (s / 2147483648.0 - 1.0) + bass) * (1.0 - i / 960.0));
                }
            }
            return x;
        }

        // ---------------------------------------------------------------- girdi: kilitsizde gerçek mesaj, kilitliyken programla

        private static void G72Press(RoundButton b)
        {
            if (_g72Mouse) G64Click(b, b.Width / 2, b.Height / 2);
            else ((IButtonControl)b).PerformClick();
            Application.DoEvents();
        }

        private static void G72Toggle(ToggleSwitch t)
        {
            if (_g72Mouse) G64Click(t, t.Height / 2, t.Height / 2);
            else t.Checked = !t.Checked;
            Application.DoEvents();
        }

        private static void G72Pick(SegmentedTabs tabs, int index)
        {
            if (_g72Mouse) { Rectangle p = tabs.PillRect(index); G64Click(tabs, p.Left + p.Width / 2, p.Top + p.Height / 2); }
            else tabs.SelectedIndex = index;
            Application.DoEvents();
        }

        private static void G72Type(ScrubSlider s, string text)
        {
            if (_g72Mouse) { G71Type(s, text); return; }
            s.BeginEdit();
            s.EditBoxControl.Text = text;
            s.EndEdit(true);
            Application.DoEvents();
        }

        /// <summary>"♪ Vuruşlar ▾ / Platform ▾" → madde. Menü açılamazsa ya da ekran kilitliyse direct çalışır.</summary>
        private static void G72Menu(BeatsToolbar beats, string text, Action direct)
        {
            if (!_g72Mouse || !G46Menu(beats, text)) { direct(); Application.DoEvents(); }
        }

        private static void G72Menu(RoundButton button, ContextMenuStrip menu, string text, Action direct)
        {
            if (_g72Mouse)
            {
                if (G46Menu(button, menu, text)) return;
                Console.WriteLine("  BİLGİ  '" + text + "' menüsü gerçek fareyle açılmadı; doğrudan çağrılıyor, BM kilitsiz koşsun");
            }
            direct();
            Application.DoEvents();
        }

        /// <summary>Modal pencere açılınca act çalışır; pencere her durumda kapatılır. Dönen değer: pencere göründü mü.</summary>
        private static bool G72Dialog(string title, Action<Form> act, Action open)
        {
            bool seen = false;
            G46DialogClicker(title, dlg =>
            {
                seen = true;
                try { act(dlg); }
                catch (Exception ex) { Check("G72 '" + title + "' penceresinde beklenmeyen hata: " + ex, false); }
                finally { if (!dlg.IsDisposed && dlg.DialogResult == DialogResult.None) dlg.DialogResult = DialogResult.Cancel; }
            });
            open();
            Pump(() => false, 200);
            return seen;
        }

        /// <summary>Pencerenin koyu + açık tema resmi.</summary>
        private static void G72Shots(Form target, string name)
        {
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Pump(() => false, 300);
                G72Png(name + (theme == MyProject.UI.ThemeKind.Dark ? "_dark" : "_light"), png => G71Capture(target, png));
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 200);
        }

        private static void G72Png(string name, Action<string> save)
        {
            string png = Path.Combine(_dir, "screen_g72_" + name + ".png");
            save(png);
            string copy = Path.Combine(Path.GetTempPath(), "G72_png");
            Directory.CreateDirectory(copy);
            try { File.Copy(png, Path.Combine(copy, Path.GetFileName(png)), true); } catch (IOException) { }
            Console.WriteLine("   PNG: " + Path.Combine(copy, Path.GetFileName(png)));
            Check("ekran görüntüsü " + Path.GetFileName(png) + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 1500);
        }

        /// <summary>Kontrolün tamamı pencerenin içinde mi (taşma / kesilme yok).</summary>
        private static bool G72Inside(Form dlg, params Control[] controls)
        {
            return controls.All(c => c.Visible && c.Height > 0 && dlg.RectangleToScreen(dlg.ClientRectangle).Contains(c.RectangleToScreen(c.ClientRectangle)));
        }

        // ---------------------------------------------------------------- A1) her vuruşa efekt: ofset, vurgulu, güce göre şiddet

        private static void G72Place(TestEditorForm form)
        {
            Section("G72-A1) 'Seçili efekti her vuruşa koy…': ofset, yalnız vurgulu, güce göre şiddet");
            EditorSession s = form.Session;
            BeatsToolbar beats = form.Beats;
            Execute(form, "addEffect", JObject.Parse("{\"effect\":\"flash\",\"startMs\":0}"));
            string fx = s.Document.AllItems().Last().Id;
            form.Timeline.SelectById(fx);
            Application.DoEvents();
            string before = s.Document.ToJson();
            long steps = s.Revision;
            List<ProjectBeat> accents = beats.Grid.Beats.Where(b => b.Accent).ToList();
            List<ProjectBeat> all = beats.Grid.Beats.ToList();

            bool seen = G72Dialog("Her vuruşa efekt koy", dlg =>
            {
                var every = (SegmentedTabs)G64Find(dlg, "Hangi vuruşlar");
                var strong = (ToggleSwitch)G64Find(dlg, "Yalnız güçlüler");
                var accentsOnly = (ToggleSwitch)G64Find(dlg, "Yalnız vurgulu vuruşlar");
                var offset = (ScrubSlider)G64Find(dlg, "Ofset (ms)");
                var byStrength = (ToggleSwitch)G64Find(dlg, "Şiddet vuruş gücüne göre");
                var summary = (Label)G64Find(dlg, "Yerleştirme özeti");
                var ok = (RoundButton)G64Find(dlg, "Vuruşlara koy");
                Check("G72 pencere: ofset -40 (şema -5000…5000), iki yeni anahtar kapalı ve yazılı",
                    offset.Value == -40 && offset.Minimum == -5000 && offset.Maximum == 5000 && !accentsOnly.Checked && !byStrength.Checked
                    && accentsOnly.Text == "Yalnız vurgulu vuruşlar" && byStrength.Text == "Şiddet vuruş gücüne göre");
                Check("G72 pencere: hiçbir satır taşmıyor", G72Inside(dlg, every, strong, accentsOnly, offset, byStrength, summary, ok), dlg.ClientSize.ToString());
                G72Pick(every, 0);
                string countAll = summary.Text;
                Check("G72 özet: her vuruş = " + all.Count + " efekt, 'vuruştan 40 ms önce'", countAll.Contains("≈ " + all.Count + " efekt") && countAll.Contains("40 ms önce"), countAll);
                G72Toggle(accentsOnly);
                Check("G72 'yalnız vurgulu' → önizleme sayısı " + accents.Count + " oldu", accentsOnly.Checked && summary.Text.Contains("≈ " + accents.Count + " efekt"), summary.Text);
                G72Type(offset, "-100");
                Check("G72 ofset yazıldı → özet '100 ms önce'", offset.Value == -100 && summary.Text.Contains("100 ms önce"), offset.Value + " / " + summary.Text);
                G72Toggle(byStrength);
                G72Shots(dlg, "vurusa_koy");
                G72Press(ok);
            }, () => G72Menu(beats, BeatsToolbar.PlaceText, beats.PlaceSelectedEffect));
            Check("G72 pencere açıldı", seen);

            List<EffectItem> added = s.Document.AllItems().Where(e => e.Id != fx).OrderBy(e => e.StartMs).ToList();
            Check("G72 belge: efektler yalnız vurgulu vuruşlarda, her biri vuruştan 100 ms önce",
                added.Count == accents.Count && added.Select(e => e.StartMs).SequenceEqual(accents.Select(b => b.AtMs - 100).OrderBy(x => x)),
                string.Join(",", added.Select(e => e.StartMs)) + " / vurgular " + string.Join(",", accents.Select(b => b.AtMs)));
            Check("G72 belge: şiddet vuruş gücüne göre (0,4 + 0,6 × güç)", added.Count > 0 && accents.All(b =>
                added.Any(e => e.StartMs == b.AtMs - 100 && Math.Abs(e.Intensity - Math.Round(0.4 + 0.6 * Math.Max(0, Math.Min(1, b.Strength)), 3)) < 1e-9)),
                string.Join(",", added.Select(e => e.Intensity)));
            Check("G72 TEK geri al adımı; Ctrl+Z → bayt bayt ilk hâl", s.Revision == steps + 1 && G72Undone(form, before));

            // Dokunulmamış pencere = bugünkü davranış: ofsetsiz komutla bayt bayt aynı sonuç
            form.Timeline.SelectById(fx);
            Application.DoEvents();
            long untouched = s.Revision;
            G72Dialog("Her vuruşa efekt koy", dlg => G72Press((RoundButton)G64Find(dlg, "Vuruşlara koy")),
                () => G72Menu(beats, BeatsToolbar.PlaceText, beats.PlaceSelectedEffect));
            string viaDialog = s.Document.ToJson();
            bool placed = s.Revision == untouched + 1;
            G72Undone(form, before);
            var preset = new JObject { ["effect"] = "flash" };
            EffectItem source = s.Document.FindItem(fx);
            if (source.Params.Count > 0) preset["params"] = source.Params.DeepClone();
            JObject envelope = source.Envelope.ToJson();
            foreach (JProperty p in envelope.Properties().ToList()) if (p.Value.Type == JTokenType.Null) p.Remove();
            preset["envelope"] = envelope;
            Execute(form, "placeOnBeats", new JObject { ["preset"] = preset, ["every"] = 2 });
            // Yeni efektlerin tohumu her komutta rastgele: onun dışında belge aynı olmalı
            Func<string, string> noSeed = json => System.Text.RegularExpressions.Regex.Replace(json, "\"seed\": \\d+", "\"seed\": 0");
            Check("G72 varsayılan pencere = ofsetsiz placeOnBeats (-40) ile aynı belge (tohum dışında)", placed && noSeed(s.Document.ToJson()) == noSeed(viaDialog),
                "pencere " + (placed ? "koydu" : "KOYMADI: " + form.StatusFullText));
            G72Undone(form, before);

            // Vazgeç → belge değişmez
            long revision = s.Revision;
            G72Dialog("Her vuruşa efekt koy", dlg => dlg.DialogResult = DialogResult.Cancel, beats.PlaceSelectedEffect);
            Check("bilerek-boz: Vazgeç → belge değişmedi", s.Revision == revision);
        }

        private static bool G72Undone(EditorForm form, string before)
        {
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 120);
            return form.Session.Document.ToJson() == before;
        }

        // ---------------------------------------------------------------- A3) vuruşa hizala: kenar + en çok kaydırma

        private static void G72Align(TestEditorForm form)
        {
            Section("G72-A3) 'Seçili klipleri vuruşa hizala': kenar (bitiş) ve en çok kaydırma");
            EditorSession s = form.Session;
            BeatsToolbar beats = form.Beats;
            List<long> times = beats.Grid.Beats.Select(x => x.AtMs).OrderBy(x => x).ToList();
            long near = times.First(t => t > 1000), far = times.First(t => t > 3000);
            // yakın yazının SONU vuruştan 30 ms sonra, uzak yazının sonu 100 ms önce biter
            string a = s.Execute("addText", new JObject { ["text"] = "yakın", ["startMs"] = near + 30 - 300, ["durationMs"] = 300 }).CreatedIds[0];
            string b = s.Execute("addText", new JObject { ["text"] = "uzak", ["startMs"] = far - 100 - 200, ["durationMs"] = 200 }).CreatedIds[0];
            Application.DoEvents();
            form.Timeline.SelectByIds(new[] { a, b });
            Application.DoEvents();
            string before = s.Document.ToJson();
            long steps = s.Revision;

            bool seen = G72Dialog("Vuruşa hizala", dlg =>
            {
                var edge = (SegmentedTabs)G64Find(dlg, "Kenar");
                var shift = (ScrubSlider)G64Find(dlg, "En çok kaydırma (ms)");
                var ok = (RoundButton)G64Find(dlg, "Vuruşa hizala");
                Check("G72 pencere: kenar Başlangıç/Bitiş, en çok kaydırma 150 (şema 1…5000)",
                    edge.Items.SequenceEqual(new[] { "Başlangıç", "Bitiş" }) && edge.SelectedIndex == 0 && shift.Value == 150 && shift.Minimum == 1 && shift.Maximum == 5000);
                Check("G72 hizalama penceresi: hiçbir satır taşmıyor", G72Inside(dlg, edge, shift, ok), dlg.ClientSize.ToString());
                G72Pick(edge, 1);
                G72Type(shift, "50");
                G72Shots(dlg, "hizala");
                G72Press(ok);
            }, () => G72Menu(beats, BeatsToolbar.AlignText, beats.AlignSelected));
            TextItem ta = s.Document.FindText(a), tb = s.Document.FindText(b);
            Check("G72 belge: yakın yazının SONU vuruşa oturdu (" + near + "), uzunluk aynı", seen && ta.StartMs + ta.DurationMs == near && ta.DurationMs == 300, ta.StartMs + "+" + ta.DurationMs);
            Check("G72 belge: 50 ms'den uzak yazı yerinde kaldı", tb.StartMs == far - 300, tb.StartMs.ToString());
            Check("G72 TEK geri al adımı", s.Revision == steps + 1 && G72Undone(form, before));
        }

        // ---------------------------------------------------------------- B) Platform: Dokunma / Doldur / Sığdır

        private static void G72Platform(TestEditorForm form)
        {
            Section("G72-B) Platform ▾: Dokunma / Doldur / Sığdır");
            EditorSession s = form.Session;
            BeatsToolbar beats = form.Beats;
            Execute(form, "setTransform", new JObject { ["id"] = "cl_1", ["scale"] = 1.5 });
            string before = s.Document.ToJson();
            Func<string, ToolStripMenuItem> item = text => beats.PlatformMenu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == text);
            string[] texts = { BeatsToolbar.KeepText, BeatsToolbar.FillText, BeatsToolbar.FitText };
            Check("G72 menüde üç yazılı seçenek; başlangıçta yalnız 'Dokunma' işaretli",
                texts.SequenceEqual(new[] { "Dokunma", "Doldur (taşan kırpılır)", "Sığdır (kenarda boşluk)" }) && texts.All(t => item(t) != null)
                && item(BeatsToolbar.KeepText).Checked && !item(BeatsToolbar.FillText).Checked && !item(BeatsToolbar.FitText).Checked && beats.FitMode == "none");

            var scale = new Dictionary<string, double>();
            var topLit = new Dictionary<string, int>();
            foreach (string mode in new[] { "fill", "fit", "none" })
            {
                string text = mode == "fill" ? BeatsToolbar.FillText : mode == "fit" ? BeatsToolbar.FitText : BeatsToolbar.KeepText;
                long revision = s.Revision;
                G72Menu(beats.PlatformButton, beats.PlatformMenu, text, () => item(text).PerformClick());
                Check("G72 '" + text + "' seçilince yalnız o işaretli; belge henüz değişmedi",
                    beats.FitMode == mode && texts.All(t => item(t).Checked == (t == text)) && s.Revision == revision, beats.FitMode);
                long steps = s.Revision;
                G72Menu(beats.PlatformButton, beats.PlatformMenu, "Instagram Reels (9:16)", () => beats.SetPlatform(PlatformTable.Find("reels")));
                Pump(() => false, 200);
                ClipItem clip = s.Document.FindClip("cl_1");
                scale[mode] = clip.Transform.Scale;
                topLit[mode] = G72TopLit(s);
                Check("G72 " + mode + ": tuval 1080×1920, TEK geri al adımı", s.Document.Canvas.Width == 1080 && s.Document.Canvas.Height == 1920 && s.Revision == steps + 1);
                Check("G72 " + mode + ": Ctrl+Z → bayt bayt önceki belge", G72Undone(form, before));
            }
            Check("G72 Sığdır → ölçek 1 (klip tuvale sığar); Doldur → ≈ 3,16; Dokunma → 1,5 kalır",
                Math.Abs(scale["fit"] - 1.0) < 1e-9 && Math.Abs(scale["fill"] - LayoutScale()) < 1e-6 && Math.Abs(scale["none"] - 1.5) < 1e-9,
                "fit " + scale["fit"] + ", fill " + scale["fill"] + ", none " + scale["none"]);
            Check("G72 kare: Sığdır'da üst şerit boş (siyah), Doldur'da görüntü var", topLit["fit"] == 0 && topLit["fill"] > 1000, "fit " + topLit["fit"] + ", fill " + topLit["fill"]);

            item(BeatsToolbar.FitText).PerformClick();
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Pump(() => false, 300);
                beats.PlatformMenu.Show(form, new Point(40, 40));
                Pump(() => false, 200);
                G72Png("platform_menu" + (theme == MyProject.UI.ThemeKind.Dark ? "_dark" : "_light"), png =>
                {
                    using (var bmp = new Bitmap(beats.PlatformMenu.Width, beats.PlatformMenu.Height))
                    {
                        beats.PlatformMenu.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        bmp.Save(png, ImageFormat.Png);
                    }
                });
                beats.PlatformMenu.Close();
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            item(BeatsToolbar.KeepText).PerformClick();
            Pump(() => false, 200);
        }

        /// <summary>16:9 görüntüyü 9:16 tuvale doldurmak için gereken ölçek (motorun FitScale'i).</summary>
        private static double LayoutScale()
        {
            double rw = 1080.0 / 1280, rh = 1920.0 / 720;
            return Math.Max(rw, rh) / Math.Min(rw, rh);
        }

        /// <summary>270×480 karenin en üstteki 60 satırında siyah olmayan piksel sayısı (efektsiz an: 11,9 sn).</summary>
        private static int G72TopLit(EditorSession s)
        {
            var buffer = new byte[270 * 480 * 4];
            using (var c = new MyProject.Engine.Render.Compositor(Effects))
            {
                ProjectDocument doc = s.Snapshot();
                foreach (Track t in doc.Tracks) { t.Texts.Clear(); t.Items.Clear(); }
                c.Prepare(doc, 270, 480);
                c.RenderFrame(buffer, 30);
            }
            int lit = 0;
            for (int i = 0; i < 270 * 60 * 4; i += 4) if (buffer[i] + buffer[i + 1] + buffer[i + 2] > 30) lit++;
            return lit;
        }

        // ---------------------------------------------------------------- C) işaret adı

        private static void G72Markers(TestEditorForm form)
        {
            Section("G72-C) İşaret: M adsız ekler, çift tık → ad, cetvelde ad, çakışma");
            EditorSession s = form.Session;
            TimelineView tl = form.Timeline;
            tl.SelectById(null);
            tl.FitToProject();
            G68Seek(form, 3000);
            Check("G72 işaret ekleme bugünkü gibi adsız (pencere açılmaz)", tl.AddMarkerAtPlayhead() && s.Document.Markers.Count == 1 && s.Document.Markers[0].Label == null);
            Marker m = s.Document.Markers[0];
            string id = m.Id;
            long at = m.AtMs;
            G68Seek(form, 9000);
            string before = s.Document.ToJson();
            long steps = s.Revision;

            Action doubleClick = () =>
            {
                int x = tl.XAtMs(at), y = tl.HeaderHeight - 8;
                if (!_g72Mouse) { tl.EditMarker(id); return; }
                MouseMsg(tl, 0x0201, MK_LBUTTON_, x, y);
                MouseMsg(tl, 0x0202, 0, x, y);
                MouseMsg(tl, 0x0203, MK_LBUTTON_, x, y);
                MouseMsg(tl, 0x0202, 0, x, y);
                Application.DoEvents();
            };
            bool seen = G72Dialog("İşaret adı", dlg =>
            {
                var box = (RoundInputBox)G64Find(dlg, "İşaretin adı");
                var ok = (RoundButton)G64Find(dlg, "İşaret adını kaydet");
                var delete = (RoundButton)G64Find(dlg, "İşareti sil");
                Check("G72 ad kutusu boş, 'Kaydet' ve 'İşareti sil' yazılı; taşma yok", box.Text.Length == 0 && ok.Text == "Kaydet" && delete.Text == "İşareti sil" && G72Inside(dlg, box, ok, delete), dlg.ClientSize.ToString());
                if (_g72Mouse) { foreach (char ch in "Nakarat") SendMessage(box.InnerTextBox.Handle, 0x0102, (IntPtr)ch, IntPtr.Zero); }
                else box.Text = "Nakarat";
                Application.DoEvents();
                G72Shots(dlg, "isaret_adi_kutusu");
                G72Press(ok);
            }, doubleClick);
            Check("G72 çift tık → ad kutusu açıldı", seen);
            Check("G72 belge: label = 'Nakarat', an değişmedi", s.Document.FindMarker(id) != null && s.Document.FindMarker(id).Label == "Nakarat" && s.Document.FindMarker(id).AtMs == at,
                s.Document.FindMarker(id) == null ? "işaret yok" : s.Document.FindMarker(id).Label);
            Check("G72 TEK geri al adımı; Ctrl+Z → adsız belge", s.Revision == steps + 1 && G72Undone(form, before));
            InvokeCmdKey(form, Keys.Control | Keys.Y);
            Pump(() => false, 150);
            Check("G72 yinele ad geri geldi", s.Document.FindMarker(id).Label == "Nakarat");

            // Cetvelde çizim: adın yerinde işaret renginde pikseller
            TimelineView.MarkerLabelInfo label = tl.MarkerLabels().FirstOrDefault(l => l.Id == id);
            Check("G72 cetvelde ad yazılacak yer var, kısaltılmadı", label != null && label.Text == "Nakarat" && !label.Shortened && label.Bounds.Left > tl.XAtMs(at), label == null ? "yok" : label.Bounds.ToString());
            if (label != null) Check("G72 ad gerçekten çizildi (işaret renginde piksel)", G72MarkerPixels(tl, label.Bounds) > 15, G72MarkerPixels(tl, label.Bounds).ToString());

            // Adın üstüne çift tık da aynı kutuyu açar; aynı ad / Vazgeç → geri al adımı eklenmez
            if (label != null && _g72Mouse)
            {
                long revision = s.Revision;
                bool again = G72Dialog("İşaret adı", dlg =>
                {
                    Check("G72 adın üstüne çift tık: kutuda eski ad seçili", ((RoundInputBox)G64Find(dlg, "İşaretin adı")).Text == "Nakarat");
                    G72Press((RoundButton)G64Find(dlg, "İşaret adını kaydet"));
                }, () =>
                {
                    int x = label.Bounds.Left + label.Bounds.Width / 2, y = label.Bounds.Top + label.Bounds.Height / 2;
                    MouseMsg(tl, 0x0201, MK_LBUTTON_, x, y);
                    MouseMsg(tl, 0x0202, 0, x, y);
                    MouseMsg(tl, 0x0203, MK_LBUTTON_, x, y);
                    MouseMsg(tl, 0x0202, 0, x, y);
                    Application.DoEvents();
                });
                Check("G72 ad değişmeden Kaydet → geri al adımı eklenmedi", again && s.Revision == revision);
            }
            else
            {
                long revision = s.Revision;
                G72Dialog("İşaret adı", dlg => G72Press((RoundButton)G64Find(dlg, "İşaret adını kaydet")), () => tl.EditMarker(id));
                Check("G72 ad değişmeden Kaydet → geri al adımı eklenmedi", s.Revision == revision);
            }
            long rev = s.Revision;
            G72Dialog("İşaret adı", dlg => { ((RoundInputBox)G64Find(dlg, "İşaretin adı")).Text = "başka"; dlg.DialogResult = DialogResult.Cancel; }, () => tl.EditMarker(id));
            Check("bilerek-boz: Vazgeç → ad değişmedi", s.Revision == rev && s.Document.FindMarker(id).Label == "Nakarat");

            // Boş ad = adı kaldır; "İşareti sil" = removeMarker
            string named = s.Document.ToJson();
            G72Dialog("İşaret adı", dlg => { ((RoundInputBox)G64Find(dlg, "İşaretin adı")).Text = ""; G72Press((RoundButton)G64Find(dlg, "İşaret adını kaydet")); }, doubleClick);
            Check("G72 boş ad → label kaldırıldı, TEK adım", s.Document.FindMarker(id).Label == null && G72Undone(form, named));
            G72Dialog("İşaret adı", dlg => G72Press((RoundButton)G64Find(dlg, "İşareti sil")), doubleClick);
            Check("G72 'İşareti sil' → işaret silindi, TEK adım", s.Document.FindMarker(id) == null && G72Undone(form, named));

            // Çakışma: yakın / üst üste işaretler
            tl.PixelsPerSecond = 100;
            tl.ScrollMs = 0;
            Action<long, string> add = (ms, name) =>
            {
                var args = new JObject { ["atMs"] = ms };
                if (name != null) args["label"] = name;
                Execute(form, "addMarker", args);
            };
            add(5000, "Çok uzun bir bölüm adı: köprüden nakarata geçiş");   // mk_a: 900 ms (90 px) sonra komşu var
            add(5900, "İkinci");                                               // mk_b: 100 ms (10 px) sonra komşu → ad sığmaz
            add(6000, "Üçüncü");
            add(7500, null);
            add(7500, "Aynı anda");                                            // adlı olan yazılır
            Pump(() => false, 200);
            List<Marker> markers = s.Document.Markers.ToList();
            Func<string, Marker> byName = n => markers.First(x => x.Label == n);
            IList<TimelineView.MarkerLabelInfo> labels = tl.MarkerLabels();
            Func<Marker, TimelineView.MarkerLabelInfo> of = mk => labels.FirstOrDefault(l => l.Id == mk.Id);
            TimelineView.MarkerLabelInfo longName = of(byName("Çok uzun bir bölüm adı: köprüden nakarata geçiş"));
            Check("G72 sığmayan uzun ad kısalır (…) ve sonraki bayrakta biter",
                longName != null && longName.Shortened && longName.Bounds.Right <= tl.XAtMs(5900), longName == null ? "yok" : longName.Bounds.ToString());
            Check("G72 10 px'lik yere ad yazılmaz (bayrak kalır)", of(byName("İkinci")) == null && of(byName("Üçüncü")) != null);
            Check("G72 aynı andaki iki işaretten yalnız adlı olan yazılır", of(byName("Aynı anda")) != null && labels.Count(l => markers.First(x => x.Id == l.Id).AtMs == 7500) == 1);
            bool apart = labels.All(l => labels.All(o => o == l || !o.Bounds.IntersectsWith(l.Bounds)));
            bool clearOfFlags = labels.All(l => markers.All(x => tl.XAtMs(x.AtMs) < l.Bounds.Left || tl.XAtMs(x.AtMs) >= l.Bounds.Right));
            Check("G72 çakışma: adlar birbirinin ve bayrak çizgilerinin üstüne binmiyor", labels.Count >= 3 && apart && clearOfFlags,
                string.Join(" ", labels.Select(l => l.Id + l.Bounds)));
            Check("bilerek-boz: kısaltmasız (tam genişlik) ad komşu bayrağın üstüne binerdi",
                longName != null && tl.XAtMs(5000) + TextRenderer.MeasureText(longName.Text, MyProject.UI.UiTheme.BodyFont).Width > tl.XAtMs(5900));

            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Pump(() => false, 300);
                G72Png("cetvel_isaretler" + (theme == MyProject.UI.ThemeKind.Dark ? "_dark" : "_light"), png =>
                {
                    using (var bmp = new Bitmap(tl.Width, tl.Height))
                    {
                        tl.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        // cetvel + ilk izler yeter
                        using (Bitmap head = bmp.Clone(new Rectangle(0, 0, Math.Min(bmp.Width, tl.XAtMs(10000)), Math.Min(bmp.Height, tl.HeaderHeight * 3)), bmp.PixelFormat))
                            head.Save(png, ImageFormat.Png);
                    }
                });
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 200);
        }

        /// <summary>Verilen dikdörtgende işaret rengine yakın piksel sayısı (kontrolün kendi çizimi).</summary>
        private static int G72MarkerPixels(TimelineView tl, Rectangle r)
        {
            using (var bmp = new Bitmap(tl.Width, tl.Height))
            {
                tl.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                Color want = MyProject.UI.UiTheme.TimelineMarker;
                int n = 0;
                for (int y = r.Top; y < Math.Min(bmp.Height, r.Bottom); y++)
                    for (int x = r.Left; x < Math.Min(bmp.Width, r.Right); x++)
                    {
                        Color c = bmp.GetPixel(x, y);
                        if (Math.Abs(c.R - want.R) + Math.Abs(c.G - want.G) + Math.Abs(c.B - want.B) < 90) n++;
                    }
                return n;
            }
        }

        // ---------------------------------------------------------------- A2) sessiz yerleri kes: eşik, süre, pay, ripple

        private static void G72Cut(Media video, string dir)
        {
            Section("G72-A2) 'Sessiz yerleri kes…': eşik, en kısa sessizlik, pay, ripple");
            // 2 sn ses, 1 sn TAM sessizlik, 2 sn ses, 1,5 sn FISILTI (-45 dB), 2 sn ses
            var mono = new List<float>();
            mono.AddRange(G46Tone(2)); mono.AddRange(new float[48000]); mono.AddRange(G46Tone(2));
            mono.AddRange(G46Tone(1.5).Select(v => (float)(v * Math.Pow(10, -35 / 20.0)))); mono.AddRange(G46Tone(2));
            string speech = Path.Combine(dir, "konusma.wav");
            G46Wav(speech, mono.ToArray());

            TestEditorForm form = G46NewForm(video);
            G46AddAudio(form, speech, 8500);
            BeatsToolbar beats = form.Beats;
            beats.FindBeatsAsync();
            Pump(() => !beats.Busy, 60000);
            EditorSession s = form.Session;
            string before = s.Document.ToJson();
            long steps = s.Revision;
            Func<List<ClipItem>> audio = () => s.Document.Tracks.Where(t => t.Kind == ProjectDocument.AudioKind).SelectMany(t => t.Clips).OrderBy(c => c.StartMs).ToList();

            bool seen = G72Dialog("Sessiz yerleri kes", dlg =>
            {
                var threshold = (ScrubSlider)G64Find(dlg, "Eşik (dB)");
                var minMs = (ScrubSlider)G64Find(dlg, "En kısa sessizlik (ms)");
                var padding = (ScrubSlider)G64Find(dlg, "Pay (ms)");
                var ripple = (ToggleSwitch)G64Find(dlg, "Arkadakileri kaydır");
                var head = (Label)G64Find(dlg, "Kesim özeti");
                var list = (Label)G64Find(dlg, "Kesilecek aralıklar");
                var cut = (RoundButton)G64Find(dlg, "Sessizlikleri kes");
                Check("G72 pencere: -35 dB / 400 ms / 120 ms, ripple açık; sınırlar şemadan",
                    threshold.Value == -35 && threshold.Minimum == -90 && threshold.Maximum == -5 && minMs.Value == 400 && minMs.Minimum == 50
                    && padding.Value == 120 && padding.Maximum == 2000 && ripple.Checked && ripple.Text == "Arkadakileri kaydır (ripple)",
                    threshold.Value + "/" + minMs.Value + "/" + padding.Value);
                Check("G72 kesme penceresi: hiçbir satır taşmıyor, liste en az 12 satırlık", G72Inside(dlg, head, threshold, minMs, padding, ripple, list, cut) && list.Height >= 200, dlg.ClientSize + " liste " + list.Height);
                Check("G72 varsayılan özet: 2 aralık (sessizlik + fısıltı), 'Kes' açık", head.Text.StartsWith("2 sessiz aralık") && cut.Enabled, head.Text);
                string first = head.Text;
                G72Type(threshold, "-60");
                Pump(() => cut.Enabled && head.Text != first, 20000);
                Check("G72 eşik -60 → özet değişti: yalnız tam sessizlik (1 aralık)", head.Text.StartsWith("1 sessiz aralık") && cut.Enabled && list.Text.Split('\n').Length == 1, head.Text);
                G72Type(minMs, "3000");
                Pump(() => head.Text.Contains("yok") , 20000);
                Check("G72 en kısa 3000 ms → kesilecek yer yok, 'Kes' kapalı", head.Text.Contains("kesilecek sessiz yer yok") && !cut.Enabled, head.Text);
                G72Type(minMs, "400");
                Pump(() => cut.Enabled, 20000);
                G72Type(threshold, "-35");
                Pump(() => cut.Enabled && head.Text == first, 20000);
                G72Type(padding, "200");
                Pump(() => cut.Enabled && head.Text != first, 20000);
                Check("G72 pay 200 ms özete yansıdı", head.Text.Contains("0,20 sn pay") && cut.Enabled, head.Text);
                G72Toggle(ripple);
                Pump(() => cut.Enabled, 5000);
                Check("G72 ripple kapalı → özet 'boşluk kalır' der", !ripple.Checked && head.Text.Contains("boşluk kalır"), head.Text);
                G72Shots(dlg, "sessizlik_kes");
                G72Press(cut);
            }, () => G72Menu(beats, BeatsToolbar.CutText, beats.CutSilences));
            Check("G72 pencere açıldı", seen);

            List<ClipItem> clips = audio();
            string layout = string.Join(" ", clips.Select(c => c.StartMs + "-" + Timeline.ClipEndMs(c)));
            long end = clips.Count == 0 ? 0 : clips.Max(c => Timeline.ClipEndMs(c));
            Check("G72 belge (pay 200, ripple kapalı): 3 parça, arkadakiler KAYMADI (son 8500), boşluklar kaldı",
                clips.Count == 3 && Math.Abs(end - 8500) <= 1 && Math.Abs(Timeline.ClipEndMs(clips[0]) - 2200) <= 40 && Math.Abs(clips[1].StartMs - 2800) <= 40
                && Math.Abs(Timeline.ClipEndMs(clips[1]) - 5200) <= 40 && Math.Abs(clips[2].StartMs - 6300) <= 40, layout);
            Check("G72 TEK geri al adımı (cutSilences); Ctrl+Z → bayt bayt ilk hâl", s.Revision == steps + 1 && s.History.Last().Command == "cutSilences" && G72Undone(form, before));

            // Vazgeç → belge değişmez
            long revision = s.Revision;
            G72Dialog("Sessiz yerleri kes", dlg => dlg.DialogResult = DialogResult.Cancel, beats.CutSilences);
            Check("bilerek-boz: Vazgeç → belge değişmedi", s.Revision == revision);
            form.Close();
            Application.DoEvents();
        }
    }
}
