using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Export;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G59-b (BM düzeltme turu): üretici klipte Ctrl+D / Ctrl+C-V TAM kopya; tuvalde tut-sürükle (kilit ve bilerek-boz dahil); üretici denetçisinde
    /// Başlangıç / Karışım modu / Zarf gizli; videosuz projede efekt listesi, tam ekran, "dışa aktar" (gerçek dışa aktarım + ffprobe kare sayımı);
    /// kütüphane kullanıcı üreticisini efekt saymaz. G59 grubunun sonunda koşar (kilitli ekranda aynı özel masaüstü çocuk sürecinde).
    /// </summary>
    internal static partial class Program
    {
        /// <summary>Klibin kimliklerden ve başlangıcından arındırılmış JSON'u: iki klip "aynı içerik mi" karşılaştırması.</summary>
        private static string G59bShape(EditorSession s, string clipId)
        {
            JObject root = JObject.Parse(s.Document.ToJson());
            var clip = (JObject)root.SelectTokens("tracks[*].items[*]").First(i => (string)i["id"] == clipId).DeepClone();
            clip.Remove("startMs");
            foreach (JObject o in clip.DescendantsAndSelf().OfType<JObject>().ToList()) o.Remove("id");
            return clip.ToString(Newtonsoft.Json.Formatting.None);
        }

        private static TestEditorForm G59bForm(IEffectSource effects)
        {
            var form = new TestEditorForm(effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Pump(() => false, 300);
            return form;
        }

        private static string G59bAdd(EditorForm form, string command, JObject args)
        {
            CommandResult r = form.Session.Execute(command, args);
            if (!r.Ok) throw new InvalidOperationException(command + ": " + string.Join("; ", r.Errors));
            return r.CreatedIds.Count > 0 ? r.CreatedIds[0] : null;
        }

        private static List<string> G59bGeneratorClips(EditorSession s)
        {
            return s.Document.Tracks.SelectMany(t => t.Clips).Where(c => c.Generator != null).Select(c => c.Id).ToList();
        }

        private static void RunG59bTests(Media m)
        {
            G59bCopyPaste(m);
            G59bVideoless();
            G59bLibrary();
        }

        // ---------------------------------------------------------------- 1) Ctrl+D ve Ctrl+C / Ctrl+V

        private static void G59bCopyPaste(Media m)
        {
            Section("G59-b/1) Üretici klipte Ctrl+D ve Ctrl+C → Ctrl+V: TAM kopya (dönüşüm, maske, keyframe, modülatör, klip efekti), TEK geri al adımı");
            TestEditorForm form = G59bForm(Effects);
            Task open = form.OpenVideoAsync(m.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            EditorSession s = form.Session;

            string clip = G59bAdd(form, "addGenerator", new JObject { ["generator"] = "pattern", ["durationMs"] = 1500, ["seed"] = 41, ["blend"] = "multiply",
                ["params"] = new JObject { ["kind"] = "Dama", ["colorA"] = "#112233", ["scale"] = 200 } });
            string gen = s.Document.FindClip(clip).Generator.Id;
            G59bAdd(form, "setTransform", new JObject { ["id"] = clip, ["x"] = 0.4, ["scale"] = 0.6, ["flipH"] = true });
            G59bAdd(form, "setMask", new JObject { ["id"] = clip, ["mask"] = new JObject { ["shape"] = "ellipse", ["x"] = 0.5, ["y"] = 0.5, ["w"] = 0.8, ["h"] = 0.7, ["feather"] = 0.1 } });
            G59bAdd(form, "setKeyframe", new JObject { ["id"] = clip, ["path"] = "transform.rotationDeg", ["tMs"] = 200, ["v"] = 15 });
            G59bAdd(form, "setKeyframe", new JObject { ["id"] = gen, ["path"] = "params.angleDeg", ["tMs"] = 0, ["v"] = 30 });
            G59bAdd(form, "setModulator", new JObject { ["id"] = gen, ["target"] = "params.scale", ["source"] = "lfo", ["amount"] = 50, ["lfo"] = new JObject { ["hz"] = 2 } });
            G59bAdd(form, "setItem", new JObject { ["id"] = gen, ["label"] = "zemin", ["mix"] = 0.9 });
            G59bAdd(form, "addEffect", new JObject { ["effect"] = "pixelate", ["clip"] = clip, ["startMs"] = 100, ["durationMs"] = 900, ["seed"] = 9 });
            string clipFx = s.Document.FindClip(clip).Effects[0].Id;
            G59bAdd(form, "setKeyframe", new JObject { ["id"] = clipFx, ["path"] = "params.blockSize", ["tMs"] = 0, ["v"] = 40 });
            Pump(() => false, 300);
            string shape = G59bShape(s, clip);

            // Ctrl+D
            form.Timeline.SelectById(clip);
            Pump(() => false, 150);
            string before = s.Document.ToJson();
            int history = s.History.Count;
            InvokeCmdKey(form, Keys.Control | Keys.D);
            bool dup = Pump(() => G59bGeneratorClips(s).Count == 2, 3000);
            Check("Ctrl+D → ikinci üretici klip (hata yok; durum: " + form.StatusText + ")", dup && form.StatusText.Contains("çoğaltıldı"));
            if (dup)
            {
                string copy = G59bGeneratorClips(s).First(x => x != clip);
                ClipItem c = s.Document.FindClip(copy);
                Check("kopya özgünle AYNI (tür, ayarlar, tohum, karışım, dönüşüm, maske, keyframe, modülatör, etiket, klip efekti)", G59bShape(s, copy) == shape, G59bShape(s, copy) + " | " + shape);
                Check("kopya hemen sağa (1500 ms), yeni kimlikler (üretici " + c.Generator.Id + ", klip efekti " + c.Effects[0].Id + ")",
                    c.StartMs == 1500 && c.Generator.Id != gen && c.Effects[0].Id != clipFx);
                Check("Ctrl+D TEK geri al adımı", s.History.Count == history + 1, (s.History.Count - history) + "");
                InvokeCmdKey(form, Keys.Control | Keys.Z);
                Pump(() => G59bGeneratorClips(s).Count == 1, 3000);
                Check("Ctrl+Z → belge Ctrl+D öncesiyle bayt bayt aynı", s.Document.ToJson() == before);
            }

            // çoklu seçim: önce efekt izindeki efekt (fx kimliği tüketir), sonra üretici → kimlik tahmini kaymamalı
            string trackFx = G59bAdd(form, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 2000 });
            Pump(() => false, 150);
            form.Timeline.SelectByIds(new[] { trackFx, clip });
            history = s.History.Count;
            InvokeCmdKey(form, Keys.Control | Keys.D);
            bool both = Pump(() => G59bGeneratorClips(s).Count == 2, 3000);
            string second = both ? G59bGeneratorClips(s).First(x => x != clip) : null;
            Check("efekt + üretici birlikte Ctrl+D: ikisi de kopyalandı, üretici kopyası yine AYNI, TEK adım (durum: " + form.StatusText + ")",
                both && G59bShape(s, second) == shape && s.Document.AllItems().Count() == 2 && s.History.Count == history + 1);
            if (both) { s.Undo(); Pump(() => G59bGeneratorClips(s).Count == 1, 3000); }

            // Ctrl+C / Ctrl+V
            form.Timeline.SelectById(clip);
            Pump(() => false, 150);
            InvokeCmdKey(form, Keys.Control | Keys.C);
            form.Player.Seek(90);   // 3000 ms
            Pump(() => form.Preview.ShownFrame == 90, 5000);
            before = s.Document.ToJson();
            long revision = s.Revision;   // (geri alınmış adım yığında durduğundan History.Count burada ölçü değil)
            InvokeCmdKey(form, Keys.Control | Keys.V);
            bool pasted = Pump(() => G59bGeneratorClips(s).Count == 2, 3000);
            Check("Ctrl+V → üretici klip yapıştırıldı ('medyası yok' hatası YOK; durum: " + form.StatusText + ")", pasted && !form.StatusText.Contains("yapıştırılamaz"));
            if (pasted)
            {
                string p = G59bGeneratorClips(s).First(x => x != clip);
                Check("yapıştırılan klip özgünle AYNI, kafada (3000 ms) ve seçili", G59bShape(s, p) == shape && s.Document.FindClip(p).StartMs == 3000 && form.Timeline.SelectedIds.SequenceEqual(new[] { p }),
                    s.Document.FindClip(p).StartMs + " " + G59bShape(s, p));
                Check("Ctrl+V TEK komut (revision +1); tek Ctrl+Z ile tamamı geri aşağıda sınanır", s.Revision == revision + 1, (s.Revision - revision) + "");
                G59bAdd(form, "setParam", new JObject { ["id"] = s.Document.FindClip(p).Generator.Id, ["name"] = "colorB", ["value"] = "#FF0000" });
                Check("bilerek-boz: kopyada bir ayar değişince karşılaştırma 'farklı' der (denetim kör değil)", G59bShape(s, p) != shape);
                s.Undo();
                InvokeCmdKey(form, Keys.Control | Keys.Z);
                Pump(() => G59bGeneratorClips(s).Count == 1, 3000);
                Check("Ctrl+Z → belge yapıştırma öncesiyle bayt bayt aynı", s.Document.ToJson() == before);
            }
            form.Close();
            Application.DoEvents();
        }

        // ---------------------------------------------------------------- 2–5) videosuz proje

        private static void G59bDrag(EditorForm form, PointD fromCanvas, PointD toCanvas)
        {
            PreviewView pv = form.Preview;
            G57bMouseDrag(pv, G57bView(pv, form.Session, fromCanvas.X, fromCanvas.Y), G57bView(pv, form.Session, toCanvas.X, toCanvas.Y));
            Pump(() => false, 250);
        }

        private static string G59bProbe(string file, string stream, string entry)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfprobePath, "-v error -count_frames -select_streams " + stream + " -show_entries stream=" + entry + " -of csv=p=0 \"" + file + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
            };
            using (Process p = Process.Start(psi))
            {
                string text = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return text.Trim();
            }
        }

        private static void G59bVideoless()
        {
            Section("G59-b/2-5) Videosuz projede: tuvalde sürükleme, üretici denetçisi, efekt listesi, tam ekran, dışa aktarma");
            // bilerek-boz tabanı: bomboş yeni projede (video yok, süre yok, klip yok) eski davranış sürer
            TestEditorForm blank = G59bForm(Effects);
            Check("bilerek-boz: bomboş projede 'dışa aktar' KAPALI", !blank.ExportButton.Enabled);
            blank.Tabs.SelectedIndex = 1;
            Pump(() => false, 200);
            blank.EffectList.SelectEffect("flash");
            MessageClick(blank.EffectList.AddButton);
            Pump(() => false, 300);
            Check("bilerek-boz: bomboş projede listeden efekt eklenmez, 'Önce bir video ya da görsel ekle' der (" + blank.StatusText + ")", !blank.Session.Document.AllItems().Any() && blank.StatusText.Contains("Önce bir video ya da görsel ekle"));
            MessageClick(blank.Transport.FullscreenButton);
            Pump(() => false, 300);
            Check("bilerek-boz: bomboş projede tam ekran açılmaz", blank.Fullscreen == null);
            blank.Close();
            Application.DoEvents();

            ProjectDocument empty;
            var errors = new List<EngineError>();
            if (!ProjectDocument.TryCreateVideoless(null, 1280, 720, "24", 1500, out empty, errors)) throw new InvalidOperationException(string.Join("; ", errors));
            string path = Path.Combine(_dir, "g59b_videosuz.vfxproj");
            File.WriteAllText(path, empty.ToJson(), new UTF8Encoding(false));
            TestEditorForm form = G59bForm(Effects);
            Task<bool> load = form.Project.OpenPathAsync(path);
            Pump(() => load.IsCompleted, 30000);
            Pump(() => false, 300);
            EditorSession s = form.Session;
            LayerInspector li = form.LayerInspector;
            ItemInspector ii = form.Inspector;
            string clip = G59bAdd(form, "addGenerator", new JObject { ["generator"] = "lensflare", ["durationMs"] = 1500, ["seed"] = 3, ["params"] = new JObject { ["sourceX"] = 0.25, ["sourceY"] = 0.5 } });
            string gen = s.Document.FindClip(clip).Generator.Id;
            Pump(() => form.Preview.ImageRect.Width > 10, 10000);
            form.Player.Seek(6);
            Pump(() => form.Preview.ShownFrame == 6, 5000);
            Check("videosuz projede oynatma çubuğu belgenin kare hızında (24): " + form.Transport.Fps, form.Transport.Fps.Num == 24 * form.Transport.Fps.Den);

            // ---- tuval tutamakları (gerçek fare mesajları)
            G59bAdd(form, "setTransform", new JObject { ["id"] = clip, ["scale"] = 0.5 });
            form.Timeline.SelectById(clip);
            Pump(() => li.Visible && li.ItemId == clip, 2000);
            Func<TransformData> tr = () => s.Document.FindClip(clip).Transform;
            double k = G57bScale(form.Preview, s);
            GizmoSet set = form.Gizmo.CurrentSet(k);
            Check("seçili üretici klibin tuvalde tutamağı var: kutu 320..960 × 180..540", set != null && set.ItemId == clip && Math.Abs(set.Outlines[0].Points[0].X - 320) < 0.5 && Math.Abs(set.Outlines[0].Points[2].Y - 540) < 0.5);
            int history = s.History.Count;
            G59bDrag(form, new PointD(640, 360), new PointD(790, 450));
            Check("gövde sürüklendi (gerçek fare) → x " + tr().X.ToString("0.000", CultureInfo.InvariantCulture) + " ≈ 0,617, y " + tr().Y.ToString("0.000", CultureInfo.InvariantCulture) + " ≈ 0,625; TEK geri al adımı",
                Math.Abs(tr().X - 790 / 1280.0) < 0.012 && Math.Abs(tr().Y - 450 / 720.0) < 0.02 && s.History.Count == history + 1, (s.History.Count - history) + "");
            set = form.Gizmo.CurrentSet(G57bScale(form.Preview, s));
            GizmoHandle corner = set.Handles.First(h => h.Kind == HandleKind.ScaleCorner && h.Index == 2);
            double scale0 = tr().Scale;
            history = s.History.Count;
            G59bDrag(form, corner.Position, new PointD(corner.Position.X + 130, corner.Position.Y + 75));
            Check("köşe tutamağı sürüklendi → ölçek büyüdü (" + scale0 + " → " + tr().Scale.ToString("0.00", CultureInfo.InvariantCulture) + "), TEK adım", tr().Scale > scale0 + 0.1 && s.History.Count == history + 1);
            Track track;
            s.Document.FindClip(clip, out track);
            string trackId = track.Id;
            G59bAdd(form, "setTrack", new JObject { ["id"] = trackId, ["locked"] = true });
            Pump(() => false, 200);
            string locked = s.Document.ToJson();
            G59bDrag(form, new PointD(tr().X * 1280, tr().Y * 720), new PointD(tr().X * 1280 - 180, tr().Y * 720 - 80));
            Check("bilerek-boz: kilitli izde sürükleme klibi OYNATMAZ (belge aynı)", s.Document.ToJson() == locked);
            G59bAdd(form, "setTrack", new JObject { ["id"] = trackId, ["locked"] = false });
            G59bAdd(form, "setTransform", new JObject { ["id"] = clip, ["x"] = 0.5, ["y"] = 0.5, ["scale"] = 0.5 });
            Pump(() => false, 200);

            // ---- üretici ayarları: tutamak + gizli alanlar
            form.Timeline.SelectById(clip);
            Pump(() => li.Visible && li.ItemId == clip, 2000);
            MessageClick(li.GeneratorSettingsButton);
            Pump(() => ii.Visible && ii.ItemId == gen, 3000);
            Pump(() => false, 300);
            Check("üretici denetçisi: Başlangıç ve Karışım modu satırı GİZLİ, Zarf kartı GİZLİ, 'preset kaydet' gizli",
                ii.Visible && ii.ItemId == gen && !ii.StartRowShown && !ii.BlendRowShown && !ii.EnvelopeCardShown && !ii.StartRow.Visible && !ii.BlendRow.Visible && !ii.EnvelopeHost.Visible && !ii.SavePresetButton.Visible,
                ii.StartRow.Visible + " " + ii.BlendRow.Visible + " " + ii.EnvelopeHost.Visible);
            ii.AdvancedCard.Collapsed = false;   // G98 Aşama 2: karışım modu "Gelişmiş" içinde
            G98Tab(ii.TabBar, 1);
            G98Tab(ii.TabBar, 0);
            Pump(() => false, 200);
            Check("'Gelişmiş' açılıp sekme değişip dönünce satırlar yine gizli", !ii.StartRow.Visible && !ii.BlendRow.Visible);
            ii.ScrollToTop();
            G59Shot(form, "b_inspector", true);
            set = form.Gizmo.CurrentSet(G57bScale(form.Preview, s));
            GizmoHandle source = set == null ? null : set.Handles.FirstOrDefault(h => h.Kind == HandleKind.EffectPoint);
            Check("üretici ayarlarında ışık kaynağı tutamağı klip kutusunda: (480, 360)", set != null && set.ItemId == gen && source != null && Math.Abs(source.Position.X - 480) < 0.5 && Math.Abs(source.Position.Y - 360) < 0.5,
                source == null ? "tutamak yok" : source.Position.X + "," + source.Position.Y);
            if (source != null)
            {
                history = s.History.Count;
                G59bDrag(form, source.Position, new PointD(800, 270));   // kutu 320..960 × 180..540 → (0,75, 0,25)
                double sx = (double)s.Document.FindItem(gen).Params["sourceX"], sy = (double)s.Document.FindItem(gen).Params["sourceY"];
                Check("ışık kaynağı sürüklendi → sourceX " + sx.ToString("0.00", CultureInfo.InvariantCulture) + " ≈ 0,75, sourceY " + sy.ToString("0.00", CultureInfo.InvariantCulture) + " ≈ 0,25; TEK adım",
                    Math.Abs(sx - 0.75) < 0.02 && Math.Abs(sy - 0.25) < 0.03 && s.History.Count == history + 1);
            }

            // ---- efekt listesi (videosuz)
            MessageClick(form.GeneratorBackButton);
            Pump(() => li.Visible, 2000);
            form.Tabs.SelectedIndex = 1;
            Pump(() => false, 250);
            form.EffectList.SelectEffect("flash");
            MessageClick(form.EffectList.AddButton);
            bool added = Pump(() => s.Document.AllItems().Any(x => x.Effect == "flash"), 3000);
            Check("videosuz projede listeden efekt eklenir; 'Önce bir video ya da görsel ekle' DEMEZ (" + form.StatusText + ")", added && !form.StatusText.Contains("Önce bir video"));
            form.Tabs.SelectedIndex = 0;
            if (added)
            {
                string flash = s.Document.AllItems().First(x => x.Effect == "flash").Id;
                form.Timeline.SelectById(flash);
                Pump(() => ii.Visible && ii.ItemId == flash, 3000);
                Pump(() => false, 250);
                G98Reveal(ii.BlendRow);
                bool blendSeen = ii.BlendRow.Visible;   // "Gelişmiş" Ayarlar'da, ötekiler Zaman sekmesinde
                G98Reveal(ii.StartRow);
                Check("bilerek-boz: sıradan efektte Başlangıç, Karışım modu ve Zarf GÖRÜNÜR", ii.StartRowShown && ii.StartRow.Visible && blendSeen && ii.EnvelopeCardShown && ii.EnvelopeHost.Visible,
                    ii.StartRow.Visible + " " + ii.BlendRow.Visible + " " + ii.EnvelopeHost.Visible);
            }

            // ---- tam ekran (videosuz)
            MessageClick(form.Transport.FullscreenButton);
            bool full = Pump(() => form.Fullscreen != null && form.Fullscreen.View.ImageRect.Width > 10, 5000);
            Check("videosuz projede tam ekran açılır (24 kare/sn)", full && form.Fullscreen.Transport.Fps.Num == 24 * form.Fullscreen.Transport.Fps.Den);
            if (form.Fullscreen != null) { InvokeCmdKey(form.Fullscreen, Keys.Escape); Pump(() => form.Fullscreen == null, 3000); }
            Check("Esc tam ekrandan çıkar", form.Fullscreen == null);

            // ---- dışa aktarma (videosuz): düğme etkin → gerçek tık → pencerede gerçek tık → ffprobe
            Check("videosuz üretici projesinde 'dışa aktar' düğmesi ETKİN", form.ExportButton.Enabled && s.Document.Media == null);
            string mp4 = Path.Combine(_dir, "g59b_cikti.mp4");
            string summary = null, status = null, audioNote = null;
            bool opened = false, startEnabled = false, audioEnabled = true, started = false;
            var watch = Stopwatch.StartNew();
            using (var driver = new Timer { Interval = 200 })
            {
                driver.Tick += (o, e) =>
                {
                    ExportDialog dlg = Application.OpenForms.OfType<ExportDialog>().FirstOrDefault();
                    if (dlg == null) return;
                    if (!opened)
                    {
                        opened = true;
                        summary = string.Join(" | ", G59bTexts(dlg));
                        startEnabled = dlg.ExportButton.Enabled;
                        audioEnabled = dlg.AudioCheck.Enabled;
                        dlg.OutputPath = mp4;
                        dlg.OpenFolderCheck.Checked = false;
                        dlg.ExactCpuCheck.Checked = true;
                        dlg.ResolutionTabs.SelectedIndex = 0;   // 480p
                        return;
                    }
                    if (!started)
                    {
                        started = true;
                        MessageClick(dlg.ExportButton);
                        return;
                    }
                    if ((!dlg.IsRunning && !string.IsNullOrEmpty(dlg.StatusText)) || watch.ElapsedMilliseconds > 60000)
                    {
                        status = dlg.StatusText;
                        audioNote = summary;
                        driver.Stop();
                        dlg.Close();
                    }
                };
                driver.Start();
                MessageClick(form.ExportButton);   // ShowDialog: pencere kapanana dek burada döner
                Pump(() => status != null, 3000);
            }
            Check("'dışa aktar' gerçek tık → pencere açıldı; Başlat etkin, ses seçeneği kapalı", opened && startEnabled && !audioEnabled);
            Check("pencere özeti: videosuz, tuval 1280x720, 36 kare; 'Projede ses yok: çıktı sessiz'", summary != null && summary.Contains("videosuz, tuval 1280x720") && summary.Contains("36 kare") && summary.Contains("Projede ses yok"), summary);
            Check("Başlat gerçek tık → dışa aktarma bitti: " + (status ?? "(yok)").Split('\n')[0], status != null && status.StartsWith("Bitti:", StringComparison.Ordinal) && File.Exists(mp4));
            if (File.Exists(mp4))
            {
                string video = G59bProbe(mp4, "v:0", "width,height,nb_read_frames"), audio = G59bProbe(mp4, "a", "index");
                Check("ffprobe: 854x480, 36 kare (1,5 sn × 24), ses akışı yok → " + video, video == "854,480,36" && audio.Length == 0, video + " / ses '" + audio + "'");
            }
            form.Close();
            Application.DoEvents();
        }

        private static IEnumerable<string> G59bTexts(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if (c is Label && c.Text.Length > 0) yield return c.Text;
                foreach (string t in G59bTexts(c)) yield return t;
            }
        }

        // ---------------------------------------------------------------- 5) kütüphane

        private static void G59bLibrary()
        {
            Section("G59-b/5) Kütüphane ve efekt listesi kullanıcı üreticisini efekt saymaz; 'Üretici ▾' menüsünde durur");
            DescriptorResult generator = EffectDescriptor.Parse("/*{\"schemaVersion\":1,\"kind\":\"generator\",\"code\":\"benim_uretici\",\"name\":\"Benim üretici\",\"category\":\"Üretici\",\"description\":\"d\",\"blend\":\"normal\"}*/\n"
                + "uniform float level; // @min 0 @max 1 @default 0.5\nhalf4 main(float2 p) { return half4(half3(level), 1.0); }\n");
            DescriptorResult effect = EffectDescriptor.Parse("/*{\"schemaVersion\":1,\"code\":\"benim_efekt\",\"name\":\"Benim efekt\",\"category\":\"Stil\",\"description\":\"d\",\"blend\":\"normal\",\"envelope\":{\"attackMs\":0,\"holdMs\":500,\"decayMs\":0,\"curve\":\"linear\"}}*/\n"
                + "uniform shader image;\nuniform float uEnv;\nhalf4 main(float2 p) { return image.eval(p); }\n");
            Check("sınama dosyaları derlenir (" + string.Join("; ", generator.Errors.Concat(effect.Errors)) + ")", generator.Success && effect.Success);
            if (!generator.Success || !effect.Success) return;
            var source = new CompositeEffectSource(new BuiltInEffectSource(), new UserEffectSource(new[] { generator.Descriptor, effect.Descriptor }));
            TestEditorForm form = G59bForm(source);
            List<string> picker = form.EffectList.Picker.Items.Cast<object>().Select(o => o.ToString()).ToList();
            Check("efekt seçicisinde kullanıcı üreticisi YOK, kullanıcı efekti VAR", !picker.Contains("Benim üretici") && picker.Contains("Benim efekt"));
            Check("kütüphanede kullanıcı üreticisinin efekt kartı YOK", form.Library.CardFor(LibraryPanel.TabEffects, "Benim üretici") == null);
            Check("bilerek-boz: kullanıcı EFEKTİNİN kartı kütüphanede VAR (süzme her şeyi silmiyor)", form.Library.CardFor(LibraryPanel.TabEffects, "Benim efekt") != null);
            typeof(EditorForm).GetMethod("ShowGeneratorMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(form, null);   // G98: düğmesi boş projede; dolu projede kartlar var
            Pump(() => form.GeneratorMenu.Visible, 3000);
            Check("'Üretici ▾' menüsünde kullanıcı üreticisi durur (10 öğe)", form.GeneratorMenu.Items.Count == 10 && form.GeneratorMenu.Items.Cast<ToolStripItem>().Any(i => i.Text == "Benim üretici"));
            form.GeneratorMenu.Close();
            form.Close();
            Application.DoEvents();
        }
    }
}
